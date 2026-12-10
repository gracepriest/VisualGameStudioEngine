using System;
using System.Collections.Generic;
using System.Linq;
using BasicLang.Compiler.IR;
using BasicLang.Compiler.SemanticAnalysis;

namespace BasicLang.Compiler.CodeGen.CPlusPlus
{
    /// <summary>
    /// .NET exception type names the C++ backend maps onto std::runtime_error /
    /// std::exception. Shared by the capability checker and the code generator.
    /// </summary>
    public static class CppExceptionTypes
    {
        // Single source for the 12 known names: canonical .NET casing (all live in
        // System). §11.1's NetException ladder compares the fully-qualified spelling
        // against the shim-reported inheritance chain with CASE-SENSITIVE element
        // equality, so a BL clause's case-insensitive spelling must canonicalize here.
        private static readonly Dictionary<string, string> FullNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Exception"] = "System.Exception",
            ["SystemException"] = "System.SystemException",
            ["ApplicationException"] = "System.ApplicationException",
            ["ArgumentException"] = "System.ArgumentException",
            ["ArgumentNullException"] = "System.ArgumentNullException",
            ["InvalidOperationException"] = "System.InvalidOperationException",
            ["NotImplementedException"] = "System.NotImplementedException",
            ["NullReferenceException"] = "System.NullReferenceException",
            ["IndexOutOfRangeException"] = "System.IndexOutOfRangeException",
            ["FormatException"] = "System.FormatException",
            ["OverflowException"] = "System.OverflowException",
            ["DivideByZeroException"] = "System.DivideByZeroException"
        };

        /// <summary>
        /// The 12 known names, resolved to their fully-qualified System spelling. The FRONT END
        /// uses this to admit <c>Inherits ArgumentException</c> (and the other eleven) as an
        /// opaque .NET base even when no <c>Using System</c> is present — the base carries the
        /// qualified name, which the C# backend emits as the bare name over its injected
        /// <c>using System;</c> (csc-valid with no source Using).
        /// </summary>
        public static bool TryGetFullName(string name, out string fullName) =>
            FullNames.TryGetValue(name, out fullName);

        /// <summary>
        /// The ';'-delimited .NET inheritance chain, most-derived FIRST — the exact shape
        /// <c>BasicLang::NetException::Matches</c> walks with ELEMENT equality.
        ///
        /// <para><b>Why a BL-thrown exception needs this.</b> <c>Throw New XException(msg)</c>
        /// used to lower to a bare <c>throw std::runtime_error(msg)</c>, carrying only the
        /// message. Every typed <c>Catch</c> therefore emitted a BYTE-IDENTICAL
        /// <c>catch (const std::runtime_error&amp;)</c> handler, so C++ dispatched to the FIRST
        /// one and the declared type was never consulted. Two wrong behaviours followed, both
        /// measured: a thrown <c>ArgumentException</c> ran an
        /// <c>InvalidOperationException</c> handler, and — worse — a clause whose type could
        /// never match still SWALLOWED the exception and stole it from the correct outer
        /// handler.</para>
        ///
        /// <para>⛔ <c>ArithmeticException</c> appears in two chains but is NOT one of the 12
        /// catchable names. That is deliberate and correct: a chain records what the exception
        /// IS, which is independent of what this backend lets you name in a Catch. Dropping it
        /// would silently make <c>OverflowException</c> not an <c>ArithmeticException</c>.</para>
        /// </summary>
        private static readonly Dictionary<string, string> Chains = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Exception"] = "System.Exception",
            ["SystemException"] = "System.SystemException;System.Exception",
            ["ApplicationException"] = "System.ApplicationException;System.Exception",
            ["ArgumentException"] = "System.ArgumentException;System.SystemException;System.Exception",
            ["ArgumentNullException"] = "System.ArgumentNullException;System.ArgumentException;System.SystemException;System.Exception",
            ["InvalidOperationException"] = "System.InvalidOperationException;System.SystemException;System.Exception",
            ["NotImplementedException"] = "System.NotImplementedException;System.SystemException;System.Exception",
            ["NullReferenceException"] = "System.NullReferenceException;System.SystemException;System.Exception",
            ["IndexOutOfRangeException"] = "System.IndexOutOfRangeException;System.SystemException;System.Exception",
            ["FormatException"] = "System.FormatException;System.SystemException;System.Exception",
            ["OverflowException"] = "System.OverflowException;System.ArithmeticException;System.SystemException;System.Exception",
            ["DivideByZeroException"] = "System.DivideByZeroException;System.ArithmeticException;System.SystemException;System.Exception",
        };

        /// <summary>
        /// The inheritance chain for a BL exception type name, for a <c>Throw</c> that must
        /// carry its own identity. False for a user-defined type, which has no .NET chain —
        /// those keep the plain <c>std::runtime_error</c> lowering.
        /// </summary>
        public static bool TryGetInheritanceChain(string name, out string chain)
        {
            if (name != null && Chains.TryGetValue(name, out chain)) return true;
            chain = null;
            return false;
        }

        private static readonly HashSet<string> Names = new(FullNames.Keys, StringComparer.OrdinalIgnoreCase);

        public static bool IsNetException(string name) => name != null && Names.Contains(name);

        /// <summary>
        /// Canonical fully-qualified .NET name for a BL catch-clause type name
        /// (<c>Exception</c> → <c>System.Exception</c>), for §11.1 chain matching.
        /// False for user-defined names — a BasicLang exception type can never arrive
        /// as a managed <c>NetException</c>.
        /// </summary>
        public static bool TryGetNetFullName(string name, out string fullName)
        {
            if (name != null && FullNames.TryGetValue(name, out fullName)) return true;
            fullName = null;
            return false;
        }
    }

    /// <summary>
    /// Thrown when an IRModule uses features the C++ backend cannot lower to correct C++.
    /// </summary>
    public class CppCapabilityException : Exception
    {
        /// <summary>
        /// The capability checker's own blob code (D-P3: positionless, one BL6001 per build).
        /// </summary>
        public const string DefaultDiagnosticCode = "BL6001";

        public IReadOnlyList<string> Diagnostics { get; }

        /// <summary>
        /// The BL code <c>CppProjectBuilder</c> REPORTS this refusal under. Defaults to
        /// <see cref="DefaultDiagnosticCode"/> — the checker's blob — and is overridden by the
        /// P2a-2 Task-7a lowering refusals, which are §11.4-coded findings (BL6017 for the
        /// name-only gate, BL6019 for an unmarshalable shape) that merely happen to travel on
        /// this exception. Carrying the code STRUCTURALLY rather than in the message text is
        /// what stops a user from seeing "BL6001" over text that names another code.
        /// </summary>
        public string DiagnosticCode { get; }

        public CppCapabilityException(List<string> diagnostics)
            : this(diagnostics, DefaultDiagnosticCode)
        {
        }

        public CppCapabilityException(List<string> diagnostics, string diagnosticCode)
            : base("C++ backend: unsupported feature(s):\n  " + string.Join("\n  ", diagnostics))
        {
            Diagnostics = diagnostics;
            DiagnosticCode = string.IsNullOrEmpty(diagnosticCode)
                ? DefaultDiagnosticCode
                : diagnosticCode;
        }
    }

    /// <summary>
    /// Walks an IRModule and reports constructs the C++ backend cannot emit correct code for.
    /// Feature checks (async/yield/finally/lambda/generics) are deleted as each feature lands
    /// (see docs/superpowers/plans/2026-07-05-cpp-backend-overhaul.md tasks 2-6).
    /// The unmapped-.NET-type and Object checks are permanent until a .NET-surface design exists.
    /// <para>
    /// TWO passes, deliberately separate:
    /// </para>
    /// <list type="number">
    ///   <item><description>
    ///     <b>Type positions</b> (<see cref="CheckType"/>): every declared type in the
    ///     module — return types, parameters, locals, globals, class fields, pure
    ///     interface/abstract signatures — gated by <see cref="BoundaryTypeRegistry"/>.
    ///   </description></item>
    ///   <item><description>
    ///     <b>Member surface</b> (P1 spec §4.1, <c>CheckNativeBclSurfaceUse</c>): member
    ///     calls, property reads, <c>New</c> expressions and conversions involving the
    ///     NativeOwned BCL types, gated by <see cref="NativeBclSurface"/>. This pass also
    ///     reaches EXPRESSION-position uses of Rejected types, which pass 1 structurally
    ///     cannot see (no declared type slot exists for <c>New Regex("x")</c> as an
    ///     argument).
    ///   </description></item>
    /// </list>
    /// The type-position walk is hand-mirrored against ModuleTypeWalker.AllTypes — keep it
    /// in sync with ForeignFeatureChecker / CppCodeGenerator.ModuleUsesCollections.
    /// </summary>
    public class CppCapabilityChecker
    {
        private IRModule _module;
        private HashSet<string> _userDefinedNames;
        /// <summary>
        /// The current function's locals and parameters plus the module globals — the
        /// subset of CppCodeGenerator._declaredIdentifiers that can shadow a TYPE NAME in
        /// receiver position. (The generator's set is wider: it also carries class fields
        /// while emitting a member body and foreign <c>::</c> locals. Neither can appear as
        /// the bare IRVariable receiver of a static access, so they are irrelevant here.)
        /// A static member access arrives as an IRFieldAccess whose receiver is an
        /// IRVariable literally NAMED after the type ("DateTime"); a value of that name
        /// being in scope means the access is an ordinary instance access instead.
        /// </summary>
        private HashSet<string> _valueNamesInScope;
        /// <summary>
        /// Every function name the module defines. Used ONLY to mirror the generator's
        /// fallback for a dotted call whose prefix is a native BCL type name but whose
        /// member is not on the surface: CppCodeGenerator flattens such a call to a plain
        /// function name, which is legitimate when the module actually defines it.
        /// </summary>
        private HashSet<string> _moduleFunctionNames;

        /// <summary>
        /// The VB conversion intrinsics, keyed to the BL type each converts TO. They lower
        /// through CppCodeGenerator.EmitStdLibCall, NOT Visit(IRCast), so they need the
        /// same native-conversion gate applied on their own path (spec §6.2 + the Task 10
        /// Decimal-conversion rider) — keep this table in sync with that switch.
        /// </summary>
        private static readonly Dictionary<string, string> ConversionIntrinsicTargets =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["CInt"] = "Integer",
                ["CLng"] = "Long",
                ["CDbl"] = "Double",
                ["CSng"] = "Single",
                ["CStr"] = "String",
                ["CBool"] = "Boolean",
                ["CByte"] = "Byte",
                ["CShort"] = "Short",
                ["CSByte"] = "SByte",
                ["CUShort"] = "UShort",
                ["CUInt"] = "UInteger",
                ["CULng"] = "ULong",
            };

        public List<string> Check(IRModule module)
        {
            var diags = new List<string>();

            // #JsImport names an ES module — a JavaScript-backend-only passthrough with no C++
            // meaning at all. The MIRROR of ForeignFeatureChecker's #CppInclude arm, which
            // refuses a C++ header on every managed backend; this is the same refusal pointing
            // the other way, and it lives HERE rather than in CppCodeGenerator.Generate because
            // the project route goes through GenerateSplit instead. Both call this checker, so
            // one arm covers both; a guard written at the Generate site would leave the SHIPPING
            // path silently dropping the directive — the failure mode the repo already paid for
            // with three independent backend-dispatch maps.
            if (module.JsImports != null && module.JsImports.Count > 0)
                diags.Add("#JsImport (JavaScript module import) is only available on the " +
                          "JavaScript backend");

            // Extern Class — same reasoning, same reason it lives HERE rather than in
            // CppCodeGenerator.Generate: the project route goes through GenerateSplit, and a
            // guard at the Generate site would leave the SHIPPING path unguarded. An extern type
            // exists in a JavaScript runtime; C++ has nothing to bind it to, and emitting a
            // class for it would be a fake type that compiles.
            foreach (var cls in module.Classes?.Values ?? Enumerable.Empty<IRClass>())
                if (cls != null && cls.IsExtern)
                    diags.Add($"'Extern Class {cls.Name}' declares a type that already exists in " +
                              "the target RUNTIME (today, JavaScript) — it is not available on " +
                              "the C++ backend");

            _module = module;
            _userDefinedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in module.Classes.Keys) _userDefinedNames.Add(name);
            foreach (var name in module.Interfaces.Keys) _userDefinedNames.Add(name);
            foreach (var name in module.Enums.Keys) _userDefinedNames.Add(name);
            foreach (var name in module.Delegates.Keys) _userDefinedNames.Add(name);

            // P1 Task 10 rider: a user-defined type that shadows one of the NativeOwned
            // BCL names is a hard conflict on the C++ backend. Before the flip these were
            // name-rejected as "unmapped .NET types"; after it, MapType would SILENTLY
            // remap the user's `Class Guid` to BasicLang::Guid (constructing the runtime
            // type, losing every user member). BasicLang has no namespaces to disambiguate
            // with, so the only honest answer is a rename request.
            // P2a-2 THE FLIP extends the same rider to ManagedOwned names: post-flip a
            // `Class Regex` would silently remap to BasicLang::NetRef (MapType keys off the
            // registry BEFORE user types) — the identical silent-miscompile shape.
            foreach (var name in _userDefinedNames)
            {
                var shadowCategory = BoundaryTypeRegistry.Categorize(name);
                if (shadowCategory == BoundaryTypeCategory.NativeOwned)
                    diags.Add($"'{name}' conflicts with a native BCL type on the C++ backend — rename the type");
                else if (shadowCategory == BoundaryTypeCategory.ManagedOwned)
                    diags.Add($"'{name}' conflicts with a .NET type name reserved at the native boundary — rename the type");
            }

            var globalNames = module.GlobalVariables?.Values.Select(g => g.Name) ?? Enumerable.Empty<string>();
            // Both the qualified name the IR carries ("M.CStr") and its unqualified last
            // segment ("CStr"), because a call site may use either — the same two forms
            // CppCodeGenerator.IsUserDefinedFunctionName collects. (The dotted-native
            // fallback below already tested the segment explicitly; that stays correct.)
            _moduleFunctionNames = new HashSet<string>(
                module.Functions.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var f in module.Functions)
            {
                var dot = f.Name?.LastIndexOf('.') ?? -1;
                if (dot >= 0 && dot < f.Name.Length - 1)
                    _moduleFunctionNames.Add(f.Name.Substring(dot + 1));
            }

            foreach (var func in module.Functions)
            {
                _valueNamesInScope = new HashSet<string>(globalNames, StringComparer.OrdinalIgnoreCase);
                foreach (var p in func.Parameters) _valueNamesInScope.Add(p.Name);
                foreach (var lv in func.LocalVariables) _valueNamesInScope.Add(lv.Name);

                // Iterator return types (IEnumerable(Of T)) lower to BasicLang::Generator<T>
                if (!func.IsIterator)
                    CheckType(func.ReturnType, $"return type of '{func.Name}'", diags);
                foreach (var p in func.Parameters)
                    CheckType(p.Type, $"parameter '{p.Name}' of '{func.Name}'", diags);
                foreach (var lv in func.LocalVariables)
                    CheckType(lv.Type, $"local '{lv.Name}' in '{func.Name}'", diags);

                foreach (var block in func.Blocks)
                    foreach (var inst in block.Instructions)
                        CheckInstruction(inst, func.Name, diags);
            }

            // Positions beyond module.Functions. The pre-existing Functions loop
            // already covers everything lowered into a function body — property
            // getters/setters, method impls, and ctor impls all become IRFunctions —
            // so the remaining gaps are the type positions that DON'T lower to a
            // function: module globals, class fields, and pure signatures (interface
            // members + abstract class methods with no impl). Walking these directly
            // (keeping per-position labels) covers the same set of positions as
            // ModuleTypeWalker.AllTypes — keep in sync with ForeignFeatureChecker /
            // CppCodeGenerator.ModuleUsesCollections.

            // Module-scope globals: a file-scope `Dim g As DateTime` (or any unmapped
            // .NET type) must be rejected just like a function local would be.
            if (module.GlobalVariables != null)
                foreach (var gv in module.GlobalVariables.Values)
                    CheckType(gv.Type, $"global '{gv.Name}'", diags);

            if (module.Classes != null)
                foreach (var cls in module.Classes.Values)
                {
                    // P2a-2 THE FLIP, step 2a: native `Inherits` of a .NET class stays
                    // rejected. CheckType's new ManagedOwned acceptance is DECLARATION-level
                    // (a value slot holding a NetRef handle); a BASE-CLASS position is not —
                    // `class MyStream : public NetRef` would compile to nonsense, and an
                    // unguarded flip would have made exactly that emission legal. (An
                    // arbitrary .NET base — `Inherits Form` under a Using — is Unknown to
                    // the registry and still dies as an undefined C++ base name; this arm
                    // gives the five curated names the clean diagnostic.)
                    if (!string.IsNullOrEmpty(cls.BaseClass)
                        && BoundaryTypeRegistry.Categorize(cls.BaseClass)
                           == BoundaryTypeCategory.ManagedOwned)
                    {
                        diags.Add($"'{cls.Name}' Inherits .NET type '{cls.BaseClass}' — a native " +
                                  "class cannot inherit from a .NET class on the C++ backend; " +
                                  "hold it in a field instead");
                    }

                    // ADR-0015 E11 / D2a: MyBase.New arguments a two-phase constructor can place.
                    CheckBaseConstructorArguments(module, cls, diags);

                    // #151: what a class built on BasicLang::Exception cannot do.
                    CheckExceptionClass(module, cls, diags);

                    // Class field types.
                    if (cls.Fields != null)
                        foreach (var fld in cls.Fields)
                            CheckType(fld.Type, $"field '{fld.Name}' of '{cls.Name}'", diags);

                    // Abstract method SIGNATURES with no impl function — these never
                    // appear in module.Functions, so the Functions loop misses them.
                    // (Concrete methods lower to an IRFunction and are covered there.)
                    if (cls.Methods != null)
                        foreach (var m in cls.Methods)
                        {
                            if (m.Implementation != null) continue;
                            CheckType(m.ReturnType, $"return type of '{cls.Name}.{m.Name}'", diags);
                            if (m.Parameters != null)
                                foreach (var p in m.Parameters)
                                    CheckType(p.Type, $"parameter '{p.Name}' of '{cls.Name}.{m.Name}'", diags);
                        }
                }

            // Pure interface signatures: method return/parameter types and property
            // types. An interface carries no impl body, so nothing lowers to a
            // function; without this walk a `Function Foo() As DateTime` on an
            // interface degrades to a raw C++ compiler error instead of a clean
            // BasicLang diagnostic.
            if (module.Interfaces != null)
                foreach (var iface in module.Interfaces.Values)
                {
                    if (iface.Methods != null)
                        foreach (var m in iface.Methods)
                        {
                            CheckType(m.ReturnType, $"interface method '{iface.Name}.{m.Name}' return", diags);
                            if (m.Parameters != null)
                                foreach (var p in m.Parameters)
                                    CheckType(p.Type, $"parameter '{p.Name}' of interface method '{iface.Name}.{m.Name}'", diags);
                        }
                    if (iface.Properties != null)
                        foreach (var prop in iface.Properties)
                            CheckType(prop.Type, $"interface property '{iface.Name}.{prop.Name}'", diags);
                }

            // ⚠ No lambda rule here (#140, ADR-0016 D3 as amended by the #140 ruling): closures go
            // through ClosureLowering, and CheckLambdaCaptureWrites is reached only from
            // CppCodeGenerator.LowerClosures, for the roots the lowering left un-lowered.

            return diags.Distinct().ToList();
        }

        /// <summary>
        /// ⭐ ADR-0016 D3 (amended — "W2"): the C++ backend captures a lambda's free variables BY
        /// COPY (<c>[=]</c>), so a WRITE to a captured variable is lost to the side that did not
        /// make it. ONE rule, two arms, one deletion point for #140:
        /// <list type="bullet">
        /// <item><b>(a)</b> the lambda writes a variable it captures — its own copy, never stored
        /// back (#170's B1–B4, the C1 control);</item>
        /// <item><b>(b)</b> the lambda's CREATOR writes a captured variable at a point reachable in
        /// the creator's CFG from the instruction that creates the lambda, that instruction
        /// included — the lambda keeps the copy taken at creation (B2, a counted <c>For</c>
        /// variable, a Finally that runs after the capture, <c>f = Function() f()</c>).</item>
        /// </list>
        /// Every observable case is a silent wrong answer, so it is refused by name until #140 gives
        /// C++ by-reference capture. Position-independent on purpose (not keyed on
        /// <c>MyBase.New</c>).
        ///
        /// <para><b>Assigns</b> (<see cref="NamesAssignedBy"/>) is precise, not the kill vocabulary's
        /// over-approximation: an assignment target, a value renamed after a variable, a store to a
        /// variable, <c>++</c>/<c>--</c>, a variable passed to a ByRef parameter. A For Each, Catch
        /// or pattern variable is a DECLARATION, never a write. <b>Captured</b>, for (a): a parameter
        /// or local of the creator chain the lambda does not declare; for (b): the lambda's capture
        /// set (<c>LambdaCapturesOf</c>, nested lambdas included) that is the creator's own
        /// parameter or local, minus what the lambda declares. A class field is never captured — it
        /// is reached through the captured <c>this</c>, by reference.</para>
        ///
        /// <para><b>Reachable</b> is over <see cref="ControlFlowGraph.ExecutionSuccessors"/> (the one
        /// shared edge set: the laid-out edges plus For Each's next iteration and Try's handlers),
        /// with two cuts that make the copy CORRECT, measured: a per-iteration variable (ADR-0014
        /// <c>BodyLocals</c>, or the For Each's own control variable) is a fresh instance once
        /// control re-enters that loop's body entry, so the search stops there; and a <c>Dim</c>
        /// initializer (<see cref="IRInstruction.IsDimInitializer"/>) declares a fresh variable of
        /// that spelling and ends the path — which also covers a name <c>BodyLocals</c> omits
        /// because it is declared twice (#242).</para>
        ///
        /// <para><b>Since #140 (its ruling, D1/D3) this is not a refusal of lambdas: it is the
        /// soundness proof of the by-copy path.</b> Every root goes through ClosureLowering first;
        /// this rule is evaluated only for a root the lowering left un-lowered
        /// (<see cref="ClosureLoweringResult.SkippedRoots"/>), never for a lowered one, and only its
        /// verdict decides whether that root may be emitted as <c>[=]</c>. ONE rule, ONE function,
        /// ONE call site (<c>CppCodeGenerator.LowerClosures</c>); it is deleted together with the
        /// <c>[=]</c> path, when no program C++ accepts leaves a root un-lowered.</para>
        ///
        /// <para><b>Root identity</b> is the lowering's own: <see cref="ClosureLowering.CreatorsOf"/>
        /// and <see cref="ClosureLowering.RootOf"/>, the one definition both sides read.</para>
        /// </summary>
        /// <param name="rootInScope">Which roots to judge (the skipped ones); a lambda of any other
        /// root is not looked at.</param>
        /// <param name="unsoundRoots">Receives the root of every lambda the rule refuses.</param>
        /// <returns>The refusals, one per variable per lambda and arm.</returns>
        internal static List<string> CheckLambdaCaptureWrites(IRModule module, Func<IRFunction, bool> rootInScope,
            ISet<IRFunction> unsoundRoots)
        {
            var diags = new List<string>();
            if (module?.Functions == null || !module.Functions.Any(f => f != null && f.IsLambda)) return diags;

            var lambdas = new Dictionary<string, IRFunction>(StringComparer.Ordinal);
            foreach (var f in module.Functions)
                if (f != null && f.IsLambda && f.Name != null) lambdas.TryAdd(f.Name, f);
            var creatorOf = ClosureLowering.CreatorsOf(module);

            string Line(IRInstruction inst) => inst?.SourceLine > 0 ? $" at line {inst.SourceLine}" : "";
            IRFunction root = null;
            void Refuse(string variable, string creatorName, IRInstruction creation, string writer, IRInstruction write)
            {
                unsoundRoots?.Add(root);
                diags.Add($"the lambda created{Line(creation)} captures '{variable}' of '{DisplayName(creatorName)}', " +
                          $"and {writer} writes it{Line(write)} — not supported on C++ (#140): the C++ backend " +
                          "captures by copy, so that write and the lambda's copy never meet (ADR-0016 D3)");
            }

            foreach (var lambda in lambdas.Values)
            {
                root = ClosureLowering.RootOf(lambda, creatorOf);
                if (!rootInScope(root)) continue;
                if (!creatorOf.TryGetValue(lambda, out var creator)) continue;
                var creations = CreationsOf(creator, lambda.Name);
                var own = Declared(lambda);

                // ---- arm (a): the lambda writes a variable of its creator chain.
                var enclosing = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var guard = 0;
                for (var c = creator; c != null && guard++ < 1000;
                     c = creatorOf.TryGetValue(c, out var outer) ? outer : null)
                {
                    foreach (var p in c.Parameters) if (p?.Name != null) enclosing.TryAdd(p.Name, c.Name);
                    foreach (var l in c.LocalVariables) if (l?.Name != null) enclosing.TryAdd(l.Name, c.Name);
                    if (!c.IsLambda) break;
                }
                var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var block in lambda.Blocks ?? new List<BasicBlock>())
                    foreach (var inst in block.Instructions)
                        foreach (var written in NamesAssignedBy(inst))
                            if (!own.Contains(written) && enclosing.TryGetValue(written, out var ownerName) && reported.Add(written))
                                Refuse(written, ownerName, creations.Count > 0 ? creations[0].Block.Instructions[creations[0].Index] : null,
                                       "the lambda itself", inst);

                // ---- arm (b): the creator writes a captured variable after the lambda is created.
                if (creations.Count == 0) continue;
                var declared = Declared(creator);
                // THE capture set (ADR-0006); null when an instruction's names cannot be enumerated
                // (raw inline code) — then the names its operands mention, which is what C++ copies.
                var captures = (IEnumerable<string>)BasicLang.Compiler.IR.Optimization.OptimizationPass.LambdaCapturesOf(lambda)?.Keys
                               ?? MentionedNames(module, lambda);
                var searched = captures.Concat(DelegatesCalledByName(module, lambda))
                    .Where(n => declared.Contains(n) && !own.Contains(n))
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (searched.Count == 0) continue;

                var successors = ControlFlowGraph.ExecutionSuccessors(creator);
                var loops = IRLoops.Of(creator);
                foreach (var variable in searched)
                {
                    // ADR-0014: a per-iteration variable is a FRESH instance past its loop's body entry.
                    var freshAt = new HashSet<BasicBlock>(ReferenceEqualityComparer.Instance);
                    foreach (var loop in loops)
                        if (loop.Body != null
                            && ((loop.Body.BodyLocals?.Any(b => string.Equals(b?.Name, variable, StringComparison.OrdinalIgnoreCase)) ?? false)
                                || string.Equals(loop.ForEach?.VariableName, variable, StringComparison.OrdinalIgnoreCase)))
                            freshAt.Add(loop.Body);

                    foreach (var (block, index) in creations)
                    {
                        var write = WriteReachedAfter(creator, block, index, variable, freshAt, successors);
                        if (write == null) continue;
                        Refuse(variable, creator.Name, block.Instructions[index], $"'{DisplayName(creator.Name)}'", write);
                        break;
                    }
                }
            }
            return diags;
        }

        /// <summary>ADR-0016 D3 arm (b)'s search: the first instruction that writes
        /// <paramref name="variable"/> on a path from the creation at
        /// (<paramref name="start"/>, <paramref name="index"/>) — the creation itself included —
        /// never entering a block of <paramref name="freshAt"/> and ending a path at a
        /// <c>Dim</c> initializer of the variable (a fresh declaration); null when none is.</summary>
        private static IRInstruction WriteReachedAfter(IRFunction creator, BasicBlock start, int index, string variable,
            HashSet<BasicBlock> freshAt, Func<BasicBlock, IEnumerable<BasicBlock>> successors)
        {
            var inFunction = new HashSet<BasicBlock>((creator.Blocks ?? new List<BasicBlock>()).Where(b => b != null),
                ReferenceEqualityComparer.Instance);
            // null: no write here; true: stale-making write; false: a Dim — a fresh variable from here on.
            bool? Classify(IRInstruction inst, bool isCreation) =>
                !NamesAssignedBy(inst).Contains(variable) ? null : (isCreation || !inst.IsDimInitializer);

            for (var i = index; i < start.Instructions.Count; i++)
                switch (Classify(start.Instructions[i], i == index))
                {
                    case true: return start.Instructions[i];
                    case false: return null;
                }

            var seen = new HashSet<BasicBlock>(ReferenceEqualityComparer.Instance);
            var pending = new Stack<BasicBlock>();
            void Follow(BasicBlock from)
            {
                foreach (var next in successors(from))
                    if (next != null && inFunction.Contains(next) && !freshAt.Contains(next)) pending.Push(next);
            }
            Follow(start);
            while (pending.Count > 0)
            {
                var block = pending.Pop();
                if (!seen.Add(block)) continue;
                var declaredHere = false;
                foreach (var inst in block.Instructions)
                {
                    var kind = Classify(inst, false);
                    if (kind == true) return inst;
                    if (kind == false) { declaredHere = true; break; }
                }
                if (!declaredHere) Follow(block);
            }
            return null;
        }

        /// <summary>Where <paramref name="creator"/> creates the lambda <paramref name="lambdaName"/>:
        /// every instruction whose operand tree names it, in block order.</summary>
        private static List<(BasicBlock Block, int Index)> CreationsOf(IRFunction creator, string lambdaName)
        {
            var found = new List<(BasicBlock, int)>();
            foreach (var block in creator.Blocks ?? new List<BasicBlock>())
                for (var i = 0; i < block.Instructions.Count; i++)
                {
                    var seen = new HashSet<IRValue>(ReferenceEqualityComparer.Instance);
                    var pending = new Stack<IRValue>(BasicLang.Compiler.IR.Optimization.OptimizationPass.UsesOf(block.Instructions[i]));
                    while (pending.Count > 0)
                    {
                        var value = pending.Pop();
                        if (value == null || !seen.Add(value)) continue;
                        if (value is IRVariable v) { if (v.Name == lambdaName) { found.Add((block, i)); break; } continue; }
                        foreach (var operand in BasicLang.Compiler.IR.Optimization.OptimizationPass.UsesOf(value)) pending.Push(operand);
                    }
                }
            return found;
        }

        /// <summary>
        /// The names <paramref name="lambda"/> (and every lambda nested in it) CALLS as delegates —
        /// <c>f(n - 1)</c> is an <see cref="IRCall"/> whose <see cref="IRCall.FunctionName"/> is the
        /// variable, not an operand, so the capture set (<c>LambdaCapturesOf</c>) does not list it;
        /// C++'s <c>[=]</c> copies it all the same. The creator's own names are selected by the
        /// caller. Without it, <c>f = Function(n) … f(n - 1)</c> captures an empty <c>f</c> and
        /// throws <c>bad_function_call</c> (measured).
        /// </summary>
        private static IEnumerable<string> DelegatesCalledByName(IRModule module, IRFunction lambda,
            HashSet<IRFunction> visited = null)
        {
            visited ??= new HashSet<IRFunction>(ReferenceEqualityComparer.Instance);
            if (lambda?.Blocks == null || !visited.Add(lambda)) yield break;
            var own = Declared(lambda);
            foreach (var block in lambda.Blocks)
                foreach (var inst in block.Instructions)
                    if (inst is IRCall { FunctionName: { } name } && !own.Contains(name))
                        yield return name;
            foreach (var nestedName in BasicLang.Compiler.IR.Optimization.OptimizationPass.LambdaReferences(lambda))
            {
                var nested = module.Functions.FirstOrDefault(f => f != null && f.IsLambda && f.Name == nestedName);
                if (nested == null) continue;
                foreach (var name in DelegatesCalledByName(module, nested, visited))
                    if (!own.Contains(name)) yield return name;
            }
        }

        /// <summary>Every variable name <paramref name="lambda"/>'s operands (and those of the
        /// lambdas nested in it) mention or assign, minus what each declares — the capture set's
        /// fallback when <c>LambdaCapturesOf</c> cannot enumerate a lambda's names.</summary>
        private static HashSet<string> MentionedNames(IRModule module, IRFunction lambda, HashSet<IRFunction> visited = null)
        {
            visited ??= new HashSet<IRFunction>(ReferenceEqualityComparer.Instance);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (lambda?.Blocks == null || !visited.Add(lambda)) return names;
            foreach (var block in lambda.Blocks)
                foreach (var inst in block.Instructions)
                {
                    names.UnionWith(NamesAssignedBy(inst));
                    var seen = new HashSet<IRValue>(ReferenceEqualityComparer.Instance);
                    var pending = new Stack<IRValue>(BasicLang.Compiler.IR.Optimization.OptimizationPass.UsesOf(inst));
                    while (pending.Count > 0)
                    {
                        var value = pending.Pop();
                        if (value == null || !seen.Add(value)) continue;
                        if (value is IRVariable v) { if (v.Name != null) names.Add(v.Name); continue; }
                        foreach (var operand in BasicLang.Compiler.IR.Optimization.OptimizationPass.UsesOf(value)) pending.Push(operand);
                    }
                }
            foreach (var nestedName in BasicLang.Compiler.IR.Optimization.OptimizationPass.LambdaReferences(lambda))
            {
                var nested = module.Functions.FirstOrDefault(f => f != null && f.IsLambda && f.Name == nestedName);
                if (nested != null) names.UnionWith(MentionedNames(module, nested, visited));
            }
            names.ExceptWith(Declared(lambda));
            return names;
        }

        private static HashSet<string> Declared(IRFunction function)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in function.Parameters ?? new List<IRVariable>()) if (p?.Name != null) names.Add(p.Name);
            foreach (var l in function.LocalVariables ?? new List<IRVariable>()) if (l?.Name != null) names.Add(l.Name);
            return names;
        }

        private static string DisplayName(string irFunctionName) =>
            irFunctionName != null && irFunctionName.EndsWith("__ctor", StringComparison.Ordinal)
                ? irFunctionName.Substring(0, irFunctionName.Length - "__ctor".Length) + ".New"
                : irFunctionName;

        /// <summary>The variable names <paramref name="inst"/> ASSIGNS (see
        /// <see cref="CheckLambdaCaptureWrites"/> for why this is not the kill vocabulary).</summary>
        private static HashSet<string> NamesAssignedBy(IRInstruction inst)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string name) { if (!string.IsNullOrEmpty(name)) names.Add(name); }
            void AddByRef(IReadOnlyList<IRValue> args, IReadOnlyList<bool> flags)
            {
                if (args == null || flags == null) return;
                for (var i = 0; i < args.Count && i < flags.Count; i++)
                    if (flags[i] && args[i] is IRVariable v) Add(v.Name);
            }

            switch (inst)
            {
                case IRAssignment assignment: Add(assignment.Target?.Name); break;
                case IRStore { Address: IRVariable stored }: Add(stored.Name); break;
                case IRStore { Address: IRAlloca slot } when slot.Name != null
                                                             && slot.Name.EndsWith("_addr", StringComparison.OrdinalIgnoreCase):
                    Add(slot.Name.Substring(0, slot.Name.Length - "_addr".Length)); break;
                case IRCall call: AddByRef(call.Arguments, call.ByRefArguments); break;
                case IRInstanceMethodCall methodCall: AddByRef(methodCall.Arguments, methodCall.ByRefArguments); break;
                case IRBaseMethodCall baseCall: AddByRef(baseCall.Arguments, baseCall.ByRefArguments); break;   // #265
                case IRNewObject construction: AddByRef(construction.Arguments, construction.ByRefArguments); break;   // #144
                case IRBaseConstructorCall baseCtor: AddByRef(baseCtor.Args, baseCtor.ByRefArguments); break;        // #144
            }
            if (inst is IRUnaryOp { Operation: UnaryOpKind.Inc or UnaryOpKind.Dec, Operand: IRVariable incremented })
                Add(incremented.Name);
            if (inst is IRValue value && value is not IRVariable && value is not IRConstant
                && BasicLang.Compiler.IR.Optimization.OptimizationPass.NamedDestination(value) is string destination)
                Add(destination);
            return names;
        }

        /// <summary>
        /// ADR-0015 D2a, reading the PROLOGUE (ADR-0016 D1): in a hierarchy built on a
        /// <c>#CppInclude</c>d C++ class, a constructor's <c>MyBase.New</c> arguments are evaluated
        /// in the tag constructor's initializer list as well as in <c>ctor_</c>, so the prologue must
        /// be PURE (<see cref="CppObjectModel.IsPurePrologue"/>). Refused here by name.
        ///
        /// <para>⚠ E11's other refusal — an argument that cannot be PLACED (control flow, other
        /// statements interleaved, a value still being filled after the call) — is gone with
        /// <c>CppObjectModel.PlanBaseArguments</c>: the base call is an instruction now, written where
        /// the IR puts it, after its own argument evaluation by construction.</para>
        /// </summary>
        private static void CheckBaseConstructorArguments(IRModule module, IRClass cls, List<string> diags)
        {
            if (cls == null || cls.IsStruct || cls.Constructors == null) return;
            var foreignRoot = CppObjectModel.ForeignRootOf(module, cls);
            if (foreignRoot == null) return;
            foreach (var ctor in cls.Constructors)
            {
                var baseCall = ctor?.BaseCall;
                if (baseCall == null || CppObjectModel.IsPurePrologue(module, ctor.Implementation, baseCall)) continue;
                diags.Add($"'{cls.Name}' passes a computed value to MyBase.New in a class built on the " +
                          $"C++ class '{foreignRoot}' — on the C++ backend such an argument must be a " +
                          "parameter, a constant, a module-level variable, or an operator expression over " +
                          "those, because it is evaluated both when the C++ base is built and when the " +
                          "BasicLang constructor runs (ADR-0015 D2a); compute it in the caller and pass " +
                          "it in as a parameter");
            }
        }

        /// <summary>
        /// The members of .NET's <c>System.Exception</c> that <c>BasicLang::Exception</c> does NOT
        /// provide (#151 provides <c>Message</c> and <c>ToString()</c>). Read off a user exception
        /// object they would be a raw C++ "no member named" error.
        /// </summary>
        private static readonly HashSet<string> UnprovidedExceptionMembers = new(StringComparer.OrdinalIgnoreCase)
        {
            "InnerException", "StackTrace", "Source", "HResult", "Data", "HelpLink", "TargetSite",
            "GetBaseException", "GetObjectData",
        };

        /// <summary>
        /// #151: a class built on a built-in exception derives from the runtime's
        /// <c>BasicLang::Exception</c> (<see cref="CppExceptionRuntime"/>), which offers
        /// <c>New()</c>, <c>New(message)</c>, <c>Message</c> and an overridable <c>ToString()</c>.
        /// What lies outside that is refused here by name rather than left to clang: a GENERIC
        /// exception class (a <c>Catch</c> matches the thrown chain by the class's name, which
        /// cannot tell <c>E(Of Integer)</c> from <c>E(Of String)</c>), a <c>MyBase.New</c> into the
        /// runtime base with more than a message (the <c>InnerException</c> / <c>paramName</c>
        /// constructors), and an <c>Overrides</c> of <c>Message</c> (the runtime's is a data
        /// member, read by name everywhere).
        /// </summary>
        private static void CheckExceptionClass(IRModule module, IRClass cls, List<string> diags)
        {
            var root = CppObjectModel.ExceptionRootOf(module, cls);
            if (root == null) return;
            if (cls.GenericParameters is { Count: > 0 })
                diags.Add($"'{cls.Name}' is a generic class built on '{root}' — on the C++ backend an " +
                          "exception class cannot be generic, because a Catch matches the thrown " +
                          "object by its class name alone; declare a non-generic class per type");
            if (CppObjectModel.IsRuntimeExceptionBase(module, cls.BaseClass) && cls.Constructors != null)
                foreach (var ctor in cls.Constructors)
                    if (ctor?.BaseCall is { Args.Count: > 1 } baseCall)
                        diags.Add($"'{cls.Name}' passes {baseCall.Args.Count} arguments to MyBase.New of " +
                                  $"'{cls.BaseClass}' — on the C++ backend an exception class's built-in " +
                                  "base takes only a message (MyBase.New() or MyBase.New(message)); " +
                                  "InnerException and the other built-in constructors are not supported");
            if (cls.Properties != null)
                foreach (var prop in cls.Properties)
                    if (prop.IsOverride && string.Equals(prop.Name, "Message", StringComparison.OrdinalIgnoreCase))
                        diags.Add($"'{cls.Name}' overrides Exception.Message — not supported on the C++ " +
                                  "backend; pass the message to MyBase.New instead");
        }

        /// <summary>
        /// #151: a use of a user exception class the C++ backend cannot lower — a
        /// <c>System.Exception</c> member the runtime base does not provide, read off a user
        /// exception object (<see cref="UnprovidedExceptionMembers"/>, unless the user's own chain
        /// declares one of that name), and a CONVERSION of a caught built-in exception
        /// (<c>Catch ex As Exception</c> → <c>TypeOf ex Is MyErr</c> / <c>CType(ex, MyErr)</c>):
        /// such a catch variable is the C++ exception the handler caught, not the object, so
        /// there is nothing to cast.
        /// </summary>
        private void CheckUserExceptionUse(IRInstruction inst, string funcName, List<string> diags)
        {
            switch (inst)
            {
                case IRFieldAccess fa when IsUnprovidedExceptionMember(fa.Object, fa.FieldName):
                    diags.Add($"'{fa.FieldName}' of Exception (read in '{funcName}') is not supported on " +
                              "the C++ backend for a user exception class — only Message and ToString() are");
                    break;
                case IRInstanceMethodCall call when IsUnprovidedExceptionMember(call.Object, call.MethodName):
                    diags.Add($"'{call.MethodName}' of Exception (called in '{funcName}') is not supported " +
                              "on the C++ backend for a user exception class — only Message and ToString() are");
                    break;
                case IRCast cast when CppExceptionTypes.IsNetException(cast.Value?.Type?.Name)
                                      && CppObjectModel.IsExceptionClass(_module, cast.Type?.Name):
                    diags.Add($"converting a '{cast.Value.Type.Name}' to the exception class '{cast.Type.Name}' " +
                              $"(TypeOf / CType / TryCast in '{funcName}') is not supported on the C++ backend " +
                              $"— catch it directly with 'Catch e As {cast.Type.Name}'");
                    break;
            }
        }

        private bool IsUnprovidedExceptionMember(IRValue receiver, string member) =>
            member != null
            && UnprovidedExceptionMembers.Contains(member)
            && CppObjectModel.IsExceptionClass(_module, receiver?.Type?.Name)
            && !CppObjectModel.DeclaresMember(_module, _module.Classes[receiver.Type.Name], member);

        private void CheckInstruction(IRInstruction inst, string funcName, List<string> diags)
        {
            // P1 spec §4.1: the member-surface pass. Runs on EVERY instruction kind
            // (including the ones with their own cases below) before the switch.
            CheckNativeBclSurfaceUse(inst, funcName, diags);
            CheckUserExceptionUse(inst, funcName, diags);

            // #224: a query expression's operators (and the method syntax's) — no C++ runtime type
            // has them, so emitting `xs->Where(f)` built nothing a C++ compiler would accept.
            if (inst is IRInstanceMethodCall query && ForeignFeatureChecker.IsQueryOperatorOnSequence(query))
                diags.Add(ForeignFeatureChecker.QueryOperatorRejection("C++", query.MethodName) + $" (in '{funcName}')");

            switch (inst)
            {
                case IRTryCatch tc:
                    if (tc.TryBlock != null)
                        foreach (var i in tc.TryBlock.Instructions) CheckInstruction(i, funcName, diags);
                    foreach (var cc in tc.CatchClauses)
                        if (cc.Block != null)
                            foreach (var i in cc.Block.Instructions) CheckInstruction(i, funcName, diags);
                    if (tc.FinallyBlock != null)
                        foreach (var i in tc.FinallyBlock.Instructions) CheckInstruction(i, funcName, diags);
                    break;

                case IRInlineCode inline:
                    // An inline block tagged for ANOTHER backend's language. C#/LLVM/MSIL refuse
                    // this through ForeignFeatureChecker's matching arm; the C++ backend does not
                    // run that checker, so until this arm existed CppCodeGenerator.Visit(IRInlineCode)
                    // DROPPED the block and emitted a "// WARNING: … not supported" comment into the
                    // generated C++ that nobody reads — a do-nothing program from a build that
                    // reported success. Found by the javascript{ } mirror test in
                    // JavaScriptInteropTests, but it was already true for csharp{ }, llvm{ } and
                    // msil{ }: the honesty matrix's last dishonest cell.
                    if (!string.Equals(inline.Language, "cpp", StringComparison.OrdinalIgnoreCase))
                        diags.Add($"inline '{inline.Language}' code (a '{inline.Language}{{ }}' " +
                                  $"passthrough block in '{funcName}') is not supported on the C++ " +
                                  "backend; inline code written for another backend cannot be " +
                                  "lowered here");
                    break;

                case IRForEach fe:
                    // Direct `For Each ... In someDictionary` is a v1 non-goal: BasicLang::Dictionary
                    // has no begin()/end(), so the generated range-for (`for (... : (*dict))`) does
                    // not compile (cl C3312). Reject it cleanly here with an actionable message
                    // instead of emitting broken C++. Iterating `.Keys`/`.Values` (which lower to a
                    // BasicLang::List) or a List/HashSet still works — those carry a non-Dictionary
                    // collection type and pass this gate.
                    if (fe.Collection?.Type?.Name is string collName
                        && collName.Equals("Dictionary", StringComparison.OrdinalIgnoreCase))
                    {
                        diags.Add($"For Each over a Dictionary (in '{funcName}') is not supported; " +
                                  "iterate .Keys or .Values instead");
                    }
                    break;

                case IRSwitch sw:
                    // Two independent C++ Select Case gaps, both rejected cleanly here (honesty
                    // matrix). (1) A '::'-qualified foreign C++ VALUE in the Select-Case expression,
                    // a Case constant, a range/comparison, or a When guard cannot be lowered
                    // (SanitizeName would strip the '::' to an undefined identifier) — reject it.
                    foreach (var op in IROperandWalker.EnumerateOperands(sw))
                        if (IROperandWalker.ForeignName(op) is string foreignName)
                            diags.Add($"a '::'-qualified foreign C++ value ('{foreignName}') in a " +
                                      $"Select Case / Case / When position (in '{funcName}') is not " +
                                      "supported on the C++ backend; foreign case values and guards " +
                                      "cannot be lowered — use an If/ElseIf chain instead");
                    // (2) The if/else-if goto lowering (CppCodeGenerator.Visit(IRSwitch)) handles
                    // constant/range/comparison/Or/Nothing patterns (+ When guards), but NOT type
                    // patterns (RTTI), tuple deconstruction, or variable bindings — reject those.
                    foreach (var pc in sw.PatternCases)
                        CheckSwitchPattern(pc, funcName, diags);
                    // (3) A When guard is rendered inline, never as a block instruction, so an
                    // `Is` in one is judged here (CheckIdentity) rather than by the arm below.
                    foreach (var op in IROperandWalker.EnumerateOperands(sw))
                        if (op is IRIdentityCompare guardIdentity)
                            CheckIdentity(guardIdentity, funcName, diags);
                    break;

                case IRIdentityCompare identity:
                    CheckIdentity(identity, funcName, diags);
                    break;
            }
        }

        /// <summary>
        /// ADR-0011: <c>Is</c> / <c>IsNot</c> on the C++ backend. The generator lowers every shape
        /// the front end admits — a Nothing test through its one null test, two references through
        /// <c>shared_ptr ==</c> or <c>BasicLang::Array ==</c> — except TWO .NET object HANDLES
        /// (<c>BasicLang::NetRef</c>): a handle is a table entry, not the object, so two handles to
        /// one object need not be equal and <c>NetRef</c> has no <c>==</c> at all. Refused here
        /// rather than left to die as a raw C++ compiler error. (A Nothing test on a handle is
        /// fine: the empty handle is how Nothing crosses.)
        /// </summary>
        private void CheckIdentity(IRIdentityCompare identity, string funcName, List<string> diags)
        {
            if (identity.GetNullTestSubject() != null
                || (IRIdentityCompare.IsNothing(identity.Left) && IRIdentityCompare.IsNothing(identity.Right)))
                return;

            foreach (var operand in new[] { identity.Left, identity.Right })
            {
                var type = operand?.Type;
                if (type == null) continue;
                if (type.NetHandleTypeFullName != null
                    || (type.Name != null
                        && BoundaryTypeRegistry.Categorize(type.Name) == BoundaryTypeCategory.ManagedOwned))
                {
                    diags.Add($"'{(identity.Negated ? "IsNot" : "Is")}' between two .NET objects " +
                              $"('{type.Name}', in '{funcName}') is not supported on the C++ backend: a .NET " +
                              "object crosses as a handle, and two handles to one object need not be " +
                              "equal. Test each against Nothing instead");
                    return;
                }
            }
        }

        // ====================================================================
        // P1 member-surface pass (spec §4.1). NativeBclSurface is the single
        // source of truth for what the native BCL types implement; anything off
        // that table gets a clean BasicLang diagnostic here instead of dying as
        // a raw C++ compiler error at the end of the pipeline. The pass also
        // closes the PRE-EXISTING leak where a Rejected type used only in
        // EXPRESSION position (never in a declared type) slipped past CheckType.
        // ====================================================================

        /// <summary>
        /// True when <paramref name="typeName"/> is one of the P1 native BCL types AND
        /// is not shadowed by a user-defined type of the same name (that collision has
        /// its own diagnostic, emitted once in <see cref="Check"/> — the member pass
        /// must not pile a second, misleading "no native member" message on top).
        /// </summary>
        private bool IsNativeBcl(string typeName) =>
            typeName != null
            && BoundaryTypeRegistry.Categorize(typeName) == BoundaryTypeCategory.NativeOwned
            && !_userDefinedNames.Contains(typeName);

        private void CheckNativeBclSurfaceUse(IRInstruction inst, string funcName, List<string> diags)
        {
            switch (inst)
            {
                case IRInstanceMethodCall mc:
                    if (IsNativeBcl(mc.Object?.Type?.Name))
                        CheckSurfaceMember(mc.Object.Type.Name, mc.MethodName, mc.Arguments?.Count ?? 0,
                            isCallSyntax: true, funcName, diags);
                    break;

                case IRFieldAccess fa:
                    // A type KEYWORD's Shared property (`Integer.MaxValue`, `String.Empty`).
                    if (fa.Object is IRVariable keywordRecv && PrimitiveStaticSurface.IsTypeKeyword(keywordRecv.Name))
                    {
                        CheckPrimitiveStatic(keywordRecv.Name, fa.FieldName, argCount: 0, isCallSyntax: false, funcName, diags);
                        break;
                    }

                    // Static form: the receiver is an IRVariable literally NAMED after the
                    // type ("DateTime.Now"), unless a value of that name is in scope.
                    if (fa.Object is IRVariable staticRecv
                        && IsNativeBcl(staticRecv.Name)
                        && !_valueNamesInScope.Contains(staticRecv.Name))
                    {
                        CheckSurfaceMember(staticRecv.Name, fa.FieldName, argCount: 0,
                            isCallSyntax: false, funcName, diags);
                    }
                    else if (IsNativeBcl(fa.Object?.Type?.Name))
                    {
                        // Instance form: only Property entries survive the codegen bridge
                        // (`d.Year` → `.Year()`); anything else emits a raw member access.
                        CheckSurfaceMember(fa.Object.Type.Name, fa.FieldName, argCount: 0,
                            isCallSyntax: false, funcName, diags);
                    }
                    break;

                case IRNewObject no:
                    var newCategory = BoundaryTypeRegistry.Categorize(no.ClassName);
                    if (newCategory == BoundaryTypeCategory.Rejected)
                    {
                        // LEAK CLOSURE (spec §4.1): `Console.WriteLine(New Object())` never
                        // declares an Object-typed position, so CheckType never saw it and the
                        // construction reached codegen as an undefined C++ type. Post-flip
                        // (P2a-2, spec §11.4) only Object remains Rejected; a ManagedOwned
                        // `New Regex("x")` falls through ACCEPTED — its ctor lowers to a
                        // NetRef-returning proxy (Task 7a), and inside a BL generic body the
                        // analyzer's BL6024 ctor probe covers the shape this arm used to.
                        diags.Add($".NET type '{no.ClassName}' (New expression in '{funcName}') — " +
                                  "no C++ mapping exists for this type");
                    }
                    else if (IsNativeBcl(no.ClassName))
                    {
                        CheckSurfaceCtor(no.ClassName, no.Arguments?.Count ?? 0, funcName, diags);
                    }
                    break;

                case IRCast cast:
                    CheckNativeConversion(cast.Value?.Type?.Name, cast.Type?.Name, funcName, diags);
                    break;

                case IRCall irCall when irCall.CalleeValue == null
                                        && !string.IsNullOrEmpty(irCall.FunctionName):
                    CheckNativeBclCall(irCall, funcName, diags);
                    break;
            }
        }

        /// <summary>
        /// The two IRCall shapes that reach native BCL types. Neither goes through
        /// <c>IRCast</c> or <c>IRInstanceMethodCall</c>, so without this arm both leaked
        /// past the checker and died as raw C++:
        /// <list type="number">
        ///   <item><description>
        ///     A dotted STATIC call (<c>DateTime.FromBinary(5)</c>): the generator's static
        ///     dispatch only fires for members on the surface, so an unknown one fell
        ///     through to a flattened phantom function (<c>DateTimeFromBinary(5)</c>).
        ///   </description></item>
        ///   <item><description>
        ///     A C* conversion INTRINSIC (<c>CStr(dt)</c> → <c>to_string(dt)</c>,
        ///     <c>CDbl(dt)</c> → <c>static_cast&lt;double&gt;(dt)</c>): the lowering's own
        ///     guard covers Decimal only, so the other five native types emitted a
        ///     std::to_string / static_cast against a struct with no such conversion.
        ///   </description></item>
        /// </list>
        /// </summary>
        private void CheckNativeBclCall(IRCall call, string funcName, List<string> diags)
        {
            var name = call.FunctionName;
            var argCount = call.Arguments?.Count ?? 0;

            // A type KEYWORD's Shared member (`String.Format(...)`, `Integer.Parse(s)`).
            if (PrimitiveStaticSurface.IsKeywordReceiver(name, out var keywordType, out var keywordMember))
            {
                CheckPrimitiveStatic(keywordType, keywordMember, argCount, isCallSyntax: true, funcName, diags);
                return;
            }

            var dot = name.LastIndexOf('.');
            if (dot > 0 && dot < name.Length - 1)
            {
                var typeName = name.Substring(0, dot);
                var memberName = name.Substring(dot + 1);
                if (IsNativeBcl(typeName))
                {
                    // Mirror the generator's fallback: when the member is NOT on the
                    // surface it flattens the call to a plain name, which is legitimate if
                    // the module really defines it (a user module that happens to share a
                    // native type's name). Only a genuinely undefined target is a leak.
                    if (!NativeBclSurface.TryGetMember(typeName, memberName, out _)
                        && (_moduleFunctionNames.Contains(name) || _moduleFunctionNames.Contains(memberName)))
                        return;

                    // CAVEAT: the generator DELIBERATELY accepts the parenthesized
                    // static-property form (`DateTime.Now()` → BasicLang::DateTime::Now()),
                    // so call syntax on a StaticProperty must NOT be rejected here.
                    CheckSurfaceMember(typeName, memberName, argCount,
                        isCallSyntax: true, funcName, diags, allowParenthesizedProperty: true);
                    return;
                }
            }

            // A user-defined Function of the same name SHADOWS the intrinsic in the generator
            // (CppCodeGenerator.EmitStdLibCall's leading guard, mirroring the C# backend), so
            // the call is an ordinary user call and NOT a conversion — gating it here would
            // reject a program the generator lowers correctly.
            if (argCount > 0 && !_moduleFunctionNames.Contains(name)
                && ConversionIntrinsicTargets.TryGetValue(name, out var intrinsicTarget))
                CheckNativeConversion(call.Arguments[0]?.Type?.Name, intrinsicTarget, funcName, diags);
        }

        /// <summary>
        /// Validate a type keyword's Shared member against <see cref="PrimitiveStaticSurface"/>. A member
        /// the runtime does not implement used to reach g++ as a flattened name (`StringCompare(...)`)
        /// and fail there, after "Compilation successful" — or, for a keyword property, as an
        /// undeclared `Integer`.
        /// </summary>
        private void CheckPrimitiveStatic(string typeName, string memberName, int argCount,
            bool isCallSyntax, string funcName, List<string> diags)
        {
            if (!PrimitiveStaticSurface.TryGet(typeName, memberName, out var row))
            {
                diags.Add($"'{typeName}.{memberName}' is not implemented on the C++ backend (in '{funcName}'). " +
                          $"Supported Shared members of '{typeName}': " +
                          string.Join(", ", PrimitiveStaticSurface.Rows
                              .Where(r => string.Equals(r.TypeName, typeName, StringComparison.OrdinalIgnoreCase))
                              .Select(r => r.MemberName)));
                return;
            }

            // A property may be written with or without parentheses; a method must be called with an
            // argument count the runtime has an overload for.
            if (!row.IsProperty && (!isCallSyntax || !row.AcceptsArgCount(argCount)))
            {
                diags.Add($"'{row.TypeName}.{row.MemberName}' does not take {argCount} argument(s) on the C++ backend (in '{funcName}')");
            }
        }

        /// <summary>
        /// Validate one member use against <see cref="NativeBclSurface"/>. Unknown name,
        /// wrong member KIND for the syntax used, or an unsupported arity all produce a
        /// clean diagnostic naming the type and the member.
        /// </summary>
        private void CheckSurfaceMember(string typeName, string memberName, int argCount,
            bool isCallSyntax, string funcName, List<string> diags,
            bool allowParenthesizedProperty = false)
        {
            if (memberName == null) return;

            if (!NativeBclSurface.TryGetMember(typeName, memberName, out var member)
                || member.Kind == NativeBclMemberKind.Constructor)
            {
                diags.Add($"'{typeName}' has no native member '{memberName}' on the C++ backend " +
                          $"(in '{funcName}')");
                return;
            }

            // Paren-less access (IRFieldAccess) is only valid for the property kinds; call
            // syntax (IRInstanceMethodCall) only for the method kinds. A mismatch would
            // slip past the codegen bridges and emit an uncompilable member access.
            var isPropertyKind = member.Kind == NativeBclMemberKind.Property
                || member.Kind == NativeBclMemberKind.StaticProperty;

            if (isCallSyntax && isPropertyKind)
            {
                // The dotted static-call path passes allowParenthesizedProperty: the
                // generator deliberately lowers `DateTime.Now()` through the same static
                // dispatch as the paren-less form. Everywhere else, calling a property is
                // an error the codegen bridges cannot express.
                if (!allowParenthesizedProperty)
                {
                    diags.Add($"'{typeName}.{memberName}' is a property on the C++ backend's native " +
                              $"surface and cannot be used as a method call (in '{funcName}') — " +
                              "drop the parentheses");
                    return;
                }
                if (argCount != 0)
                {
                    diags.Add($"'{typeName}.{memberName}' is a property on the C++ backend's native " +
                              $"surface and takes no arguments, not {argCount} (in '{funcName}')");
                }
                return;
            }

            if (!isCallSyntax && !isPropertyKind)
            {
                diags.Add($"'{typeName}.{memberName}' is a method on the C++ backend's native " +
                          $"surface and cannot be used as a property (in '{funcName}') — " +
                          "call it with parentheses");
                return;
            }

            if (isPropertyKind) return;

            if (!AcceptedArities(member.ParamCounts).Contains(argCount))
            {
                diags.Add($"'{typeName}.{memberName}' on the C++ backend takes " +
                          string.Join(" or ", AcceptedArities(member.ParamCounts)) +
                          $" argument(s), not {argCount} (in '{funcName}')");
            }
        }

        /// <summary>
        /// The arities a surface row accepts. An EMPTY/null ParamCounts means "takes none"
        /// — the zero-arg methods share the NoParams sentinel with the property rows.
        /// </summary>
        private static int[] AcceptedArities(int[] paramCounts) =>
            paramCounts != null && paramCounts.Length > 0 ? paramCounts : new[] { 0 };

        /// <summary>Validate a <c>New</c> against the surface's ctor arities (spec §5).</summary>
        private void CheckSurfaceCtor(string typeName, int argCount, string funcName, List<string> diags)
        {
            if (!NativeBclSurface.TryGetMember(typeName, ".ctor", out var ctor))
            {
                diags.Add($"'{typeName}' has no native constructor on the C++ backend (in '{funcName}')");
                return;
            }
            if (!AcceptedArities(ctor.ParamCounts).Contains(argCount))
            {
                diags.Add($"'New {typeName}' on the C++ backend takes " +
                          string.Join(" or ", AcceptedArities(ctor.ParamCounts)) +
                          $" argument(s), not {argCount} (in '{funcName}')");
            }
        }

        private static bool IsDecimalName(string name) =>
            name != null && name.Equals("Decimal", StringComparison.OrdinalIgnoreCase);

        private static bool IsFloatingName(string name) =>
            name != null && (name.Equals("Double", StringComparison.OrdinalIgnoreCase)
                          || name.Equals("Single", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Gate the conversion pairs the C++ backend actually lowers for the native BCL
        /// types (spec §6.2 + the Task 10 Decimal-conversion rider). Decimal has explicit
        /// lowerings in both directions; every OTHER NativeOwned conversion would emit a
        /// <c>static_cast</c> / <c>std::to_string</c> on a struct with no such conversion —
        /// invalid C++, which this design forbids reaching the C++ compiler.
        /// Shared by BOTH lowering routes: <c>CType</c> (IRCast) and the C* intrinsics
        /// (IRCall through EmitStdLibCall).
        /// </summary>
        private void CheckNativeConversion(string source, string target, string funcName, List<string> diags)
        {
            var targetNative = IsNativeBcl(target);
            var sourceNative = IsNativeBcl(source);
            if (!targetNative && !sourceNative) return;

            // Decimal ← Decimal / integral / Single / Double  (spec §10: integral is exact).
            if (IsDecimalName(target) && targetNative
                && (IsDecimalName(source) || CppCodeGenerator.IsIntegralTypeName(source) || IsFloatingName(source)))
                return;

            // Decimal → Decimal / Single / Double / integral / String / Boolean.
            if (IsDecimalName(source) && sourceNative
                && (IsDecimalName(target) || IsFloatingName(target) || CppCodeGenerator.IsIntegralTypeName(target)
                    || string.Equals(target, "String", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(target, "Boolean", StringComparison.OrdinalIgnoreCase)))
                return;

            // Identity on any native type (CType(d, DateTime) where d is already a DateTime).
            if (targetNative && sourceNative
                && string.Equals(target, source, StringComparison.OrdinalIgnoreCase))
                return;

            diags.Add($"converting '{source ?? "?"}' to '{target ?? "?"}' (in '{funcName}') is not " +
                      "supported on the C++ backend; the native BCL types define no such conversion");
        }

        /// <summary>
        /// Reject the Select Case pattern kinds the C++ backend cannot lower. Constant, range,
        /// comparison, Nothing and Or patterns (and When guards over them) lower fine; type,
        /// tuple and binding patterns do not. Recurses into Or alternatives so a nested
        /// unsupported alternative (e.g. <c>Case 1 Or Is String</c>) is caught too.
        /// </summary>
        private void CheckSwitchPattern(IRPatternCase pc, string funcName, List<string> diags)
        {
            switch (pc)
            {
                case IRTypePatternCase:
                    diags.Add($"Select Case with a type pattern (Case Is <Type> / Case x As <Type>) " +
                              $"(in '{funcName}') is not supported on the C++ backend; use constant, " +
                              "range (a To b), comparison (Is > n), or Or patterns");
                    break;
                case IRTuplePatternCase:
                    diags.Add($"Select Case with a tuple/deconstruction pattern (in '{funcName}') is not " +
                              "supported on the C++ backend; use constant, range, comparison, or Or patterns");
                    break;
                case IRBindingPatternCase:
                    diags.Add($"Select Case with a binding pattern (Case name When ...) (in '{funcName}') is " +
                              "not supported on the C++ backend; use a comparison (Case Is > 0) or a When " +
                              "guard over outer variables (Case value When <condition>)");
                    break;
                case IROrPatternCase or:
                    foreach (var alt in or.Alternatives)
                        CheckSwitchPattern(alt, funcName, diags);
                    break;
            }
        }

        /// <summary>
        /// PERMANENT check: class-kind types must be user-defined in this module or have a
        /// known C++ mapping; everything else (List, Dictionary, DateTime, Object, ...) is an
        /// error until a .NET-surface design exists for the C++ backend.
        /// </summary>
        private void CheckType(TypeInfo type, string where, List<string> diags)
        {
            if (type == null) return;

            // §8.5's MANAGED MARKER — THE FIFTH SITE (chip task_de0ad105), and it must be tested
            // FIRST, before every Kind- and name-keyed arm below. That ordering is the same rule
            // CppCodeGenerator states at MapType, BareCollectionType and IsCollectionType: a
            // handle-represented .NET List(Of Integer) is NAMED "List" and a handle String[] is
            // NAMED "String" with Kind=Array, so any arm that reads the name or the Kind first
            // decides on a spelling that does not describe what the value actually is.
            //
            // WHY IT BELONGS HERE AT ALL. This checker decided a type's legality from the
            // hard-coded five-name ManagedOwned set and _userDefinedNames, and refused everything
            // else at the bottom of this method — while CppCodeGenerator, at six executable sites,
            // already lowers anything carrying this marker to BasicLang::NetRef. The checker was
            // refusing shapes the backend supports. Codegen was never the missing half.
            //
            // ⚠ SCOPE, MEASURED BOTH WAYS. The marker is minted in exactly one place —
            // SemanticAnalyzer.NetHandleResultTypeInfo — reachable only from a member RESULT. So
            // this admits `Dim e = Encoding.GetEncoding(…)` and does NOT admit `Dim e As Encoding`,
            // a parameter, or a field: those annotations never carry the marker. Both halves are
            // pinned by tests (NetInertnessTests), so the limit is recorded rather than implied.
            // Carrying the marker into annotations is a front-end change, not this one.
            if (type.NetHandleTypeFullName != null) return;

            if (type.Kind == TypeKind.Array)
            {
                CheckType(type.ElementType, where, diags);
                return;
            }

            // Bare type parameters are covered by the generics diagnostics above
            if (type.Kind == TypeKind.TypeParameter) return;

            if (type.GenericArguments != null)
                foreach (var ga in type.GenericArguments)
                    CheckType(ga, where, diags);

            var name = type.Name;
            var category = BoundaryTypeRegistry.Categorize(name);
            if (string.IsNullOrEmpty(name) || category == BoundaryTypeCategory.Bridged) return;
            // P1 (spec §2/§6.2): the six native BCL types are real C++ implementations
            // (BasicLang::DateTime/TimeSpan/Guid/Decimal/DateTimeOffset + the shared_ptr
            // StringBuilder) and MapType lowers them BY CATEGORY. The registry flip alone
            // is NOT sufficient: without this branch a NativeOwned class-kind type falls
            // through to the unknown-class rejection at the bottom of this method, and a
            // primitive-kind one silently miscompiles. A user-defined type SHADOWING one
            // of these names is caught by the conflict diagnostic in Check().
            if (category == BoundaryTypeCategory.NativeOwned) return;
            // P2a-2 THE FLIP (spec §11.4): ManagedOwned names are legal in every DECLARATION
            // position — MapType lowers them (and their generic-argument/Func/array
            // compositions, which recursed above) to the always-emitted BasicLang::NetRef
            // handle (D-P7). Inheritance is NOT a declaration position: a ManagedOwned BASE
            // class is rejected separately in Check() (a class cannot derive from a handle).
            if (category == BoundaryTypeCategory.ManagedOwned) return;
            if (CppExceptionTypes.IsNetException(name)) return; // mapped to std::runtime_error
            if (name.Equals("Task", StringComparison.OrdinalIgnoreCase)) return; // BasicLang::Task<T>
            if (name.Equals("IEnumerable", StringComparison.OrdinalIgnoreCase)
                && type.GenericArguments != null && type.GenericArguments.Count > 0) return; // BasicLang::Generator<T>
            if (name.Equals("Func", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Action", StringComparison.OrdinalIgnoreCase)) return; // std::function

            if (name.Equals("Object", StringComparison.OrdinalIgnoreCase))
            {
                diags.Add($"'Object' ({where}) — 'Object' has no C++ mapping");
                return;
            }

            // Known unmapped .NET types are rejected regardless of Kind (the analyzer
            // may leave them as Kind.Primitive in signature positions).
            if (category == BoundaryTypeCategory.Rejected)
            {
                diags.Add($".NET type '{name}' ({where}) — no C++ mapping exists for this type");
                return;
            }

            if (name.Equals("List", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Dictionary", StringComparison.OrdinalIgnoreCase)
                || name.Equals("HashSet", StringComparison.OrdinalIgnoreCase))
                return; // BasicLang::List/Dictionary/HashSet wrappers; generic args already recursed above
            if (name.Contains("::"))
                return; // ::-qualified C++ foreign type (opaque passthrough)

            if (type.Kind == TypeKind.Class || type.Kind == TypeKind.Interface || type.Kind == TypeKind.Structure)
            {
                if (!_userDefinedNames.Contains(name))
                    diags.Add($".NET type '{name}' ({where}) — no C++ mapping exists for this type");
            }
        }
    }
}
