using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BasicLang.Compiler.IR;
using BasicLang.Compiler.SemanticAnalysis;
using GenericTypeParameter = BasicLang.Compiler.AST.GenericTypeParameter;

namespace BasicLang.Compiler.CodeGen.CPlusPlus
{
    /// <summary>
    /// C++ code generator - transpiles IR to C++
    /// Targets C++17 for modern language features
    /// </summary>
    public partial class CppCodeGenerator : CodeGeneratorBase
    {
        // Not readonly: swapped temporarily while rendering inline lambda bodies
        private StringBuilder _output;
        // #line directive state (EmitLineDirectives): dedupe of consecutive same-line
        // instructions, the captured file's own name (reset target for synthesized code),
        // and suppression while a lambda body is rendered into a side buffer (a #line
        // there would land mid-expression and break the compile).
        private int _lastEmittedSourceLine = -1;
        private string _lastEmittedSourceFile;      // normalized (forward slashes)
        private string _currentGeneratedFileName;   // set per captured split file; module-derived in Generate()
        private bool _suppressLineDirectives;       // true while capturing inline lambda bodies
        private readonly CppCodeGenOptions _options;
        private readonly HashSet<IRValue> _allTemporaries;
        private readonly List<string> _headerIncludes;
        private readonly HashSet<string> _declaredIdentifiers;
        private IRClass _emittingClass;
        // Foreign ::-qualified instance method calls that are the RECEIVER of another
        // member access (e.g. the inner m.foo() in m.foo().bar()). These are rendered
        // inline as expressions by GetValueName and must NOT also emit a standalone
        // statement, so chained opaque access collapses to one C++ expression.
        private readonly HashSet<IRValue> _inlinedForeignCalls = new HashSet<IRValue>();
        // Foreign ::-qualified locals that carry an initializer: their standalone
        // declaration is suppressed and the type is emitted at the first assignment, so
        // `Dim it As some::type = expr` becomes a single `some::type it = expr;`. Foreign
        // types may be non-default-constructible or non-assignable, so declare-then-assign
        // (the default local path) can fail to compile. Consumed here as a work set — a
        // name is removed once its combined decl-init has been emitted.
        private readonly HashSet<string> _foreignLocalsInitInline =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _foreignLocalTypeByName =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // §11.1 `<catchVar>.Message`: the IRFieldAccess nodes that read `Message` off a
        // catch variable INSIDE that clause's own body region. Collected per function
        // (InitializeFunctionContext) because their result temps must already be
        // declared std::string by DeclareLocalsAndTemporaries — the analyzer types the
        // access Object/unknown for most exception types, which would declare void*.
        // Visit(IRFieldAccess) lowers members of this set to BasicLang::String(v.what()).
        // Strictly catch-variable-scoped: no general exception-object model exists.
        private readonly HashSet<IRValue> _catchMessageAccesses = new HashSet<IRValue>();

        /// <summary>
        /// The catch variables visible where code is being written: the clause bodies
        /// <see cref="Visit(IRTryCatch)"/> is inside, innermost last. A lambda written in one
        /// captures them (<see cref="GenerateLambdaExpression"/>, task #189).
        /// </summary>
        private readonly List<string> _catchVariablesInScope = new List<string>();
        private bool _usesFramework;
        private readonly HashSet<string> _frameworkFunctionsUsed;
        private IRModule _module;

        /// <summary>
        /// The C++ type each LOCAL was actually declared with, captured by
        /// <see cref="DeclareLocalsAndTemporaries"/>. Read by the §8.6 lowering through
        /// <c>EffectiveCppType</c> — see its remarks for why the declaration, not the IR node's
        /// type, is the authority once the optimizer has fused a temp into a local.
        /// </summary>
        private readonly Dictionary<string, string> _localCppTypeByName =
            new Dictionary<string, string>(StringComparer.Ordinal);

        public override string BackendName => "C++";
        public override TargetPlatform Target => TargetPlatform.Cpp;

        /// <summary>True when the last Generate/GenerateSplit saw Framework_* calls (link decision input).</summary>
        internal bool UsesFramework => _usesFramework;

        public CppCodeGenerator(CppCodeGenOptions options = null)
        {
            _output = new StringBuilder();
            _options = options ?? new CppCodeGenOptions();
            _allTemporaries = new HashSet<IRValue>();
            _headerIncludes = new List<string> { "iostream", "vector", "string", "memory" };
            _declaredIdentifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _frameworkFunctionsUsed = new HashSet<string>();
            _typeMapper = new CppTypeMapper();
        }
        
        public override string Generate(IRModule module)
        {
            var capabilityDiags = new CppCapabilityChecker().Check(module);
            if (capabilityDiags.Count > 0)
                throw new CppCapabilityException(capabilityDiags);

            // #140: closures through ClosureLowering, after the checker (which reads the IR as the
            // optimizer left it) and before anything is emitted.
            module = LowerClosures(module);

            _module = module;
            _output.Clear();
            _valueNames.Clear();
            _allTemporaries.Clear();
            _usesFramework = false;
            _frameworkFunctionsUsed.Clear();
            _tempCounter = 0;
            _userTempShapedNames = IRTempNames.UserOwned(module);
            // P2a-2 Task 7a: same walk the phase-3 collector uses — drives the boundary
            // includes; false for every surface-free program (the inertness rule).
            DetectNetSurface(module);
            // Single-file path (unit tests, demos): the whole module is one notional file.
            // The real build goes through GenerateSplit, where CaptureSection sets this
            // per captured file.
            _currentGeneratedFileName = module.Name + ".g.cpp";
            _lastEmittedSourceLine = -1;
            _lastEmittedSourceFile = null;

            // Generate header
            GenerateHeader(module);

            // KEEP IN SYNC with GenerateSplit/EmitAggregateHeader (CppCodeGenerator.Split.cs):
            // the section order below (forward decls → enums → delegates → interfaces →
            // function prototypes → global declarations → classes → static inits → global
            // definitions → externs → functions) is mirrored there.
            // Generate forward declarations for classes
            if (module.Classes.Count > 0)
            {
                WriteLine("// Forward declarations");
                foreach (var irClass in module.Classes.Values)
                {
                    if (ClosureLowering.IsEnvironmentClass(irClass)) continue;   // nested (EmitNestedEnvironments)
                    var fwdTemplate = TemplatePrefix(irClass.GenericParameters);
                    if (fwdTemplate != null) WriteLine(fwdTemplate);
                    WriteLine($"{(irClass.IsStruct ? "struct" : "class")} {SanitizeName(irClass.Name)};");
                }
                WriteLine();
            }

            // Generate enums
            if (module.Enums.Count > 0)
            {
                WriteLine("// Enums");
                foreach (var irEnum in module.Enums.Values)
                {
                    GenerateEnum(irEnum);
                    WriteLine();
                }
            }

            // Generate delegate types (using std::function)
            if (module.Delegates.Count > 0)
            {
                WriteLine("// Delegate types");
                foreach (var irDelegate in module.Delegates.Values)
                {
                    GenerateDelegate(irDelegate);
                }
                WriteLine();
            }

            // Generate interfaces (abstract classes)
            if (module.Interfaces.Count > 0)
            {
                WriteLine("// Interfaces (abstract classes)");
                foreach (var irInterface in module.Interfaces.Values)
                {
                    GenerateInterface(irInterface);
                    WriteLine();
                }
            }

            // Get standalone functions (not class methods; lambdas are inlined at use sites)
            var standaloneFunctions = module.Functions
                .Where(f => !f.IsExternal && !f.IsLambda && !IsClassMethod(f, module))
                .ToList();

            // ⛔ A class's methods are defined INLINE in its body, and an inline member body sees
            // only the namespace-scope names declared BEFORE the class: a prototype or an
            // `extern` after it does not count. So every free function and every global a
            // method touched — a Module's `Twice(4)`, its `Count`, a file-scope one — was
            // "use of undeclared identifier" on this backend alone, while JavaScript, MSIL and
            // C# ran the same program. The prototypes and the globals' DECLARATIONS come here,
            // after the enums, delegates and interfaces they may name (a forward-declared class
            // or struct is enough for a declaration, even by value) and before any class body;
            // the definitions keep their places below, where a struct global needs its complete
            // type and a global's initializer needs the globals declared before it.
            EmitDeclarationsClassBodiesNeed(module, standaloneFunctions, globalPrefix: "extern ");

            // Generate classes — base before derived (ClassesBaseFirst)
            if (module.Classes.Count > 0)
            {
                WriteLine("// Classes");
                foreach (var irClass in module.ClassesBaseFirst())
                {
                    if (ClosureLowering.IsEnvironmentClass(irClass)) continue;   // nested (EmitNestedEnvironments)
                    GenerateClass(irClass);
                    WriteLine();
                }
                EmitClosureHolder();

                // Generate static member initializations outside class
                WriteLine("// Static member initializations");
                foreach (var irClass in module.Classes.Values)
                {
                    GenerateStaticMemberInitializations(irClass);
                }
                if (module.Classes.Values.Any(c => c.Fields.Any(f => f.IsStatic)))
                    WriteLine();
            }

            // Generate global variables
            if (module.GlobalVariables.Count > 0)
            {
                WriteLine("// Global variables");
                foreach (var globalVar in module.GlobalVariables.Values)
                {
                    var type = MapType(globalVar.Type);
                    var name = SanitizeName(globalVar.Name);
                    // ⛔ A DECLARED initializer wins, and until 2026-09-17 it was dropped on the
                    // floor: this emitted `{}` for every global and never looked at InitialValue,
                    // so `Dim G As Integer = 42` became `int32_t G = {};` and the program printed
                    // 0. A build with the right answer nowhere in it — no diagnostic, no crash,
                    // just the wrong number. C#, MSIL and JavaScript all carried the value; only
                    // this backend silently lost it.
                    //
                    // ⚠ Through ValueText, matching the STATIC FIELD path
                    // (EmitStaticMemberInitializationsCore), which spells the same thing inline.
                    // Stated honestly: ValueText's `is IRConstant -> EmitConstant` branch is
                    // REDUNDANT here, because the base GetValueName (ICodeGenerator) already
                    // routes an IRConstant to EmitConstant itself — measured, swapping this for a
                    // bare GetValueName passes every test, so the two are equivalent and no test
                    // can hold the choice. It is ValueText for consistency with its sibling sites,
                    // not because it protects anything.
                    //
                    // ⚠ A non-constant initializer (`Dim I As Integer = H`) emits the referenced
                    // global's NAME, which is correct C++ only because these are written in
                    // declaration order and C++ initializes namespace-scope objects in that order
                    // within a translation unit. Reordering this loop would break it silently.
                    //
                    // A module-level fixed-size array allocates here for the same reason a local
                    // does; `{}` stays the default for everything else (globals have never gone
                    // through GetDefaultValue, and routing them there now would change every
                    // non-array global's initializer).
                    var init = globalVar.InitialValue != null
                        ? ValueText(globalVar.InitialValue)
                        : SizedArrayInitializer(globalVar.Type, type) ?? "{}";
                    WriteLine($"{type} {name} = {init};");
                }
                WriteLine();
            }

            // Generate extern "C" declarations for C library interop
            if (module.ExternDeclarations.Count > 0)
            {
                WriteLine("// External C library declarations");
                WriteLine("extern \"C\" {");
                Indent();
                foreach (var externDecl in module.ExternDeclarations.Values)
                {
                    GenerateExternDeclaration(externDecl);
                }
                Unindent();
                WriteLine("}");
                WriteLine();
            }

            // Generate function implementations (the prototypes went out before the classes)
            if (standaloneFunctions.Count > 0)
            {
                WriteLine("// Function implementations");
                foreach (var function in standaloneFunctions)
                {
                    GenerateFunction(function);
                    WriteLine();
                }
            }

            // Generate main function if requested
            if (_options.GenerateMainFunction)
            {
                GenerateMainFunction(module);
            }

            var result = _output.ToString();

            // Insert framework extern declarations if game framework functions were used
            if (_usesFramework)
            {
                var marker = "using namespace std;";
                var insertIdx = result.IndexOf(marker);
                if (insertIdx >= 0)
                {
                    // Find the end of the line containing "using namespace std;"
                    var lineEnd = result.IndexOf('\n', insertIdx);
                    if (lineEnd < 0) lineEnd = result.Length;
                    else lineEnd++; // include the \n
                    result = result.Insert(lineEnd, "\n" + GenerateFrameworkExternDeclarations() + "\n");
                }
            }

            return result;
        }

        /// <summary>
        /// True when <paramref name="function"/> is a class member (method / constructor /
        /// property accessor) rather than a standalone function — class-member
        /// implementations also live in <c>module.Functions</c>, so free-function passes
        /// filter them out with this. Static + internal so the ProjectSystem builder can
        /// count standalone BasicLang mains with the identical rule. Null-hardened so a
        /// partially-built IR unit can't NRE it.
        /// </summary>
        /// <summary>
        /// What a class body may reference and must therefore find declared BEFORE it: the
        /// prototype of every standalone function and a declaration of every global. Shared
        /// by the combined emission and the split header (KEEP IN SYNC note in
        /// <see cref="Generate"/>): the one difference is <paramref name="globalPrefix"/> —
        /// <c>extern </c> in both today, spelled by the caller so the definition site that
        /// pairs with it is visible beside it.
        /// </summary>
        private void EmitDeclarationsClassBodiesNeed(IRModule module, List<IRFunction> standaloneFunctions, string globalPrefix)
        {
            if (standaloneFunctions.Count > 0)
            {
                WriteLine("// Function declarations");
                foreach (var function in standaloneFunctions)
                {
                    GenerateFunctionDeclaration(function);
                }
                WriteLine();
            }

            if (module.GlobalVariables.Count > 0)
            {
                WriteLine("// Global variable declarations (defined after the classes)");
                foreach (var globalVar in module.GlobalVariables.Values)
                {
                    WriteLine($"{globalPrefix}{MapType(globalVar.Type)} {SanitizeName(globalVar.Name)};");
                }
                WriteLine();
            }
        }

        internal static bool IsClassMethod(IRFunction function, IRModule module)
        {
            if (module?.Classes == null)
                return false;
            foreach (var irClass in module.Classes.Values)
            {
                if (irClass.Methods != null && irClass.Methods.Any(m => m.Implementation == function))
                    return true;
                if (irClass.Constructors != null && irClass.Constructors.Any(c => c.Implementation == function))
                    return true;
                if (function != null && irClass.TypeInitializer == function)
                    return true;
                if (irClass.Properties != null && irClass.Properties.Any(p => p.Getter == function || p.Setter == function))
                    return true;
            }
            return false;
        }
        
        private void GenerateHeader(IRModule module)
        {
            var hasAsync = module.Functions.Any(f => f.IsAsync);
            var hasIterators = module.Functions.Any(f => f.IsIterator);
            var usesCollections = ModuleUsesCollections(module);

            WriteLine("#pragma once");
            if (hasIterators)
                WriteLine("// requires -std=c++20 (coroutines)");

            // Collect unique includes. cstdio/cstring/ostream/stdexcept are unconditional
            // because the always-spliced P1 BCL runtime bodies (bl_bcltypes/bl_decimal,
            // see below) need them — the spliced consts are include-free by contract
            // (CppBclRuntimeTests pins that), so the generator owns their std headers.
            // "limits": a NaN/Infinity Single or Double constant has no C++ literal spelling and
            // renders as std::numeric_limits<T>::… (CppFloatLiteral / CppDoubleLiteral).
            // "limits": a NaN/Infinity Single or Double constant has no C++ literal spelling.
            // "charconv": BasicLang::FormatDouble/FormatSingle (the spliced BCL body) use std::to_chars.
            var includes = new HashSet<string> { "iostream", "vector", "string", "cstdint", "cmath", "algorithm", "cstdlib", "ctime", "functional", "cstdio", "cstring", "ostream", "stdexcept", "limits", "charconv" };
            if (hasIterators)
            {
                includes.Add("coroutine");
                includes.Add("exception");
            }
            if (usesCollections)
            {
                includes.Add("unordered_map");
                includes.Add("unordered_set");
            }
            foreach (var inc in _headerIncludes)
            {
                includes.Add(inc);
            }

            foreach (var include in includes)
            {
                WriteLine($"#include <{include}>");
            }

            // User #CppInclude passthrough headers. Each token already carries its
            // delimiters (<...> or "...") so angle-vs-quote form survives to emission.
            // Distinct() removes duplicate/repeated headers while preserving first-seen order.
            foreach (var tok in module.CppIncludes.Distinct())
            {
                WriteLine($"#include {tok}");
            }

            WriteLine();
            WriteLine("using namespace std;");
            WriteLine();

            if (hasAsync || hasIterators || usesCollections)
                EmitRuntimePreamble(hasAsync, hasIterators, usesCollections);

            // P1 native BCL runtime (spec §12): spliced UNCONDITIONALLY in both emission
            // modes (split-mode counterpart: EmitRuntimeHeader in CppCodeGenerator.Split.cs —
            // keep them in sync). Like the collections runtime, each body opens its OWN
            // `namespace BasicLang { … }` (a sibling re-open at file scope, indent 0) and its
            // std::hash specializations follow the namespace close. The bodies are
            // include-free; their std headers live in the unconditional include set above.
            //
            // §11.1 NetException + the BasicLang::String alias FIRST: UNCONDITIONAL in both
            // modes — the typed-catch ladder's trigger is source-level (any .NET-typed
            // Catch), not surface-level, so the declaration must always exist
            // (split-mode counterpart: EmitRuntimeHeader in CppCodeGenerator.Split.cs). It
            // precedes the BCL bodies because the Decimal runtime THROWS it (division by zero).
            SpliceRuntimeSource(CppNetExceptionRuntime.Source);
            // Arrays are handles to shared storage (.NET reference semantics) — see CppArrayRuntime.
            SpliceRuntimeSource(CppArrayRuntime.Source);
            SpliceRuntimeSource(CppBclRuntime.BclBody);
            SpliceRuntimeSource(CppDecimalRuntime.DecimalBody);

            // Checked integral `\` / `Mod` (throws NetException, so AFTER it). UNCONDITIONAL
            // in both modes (split-mode counterpart: EmitRuntimeHeader in CppCodeGenerator.Split.cs).
            SpliceRuntimeSource(CppIntegerDivisionRuntime.Source);

            // The type keywords' Shared members (String.Format, Integer.Parse, …) — after the
            // NetException they throw and the BCL body's FormatDouble they use. ON DEMAND, in
            // both modes (split-mode counterpart: EmitRuntimeHeader in CppCodeGenerator.Split.cs):
            // a program naming no row carries none of it.
            if (PrimitiveStaticSurface.IsUsedBy(module))
                SpliceRuntimeSource(CppPrimitiveStaticsRuntime.Source);

            // D-P7 NetRef (P2a-2 flip): UNCONDITIONAL in both modes — ManagedOwned
            // declaration positions lower to BasicLang::NetRef even with an empty surface,
            // so the type must always exist. Include-guarded and self-including; shared
            // verbatim with blnet_runtime.hpp (single definition).
            SpliceRuntimeSource(CppNetRefRuntime.GuardedSource);

            // ADR-0015: the object model (BasicLang::New / Self / Construct). ON DEMAND, for a
            // module that declares a class, so a program without one emits byte-identically
            // (split-mode counterpart: EmitRuntimeHeader in CppCodeGenerator.Split.cs — keep in sync).
            if (DeclaresClass(module))
                SpliceRuntimeSource(CppObjectModelRuntime.Source);

            // #151: BasicLang::Exception + the ThrownException carrier, AFTER the object model
            // (Construct) and NetException (its base). ON DEMAND, for a module that declares an
            // exception class (split-mode counterpart: EmitRuntimeHeader in CppCodeGenerator.Split.cs
            // — keep in sync), so a program without one emits byte-identically.
            if (DeclaresExceptionClass(module))
                SpliceRuntimeSource(CppExceptionRuntime.Source);

            // ON DEMAND, in both modes (keep in sync with EmitRuntimeHeader in CppCodeGenerator.Split.cs).
            if (DeclaresEvent(module))
                SpliceRuntimeSource(CppEventRuntime.Source);

            // P2a-2 Task 7a: the boundary includes, ONLY for a surface-drawing module —
            // AFTER the splices, honoring blnet_marshal.hpp's include-order contract (the
            // P1 BCL splices above put BasicLang::DateTime et al. in scope first).
            EmitNetBoundaryIncludes();
        }

        /// <summary>
        /// True when the module references List/Dictionary/HashSet anywhere in a function's
        /// return type, parameters, locals, or a class field type (including nested generic
        /// arguments and array element types). Also scans IRNewObject class names inside
        /// function bodies as a fallback, since a `Dim l As New List(...)` temporary/local may
        /// not always carry the collection type on its declared local. Drives emission of the
        /// wrapper runtime preamble and the extra std headers it needs.
        /// </summary>
        private static bool ModuleUsesCollections(IRModule module)
        {
            bool IsColl(TypeInfo t)
            {
                if (t == null) return false;
                // Deliberately NOT marker-guarded (§8.5), unlike MapType/BareCollectionType/
                // IsCollectionType/GetDefaultValue: this decides only whether to SPLICE the
                // collection runtime preamble, so a handle-represented List(Of Integer)
                // answering true costs an unused preamble, never a wild pointer. Guarding it
                // would be a behaviour change with no failure mode behind it, and the preamble
                // is emitted unconditionally often enough that a false positive is invisible.
                // Case-insensitive: BasicLang is VB-style and TypeInfo.Name preserves source
                // casing, so `list`/`LIST` must match the same as `List`.
                if (string.Equals(t.Name, "List", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(t.Name, "Dictionary", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(t.Name, "HashSet", StringComparison.OrdinalIgnoreCase)) return true;
                if (t.GenericArguments != null && t.GenericArguments.Any(IsColl)) return true;
                return IsColl(t.ElementType);
            }

            // Every type-bearing position in the module (functions, GLOBALS, class
            // members, interfaces) via the shared walker — keep in sync with
            // ForeignFeatureChecker / CppCapabilityChecker. Previously this missed
            // module.GlobalVariables, so a file-scope `Dim g As List(Of Integer)`
            // emitted `BasicLang::List<...> g;` with no runtime preamble (broken C++).
            if (ModuleTypeWalker.AllTypes(module).Any(IsColl)) return true;

            // Fallback: `New List(...)` construction in a function body (a temporary/
            // local may not carry the collection type on its declared local).
            foreach (var f in module.Functions)
                foreach (var block in f.Blocks)
                    foreach (var instr in block.Instructions)
                        if (instr is IRNewObject no
                            && (no.ClassName == "List" || no.ClassName == "Dictionary" || no.ClassName == "HashSet"))
                            return true;

            return false;
        }

        /// <summary>
        /// Runtime support types for async (synchronous Task&lt;T&gt; emulation - type-correct,
        /// no scheduler) and iterators (C++20 coroutine Generator&lt;T&gt;).
        /// </summary>
        private void EmitRuntimePreamble(bool hasAsync, bool hasIterators, bool usesCollections)
        {
            // Only open the async/iterator namespace when there is something to put in it;
            // otherwise a collections-only module would emit an empty `namespace BasicLang { }`.
            if (hasAsync || hasIterators)
            {
                WriteLine("namespace BasicLang {");
                if (hasAsync)
                    SpliceRuntimeSource(CppRuntimeSources.TaskEmulation);
                if (hasIterators)
                    SpliceRuntimeSource(CppRuntimeSources.GeneratorCoroutine);
                WriteLine("}");
                WriteLine();
            }

            // The collections runtime opens its OWN `namespace BasicLang { … }`, so it is
            // emitted OUTSIDE the block just closed above (a sibling namespace re-open) to
            // avoid double-nesting into BasicLang::BasicLang::List.
            if (usesCollections)
                SpliceRuntimeSource(CppCollectionsRuntime.Source);
        }

        /// <summary>
        /// Emit a pre-indented runtime source const line-by-line through WriteLine (indent
        /// level must be 0: the consts carry their own indentation).
        /// </summary>
        private void SpliceRuntimeSource(string source)
        {
            foreach (var line in source.Split('\n'))
                WriteLine(line.TrimEnd('\r'));
        }

        /// <summary>
        /// Return type for a function signature: iterators return BasicLang::Generator&lt;T&gt;,
        /// async functions return BasicLang::Task&lt;T&gt; (wrapping bare declared types).
        /// </summary>
        private string MapReturnType(IRFunction function)
        {
            if (function.IsIterator)
            {
                var element = (function.ReturnType?.GenericArguments != null && function.ReturnType.GenericArguments.Count > 0)
                    ? MapType(function.ReturnType.GenericArguments[0])
                    : "int32_t";
                return $"BasicLang::Generator<{element}>";
            }

            var mapped = MapType(function.ReturnType);
            if (function.IsAsync && !mapped.StartsWith("BasicLang::Task<"))
                return mapped == "void" ? "BasicLang::Task<void>" : $"BasicLang::Task<{mapped}>";
            return mapped;
        }

        private void GenerateEnum(IREnum irEnum)
        {
            var enumName = SanitizeName(irEnum.Name);

            // Use C++11 enum class for type safety
            var underlyingType = "";
            if (irEnum.UnderlyingType != null && irEnum.UnderlyingType.Name != "Int32")
            {
                underlyingType = " : " + MapType(irEnum.UnderlyingType);
            }

            WriteLine($"enum class {enumName}{underlyingType}");
            WriteLine("{");
            Indent();

            for (int i = 0; i < irEnum.Members.Count; i++)
            {
                var member = irEnum.Members[i];
                var comma = i < irEnum.Members.Count - 1 ? "," : "";
                // Invariant: under a culture whose NegativeSign is U+2212 (sv-SE, nb-NO, …) a bare
                // interpolation emitted `Back = −1`, which is not C++. See CppFloatLiteral.
                var value = member.Value != null
                    ? $" = {Convert.ToString(member.Value, CultureInfo.InvariantCulture)}"
                    : "";
                WriteLine($"{SanitizeName(member.Name)}{value}{comma}");
            }

            Unindent();
            WriteLine("};");
        }

        private void GenerateDelegate(IRDelegate irDelegate)
        {
            var delegateName = SanitizeName(irDelegate.Name);
            var returnType = MapType(irDelegate.ReturnType);
            // The resolved parameter type when the IR builder has it (#187), as the C# and MSIL
            // backends already prefer: a class parameter by NAME mapped to a value `Widget`.
            var paramTypes = string.Join(", ",
                irDelegate.Parameters.Select(p =>
                    (p.Type != null ? MapType(p.Type) : MapTypeName(p.TypeName)) + (p.IsByRef ? "&" : "")));

            // Use std::function for delegate types
            WriteLine($"using {delegateName} = std::function<{returnType}({paramTypes})>;");
        }

        /// <summary>
        /// "template &lt;typename T, typename U&gt;" prefix line, or null when not generic.
        /// </summary>
        private string TemplatePrefix(List<string> genericParams)
        {
            if (genericParams == null || genericParams.Count == 0)
                return null;
            return "template <" + string.Join(", ", genericParams.Select(p => $"typename {SanitizeName(p)}")) + ">";
        }

        /// <summary>
        /// C++ type mapping with template and reference-semantics support:
        /// - type parameters stay bare (T)
        /// - generic instantiations map recursively (Pair(Of Integer) -> Pair&lt;int32_t&gt;)
        /// - class/interface values are std::shared_ptr&lt;T&gt; (BasicLang objects are references)
        /// </summary>
        protected override string MapType(TypeInfo type)
        {
            // ⛔ NOT base.MapType FOR NULL. The shared base answers a null type with the literal
            // string "object" (ICodeGenerator.MapType) — a C# type name, which is correct for
            // the C# backend and is NOT a C++ type. It reached the generated source verbatim as
            // `object t2 = {};` and g++ reported "'object' was not declared in this scope", from
            // a build BasicLang had already reported as successful.
            //
            // MEASURED: an untyped temp is produced for a Console.WriteLine inside a Finally,
            // whose body is emitted twice. It is DEAD either way — every WriteLine renders
            // inline as `cout << …` and no temp is read — so the declaration is noise; but it
            // must at least be VALID noise. "void*" is this backend's own answer for Object
            // (_typeMap["Object"]), which is what the other dead temps in the same function
            // already get.
            if (type == null) return "void*";
            if (type.Kind == TypeKind.TypeParameter) return SanitizeName(type.Name);
            // #140: a closure environment is a class nested in its creator's class (or the holder).
            if (IsEnvironmentClassName(type.Name)) return $"std::shared_ptr<{EnvironmentTypeName(type.Name)}>";

            // P2a-2 Task 9 (spec §8.5) — THE CATEGORY MARKER, TESTED FIRST. ORDER IS THE WHOLE
            // POINT and is pinned by a mutation test
            // (NetCollectionConsumptionTests.TheManagedMarkerMustPrecedeTheArrayAndCollectionBranches):
            // a handle-represented .NET List(Of Integer) has Name == "List" and a .NET Int32()
            // has Kind == Array, so BOTH the collection branch below and the array branch
            // immediately below would claim them — declaring a 64-bit GCHandle as
            // std::shared_ptr<BasicLang::List<int32_t>> / std::vector<int32_t>. That is the WILD
            // POINTER §8.5 exists to prevent: the handle would be dereferenced as a native object
            // pointer. BareCollectionType and IsCollectionType carry the same test for the same
            // reason — the consumer sites (IRIndexerAccess/IRIndexerStore/IRForEach) merely
            // consume whatever declaration this produces, so fixing them alone fixes nothing.
            if (type.NetHandleTypeFullName != null)
                return "BasicLang::NetRef";

            // VB arrays lower to BasicLang::Array<T>: a HANDLE to shared std::vector storage, so
            // an array has .NET's REFERENCE semantics (CppArrayRuntime). They used to lower to a
            // bare std::vector<T> — a VALUE — so `b = a`, passing to a Sub, and `lst.Add(a)` each
            // copied the storage and every write through the copy was lost. Route the element
            // type through the mapper so `Integer` becomes int32_t.
            //
            // A MULTI-DIMENSIONAL array nests one vector per rank, which is the shape
            // ElementLValue already renders (`base[i][j]`); only the OUTERMOST rank is the
            // handle, so the whole array is one shared object. ArrayRank is clamped to at least 1
            // because plenty of synthesized array TypeInfos (LINQ results, .NET element types)
            // carry rank 0 and have always meant a single dimension.
            if (type.Kind == TypeKind.Array && type.ElementType != null)
            {
                var mapped = MapType(type.ElementType);
                var rank = Math.Max(1, type.ArrayRank);
                for (var dimension = 1; dimension < rank; dimension++)
                    mapped = $"std::vector<{mapped}>";
                return $"BasicLang::Array<{mapped}>";
            }
            if (type.Kind == TypeKind.Array || type.Kind == TypeKind.Pointer || type.IsPointer)
                return base.MapType(type);

            // Foreign C++ passthrough type (::-qualified) — emit verbatim, value semantics.
            // A ForeignSuffix (e.g. "::iterator") applies AFTER the <...> instantiation:
            // std::vector(Of Integer)::iterator -> std::vector<int32_t>::iterator.
            if (type.Name != null && type.Name.Contains("::"))
            {
                var suffix = type.ForeignSuffix ?? "";
                if (type.GenericArguments != null && type.GenericArguments.Count > 0)
                    return $"{type.Name}<{string.Join(", ", type.GenericArguments.Select(MapType))}>{suffix}";
                return type.Name + suffix;
            }
            // P2a-2 THE FLIP (spec §11.4 / D-P7): ManagedOwned names are generation-tagged
            // handles at every DECLARATION position — the always-emitted BasicLang::NetRef
            // RAII type. Checked BEFORE the collection/Func branches so composition does the
            // rest with zero extra mapping code: List(Of Regex) recurses to
            // BasicLang::List<BasicLang::NetRef>, Func(Of Regex) to
            // std::function<BasicLang::NetRef()>. Declaration-level only — call lowering is
            // Task 7a. Scoped to REGISTRY names (§12.4): arbitrary resolved .NET types are
            // Unknown to the registry and get their handle form from §8.3's rule later.
            // A user type shadowing one of these names is a checker conflict (rename), so
            // this remap can never capture a user class.
            if (type.Name != null
                && BoundaryTypeRegistry.Categorize(type.Name) == BoundaryTypeCategory.ManagedOwned)
            {
                return "BasicLang::NetRef";
            }

            // Everyday collections -> BasicLang wrappers wrapped in std::shared_ptr. .NET
            // List/Dictionary/HashSet are REFERENCE types: ByVal params alias, `Dim b = a`
            // aliases, field stores alias, and `[=]` lambda capture copies the (shared) pointer.
            // Value semantics (the previous behavior) diverged from .NET and the C# backend.
            // Match case-insensitively (VB-style) but always emit the canonical capitalized name.
            // (BareCollectionType produces the un-wrapped pointee for make_shared/decl of the class.)
            {
                var bareColl = BareCollectionType(type);
                if (bareColl != null)
                    return $"std::shared_ptr<{bareColl}>";
            }

            // IEnumerable(Of T) -> the coroutine generator (iterators are its only producer)
            if (type.Name == "IEnumerable" && type.GenericArguments != null && type.GenericArguments.Count > 0)
                return $"BasicLang::Generator<{MapType(type.GenericArguments[0])}>";

            // Task(Of T) -> synchronous BasicLang::Task<T> emulation
            if (type.Name == "Task")
            {
                if (type.GenericArguments != null && type.GenericArguments.Count > 0)
                    return $"BasicLang::Task<{MapType(type.GenericArguments[0])}>";
                return "BasicLang::Task<void>";
            }

            // .NET delegate types: Func(Of ..., TResult) / Action(Of ...) -> std::function
            if (type.Name == "Func" && type.GenericArguments != null && type.GenericArguments.Count > 0)
            {
                var funcRet = MapType(type.GenericArguments[type.GenericArguments.Count - 1]);
                var funcParams = string.Join(", ",
                    type.GenericArguments.Take(type.GenericArguments.Count - 1).Select(MapType));
                return $"std::function<{funcRet}({funcParams})>";
            }
            if (type.Name == "Action")
            {
                var actionParams = string.Join(", ",
                    (type.GenericArguments ?? new List<TypeInfo>()).Select(MapType));
                return $"std::function<void({actionParams})>";
            }

            // P1 native BCL types (spec §6.2). Keyed off the REGISTRY (not a name list),
            // and checked BEFORE the generator's own _typeMap. Five are value structs;
            // StringBuilder is the ONE reference type (shared_ptr, matching .NET
            // reference semantics).
            if (IsNativeOwnedBclType(type.Name))
            {
                return type.Name.Equals("StringBuilder", StringComparison.OrdinalIgnoreCase)
                    ? "std::shared_ptr<BasicLang::StringBuilder>"
                    : "BasicLang::" + BclCanonicalName(type.Name);
            }

            string bare;
            if (type.GenericArguments != null && type.GenericArguments.Count > 0)
            {
                var baseName = _typeMap.TryGetValue(type.Name, out var mapped) ? mapped : SanitizeName(type.Name);
                var args = string.Join(", ", type.GenericArguments.Select(MapType));
                bare = $"{baseName}<{args}>";
            }
            else if (type.Name != null && _typeMap.ContainsKey(type.Name))
            {
                // Primitive-mapped (String -> std::string, Object -> void*, ...): never wrapped
                return base.MapType(type);
            }
            else
            {
                bare = base.MapType(type);
            }

            if (type.Kind == TypeKind.Class || type.Kind == TypeKind.Interface)
                return $"std::shared_ptr<{bare}>";
            return bare;
        }

        /// <summary>
        /// The bare (un-shared_ptr-wrapped) C++ wrapper type for a BasicLang collection —
        /// <c>BasicLang::List&lt;T&gt;</c> / <c>BasicLang::Dictionary&lt;K,V&gt;</c> /
        /// <c>BasicLang::HashSet&lt;T&gt;</c> — or <c>null</c> when <paramref name="type"/> is
        /// not one of those collections. This is the pointee type: <see cref="MapType"/> wraps
        /// it in <c>std::shared_ptr&lt;…&gt;</c> (reference semantics), while
        /// <c>make_shared&lt;pointee&gt;</c> and forward-decls need it un-wrapped. Case-insensitive
        /// (VB-style); always emits the canonical capitalized name. Nested generic arguments
        /// recurse through <see cref="MapType"/> so e.g. a List(Of List(Of Integer)) element is a
        /// <c>std::shared_ptr&lt;BasicLang::List&lt;int32_t&gt;&gt;</c>.
        /// </summary>
        private string BareCollectionType(TypeInfo type)
        {
            if (type?.Name == null) return null;
            // §8.5's category marker, tested BEFORE the name tests. A handle-represented .NET
            // List(Of Integer) is spelled "List" and would otherwise produce the pointee type of
            // a native collection that does not exist — see MapType for the full rationale.
            if (type.NetHandleTypeFullName != null) return null;
            if (string.Equals(type.Name, "List", StringComparison.OrdinalIgnoreCase) && type.GenericArguments?.Count > 0)
                return $"BasicLang::List<{MapType(type.GenericArguments[0])}>";
            if (string.Equals(type.Name, "Dictionary", StringComparison.OrdinalIgnoreCase) && type.GenericArguments?.Count > 1)
                return $"BasicLang::Dictionary<{MapType(type.GenericArguments[0])}, {MapType(type.GenericArguments[1])}>";
            if (string.Equals(type.Name, "HashSet", StringComparison.OrdinalIgnoreCase) && type.GenericArguments?.Count > 0)
                return $"BasicLang::HashSet<{MapType(type.GenericArguments[0])}>";
            return null;
        }

        /// <summary>
        /// True when <paramref name="type"/> is a BasicLang collection (List/Dictionary/HashSet),
        /// which the C++ backend lowers as <c>std::shared_ptr</c> (reference semantics). Used to
        /// select <c>-&gt;</c> member access, pointer-deref indexing/iteration, and null defaults.
        /// Case-insensitive (VB-style).
        /// </summary>
        private static bool IsCollectionType(TypeInfo type)
        {
            // §8.5's category marker, tested BEFORE the name tests: a handle-represented .NET
            // collection is NOT a native shared_ptr collection, so it must not get -> member
            // access, pointer-deref indexing, range-for iteration or a nullptr default. See
            // MapType for why deciding this by name is the wild pointer.
            if (type?.NetHandleTypeFullName != null) return false;
            var n = type?.Name;
            return n != null
                && (string.Equals(n, "List", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(n, "Dictionary", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(n, "HashSet", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// True when <paramref name="typeName"/> is a NativeOwned P1 BCL type per the
        /// boundary registry (spec §6.2) — DateTime, TimeSpan, Guid, StringBuilder,
        /// Decimal, DateTimeOffset. Keyed off the registry (never a local name list) so
        /// the registry stays the single source of truth for every branch below;
        /// CppCapabilityChecker gates the same set, member by member, against
        /// <see cref="NativeBclSurface"/>.
        /// </summary>
        private static bool IsNativeOwnedBclType(string typeName) =>
            typeName != null
            && BoundaryTypeRegistry.Categorize(typeName) == BoundaryTypeCategory.NativeOwned;

        /// <summary>
        /// True for the BL integral type names (the family the C++ backend lowers to
        /// intN_t/uintN_t). Used by the P1 Decimal cast lowering to pick the EXACT
        /// integer ctor over the lossy 15-digit double route — and by
        /// <see cref="CppCapabilityChecker"/>'s conversion gate, which must accept
        /// EXACTLY the set this lowering handles. Shared deliberately: two copies could
        /// drift into a gate that admits a conversion the generator cannot emit.
        /// </summary>
        internal static bool IsIntegralTypeName(string typeName) =>
            typeName != null && typeName.ToLowerInvariant() is
                "byte" or "ubyte" or "sbyte" or "short" or "ushort"
                or "integer" or "uinteger" or "long" or "ulong";

        /// <summary>
        /// Canonical C++ spelling of a P1 native BCL type name (BasicLang is
        /// case-insensitive, so `datetime` must emit as `DateTime`). Only called for
        /// names the registry categorizes NativeOwned; passthrough via SanitizeName is
        /// the defensive fallback for any future registry addition.
        /// </summary>
        private string BclCanonicalName(string typeName) => typeName.ToLowerInvariant() switch
        {
            "datetime" => "DateTime",
            "timespan" => "TimeSpan",
            "guid" => "Guid",
            "decimal" => "Decimal",
            "datetimeoffset" => "DateTimeOffset",
            "stringbuilder" => "StringBuilder",
            _ => SanitizeName(typeName)
        };

        /// <summary>
        /// References to __lambda_N functions render as inline C++ lambda expressions
        /// (mirrors the C# backend's inlining at use sites - CSharpBackend.cs).
        /// </summary>
        protected override string GetValueName(IRValue value)
        {
            // Inside RenderGuard, an un-emitted guard node renders as its expression (see there).
            if (_guardNodes != null && value is not IRVariable && value is not IRConstant
                && _guardNodes.Contains(value))
                return RenderInline(value);
            return GetValueNameCore(value);
        }

        private string GetValueNameCore(IRValue value)
        {
            // ⭐ ADR-0015 D3: `Me` used as a VALUE — an argument, a return, a Dim or assignment, a
            // field store, a collection add, a cast operand — is the OWNING shared_ptr, never the
            // raw `this`, which converts to no shared_ptr at all ("no viable conversion from
            // 'Node *' to 'std::shared_ptr<Node>'", every such use, C++ only). Value by DEFAULT:
            // exactly two contexts keep `this`, and they ask for it by name — a member receiver
            // (ReceiverName) and an Is/IsNot operand (IdentityText).
            if (IsSelfReference(value) && _emittingClass is { IsStruct: false })
                return "BasicLang::Self(this)";

            // #230: a Structure's `Me` is the VALUE `*this` — never shared, never a pointer. As a
            // value it copies (`Dim c As P = Me`), as a receiver it is the storage itself.
            if (IsSelfReference(value) && _emittingClass is { IsStruct: true })
                return "(*this)";

            if (value is IRVariable v && v.Name != null && v.Name.StartsWith("__lambda_"))
            {
                var lambdaFunc = _module?.Functions.FirstOrDefault(f => f.Name == v.Name && f.IsLambda);
                if (lambdaFunc != null)
                    return GenerateLambdaExpression(lambdaFunc);
            }

            // A foreign ::-qualified instance method call has no valid C++ temp type,
            // so anything consuming its value renders the call inline as an expression
            // (this is how m.foo().bar() and any foreign-result use stay opaque).
            if (value is IRInstanceMethodCall foreignCall && foreignCall.Type?.Kind == TypeKind.Foreign)
                return RenderForeignMethodCall(foreignCall);

            // A foreign ::-qualified data-member READ (c.field) is opaque the same way:
            // its result is a synthetic "T::field" pseudo-type, never a real C++ temp, so
            // it is rendered inline wherever consumed (Dim x = c.field -> auto x = c.field).
            if (value is IRFieldAccess foreignField && foreignField.Type?.Kind == TypeKind.Foreign)
                return RenderForeignFieldAccess(foreignField);

            // A foreign ::-qualified FREE-FUNCTION call (mathlib::freeAdd(3,4), ::globalFn(x))
            // is opaque like a foreign instance call: no valid C++ temp type, so it is rendered
            // inline (verbatim '::' name, bypassing SanitizeName) at each use site.
            if (value is IRCall foreignFreeCall && foreignFreeCall.Type?.Kind == TypeKind.Foreign)
                return RenderForeignFreeCall(foreignFreeCall);

            // A foreign ::-qualified GLOBAL/CONSTANT read is an IRVariable whose Foreign type
            // name is a verbatim C++ scope path (mathlib::kAnswer, ::kMax). Emit it verbatim —
            // SanitizeName would strip the '::' to "mathlibkAnswer". (A foreign LOCAL such as
            // `Dim m As std::mutex` has a plain name WITHOUT '::' and is unaffected by this.)
            if (value is IRVariable foreignGlobal && foreignGlobal.Type?.Kind == TypeKind.Foreign
                && foreignGlobal.Name != null && foreignGlobal.Name.Contains("::"))
                return foreignGlobal.Name;

            // #208: a bare name that is an INHERITED Shared field of a base with a type initializer
            // (see InheritedStaticGuard) — as a value and as a destination alike.
            if (value is not IRConstant && !string.IsNullOrEmpty(value?.Name)
                && (value is IRVariable || IsNamedDestination(value))
                && InheritedStaticGuard(value.Name) is string guardedBare)
                return guardedBare;

            // The IRBuilder names result values after their assignment target (an IRAwait
            // named "x" for `Dim x = Await ...`, an IRBinaryOp named "total" for
            // `total = total + i`). The base implementation ignores .Name for
            // non-variables and invents a fresh temp, which both loses the assignment
            // and references an undeclared identifier. Honor the destination name.
            if (value != null && !(value is IRVariable) && !(value is IRConstant)
                && IsNamedDestination(value)
                && !_valueNames.ContainsKey(value))
            {
                var name = SanitizeName(value.Name);
                _valueNames[value] = name;
                return name;
            }

            return base.GetValueName(value);
        }

        /// <summary>
        /// Render a lambda IRFunction as an inline C++ lambda: [=](params) -> ret { body }.
        /// The statement visitors write through _output, so the body is rendered into a
        /// temporary buffer while the surrounding function's emit state is saved/restored.
        /// </summary>
        private string GenerateLambdaExpression(IRFunction lambda)
        {
            var savedOutput = _output;
            var savedFunction = _currentFunction;
            var savedIndent = _indentLevel;
            var savedTempCounter = _tempCounter;
            var savedNames = new Dictionary<IRValue, string>(_valueNames);
            var savedDeclared = new HashSet<string>(_declaredIdentifiers, StringComparer.OrdinalIgnoreCase);
            var savedTemps = new HashSet<IRValue>(_allTemporaries);
            var savedCatchMessageAccesses = new HashSet<IRValue>(_catchMessageAccesses);
            var savedCatchScope = new List<string>(_catchVariablesInScope);
            var savedSuppress = _suppressLineDirectives;
            // ⛔ A lambda body is its OWN C++ function scope, so none of the enclosing region's
            // emit state applies inside it: its labels are the lambda's (no `_nex`/`_fex` copy
            // suffix, no enclosing region to jump out of) and it leaves no enclosing Finally.
            // MEASURED before this was reset (#189): a Try inside a lambda written in a Catch
            // defined `try1_end_nex:` and jumped to `try1_end` — "use of undeclared label" — and a
            // lambda written inside a Try/Finally wrapped each of its own exits in a copy of the
            // enclosing Finally.
            var savedSuffix = _regionLabelSuffix;
            var savedRegionBlocks = _currentRegionBlocks;
            var savedOpenRegions = _openRegions;
            var savedFinallyFrames = new List<(IRTryCatch Try, HashSet<BasicBlock> Owned)>(_finallyFrames);

            try
            {
                _output = new StringBuilder();
                _indentLevel = 0;
                _regionLabelSuffix = "";
                _currentRegionBlocks = null;
            _openRegions = new();
                _finallyFrames.Clear();
                // A #line directive inside an inlined lambda body would land mid-expression
                // and break the compile — suppress for the whole capture (nesting-safe).
                _suppressLineDirectives = true;

                // #189: the enclosing catch variables this lambda reads, each taken by an
                // init-capture (see CatchVariableCapture). They are the only catch variables in
                // scope inside the body, so a lambda nested in this one sees them too.
                var capturedCatch = CapturedCatchVariables(lambda);
                _catchVariablesInScope.Clear();
                _catchVariablesInScope.AddRange(capturedCatch);
                var captures = string.Concat(capturedCatch.Select(n => ", " + CatchVariableCapture(n)));

                var ps = string.Join(", ",
                    lambda.Parameters.Select(p => $"{MapType(p.Type)} {SanitizeName(p.Name)}"));
                var ret = MapType(lambda.ReturnType);
                var header = ret == "void" ? $"[={captures}]({ps})" : $"[={captures}]({ps}) -> {ret}";

                _output.Append(header);
                _output.Append(" {\n");
                _indentLevel = 1;

                _currentFunction = lambda;
                InitializeFunctionContext(lambda, capturedCatch);
                DeclareLocalsAndTemporaries(lambda);
                GenerateFunctionBody(lambda);

                _output.Append('}');
                return _output.ToString();
            }
            finally
            {
                _output = savedOutput;
                _suppressLineDirectives = savedSuppress;
                _currentFunction = savedFunction;
                _indentLevel = savedIndent;
                _tempCounter = savedTempCounter;
                _valueNames.Clear();
                foreach (var kv in savedNames) _valueNames[kv.Key] = kv.Value;
                _declaredIdentifiers.Clear();
                foreach (var d in savedDeclared) _declaredIdentifiers.Add(d);
                _allTemporaries.Clear();
                foreach (var t in savedTemps) _allTemporaries.Add(t);
                _catchMessageAccesses.Clear();
                foreach (var t in savedCatchMessageAccesses) _catchMessageAccesses.Add(t);
                _catchVariablesInScope.Clear();
                _catchVariablesInScope.AddRange(savedCatchScope);
                _regionLabelSuffix = savedSuffix;
                _currentRegionBlocks = savedRegionBlocks;
                _openRegions = savedOpenRegions;
                _finallyFrames.Clear();
                _finallyFrames.AddRange(savedFinallyFrames);
            }
        }

        /// <summary>
        /// The <c>Owner::</c> qualifier when <paramref name="receiver"/> NAMES A USER CLASS rather
        /// than holding an instance of one, else null — the C++ spelling of a <c>Shared</c> access.
        ///
        /// <para>⛔ Without this, every qualified access treated the class name as an object.
        /// <c>Box.K</c> emitted <c>Box-&gt;K</c> ("'Box' does not refer to a value"),
        /// <c>Box.K = 5</c> emitted <c>Box-&gt;K = 5</c> ("cannot use arrow operator on a type"),
        /// and the file did not compile. The class DECLARATION was already correct —
        /// <c>static int32_t K;</c> — so only the use site was ever wrong.</para>
        ///
        /// <para>⚠ It resolves to the DECLARING class, walking bases, for the same reason the
        /// JavaScript backend's <c>MemberReference</c> does: that is the class the member actually
        /// belongs to. C++ would accept the written name for a read through inheritance, but not
        /// for a member the derived class does not declare.</para>
        ///
        /// <para>⚠ A DECLARED LOCAL SHADOWING THE TYPE NAME WINS, matching the
        /// <c>IsNativeOwnedBclType</c> arm in <see cref="Visit(IRFieldAccess)"/>: <c>Dim Box As
        /// Integer</c> beside <c>Class Box</c> must read the local.</para>
        /// </summary>
        private string StaticMemberQualifier(IRValue receiver, string memberName)
        {
            if (receiver is not IRVariable v || string.IsNullOrEmpty(v.Name)) return null;
            if (_declaredIdentifiers.Contains(v.Name)) return null;

            var owner = DeclaringClassOfStaticMember(v.Name, memberName);
            return owner == null ? null : $"{SanitizeName(owner)}::";
        }

        // =========================================================================================
        // ⭐ #208: VB's type-initializer timing at a Shared FIELD access. C++ cannot attach code to a
        // static data member, so the ACCESS runs the owning class's once-guarded `blTypeInit_()`
        // first: `(C::blTypeInit_(), C::F)`. The built-in comma operator yields its right operand
        // as an LVALUE (and a `void` left operand rules out any overloaded comma), so the same
        // spelling serves a read, a store, `C.F += 1`, a ByRef argument and an array element. A
        // store `(…, C::F) = v` evaluates `v` FIRST (C++17 sequences an assignment's right side
        // before its left), as .NET runs the initializer at the store itself.
        //
        // ⚠ Only a class WITH a type initializer is affected — every other access is spelled
        // exactly as before. The class's own members are not guarded here: each of its entry
        // points (ctor_, Shared method, Shared accessor) already ran the initializer, which is why
        // a bare own-field reference needs nothing; an INHERITED one does (InheritedStaticGuard).
        // =========================================================================================

        /// <summary>#208: <paramref name="access"/> (a qualified Shared member) through its owner's
        /// type-initializer guard, or unchanged when that owner has none.</summary>
        private string TypeInitGuarded(IRValue receiver, string memberName, string access) =>
            StaticOwnerWithTypeInitializer(receiver, memberName) is { } owner
                ? $"({SanitizeName(owner.Name)}::blTypeInit_(), {access})"
                : access;

        /// <summary>#208: the guarded lvalue of a qualified Shared field whose owner has a type
        /// initializer, else null (the caller's own spelling stands).</summary>
        private string GuardedStaticLValue(IRValue receiver, string memberName) =>
            StaticOwnerWithTypeInitializer(receiver, memberName) is { } owner
                ? $"({SanitizeName(owner.Name)}::blTypeInit_(), {SanitizeName(owner.Name)}::{SanitizeName(memberName)})"
                : null;

        /// <summary>#208: the class DECLARING the Shared member that <c>receiver.member</c> names
        /// through a class name (<see cref="StaticMemberQualifier"/>'s resolution), when that class
        /// has a type initializer; else null.</summary>
        private IRClass StaticOwnerWithTypeInitializer(IRValue receiver, string memberName)
        {
            if (StaticMemberQualifier(receiver, memberName) == null) return null;
            var ownerName = DeclaringClassOfStaticMember(((IRVariable)receiver).Name, memberName);
            return ownerName != null && _module.Classes.TryGetValue(ownerName, out var owner)
                   && owner?.TypeInitializer != null
                ? owner
                : null;
        }

        /// <summary>
        /// #208: a BARE name inside a member of the class being emitted that resolves to a Shared
        /// field (or auto-property) declared by a BASE class with a type initializer — guarded, as
        /// <c>(Base::blTypeInit_(), Base::B)</c>; else null. The emitting class's entry points ran
        /// only its OWN initializer, so a derived Shared method reading <c>B</c> would otherwise see
        /// the base's field before the base's initializer ran. The first declaration of the name
        /// walking up from the emitting class decides; a parameter or local of that name wins.
        /// </summary>
        private string InheritedStaticGuard(string rawName)
        {
            var emitting = _emittingClass;
            if (emitting == null || _module?.Classes == null || string.IsNullOrEmpty(rawName)) return null;
            if (_currentFunction != null
                && ((_currentFunction.Parameters?.Any(p => string.Equals(p.Name, rawName, StringComparison.OrdinalIgnoreCase)) ?? false)
                    || (_currentFunction.LocalVariables?.Any(l => string.Equals(l.Name, rawName, StringComparison.OrdinalIgnoreCase)) ?? false)))
                return null;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var cls = emitting; cls != null && seen.Add(cls.Name); )
            {
                var field = cls.Fields?.FirstOrDefault(f => string.Equals(f?.Name, rawName, StringComparison.OrdinalIgnoreCase));
                var prop = cls.Properties?.FirstOrDefault(p => string.Equals(p?.Name, rawName, StringComparison.OrdinalIgnoreCase));
                if (field != null || prop != null)
                {
                    var isStaticStorage = field != null ? field.IsStatic : prop.IsStatic && !prop.IsAccessorBacked;
                    if (!isStaticStorage || ReferenceEquals(cls, emitting) || cls.TypeInitializer == null) return null;
                    var owner = SanitizeName(cls.Name);
                    return $"({owner}::blTypeInit_(), {owner}::{SanitizeName(rawName)})";
                }
                if (string.IsNullOrEmpty(cls.BaseClass) || !_module.Classes.TryGetValue(cls.BaseClass, out var next)
                    || ReferenceEquals(next, cls))
                    break;
                cls = next;
            }
            return null;
        }

        /// <summary>
        /// A member access that must go through a property's ACCESSORS: <c>Accessor</c> is what
        /// the member is reached through — <c>"Box::"</c> for a Shared property, else the
        /// receiver and its access operator — and <c>Name</c> is the property's DECLARED name,
        /// ready for a <c>get_</c>/<c>set_</c> prefix.
        /// </summary>
        private sealed record AccessorProperty(string Accessor, string Name);

        /// <summary>
        /// Resolves <c>receiver.member</c> to a property whose value lives behind its accessors,
        /// or null when the member is storage (a field, or a plain auto-property — which keeps a
        /// data member of its own name, see <see cref="GenerateProperty"/>).
        ///
        /// <para>⛔ THE IR CARRIES A PROPERTY READ AS A FIELD READ. <c>b.Count</c> and a bare
        /// <c>Count</c> inside the class both arrive as an <see cref="IRFieldAccess"/> by NAME,
        /// and a write as an <see cref="IRFieldStore"/>. For a property with a Get/Set body the
        /// class has no member of that name — only <c>get_Count()</c> — so every such program
        /// failed with "no member named 'Count'" on this backend alone (task #148). The same
        /// holds for an Overridable one, whose value must come from the DERIVED accessor, and
        /// for any property reached through an INTERFACE, which declares accessors and no
        /// storage.</para>
        /// </summary>
        private AccessorProperty AccessorPropertyOf(IRValue receiver, string member)
        {
            if (receiver == null || string.IsNullOrEmpty(member) || _module == null) return null;

            // A Shared property through the class name: `Box.K`.
            if (receiver is IRVariable typeName && !string.IsNullOrEmpty(typeName.Name)
                && !_declaredIdentifiers.Contains(typeName.Name)
                && FindClassProperty(typeName.Name, member) is { } shared && shared.prop.IsStatic)
            {
                return shared.prop.IsAccessorBacked
                    ? new AccessorProperty($"{SanitizeName(shared.owner.Name)}::", SanitizeName(shared.prop.Name))
                    : null;
            }

            // ⛔ `Me` IS RESOLVED AGAINST THE CLASS BEING EMITTED, NEVER ITS IR TYPE. IRBuilder
            // caches one `Me` variable (GetOrCreateVariable) and hands it to every later class,
            // so inside the SECOND class's method `Me` is typed as the FIRST — measured: with an
            // Animal declared above Counter, Counter.Probe's bare `V` resolved against Animal,
            // found no property, and fell back to `this->V`.
            var receiverType = receiver is IRVariable { Name: var self }
                               && (string.Equals(self, "Me", StringComparison.OrdinalIgnoreCase) || self == "this")
                               && _emittingClass != null
                ? _emittingClass.Name
                : receiver.Type?.Name;
            if (string.IsNullOrEmpty(receiverType)) return null;

            if (FindClassProperty(receiverType, member) is { } found)
            {
                if (!found.prop.IsAccessorBacked) return null;
                // #230: a Structure's accessor runs on the storage it was reached through.
                var accessor = found.prop.IsStatic
                    ? $"{SanitizeName(found.owner.Name)}::"
                    : (StructPlaceLValue(receiver) ?? ReceiverName(receiver)) + MemberAccessOp(receiver);
                return new AccessorProperty(accessor, SanitizeName(found.prop.Name));
            }

            if (FindInterfaceProperty(receiverType, member) is { } declared)
                return new AccessorProperty(ReceiverName(receiver) + MemberAccessOp(receiver), SanitizeName(declared.Name));

            return null;
        }

        /// <summary>
        /// True when <c>receiver.member</c> is <c>Me.P</c> for a ReadOnly AUTO-property DECLARED
        /// by the class being emitted — the front end's one writable shape of it (a constructor of
        /// the declaring class). Its storage is the data member <see cref="GenerateProperty"/>
        /// keeps, and inside the declaring class <c>this-&gt;P</c> names that class's own member
        /// even when a derived class re-declares one.
        /// </summary>
        private bool IsReadOnlyAutoPropertyOfEmittingClass(IRValue receiver, string member)
        {
            if (_emittingClass == null || string.IsNullOrEmpty(member)
                || receiver is not IRVariable { Name: var self }
                || !(string.Equals(self, "Me", StringComparison.OrdinalIgnoreCase) || self == "this"))
                return false;

            var prop = (_emittingClass.Properties ?? new List<IRProperty>())
                .FirstOrDefault(p => string.Equals(p?.Name, member, StringComparison.OrdinalIgnoreCase));
            return prop != null && prop.IsReadOnly && !prop.IsStatic
                   && prop.Getter == null && prop.Setter == null;
        }

        /// <summary>The property <paramref name="member"/> reachable from class <paramref name="typeName"/>, walking bases.</summary>
        private (IRClass owner, IRProperty prop)? FindClassProperty(string typeName, string member)
        {
            if (_module?.Classes == null) return null;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (!string.IsNullOrEmpty(typeName) && seen.Add(typeName)
                   && _module.Classes.TryGetValue(typeName, out var cls) && cls != null)
            {
                foreach (var p in cls.Properties ?? new List<IRProperty>())
                    if (string.Equals(p?.Name, member, StringComparison.OrdinalIgnoreCase))
                        return (cls, p);
                // A field of that name further down the chain is storage; stop at it.
                if ((cls.Fields ?? new List<IRField>()).Any(f => string.Equals(f?.Name, member, StringComparison.OrdinalIgnoreCase)))
                    return null;
                typeName = cls.BaseClass;
            }
            return null;
        }

        /// <summary>The property <paramref name="member"/> declared by interface <paramref name="typeName"/> or one it extends.</summary>
        private IRInterfaceProperty FindInterfaceProperty(string typeName, string member)
        {
            if (_module?.Interfaces == null) return null;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<string>();
            pending.Push(typeName);
            while (pending.Count > 0)
            {
                var name = pending.Pop();
                if (string.IsNullOrEmpty(name) || !seen.Add(name)
                    || !_module.Interfaces.TryGetValue(name, out var iface) || iface == null) continue;
                foreach (var p in iface.Properties ?? new List<IRInterfaceProperty>())
                    if (string.Equals(p?.Name, member, StringComparison.OrdinalIgnoreCase))
                        return p;
                foreach (var b in iface.BaseInterfaces ?? new List<string>())
                    pending.Push(b);
            }
            return null;
        }

        /// <summary>
        /// The class that DECLARES a STATIC field, property or event <paramref name="member"/>
        /// reachable from <paramref name="typeName"/> (walking bases), else null.
        /// </summary>
        private string DeclaringClassOfStaticMember(string typeName, string member)
        {
            if (string.IsNullOrEmpty(typeName) || string.IsNullOrEmpty(member)
                || _module?.Classes == null) return null;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (!string.IsNullOrEmpty(typeName) && seen.Add(typeName)
                   && _module.Classes.TryGetValue(typeName, out var cls) && cls != null)
            {
                foreach (var f in cls.Fields ?? new List<IRField>())
                    if (f?.Name != null && f.IsStatic
                        && string.Equals(f.Name, member, StringComparison.OrdinalIgnoreCase))
                        return cls.Name;
                foreach (var p in cls.Properties ?? new List<IRProperty>())
                    if (p?.Name != null && p.IsStatic
                        && string.Equals(p.Name, member, StringComparison.OrdinalIgnoreCase))
                        return cls.Name;

                typeName = cls.BaseClass;
            }
            return null;
        }

        /// <summary>
        /// The class that DECLARES a STATIC method <paramref name="method"/> reachable from
        /// <paramref name="typeName"/> (walking bases), else null.
        /// </summary>
        private string DeclaringClassOfStaticMethod(string typeName, string method)
        {
            if (string.IsNullOrEmpty(typeName) || string.IsNullOrEmpty(method)
                || _module?.Classes == null) return null;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (!string.IsNullOrEmpty(typeName) && seen.Add(typeName)
                   && _module.Classes.TryGetValue(typeName, out var cls) && cls != null)
            {
                foreach (var m in cls.Methods ?? new List<IRMethod>())
                    if (m?.Name != null && m.IsStatic
                        && string.Equals(m.Name, method, StringComparison.OrdinalIgnoreCase))
                        return cls.Name;

                typeName = cls.BaseClass;
            }
            return null;
        }

        /// <summary>Member access operator for an object value: -> for shared_ptr objects and
        /// the raw `this` pointer, . for everything else (structures, std::string, ...).</summary>
        private string MemberAccessOp(IRValue obj)
        {
            if (obj is IRVariable v && v.Name == "this") return "->";

            var tn = obj?.Type?.Name;

            // Collections (BasicLang::List/Dictionary/HashSet) are .NET REFERENCE types, lowered
            // as std::shared_ptr — member access is `->` (e.g. numbers->Add(1)). Case-INSENSITIVE
            // (BasicLang is case-insensitive).
            if (IsCollectionType(obj?.Type))
                return "->";

            // A foreign, already-qualified C++ type (name contains "::") is a VALUE: member
            // access stays `.`, never `->`.
            if (tn != null && tn.Contains("::"))
                return ".";

            // P1 native BCL types: the five value structs use `.`; StringBuilder is the
            // one reference type (shared_ptr) → `->`.
            if (IsNativeOwnedBclType(tn))
                return tn.Equals("StringBuilder", StringComparison.OrdinalIgnoreCase) ? "->" : ".";

            var kind = obj?.Type?.Kind;
            if ((kind == TypeKind.Class || kind == TypeKind.Interface)
                && (obj.Type.Name == null || !_typeMap.ContainsKey(obj.Type.Name)))
                return "->";

            // A T constrained to a class or interface of this program is only ever instantiated
            // with a shared_ptr (`T As Animal` -> std::shared_ptr<Cat>).
            if (kind == TypeKind.TypeParameter && IsConstrainedToReference(obj.Type))
                return "->";
            return ".";
        }

        private bool IsConstrainedToReference(TypeInfo typeParameter) =>
            new[] { typeParameter.BaseType }.Concat(typeParameter.Interfaces ?? Enumerable.Empty<TypeInfo>())
                .Any(c => c?.Name != null
                          && ((_module?.Classes != null && _module.Classes.TryGetValue(c.Name, out var cls) && !cls.IsStruct)
                              || _module?.Interfaces?.ContainsKey(c.Name) == true));

        private string MapTypeName(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return "void*";
            return typeName.ToLowerInvariant() switch
            {
                "integer" => "int32_t",
                "long" => "int64_t",
                "single" => "float",
                "double" => "double",
                "string" => "std::string",
                "boolean" => "bool",
                "byte" => "uint8_t",
                "short" => "int16_t",
                "object" => "void*",
                "void" => "void",
                "sbyte" => "int8_t",
                // P1 native BCL types (spec §6.2). `datetime` said std::time_t before the
                // Task 10 flip — that shim (BasicLangRt::Now/FormatTime) is gone.
                "datetime" => "BasicLang::DateTime",
                "timespan" => "BasicLang::TimeSpan",
                "guid" => "BasicLang::Guid",
                "decimal" => "BasicLang::Decimal",
                "datetimeoffset" => "BasicLang::DateTimeOffset",
                "stringbuilder" => "std::shared_ptr<BasicLang::StringBuilder>",
                // P2a-2 THE FLIP (D-P7): the name-string route (delegate parameters) maps
                // ManagedOwned names to the NetRef handle, mirroring MapType — without this
                // a `Delegate Sub F(r As Regex)` parameter emitted a bare undefined name.
                _ => BoundaryTypeRegistry.Categorize(typeName) == BoundaryTypeCategory.ManagedOwned
                    ? "BasicLang::NetRef"
                    : SanitizeName(typeName)
            };
        }

        private void GenerateInterface(IRInterface irInterface)
        {
            var interfaceName = SanitizeName(irInterface.Name);

            // Interfaces become abstract classes in C++
            var baseList = "";
            if (irInterface.BaseInterfaces.Count > 0)
            {
                baseList = " : " + string.Join(", ", irInterface.BaseInterfaces.Select(b => $"public {SanitizeName(b)}"));
            }

            WriteLine($"class {interfaceName}{baseList}");
            WriteLine("{");
            WriteLine("public:");
            Indent();

            // Virtual destructor for proper cleanup
            WriteLine($"virtual ~{interfaceName}() = default;");
            WriteLine();

            // Generate pure virtual method declarations
            foreach (var method in irInterface.Methods)
            {
                WriteLine($"virtual {InterfaceMethodDeclarator(method)} = 0;");
            }

            // Generate property getter/setter declarations. The signature comes from the SAME
            // helper the implementing class uses (PropertyAccessorSignature) — see its comment
            // for why two spellings of one accessor cannot be allowed.
            foreach (var prop in irInterface.Properties)
            {
                var propName = SanitizeName(prop.Name);
                if (prop.HasGetter)
                    WriteLine($"virtual {PropertyAccessorSignature(prop.Type, propName, isStatic: false, getter: true)} = 0;");
                if (prop.HasSetter)
                    WriteLine($"virtual {PropertyAccessorSignature(prop.Type, propName, isStatic: false, getter: false)} = 0;");
            }

            Unindent();
            WriteLine("};");
        }

        /// <summary>
        /// An interface method's declarator, <c>int32_t Area(int32_t w, int32_t h)</c>: the ONE
        /// spelling of it, wrapped as <c>virtual … = 0;</c> by the interface and as
        /// <c>… override</c> by a forwarder for an inherited implementation
        /// (<see cref="GenerateInheritedMethodForwarder"/>) — the same rule
        /// <see cref="PropertyAccessorSignature"/> applies to accessors (ADR-0004 D1).
        ///
        /// <para>Prefer the fully-resolved Type (carries generic arguments, e.g.
        /// std::shared_ptr&lt;BasicLang::Dictionary&lt;std::string, int32_t&gt;&gt;) when present;
        /// fall back to the bare TypeName string. A ByRef parameter must carry its <c>&amp;</c>
        /// HERE too, not only on the implementing class method: the two signatures have to match
        /// exactly or the override does not override, the class stays abstract, and the emitted
        /// C++ fails to compile.</para>
        /// </summary>
        private string InterfaceMethodDeclarator(IRInterfaceMethod method)
        {
            var returnType = MapType(method.ReturnType);
            var methodName = SanitizeName(method.Name);
            var paramList = string.Join(", ", method.Parameters.Select(p =>
                $"{InterfaceParameterType(p)} {SanitizeName(p.Name)}"));

            return $"{returnType} {methodName}({paramList})";
        }

        private string InterfaceParameterType(IRParameter p) =>
            $"{(p.Type != null ? MapType(p.Type) : MapTypeName(p.TypeName))}{(p.IsByRef ? "&" : "")}";

        /// <summary>
        /// What C++ overrides by: the method's name and its parameter types — NOT the parameter
        /// names, which two interfaces declaring the same method may spell differently, and one
        /// forwarder overrides both (a second would be a redefinition).
        /// </summary>
        private string InterfaceMethodOverrideKey(IRInterfaceMethod method) =>
            $"{SanitizeName(method.Name)}({string.Join(", ", method.Parameters.Select(InterfaceParameterType))})";

        private void GenerateStaticMemberInitializations(IRClass irClass)
        {
            EmitStaticMemberInitializationsCore(irClass, prefix: "");
        }

        /// <summary>
        /// Shared core for out-of-class static member definitions. Combined emission uses no
        /// prefix (single TU); split emission passes <c>"inline "</c> so the definitions are
        /// header-safe under multiple inclusion (C++17 inline variables, D3).
        /// </summary>
        private void EmitStaticMemberInitializationsCore(IRClass irClass, string prefix)
        {
            var className = SanitizeName(irClass.Name);

            foreach (var field in irClass.Fields.Where(f => f.IsStatic))
            {
                var type = MapType(field.Type);
                var name = SanitizeName(field.Name);
                // A STATIC array field is sized here rather than in-class (an in-class initializer
                // on a non-const static is not legal C++), but from the same helper as every
                // other declaration site.
                var defaultValue = field.Initializer != null
                    ? (field.Initializer is IRConstant c ? EmitConstant(c) : GetValueName(field.Initializer))
                    : SizedArrayInitializer(field.Type, type) ?? GetDefaultValue(field.Type);

                WriteLine($"{prefix}{type} {className}::{name} = {defaultValue};");
            }
        }

        private void GenerateClass(IRClass irClass)
        {
            // Member bodies must treat the class's fields as declared
            // identifiers: the IRBuilder names computed values after their
            // assignment target ("Y" for `Y = Y - Speed`), and without the
            // field names registered the destination silently decayed to a
            // temp — field mutations vanished from the generated code.
            var previousEmittingClass = _emittingClass;
            _emittingClass = irClass;
            try
            {
                GenerateClassCore(irClass);
            }
            finally
            {
                _emittingClass = previousEmittingClass;
            }
        }

        private void GenerateClassCore(IRClass irClass)
        {
            var className = SanitizeName(irClass.Name);

            // Build inheritance list
            var baseList = new List<string>();
            if (!string.IsNullOrEmpty(irClass.BaseClass))
            {
                baseList.Add($"public {BaseClassCppName(irClass)}");
            }
            foreach (var iface in irClass.Interfaces)
            {
                baseList.Add($"public {SanitizeName(iface)}");
            }

            // ADR-0015 D1: the hierarchy ROOT — no BasicLang base — carries the one
            // enable_shared_from_this, LAST, after the (foreign) base and every interface. Never
            // on a derived class: two such subobjects in one object leave weak_this unset, and
            // Me-as-a-value then fails with bad_weak_ptr at RUN time.
            if (CppObjectModel.IsRoot(_module, irClass))
            {
                baseList.Add($"public std::enable_shared_from_this<{SelfTypeName(irClass)}>");
            }

            var inheritance = baseList.Count > 0 ? " : " + string.Join(", ", baseList) : "";

            // ADR-0015 D2a: a C++ base that is itself an enable_shared_from_this would be a second
            // one in the object — loud here, instead of a silent bad_weak_ptr.
            if (CppObjectModel.ForeignBaseOf(_module, irClass) is { } foreignBase)
            {
                WriteLine($"static_assert(!BasicLang::HasSharedFromThis<{SanitizeName(foreignBase)}>, "
                          + $"\"'{SanitizeName(irClass.Name)}': its C++ base '{SanitizeName(foreignBase)}' must not derive "
                          + "from std::enable_shared_from_this (ADR-0015 D2a)\");");
            }

            var classTemplate = TemplatePrefix(irClass.GenericParameters);
            if (classTemplate != null)
            {
                EmitConstraintsComment(irClass.GenericTypeParams);
                WriteLine(classTemplate);
            }
            WriteLine($"{(irClass.IsStruct ? "struct" : "class")} {className}{inheritance}");
            WriteLine("{");

            // Private members
            var privateFields = irClass.Fields.Where(f => f.Access == AccessModifier.Private).ToList();
            if (privateFields.Count > 0)
            {
                WriteLine("private:");
                Indent();
                foreach (var field in privateFields)
                {
                    var staticMod = field.IsStatic ? "static " : "";
                    var type = FieldCppType(irClass, field);
                    var name = SanitizeName(field.Name);
                    var init = field.IsStatic ? "" : FieldInitializer(field);
                    WriteLine($"{staticMod}{type} {name}{init};");
                }
                Unindent();
                WriteLine();
            }

            // Protected members
            var protectedFields = irClass.Fields.Where(f => f.Access == AccessModifier.Protected).ToList();
            if (protectedFields.Count > 0)
            {
                WriteLine("protected:");
                Indent();
                foreach (var field in protectedFields)
                {
                    var staticMod = field.IsStatic ? "static " : "";
                    var type = FieldCppType(irClass, field);
                    var name = SanitizeName(field.Name);
                    var init = field.IsStatic ? "" : FieldInitializer(field);
                    WriteLine($"{staticMod}{type} {name}{init};");
                }
                Unindent();
                WriteLine();
            }

            // Public members
            WriteLine("public:");
            Indent();

            // #140: the closure environments this class's members create, nested so that their
            // inline bodies and this class's see each other complete.
            EmitNestedEnvironments(irClass);

            // Public fields
            var publicFields = irClass.Fields.Where(f => f.Access == AccessModifier.Public).ToList();
            foreach (var field in publicFields)
            {
                var staticMod = field.IsStatic ? "static " : "";
                var type = FieldCppType(irClass, field);
                var name = SanitizeName(field.Name);
                var init = field.IsStatic ? "" : FieldInitializer(field);
                WriteLine($"{staticMod}{type} {name}{init};");
            }

            if (publicFields.Count > 0)
                WriteLine();

            // Constructors. A class constructs in two phases (ADR-0015 D2); a Structure keeps its
            // real C++ constructors — it is a value, and its `Me` is never shared.
            if (irClass.IsStruct)
            {
                // #230: VB's parameterless constructor — the one `Dim s As P` and `New P()` mean,
                // which zeroes the value — exists beside every declared one; VB forbids declaring
                // it (BC30629). Declaring any constructor suppresses C++'s implicit default, so it
                // is restored, DEFAULTED: `P s = {}` and `P()` then value-initialize, i.e. zero.
                if (irClass.Constructors.Count > 0)
                {
                    WriteLine($"{className}() = default;");
                    WriteLine();
                }
                foreach (var ctor in irClass.Constructors)
                {
                    GenerateConstructor(irClass, ctor);
                }
            }
            else
            {
                GenerateTwoPhaseConstruction(irClass);
            }

            if (irClass.TypeInitializer != null)
            {
                GenerateTypeInitializer(irClass);
            }

            // Destructor - virtual if has base class, interfaces, or virtual methods
            bool needsVirtualDestructor = !string.IsNullOrEmpty(irClass.BaseClass) ||
                                         irClass.Interfaces.Count > 0 ||
                                         irClass.Methods.Any(m => m.IsVirtual || m.IsOverride) ||
                                         irClass.Properties.Any(p => p.IsVirtual || p.IsOverride) ||
                                         // A BASE class must be polymorphic for a downcast from it
                                         // (CType/DirectCast/TryCast → dynamic_pointer_cast) to compile.
                                         (_module?.Classes?.Values.Any(c => string.Equals(c?.BaseClass, irClass.Name, StringComparison.OrdinalIgnoreCase)) ?? false);

            if (needsVirtualDestructor)
            {
                WriteLine($"virtual ~{className}() {{}}");
                WriteLine();
            }
            else
            {
                WriteLine($"~{className}() = default;");
                WriteLine();
            }

            // #151: an exception class names its own type chain, most-derived first — what a Throw
            // of it carries into the typed-Catch ladder (BasicLang::ThrownException). Virtual, so
            // the chain is the DYNAMIC type's even when the object is thrown through a base.
            if (CppObjectModel.ExceptionChainOf(_module, irClass) is { } exceptionChain)
            {
                WriteLine($"const char* blExceptionChain_() const override {{ return \"{exceptionChain}\"; }}");
                WriteLine();
            }

            // Value-type structs get C++20 defaulted equality so field-wise value equality
            // matches .NET ValueType.Equals. Without it, List(Of SomeStruct).Contains/IndexOf/
            // Remove (which call std::find, needing `item == *it`) fail to compile (C2676).
            // Reference-type classes are lowered to std::shared_ptr, whose == is pointer
            // identity — matching .NET reference equality — so they are intentionally excluded.
            if (irClass.IsStruct)
            {
                WriteLine($"bool operator==(const {className}& other) const = default;");
                WriteLine();
            }

            // Properties (as getter/setter methods)
            foreach (var prop in irClass.Properties)
            {
                GenerateProperty(irClass, prop);
            }

            // Interface accessors this class takes on through its own Implements list but
            // inherits the implementation of — see GenerateInheritedAccessorForwarder.
            foreach (var inherited in InterfaceImplementationLookup.InheritedInterfaceAccessors(_module, irClass))
            {
                GenerateInheritedAccessorForwarder(irClass, inherited);
            }

            // Generate simple inline getters/setters for private fields with public access pattern
            GenerateSimplePropertyAccessors(irClass);

            // Events
            foreach (var evt in irClass.Events)
            {
                GenerateEvent(evt);
            }

            // Methods
            foreach (var method in irClass.Methods)
            {
                GenerateMethod(irClass, method);
            }

            // Interface methods this class takes on through its own Implements list but inherits
            // the implementation of — see GenerateInheritedMethodForwarder. One forwarder per C++
            // signature: two interfaces declaring the same method are both overridden by it.
            var forwarded = new HashSet<string>(StringComparer.Ordinal);
            foreach (var inherited in InterfaceImplementationLookup.InheritedInterfaceMethods(_module, irClass))
            {
                if (forwarded.Add(InterfaceMethodOverrideKey(inherited.InterfaceMethod)))
                    GenerateInheritedMethodForwarder(irClass, inherited);
            }

            Unindent();
            WriteLine("};");
        }

        /// <summary>
        /// A Structure's declared constructor — the only caller is the IsStruct arm of the class
        /// emitter; a class constructs in two phases (<see cref="GenerateTwoPhaseConstruction"/>).
        ///
        /// <para>⭐ #230: it DELEGATES to the defaulted parameterless constructor (<c>: P()</c>),
        /// which value-initializes — zeroes — every field before the body runs, as VB's
        /// <c>New P(...)</c> does: a field the body does not assign reads 0, never an indeterminate
        /// value. Nothing else goes in the initializer list. A Structure has no base, and a
        /// parameter is never stored to a field by its NAME — VB assigns only what the body says
        /// (an earlier name-matching initializer here would have set <c>X</c> from a parameter
        /// <c>x</c> that the body ignores; it was unreachable until a Structure could declare a
        /// constructor).</para>
        /// </summary>
        private void GenerateConstructor(IRClass irClass, IRConstructor ctor)
        {
            var className = SanitizeName(irClass.Name);

            // Generate parameter list from implementation with const references for complex types
            var paramList = "";
            if (ctor.Implementation != null)
            {
                paramList = string.Join(", ", ctor.Implementation.Parameters.Select(p =>
                {
                    var paramType = MapType(p.Type);
                    // ByRef outranks the const-ref optimization below: `const T&` aliases the
                    // caller's object but forbids the write ByRef exists to make visible.
                    if (p.IsByRef)
                        return $"{paramType}& {SanitizeName(p.Name)}";
                    // Use const reference for string and complex types
                    if (paramType == "std::string" || (p.Type != null && p.Type.Kind == TypeKind.Class))
                        return $"const {paramType}& {SanitizeName(p.Name)}";
                    return $"{paramType} {SanitizeName(p.Name)}";
                }));
            }

            WriteLine($"{className}({paramList}) : {className}()");
            WriteLine("{");
            Indent();
            WriteTypeInitGuard(irClass);   // #208

            // Generate body from implementation
            if (ctor.Implementation != null)
            {
                _currentFunction = ctor.Implementation;
                _lastEmittedSourceLine = -1;
                _lastEmittedSourceFile = null;
                InitializeFunctionContext(ctor.Implementation);
                DeclareLocalsAndTemporaries(ctor.Implementation);
                GenerateFunctionBody(ctor.Implementation);

                _currentFunction = null;
            }

            Unindent();
            WriteLine("}");
            WriteLine();
        }

        /// <summary>True when the module declares a CLASS (a Structure does not count) — the trigger
        /// for splicing <see cref="CppObjectModelRuntime"/>.</summary>
        private static bool DeclaresClass(IRModule module) =>
            module?.Classes != null && module.Classes.Values.Any(c => c != null && !c.IsStruct);

        /// <summary>
        /// The C++ spelling of <paramref name="irClass"/>'s <c>Inherits</c> base: the runtime's
        /// <c>BasicLang::Exception</c> for a built-in .NET exception (#151,
        /// <see cref="CppObjectModel.IsRuntimeExceptionBase"/>), else the sanitized name.
        /// </summary>
        private string BaseClassCppName(IRClass irClass) =>
            CppObjectModel.IsRuntimeExceptionBase(_module, irClass.BaseClass)
                ? "BasicLang::Exception"
                : SanitizeName(irClass.BaseClass);

        /// <summary>#151: a value or Catch type that is a class of this module built on a built-in
        /// exception — thrown through <c>BasicLang::ThrowObject</c>, caught through the ladder.</summary>
        private bool IsUserExceptionType(TypeInfo type) =>
            type != null && type.Kind == TypeKind.Class && CppObjectModel.IsExceptionClass(_module, type.Name);

        /// <summary>
        /// #151: <c>x.Message</c> on a user exception object where no class of its chain declares a
        /// <c>Message</c> of its own — a read of <c>BasicLang::Exception::Message</c>, a std::string
        /// whatever the analyzer inferred. (It infers Object when the built-in base is one it knows
        /// only as an opaque .NET name — <c>Inherits ArgumentException</c> under a <c>Using</c> —
        /// and a <c>void*</c> temp would not hold the string.)
        /// </summary>
        private bool IsInheritedExceptionMessage(IRValue value) =>
            value is IRFieldAccess { FieldName: var name, Object: { Type: var receiverType } }
                   && string.Equals(name, "Message", StringComparison.OrdinalIgnoreCase)
                   && IsUserExceptionType(receiverType)
                   && !CppObjectModel.DeclaresMember(_module, _module.Classes[receiverType.Name], name);

        /// <summary>#151: true when the module declares a class built on a built-in exception.</summary>
        private static bool DeclaresExceptionClass(IRModule module) =>
            module?.Classes != null
            && module.Classes.Values.Any(c => c != null && CppObjectModel.ExceptionRootOf(module, c) != null);

        /// <summary>The class's own type as C++ spells it inside its definition: <c>Box</c>, or
        /// <c>Box&lt;T&gt;</c> for a generic class — what <c>enable_shared_from_this</c> is keyed on.</summary>
        private string SelfTypeName(IRClass irClass) =>
            irClass.GenericParameters == null || irClass.GenericParameters.Count == 0
                ? SanitizeName(irClass.Name)
                : $"{SanitizeName(irClass.Name)}<{string.Join(", ", irClass.GenericParameters.Select(SanitizeName))}>";

        /// <summary>
        /// The instance fields the class body DECLARES, in the order it declares them (the three
        /// access groups of <see cref="GenerateClassCore"/>, each in IR order) — the members a tag
        /// constructor value-initializes. Exactly that set: naming a member the body never
        /// declared would not compile.
        /// </summary>
        private static IEnumerable<IRField> DeclaredInstanceFields(IRClass irClass) =>
            new[] { AccessModifier.Private, AccessModifier.Protected, AccessModifier.Public }
                .SelectMany(access => irClass.Fields.Where(f => f.Access == access && !f.IsStatic));

        /// <summary>The C++ parameter list of a constructor phase, spelled as the constructor always
        /// was: ByRef by reference, a String or class by const reference, the rest by value.</summary>
        private string ConstructorParameterList(IRFunction implementation) =>
            implementation == null
                ? ""
                : string.Join(", ", implementation.Parameters.Select(p =>
                {
                    var paramType = MapType(p.Type);
                    // ByRef outranks the const-ref optimization below: `const T&` aliases the
                    // caller's object but forbids the write ByRef exists to make visible.
                    if (p.IsByRef)
                        return $"{paramType}& {SanitizeName(p.Name)}";
                    if (paramType == "std::string" || (p.Type != null && p.Type.Kind == TypeKind.Class))
                        return $"const {paramType}& {SanitizeName(p.Name)}";
                    return $"{paramType} {SanitizeName(p.Name)}";
                }));

        /// <summary>
        /// ⭐ ADR-0015 D2 / D2a: a class constructs in TWO PHASES, so that <c>Me</c> is owned
        /// before any user code runs.
        ///
        /// <list type="number">
        /// <item><b>The tag constructor</b> <c>explicit C(BasicLang::Construct)</c> runs inside
        /// <c>make_shared</c>. It chains the base's tag constructor and value-initializes every
        /// declared field — the .NET default. It runs NO user code and NO field initializer: a
        /// virtual call from a base constructor must see a derived field at its default, as .NET
        /// does. ⚠ The in-class initializer a field declaration still carries is therefore DEAD —
        /// a member-initializer overrides it — and is kept only so the declaration lines stay
        /// byte-identical; the value is set in <c>ctor_</c>.</item>
        /// <item><b><c>ctor_</c></b>, one overload per VB constructor (or the implicit
        /// parameterless one), runs once ownership exists, in VB's order: (1) the base's
        /// <c>ctor_</c> with the <c>MyBase.New</c> arguments — only the statements computing those
        /// arguments may precede it (E11); (2) this class's field initializers, in declaration
        /// order; (3) the body. It never synthesizes a field store from a parameter's name (E12):
        /// the old constructor initialized <c>X(x)</c> for any parameter named like a field, which
        /// VB does not do.</item>
        /// </list>
        ///
        /// <para><b>A foreign-rooted hierarchy</b> (D2a) has one tag constructor PER VB constructor,
        /// carrying its parameters, because the C++ base can only be built in an initializer list:
        /// the class directly on the C++ base builds it there from the (pure) <c>MyBase.New</c>
        /// arguments and its <c>ctor_</c> omits step 1; every class below chains the base's tag
        /// constructor with those arguments and its <c>ctor_</c> keeps step 1.</para>
        /// </summary>
        private void GenerateTwoPhaseConstruction(IRClass irClass)
        {
            var className = SanitizeName(irClass.Name);
            var foreignBase = CppObjectModel.ForeignBaseOf(_module, irClass);
            var foreignRooted = CppObjectModel.IsForeignRooted(_module, irClass);
            var userBase = !string.IsNullOrEmpty(irClass.BaseClass) && foreignBase == null
                ? BaseClassCppName(irClass)
                : null;
            var fieldDefaults = DeclaredInstanceFields(irClass).Select(f => $"{SanitizeName(f.Name)}{{}}").ToList();

            // A class with no `Sub New` has VB's implicit parameterless one (null here).
            var constructors = irClass.Constructors.Count > 0
                ? irClass.Constructors.ToList()
                : new List<IRConstructor> { null };

            if (!foreignRooted)
            {
                var items = new List<string>();
                if (userBase != null) items.Add($"{userBase}(blTag)");
                items.AddRange(fieldDefaults);
                var tag = userBase != null ? "BasicLang::Construct blTag" : "BasicLang::Construct";
                WriteLine($"explicit {className}({tag}){(items.Count > 0 ? " : " + string.Join(", ", items) : "")} {{}}");
            }
            else
            {
                foreach (var ctor in constructors)
                {
                    var parameters = ConstructorParameterList(ctor?.Implementation);
                    var args = ctor == null
                        ? ""
                        : string.Join(", ", (ctor.BaseCall?.Args ?? Array.Empty<IRValue>()).Select(RenderPureBaseArgument));
                    var items = new List<string>
                    {
                        foreignBase != null
                            ? $"{SanitizeName(foreignBase)}({args})"
                            : $"{userBase}(blTag{(args.Length > 0 ? ", " + args : "")})",
                    };
                    items.AddRange(fieldDefaults);
                    var tag = foreignBase != null ? "BasicLang::Construct" : "BasicLang::Construct blTag";
                    WriteLine($"explicit {className}({tag}{(parameters.Length > 0 ? ", " + parameters : "")}) : "
                              + $"{string.Join(", ", items)} {{}}");
                }
            }
            WriteLine();

            foreach (var ctor in constructors)
            {
                GenerateCtorPhase(irClass, ctor, userBase);
            }
        }

        /// <summary>
        /// A <c>MyBase.New</c> argument as one inline expression for a foreign-rooted tag
        /// constructor's initializer list. The checker admitted only PURE arguments
        /// (<see cref="CppObjectModel.IsPureBaseArgument"/>) — parameters, constants, module-level
        /// values and operators over them — which render by the guard path's inline builders,
        /// through the same operator spellings the statement forms use.
        /// </summary>
        private string RenderPureBaseArgument(IRValue argument)
        {
            var saved = _guardNodes;
            _guardNodes = new HashSet<IRValue>(ReferenceEqualityComparer.Instance);
            CollectGuardNodes(argument, _guardNodes);
            try
            {
                return RenderInline(argument);
            }
            finally
            {
                _guardNodes = saved;
            }
        }

        /// <summary>
        /// ⭐ #208: <c>Shared Sub New</c> as <c>static void blTypeInit_()</c>, run once through a
        /// function-local flag — set BEFORE the body, as the CLR marks a type initialized before
        /// running it, so the body's own uses of the class do not re-enter. In a class TEMPLATE the
        /// flag is per instantiation, which is .NET's once-per-closed-type.
        ///
        /// <para>It runs at the class's OWN entry points — every <c>ctor_</c> (before the base's, so
        /// a derived initializer runs first, as VB's does), a Structure's constructors, and every
        /// Shared method and Shared accessor body (<see cref="WriteTypeInitGuard"/>) — and at every
        /// Shared FIELD access from outside them (<see cref="TypeInitGuarded"/>,
        /// <see cref="InheritedStaticGuard"/>), because C++ cannot attach code to a static data
        /// member. ⛔ NOT eagerly before <c>main</c>: measured, that breaks programs that run right
        /// today — one whose <c>Main</c> changes the state the initializer reads before its first
        /// <c>New</c>, and one whose initializer prints (#208 P16, P17).</para>
        /// </summary>
        private void GenerateTypeInitializer(IRClass irClass)
        {
            var implementation = irClass.TypeInitializer;
            WriteLine("static void blTypeInit_()");
            WriteLine("{");
            Indent();
            WriteLine("static bool blRan = false;");
            WriteLine("if (blRan) return;");
            WriteLine("blRan = true;");

            _currentFunction = implementation;
            _lastEmittedSourceLine = -1;
            _lastEmittedSourceFile = null;
            InitializeFunctionContext(implementation);
            DeclareLocalsAndTemporaries(implementation);
            GenerateFunctionBody(implementation);
            _currentFunction = null;

            Unindent();
            WriteLine("}");
            WriteLine();
        }

        /// <summary>#208: the call that runs <paramref name="irClass"/>'s type initializer, at the
        /// top of one of its entry points; nothing for a class without one. Qualified, so a derived
        /// class never runs its base's through the inherited name.</summary>
        private void WriteTypeInitGuard(IRClass irClass)
        {
            if (irClass?.TypeInitializer != null)
                WriteLine($"{SanitizeName(irClass.Name)}::blTypeInit_();");
        }

        /// <summary>
        /// One <c>ctor_</c> overload (see <see cref="GenerateTwoPhaseConstruction"/>). Steps 1 and 2
        /// are a PROLOGUE written where the IR places the base call — the constructor's
        /// <see cref="IRBaseConstructorCall"/>, right after the instructions that evaluate its
        /// arguments (ADR-0016 D1; E11's order, unchanged) — or at the top of the body when the base
        /// call is the implicit parameterless one. The rest of the body follows.
        /// </summary>
        private void GenerateCtorPhase(IRClass irClass, IRConstructor ctor, string userBase)
        {
            var implementation = ctor?.Implementation;
            WriteLine($"void ctor_({ConstructorParameterList(implementation)})");
            WriteLine("{");
            Indent();
            WriteTypeInitGuard(irClass);   // #208: before the base's ctor_, as VB orders them

            // ⭐ ADR-0016: the arguments are the base call's live operands, so no plan is needed —
            // what E11's PlanBaseArguments used to reconstruct (where the evaluation ends, which
            // stale argument node renders inline) is now the instruction's own position and operands.
            var baseCall = ctor?.BaseCall;

            void Prologue()
            {
                if (userBase != null)
                {
                    // #144: a ByRef base parameter binds the caller's storage, or a braced copy-in
                    // local for a non-lvalue — the same two adjustments as a `New`.
                    var argList = baseCall == null ? new List<string>() : baseCall.Args.Select(GetValueName).ToList();
                    var byRefTemps = new List<string>();
                    if (baseCall != null)
                    {
                        AliasByRefLValueArguments(baseCall.ByRefArguments, baseCall.Args, argList);
                        byRefTemps = MaterializeByRefArguments(baseCall.ByRefArguments, baseCall.Args, argList,
                            calleeParameters: () => ConstructorParameters(irClass.BaseClass, baseCall.Args.Count));
                    }
                    WriteBracedWithByRefTemps($"{userBase}::ctor_({string.Join(", ", argList)});", byRefTemps);
                }
                var declared = DeclaredInstanceFields(irClass).ToHashSet();
                foreach (var field in irClass.Fields.Where(declared.Contains))
                {
                    if (FieldInitializerExpression(field) is { } initializer)
                        WriteLine($"this->{SanitizeName(field.Name)} = {initializer};");
                }
            }

            if (implementation == null)
            {
                Prologue();
            }
            else
            {
                _currentFunction = implementation;
                _lastEmittedSourceLine = -1;
                _lastEmittedSourceFile = null;
                InitializeFunctionContext(implementation);
                DeclareLocalsAndTemporaries(implementation);

                if (baseCall == null)
                {
                    Prologue();
                }
                else
                {
                    _ctorPrologueAnchor = baseCall;
                    _ctorPrologue = Prologue;
                }

                GenerateFunctionBody(implementation);

                // ⛔ A prologue that was never placed is a constructor that silently skipped its
                // base and its field initializers — fail the build instead.
                if (_ctorPrologue != null)
                {
                    _ctorPrologue = null;
                    _ctorPrologueAnchor = null;
                    throw new InvalidOperationException(
                        $"C++ backend: '{irClass.Name}'s ctor_ prologue was never placed (ADR-0015 E11).");
                }
                _currentFunction = null;
            }

            Unindent();
            WriteLine("}");
            WriteLine();
        }

        /// <summary>
        /// ADR-0015 E11 / ADR-0016 D1: the <c>ctor_</c> prologue (base <c>ctor_</c>, field
        /// initializers) waiting to be written in place of <see cref="_ctorPrologueAnchor"/>, the
        /// constructor's <see cref="IRBaseConstructorCall"/>. Placed by
        /// <see cref="Visit(IRBaseConstructorCall)"/>.
        /// </summary>
        private Action _ctorPrologue;
        private IRInstruction _ctorPrologueAnchor;

        private void GenerateSimplePropertyAccessors(IRClass irClass)
        {
            // Find private fields that could have simple getters/setters
            // Pattern: private field _name could have getName/setName methods
            var privateFields = irClass.Fields.Where(f =>
                f.Access == AccessModifier.Private &&
                !f.IsStatic &&
                f.Name.StartsWith("_")).ToList();

            // Only generate if they don't already have complex property implementations
            foreach (var field in privateFields)
            {
                var fieldName = SanitizeName(field.Name);
                var propName = fieldName.TrimStart('_');

                // Capitalize first letter for property name
                if (propName.Length > 0)
                    propName = char.ToUpper(propName[0]) + propName.Substring(1);

                // Check if there's already a property with this name
                var hasProperty = irClass.Properties.Any(p =>
                    p.Name.Equals(propName, StringComparison.OrdinalIgnoreCase));

                if (hasProperty)
                    continue; // Skip if already has explicit property

                var type = MapType(field.Type);
                var returnType = type;
                var paramType = type;

                // Use const reference for complex types
                if (type == "std::string" || (field.Type != null && field.Type.Kind == TypeKind.Class))
                {
                    returnType = $"const {type}&";
                    paramType = $"const {type}&";
                }

                // Generate simple inline getter
                WriteLine($"// Auto-generated getter for {fieldName}");
                WriteLine($"{returnType} get{propName}() const {{ return {fieldName}; }}");
                WriteLine();

                // Generate simple inline setter
                WriteLine($"// Auto-generated setter for {fieldName}");
                WriteLine($"void set{propName}({paramType} value) {{ {fieldName} = value; }}");
                WriteLine();
            }
        }

        /// <summary>
        /// The declarator of a property accessor — <c>const std::string&amp; get_Slot() const</c> /
        /// <c>void set_Slot(const std::string&amp; value)</c> — with no <c>virtual</c>, no
        /// <c>= 0</c>/<c>override</c>, and no body. The ONE place this spelling is decided: the
        /// interface declaration and the implementing class both come through here, differing
        /// only in what they wrap around it (ADR-0004 D1).
        ///
        /// <para>⛔ TWO SPELLINGS OF ONE ACCESSOR IS A CLASS THAT CANNOT BE CONSTRUCTED. The
        /// interface used to declare <c>virtual std::string get_Slot() = 0</c> while the class
        /// defined <c>const std::string&amp; get_Slot() const</c>. Those are different functions
        /// in C++ — the return type and the <c>const</c> both matter — so the class did not
        /// override, stayed abstract, and <c>std::make_shared&lt;Holder&gt;()</c> failed inside
        /// <c>construct_at</c>. Measured with an interface property that carried an (empty) Get
        /// block, the one shape whose interface accessor was emitted at all.</para>
        ///
        /// <para>A setter takes strings and class-kinded types by <c>const&amp;</c>.
        /// <paramref name="isStatic"/> adds the <c>static</c> prefix.</para>
        ///
        /// <para>⛔ A GETTER RETURNS BY VALUE. It used to return <c>const std::string&amp;</c>, so
        /// <c>Return "Woof"</c> — or any computed value, which is what a Get block is for — bound
        /// the reference to a temporary destroyed at the <c>return</c>: a segfault on the first
        /// read, from a clean compile (<c>-Wreturn-local-addr</c> only). Nothing called a getter
        /// before reads were routed to it, so nothing saw it.</para>
        ///
        /// <para>⛔ A GETTER IS NOT <c>const</c>. VB promises nothing about <c>Me</c> inside a Get
        /// block, and an ordinary one calls a method (<c>Return Bump()</c>) or caches a value —
        /// both "passing 'const Counter' as 'this' argument" on a <c>const</c> getter, measured
        /// the moment reads started reaching the getter. Nothing here needs the promise: a class
        /// is reached through a <c>shared_ptr</c> to a non-const object.</para>
        /// </summary>
        private string PropertyAccessorSignature(TypeInfo type, string propName, bool isStatic, bool getter)
        {
            var propType = MapType(type);
            var staticMod = isStatic ? "static " : "";
            var byConstRef = propType == "std::string" || (type != null && type.Kind == TypeKind.Class);
            var passType = byConstRef ? $"const {propType}&" : propType;

            return getter
                ? $"{staticMod}{propType} get_{propName}()"
                : $"{staticMod}void set_{propName}({passType} value)";
        }

        /// <summary>
        /// <c>" override"</c> when this class's getter (or setter) fills a slot an implemented
        /// interface declares, else empty. Spelling the override out turns a signature drift
        /// between <see cref="PropertyAccessorSignature"/>'s two call sites into a compile error
        /// at the accessor, instead of a class that silently stays abstract. A Shared property
        /// can never fill an interface slot.
        /// </summary>
        private string InterfaceAccessorOverride(IRClass irClass, IRProperty prop, bool getter) =>
            !prop.IsStatic && InterfaceImplementationLookup.ImplementsInterfaceAccessor(_module, irClass, prop.Name, getter)
                ? " override"
                : "";

        /// <summary>
        /// A forwarding override for an interface accessor whose implementation this class
        /// INHERITS: <c>Holder : BaseHolder, IHolder</c> with <c>Slot</c> declared only on
        /// <c>BaseHolder</c>.
        ///
        /// <para>⛔ THE INHERITED MEMBER DOES NOT OVERRIDE. <c>BaseHolder::get_Slot</c> and
        /// <c>IHolder::get_Slot</c> sit in unrelated bases, so C++ leaves the interface's pure
        /// virtual unimplemented, <c>Holder</c> stays abstract, and <c>make_shared&lt;Holder&gt;</c>
        /// fails inside <c>construct_at</c> — measured once the interface declared its accessors.
        /// The forwarder is spelled by <see cref="PropertyAccessorSignature"/> from the
        /// INTERFACE's type, so it matches the pure virtual it overrides by construction, and
        /// calls the base accessor qualified, which is also what keeps a later unqualified
        /// <c>get_Slot</c> in this class from being ambiguous between the two bases.</para>
        /// </summary>
        private void GenerateInheritedAccessorForwarder(IRClass irClass, InterfaceImplementationLookup.InheritedAccessor inherited)
        {
            var declared = SanitizeName(inherited.InterfaceProperty.Name);
            var target = $"{SanitizeName(irClass.BaseClass)}::{(inherited.Getter ? "get_" : "set_")}{SanitizeName(inherited.InheritedProperty.Name)}";
            var signature = PropertyAccessorSignature(inherited.InterfaceProperty.Type, declared, isStatic: false, getter: inherited.Getter);

            WriteLine(inherited.Getter
                ? $"{signature} override {{ return {target}(); }}"
                : $"{signature} override {{ {target}(value); }}");
        }

        /// <summary>
        /// A forwarding override for an interface METHOD whose implementation this class
        /// INHERITS: <c>Rect : BaseShape, IShape</c> with <c>Area</c> declared only on
        /// <c>BaseShape</c> (#131) — the method twin of
        /// <see cref="GenerateInheritedAccessorForwarder"/>, for the same reason: the inherited
        /// member overrides nothing in the unrelated interface base, so the class stays abstract,
        /// and a call to <c>Area</c> through the class is ambiguous between the two bases.
        ///
        /// <para>The declarator is the INTERFACE's (<see cref="InterfaceMethodDeclarator"/>), so it
        /// overrides the pure virtual by construction. When the inherited method is Overridable
        /// this forwarder overrides it too, so it only runs when no further-derived class
        /// overrides it — and then the base's body is the right one to call.</para>
        ///
        /// <para>⛔ THE CALL IS QUALIFIED BY THE DECLARING CLASS, not by the direct base as the
        /// accessor forwarder's is. A method is matched by signature, and C++ name lookup from the
        /// direct base stops at the NEAREST same-named method whatever its parameters: with
        /// <c>Area(w As Integer)</c> on the grandparent and <c>Area(w As Long)</c> on the parent,
        /// <c>MidShape::Area(w)</c> silently called the Long one and printed 300 for 6.</para>
        /// </summary>
        private void GenerateInheritedMethodForwarder(IRClass irClass, InterfaceImplementationLookup.InheritedMethod inherited)
        {
            var slot = inherited.InterfaceMethod;
            var target = $"{SanitizeName(inherited.DeclaringClass.Name)}::{SanitizeName(inherited.Method.Name)}";
            var arguments = string.Join(", ", slot.Parameters.Select(p => SanitizeName(p.Name)));
            var call = $"{target}({arguments})";
            var returnsValue = MapType(slot.ReturnType) != "void";

            WriteLine($"{InterfaceMethodDeclarator(slot)} override {{ {(returnsValue ? "return " : "")}{call}; }}");
        }

        private void GenerateProperty(IRClass irClass, IRProperty prop)
        {
            var propType = MapType(prop.Type);
            var propName = SanitizeName(prop.Name);
            // Overridable / Overrides: the accessors are what dispatch, so they are what must be
            // virtual — every read and write goes through them (AccessorPropertyOf). The same
            // rule GenerateMethod applies: `virtual` on the introducing declaration, `override`
            // on the overriding one (unless the interface arm already spelled it).
            var virtualMod = prop.IsVirtual && !prop.IsOverride && !prop.IsStatic ? "virtual " : "";
            string Override(bool getter)
            {
                var viaInterface = InterfaceAccessorOverride(irClass, prop, getter);
                return viaInterface.Length > 0 ? viaInterface : (prop.IsOverride && !prop.IsStatic ? " override" : "");
            }
            var getterSignature = virtualMod + PropertyAccessorSignature(prop.Type, propName, prop.IsStatic, getter: true)
                + Override(getter: true);
            var setterSignature = virtualMod + PropertyAccessorSignature(prop.Type, propName, prop.IsStatic, getter: false)
                + Override(getter: false);

            // AUTO-PROPERTY: both accessors null. C++ has no property syntax, so emit a real
            // data member plus inline accessors.
            //
            // The DATA MEMBER is not optional: a read of `obj.V` lowers to IRFieldAccess by
            // NAME (IRBuilder.cs:3348), and for a plain auto-property AccessorPropertyOf leaves
            // it a member access — so emitting only the accessors would leave every call site
            // referring to a member that does not exist. The ACCESSORS are not optional either:
            // an interface property declares get_X/set_X as pure virtuals, so a class
            // implementing one must define them, and a read through the interface calls them.
            if (prop.Getter == null && prop.Setter == null)
            {
                // `inline static`, not bare `static`: a non-const static data member cannot be
                // initialized in the class body and would otherwise need an out-of-line
                // definition. inline (C++17, and this backend targets C++20) keeps the
                // declaration self-contained.
                var memberMod = prop.IsStatic ? "inline static " : "";
                // #210: a SHARED initializer, spelled as a Shared field's definition spells it
                // (EmitStaticMemberInitializationsCore). Null for an instance property, whose
                // initializer is a store in its ctor_ — this member keeps its zero until then.
                var initial = prop.Initializer is IRConstant c ? EmitConstant(c) : GetDefaultValue(prop.Type);
                WriteLine($"{memberMod}{propType} {propName} = {initial};");
                if (!prop.IsWriteOnly)
                    WriteLine($"{getterSignature} {{ return {propName}; }}");
                if (!prop.IsReadOnly)
                    WriteLine($"{setterSignature} {{ {propName} = value; }}");
                WriteLine();
                return;
            }

            // Getter - returns const reference for complex types, const method for non-static
            if (prop.Getter != null && !prop.IsWriteOnly)
            {
                WriteLine(getterSignature);
                WriteLine("{");
                Indent();
                if (prop.IsStatic) WriteTypeInitGuard(irClass);   // #208

                _currentFunction = prop.Getter;
                _lastEmittedSourceLine = -1;
                _lastEmittedSourceFile = null;
                InitializeFunctionContext(prop.Getter);
                DeclareLocalsAndTemporaries(prop.Getter);
                GenerateFunctionBody(prop.Getter);

                _currentFunction = null;
                Unindent();
                WriteLine("}");
                WriteLine();
            }

            // Setter - takes const reference for complex types
            if (prop.Setter != null && !prop.IsReadOnly)
            {
                WriteLine(setterSignature);
                WriteLine("{");
                Indent();
                if (prop.IsStatic) WriteTypeInitGuard(irClass);   // #208

                _currentFunction = prop.Setter;
                _lastEmittedSourceLine = -1;
                _lastEmittedSourceFile = null;
                InitializeFunctionContext(prop.Setter);
                DeclareLocalsAndTemporaries(prop.Setter);
                GenerateFunctionBody(prop.Setter);

                _currentFunction = null;
                Unindent();
                WriteLine("}");
                WriteLine();
            }
        }

        /// <summary>
        /// An event: a <c>BasicLang::Event</c> of its delegate type (<see cref="CppEventRuntime"/>),
        /// and the <c>raise_X</c> member a <c>RaiseEvent X(args)</c> arrives as a call to.
        /// </summary>
        private void GenerateEvent(IREvent evt)
        {
            var eventName = SanitizeName(evt.Name);
            var delegateType = evt.Type != null ? MapType(evt.Type) : null;
            if (delegateType == null
                || !(delegateType.StartsWith("std::function<", StringComparison.Ordinal)
                     || _module?.Delegates?.Values.Any(d => SanitizeName(d.Name) == delegateType) == true))
            {
                throw new CppCapabilityException(new List<string>
                {
                    $"Event '{evt.Name}' has the .NET delegate type '{evt.Type?.Name ?? evt.DelegateType}', which the C++ backend "
                    + $"does not have. Declare its parameters instead: 'Event {evt.Name}()' or 'Event {evt.Name}(x As Integer)'."
                });
            }

            WriteLine($"BasicLang::Event<{delegateType}> {eventName};");
            WriteLine($"template<class... A> void raise_{eventName}(A&&... a) {{ {eventName}.Raise(std::forward<A>(a)...); }}");
            WriteLine();
        }

        /// <summary>True when a class of the module declares an event: the trigger for splicing
        /// <see cref="CppEventRuntime"/>.</summary>
        private static bool DeclaresEvent(IRModule module) =>
            module?.Classes != null && module.Classes.Values.Any(c => c?.Events is { Count: > 0 });

        /// <summary>Whether delegate values carry what RemoveHandler compares them by. Only a program
        /// that removes a handler needs it, so every other one keeps the plain closure.</summary>
        private bool DelegatesAreComparable
        {
            get
            {
                if (!ReferenceEquals(_comparableFor, _module))
                {
                    _comparableFor = _module;
                    _delegatesAreComparable = DeclaresEvent(_module) && _module.Functions.SelectMany(f => f.Blocks)
                        .SelectMany(b => b.Instructions).Any(i => i is IRCall { FunctionName: "Delegate.Remove" });
                }
                return _delegatesAreComparable;
            }
        }
        private IRModule _comparableFor;
        private bool _delegatesAreComparable;

        /// <summary>A read of a class's EVENT, which is no value: only AddHandler / RemoveHandler name
        /// one, and they use it in place.</summary>
        private bool IsEventRead(IRValue value)
        {
            if (value is not IRFieldAccess access || _module?.Classes == null) return false;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var type = access.Object?.Type?.Name;
                 type != null && seen.Add(type) && _module.Classes.TryGetValue(type, out var cls) && cls != null;
                 type = cls.BaseClass)
            {
                if (cls.Events?.Any(ev => string.Equals(ev?.Name, access.FieldName, StringComparison.OrdinalIgnoreCase)) == true)
                    return true;
            }
            return false;
        }

        /// <summary>AddHandler / RemoveHandler on a class's event.</summary>
        private bool TryEmitHandlerChange(IRCall call)
        {
            var verb = call.FunctionName switch { "Delegate.Combine" => "Add", "Delegate.Remove" => "Remove", _ => null };
            if (verb == null || call.Arguments.Count != 2 || !IsEventRead(call.Arguments[0])) return false;
            var access = (IRFieldAccess)call.Arguments[0];
            WriteLine($"{GetValueName(access.Object)}{MemberAccessOp(access.Object)}{SanitizeName(access.FieldName)}"
                      + $".{verb}({GetValueName(call.Arguments[1])});");
            return true;
        }

        private void GenerateMethod(IRClass irClass, IRMethod method)
        {
            var returnType = MapType(method.ReturnType);
            var methodName = SanitizeName(method.Name);
            var staticMod = method.IsStatic ? "static " : "";
            var virtualMod = method.IsVirtual && !method.IsOverride ? "virtual " : "";
            var overrideMod = method.IsOverride ? " override" : "";

            // Generate parameter list
            var paramList = "";
            if (method.Implementation != null)
            {
                paramList = string.Join(", ", method.Implementation.Parameters.Select(p =>
                    FormatParameter(p.Type, SanitizeName(p.Name), p.IsByRef)));
            }

            var methodTemplate = TemplatePrefix(method.GenericParameters);
            if (methodTemplate != null) WriteLine(methodTemplate);
            WriteLine($"{virtualMod}{staticMod}{returnType} {methodName}({paramList}){overrideMod}");
            WriteLine("{");
            Indent();
            if (method.IsStatic) WriteTypeInitGuard(irClass);   // #208

            // Generate body
            if (method.Implementation != null)
            {
                _currentFunction = method.Implementation;
                _lastEmittedSourceLine = -1;
                _lastEmittedSourceFile = null;
                InitializeFunctionContext(method.Implementation);
                DeclareLocalsAndTemporaries(method.Implementation);
                GenerateFunctionBody(method.Implementation);

                _currentFunction = null;
            }

            Unindent();
            WriteLine("}");
            WriteLine();
        }

        /// <param name="capturedCatchVariables">
        /// For a lambda, the enclosing catch variables it reads (<see cref="CapturedCatchVariables"/>).
        /// </param>
        private void InitializeFunctionContext(IRFunction function, IReadOnlyCollection<string> capturedCatchVariables = null)
        {
            _valueNames.Clear();
            _declaredIdentifiers.Clear();
            _allTemporaries.Clear();
            _tempCounter = 0;

            // Track declared identifiers
            foreach (var param in function.Parameters)
                _declaredIdentifiers.Add(param.Name);

            foreach (var local in function.LocalVariables)
                _declaredIdentifiers.Add(local.Name);

            if (_module != null)
            {
                foreach (var g in _module.GlobalVariables.Values)
                    _declaredIdentifiers.Add(g.Name);
            }

            // Class fields are valid assignment destinations inside member
            // bodies (`Y = Y - Speed` binds the computed value to the field);
            // without them registered the destination decays to a temp and the
            // mutation is lost.
            //
            // ⛔ INHERITED fields count, and they were not registered. The base's
            // members are as much in scope inside a derived method as the class's own — the
            // emitted `class Box : public Base` resolves them — so a bare `Total = Total + 10`
            // against a base field COMPILED CLEAN and threw the write away, the exact
            // silent-mutation-loss this registration exists to prevent. A simple RHS never
            // showed it: only a computed one is renamed to its destination and so has to be
            // recognised as a real name. The walk mirrors DeclaringClassOfStaticMember.
            //
            // ⚠ PROPERTIES are not registered here. An accessor-backed one is no destination at all
            // (it reaches this backend as Me.P, AccessorPropertyOf); a PLAIN auto-property is
            // storage and a real destination (#218/#254), but it is recognised by
            // IsStorageAutoProperty instead — this set also decides whether a name shadows a
            // TYPE, and a property is often named after its own type (see there).
            for (var cls = _emittingClass; cls != null; )
            {
                foreach (var field in cls.Fields ?? new List<IRField>())
                    if (field?.Name != null) _declaredIdentifiers.Add(field.Name);

                cls = string.IsNullOrEmpty(cls.BaseClass) || _module?.Classes == null ? null
                    : (_module.Classes.TryGetValue(cls.BaseClass, out var b) && !ReferenceEquals(b, cls) ? b : null);
            }

            // Foreign ::-qualified locals that are written by an assignment/store in the
            // body carry an initializer: suppress their standalone declaration and emit the
            // type at the first write (some::type it = expr;). Foreign types may be
            // non-default-constructible / non-assignable, so declare-then-assign can fail.
            //
            // BUT only defer when the FIRST write is in the ENTRY block. The entry block
            // dominates all uses and precedes every label, so a deferred `type n = expr;`
            // there is always executed before any read. If the first write is inside a
            // branch/loop body, its label can be jumped over by a `goto` — deferring the
            // declaration to it would make the C++ init "skipped by goto" (MSVC C2362).
            // Those locals fall back to the plain top-level `type name;` declaration.
            _foreignLocalsInitInline.Clear();
            _foreignLocalTypeByName.Clear();
            var foreignLocalNames = new HashSet<string>(
                function.LocalVariables.Where(l => l.Type?.Kind == TypeKind.Foreign)
                                       .Select(l => l.Name),
                StringComparer.OrdinalIgnoreCase);
            // A TYPE-INFERRED foreign local (`Dim x = w.compute()`) has a synthetic member-path
            // pseudo-type (e.g. "probe::Widget::compute") that is NOT a real C++ type — it must be
            // declared `auto` at its (entry-block) first write. An EXPLICIT foreign type
            // (`Dim it As std::...::iterator`) is a real type and keeps its verbatim spelling.
            // (Inferred foreign locals inside control-flow blocks are rejected at semantic
            // analysis, so only the entry-block `auto x = expr;` form reaches codegen.)
            foreach (var local in function.LocalVariables.Where(l => l.Type?.Kind == TypeKind.Foreign))
                _foreignLocalTypeByName[local.Name] =
                    local.IsInferredType ? "auto" : MapType(local.Type);
            // Foreign locals whose first write we've already seen (so a later write in a
            // different block can't retroactively flip the deferral decision).
            var foreignLocalFirstWriteSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var entryBlock = function.EntryBlock;

            // #201: the by-copy AddressOf nodes rendered through their target, and the method reads
            // they make into non-values — before the temporaries, so a method read is never one.
            CollectFallbackAddressOf(function);

            // Collect temporaries (values that aren't named destinations)
            _inlinedForeignCalls.Clear();
            foreach (var block in function.Blocks)
            {
                foreach (var instruction in block.Instructions)
                {
                    // A write to a foreign local is its initializer — declare-at-first-write,
                    // but ONLY when that first write is in the entry block. A deferred
                    // `type n = expr;` inside a branch/loop body could be jumped over by a goto
                    // (MSVC C2362 "initialization skipped by goto"), so a branch-first-write
                    // foreign local falls back to a plain top-level declaration. This holds for
                    // BOTH explicit foreign types (`type name;` at top) and inferred ones — a
                    // type-inferred foreign local (`auto`) has no legal standalone declaration,
                    // so the semantic analyzer rejects one declared inside a control-flow block
                    // (see SemanticAnalyzer.Visit(VariableDeclarationNode)); only the entry-block
                    // form ever reaches here.
                    var writtenLocal = AssignmentTargetName(instruction);
                    if (writtenLocal != null && foreignLocalNames.Contains(writtenLocal)
                        && foreignLocalFirstWriteSeen.Add(writtenLocal)
                        && block == entryBlock)
                        _foreignLocalsInitInline.Add(writtenLocal);

                    // Any operand that is a foreign ::-qualified instance method call is
                    // consumed inline at that use site (as a member-access receiver, a call
                    // argument, a store value, a condition, ...). GetValueName renders it
                    // inline; recording it here suppresses the duplicate standalone
                    // statement, so the opaque call runs EXACTLY ONCE — never as both an
                    // inline expression AND a discarded `expr;` statement.
                    foreach (var operand in IROperandWalker.EnumerateOperands(instruction))
                    {
                        if (operand is IRInstanceMethodCall foreignCall
                            && foreignCall.Type?.Kind == TypeKind.Foreign)
                            _inlinedForeignCalls.Add(foreignCall);
                        // A ::-qualified foreign FREE-FUNCTION call consumed as an operand is
                        // likewise rendered inline (GetValueName -> RenderForeignFreeCall); record
                        // it so Visit(IRCall) suppresses the duplicate standalone statement.
                        else if (operand is IRCall foreignFreeCall
                            && foreignFreeCall.Type?.Kind == TypeKind.Foreign)
                            _inlinedForeignCalls.Add(foreignFreeCall);
                    }

                    if (instruction is IRValue value && !(value is IRConstant))
                    {
                        if (!IsNamedDestination(value)
                            && !(value is IRFieldAccess methodRead && _fallbackMethodReads.Contains(methodRead)))
                        {
                            _allTemporaries.Add(value);
                        }
                    }
                }
            }

            // §11.1: collect `<catchVar>.Message` reads, scoped to each catch clause's
            // OWN body region and its OWN variable name (an unnamed clause has no
            // referenceable exception variable and contributes nothing). The set backs
            // both the std::string temp declaration and the what() lowering.
            _catchMessageAccesses.Clear();
            foreach (var block in function.Blocks)
                foreach (var instruction in block.Instructions)
                {
                    if (instruction is not IRTryCatch tc) continue;
                    foreach (var cc in tc.CatchClauses)
                    {
                        if (string.IsNullOrEmpty(cc.VariableName) || cc.Block == null) continue;
                        // #151: a user exception's variable is the object itself (a shared_ptr), so
                        // its Message is an ordinary member read, never what().
                        if (IsUserExceptionType(cc.ExceptionType)) continue;
                        foreach (var regionBlock in ComputeInlineRegion(cc.Block, tc.EndBlock))
                            foreach (var inst in regionBlock.Instructions)
                                if (IsCatchMessageRead(inst, cc.VariableName))
                                    _catchMessageAccesses.Add((IRValue)inst);
                    }
                }

            // #189: a LAMBDA written inside a catch clause reads the clause's variable anywhere in
            // its own body, which is a separate IRFunction with no IRTryCatch of its own — so the
            // region walk above never saw those reads, and `ex.Message` in the lambda fell through
            // to the shared_ptr member access `ex->Message`, which does not compile against the
            // catch binding. The same predicate marks them, so both contexts lower one way.
            if (capturedCatchVariables != null)
                foreach (var block in function.Blocks)
                    foreach (var inst in block.Instructions)
                        foreach (var name in capturedCatchVariables)
                            if (IsCatchMessageRead(inst, name))
                                _catchMessageAccesses.Add((IRValue)inst);
        }

        /// <summary>
        /// §11.1 / #189: THE one answer to "is this a read of catch variable
        /// <paramref name="catchVariable"/>'s <c>Message</c>", shared by the clause's own body and
        /// by a lambda that captures the variable. <see cref="Visit(IRFieldAccess)"/> lowers every
        /// read it marks to <see cref="CatchMessageText"/>.
        /// </summary>
        private static bool IsCatchMessageRead(IRInstruction instruction, string catchVariable) =>
            instruction is IRFieldAccess fa
            && string.Equals(fa.FieldName, "Message", StringComparison.OrdinalIgnoreCase)
            && fa.Object is IRVariable fv
            && string.Equals(fv.Name, catchVariable, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// A catch variable's <c>Message</c>: its <c>what()</c>. It holds for every binding the
        /// variable has — the ladder's <c>const BasicLang::NetException&amp;</c>, a per-clause
        /// <c>const std::exception&amp;</c> / <c>std::runtime_error&amp;</c>, and a lambda's
        /// by-value capture (<see cref="CatchVariableCapture"/>).
        /// </summary>
        private string CatchMessageText(string catchVariable) =>
            $"BasicLang::String({SanitizeName(catchVariable)}.what())";

        /// <summary>
        /// The init-capture a lambda takes a catch variable by (#189). ⛔ NOT the plain <c>[=]</c>
        /// copy: that copies the binding's STATIC type, and a per-clause <c>const std::exception&amp;</c>
        /// copied by value is SLICED — libstdc++'s <c>std::exception::what()</c> then answers
        /// "std::exception", not the message. Nor by reference: C1's lambda runs after the Try,
        /// when the exception object is gone. A <c>std::runtime_error</c> built from the message
        /// owns it, and <c>what()</c> reads it back, so <see cref="CatchMessageText"/> is unchanged.
        /// </summary>
        private string CatchVariableCapture(string catchVariable)
        {
            var name = SanitizeName(catchVariable);
            return $"{name} = std::runtime_error({name}.what())";
        }

        /// <summary>
        /// The catch variables in scope that <paramref name="lambda"/> reads the <c>Message</c> of,
        /// in its own body or a lambda nested in it (the outer one must hold the capture for the
        /// inner to copy). A name the lambda declares itself — a parameter or a local — shadows
        /// the catch variable and is left out.
        /// </summary>
        private List<string> CapturedCatchVariables(IRFunction lambda)
        {
            var captured = new List<string>();
            foreach (var name in _catchVariablesInScope)
                if (!captured.Contains(name, StringComparer.OrdinalIgnoreCase)
                    && LambdaReadsCatchMessage(lambda, name, new HashSet<IRFunction>()))
                    captured.Add(name);
            return captured;
        }

        private bool LambdaReadsCatchMessage(IRFunction lambda, string name, HashSet<IRFunction> visiting)
        {
            if (!visiting.Add(lambda)) return false;
            if (lambda.Parameters.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                || lambda.LocalVariables.Any(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)))
                return false;

            foreach (var block in lambda.Blocks)
                foreach (var inst in block.Instructions)
                {
                    if (IsCatchMessageRead(inst, name)) return true;
                    foreach (var operand in IROperandWalker.EnumerateOperands(inst))
                        if (operand is IRVariable { Name: { } lambdaName } && lambdaName.StartsWith("__lambda_", StringComparison.Ordinal)
                            && _module?.Functions.FirstOrDefault(f => f.Name == lambdaName && f.IsLambda) is IRFunction nested
                            && LambdaReadsCatchMessage(nested, name, visiting))
                            return true;
                }

            return false;
        }

        /// <summary>
        /// The name of the local an instruction WRITES to (an IRAssignment target or an
        /// IRStore into an IRVariable address), or null. Used to detect a foreign local's
        /// initializer so its declaration can be folded into the first write.
        /// </summary>
        private static string AssignmentTargetName(IRInstruction instruction) => instruction switch
        {
            IRAssignment asn when asn.Target is IRVariable tv => tv.Name,
            IRStore st when st.Address is IRVariable sv => sv.Name,
            _ => null
        };

        /// <summary>
        /// The storage initializer for a FIXED-SIZE array declaration, or <c>null</c> when the
        /// declaration is not one — callers then fall back to their own default.
        ///
        /// <para>A `Dim a(3) As Integer` must ALLOCATE, exactly as the C# backend does at its
        /// mirroring site (`new int[3]`, <c>CSharpBackend.SizedArrayInitializer</c>). Left to the
        /// plain default an array becomes <c>{}</c> — a vector default-constructed EMPTY — and
        /// every subsequent index is out of bounds: silent garbage on a read, heap corruption on a
        /// write. The size is read from the same <see cref="TypeInfo.ArrayDimensionSizes"/> the C#
        /// backend uses, so the two backends cannot drift on the element count.</para>
        ///
        /// <para><b>Shared by locals, globals AND class fields deliberately.</b> The first version
        /// of this fix lived inline in the locals loop, which left module-level `Dim g(4)` unsized
        /// — and because the indexing half of the fix removed the compile error that used to mask
        /// it, that program went from "does not build" to "builds and access-violates". Array
        /// FIELDS (`Public Cells(9) As Integer`) were the third site, reached once the parser
        /// started typing them as arrays at all. One helper, every site.</para>
        ///
        /// <para><see cref="MapType"/> tests <c>NetHandleTypeFullName</c> FIRST, so a
        /// handle-represented .NET array arrives here already spelled <c>BasicLang::NetRef</c> and
        /// must NOT be sized — it owns no native storage. Requiring the <c>std::vector</c>
        /// lowering keeps <c>T(n)</c> to the one shape where it means anything.</para>
        ///
        /// <para>A MULTI-DIMENSIONAL array sizes every rank at once, using vector's fill
        /// constructor: <c>Dim g(4, 3)</c> becomes
        /// <c>std::vector&lt;std::vector&lt;int32_t&gt;&gt;(4, std::vector&lt;int32_t&gt;(3))</c>,
        /// so all four rows exist before any <c>g[i][j]</c> runs. Every dimension must have a
        /// known size — a partially-sized declaration has no allocation to emit and falls through
        /// to the caller's default rather than being half-built.</para>
        /// </summary>
        private string SizedArrayInitializer(TypeInfo type, string mappedType)
        {
            if (type?.Kind != TypeKind.Array) return null;
            if (mappedType == null || !mappedType.StartsWith("BasicLang::Array<", StringComparison.Ordinal))
                return null;

            var sizes = type.ArrayDimensionSizes;
            if (sizes.Count == 0) return null;
            foreach (var size in sizes)
                if (size <= 0) return null;

            // Build inside-out: the innermost dimension is a plain sized vector, and each
            // enclosing dimension fills its slots with a copy of the one below. `innerType`
            // tracks the type the CURRENT dimension holds, so it grows a vector wrapper per step.
            var innerType = MapType(type.ElementType);
            var initializer = $"std::vector<{innerType}>({sizes[sizes.Count - 1]})";
            for (var dimension = sizes.Count - 2; dimension >= 0; dimension--)
            {
                innerType = $"std::vector<{innerType}>";
                initializer = $"std::vector<{innerType}>({sizes[dimension]}, {initializer})";
            }
            return initializer;
        }

        /// <summary>
        /// The in-class initializer for one field declaration — its DECLARED value, or storage for
        /// a sized array, or nothing.
        ///
        /// <para>⛔ The declared value was missing entirely, and silently: every instance field
        /// initializer was dropped. Measured on a class with five initialized public fields, C++
        /// printed <c>0,,0.000000,0.000000,False</c> where JavaScript printed
        /// <c>5,hi,2.5,1.5,true</c> — Integer, String, Double, Single and Boolean alike, so not
        /// one type's problem. A constructor that built on the value inherited the zero:
        /// <c>_n = _n + 3</c> over <c>= 5</c> answered <b>3</b> rather than 8.</para>
        ///
        /// <para>⚠ An IN-CLASS initializer is the right shape here rather than a constructor
        /// member-initializer list: the emitted class often has no constructor at all (just
        /// <c>~Box() = default;</c>), and C++ runs in-class initializers before any constructor
        /// body, in declaration order — which is VB's rule for field initializers too.</para>
        ///
        /// <para>⚠ The expression comes from the same two-branch form the STATIC path uses
        /// (<see cref="EmitStaticMemberInitializationsCore"/>), so an out-of-class static
        /// definition and an in-class instance one can never disagree about how a constant is
        /// spelled. Stated honestly, and matching what the module-global sibling's comment already
        /// records: the <c>is IRConstant -&gt; EmitConstant</c> arm is REDUNDANT — the base
        /// <c>GetValueName</c> routes an IRConstant to <c>EmitConstant</c> itself, and measured,
        /// replacing the whole ternary with a bare <c>GetValueName</c> passes every test. It is
        /// written this way for consistency with its two siblings, not because it protects
        /// anything, and no test can hold the choice.</para>
        ///
        /// <para>⚠ The array branch was the whole of this helper before, and stays: a C++ member
        /// has no other place to be given a size, and an empty vector member makes every
        /// <c>b.Cells(0)</c> an out-of-bounds access. It is reached only when there is no declared
        /// value, which is NOT a precedence decision — the analyzer refuses an initializer on an
        /// array-typed field ("Cannot assign value of type 'Integer' to variable of type
        /// 'Integer[]'"), so no field can carry both and swapping the two arms is an equivalent
        /// mutant.</para>
        ///
        /// <para>⛔ A STATIC field must not get one — an in-class initializer on a non-const
        /// static is not legal C++ — and its callers already guard on <c>IsStatic</c> before
        /// asking.</para>
        /// </summary>
        private string FieldInitializer(IRField field) =>
            FieldInitializerExpression(field) is { } expression ? $" = {expression}" : "";

        /// <summary>
        /// A field's initializer as an expression — its DECLARED value, or storage for a sized
        /// array — or null. One helper for both places it is spelled: the in-class initializer
        /// (<see cref="FieldInitializer"/>) and a class's <c>ctor_</c> step 2 (ADR-0015 D2), where
        /// the value is actually set.
        /// </summary>
        private string FieldInitializerExpression(IRField field)
        {
            if (field?.Initializer != null)
            {
                return field.Initializer is IRConstant constant
                    ? EmitConstant(constant)
                    : GetValueName(field.Initializer);
            }

            return SizedArrayInitializer(field?.Type, MapType(field?.Type));
        }

        private void DeclareLocalsAndTemporaries(IRFunction function)
        {
            // Declare local variables
            _localCppTypeByName.Clear();
            foreach (var local in function.LocalVariables)
            {
                var localType = MapType(local.Type);
                var localName = SanitizeName(local.Name);
                _localCppTypeByName[localName] = localType;
                if (localType != "void")
                {
                    // Foreign ::-qualified types (e.g. std::mutex) are opaque: default-construct
                    // with a plain declaration. A copy-list-init `= {}` would break non-copyable
                    // std types, and we can't know a foreign type's initializer shape anyway.
                    if (local.Type?.Kind == TypeKind.Foreign)
                    {
                        // A foreign local with an initializer is declared at its first write
                        // (some::type it = expr;) — skip the standalone declaration here.
                        if (_foreignLocalsInitInline.Contains(local.Name))
                            continue;
                        // A type-INFERRED foreign local's type is a synthetic member-path
                        // pseudo-type (not a real C++ type) — a standalone `pseudo-type x;`
                        // would not compile, and `auto x;` is illegal. It is always declared
                        // at its first write (auto x = expr;); never emit a bare declaration.
                        if (local.IsInferredType)
                            continue;
                        WriteLine($"{localType} {localName};");
                    }
                    else
                    {
                        var defaultVal = SizedArrayInitializer(local.Type, localType)
                                         ?? GetDefaultValue(local.Type);
                        WriteLine($"{localType} {localName} = {defaultVal};");
                    }
                }
            }

            // Declare temporaries with proper typing (skip void types; exception objects
            // are consumed at the throw site and never materialize as C++ values).
            // Foreign ::-qualified result temps are skipped too: a foreign member call's
            // pseudo-type (e.g. "std::mutex::lock") is not a real C++ type, so it can't be
            // declared — Visit(IRInstanceMethodCall) emits those calls as bare statements.
            var tempsByType = _allTemporaries
                .Where(t => t.Type?.Name != "Void" && MapType(t.Type) != "void")
                .Where(t => t.Type?.Kind != TypeKind.Foreign)
                // A GEP is folded into its use site and emits no assignment, so declaring its
                // temp would leave a never-written variable typed as the ELEMENT rather than a
                // pointer — dead, and misleading to anyone reading the generated source.
                .Where(t => t is not IRGetElementPtr)
                .Where(t => !IsEventRead(t) && t is not IRCall { FunctionName: "Delegate.Combine" or "Delegate.Remove" })
                // §8.4 / D-P12: an AddressOf result is declared at its assignment
                // (`auto t = Fn;`) because the IR carries only pointer-to-RETURN-type — the
                // parameter list is discarded at the analyzer — so no spelling here could name
                // the real function type. `Pointer To Integer t0 = {};` is what this filter
                // prevents, and for a Sub it would be `Pointer To Void`, which the void check
                // above does NOT catch: it tests the literal "void", not "Pointer To Void".
                .Where(t => t is not IRUnaryOp { Operation: UnaryOpKind.AddressOf })
                // #140: a captured Catch variable read from its environment IS a value (exception_ptr).
                .Where(t => !CppExceptionTypes.IsNetException(t.Type?.Name) || IsCapturedExceptionValue(t))
                // §11.1: a `<catchVar>.Message` read lowers to
                // BasicLang::String(v.what()) — its temp must be std::string
                // regardless of what the analyzer inferred (often Object -> void*).
                .GroupBy(t => _catchMessageAccesses.Contains(t) || IsCapturedExceptionMessage(t) || IsInheritedExceptionMessage(t) ? "std::string"
                              : IsCapturedExceptionValue(t) ? CapturedExceptionType
                              : MapType(t.Type))
                .ToList();

            foreach (var group in tempsByType)
            {
                var cppType = group.Key;
                var tempNames = group.Select(GetValueName).Distinct().ToList();

                foreach (var tempName in tempNames)
                {
                    WriteLine($"{cppType} {tempName} = {{}};");
                }
            }

            // #201: a by-copy AddressOf whose target the resolver names has a type to declare after
            // all (see CppCodeGenerator.Closures.cs), so it is declared here with the rest and never
            // at its assignment, where a goto past it would cross its initialization.
            foreach (var temp in _allTemporaries)
                if (temp is IRUnaryOp addressOf && _fallbackAddressOf.TryGetValue(addressOf, out var resolved))
                    WriteLine($"{FallbackAddressOfType(addressOf, resolved)} {GetValueName(addressOf)} = {{}};");

            if (function.LocalVariables.Count > 0 || _allTemporaries.Count > 0)
                WriteLine();
        }

        private string MapAccessModifier(AccessModifier access)
        {
            return access switch
            {
                AccessModifier.Public => "public",
                AccessModifier.Private => "private",
                AccessModifier.Protected => "protected",
                AccessModifier.Friend => "public",  // C++ doesn't have internal
                _ => "private"
            };
        }

        private void GenerateFunctionDeclaration(IRFunction function)
        {
            var returnType = MapReturnType(function);
            var functionName = SanitizeName(function.Name);

            var parameters = string.Join(", ",
                function.Parameters.Select(p => FormatParameter(p.Type, GetValueName(p), p.IsByRef)));

            var fnTemplate = TemplatePrefix(function.GenericParameters);
            if (fnTemplate != null) WriteLine(fnTemplate);
            WriteLine($"{returnType} {functionName}({parameters});");
        }

        /// <summary>
        /// Format one parameter: a ByRef parameter passes by NON-CONST C++ reference,
        /// type parameters pass by const-ref (safe for any T), everything else keeps its
        /// existing by-value form.
        ///
        /// <para><b>ByRef wins over every other rule</b>, including the const-ref one for
        /// type parameters: `const T&amp;` aliases the caller's object but forbids the write
        /// that is the whole point of ByRef. This single `&amp;` is what makes VB ByRef real on
        /// this backend for EVERY payload shape at once — <c>int32_t&amp;</c> for scalars,
        /// <c>Pt&amp;</c> for a value <c>Structure</c>, <c>std::vector&lt;T&gt;&amp;</c> for an
        /// array, and <c>shared_ptr&lt;T&gt;&amp;</c> for a class (so REBINDING the parameter
        /// to a different instance is visible to the caller, not merely mutating the pointee).
        /// It also needs no call-site marker: C++ binds an lvalue argument to a reference
        /// parameter silently, which is why <see cref="Visit(IRCall)"/> only has to
        /// materialize the arguments that are NOT lvalues.</para>
        /// </summary>
        private string FormatParameter(TypeInfo type, string name, bool isByRef = false)
        {
            var paramType = MapType(type);
            if (isByRef)
                return $"{paramType}& {name}";
            if (type != null && type.Kind == TypeKind.TypeParameter)
                return $"const {paramType}& {name}";
            return $"{paramType} {name}";
        }

        /// <summary>Constraints are dropped for C++ (parity with C# backend today); leave a trace.</summary>
        private void EmitConstraintsComment(List<GenericTypeParameter> typeParams)
        {
            if (typeParams == null) return;
            foreach (var tp in typeParams)
            {
                if (tp.Constraints != null && tp.Constraints.Count > 0)
                    WriteLine($"// constraints dropped: {tp.Name} As {string.Join(", ", tp.Constraints)}");
            }
        }
        
        private void GenerateFunction(IRFunction function)
        {
            _currentFunction = function;
            // Fresh dedupe per function (mirror CSharpBackend): the first statement must
            // always get a directive even if the previous function ended on the same line.
            _lastEmittedSourceLine = -1;
            _lastEmittedSourceFile = null;
            InitializeFunctionContext(function);

            // Generate signature
            var returnType = MapReturnType(function);
            var functionName = SanitizeName(function.Name);
            var parameters = string.Join(", ",
                function.Parameters.Select(p => FormatParameter(p.Type, GetValueName(p), p.IsByRef)));

            var fnTemplate = TemplatePrefix(function.GenericParameters);
            if (fnTemplate != null)
            {
                EmitConstraintsComment(function.GenericTypeParams);
                WriteLine(fnTemplate);
            }
            WriteLine($"{returnType} {functionName}({parameters})");
            WriteLine("{");
            Indent();

            DeclareLocalsAndTemporaries(function);

            // Generate body
            if (function.EntryBlock != null)
            {
                GenerateFunctionBody(function);
            }

            Unindent();
            WriteLine("}");
        }
        
        /// <summary>C++ labels cannot contain dots (block names like "if0.then" do).</summary>
        private string LabelName(string blockName) => blockName.Replace('.', '_') + _regionLabelSuffix;

        /// <summary>
        /// Appended to every emitted label and goto target while set. Used ONLY to keep the
        /// duplicate emissions of one body from defining the same C++ label twice when it
        /// contains control flow: the two copies of a Finally body (the catch(...) rethrow
        /// path <c>_fex</c> and the normal path <c>_fnorm</c>), and the §11.1 NetException
        /// ladder's copies of the catch-clause bodies (<c>_nex</c>) — each copy gets a
        /// distinct suffix so labels/gotos stay internally consistent yet globally unique.
        /// Empty everywhere else.
        /// </summary>
        private string _regionLabelSuffix = "";

        /// <summary>
        /// The blocks of the inline region being emitted right now (null outside any region).
        /// A goto to a block OUTSIDE it — an <c>Exit For</c> from a Try/Catch body to the enclosing
        /// loop's end, since ComputeInlineRegion leaves an enclosing construct's blocks out — must
        /// target the label as the top-level walker writes it, once and UNSUFFIXED. MEASURED: with
        /// the suffix, the §11.1 ladder's copy of a Catch body emitted `goto for1_end_nex;`,
        /// "label used but not defined".
        /// </summary>
        private HashSet<BasicBlock> _currentRegionBlocks;

        /// <summary>
        /// Every inline region open right now, innermost LAST, each with the label suffix it is
        /// being emitted under. An Exit or Continue may leave the innermost one and still land in
        /// another: <c>Exit Do</c> from a For Each inside a Do, all inside a Catch body's copy,
        /// whose labels carry that copy's suffix.
        /// </summary>
        private List<(HashSet<BasicBlock> Blocks, string Suffix)> _openRegions = new();

        /// <summary>The label a goto to <paramref name="target"/> must name from here: as the
        /// innermost open region holding it writes it, or the top-level walker (unsuffixed).</summary>
        private string GotoLabel(BasicBlock target)
        {
            for (var k = _openRegions.Count - 1; k >= 0; k--)
                if (_openRegions[k].Blocks.Contains(target))
                    return EndLabelName(target) + _openRegions[k].Suffix;
            return EndLabelName(target);
        }

        /// <summary>
        /// The Trys WITH A FINALLY whose try or catch body is being emitted right now, innermost
        /// LAST, each with every block its try and catch bodies own.
        /// </summary>
        private readonly List<(IRTryCatch Try, HashSet<BasicBlock> Owned)> _finallyFrames = new();

        private int _finallyExitCopies;

        /// <summary>
        /// A goto to <paramref name="target"/>, running every Finally it LEAVES first.
        ///
        /// <para>⛔ A goto out of a try block runs no handler — only a THROW reaches the
        /// <c>catch (...)</c> copy of the Finally — so a jump that leaves a Try must carry its own
        /// copy of the Finally, as the normal and exceptional exits already do. MEASURED: once
        /// <c>Exit For</c> inside a Try compiled (it was "jump to label 'for0_end'" before),
        /// <c>Try : If i = 2 Then Exit For : Finally : Print "finally"</c> printed nothing for
        /// the exiting iteration, where .NET runs the Finally. Every frame the target is outside
        /// of is left, innermost first; each copy gets its own label suffix, and while a copy is
        /// emitted the frames being left are popped, so an exit inside that Finally cannot re-run
        /// it.</para>
        /// </summary>
        /// <param name="jump">The statement that does the jumping, when it is not a goto to
        /// <paramref name="target"/>.</param>
        private void EmitGoto(BasicBlock target, string jump = null)
        {
            jump ??= $"goto {GotoLabel(target)};";

            // A jump to a block of the region being emitted leaves nothing. MEASURED without this:
            // the jumps between a Finally's own If arms were each given ANOTHER copy of that
            // Finally, and `fin-a` printed three times.
            if (_currentRegionBlocks == null || _currentRegionBlocks.Contains(target))
            {
                WriteLine(jump);
                return;
            }

            var leaving = new List<IRTryCatch>();
            for (int k = _finallyFrames.Count - 1; k >= 0; k--)
            {
                if (_finallyFrames[k].Owned.Contains(target)) break;
                leaving.Add(_finallyFrames[k].Try);
            }

            if (leaving.Count == 0)
            {
                WriteLine(jump);
                return;
            }

            WriteLine("{");
            Indent();
            EmitFinallyCopies(leaving);
            Unindent();
            WriteLine("}");
            WriteLine(jump);
        }

        /// <summary>
        /// One inline copy of each Finally in <paramref name="leaving"/> (innermost FIRST), for a
        /// jump or a <c>Return</c> that leaves those Trys. Each copy gets its own label suffix, and
        /// while a copy is emitted the frames being left are popped, so an exit inside that Finally
        /// cannot re-run it.
        /// </summary>
        private void EmitFinallyCopies(List<IRTryCatch> leaving)
        {
            var savedFrames = new List<(IRTryCatch, HashSet<BasicBlock>)>(_finallyFrames);
            foreach (var tc in leaving)
            {
                var at = _finallyFrames.FindIndex(f => ReferenceEquals(f.Try, tc));
                if (at >= 0) _finallyFrames.RemoveRange(at, _finallyFrames.Count - at);

                var savedSuffix = _regionLabelSuffix;
                _regionLabelSuffix = savedSuffix + $"_fx{_finallyExitCopies++}";
                var copyExit = LabelName(tc.EndBlock.Name + ".fxend");
                WriteLine("{");
                Indent();
                EmitInlineRegion(tc.FinallyBlock, tc.EndBlock, RegionEnd.GotoEnd, copyExit);
                Unindent();
                WriteLine($"{copyExit}: ;");
                WriteLine("}");
                _regionLabelSuffix = savedSuffix;
            }
            _finallyFrames.Clear();
            _finallyFrames.AddRange(savedFrames);
        }

        /// <summary>
        /// Emit a function body: the entry block, then every remaining block in creation
        /// order. BasicBlock.Successors is only populated by the ControlFlowGraph analysis
        /// pass (which codegen does not run), so successor-walking alone would silently
        /// drop every non-entry block (any If branch, loop continuation, post-Try code).
        /// Blocks consumed inline by structured statements (try/catch/finally bodies,
        /// foreach bodies) are excluded.
        /// </summary>
        private void GenerateFunctionBody(IRFunction function)
        {
            var visited = new HashSet<BasicBlock>();
            var consumed = CollectInlineEmittedBlocks(function);
            if (function.EntryBlock != null)
                GenerateBlock(function.EntryBlock, visited, consumed);
            foreach (var block in function.Blocks)
            {
                if (block == null || visited.Contains(block) || consumed.Contains(block)) continue;
                GenerateBlock(block, visited, consumed);
            }
        }

        private HashSet<BasicBlock> CollectInlineEmittedBlocks(IRFunction function)
        {
            // Structured constructs (For Each, Try/Catch) emit their body regions INLINE inside
            // the native C++ construct (range-for / try{}/catch{}). Everything in those regions —
            // not just the single entry block, but every block the body reaches (the `if0.then`/
            // `if0.end` split blocks of a nested If, a nested loop's blocks, ...) up to the
            // construct's EndBlock — is emitted there. The top-level block walker must therefore
            // treat the WHOLE region as consumed; otherwise those inner blocks land at function
            // scope AFTER the `return` as unreachable dead code (the original bug: control flow
            // inside a For Each/Try body was silently orphaned and never ran).
            var consumed = new HashSet<BasicBlock>();
            foreach (var block in function.Blocks)
            {
                foreach (var inst in block.Instructions)
                {
                    switch (inst)
                    {
                        case IRTryCatch tc:
                            AddRegion(consumed, ComputeInlineRegion(tc.TryBlock, tc.EndBlock));
                            foreach (var cc in tc.CatchClauses)
                                AddRegion(consumed, ComputeInlineRegion(cc.Block, tc.EndBlock));
                            AddRegion(consumed, ComputeInlineRegion(tc.FinallyBlock, tc.EndBlock));
                            break;
                        case IRForEach fe:
                            AddRegion(consumed, ComputeInlineRegion(fe.BodyBlock, fe.EndBlock));
                            break;
                    }
                }
            }
            return consumed;
        }

        private static void AddRegion(HashSet<BasicBlock> target, IReadOnlyList<BasicBlock> region)
        {
            foreach (var b in region) target.Add(b);
        }

        /// <summary>
        /// All blocks belonging to a structured construct's inline body region: every block
        /// reachable from <paramref name="entry"/> by control flow (branch targets AND nested
        /// structured-construct body/continuation edges), stopping at — and never including —
        /// the construct's <paramref name="boundary"/> (its EndBlock). The boundary block is the
        /// loop/try continuation; it holds code that runs AFTER the construct and is emitted at
        /// the enclosing scope, so it must not be pulled into the region. Blocks are returned in
        /// the function's creation order for stable, readable output. Reachability is computed
        /// from the IR's own branch/structured edges (not <c>BasicBlock.Successors</c>, which is
        /// only populated when a CFG pass has run), so it works on the un-optimized path too.
        ///
        /// <para>⛔ A block created BEFORE <paramref name="entry"/> is never part of the region.
        /// IRBuilder creates a construct's entry (and a Try's catch/finally entries) BEFORE it
        /// builds the body, so everything the body owns — a nested If, a whole nested loop — is
        /// created after the entry, while a block created earlier belongs to an ENCLOSING
        /// construct. Reachability alone could not tell them apart: an <c>Exit For</c> in a Try
        /// body branches to the enclosing loop's end block. MEASURED: that pulled the loop end,
        /// and the code after the loop including its <c>return</c>, INSIDE the try braces; the
        /// loop's normal exit then jumped into the try block — "jump to label 'for0_end'", a C++
        /// compile error, for any Exit For / Exit Do inside a Try or Catch. Left outside, the exit
        /// is a goto OUT of the try, which C++ allows (and unwinds correctly).</para>
        /// </summary>
        private IReadOnlyList<BasicBlock> ComputeInlineRegion(BasicBlock entry, BasicBlock boundary)
        {
            var region = new HashSet<BasicBlock>();
            if (entry == null || entry == boundary) return new List<BasicBlock>();

            var creationIndex = new Dictionary<BasicBlock, int>();
            for (int k = 0; k < _currentFunction.Blocks.Count; k++)
                creationIndex[_currentFunction.Blocks[k]] = k;
            var entryIndex = creationIndex.TryGetValue(entry, out var ei) ? ei : -1;
            bool OwnedByOuterConstruct(BasicBlock b) =>
                entryIndex >= 0 && creationIndex.TryGetValue(b, out var bi) && bi < entryIndex;

            // An Exit or Continue of a loop whose body this region does not contain LEAVES the region (MSIL's
            // #226 rule, MSILCodeGenerator.CollectRegionBlocks; IRLoops.BodyRegion's too). The
            // creation-order test above cannot see it when the region's entry was created AFTER the
            // loop's end block, which is exactly ClosureLowering's per-iteration try (ADR-0014 A1):
            // its entry block is inserted into an existing loop body, so the walk followed the Exit
            // into everything after the loop and wrote it inside the try ("cannot jump from this goto
            // statement to its label", measured on t172 E06/E07 under #140).
            var loopByJumpTarget = IRLoops.ByJumpTarget(IRLoops.Of(_currentFunction));
            bool LeavesRegion(BasicBlock from, BasicBlock to) =>
                from.GetTerminator() is IRBranch jump && (jump.IsLoopExit || jump.IsLoopContinue) && ReferenceEquals(jump.Target, to)
                && loopByJumpTarget.TryGetValue(to, out var left) && left.Body != null && !region.Contains(left.Body);

            var stack = new Stack<BasicBlock>();
            stack.Push(entry);
            while (stack.Count > 0)
            {
                var block = stack.Pop();
                if (block == null || block == boundary || !region.Add(block)) continue;
                foreach (var succ in ControlFlowTargets(block))
                    if (succ != null && succ != boundary && !region.Contains(succ) && !OwnedByOuterConstruct(succ)
                        && !LeavesRegion(block, succ))
                        stack.Push(succ);
            }

            // Emit in creation order (stable); the goto/label model makes order non-semantic.
            return _currentFunction.Blocks.Where(region.Contains).ToList();
        }

        /// <summary>
        /// The control-flow successor blocks of <paramref name="block"/> as the IR defines them:
        /// branch/conditional-branch targets, plus the body/continuation blocks carried by
        /// nested structured constructs (For Each -&gt; Body/End, Try -&gt; Try/Catch/Finally/End).
        /// Mirrors the edge set <see cref="ControlFlowGraph"/> builds, but read straight off the
        /// instructions so it does not depend on a CFG pass having run.
        /// </summary>
        private static IEnumerable<BasicBlock> ControlFlowTargets(BasicBlock block)
        {
            foreach (var inst in block.Instructions)
            {
                switch (inst)
                {
                    case IRBranch br:
                        if (br.Target != null) yield return br.Target;
                        break;
                    case IRConditionalBranch cb:
                        if (cb.TrueTarget != null) yield return cb.TrueTarget;
                        if (cb.FalseTarget != null) yield return cb.FalseTarget;
                        break;
                    case IRSwitch sw:
                        if (sw.DefaultTarget != null) yield return sw.DefaultTarget;
                        foreach (var (_, target) in sw.Cases)
                            if (target != null) yield return target;
                        // ⛔ PATTERN CASES TOO — and they are the ones that matter: the parser
                        // routes EVERY case value into PatternCases and leaves Cases empty (see
                        // ControlFlowGraph, which this method mirrors). Missing them, a Select's
                        // case bodies were never part of an enclosing Try's region, so they were
                        // emitted OUTSIDE the try braces and the switch jumped back in — MEASURED:
                        // `Try : Select Case n : Case 7 ...` failed to compile with
                        // "jump to label 'switch0_end'" (a goto into a try block is ill-formed).
                        foreach (var patternCase in sw.PatternCases ?? Enumerable.Empty<IRPatternCase>())
                            if (patternCase?.Target != null) yield return patternCase.Target;
                        break;
                    case IRForEach fe:
                        if (fe.BodyBlock != null) yield return fe.BodyBlock;
                        if (fe.EndBlock != null) yield return fe.EndBlock;
                        break;
                    case IRTryCatch tc:
                        if (tc.TryBlock != null) yield return tc.TryBlock;
                        foreach (var cc in tc.CatchClauses)
                            if (cc.Block != null) yield return cc.Block;
                        if (tc.FinallyBlock != null) yield return tc.FinallyBlock;
                        if (tc.EndBlock != null) yield return tc.EndBlock;
                        break;
                }
            }
        }

        private void GenerateBlock(BasicBlock block, HashSet<BasicBlock> visited, HashSet<BasicBlock> consumed)
        {
            if (visited.Contains(block)) return;
            visited.Add(block);

            // Label (if needed); trailing ';' keeps a label at block end valid C++
            if (block.Predecessors.Count > 1 || block != _currentFunction.EntryBlock)
            {
                Unindent();
                WriteLine($"{LabelName(block.Name)}: ;");
                Indent();
            }

            // Instructions
            foreach (var instruction in block.Instructions)
            {
                // ADR-0016: the base call is the ctor_ prologue (base ctor_ and field initializers),
                // written where the IR places it and with no line directive of its own — exactly
                // the text E11 wrote after the last argument-evaluating instruction.
                if (instruction is IRBaseConstructorCall)
                {
                    instruction.Accept(this);
                    continue;
                }
                if (instruction.SourceLine > 0)
                    EmitLineDirective(instruction.SourceLine, _currentFunction?.SourceFilePath);
                else
                    EmitLineReset();
                instruction.Accept(this);
            }

            // Process successors (populated only when a CFG pass has run — e.g. the optimizer's
            // DeadCodeEliminationPass — otherwise empty). Skip blocks CONSUMED by a structured
            // statement (a For Each body, or a try/catch/finally body): those are emitted inline
            // by Visit(IRForEach)/Visit(IRTryCatch), so following a CFG edge into them here would
            // emit them a SECOND time as a stray labeled block.
            foreach (var successor in block.Successors.Where(s => !visited.Contains(s) && !consumed.Contains(s)))
            {
                GenerateBlock(successor, visited, consumed);
            }
        }
        
        private void GenerateMainFunction(IRModule module)
        {
            WriteLine("int main(int argc, char* argv[])");
            WriteLine("{");
            Indent();
            
            var mainFunc = module.Functions.FirstOrDefault(f =>
                f.Name.Equals("Main", StringComparison.OrdinalIgnoreCase));
            
            if (mainFunc != null)
            {
                var functionName = SanitizeName(mainFunc.Name);
                if (mainFunc.ReturnType.Name == "Void")
                {
                    WriteLine($"{functionName}();");
                }
                else
                {
                    WriteLine($"auto result = {functionName}();");
                    WriteLine("cout << result << endl;");
                }
            }
            else
            {
                WriteLine("cout << \"No Main function found\" << endl;");
            }
            
            WriteLine("return 0;");
            Unindent();
            WriteLine("}");
        }
        
        protected override void InitializeTypeMap()
        {
            base.InitializeTypeMap();
            
            // C++ specific mappings
            _typeMap["Integer"] = "int32_t";
            _typeMap["Long"] = "int64_t";
            _typeMap["Single"] = "float";
            _typeMap["Double"] = "double";
            _typeMap["String"] = "std::string";
            _typeMap["Boolean"] = "bool";
            _typeMap["Char"] = "char";
            _typeMap["Void"] = "void";
            _typeMap["Object"] = "void*";
            _typeMap["Byte"] = "uint8_t";
            _typeMap["Short"] = "int16_t";
            _typeMap["SByte"] = "int8_t";
            _typeMap["UByte"] = "uint8_t";
            _typeMap["UShort"] = "uint16_t";
            _typeMap["UInteger"] = "uint32_t";
            _typeMap["ULong"] = "uint64_t";
            // No "Decimal" entry: P1 lowers Decimal as the native BasicLang::Decimal value
            // struct via the NativeOwned branch in MapType (the old `long double` mapping
            // was a lossy stand-in with no reachable green path — Decimal is registry-gated).
        }
        

        private string MapBinaryOperator(BinaryOpKind op) => op switch
        {
            BinaryOpKind.Add => "+",
            BinaryOpKind.Sub => "-",
            BinaryOpKind.Mul => "*",
            BinaryOpKind.Div => "/",
            BinaryOpKind.Mod => "%",
            BinaryOpKind.And => "&",
            BinaryOpKind.Or => "|",
            // ⚠ `&&`/`||` here only short-circuits where the operand tree is rendered INLINE —
            // i.e. RenderInline, which is the `When`-guard position. In the statement position
            // Visit(IRBinaryOp) receives operands IRBuilder has already emitted as separate
            // instructions, so the right side has been evaluated before this operator text is
            // ever consulted and no spelling can undo that. Making the statement position
            // genuinely short-circuit needs control-flow lowering in IRBuilder — deliberately a
            // separate change, behind an execution test.
            BinaryOpKind.AndAlso => "&&",
            BinaryOpKind.OrElse => "||",
            BinaryOpKind.Xor => "^",
            BinaryOpKind.Shl => "<<",
            BinaryOpKind.Shr => ">>",
            BinaryOpKind.Concat => "+",
            // `\` (integer division). Both operands are integral by the time we get here —
            // IRBuilder converts a floating operand to Long, rounding half to even (ADR-0005
            // D1; the analyzer ACCEPTS floating operands, it does not reject them) — so C++ `/`
            // on integers truncates toward zero exactly as VB requires. Before that conversion
            // a Double operand divided in floating point here and only the int64_t temp's
            // implicit conversion truncated the QUOTIENT: 7.5 \ 2 printed 3, not VB's 4. (So
            // there is no truncation code of this backend's own to remove.) The RESULT WIDTH is
            // what makes this safe: SemanticAnalyzer types the result by the widened operand type, so
            // the temp this lands in is int64_t for a 64-bit division. It used to be
            // hardcoded to Integer, which would have made this arm emit a silent modulo-2^32
            // truncation instead of the loud syntax error the missing arm produced.
            BinaryOpKind.IntDiv => "/",
            _ => throw new NotSupportedException(
                $"The C++ backend has no operator text for BinaryOpKind.{op}. " +
                "Returning a placeholder here would emit invalid C++ while the compiler " +
                "reported success — add an arm above instead.")
        };

        private string MapUnaryOperator(UnaryOpKind op) => op switch
        {
            UnaryOpKind.Neg => "-",
            UnaryOpKind.Not => "!",
            UnaryOpKind.BitwiseNot => "~",
            UnaryOpKind.Inc => "++",
            UnaryOpKind.Dec => "--",
            // §8.4 / P2a-2 Task 11: a method reference is just the function's name in C++, the
            // same answer CSharpBackend gives. A bare function name converts to std::function
            // (BasicLang delegates) and to a function pointer (a callback registration), so no
            // operator text is needed on either path. Before this arm existed the default below
            // emitted a literal "?" INTO THE GENERATED SOURCE — invalid C++, silently, with no
            // capability refusal to catch it.
            UnaryOpKind.AddressOf => "",
            _ => throw new NotSupportedException(
                $"The C++ backend has no operator text for UnaryOpKind.{op}. " +
                "Returning a placeholder here would emit invalid C++ while the compiler " +
                "reported success — add an arm above instead.")
        };
        
        private string MapCompareOperator(CompareKind cmp) => cmp switch
        {
            CompareKind.Eq => "==",
            CompareKind.Ne => "!=",
            CompareKind.Lt => "<",
            CompareKind.Le => "<=",
            CompareKind.Gt => ">",
            CompareKind.Ge => ">=",
            _ => throw new NotSupportedException(
                $"The C++ backend has no operator text for CompareKind.{cmp}. " +
                "Returning a placeholder here would emit invalid C++ while the compiler " +
                "reported success — add an arm above instead.")
        };

        /// <summary>
        /// Whether <paramref name="value"/> is bound to a REAL name — a declared identifier
        /// (parameter, local, global, field of the emitting class or a base) or a plain
        /// auto-property of the emitting class or a base — rather than a temp. The IR renames a
        /// computed value after its assignment target (<c>P = P + 10</c> is an
        /// <see cref="IRBinaryOp"/> NAMED <c>P</c>, with no <see cref="IRAssignment"/>), so a name
        /// this answers false for decays to a temp and the store is lost.
        /// </summary>
        private bool IsNamedDestination(IRValue value)
        {
            if (value == null) return false;
            if (string.IsNullOrEmpty(value.Name)) return false;
            return _declaredIdentifiers.Contains(value.Name) || IsStorageAutoProperty(value.Name);
        }

        /// <summary>
        /// #218 / #254: whether <paramref name="rawName"/>, used bare inside a member of the class
        /// being emitted, names a PLAIN auto-property of it or of a base — storage, exactly like a
        /// field: <see cref="GenerateProperty"/> gives it a data member of its own name, and
        /// ADR-0007 leaves a bare use of it as that name (only an ACCESSOR-BACKED property is
        /// lowered to <c>Me.P</c>). The first declaration of the name walking up from the
        /// emitting class decides, as in <see cref="InheritedStaticGuard"/>.
        ///
        /// <para>⛔ Without it, <c>P = P + 10</c>, <c>P += 20</c>, <c>Count += 1</c> and
        /// <c>S = S * 10</c> emitted <c>t0 = P + 10;</c> and DROPPED the store, on this backend
        /// alone, while a plain <c>P = 5</c> (an <see cref="IRAssignment"/>) still landed.</para>
        ///
        /// <para>⚠ It is a DESTINATION question only, and that is why such a property is not
        /// added to <c>_declaredIdentifiers</c> beside the fields. That set also answers "does
        /// this value name SHADOW a type?" (<see cref="StaticMemberQualifier"/>,
        /// <see cref="StaticCallTarget"/>, <see cref="FieldReadExpression"/>), and a property is
        /// very often named after its own type: MEASURED, registering it there turned
        /// <c>DateTime.Now</c> inside a class with <c>Property DateTime As DateTime</c> from
        /// <c>BasicLang::DateTime::Now()</c> (runs) into <c>DateTime.Now</c> (does not compile).
        /// VB binds a Shared member through such a name to the TYPE.</para>
        /// </summary>
        private bool IsStorageAutoProperty(string rawName)
        {
            if (_emittingClass == null || string.IsNullOrEmpty(rawName)) return false;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var cls = _emittingClass; cls != null && seen.Add(cls.Name ?? ""); )
            {
                if (cls.Fields?.Any(f => string.Equals(f?.Name, rawName, StringComparison.OrdinalIgnoreCase)) ?? false)
                    return false;
                var prop = cls.Properties?.FirstOrDefault(p => string.Equals(p?.Name, rawName, StringComparison.OrdinalIgnoreCase));
                if (prop != null) return !prop.IsAccessorBacked;

                if (string.IsNullOrEmpty(cls.BaseClass) || _module?.Classes == null
                    || !_module.Classes.TryGetValue(cls.BaseClass, out var next) || ReferenceEquals(next, cls))
                    break;
                cls = next;
            }
            return false;
        }

        /// <summary>
        /// The C++ spelling of a <c>Nothing</c> constant of <paramref name="type"/> (#173):
        /// <c>nullptr</c>, except for the three reference-type representations this backend holds
        /// as VALUES with no conversion from <c>nullptr</c>, which get their EMPTY value — the
        /// value <see cref="GetDefaultValue"/> already gives an unassigned declaration of the same
        /// type. In VB <c>Dim s As String</c> IS <c>Dim s As String = Nothing</c>, and this
        /// backend lowers the first to <c>""</c> (IRBuilder.CreateDefaultValue likewise returns
        /// <c>""</c> from a String Function that falls off its end, on every backend).
        /// <list type="bullet">
        /// <item><description><c>std::string</c>: <c>std::string s = nullptr</c> compiles and is
        /// undefined behaviour — the typed literal <c>New String() {"a", Nothing}</c> segfaulted
        /// on it, measured — and <c>"[" + nullptr</c> does not compile.</description></item>
        /// <item><description><c>BasicLang::Array&lt;T&gt;</c> (CppArrayRuntime): a shared
        /// handle whose DEFAULT is its null state (#196) — <c>Array&lt;T&gt;{}</c> is Nothing,
        /// a handle with no storage, and <c>EmitNullTest</c> tells it from an EMPTY array, as
        /// .NET does. An empty array is never spelled this way (see
        /// <see cref="RenderInline"/>'s array-literal arm).</description></item>
        /// <item><description><c>BasicLang::NetRef</c>: <c>{}</c> is the empty handle, which is
        /// what Nothing crosses as (spec §8.2's handle 0) — GetDefaultValue's own
        /// answer.</description></item>
        /// </list>
        ///
        /// <para>⚠ A DIVERGENCE, recorded: VB tells <c>Nothing</c> from <c>""</c> only through
        /// <c>Is Nothing</c> and <c>Case Is Nothing</c>, which on C++ both go through
        /// <c>EmitNullTest</c> and test EMPTINESS for a String (ADR-0011 D3), so
        /// <c>"" Is Nothing</c> is True here and False elsewhere. C#, JavaScript and MSIL keep a
        /// real null. Keyed on the MAPPED spelling, so a registry handle type and a
        /// marker-carrying one (§8.5) cannot take different answers.</para>
        /// </summary>
        private string NothingOf(TypeInfo type)
        {
            // An untyped Nothing (Object — no store site re-typed it) never reaches MapType.
            if (type == null || type.Kind == TypeKind.Void
                || string.Equals(type.Name, "Object", StringComparison.OrdinalIgnoreCase))
            {
                return "nullptr";
            }

            var mapped = MapType(type);
            if (mapped.StartsWith("BasicLang::Array<", StringComparison.Ordinal)
                || string.Equals(mapped, "std::string", StringComparison.Ordinal)
                || string.Equals(mapped, "BasicLang::NetRef", StringComparison.Ordinal))
            {
                return mapped + "{}";
            }

            // #186: a VALUE type's Nothing is its default (IRBuilder.NothingAs) — a Structure, an
            // enum, a P1 native struct, and `T{}` for a type parameter, which is also nullptr / ""
            // when T is a reference type, as above.
            if (TypeInfo.NothingIsDefaultValue(type))
            {
                return mapped + "{}";
            }

            return "nullptr";
        }

        private string GetDefaultValue(TypeInfo type)
        {
            if (type == null) return "{}";

            // §8.5's category marker, tested BEFORE the name switch — for the same reason
            // MapType tests it first. A handle-represented .NET String() is NAMED "String" and
            // would otherwise be initialized to `""`, i.e. a std::string initializer on a
            // BasicLang::NetRef. `{}` is the empty handle, which is what Nothing crosses as
            // (§8.2's handle 0).
            if (type.NetHandleTypeFullName != null) return "{}";

            var typeName = type.Name?.ToLower() ?? "";

            return typeName switch
            {
                "integer" or "int" => "0",
                "long" => "0LL",
                "single" or "float" => "0.0f",
                "double" => "0.0",
                "boolean" or "bool" => "false",
                "char" => "'\\0'",
                "string" => "\"\"",
                // Collections are std::shared_ptr (reference semantics): default to nullptr,
                // matching .NET (a `Dim l As List(Of Integer)` without New is null; a member
                // call on it throws, mirroring NullReferenceException — no null guard added).
                _ when IsCollectionType(type) => "nullptr",
                // An unsized array (`Dim a() As Integer`) is Nothing, as on .NET: `{}` is the
                // default-constructed BasicLang::Array, a handle with no storage (#196).
                _ when type.Kind == TypeKind.Array => "{}",
                _ when type.Kind == TypeKind.Pointer => "nullptr",
                // P1 relies on this `{}` fallback: it zero-inits the five NativeOwned value
                // structs to exactly their spec §6.2 pinned defaults (DateTime.MinValue /
                // TimeSpan.Zero / Guid.Empty / 0D / DateTimeOffset MinValue+00:00) and gives
                // StringBuilder (a shared_ptr) null, matching .NET — no per-type entry needed.
                _ => "{}"
            };
        }

        protected override string EmitConstant(IRConstant constant)
        {
            // An enum member with a value of its own (`Dark = 3`) arrives folded to that number.
            if (constant.Type?.Kind == TypeKind.Enum && constant.Value is (sbyte or byte or short or ushort or int or uint or long or ulong)
                && _module?.Enums.ContainsKey(constant.Type.Name) == true)
                return $"static_cast<{MapType(constant.Type)}>({Convert.ToString(constant.Value, CultureInfo.InvariantCulture)})";

            if (constant.Value == null)
                return NothingOf(constant.Type);

            if (constant.Value is string str)
                return $"\"{EscapeString(str)}\"";

            if (constant.Value is char ch)
            {
                // ⛔ NON-ASCII IS REFUSED, NOT EMITTED. BasicLang Char is a UTF-16 code unit
                // (0..65535), but this backend maps it to an 8-bit C++ `char` and the literal
                // was spliced in as its RAW UTF-8 BYTES inside single quotes — the measured
                // emission for "é"c is 27 C3 A9 27, which C++ reads as a MULTICHARACTER literal
                // of type int and then narrows to its last byte. g++ itself diagnoses this
                // (-Wmultichar, "overflow ... changes value from 50089 to -87"); the build just
                // passes -w.
                //
                // THREE distinct silent miscompiles fell out of that one byte, all measured:
                // AscW("é"c) returned 169 instead of 233; two DIFFERENT characters compared
                // EQUAL, because U+00E9 and U+0429 both end in A9; and a Select Case label on a
                // non-ASCII Char could never match its own subject.
                //
                // ⛔ REFUSING IS DELIBERATE AND IS NOT A STEP TOWARD WIDENING. Widening Char to
                // 16 bits ALONE would create a worse inconsistency: String maps to std::string,
                // i.e. UTF-8 BYTES, and Len("é") is already 2 natively against 1 on .NET. A Char
                // that can hold U+03C0 sitting beside a String that can never index to one
                // breaks every String/Char seam simultaneously — the fill constructor, `s & c`,
                // and `cout << c`, which for char16_t is a DELETED overload in C++20. The real
                // fix is ONE decision about the C++ string representation covering Char, Len,
                // Mid and indexing together, and it belongs in a spec rather than here.
                //
                // ⛔ DO NOT "fix" this by hex-escaping instead. `\x` + ToString("x2") is a
                // MINIMUM width, so U+0429 emits '\x429', which g++ truncates mod 256 to 0x29 —
                // ASCII ')'. That converts a harmlessly dead Select Case arm into one that
                // spuriously matches a real ')'. Measured end to end.
                if (ch > 0x7F)
                {
                    throw new CppCapabilityException(new List<string>
                    {
                        $"the Char literal U+{(int)ch:X4} is above U+007F and has no C++ "
                        + "lowering: this backend represents Char as an 8-bit char, so the "
                        + "literal would be silently truncated to a single byte — two different "
                        + "characters could then compare equal, and a Select Case label could "
                        + "never match. Use a String literal instead, or an ASCII Char."
                    });
                }

                return $"'{EscapeChar(ch)}'";
            }

            if (constant.Value is bool b)
                return b ? "true" : "false";

            if (constant.Value is float f)
                return CppFloatLiteral(f);

            if (constant.Value is double d)
                return CppDoubleLiteral(d);

            // ⛔ C++ HAS NO NEGATIVE LITERALS: `-2147483648` is `-(2147483648)`, and 2147483648 does
            // not fit int, so the expression is typed `long` — the minimum Integer silently became
            // a 64-bit value. MEASURED: `BasicLang::IntDiv(-2147483648, -1)` saw an int64
            // dividend, found no overflow, and wrapped 2147483648 back into the Integer, where .NET
            // throws OverflowException. `9223372036854775808LL` fits NO signed type (a hard error).
            // Each minimum is spelled as (min + 1) - 1, which keeps its own type.
            if (constant.Value is long l)
                return l == long.MinValue ? "(-9223372036854775807LL - 1)" : l.ToString(CultureInfo.InvariantCulture) + "LL";

            if (constant.Value is int i32 && i32 == int.MinValue)
                return "(-2147483647 - 1)";

            // P1 Decimal literal: emit the exact .NET bit pattern
            // through the engine, never a lossy double literal. GetBits: [0..2] = 96-bit
            // magnitude (lo/mid/hi), [3] = flags (scale in bits 16-23, sign in bit 31).
            if (constant.Value is decimal dec)
            {
                var bits = decimal.GetBits(dec);
                var lo = unchecked((uint)bits[0]);
                var mid = unchecked((uint)bits[1]);
                var hi = unchecked((uint)bits[2]);
                var neg = (bits[3] & int.MinValue) != 0;
                var scale = (bits[3] >> 16) & 0xFF;
                // The engine canonicalizes -0 to +0 (documented divergence, unobservable
                // through ToString) — emit a signed zero as unsigned so FromParts round-trips.
                if (lo == 0 && mid == 0 && hi == 0)
                    neg = false;
                return $"BasicLang::Decimal::FromParts({lo}u, {mid}u, {hi}u, {(neg ? "true" : "false")}, {scale})";
            }

            // What still reaches here is integral (Integer, Short, Byte, …). Invariant because
            // a NEGATIVE one is culture-sensitive: sv-SE's NegativeSign is U+2212, which emitted
            // `int32_t n = −7;` — not a C++ token. (.NET writes ASCII digits in every culture;
            // the sign is the only part that varies for an integer.)
            return Convert.ToString(constant.Value, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// A <c>Single</c> constant as C++ source: a valid <c>float</c> literal, culture-invariant,
        /// that parses back to the SAME float (sign of zero included), or a
        /// <c>std::numeric_limits&lt;float&gt;</c> expression for NaN and ±Infinity.
        ///
        /// <para>⛔ This replaced <c>$"{f}f"</c>, measured wrong four ways:
        /// (1) an INTEGRAL value dropped its point — <c>= 400</c>, <c>= 0</c> and <c>= 5.0</c> all
        /// emitted <c>400f</c>/<c>0f</c>/<c>5f</c>, which C# accepts and C++ rejects (MSVC C3688,
        /// "invalid literal suffix 'f'"): the suffix needs a '.' or an exponent in front of it, and
        /// the game template's own <c>Public X As Single = 400</c> hit it;
        /// (2) CurrentCulture — de-DE emitted <c>2,5f</c>, sv-SE <c>−3,75f</c> with a U+2212 minus;
        /// (3) <c>-0.0</c> emitted <c>-0f</c>; (4) NaN and ∞ emitted <c>NaNf</c> and <c>∞f</c>.</para>
        ///
        /// <para>"R" is the shortest string that round-trips (.NET Core 3.0+), so no precision is
        /// added or lost; ".0" is appended only when that string has neither a point nor an
        /// exponent. <c>-0.0f</c> is unary minus on <c>0.0f</c>, which C++ evaluates to −0.0.</para>
        ///
        /// <para>⚠ NaN has no literal, and <c>quiet_NaN()</c> is POSITIVE where .NET's folded NaN
        /// (∞ − ∞ on x64) has its sign bit set. No BasicLang operation on this backend can observe a
        /// NaN's sign or payload, so this is not chased. The <c>std::numeric_limits</c> spellings
        /// need <c>&lt;limits&gt;</c>, which both header emitters now include unconditionally.
        /// ⚠ MSVC's STL reaches it transitively through the other std headers (measured), so a
        /// compile-and-run test cannot tell whether the explicit include is there — only the
        /// emitted text can.</para>
        /// </summary>
        internal static string CppFloatLiteral(float value)
        {
            if (float.IsNaN(value)) return "std::numeric_limits<float>::quiet_NaN()";
            if (float.IsPositiveInfinity(value)) return "std::numeric_limits<float>::infinity()";
            if (float.IsNegativeInfinity(value)) return "-std::numeric_limits<float>::infinity()";
            return WithFloatingPoint(value.ToString("R", CultureInfo.InvariantCulture)) + "f";
        }

        /// <summary>
        /// A <c>Double</c> constant as C++ source — the <see cref="CppFloatLiteral"/> rules, with
        /// no suffix. ⛔ There was NO Double arm before: a Double fell through to a bare
        /// CurrentCulture <c>ToString()</c>, and two of the results COMPILED WRONG rather than
        /// failing. On de-DE, <c>V = 2.5</c> emitted <c>V = 2,5;</c> — the comma operator — so the
        /// build succeeded and V held 2. And <c>-0.0</c> emitted <c>-0</c>, integer negation of 0,
        /// i.e. +0.0: <c>1 / NZ</c> printed inf instead of -inf. Both measured end to end under
        /// MSVC. An integral value emitted the INT literal <c>400</c>; ∞ emitted a bare <c>∞</c>.
        /// </summary>
        internal static string CppDoubleLiteral(double value)
        {
            if (double.IsNaN(value)) return "std::numeric_limits<double>::quiet_NaN()";
            if (double.IsPositiveInfinity(value)) return "std::numeric_limits<double>::infinity()";
            if (double.IsNegativeInfinity(value)) return "-std::numeric_limits<double>::infinity()";
            return WithFloatingPoint(value.ToString("R", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Makes an invariant "R" rendering a C++ FLOATING literal: "400" and "-0" gain ".0";
        /// "2.5", "1E+20" and "1.5E-05" are already floating and pass through unchanged.
        /// </summary>
        private static string WithFloatingPoint(string roundTrip) =>
            roundTrip.IndexOfAny(FloatingLiteralMarks) >= 0 ? roundTrip : roundTrip + ".0";

        private static readonly char[] FloatingLiteralMarks = { '.', 'E', 'e' };

        protected new string EscapeString(string str)
        {
            return str.Replace("\\", "\\\\")
                     .Replace("\"", "\\\"")
                     .Replace("\n", "\\n")
                     .Replace("\r", "\\r")
                     .Replace("\t", "\\t");
        }

        protected new string EscapeChar(char ch)
        {
            if (ch == '\0') return "\\0";   // #186: Nothing into a Char is ChrW(0)
            if (ch == '\'') return "\\'";
            if (ch == '\\') return "\\\\";
            if (ch == '\n') return "\\n";
            if (ch == '\r') return "\\r";
            if (ch == '\t') return "\\t";
            return ch.ToString();
        }

        private void Write(string text) => _output.Append(text);

        private void EmitLineDirective(int sourceLine, string sourceFile)
        {
            if (!_options.EmitLineDirectives || _suppressLineDirectives) return;
            if (sourceLine <= 0 || string.IsNullOrEmpty(sourceFile)) return;
            // C++ #line filenames are ESCAPE-PROCESSED string literals — unlike C#'s
            // (CSharpBackend.EmitLineDirective takes the path verbatim). A raw Windows
            // path breaks the compile: "C:\Users\..." contains \U, a malformed
            // universal-character-name. Forward slashes are accepted by MSVC/clang/gcc.
            var normalized = sourceFile.Replace('\\', '/');
            if (sourceLine == _lastEmittedSourceLine &&
                string.Equals(normalized, _lastEmittedSourceFile, StringComparison.OrdinalIgnoreCase))
                return;
            _lastEmittedSourceLine = sourceLine;
            _lastEmittedSourceFile = normalized;
            // Column-0, unindented, bypassing WriteLine's indent — same rationale as the C# backend.
            _output.AppendLine($"#line {sourceLine} \"{normalized}\"");
        }

        // C++ has no `#line hidden`: optimizer-synthesized instructions (SourceLine == 0)
        // are re-pointed at the generated file ITSELF so the line table maps them to real
        // lines instead of smearing them onto the last user statement.
        private void EmitLineReset()
        {
            if (!_options.EmitLineDirectives || _suppressLineDirectives) return;
            if (_lastEmittedSourceFile == null) return;   // already in generated-file coordinates
            if (string.IsNullOrEmpty(_currentGeneratedFileName)) return;
            _lastEmittedSourceLine = -1;
            _lastEmittedSourceFile = null;
            // `#line N` numbers the line FOLLOWING the directive. The directive lands on
            // physical line (newlines-so-far + 1), so N = newlines + 2. O(buffer) scan,
            // bounded by mapped->synthesized transitions — Debug-only cost, measured fine.
            int newlines = 0;
            for (int i = 0; i < _output.Length; i++) if (_output[i] == '\n') newlines++;
            _output.AppendLine($"#line {newlines + 2} \"{_currentGeneratedFileName}\"");
        }

        /// <summary>
        /// Generate extern declaration for C library interop
        /// </summary>
        private void GenerateExternDeclaration(IRExternDeclaration externDecl)
        {
            // Skip if this is a platform-specific extern
            if (string.IsNullOrEmpty(externDecl.LibraryName) && externDecl.PlatformImplementations.Count > 0)
            {
                // This is a platform-specific extern, check for C++ implementation
                if (externDecl.PlatformImplementations.TryGetValue("Cpp", out var impl))
                {
                    WriteLine(impl);
                }
                return;
            }

            // Build the function declaration
            var returnType = externDecl.IsFunction
                ? MapType(externDecl.ReturnType)
                : "void";

            var paramList = new List<string>();
            foreach (var param in externDecl.Parameters)
            {
                var paramType = MapType(param.Type);
                var paramName = SanitizeName(param.Name);

                // Handle ByRef parameters
                if (param.IsByRef)
                {
                    paramList.Add($"{paramType}& {paramName}");
                }
                else
                {
                    paramList.Add($"{paramType} {paramName}");
                }
            }

            var methodName = SanitizeName(externDecl.Name);
            WriteLine($"{returnType} {methodName}({string.Join(", ", paramList)});");
        }

        private void WriteLine(string text = "")
        {
            if (!string.IsNullOrEmpty(text))
            {
                _output.Append(new string(' ', _indentLevel * _options.IndentSize));
                _output.AppendLine(text);
            }
            else
            {
                _output.AppendLine();
            }
        }
    }

    public class CppCodeGenOptions
    {
        public int IndentSize { get; set; } = 4;
        public bool GenerateComments { get; set; } = true;
        public bool GenerateMainFunction { get; set; } = true;
        public string Namespace { get; set; } = "BasicLang";
        /// <summary>Emit C++ #line directives mapping statements back to their .bas source
        /// (native source-level debugging). Default false: every existing constructor site
        /// stays byte-identical; the project builder opts in for Debug builds only.</summary>
        public bool EmitLineDirectives { get; set; } = false;
    }
}
