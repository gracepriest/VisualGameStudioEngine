using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BasicLang.Compiler.AST;
using BasicLang.Compiler;
using BasicLang.Forms;
using BasicLang.Net;

namespace BasicLang.Compiler.SemanticAnalysis
{
    /// <summary>
    /// Task #168 — how a <c>For Each x In coll</c> (no <c>As</c> clause) binds an <c>x</c> that
    /// ALREADY names a variable: a local, a parameter (ByRef included), a module global or a class
    /// field read bare. VB REUSES that variable — every iteration stores the element into it, so
    /// after the loop it holds the last element stored (the one being processed at an
    /// <c>Exit For</c>; unchanged over an empty collection).
    ///
    /// <para>⛔ BasicLang used to declare a FRESH loop-scoped <c>x</c> here, which silently
    /// SHADOWED the existing one: nothing ever wrote it, on all four backends and at every entry
    /// point (measured: <c>Dim x = 0 : For Each x In {5, 9} : Next</c> left <c>x</c> at 0).</para>
    ///
    /// <para>The loop is lowered ONCE, backend-agnostically: the <c>IRForEach</c> iterates a
    /// fresh HIDDEN variable (<see cref="HiddenName"/>), and the body begins with the ordinary
    /// assignment <c>x = hidden</c> (<see cref="Assignment"/>), which this analyzer has already
    /// analyzed like any written <c>x = expr</c> — so IRBuilder lowers it with the one assignment
    /// lowering, and the field store, the global store, the ByRef store and the assignment
    /// coercion (<c>Integer → Double</c>, the narrowing <c>Double → Integer</c>) all come from
    /// there. No backend knows this construct exists.</para>
    /// </summary>
    internal sealed class ForEachControlBinding
    {
        public ForEachControlBinding(string hiddenName, AssignmentStatementNode assignment)
        {
            HiddenName = hiddenName;
            Assignment = assignment;
        }

        /// <summary>
        /// #184: a loop that DECLARES its variable as a String over Char elements
        /// (<c>For Each s As String In "ab"</c>) — the hidden variable holds the Char and the body
        /// begins with <paramref name="declaration"/>, <c>Dim s As String = __foreach_N</c>, whose
        /// store widens it. <see cref="Assignment"/> is null for this shape.
        /// </summary>
        public ForEachControlBinding(string hiddenName, VariableDeclarationNode declaration)
        {
            HiddenName = hiddenName;
            Declaration = declaration;
        }

        /// <summary>#184: the synthesized <c>Dim s As String = __foreach_N</c>; null for #168's
        /// reuse shape.</summary>
        public VariableDeclarationNode Declaration { get; }

        /// <summary>The statement the body begins with — <see cref="Assignment"/> or
        /// <see cref="Declaration"/>, whichever this loop has.</summary>
        public StatementNode Prologue => (StatementNode)Assignment ?? Declaration;

        /// <summary>
        /// The element variable the loop really iterates, <c>__foreach_N</c> — the
        /// <c>__with</c> / <c>__lambda_N</c> convention, and not a temp spelling
        /// (<c>IsTempDestination</c>). Unique per analyzer, so nested loops never share one.
        /// </summary>
        public string HiddenName { get; }

        /// <summary>
        /// The synthesized <c>x = __foreach_N</c> the body begins with. Not part of the AST's
        /// statement lists: IRBuilder visits it at the top of the loop body.
        /// </summary>
        public AssignmentStatementNode Assignment { get; }
    }

    /// <summary>
    /// Semantic analyzer for BasicLang - performs type checking and scope resolution
    /// </summary>
    public class SemanticAnalyzer : IASTVisitor
    {
        private readonly TypeManager _typeManager;
        private Scope _currentScope;
        private readonly List<SemanticError> _errors;
        private readonly Dictionary<ASTNode, TypeInfo> _nodeTypes;
        private readonly Dictionary<ASTNode, Symbol> _nodeSymbols;
        private bool _inStaticContext;
        private readonly ErrorContext _errorContext;

        // Expected delegate type for the lambda currently being analyzed
        // (set by variable declarations, assignments, and return statements
        // so untyped lambda parameters can be inferred from the target type)
        private TypeInfo _lambdaTargetType;

        // Module system fields
        private ModuleRegistry _moduleRegistry;
        private ModuleResolver _moduleResolver;
        private CompilationUnit _currentUnit;

        // Sibling project units whose public symbols are visible to this unit
        // WITHOUT an explicit Import (implicit project-wide visibility). Every
        // file in a .blproj can call every other file's public members, the way
        // a VB.NET project treats all its files as one compilation.
        private readonly List<CompilationUnit> _implicitImportUnits = new List<CompilationUnit>();

        // Project-wide symbol table for multi-file compilation
        private ProjectSymbolTable _projectSymbols;
        private string _currentModuleName;

        // Module names the caller couldn't index but can't prove unresolvable
        // (unparseable sibling, module-named subdirectory) — never error on these
        private HashSet<string> _indeterminateImports;

        // Imported modules for shorthand access (no prefix needed)
        private readonly HashSet<string> _importedModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The modules this file names in an <c>Import</c>; the set above also holds every other
        /// file of the project.</summary>
        private readonly HashSet<string> _writtenImports = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Every module-level variable and constant declared inside a <c>Module</c> block of THIS
        /// unit, by module name then member name — registered in pass 1 so that a reference is
        /// resolvable whatever the declaration order, and upgraded to the full-fidelity symbol
        /// when pass 2 reaches the declaration.
        ///
        /// <para>⛔ Pass 1 registered only procedure signatures, and a Module's <c>Dim</c>/<c>Const</c>
        /// live in the Module's OWN scope, which a sibling Module's lexical chain never reaches.
        /// So <c>Helpers.Value</c> and a cross-module bare <c>Value</c> both fell through every
        /// channel — see <see cref="Symbol.OwningModule"/> for what that produced on each
        /// backend.</para>
        /// </summary>
        private readonly Dictionary<string, Dictionary<string, Symbol>> _moduleMembers =
            new Dictionary<string, Dictionary<string, Symbol>>(StringComparer.OrdinalIgnoreCase);

        // .NET namespace tracking
        private readonly HashSet<string> _netNamespaces = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Type registry for .NET assemblies (lazy loading)
        private TypeRegistry _typeRegistry;

        // External library loader for Import statements
        private ExternalLibraryLoader _libraryLoader;

        // Loaded external libraries for symbol resolution
        private readonly Dictionary<string, ExternalLibrary> _externalLibraries = new(StringComparer.OrdinalIgnoreCase);

        // ---- P2a-1 (spec §6.5): warning-only .NET name resolution ----
        // Deliberately NOT the TypeRegistry seam. ConfigureTypeRegistry stays LSP-only:
        // activating it on the compile path un-deadens the registry branch in LookupNetTypeMember,
        // which SHADOWS the String/common fallbacks below it and changes existing programs'
        // behavior (TypeRegistry.GetTypeName answers "String()" for arrays while ResolveNetTypeName
        // only unwraps "[]"). P2a-2 Task 2 ran the wiring experiment, CONFIRMED the flip
        // mechanically, and kept the deferral — see TypeRegistryFallbackPinningTests (the pins +
        // the WiringAnLspConfiguredTypeRegistry… canary) and the comment in Compiler.CompileUnit.
        //
        // A FACTORY, not an instance: building the resolver reads ~170 framework assemblies as
        // Roslyn metadata, and a program that names no .NET type must not pay for it. The factory
        // memoizes on the caller's side, so all units of one compilation share one resolver.
        private Func<NetTypeResolver> _netResolverFactory;
        private NetTypeResolver _netResolver;
        private bool _netResolverCreated;

        /// <summary>Metadata full name per (source spelling + arity), or null when unresolvable.</summary>
        private readonly Dictionary<string, string> _netTypeNameCache = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>De-dupes identical findings — one warning per name, not one per occurrence.</summary>
        private readonly HashSet<string> _netReportedFindings = new(StringComparer.OrdinalIgnoreCase);

        // ---- P2a-2 Task 2: resolved-member annotations, the analyzer→IRBuilder hand-off ----
        // The analyzer and IRBuilder walk the SAME AST separately (Compiler.CompileUnit builds
        // `new IRBuilder(analyzer)`), so the probe's resolution reaches codegen through this
        // reference-keyed side table rather than through AST mutation. Recording is NOT
        // reporting: severity and diagnostics are untouched, and with _netResolverFactory null
        // (every C#-backend build, the LSP, every existing test path) the probes never run and
        // this table stays empty.
        private readonly NetAstAnnotations _netAnnotations = new NetAstAnnotations();

        /// <summary>
        /// Which CONSTRUCTOR each construction site binds to, keyed by AST node (reference
        /// identity): a <c>NewExpressionNode</c> for <c>New Box(…)</c>, a <c>ConstructorNode</c>
        /// for its own <c>MyBase.New(…)</c>.
        ///
        /// <para>⛔ A side table rather than <see cref="SetNodeSymbol"/> because "the constructor
        /// this node CALLS" and "the symbol this node DECLARES" are different questions that a
        /// <c>ConstructorNode</c> asks at once — it declares one constructor and calls another.
        /// One table, so there is a single answer to the first question for both sites.</para>
        ///
        /// <para>⚠ <see cref="IRBuilder"/> reads it to coerce and to fill omitted <c>Optional</c>
        /// arguments against the SAME constructor this analyzer validated against. It used to
        /// re-derive the parameter list from the IR class instead
        /// (<c>UnambiguousConstructorParameters</c>), which is populated in declaration order and
        /// so disagreed with the analyzer whenever the class had not been visited yet.</para>
        /// </summary>
        internal IReadOnlyDictionary<ASTNode, Symbol> ConstructorBindings => _constructorBindings;

        private readonly Dictionary<ASTNode, Symbol> _constructorBindings =
            new Dictionary<ASTNode, Symbol>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// ⭐ #188 — whether <paramref name="call"/> invokes a delegate-typed FIELD or PROPERTY
        /// member as a delegate VALUE: <c>Callback()</c>, <c>Me.Callback()</c>,
        /// <c>obj.Op(5)</c>, <c>Registry.Hook()</c>, own or inherited. This analyzer's answer
        /// (<see cref="DelegateMemberCallee"/>), recorded where it types the call, and the ONE
        /// answer the IR builder lowers by — it evaluates the member's value through the ordinary
        /// read path and invokes that value, the form <c>f(a)(b)</c> already takes.
        ///
        /// <para>⛔ Before, each backend was handed a METHOD call or a bare NAME and resolved it
        /// privately: C++ gave a void call a destination (<c>t0 = Callback();</c>), JavaScript
        /// emitted the name unqualified (<c>Callback is not defined</c>), MSIL called a method
        /// nothing defines (<c>MissingMethodException: Holder.Callback()</c>) or refused a
        /// property outright under ADR-0010 D8. A local delegate (<c>cb()</c>) is not recorded
        /// here: it never reached any of those, and it keeps the form it has.</para>
        /// </summary>
        internal bool IsDelegateMemberInvocation(CallExpressionNode call) =>
            call != null && _delegateMemberInvocations.Contains(call);

        private readonly HashSet<CallExpressionNode> _delegateMemberInvocations =
            new HashSet<CallExpressionNode>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// #267: the calls <see cref="Visit(CallExpressionNode)"/> typed as an ELEMENT READ rather than
        /// an invocation — an array element or a collection indexer (<c>a(5)</c>, <c>l(i)</c>,
        /// <c>d("k")</c>), value false; the explicit default property <c>l.Item(i)</c>, value true.
        /// Recorded where the call is typed, so the statement check (<see cref="NonInvocationStatement"/>)
        /// reads the analyzer's own decision instead of re-deriving it.
        /// </summary>
        private readonly Dictionary<CallExpressionNode, bool> _elementReadCalls =
            new Dictionary<CallExpressionNode, bool>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// #204: true when <see cref="Visit(CallExpressionNode)"/> typed <paramref name="call"/> as an
        /// element read in VB's PAREN spelling (an array element or a collection indexer), not the
        /// explicit <c>.Item(i)</c> property. The IR builder lowers a QUALIFIED callee by this
        /// decision (<c>b.Items(0)</c>, <c>Make().Arr(1)</c>, <c>Me.Box.Items(i)</c>), so the call is
        /// lowered as what it was typed as: an element of the member's value, never a method call
        /// on the receiver, and never an index into what a METHOD returns (<c>b.MakeArr(3)</c>).
        /// </summary>
        internal bool IsParenElementRead(CallExpressionNode call) =>
            call != null && _elementReadCalls.TryGetValue(call, out var viaItemProperty) && !viaItemProperty;

        /// <summary>
        /// #267: VB's conversion OPERATORS among the registered intrinsics (<c>CInt</c>, <c>CStr</c>, …),
        /// by symbol. In VB they are casts, not calls, so one standing alone is BC30454 as
        /// <c>CType</c> is. Filled by <see cref="RecordConversionOperators"/> on every analysis.
        /// </summary>
        private readonly HashSet<Symbol> _conversionOperators =
            new HashSet<Symbol>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// P2a-2 Task 2/7a — the .NET members the probes resolved, keyed by AST node (reference
        /// identity), each carrying the Task-7a exactness bit. <see cref="IRBuilder"/> reads
        /// this while lowering and stamps <c>ResolvedNetTarget</c>/<c>NetCategory</c>/
        /// <c>ResolvedNetTargetIsExact</c> onto the produced IR nodes. Empty unless
        /// <see cref="ConfigureNetResolution"/> supplied a resolver factory.
        /// </summary>
        internal IReadOnlyDictionary<ExpressionNode, NetMemberAnnotation> NetMemberAnnotations =>
            _netAnnotations.ResolvedMembers;

        /// <summary>
        /// Descriptor-only view of <see cref="NetMemberAnnotations"/> (materialized per read —
        /// a test-assertion convenience; production consumers read the annotation table).
        /// </summary>
        internal IReadOnlyDictionary<ExpressionNode, NetMemberDescriptor> NetResolvedMembers =>
            _netAnnotations.ResolvedMembers.ToDictionary(
                kv => kv.Key, kv => kv.Value.Member,
                (IEqualityComparer<ExpressionNode>)ReferenceEqualityComparer.Instance);

        /// <summary>
        /// P2a-2 Task 7b — spec §11.3's tier-1 provenance for this unit: (mangled wrapper name →
        /// the BasicLang call site that reached it). Read once per unit by
        /// <c>BasicCompiler.CompileUnit</c>; see <see cref="NetAstAnnotations.CallSiteOrigins"/>
        /// for why a property contributes two keys and why non-exact records are skipped.
        /// </summary>
        internal IEnumerable<KeyValuePair<string, Compiler.CodeGen.Net.NetWrapperOrigin>>
            NetCallSiteOrigins(string filePath) =>
            _netAnnotations.CallSiteOrigins(filePath, ReportedLine);

        /// <summary>
        /// P2a-2 Task 4 — resolved catch-clause exception types (spec §11.1's ladder-trigger
        /// completion). <see cref="IRBuilder"/> stamps these onto <c>IRCatchClause</c> so the C++
        /// backend's NetException ladder emits an arm for a resolved exception type outside
        /// <c>CppExceptionTypes</c>' 12-name set. Empty unless a resolver factory is configured.
        /// </summary>
        internal IReadOnlyDictionary<CatchClauseNode, string> NetResolvedExceptionTypes =>
            _netAnnotations.ResolvedExceptionTypes;

        /// <summary>
        /// P2a-2 Task 9 — spec §8.5's enumeration protocol per <c>For Each</c> over a
        /// HANDLE-represented .NET collection. <see cref="IRBuilder"/> stamps the bundle onto
        /// <c>IRForEach</c>; the C++ backend emits the explicit
        /// <c>GetEnumerator</c>/<c>MoveNext</c>/<c>Current</c>/<c>Dispose</c> loop.
        /// </summary>
        internal IReadOnlyDictionary<ForEachLoopNode, Compiler.IR.IRNetEnumeration> NetEnumerations =>
            _netAnnotations.NetEnumerations;

        /// <summary>
        /// Task #168 — the <c>For Each</c> loops whose control variable is an EXISTING variable
        /// (<c>Dim x … : For Each x In l</c>, no <c>As</c> clause), and how each binds it. See
        /// <see cref="ForEachControlBinding"/>. Absent for a loop that declares its own variable,
        /// which is every <c>For Each x As T</c> and every <c>For Each x</c> naming nothing in
        /// scope. Keyed by node REFERENCE, for the reason <see cref="NetEnumerations"/> is.
        /// </summary>
        internal IReadOnlyDictionary<ForEachLoopNode, ForEachControlBinding> ForEachControlBindings =>
            _forEachControlBindings;

        private readonly Dictionary<ForEachLoopNode, ForEachControlBinding> _forEachControlBindings =
            new Dictionary<ForEachLoopNode, ForEachControlBinding>(ReferenceEqualityComparer.Instance);

        /// <summary>Numbers the hidden element variables of <see cref="ForEachControlBindings"/>.</summary>
        private int _forEachHiddenVariableCounter;

        /// <summary>
        /// #169 — the range variables each LINQ clause declares, in declaration order, for the
        /// IR builder to register where the clause brings them into scope (ADR-0013 D5). Only the
        /// ones the query scope accepted: a duplicate name is refused by <c>Define</c> and every
        /// reference resolves to the first. Keyed by clause REFERENCE and overwritten on
        /// re-analysis, like <see cref="ForEachControlBindings"/>.
        /// </summary>
        internal IReadOnlyDictionary<LinqClause, IReadOnlyList<Symbol>> LinqRangeVariables =>
            _linqRangeVariables;

        private readonly Dictionary<LinqClause, IReadOnlyList<Symbol>> _linqRangeVariables =
            new Dictionary<LinqClause, IReadOnlyList<Symbol>>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// #169 — every lambda parameter symbol, so a reference to one records
        /// <see cref="NameBindingKind.LambdaParameter"/> rather than Parameter. By reference.
        /// </summary>
        private readonly HashSet<Symbol> _lambdaParameterSymbols =
            new HashSet<Symbol>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// #169 — declarations the analyzer SYNTHESIZED rather than read from source (the
        /// <c>For Each</c> hidden element variable). A reference to one records no
        /// <see cref="NameBinding"/> (ADR-0013 D5): the IR builder registers it at its synthesis site
        /// and binds it by its own name. By reference.
        /// </summary>
        private readonly HashSet<Symbol> _synthesizedSymbols =
            new HashSet<Symbol>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// #169 (ADR-0013 D8) — how many references resolved to a symbol whose name does NOT equal the
        /// written name under OrdinalIgnoreCase, and so were left with no
        /// <see cref="IdentifierExpressionNode.Binding"/>. Diagnostic only, for #124 to size;
        /// each one is also written to <see cref="System.Diagnostics.Debug"/>.
        /// </summary>
        internal int UnboundByNameMismatch { get; private set; }

        /// <summary>
        /// Task #174 — the function scope of every lambda analyzed in this pass, by reference. A
        /// lambda's scope is an ordinary <see cref="ScopeKind.Function"/> named "Lambda", and a user
        /// procedure may be named Lambda too, so the scope's NAME never decides.
        /// </summary>
        private readonly HashSet<Scope> _lambdaScopes =
            new HashSet<Scope>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// Task #174 — every <c>Dim</c> declared inside a lambda that hid nothing when it was
        /// declared, by name, with the innermost lambda it sits in: the LATER-declaration half of
        /// BC30616. VB's block scope is the whole block, so a local declared BELOW the lambda in an
        /// enclosing block is hidden too (N7, N12), but pass 2 defines locals in source order, so at
        /// the lambda's <c>Dim</c> that local does not exist yet. The question is asked again when
        /// it is declared (<see cref="ReportLambdaLocalsHiddenBy"/>).
        /// </summary>
        private readonly Dictionary<string, List<(VariableDeclarationNode Local, Scope Lambda)>> _lambdaLocals =
            new Dictionary<string, List<(VariableDeclarationNode Local, Scope Lambda)>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Task #217 — the same later-declaration question for a LAMBDA PARAMETER (BC36641): every
        /// lambda parameter that hid nothing when it was declared, by name, with the lambda it
        /// belongs to. A local declared below the lambda in an enclosing block hides it too (VB's
        /// block scope); <see cref="ReportLambdaLocalsHiddenBy"/> asks again when one is declared.
        /// </summary>
        private readonly Dictionary<string, List<(ParameterNode Parameter, Scope Lambda)>> _lambdaParameters =
            new Dictionary<string, List<(ParameterNode Parameter, Scope Lambda)>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Task #174 — the nodes a lambda-boundary diagnostic was reported at, so a node the
        /// analyzer visits twice (an argument re-typed for overload resolution) reports once.
        /// </summary>
        private readonly HashSet<ASTNode> _lambdaDiagnosticSites =
            new HashSet<ASTNode>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// ADR-0016 D4: true while a <c>MyBase.New(...)</c> call's arguments — lambdas written there
        /// included — are being analyzed. Any reference to the object under construction there is
        /// VB's BC31095 (explicit) / BC31096 (implicit), reported once per node
        /// (<see cref="_baseArgumentDiagnosticSites"/>).
        /// </summary>
        private bool _inBaseConstructorArguments;

        private readonly HashSet<ASTNode> _baseArgumentDiagnosticSites =
            new HashSet<ASTNode>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// ADR-0016 D4: the <c>Shared</c> members (fields, methods, properties, constants, events) each
        /// BasicLang class DECLARES, by name, read off its <c>ClassNode</c> — what BC31096 needs to
        /// tell an instance member from a shared one, which a field's or method's symbol does not
        /// record. A class with no entry (a .NET base) is never judged.
        /// </summary>
        private readonly Dictionary<TypeInfo, HashSet<string>> _sharedMemberNames =
            new Dictionary<TypeInfo, HashSet<string>>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// The control variables of the <c>For</c> / <c>For Each</c> loops whose bodies are being
        /// analyzed, innermost last — VB's BC30069 question ("already in use by an enclosing
        /// loop"), asked only by a <c>For Each</c> that would REUSE a variable.
        /// </summary>
        private readonly List<Symbol> _activeLoopControlSymbols = new List<Symbol>();

        /// <summary>
        /// Task #178: the expression node an assignment is about to STORE into, while
        /// <see cref="VisitWriteTarget"/> visits it — and only for a PURE write (<c>=</c>). A
        /// compound <c>+=</c> or <c>++</c> reads its target too, so it leaves this null and the
        /// target is judged as a read as well. <see cref="CheckPropertyRead"/> skips exactly this
        /// one node: <c>o.W.X = 1</c> still reads <c>o.W</c>, and an index or receiver inside the
        /// target is still a read.
        /// </summary>
        private ASTNode _pureWriteTarget;

        /// <summary>
        /// Task #178: the function scope of the <c>Sub New</c> whose body is being analyzed, and
        /// whether it is a <c>Shared Sub New</c> — what VB's BC30526 exception asks
        /// (<see cref="IsReadOnlyAutoPropertyInitialization"/>). Compared by IDENTITY with the
        /// nearest function scope, so a lambda written inside the constructor — its own function
        /// scope — is not the constructor.
        /// </summary>
        private Scope _constructorScope;
        private bool _constructorIsShared;

        /// <summary>
        /// ⭐ #219 / #249 — VB's IMPLICIT RETURN VARIABLE. Every <c>Function F</c> and every
        /// property <c>Get</c> declares a local named as the procedure, typed as its return type and
        /// starting at that type's default; the procedure returns it when it ends without a
        /// <c>Return</c> (falling off the end, <c>Exit Function</c>, <c>Exit Property</c>). One
        /// entry per such procedure scope, keyed by that scope (<see cref="DeclareReturnVariable"/>);
        /// a lambda written inside the body is found through it, because VB's lambdas read and write
        /// the variable too (vbc, measured).
        /// </summary>
        private readonly Dictionary<Scope, ReturnVariable> _returnVariableScopes =
            new Dictionary<Scope, ReturnVariable>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// #219 / #249 — the procedures whose body NAMES its return variable, and that variable's
        /// symbol (<see cref="ReferencedReturnVariable"/>): a <see cref="FunctionNode"/>, or the
        /// <see cref="PropertyNode"/> whose <c>Get</c> it is. A procedure that never names it has
        /// no entry, and the IR builder then declares nothing for it.
        /// </summary>
        private readonly Dictionary<ASTNode, Symbol> _referencedReturnVariables =
            new Dictionary<ASTNode, Symbol>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// #219 / #249 — the one identifier being visited that names the PROCEDURE, never its return
        /// variable, however it is spelled (vbc, measured): a call's callee (<c>F(n - 1)</c>, and
        /// <c>F()</c> — parentheses always call, even when the result is an array), the operand of
        /// <c>AddressOf</c>, and a name standing alone as a statement (an invocation; a property's
        /// own name there is BC30545). Set for the duration of that one visit.
        /// </summary>
        private IdentifierExpressionNode _procedureNameUse;

        /// <summary>
        /// The function scopes of property accessors (<c>Get</c> and <c>Set</c>), where
        /// <c>Exit Property</c> is valid (BC30066 elsewhere).
        /// </summary>
        private readonly HashSet<Scope> _propertyAccessorScopes =
            new HashSet<Scope>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// A procedure's implicit return variable (<see cref="_returnVariableScopes"/>).
        /// <see cref="Symbol"/> is a Local of the procedure's own scope, so a reference bound to it
        /// records <see cref="NameBindingKind.Local"/> under the procedure's DECLARED spelling.
        /// </summary>
        private sealed class ReturnVariable
        {
            public ReturnVariable(ASTNode procedure, Symbol symbol, SymbolKind ownerKind, bool inaccessible)
            {
                Procedure = procedure;
                Symbol = symbol;
                OwnerKind = ownerKind;
                Inaccessible = inaccessible;
            }

            /// <summary>The <see cref="FunctionNode"/>, or the <see cref="PropertyNode"/> of a Get.</summary>
            public ASTNode Procedure { get; }
            public Symbol Symbol { get; }

            /// <summary>What a bare own-name reference resolves to before it is bound here:
            /// <see cref="SymbolKind.Function"/>, or <see cref="SymbolKind.Property"/> in a Get.</summary>
            public SymbolKind OwnerKind { get; }

            /// <summary>An <c>Async</c> or <c>Iterator</c> function: VB's BC36946.</summary>
            public bool Inaccessible { get; }
        }

        /// <summary>
        /// P2a-2 Task 8c-3 — spec §8.3's enum row. Enum-member arguments that were folded to
        /// their underlying primitive because the winner's parameter at that index is
        /// enum-typed. <see cref="IRBuilder"/> mints an <c>IRConstant</c> for exactly these
        /// nodes and returns before emitting an <c>IRFieldAccess</c>, which is also what stops
        /// a compile-time constant minting a shim export.
        /// </summary>
        internal IReadOnlyDictionary<AST.ExpressionNode, Net.NetEnumConstant> NetEnumConstants =>
            _netAnnotations.NetEnumConstants;

        // User enums whose member is known at compile time. IRBuilder folds these to constants;
        // otherwise `HorizontalAlignment.Right` emits a bare JS identifier.
        private readonly Dictionary<string, object> _userEnumMemberValues =
            new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<AST.ExpressionNode, (object Value, TypeInfo Type)> _userEnumConstants =
            new Dictionary<AST.ExpressionNode, (object Value, TypeInfo Type)>(ReferenceEqualityComparer.Instance);

        internal IReadOnlyDictionary<AST.ExpressionNode, (object Value, TypeInfo Type)> UserEnumConstants =>
            _userEnumConstants;

        /// <summary>
        /// P2a-2 Task 4 (§6.3): true when this compilation targets the NATIVE (C++) backend —
        /// which is where §6.5's REAL evidence bar applies (bare unclaimed names are probed
        /// against the resolver) and where BL6024 fires. The C# path retains the narrower
        /// System.-rooted lexical bar per §6.5's "superseded lexical mechanisms … retained on the
        /// C# path": its programs may legitimately name types OUTSIDE the shared-framework
        /// closure (WinForms, WPF), so "not resolvable" is not evidence of anything there.
        /// </summary>
        private bool _netNativeBackend = true;

        /// <summary>True when the program targets JavaScript (see <see cref="ConfigureTarget"/>).</summary>
        private bool _isJavaScriptTarget;

        /// <summary>True while a unit from the shipped portable library itself is analyzed.</summary>
        private bool _inPortableLibrary;

        /// <summary>Selects the web library's missing-member wording over the generic "no member" error.</summary>
        public void ConfigureTarget(string? targetBackend, bool portableLibraryUnit = false)
        {
            _isJavaScriptTarget = string.Equals(targetBackend, "javascript", StringComparison.OrdinalIgnoreCase)
                || string.Equals(targetBackend, "js", StringComparison.OrdinalIgnoreCase);
            _inPortableLibrary = portableLibraryUnit;
        }

        /// <summary>Task 34: the web library's missing-member wording (spec §5.11).</summary>
        private void ReportWebUnavailableMember(string typeName, string memberName, int line, int column) =>
            Error($"WebUnavailableMember: '{PortableLibraryTypes.SimpleName(typeName)}.{memberName}' is a " +
                  "WinForms member that is not available on the web. Put desktop-only code inside " +
                  "#If DESKTOP Then ... #End If.", line, column);

        /// <summary>
        /// P2a-2 Task 4 — receivers <see cref="ProbeNetMemberAccess"/> RESOLVED, keyed by the
        /// member-access node. This is the eligibility gate for the invocation-aware overload
        /// probe: <see cref="ProbeNetInvocation"/> acts only on callees recorded here, so it
        /// inherits the member probe's exact claim / NativeBclSurface / resolution gating and
        /// cannot invent findings for receivers the member probe declined to judge.
        ///
        /// <para>P2a-2 Task 7a (the lift's second half): the record ALSO carries the first
        /// name-matched member's CANONICAL name and kind, computed once by the member probe —
        /// the invocation probe used to re-walk <c>GetMembers</c> to recover exactly these two
        /// facts. <see cref="NetResolvedReceiver.MemberName"/> is null when the receiver
        /// resolved but has no member with the accessed name (the member probe's BL6017).</para>
        /// </summary>
        private readonly Dictionary<MemberAccessExpressionNode, NetResolvedReceiver> _netResolvedReceivers =
            new(ReferenceEqualityComparer.Instance);

        /// <summary>See <see cref="_netResolvedReceivers"/>.</summary>
        private readonly struct NetResolvedReceiver
        {
            public NetResolvedReceiver(string typeFullName, string memberName, NetMemberCategory memberKind)
            {
                TypeFullName = typeFullName;
                MemberName = memberName;
                MemberKind = memberKind;
            }

            /// <summary>The receiver's metadata full name.</summary>
            public string TypeFullName { get; }

            /// <summary>Canonical (surface-cased) member name; null when no member matched.</summary>
            public string MemberName { get; }

            /// <summary>Meaningful only when <see cref="MemberName"/> is non-null.</summary>
            public NetMemberCategory MemberKind { get; }
        }

        /// <summary>
        /// Get the TypeRegistry for .NET type lookups
        /// </summary>
        public TypeRegistry TypeRegistry => _typeRegistry;

        // Common .NET types that should be recognized
        private static readonly HashSet<string> CommonNetTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // System types
            "Console", "Math", "Environment", "DateTime", "DateTimeOffset", "TimeSpan", "Guid", "Random",
            "Convert", "BitConverter", "Buffer", "Array", "Enum", "Type", "Activator",
            "Object", "String", "Int32", "Int64", "Double", "Single", "Boolean", "Char", "Byte",
            "Int16", "UInt16", "UInt32", "UInt64", "Decimal", "SByte",
            // System enums
            "ConsoleColor", "ConsoleKey", "DayOfWeek", "DateTimeKind", "StringComparison",
            "StringSplitOptions", "TypeCode", "MidpointRounding",
            // System.Text
            "StringBuilder", "Encoding", "UTF8Encoding", "ASCIIEncoding",
            // System.Collections.Generic
            "List", "Dictionary", "HashSet", "Queue", "Stack", "LinkedList",
            "SortedList", "SortedDictionary", "SortedSet", "KeyValuePair",
            // System.IO
            "File", "Directory", "Path", "Stream", "FileStream", "MemoryStream",
            "StreamReader", "StreamWriter", "BinaryReader", "BinaryWriter",
            "TextReader", "TextWriter", "StringReader", "StringWriter",
            "FileMode", "FileAccess", "FileShare", "SearchOption",
            // System.Threading
            "Thread", "Task", "Mutex", "Semaphore", "Monitor", "Interlocked",
            "CancellationToken", "CancellationTokenSource",
            // System.Net
            "WebClient", "HttpClient", "WebRequest", "WebResponse",
            // System.Linq
            "Enumerable", "Queryable",
            // System.Diagnostics
            "Process", "Stopwatch", "Debug", "Trace"
        };

        public List<SemanticError> Errors => _errors;
        public Scope GlobalScope { get; private set; }
        public ErrorContext ErrorContext => _errorContext;

        public SemanticAnalyzer()
        {
            _typeManager = new TypeManager();
            _errors = new List<SemanticError>();
            _nodeTypes = new Dictionary<ASTNode, TypeInfo>();
            _nodeSymbols = new Dictionary<ASTNode, Symbol>();
            _inStaticContext = false;
            _errorContext = new ErrorContext();
        }

        /// <summary>
        /// Configure the module system for multi-file compilation
        /// </summary>
        public void ConfigureModuleSystem(ModuleRegistry registry, ModuleResolver resolver, CompilationUnit currentUnit)
        {
            _moduleRegistry = registry;
            _moduleResolver = resolver;
            _currentUnit = currentUnit;
        }

        /// <summary>
        /// Register sibling project units whose public symbols are visible to
        /// this unit without an explicit Import. Already-compiled units
        /// contribute their full-fidelity ExportedSymbols; units that are only
        /// parsed contribute declaration signatures read from their ASTs, so
        /// cross-file resolution does not depend on project compile order.
        /// </summary>
        public void AddImplicitImports(IEnumerable<CompilationUnit> units)
        {
            if (units == null) return;
            foreach (var unit in units)
            {
                if (unit != null && unit != _currentUnit && !_implicitImportUnits.Contains(unit))
                {
                    _implicitImportUnits.Add(unit);
                }
            }
        }

        /// <summary>
        /// Pull the symbols of every implicit sibling unit into the global
        /// scope so unqualified and qualified cross-file references resolve.
        /// Completed units contribute their full-fidelity exported symbols;
        /// parsed-but-not-yet-compiled units contribute declaration signatures
        /// collected from their ASTs, making resolution independent of the
        /// project's compile order (mutual references between two files
        /// included). Mirrors ImportSymbolsFromFile but needs no Import
        /// directive.
        /// </summary>
        private void ImportImplicitProjectSymbols()
        {
            // A sibling's Extension methods extend classes this unit may use (LacksDeclaredMember).
            foreach (var unit in _implicitImportUnits)
            {
                RecordExtensionMethods(unit?.AST?.Declarations);
            }

            // Full-fidelity symbols first: Define() keeps the first symbol
            // registered under a name, so completed units win over the
            // signature-level fallback below.
            // A file this one names in an Import comes before the rest, for the same reason: a bare
            // name two files declare is the imported one's.
            var written = (_currentUnit?.AST?.Declarations?.OfType<ImportDirectiveNode>() ?? Enumerable.Empty<ImportDirectiveNode>())
                .Select(import => import.Module).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var unit in _implicitImportUnits.OrderBy(u => u != null && written.Contains(u.ModuleName ?? "") ? 0 : 1))
            {
                if (unit == null || !unit.IsComplete) continue;

                if (!string.IsNullOrEmpty(unit.ModuleName))
                {
                    _importedModules.Add(unit.ModuleName);
                }

                foreach (var symbol in unit.ExportedSymbols)
                {
                    if (GlobalScope.Resolve(symbol.Name) != null) continue;

                    var sourceModule = !string.IsNullOrEmpty(symbol.SourceModule)
                        ? symbol.SourceModule
                        : unit.ModuleName;

                    var importedSymbol = new Symbol(
                        symbol.Name,
                        symbol.Kind,
                        symbol.Type,
                        0,
                        0)
                    {
                        IsImported = true,
                        SourceModule = sourceModule,
                        Parameters = symbol.Parameters,
                        GenericParameters = symbol.GenericParameters,
                        ReturnType = symbol.ReturnType,
                        Access = symbol.Access,
                        IsExtern = symbol.IsExtern,
                        // ⛔ A Module BLOCK's procedure keeps its Module. Dropped, the IR builder
                        // owned a bare call by the FILE (SourceModule) instead, and C# — one static
                        // class per Module — emitted `Program.Go()` for `Module M`'s Go: CS0103.
                        // Procedures only: an imported Module VARIABLE already lowers through its
                        // SourceModule, which the exporter stamps with the Module's name.
                        OwningModule = IsProcedure(symbol) ? symbol.OwningModule : null
                    };

                    GlobalScope.Define(importedSymbol);
                    if (importedSymbol.Type != null &&
                        (symbol.Kind == SymbolKind.Class || symbol.Kind == SymbolKind.Structure ||
                         symbol.Kind == SymbolKind.Interface || symbol.Kind == SymbolKind.Type))
                    {
                        _typeManager.ImportType(importedSymbol.Type);
                    }
                }
            }

            RegisterPendingSiblingSignatures();
        }

        /// <summary>
        /// Signature-level fallback for siblings that are parsed but not yet
        /// compiled: register their declaration signatures (functions/subs
        /// with parameter and return types, classes with members, public
        /// module-level fields and constants) straight from their ASTs. The
        /// exported-symbol filter of Compiler.CollectExportedSymbols is
        /// mirrored so a sibling is equally visible whether it compiles
        /// before or after the current unit.
        /// </summary>
        private void RegisterPendingSiblingSignatures()
        {
            var pendingUnits = _implicitImportUnits
                .Where(u => u != null && !u.IsComplete && u.AST?.Declarations != null)
                .ToList();
            if (pendingUnits.Count == 0) return;

            // Pass 1: class shells, so any sibling signature can reference any
            // sibling class (mutual references included).
            var pendingClasses = new List<(ClassNode Node, TypeInfo Type)>();
            var pendingInterfaces = new List<(InterfaceNode Node, TypeInfo Type)>();
            foreach (var unit in pendingUnits)
            {
                if (!string.IsNullOrEmpty(unit.ModuleName))
                {
                    _importedModules.Add(unit.ModuleName);
                }

                foreach (var decl in EnumerateSiblingTopLevelDeclarations(unit))
                {
                    if (decl is ClassNode classNode)
                    {
                        var classType = RegisterSiblingClassShell(classNode, unit);
                        if (classType != null)
                        {
                            pendingClasses.Add((classNode, classType));
                        }
                    }
                    else if (decl is EnumNode enumNode)
                    {
                        RegisterSiblingEnumShell(enumNode, unit);
                    }
                    else if (decl is InterfaceNode interfaceNode)
                    {
                        // Without it `Implements IArea` was "Unknown interface" whenever IArea's
                        // file compiled AFTER the implementing class's — the class shells above
                        // had a sibling; interfaces never did (form-designer followup 1).
                        var interfaceType = RegisterSiblingInterfaceShell(interfaceNode, unit);
                        if (interfaceType != null)
                        {
                            pendingInterfaces.Add((interfaceNode, interfaceType));
                        }
                    }
                }
            }

            // Pass 1b (#202): delegate types, after the class shells so a delegate's parameter or
            // return can be a sibling class, and before the class members so a sibling class's
            // field or method can be typed by a sibling delegate.
            RegisterSiblingDelegateSignatures(pendingUnits);

            // Pass 2a: interface members, now that every sibling class/interface shell exists —
            // so a call through an interface-typed variable types as Visit(InterfaceNode) types it.
            foreach (var (interfaceNode, interfaceType) in pendingInterfaces)
            {
                PopulateSiblingInterfaceMembers(interfaceNode, interfaceType);
            }

            // Pass 2: class members, now that every sibling class shell exists.
            foreach (var (classNode, classType) in pendingClasses)
            {
                PopulateClassMemberSignatures(
                    classNode, classType, includeConstructors: true);
                RecordDeclaredMembers(classNode, classType);

                // ⛔ The shell's base, when it is a type this unit can already see (a sibling shell,
                // a completed sibling's class, a built-in). Without it an INHERITED member of a
                // not-yet-compiled sibling's class found nothing: typed Object on a long name (C++
                // then emitted `t1 = w->Inherited()` for a Sub) and "does not have a member" on a
                // one-letter name. An unresolved base stays null, and LacksDeclaredMember stays
                // permissive for it.
                // ⛔ Never closes a cycle (see RegisterClassBases): several base-chain walks have
                // no loop guard, and a pending `A Inherits B` / `B Inherits A` would spin them.
                if (!string.IsNullOrEmpty(classNode.BaseClass) && classType.BaseType == null)
                {
                    var baseType = ResolveTypeSymbol(classNode.BaseClass)?.Type
                                   ?? _typeManager.GetType(classNode.BaseClass);
                    if (baseType != null && baseType.Kind == TypeKind.Class
                        && !InheritanceWouldCycle(classType, baseType))
                    {
                        classType.BaseType = baseType;
                    }
                }
            }

            // Pass 3: functions, subs and public module-level fields/constants.
            foreach (var unit in pendingUnits)
            {
                foreach (var decl in EnumerateSiblingTopLevelDeclarations(unit))
                {
                    RegisterSiblingDeclarationSignature(decl, unit);
                }
            }
        }

        /// <summary>
        /// #202 — a <c>Delegate</c> declared in a not-yet-compiled sibling file, visible here
        /// exactly as a sibling CLASS is: always (a compiled sibling exports every Class-kind
        /// symbol, and a delegate's symbol is one — <c>Compiler.CollectExportedSymbols</c>), whatever
        /// access it was written with, first-wins under its name. Without it a delegate was visible
        /// only when its file compiled FIRST; in the other order its name fell through to the .NET
        /// fallback, a member-less class, and `Dim j As Joiner = Function(…) …` was "Cannot assign
        /// value of type 'Func' to variable of type 'Joiner'".
        ///
        /// <para>Two sweeps, as the class shells are: every delegate TYPE first, then the
        /// signatures, so one sibling delegate's parameter can be another (declared later in
        /// either file). Types resolve through <see cref="ResolveSiblingSignatureType"/>, the
        /// sibling path's own resolver; the shape is <see cref="RecordDelegateSignature"/>.</para>
        /// </summary>
        private void RegisterSiblingDelegateSignatures(List<CompilationUnit> pendingUnits)
        {
            var pendingDelegates = new List<(DelegateDeclarationNode Node, TypeInfo Type)>();
            foreach (var unit in pendingUnits)
            {
                foreach (var decl in EnumerateSiblingTopLevelDeclarations(unit))
                {
                    if (decl is not DelegateDeclarationNode node || string.IsNullOrEmpty(node.Name)) continue;
                    if (GlobalScope.Resolve(node.Name) != null) continue;

                    var delegateType = new TypeInfo(node.Name, TypeKind.Delegate);
                    GlobalScope.Define(new Symbol(node.Name, SymbolKind.Class, delegateType, 0, 0)
                    {
                        IsImported = true,
                        IsSiblingSignature = true,
                        SourceModule = unit.ModuleName
                    });
                    pendingDelegates.Add((node, delegateType));
                }
            }

            foreach (var (node, delegateType) in pendingDelegates)
            {
                var returnType = node.ReturnType == null
                    ? _typeManager.VoidType
                    : ResolveSiblingSignatureType(node.ReturnType) ?? _typeManager.ObjectType;
                RecordDelegateSignature(delegateType, node, returnType,
                    BuildSiblingSignatureParameters(node.Parameters));
            }
        }

        /// <summary>
        /// The top-level declarations of a parsed sibling that participate in
        /// cross-file visibility, mirroring the compiled path: .cls/.class
        /// units expose only their class, .mod units promote their module
        /// members to the top level, and other files expose their own
        /// top-level declarations. (Function/sub members nested in explicit
        /// Module/Namespace/Class blocks are additionally flattened by
        /// RegisterSiblingDeclarationSignature, mirroring the compiled path's
        /// pass-1 flattening.)
        /// </summary>
        private static IEnumerable<ASTNode> EnumerateSiblingTopLevelDeclarations(CompilationUnit unit)
        {
            foreach (var decl in unit.AST.Declarations)
            {
                if (unit.IsClassFile)
                {
                    if (decl is ClassNode)
                        yield return decl;
                    continue;
                }

                if (unit.IsModFile && decl is ModuleNode moduleNode)
                {
                    foreach (var member in moduleNode.Members)
                        yield return member;
                    continue;
                }

                foreach (var node in FlattenNamespace(decl))
                    yield return node;
            }
        }

        /// <summary>Namespace blocks are transparent for sibling signatures: their classes and enums
        /// are visible exactly as a top-level one is.</summary>
        private static IEnumerable<ASTNode> FlattenNamespace(ASTNode node)
        {
            if (node is NamespaceNode ns)
            {
                foreach (var child in ns.Members)
                    foreach (var nested in FlattenNamespace(child))
                        yield return nested;
                yield break;
            }

            yield return node;

            // An enum declared in a Module is a type of the project, as it is once its file is compiled.
            if (node is ModuleNode module)
                foreach (var nested in module.Members.OfType<EnumNode>())
                    yield return nested;
        }

        /// <summary>
        /// Define an imported class symbol with an empty TypeInfo for a class
        /// declared in a not-yet-compiled sibling. Members are populated in a
        /// second pass. Returns null when the name is already taken (stdlib,
        /// a completed sibling, or an earlier pending sibling wins).
        /// </summary>
        private void RegisterSiblingEnumShell(EnumNode enumNode, CompilationUnit unit)
        {
            if (string.IsNullOrEmpty(enumNode.Name)) return;
            if (GlobalScope.Resolve(enumNode.Name) != null) return;

            var enumType = _typeManager.GetType(enumNode.Name)
                           ?? _typeManager.DefineType(enumNode.Name, TypeKind.Enum);
            if (enumType == null) return;

            GlobalScope.Define(new Symbol(enumNode.Name, SymbolKind.Type, enumType, 0, 0)
            {
                IsImported = true,
                IsSiblingSignature = true,
                SourceModule = unit.ModuleName
            });

            foreach (var member in enumNode.Members)
            {
                var name = enumNode.Name + "." + member.Name;
                if (GlobalScope.Resolve(name) == null)
                {
                    GlobalScope.Define(new Symbol(name, SymbolKind.Constant, enumType, 0, 0)
                    {
                        IsImported = true,
                        IsSiblingSignature = true,
                        SourceModule = unit.ModuleName
                    });
                }
            }
        }

        private TypeInfo RegisterSiblingClassShell(ClassNode classNode, CompilationUnit unit)
        {
            if (string.IsNullOrEmpty(classNode.Name)) return null;
            if (GlobalScope.Resolve(classNode.Name) != null) return null;

            var classType = new TypeInfo(classNode.Name, TypeKind.Class);
            classType.IsAbstract = classNode.IsAbstract;
            classType.IsExtern = classNode.IsExtern;
            classType.TypeParameterNames = classNode.GenericParameters.ToList();

            var symbol = new Symbol(classNode.Name, SymbolKind.Class, classType, 0, 0)
            {
                IsImported = true,
                IsSiblingSignature = true,
                SourceModule = unit.ModuleName
            };
            GlobalScope.Define(symbol);
            return classType;
        }

        /// <summary>
        /// The interface twin of <see cref="RegisterSiblingClassShell"/>: an imported Interface symbol
        /// with an empty <see cref="TypeInfo"/>, members filled by
        /// <see cref="PopulateSiblingInterfaceMembers"/>. Null when the name is already taken.
        /// </summary>
        private TypeInfo RegisterSiblingInterfaceShell(InterfaceNode interfaceNode, CompilationUnit unit)
        {
            if (string.IsNullOrEmpty(interfaceNode.Name)) return null;
            if (GlobalScope.Resolve(interfaceNode.Name) != null) return null;

            var interfaceType = new TypeInfo(interfaceNode.Name, TypeKind.Interface);
            GlobalScope.Define(new Symbol(interfaceNode.Name, SymbolKind.Interface, interfaceType, 0, 0)
            {
                IsImported = true,
                IsSiblingSignature = true,
                SourceModule = unit.ModuleName
            });
            return interfaceType;
        }

        /// <summary>
        /// A not-yet-compiled sibling interface's members, from its declaration alone — the same
        /// shapes <see cref="Visit(InterfaceNode)"/> registers (methods with their signatures,
        /// properties accessor-backed with their ReadOnly/WriteOnly), resolved through the sibling
        /// path's own <see cref="ResolveSiblingSignatureType"/> so nothing reports against this unit.
        /// </summary>
        private void PopulateSiblingInterfaceMembers(InterfaceNode interfaceNode, TypeInfo interfaceType)
        {
            foreach (var method in interfaceNode.Methods)
            {
                if (string.IsNullOrEmpty(method.Name)) continue;
                var returnType = method.ReturnType == null
                    ? _typeManager.VoidType
                    : ResolveSiblingSignatureType(method.ReturnType) ?? _typeManager.ObjectType;
                interfaceType.Members[method.Name] = new Symbol(method.Name,
                    method.ReturnType == null ? SymbolKind.Subroutine : SymbolKind.Function, returnType, 0, 0)
                {
                    ReturnType = returnType,
                    Parameters = BuildSiblingSignatureParameters(method.Parameters),
                    Access = AccessModifier.Public,
                    IsSiblingSignature = true
                };
            }

            foreach (var prop in interfaceNode.Properties)
            {
                if (string.IsNullOrEmpty(prop.Name)) continue;
                var propertyType = prop.PropertyType == null
                    ? _typeManager.ObjectType
                    : ResolveSiblingSignatureType(prop.PropertyType) ?? _typeManager.ObjectType;
                interfaceType.Members[prop.Name] = new Symbol(prop.Name, SymbolKind.Property, propertyType, 0, 0)
                {
                    Access = AccessModifier.Public,
                    IsAccessorBacked = true,
                    IsReadOnly = prop.IsReadOnly,
                    IsWriteOnly = prop.IsWriteOnly,
                    IsSiblingSignature = true
                };
            }
        }

        /// <summary>
        /// A user type named by a DECLARATION — a class's <c>Inherits</c> / <c>Implements</c>, an
        /// <c>Extension</c> method's extended type: this unit's own types first (the type manager —
        /// in-file declarations, completed siblings, built-ins), then any type SYMBOL in scope, which
        /// is where a not-yet-compiled sibling's shell lives. Asking the type manager alone made
        /// <c>Inherits Shape</c> "Unknown base class" (and <c>Extension Function F(w As Widget)</c>
        /// "Cannot extend unknown type") whenever the type's file compiled AFTER this one, while the
        /// reverse order built and ran (form-designer followup 1).
        /// </summary>
        private TypeInfo ResolveDeclaredTypeAcrossUnits(string name)
            => _typeManager.GetType(name) ?? ResolveTypeSymbol(name)?.Type;

        /// <summary>
        /// Record a class's members (methods, constructors, fields, properties, constants) on its
        /// <see cref="TypeInfo"/> from its declaration alone, before any body is analyzed.
        ///
        /// <para>⚠ SHARED by the two paths that need a class's members known before the class's own
        /// <see cref="Visit(ClassNode)"/> runs: the cross-file sibling sweep
        /// (<see cref="RegisterPendingSiblingSignatures"/>) and the in-file pass 1
        /// (<see cref="RegisterClassMemberSignatures"/>). They want the same member SHAPES from the
        /// same nodes, so this is one method with two axes rather than two methods that drift.</para>
        ///
        /// <para>⛔ PRIVATE members are recorded too, with their <c>Access</c> — the same set pass 2's
        /// <see cref="Visit(ClassNode)"/> leaves in <c>Members</c>. They were once left out as
        /// inert, and stopped being inert when <see cref="ResolveClassMember"/> began reading
        /// <c>Members</c> for a bare name: a Private member declared BELOW the method naming it bare
        /// was "Undefined identifier" on every backend (task #152, ADR-0007's P17), and a Private
        /// <c>Const</c> or field fell to the permissive .NET-type arm and typed Object. Visibility
        /// is not decided here: <see cref="TypeInfo.ResolveMember"/> already returns a Private
        /// member only for its OWN class, so a derived class naming its base's Private member stays
        /// refused. (Access is not enforced on a member read from OUTSIDE the class — reading
        /// <c>c._n</c> compiles whichever order the class is declared in. A separate pre-existing
        /// gap, unchanged here.)</para>
        ///
        /// <para>⛔ <paramref name="includeConstructors"/> is FALSE in-file, so
        /// <see cref="RegisterConstructorSignature"/> stays the single owner of <c>.ctorN</c>. Its
        /// guard returns early on an existing key, so writing one here would retire it silently
        /// rather than visibly. ⚠ Stated honestly: that mutation SURVIVES — flipping it to true
        /// passes every test. The two parameter builders do differ in source
        /// (<see cref="BuildSiblingSignatureParameters"/> resolves arrays and generics through
        /// <see cref="ResolveSiblingSignatureType"/> and treats a default value as Optional, where
        /// the constructor path reads <c>GetType(param.Type?.Name)</c> and only <c>IsOptional</c>),
        /// but the shape that would show it — an ARRAY constructor parameter — does not parse
        /// (<c>Sub New(vs() As Integer)</c> is a syntax error), and a bare default value behaves
        /// the same through both. So no reachable program can hold this, and the flag is here to
        /// keep one owner rather than because a test demands it. Unifying the two builders onto the
        /// more capable one is a real improvement and its own change.</para>
        /// </summary>
        /// <summary>
        /// Pass 1: an interface's method and property signatures, the twin of
        /// <see cref="PopulateClassMemberSignatures"/> — so a call through an interface declared
        /// BELOW it has its declared type (`s.Area() + 1` was "Arithmetic operator '+' requires
        /// numeric operands": the member was unknown, so Object). Visit(InterfaceNode) overwrites
        /// every entry with the fully analyzed symbol.
        /// </summary>
        private void PopulateInterfaceMemberSignatures(InterfaceNode iface, TypeInfo interfaceType)
        {
            if (interfaceType?.Kind != TypeKind.Interface || interfaceType.Members == null) return;

            foreach (var method in iface.Methods ?? new List<FunctionNode>())
            {
                var returnType = method.ReturnType == null
                    ? _typeManager.VoidType
                    : ResolveSiblingSignatureType(method.ReturnType) ?? _typeManager.ObjectType;
                interfaceType.Members[method.Name] = new Symbol(method.Name,
                    method.ReturnType == null ? SymbolKind.Subroutine : SymbolKind.Function, returnType, 0, 0)
                {
                    ReturnType = returnType,
                    Parameters = BuildSiblingSignatureParameters(method.Parameters),
                    Access = AccessModifier.Public
                };
            }

            foreach (var prop in iface.Properties ?? new List<PropertyNode>())
            {
                interfaceType.Members[prop.Name] = new Symbol(prop.Name, SymbolKind.Property,
                    ResolveSiblingSignatureType(prop.PropertyType) ?? _typeManager.ObjectType, 0, 0)
                {
                    Access = AccessModifier.Public,
                    IsReadOnly = prop.IsReadOnly,
                    IsWriteOnly = prop.IsWriteOnly
                };
            }
        }

        private void PopulateClassMemberSignatures(
            ClassNode classNode, TypeInfo classType, bool includeConstructors)
        {
            RecordSharedMembers(classNode, classType);
            if (classNode.Members == null || classType?.Members == null) return;

            using var classParameters = NameSignatureTypeParameters(classNode.GenericParameters);

            foreach (var member in classNode.Members)
            {
                switch (member)
                {
                    case FunctionNode func:
                    {
                        using var ownParameters = NameSignatureTypeParameters(func.GenericParameters);
                        var returnType = ResolveSiblingSignatureType(func.ReturnType) ?? _typeManager.ObjectType;
                        classType.Members[func.Name] = new Symbol(func.Name, SymbolKind.Function, returnType, 0, 0)
                        {
                            ReturnType = returnType,
                            Parameters = BuildSiblingSignatureParameters(func.Parameters),
                            GenericParameters = TypeParametersNamed(func.GenericParameters),
                            Access = func.Access
                        };
                        break;
                    }

                    case SubroutineNode sub:
                    {
                        using var ownParameters = NameSignatureTypeParameters(sub.GenericParameters);
                        classType.Members[sub.Name] = new Symbol(sub.Name, SymbolKind.Subroutine, _typeManager.VoidType, 0, 0)
                        {
                            ReturnType = _typeManager.VoidType,
                            Parameters = BuildSiblingSignatureParameters(sub.Parameters),
                            GenericParameters = TypeParametersNamed(sub.GenericParameters),
                            Access = sub.Access
                        };
                        break;
                    }

                    // A `Shared Sub New` is the type initializer, never callable by `New` (#208).
                    case ConstructorNode ctor when includeConstructors && !ctor.IsShared:
                    {
                        var ctorSymbol = new Symbol(".ctor", SymbolKind.Function, classType, 0, 0)
                        {
                            ReturnType = classType,
                            Parameters = BuildSiblingSignatureParameters(ctor.Parameters),
                            Access = ctor.Access
                        };
                        classType.Members[$".ctor{ctor.Parameters.Count}"] = ctorSymbol;
                        break;
                    }

                    case VariableDeclarationNode field:
                    {
                        classType.Members[field.Name] = new Symbol(field.Name, SymbolKind.Variable,
                            ResolveSiblingSignatureType(field.Type) ?? _typeManager.ObjectType, 0, 0)
                        {
                            Access = field.Access
                        };
                        break;
                    }

                    case PropertyNode prop:
                    {
                        classType.Members[prop.Name] = new Symbol(prop.Name, SymbolKind.Property,
                            ResolveSiblingSignatureType(prop.PropertyType) ?? _typeManager.ObjectType, 0, 0)
                        {
                            Access = prop.Access,
                            // ADR-0007 — the same two facts Visit(PropertyNode) records, so a
                            // bare use that binds through THIS signature (a class declared in a
                            // sibling file, or below its use) lowers the same way.
                            IsAccessorBacked = prop.IsAccessorBacked,
                            IsShared = prop.IsStatic,
                            // Task #178 — the same three facts, for the same reason: a use that
                            // binds through THIS signature is judged BC30526/BC30524 identically.
                            IsReadOnly = prop.IsReadOnly,
                            IsWriteOnly = prop.IsWriteOnly,
                            IsAutoProperty = prop.IsAuto
                        };
                        break;
                    }

                    case ConstantDeclarationNode constant:
                    {
                        classType.Members[constant.Name] = new Symbol(constant.Name, SymbolKind.Constant,
                            SignatureTypeOfConstant(constant) ?? _typeManager.ObjectType, 0, 0)
                        {
                            Access = constant.Access,
                            IsConstant = true
                        };
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// Register one top-level declaration of a pending sibling as an
        /// imported signature symbol. Functions, subroutines and classes are
        /// always visible (compiled-path parity); fields require Public;
        /// constants mirror the compiled path, where constant symbols carry
        /// the default (public) symbol access and are therefore exported.
        /// Members of explicit Module/Namespace/Class blocks are flattened to
        /// the top level exactly like the compiled path: its in-file pass 1
        /// (RegisterDeclarations) registers every nested function/sub
        /// signature straight into the unit's GLOBAL scope before any scope
        /// is entered, and CollectExportedSymbols then exports them — which
        /// is precisely why cross-file calls into explicit Module blocks work
        /// when the callee compiles first.
        /// </summary>
        private void RegisterSiblingDeclarationSignature(ASTNode decl, CompilationUnit unit)
        {
            switch (decl)
            {
                case FunctionNode func:
                    RegisterSiblingFunctionSignature(func, unit, applyDeclaredAccess: true);
                    break;

                case SubroutineNode sub:
                    RegisterSiblingSubroutineSignature(sub, unit, applyDeclaredAccess: true);
                    break;

                case ModuleNode moduleNode:
                    // The compiled path also exports the Module symbol itself
                    // (Visit(ModuleNode) defines it in the global scope).
                    if (!string.IsNullOrEmpty(moduleNode.Name) && GlobalScope.Resolve(moduleNode.Name) == null)
                    {
                        GlobalScope.Define(new Symbol(moduleNode.Name, SymbolKind.Module, null, 0, 0)
                        {
                            IsImported = true,
                            IsSiblingSignature = true,
                            SourceModule = unit.ModuleName
                        });
                    }
                    RegisterSiblingContainerMemberSignatures(moduleNode.Members, unit, applyDeclaredAccess: true,
                        owningModule: moduleNode.Name);
                    break;

                case NamespaceNode namespaceNode:
                    RegisterSiblingContainerMemberSignatures(namespaceNode.Members, unit, applyDeclaredAccess: true);
                    break;

                // .cls/.class units export ONLY their class symbol (Compiler.
                // CollectExportedSymbols IsClassFile filter), so their method
                // signatures must not be flattened. For every other file the
                // compiled path flattens class-member signatures globally.
                case ClassNode classNode when !unit.IsClassFile:
                    RegisterSiblingContainerMemberSignatures(classNode.Members, unit, applyDeclaredAccess: false);
                    break;

                case VariableDeclarationNode field when field.Access == AccessModifier.Public:
                {
                    if (GlobalScope.Resolve(field.Name) != null) return;
                    GlobalScope.Define(new Symbol(field.Name, SymbolKind.Variable,
                        ResolveSiblingSignatureType(field.Type) ?? _typeManager.ObjectType, 0, 0)
                    {
                        IsImported = true,
                        IsSiblingSignature = true,
                        SourceModule = unit.ModuleName,
                        Access = field.Access
                    });
                    break;
                }

                case ConstantDeclarationNode constant:
                {
                    if (GlobalScope.Resolve(constant.Name) != null) return;
                    GlobalScope.Define(new Symbol(constant.Name, SymbolKind.Constant,
                        SignatureTypeOfConstant(constant) ?? _typeManager.ObjectType, 0, 0)
                    {
                        IsImported = true,
                        IsSiblingSignature = true,
                        SourceModule = unit.ModuleName,
                        IsConstant = true
                    });
                    break;
                }

                // ClassNode shells were registered in pass 1; anything else
                // (structures, enums, interfaces, ...) keeps its current
                // cross-file behavior.
            }
        }

        /// <summary>
        /// Flatten the function/sub signatures nested in a Module, Namespace
        /// or Class block of a pending sibling into the global scope, exactly
        /// mirroring RegisterDeclaration's recursion for completed units.
        /// Fields and constants inside these containers are NOT flattened —
        /// the compiled path's pass 1 only registers functions/subs, so
        /// registering more here would make code compile caller-first that
        /// fails callee-first.
        ///
        /// <para><paramref name="applyDeclaredAccess"/> is true for a Module's (and a
        /// Namespace's) procedures: a completed sibling exports them with their declared
        /// access and the use site refuses a Private one, so a pending sibling's must carry
        /// it too — otherwise a <c>Private Function</c> was callable whenever its file was
        /// listed AFTER the caller's, and refused when it was listed before. A class's
        /// methods keep the default, as before.</para>
        ///
        /// <para><paramref name="owningModule"/> is the Module a procedure belongs to, stamped as
        /// the compiled path's pass 1 stamps it (<see cref="RecordModuleProcedure"/>), so a bare
        /// call into a not-yet-compiled sibling's Module is owned by that Module and not by the file.</para>
        /// </summary>
        private void RegisterSiblingContainerMemberSignatures(IEnumerable<ASTNode> members, CompilationUnit unit,
            bool applyDeclaredAccess, string owningModule = null)
        {
            if (members == null) return;

            foreach (var member in members)
            {
                switch (member)
                {
                    case FunctionNode func:
                        RegisterSiblingFunctionSignature(func, unit, applyDeclaredAccess, owningModule);
                        break;
                    case SubroutineNode sub:
                        RegisterSiblingSubroutineSignature(sub, unit, applyDeclaredAccess, owningModule);
                        break;
                    case ModuleNode nestedModule:
                        RegisterSiblingContainerMemberSignatures(nestedModule.Members, unit, applyDeclaredAccess: true,
                            owningModule: nestedModule.Name);
                        break;
                    case ClassNode nestedClass:
                        RegisterSiblingContainerMemberSignatures(nestedClass.Members, unit, applyDeclaredAccess: false);
                        break;
                    case NamespaceNode nestedNamespace:
                        RegisterSiblingContainerMemberSignatures(nestedNamespace.Members, unit, applyDeclaredAccess: true);
                        break;
                }
            }
        }

        private void RegisterSiblingFunctionSignature(FunctionNode func, CompilationUnit unit, bool applyDeclaredAccess,
            string owningModule = null)
        {
            if (string.IsNullOrEmpty(func.Name)) return;
            if (GlobalScope.Resolve(func.Name) != null) return;
            GlobalScope.Define(BuildSiblingProcedureSignature(func, unit, applyDeclaredAccess, owningModule));
        }

        private void RegisterSiblingSubroutineSignature(SubroutineNode sub, CompilationUnit unit, bool applyDeclaredAccess,
            string owningModule = null)
        {
            if (string.IsNullOrEmpty(sub.Name)) return;
            if (GlobalScope.Resolve(sub.Name) != null) return;
            GlobalScope.Define(BuildSiblingProcedureSignature(sub, unit, applyDeclaredAccess, owningModule));
        }

        /// <summary>
        /// The signature symbol of a not-yet-compiled sibling's Function or Sub, from its declaration
        /// alone. Not defined anywhere — the callers decide that (the global flattening above, or the
        /// qualified <c>Module.Proc</c> channel, which must not be first-wins).
        /// </summary>
        private Symbol BuildSiblingProcedureSignature(ASTNode procedure, CompilationUnit unit, bool applyDeclaredAccess,
            string owningModule)
        {
            Symbol symbol;
            AccessModifier access;
            if (procedure is FunctionNode func)
            {
                using var ownParameters = NameSignatureTypeParameters(func.GenericParameters);
                var returnType = ResolveSiblingSignatureType(func.ReturnType) ?? _typeManager.ObjectType;
                symbol = new Symbol(func.Name, SymbolKind.Function, returnType, 0, 0)
                {
                    ReturnType = returnType,
                    Parameters = BuildSiblingSignatureParameters(func.Parameters),
                    GenericParameters = TypeParametersNamed(func.GenericParameters)
                };
                access = func.Access;
            }
            else
            {
                var sub = (SubroutineNode)procedure;
                using var ownParameters = NameSignatureTypeParameters(sub.GenericParameters);
                symbol = new Symbol(sub.Name, SymbolKind.Subroutine, _typeManager.VoidType, 0, 0)
                {
                    ReturnType = _typeManager.VoidType,
                    Parameters = BuildSiblingSignatureParameters(sub.Parameters),
                    GenericParameters = TypeParametersNamed(sub.GenericParameters)
                };
                access = sub.Access;
            }

            symbol.IsImported = true;
            symbol.IsSiblingSignature = true;
            symbol.SourceModule = unit.ModuleName;
            symbol.OwningModule = owningModule;
            if (applyDeclaredAccess)
            {
                symbol.Access = access;
            }
            return symbol;
        }

        private List<Symbol> BuildSiblingSignatureParameters(List<ParameterNode> parameters)
        {
            var result = new List<Symbol>();
            if (parameters == null) return result;

            foreach (var param in parameters)
            {
                var paramType = ResolveSiblingSignatureType(param.Type) ?? _typeManager.ObjectType;
                result.Add(new Symbol(param.Name, SymbolKind.Parameter, paramType, 0, 0)
                {
                    IsOptional = param.IsOptional || param.DefaultValue != null,
                    IsByRef = param.IsByRef,
                    IsParamArray = param.IsParamArray,
                    DefaultValueExpression = param.DefaultValue
                });
            }
            return result;
        }

        /// <summary>
        /// Resolve a type reference for a sibling signature without ever
        /// reporting diagnostics against the current unit (the sibling's own
        /// compilation reports its errors). Prefers class shells already
        /// registered from siblings, then the type manager, then a permissive
        /// named TypeInfo (parity with ResolveTypeName's .NET fallback).
        /// </summary>
        private TypeInfo ResolveSiblingSignatureType(TypeReference typeRef)
        {
            if (typeRef == null) return null;

            if (typeRef.IsArray)
            {
                var elementType = ResolveSiblingSignatureTypeName(typeRef.Name);
                // report: false — a sibling's own compilation reports its diagnostics, and this
                // path deliberately never accuses the current unit (see the method summary).
                return _typeManager.CreateArrayType(
                    elementType, ResolveArrayDimensionSizes(typeRef, report: false));
            }

            if (typeRef.GenericArguments.Count > 0)
            {
                var typeArgs = typeRef.GenericArguments
                    .Select(ResolveSiblingSignatureType)
                    .Select(t => t ?? _typeManager.ObjectType)
                    .ToList();
                var genericType = BuildGenericType(typeRef.Name, typeArgs);
                if (genericType == null)
                {
                    genericType = WithNetWidening(new TypeInfo(typeRef.Name, TypeKind.Class));
                    genericType.GenericArguments.AddRange(typeArgs);
                }
                if (IsDelegateTypeName(typeRef.Name))
                {
                    genericType.Kind = TypeKind.Delegate;
                }
                return genericType;
            }

            return ResolveSiblingSignatureTypeName(typeRef.Name);
        }

        /// <summary>The type parameters in reach of the signature being read (pass 1 has no scopes).</summary>
        private readonly List<string> _signatureTypeParameters = new List<string>();

        /// <summary>
        /// Makes <paramref name="names"/> mean type parameters to <see cref="ResolveSiblingSignatureType"/>
        /// until the result is disposed. Without it a signature's <c>T</c> was a class called "T",
        /// which no type argument ever replaced.
        /// </summary>
        private IDisposable NameSignatureTypeParameters(List<string> names)
        {
            var count = _signatureTypeParameters.Count;
            if (names != null) _signatureTypeParameters.AddRange(names);
            return new SignatureTypeParameterScope(_signatureTypeParameters, count);
        }

        private sealed class SignatureTypeParameterScope : IDisposable
        {
            private readonly List<string> _names;
            private readonly int _count;

            public SignatureTypeParameterScope(List<string> names, int count)
            {
                _names = names;
                _count = count;
            }

            public void Dispose() => _names.RemoveRange(_count, _names.Count - _count);
        }

        private static List<TypeInfo> TypeParametersNamed(List<string> names) =>
            names?.Select(n => new TypeInfo(n, TypeKind.TypeParameter)).ToList() ?? new List<TypeInfo>();

        /// <summary>
        /// A type parameter carrying its constraints: a class it must inherit is its base type and
        /// an interface it must implement is one of its interfaces, so <c>x.Say()</c> on a
        /// <c>T As Animal</c> finds Animal's Say and a T goes where an Animal is wanted.
        /// </summary>
        private TypeInfo MakeTypeParameter(string name, List<GenericTypeParameter> declared)
        {
            var result = new TypeInfo(name, TypeKind.TypeParameter);
            var constraints = declared?
                .FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.Constraints;
            if (constraints == null) return result;

            foreach (var constraint in constraints)
            {
                if (constraint.Kind != GenericConstraintKind.Type || string.IsNullOrEmpty(constraint.TypeName)) continue;
                var type = ResolveTypeName(constraint.TypeName);
                if (type == null) continue;
                if (type.Kind == TypeKind.Class && type.DeclaredMemberNames != null && result.BaseType == null)
                    result.BaseType = type;
                else
                    result.Interfaces.Add(type);
            }
            return result;
        }

        /// <summary>
        /// A member a type parameter has through an INTERFACE constraint; a class constraint is the
        /// base type, which <see cref="TypeInfo.ResolveMember"/> walks already. Also answers the
        /// constraint it came from, and reports a constraint whose members this compiler cannot
        /// list (a .NET one, <c>T As IComparable</c>) through <paramref name="unlisted"/>.
        /// </summary>
        private Symbol ResolveConstraintMember(TypeInfo typeParameter, string memberName, out TypeInfo unlisted)
        {
            unlisted = null;
            var pending = new Queue<TypeInfo>(typeParameter.Interfaces);
            var seen = new HashSet<TypeInfo>(ReferenceEqualityComparer.Instance);
            while (pending.Count > 0)
            {
                var constraint = pending.Dequeue();
                if (constraint == null || !seen.Add(constraint)) continue;
                if (constraint.ResolveMember(memberName) is { } member) return member;
                if (constraint.Kind != TypeKind.Interface) unlisted ??= constraint;
                foreach (var inherited in constraint.Interfaces) pending.Enqueue(inherited);
            }
            return null;
        }

        /// <summary>
        /// The class a generic type reference is built from: this unit's or a compiled sibling's
        /// (the type table), or one in a file not compiled yet (its shell, which is only in scope).
        /// </summary>
        private TypeInfo GenericDefinitionNamed(string name) =>
            _typeManager.GetType(name)
            ?? (GlobalScope.Resolve(name) is { Kind: SymbolKind.Class, Type: { TypeParameterNames.Count: > 0 } shell } ? shell : null)
            ?? (ResolveProjectSymbolType(name) is { TypeParameterNames.Count: > 0 } project ? project : null);

        private TypeInfo BuildGenericType(string name, List<TypeInfo> typeArguments) =>
            GenericDefinitionNamed(name) is { } definition
                ? TypeManager.CreateGenericType(definition, typeArguments)
                : null;

        private TypeInfo ResolveSiblingSignatureTypeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return _typeManager.ObjectType;

            if (_signatureTypeParameters.Contains(name, StringComparer.OrdinalIgnoreCase))
                return new TypeInfo(name, TypeKind.TypeParameter);

            // A class/struct/interface symbol already in scope — including a
            // shell registered from another pending sibling — carries the type
            // with its members.
            var symbol = GlobalScope.Resolve(name);
            if (symbol?.Type != null &&
                (symbol.Kind == SymbolKind.Class || symbol.Kind == SymbolKind.Structure ||
                 symbol.Kind == SymbolKind.Interface || symbol.Kind == SymbolKind.Type))
            {
                return symbol.Type;
            }

            return _typeManager.GetType(name) ?? WithNetWidening(new TypeInfo(name, TypeKind.Class));
        }

        /// <summary>
        /// Configure the project-wide symbol table for cross-file resolution
        /// </summary>
        public void ConfigureProjectSymbols(ProjectSymbolTable projectSymbols, string currentModuleName)
        {
            ConfigureProjectSymbols(projectSymbols, currentModuleName, null);
        }

        /// <summary>
        /// Configure the project-wide symbol table for cross-file resolution.
        /// <paramref name="indeterminateImports"/> names modules the caller
        /// could not index but cannot prove unresolvable (e.g. a sibling file
        /// that is transiently unparseable, or a module-named subdirectory the
        /// compiler's resolver would find) — imports of those must not error.
        /// </summary>
        public void ConfigureProjectSymbols(ProjectSymbolTable projectSymbols, string currentModuleName,
            IEnumerable<string> indeterminateImports)
        {
            _projectSymbols = projectSymbols;
            _currentModuleName = currentModuleName;
            _indeterminateImports = indeterminateImports != null
                ? new HashSet<string>(indeterminateImports, StringComparer.OrdinalIgnoreCase)
                : null;
        }

        /// <summary>
        /// Get the current compilation unit
        /// </summary>
        public CompilationUnit CurrentUnit => _currentUnit;

        /// <summary>
        /// Resolve a qualified name (ModuleName.Symbol) from the project symbol table or external libraries
        /// </summary>
        private Symbol ResolveQualifiedName(string name)
        {
            // Check if name contains a dot (qualified name like ModuleName.Symbol)
            var dotIndex = name.IndexOf('.');
            if (dotIndex > 0)
            {
                var moduleName = name.Substring(0, dotIndex);
                var symbolName = name.Substring(dotIndex + 1);

                // First check project symbols
                if (_projectSymbols != null)
                {
                    var symbol = _projectSymbols.LookupQualified(moduleName, symbolName);
                    if (symbol != null)
                        return symbol;
                }

                // Then check external libraries
                if (_externalLibraries.TryGetValue(moduleName, out var library))
                {
                    return library.GetSymbol(symbolName);
                }
            }

            // Unqualified name - first check imported modules (from "Import ModuleName" statements)
            // These have priority for shorthand access
            foreach (var importedModule in _importedModules)
            {
                // Check project symbols
                if (_projectSymbols != null)
                {
                    var symbol = _projectSymbols.LookupQualified(importedModule, name);
                    if (symbol != null)
                    {
                        // Mark as imported so IRBuilder can qualify the call
                        symbol.IsImported = true;
                        symbol.SourceModule = importedModule;
                        return symbol;
                    }
                }

                // Check external libraries
                if (_externalLibraries.TryGetValue(importedModule, out var library))
                {
                    var symbol = library.GetSymbol(name);
                    if (symbol != null && symbol.IsPublic)
                    {
                        symbol.IsImported = true;
                        symbol.SourceModule = importedModule;
                        return symbol;
                    }
                }
            }

            // Not found in imports - symbol not accessible without qualification
            // (Public symbols require either "Import" or "ModuleName.Symbol" access)
            return null;
        }

        /// <summary>
        /// Configure the type registry for .NET assembly loading
        /// </summary>
        public void ConfigureTypeRegistry(TypeRegistry registry)
        {
            _typeRegistry = registry;
        }

        /// <summary>
        /// Configure the external library loader
        /// </summary>
        public void ConfigureExternalLibraryLoader(ExternalLibraryLoader loader)
        {
            _libraryLoader = loader;
        }

        /// <summary>
        /// Get the external library loader
        /// </summary>
        public ExternalLibraryLoader LibraryLoader => _libraryLoader;

        /// <summary>
        /// Resolve a symbol from external libraries
        /// </summary>
        private Symbol ResolveFromExternalLibraries(string name)
        {
            // Check if name contains a dot (LibraryName.Symbol)
            var dotIndex = name.IndexOf('.');
            if (dotIndex > 0)
            {
                var libraryName = name.Substring(0, dotIndex);
                var symbolName = name.Substring(dotIndex + 1);

                if (_externalLibraries.TryGetValue(libraryName, out var library))
                {
                    return library.GetSymbol(symbolName);
                }
            }

            // Check all imported external libraries for unqualified access
            foreach (var kvp in _externalLibraries)
            {
                var symbol = kvp.Value.GetSymbol(name);
                if (symbol != null && symbol.IsPublic)
                    return symbol;
            }

            return null;
        }

        /// <summary>
        /// True if the name resolves to a value symbol (variable/parameter/
        /// constant/property) rather than a type or module — used to stop a
        /// local variable from being misread as a module reference.
        /// </summary>
        private bool ResolvesToValueSymbol(string name)
        {
            var sym = _currentScope?.Resolve(name);
            return sym != null && (sym.Kind == SymbolKind.Variable
                || sym.Kind == SymbolKind.Parameter
                || sym.Kind == SymbolKind.Constant
                || sym.Kind == SymbolKind.Property);
        }

        /// <summary>
        /// Find a compilation unit by module name
        /// </summary>
        private CompilationUnit FindModuleByName(string moduleName)
        {
            if (_moduleRegistry == null) return null;

            foreach (var unit in _moduleRegistry.Modules)
            {
                if (unit.ModuleName.Equals(moduleName, StringComparison.OrdinalIgnoreCase))
                {
                    return unit;
                }
            }
            return null;
        }

        /// <summary>
        /// Get all loaded .NET types for IntelliSense
        /// </summary>
        public IEnumerable<NetTypeInfo> GetLoadedNetTypes()
        {
            if (_typeRegistry == null)
                return Enumerable.Empty<NetTypeInfo>();

            return _typeRegistry.GetAllLoadedTypes();
        }

        /// <summary>
        /// Get members of a .NET type for IntelliSense
        /// </summary>
        public IEnumerable<NetMemberInfo> GetNetTypeMembers(string typeName)
        {
            if (_typeRegistry == null)
                return Enumerable.Empty<NetMemberInfo>();

            return _typeRegistry.GetTypeMembers(typeName);
        }

        /// <summary>
        /// Get .NET type info by name
        /// </summary>
        public NetTypeInfo GetNetType(string typeName)
        {
            return _typeRegistry?.GetType(typeName);
        }

        /// <summary>
        /// Resolve the type of a member on a .NET type (public wrapper over
        /// LookupNetTypeMember so IntelliSense can resolve method-chain
        /// receivers like "s.Trim()." without duplicating the compiler's
        /// return-type knowledge).
        /// </summary>
        public TypeInfo ResolveNetMemberType(string typeName, string memberName)
        {
            if (string.IsNullOrEmpty(typeName) || string.IsNullOrEmpty(memberName))
                return null;

            return LookupNetTypeMember(typeName, memberName);
        }

        public bool Analyze(ProgramNode program)
        {
            _errors.Clear();
            _nodeTypes.Clear();
            _nodeSymbols.Clear();
            _lambdaParameterSymbols.Clear();
            _returnVariableScopes.Clear();
            _referencedReturnVariables.Clear();
            _propertyAccessorScopes.Clear();
            _procedureNameUse = null;
            _lambdaScopes.Clear();
            _lambdaLocals.Clear();
            _lambdaParameters.Clear();
            _lambdaDiagnosticSites.Clear();
            _baseArgumentDiagnosticSites.Clear();
            _sharedMemberNames.Clear();
            _synthesizedSymbols.Clear();
            _delegateMemberInvocations.Clear();
            _elementReadCalls.Clear();
            _netNamespaces.Clear();
            _moduleMembers.Clear();

            GlobalScope = new Scope("Global", ScopeKind.Global, null);
            _currentScope = GlobalScope;

            // Register standard library functions
            RegisterStdLibFunctions();
            RecordConversionOperators();

            // Make sibling project files' public symbols visible (implicit
            // project-wide imports) before registering this unit's declarations.
            ImportImplicitProjectSymbols();

            try
            {
                // Pass 1: Register all function/sub signatures (allows forward references)
                RegisterDeclarations(program);

                // Pass 2: Full analysis including function bodies
                program.Accept(this);
                // Warnings are non-fatal: analysis succeeds unless an
                // Error-severity entry was recorded. Warning-severity entries
                // stay in Errors so callers can still render them.
                return !_errors.Any(e => e.Severity == ErrorSeverity.Error);
            }
            catch (Exception ex)
            {
                _errors.Add(new SemanticError($"Internal error: {ex.Message}\n{ex.StackTrace}", 0, 0));
                return false;
            }
        }

        public TypeInfo GetNodeType(ASTNode node)
        {
            _nodeTypes.TryGetValue(node, out var type);
            return type;
        }

        public Symbol GetNodeSymbol(ASTNode node)
        {
            _nodeSymbols.TryGetValue(node, out var symbol);
            return symbol;
        }

        /// <summary>
        /// ⭐ #229: every name this analysis saw the program USE — each symbol of every scope (every
        /// local of every block, every parameter, loop and Catch variable, member, global, procedure
        /// and type of this unit, plus the library and the sibling files' imported names) and the
        /// spelling of every identifier it analyzed, resolved or not. Ignoring case.
        ///
        /// <para>The one reader is the IR builder, when it must give a local a name of its own
        /// (<c>IRBuilder.EmittedLocalName</c>): a name in this set may denote something in the
        /// procedure, so a local named that way could hide or merge with it. A superset is safe;
        /// what matters is that nothing the program can name is missing. Computed on demand, and
        /// nothing here is written.</para>
        /// </summary>
        internal ISet<string> SpellingsInUse()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var scopes = new Stack<Scope>();
            if (GlobalScope != null) scopes.Push(GlobalScope);
            while (scopes.Count > 0)
            {
                var scope = scopes.Pop();
                foreach (var entry in scope.Symbols)
                {
                    names.Add(entry.Key);
                    if (!string.IsNullOrEmpty(entry.Value?.Name)) names.Add(entry.Value.Name);
                }
                foreach (var child in scope.Children) scopes.Push(child);
            }
            foreach (var node in _nodeTypes.Keys.Concat(_nodeSymbols.Keys))
                if (node is IdentifierExpressionNode { Name: { Length: > 0 } name }) names.Add(name);
            return names;
        }

        /// <summary>
        /// The declared type named <paramref name="name"/>, as this analysis registered it — a
        /// class's <see cref="TypeInfo.Members"/> is complete once <see cref="Analyze"/> has run
        /// (every method, Private ones included, and the sibling-file ones), which is what the
        /// IR builder needs to tell a class's own method from a same-named file-scope procedure.
        /// </summary>
        internal TypeInfo LookupType(string name) =>
            string.IsNullOrEmpty(name) ? null : _typeManager.GetType(name);

        private void SetNodeType(ASTNode node, TypeInfo type)
        {
            _nodeTypes[node] = type;
        }

        private void SetNodeSymbol(ASTNode node, Symbol symbol)
        {
            _nodeSymbols[node] = symbol;

            // ⭐ #169: THE ONE PLACE an identifier reference's NameBinding is recorded — here,
            // where its resolved symbol is, so the two can never disagree (the call site that
            // re-binds a callee to a module procedure writes through here too). Cleared at the
            // top of Visit(IdentifierExpressionNode), so a re-analysis that resolves nothing
            // leaves none behind.
            if (node is IdentifierExpressionNode reference)
                reference.Binding = BindingOf(reference, symbol);
        }

        /// <summary>
        /// The <see cref="NameBinding"/> a reference written <paramref name="reference"/> records
        /// for <paramref name="symbol"/>, or null for a synthesized declaration or a symbol whose name
        /// differs from the written one other than by case (ADR-0013 D8). An Event is recorded since
        /// #124 consumes it (D7).
        /// </summary>
        private NameBinding? BindingOf(IdentifierExpressionNode reference, Symbol symbol)
        {
            if (symbol == null || _synthesizedSymbols.Contains(symbol)) return null;

            var kind = BindingKindOf(symbol);
            if (kind == null) return null;

            if (!string.Equals(symbol.Name, reference.Name, StringComparison.OrdinalIgnoreCase))
            {
                UnboundByNameMismatch++;
                System.Diagnostics.Debug.WriteLine(
                    $"#169 D8: '{reference.Name}' (line {reference.Line}) resolved to {symbol.Kind} " +
                    $"'{symbol.Name}'; no binding recorded.");
                return null;
            }

            return new NameBinding(symbol.Name, kind.Value, symbol);
        }

        private NameBindingKind? BindingKindOf(Symbol symbol)
        {
            switch (symbol.Kind)
            {
                case SymbolKind.Parameter:
                    return _lambdaParameterSymbols.Contains(symbol)
                        ? NameBindingKind.LambdaParameter
                        : NameBindingKind.Parameter;
                case SymbolKind.Variable:
                case SymbolKind.Constant:
                    return StorageBindingKindOf(symbol);
                case SymbolKind.Property:
                    return NameBindingKind.Property;
                case SymbolKind.Function:
                case SymbolKind.Subroutine:
                    return NameBindingKind.Method;
                case SymbolKind.Event:
                    return NameBindingKind.Event;   // ADR-0013 D7: recorded since #124 consumes it
                default:
                    return NameBindingKind.Type;
            }
        }

        /// <summary>
        /// Where a variable or constant lives, by the scope that declared it: a procedure, block
        /// or loop scope holds a Local; a class scope a Field; the file, a Module or a Namespace a
        /// ModuleGlobal. A symbol with no declaring scope was found through a member table — a
        /// class's (a Field) or another module's or file's (a ModuleGlobal).
        /// </summary>
        private static NameBindingKind StorageBindingKindOf(Symbol symbol)
        {
            switch (symbol.DeclaringScope?.Kind)
            {
                case ScopeKind.Function:
                case ScopeKind.Subroutine:
                case ScopeKind.Block:
                case ScopeKind.Loop:
                    return NameBindingKind.Local;
                case ScopeKind.Class:
                case ScopeKind.Interface:
                    return NameBindingKind.Field;
                case ScopeKind.Global:
                case ScopeKind.Namespace:
                case ScopeKind.Module:
                    return NameBindingKind.ModuleGlobal;
                default:
                    return !string.IsNullOrEmpty(symbol.OwningModule) || symbol.IsImported
                           || !string.IsNullOrEmpty(symbol.SourceModule)
                        ? NameBindingKind.ModuleGlobal
                        : NameBindingKind.Field;
            }
        }

        /// <summary>
        /// Register standard library functions in the global scope
        /// </summary>
        private void RegisterStdLibFunctions()
        {
            // I/O Functions
            RegisterStdLibFunction("Print", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("value", _typeManager.GetType("Object")) });

            RegisterStdLibFunction("PrintLine", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("value", _typeManager.GetType("Object")) });

            RegisterStdLibFunction("Input", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("prompt", _typeManager.GetType("String")) });

            RegisterStdLibFunction("ReadLine", SymbolKind.Function, _typeManager.GetType("String"),
                Array.Empty<(string, TypeInfo)>());

            // String Functions
            RegisterStdLibFunction("Len", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("str", _typeManager.GetType("String")) });

            RegisterStdLibFunction("Mid", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("str", _typeManager.GetType("String")), ("start", _typeManager.GetType("Integer")), ("length", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("Left", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("str", _typeManager.GetType("String")), ("length", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("Right", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("str", _typeManager.GetType("String")), ("length", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("UCase", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("str", _typeManager.GetType("String")) });

            RegisterStdLibFunction("LCase", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("str", _typeManager.GetType("String")) });

            RegisterStdLibFunction("Trim", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("str", _typeManager.GetType("String")) });

            RegisterStdLibFunction("InStr", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("str", _typeManager.GetType("String")), ("search", _typeManager.GetType("String")) });

            RegisterStdLibFunction("Replace", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("str", _typeManager.GetType("String")), ("find", _typeManager.GetType("String")), ("replaceWith", _typeManager.GetType("String")) });

            // Math Functions
            RegisterStdLibFunction("Abs", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("value", _typeManager.GetType("Double")) });

            RegisterStdLibFunction("Sqrt", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("value", _typeManager.GetType("Double")) });

            RegisterStdLibFunction("Pow", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("baseVal", _typeManager.GetType("Double")), ("exponent", _typeManager.GetType("Double")) });

            RegisterStdLibFunction("Sin", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("value", _typeManager.GetType("Double")) });

            RegisterStdLibFunction("Cos", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("value", _typeManager.GetType("Double")) });

            RegisterStdLibFunction("Tan", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("value", _typeManager.GetType("Double")) });

            RegisterStdLibFunction("Log", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("value", _typeManager.GetType("Double")) });

            RegisterStdLibFunction("Exp", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("value", _typeManager.GetType("Double")) });

            RegisterStdLibFunction("Floor", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("value", _typeManager.GetType("Double")) });

            RegisterStdLibFunction("Ceiling", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("value", _typeManager.GetType("Double")) });

            RegisterStdLibFunction("Round", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("value", _typeManager.GetType("Double")) });

            RegisterStdLibFunction("Min", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("a", _typeManager.GetType("Double")), ("b", _typeManager.GetType("Double")) });

            RegisterStdLibFunction("Max", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("a", _typeManager.GetType("Double")), ("b", _typeManager.GetType("Double")) });

            // Random Functions
            RegisterStdLibFunction("Rnd", SymbolKind.Function, _typeManager.GetType("Double"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("Randomize", SymbolKind.Subroutine, _typeManager.VoidType,
                Array.Empty<(string, TypeInfo)>());

            // Conversion Functions
            RegisterStdLibFunction("CInt", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("value", _typeManager.GetType("Object")) });

            RegisterStdLibFunction("CLng", SymbolKind.Function, _typeManager.GetType("Long"),
                new[] { ("value", _typeManager.GetType("Object")) });

            RegisterStdLibFunction("CDbl", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("value", _typeManager.GetType("Object")) });

            RegisterStdLibFunction("CSng", SymbolKind.Function, _typeManager.GetType("Single"),
                new[] { ("value", _typeManager.GetType("Object")) });

            RegisterStdLibFunction("CStr", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("value", _typeManager.GetType("Object")) });

            // #181: the narrow integral conversions and the character intrinsics, typed as VB
            // types them. Unregistered, each call typed Object, so `CByte(x) * 2` and
            // `total + AscW(ch)` were refused ("requires numeric operands") on every backend.
            // The parameter is Object, as CInt's is: the argument keeps its own type in the IR,
            // which is what each backend's arm reads (a floating argument rounds half-to-even,
            // a Char needs no indexing). SByte is not a built-in of the type manager — a
            // declared SByte resolves through the .NET fallback as a Class-kind type of that
            // name — so CSByte gets the same.
            var sbyteType = _typeManager.GetType("SByte") ?? new TypeInfo("SByte", TypeKind.Class);
            foreach (var (name, target) in new[]
            {
                ("CByte", _typeManager.GetType("Byte")),
                ("CShort", _typeManager.GetType("Short")),
                ("CSByte", sbyteType),
                ("CUShort", _typeManager.GetType("UShort")),
                ("CUInt", _typeManager.GetType("UInteger")),
                ("CULng", _typeManager.GetType("ULong")),
                ("Asc", _typeManager.GetType("Integer")),
                ("AscW", _typeManager.GetType("Integer")),
                ("Chr", _typeManager.GetType("Char")),
                ("ChrW", _typeManager.GetType("Char")),
            })
            {
                RegisterStdLibFunction(name, SymbolKind.Function, target,
                    new[] { ("value", _typeManager.GetType("Object")) });
            }

            // Date/time functions (P1 Task 5, spec §7): TYPING ONLY — the C#
            // emissions already exist (CSharpStdLibProvider); the C++ backend
            // emissions arrive with Task 12. Signatures mirror the repo's
            // StdLib/CSharpStdLib.cs function table VERBATIM (the repo table
            // wins over classic VB: DateDiff returns Integer here, not Long,
            // and DateAdd/DateDiff use the table's argument order).
            var dateTimeType = new TypeInfo("DateTime", TypeKind.Class);
            RegisterStdLibFunction("Now", SymbolKind.Function, dateTimeType,
                Array.Empty<(string, TypeInfo)>());
            RegisterStdLibFunction("Today", SymbolKind.Function, dateTimeType,
                Array.Empty<(string, TypeInfo)>());
            RegisterStdLibFunction("Year", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("date", dateTimeType) });
            RegisterStdLibFunction("Month", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("date", dateTimeType) });
            RegisterStdLibFunction("Day", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("date", dateTimeType) });
            RegisterStdLibFunction("Hour", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("date", dateTimeType) });
            RegisterStdLibFunction("Minute", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("date", dateTimeType) });
            RegisterStdLibFunction("Second", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("date", dateTimeType) });
            RegisterStdLibFunction("DateAdd", SymbolKind.Function, dateTimeType,
                new[] { ("date", dateTimeType), ("interval", _typeManager.GetType("String")), ("number", _typeManager.GetType("Integer")) });
            RegisterStdLibFunction("DateDiff", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("date1", dateTimeType), ("date2", dateTimeType), ("interval", _typeManager.GetType("String")) });
            RegisterStdLibFunction("FormatDate", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("date", dateTimeType), ("format", _typeManager.GetType("String")) });

            RegisterStdLibFunction("CBool", SymbolKind.Function, _typeManager.GetType("Boolean"),
                new[] { ("value", _typeManager.GetType("Object")) });

            // Array Functions
            RegisterStdLibFunction("UBound", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("array", _typeManager.GetType("Object")) });

            RegisterStdLibFunction("LBound", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("array", _typeManager.GetType("Object")) });

            // Additional Conversion Functions
            RegisterStdLibFunction("Str", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("value", _typeManager.GetType("Object")) });

            RegisterStdLibFunction("Val", SymbolKind.Function, _typeManager.GetType("Double"),
                new[] { ("str", _typeManager.GetType("String")) });

            // File I/O Functions
            RegisterStdLibFunction("FileOpen", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("filename", _typeManager.GetType("String")), ("mode", _typeManager.GetType("String")) });

            RegisterStdLibFunction("FileClose", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("handle", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("FileRead", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("handle", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("FileReadLine", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("handle", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("FileReadAll", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("handle", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("FileWrite", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("handle", _typeManager.GetType("Integer")), ("data", _typeManager.GetType("String")) });

            RegisterStdLibFunction("FileWriteLine", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("handle", _typeManager.GetType("Integer")), ("data", _typeManager.GetType("String")) });

            RegisterStdLibFunction("FileExists", SymbolKind.Function, _typeManager.GetType("Boolean"),
                new[] { ("filename", _typeManager.GetType("String")) });

            RegisterStdLibFunction("FileDelete", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("filename", _typeManager.GetType("String")) });

            RegisterStdLibFunction("FileCopy", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("source", _typeManager.GetType("String")), ("dest", _typeManager.GetType("String")) });

            RegisterStdLibFunction("FileEof", SymbolKind.Function, _typeManager.GetType("Boolean"),
                new[] { ("handle", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("FileSeek", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("handle", _typeManager.GetType("Integer")), ("position", _typeManager.GetType("Long")) });

            RegisterStdLibFunction("FileTell", SymbolKind.Function, _typeManager.GetType("Long"),
                new[] { ("handle", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("FileLen", SymbolKind.Function, _typeManager.GetType("Long"),
                new[] { ("filename", _typeManager.GetType("String")) });

            // Directory Functions
            RegisterStdLibFunction("DirExists", SymbolKind.Function, _typeManager.GetType("Boolean"),
                new[] { ("path", _typeManager.GetType("String")) });

            RegisterStdLibFunction("DirCreate", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("path", _typeManager.GetType("String")) });

            RegisterStdLibFunction("DirDelete", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("path", _typeManager.GetType("String")) });

            RegisterStdLibFunction("GetCurrentDir", SymbolKind.Function, _typeManager.GetType("String"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("SetCurrentDir", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("path", _typeManager.GetType("String")) });

            // Networking - TCP Client
            RegisterStdLibFunction("TcpConnect", SymbolKind.Function, _typeManager.GetType("Object"),
                new[] { ("host", _typeManager.GetType("String")), ("port", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("TcpSend", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("socket", _typeManager.GetType("Object")), ("data", _typeManager.GetType("String")) });

            RegisterStdLibFunction("TcpReceive", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("socket", _typeManager.GetType("Object")), ("bufferSize", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("TcpReceiveLine", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("socket", _typeManager.GetType("Object")) });

            RegisterStdLibFunction("TcpClose", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("socket", _typeManager.GetType("Object")) });

            RegisterStdLibFunction("TcpIsConnected", SymbolKind.Function, _typeManager.GetType("Boolean"),
                new[] { ("socket", _typeManager.GetType("Object")) });

            // Networking - TCP Server
            RegisterStdLibFunction("TcpListen", SymbolKind.Function, _typeManager.GetType("Object"),
                new[] { ("port", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("TcpAccept", SymbolKind.Function, _typeManager.GetType("Object"),
                new[] { ("listener", _typeManager.GetType("Object")) });

            RegisterStdLibFunction("TcpStopListener", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("listener", _typeManager.GetType("Object")) });

            // Networking - UDP
            RegisterStdLibFunction("UdpCreate", SymbolKind.Function, _typeManager.GetType("Object"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("UdpBind", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("socket", _typeManager.GetType("Object")), ("port", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("UdpSend", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("socket", _typeManager.GetType("Object")), ("host", _typeManager.GetType("String")), ("port", _typeManager.GetType("Integer")), ("data", _typeManager.GetType("String")) });

            RegisterStdLibFunction("UdpReceive", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("socket", _typeManager.GetType("Object")) });

            RegisterStdLibFunction("UdpClose", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("socket", _typeManager.GetType("Object")) });

            // Networking - HTTP
            RegisterStdLibFunction("HttpGet", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("url", _typeManager.GetType("String")) });

            RegisterStdLibFunction("HttpPost", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("url", _typeManager.GetType("String")), ("data", _typeManager.GetType("String")), ("contentType", _typeManager.GetType("String")) });

            RegisterStdLibFunction("HttpDownload", SymbolKind.Function, _typeManager.GetType("Boolean"),
                new[] { ("url", _typeManager.GetType("String")), ("filePath", _typeManager.GetType("String")) });

            // JSON Functions
            RegisterStdLibFunction("JsonParse", SymbolKind.Function, _typeManager.GetType("Object"),
                new[] { ("jsonString", _typeManager.GetType("String")) });

            RegisterStdLibFunction("JsonStringify", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("obj", _typeManager.GetType("Object")) });

            RegisterStdLibFunction("JsonGet", SymbolKind.Function, _typeManager.GetType("Object"),
                new[] { ("json", _typeManager.GetType("Object")), ("path", _typeManager.GetType("String")) });

            RegisterStdLibFunction("JsonSet", SymbolKind.Function, _typeManager.GetType("Object"),
                new[] { ("json", _typeManager.GetType("Object")), ("path", _typeManager.GetType("String")), ("value", _typeManager.GetType("Object")) });

            RegisterStdLibFunction("JsonIsValid", SymbolKind.Function, _typeManager.GetType("Boolean"),
                new[] { ("jsonString", _typeManager.GetType("String")) });

            // Regex Functions
            RegisterStdLibFunction("RegexMatch", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("input", _typeManager.GetType("String")), ("pattern", _typeManager.GetType("String")) });

            RegisterStdLibFunction("RegexMatches", SymbolKind.Function, _typeManager.GetType("Object"),
                new[] { ("input", _typeManager.GetType("String")), ("pattern", _typeManager.GetType("String")) });

            RegisterStdLibFunction("RegexReplace", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("input", _typeManager.GetType("String")), ("pattern", _typeManager.GetType("String")), ("replacement", _typeManager.GetType("String")) });

            RegisterStdLibFunction("RegexSplit", SymbolKind.Function, _typeManager.GetType("Object"),
                new[] { ("input", _typeManager.GetType("String")), ("pattern", _typeManager.GetType("String")) });

            RegisterStdLibFunction("IsMatch", SymbolKind.Function, _typeManager.GetType("Boolean"),
                new[] { ("input", _typeManager.GetType("String")), ("pattern", _typeManager.GetType("String")) });

            // Environment Functions
            RegisterStdLibFunction("GetEnv", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("name", _typeManager.GetType("String")) });

            RegisterStdLibFunction("SetEnv", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("name", _typeManager.GetType("String")), ("value", _typeManager.GetType("String")) });

            RegisterStdLibFunction("GetArgs", SymbolKind.Function, _typeManager.GetType("Object"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("GetExePath", SymbolKind.Function, _typeManager.GetType("String"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("GetMachineName", SymbolKind.Function, _typeManager.GetType("String"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("GetUserName", SymbolKind.Function, _typeManager.GetType("String"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("GetOSVersion", SymbolKind.Function, _typeManager.GetType("String"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("GetTempPath", SymbolKind.Function, _typeManager.GetType("String"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("Exit", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("code", _typeManager.GetType("Integer")) });

            // Console Functions
            RegisterStdLibFunction("Cls", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("ClearScreen", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("SetForeColor", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("color", _typeManager.GetType("String")) });

            RegisterStdLibFunction("SetBackColor", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("color", _typeManager.GetType("String")) });

            RegisterStdLibFunction("ResetColor", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("SetCursorPos", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("x", _typeManager.GetType("Integer")), ("y", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("GetCursorX", SymbolKind.Function, _typeManager.GetType("Integer"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("GetCursorY", SymbolKind.Function, _typeManager.GetType("Integer"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("Beep", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("ReadKey", SymbolKind.Function, _typeManager.GetType("String"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("KeyAvailable", SymbolKind.Function, _typeManager.GetType("Boolean"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("SetTitle", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("title", _typeManager.GetType("String")) });

            RegisterStdLibFunction("GetWindowWidth", SymbolKind.Function, _typeManager.GetType("Integer"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("GetWindowHeight", SymbolKind.Function, _typeManager.GetType("Integer"),
                Array.Empty<(string, TypeInfo)>());

            // Process Functions
            RegisterStdLibFunction("Shell", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("command", _typeManager.GetType("String")) });

            RegisterStdLibFunction("ShellAsync", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("command", _typeManager.GetType("String")) });

            RegisterStdLibFunction("Run", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("exePath", _typeManager.GetType("String")), ("arguments", _typeManager.GetType("String")) });

            RegisterStdLibFunction("RunHidden", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("exePath", _typeManager.GetType("String")), ("arguments", _typeManager.GetType("String")) });

            RegisterStdLibFunction("KillProcess", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("processId", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("GetProcessId", SymbolKind.Function, _typeManager.GetType("Integer"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("GetProcesses", SymbolKind.Function, _typeManager.GetType("Object"),
                Array.Empty<(string, TypeInfo)>());

            RegisterStdLibFunction("Sleep", SymbolKind.Subroutine, _typeManager.GetType("Void"),
                new[] { ("milliseconds", _typeManager.GetType("Integer")) });

            // Crypto Functions
            RegisterStdLibFunction("MD5", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("data", _typeManager.GetType("String")) });

            RegisterStdLibFunction("SHA1", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("data", _typeManager.GetType("String")) });

            RegisterStdLibFunction("SHA256", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("data", _typeManager.GetType("String")) });

            RegisterStdLibFunction("Base64Encode", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("data", _typeManager.GetType("String")) });

            RegisterStdLibFunction("Base64Decode", SymbolKind.Function, _typeManager.GetType("String"),
                new[] { ("data", _typeManager.GetType("String")) });

            RegisterStdLibFunction("RandomBytes", SymbolKind.Function, _typeManager.GetType("Object"),
                new[] { ("count", _typeManager.GetType("Integer")) });

            RegisterStdLibFunction("NewGuid", SymbolKind.Function, _typeManager.GetType("String"),
                Array.Empty<(string, TypeInfo)>());

            // ==================== GAME FRAMEWORK FUNCTIONS ====================
            // Core
            RegisterStdLibFunction("GameInit", SymbolKind.Subroutine, _typeManager.VoidType,
                new[] { ("width", _typeManager.GetType("Integer")), ("height", _typeManager.GetType("Integer")), ("title", _typeManager.GetType("String")) });
            RegisterStdLibFunction("GameShutdown", SymbolKind.Subroutine, _typeManager.VoidType,
                Array.Empty<(string, TypeInfo)>());
            RegisterStdLibFunction("GameBeginFrame", SymbolKind.Subroutine, _typeManager.VoidType,
                Array.Empty<(string, TypeInfo)>());
            RegisterStdLibFunction("GameEndFrame", SymbolKind.Subroutine, _typeManager.VoidType,
                Array.Empty<(string, TypeInfo)>());
            RegisterStdLibFunction("GameShouldClose", SymbolKind.Function, _typeManager.GetType("Boolean"),
                Array.Empty<(string, TypeInfo)>());
            RegisterStdLibFunction("GameGetDeltaTime", SymbolKind.Function, _typeManager.GetType("Single"),
                Array.Empty<(string, TypeInfo)>());
            RegisterStdLibFunction("GameGetFPS", SymbolKind.Function, _typeManager.GetType("Integer"),
                Array.Empty<(string, TypeInfo)>());

            // Input
            RegisterStdLibFunction("IsKeyPressed", SymbolKind.Function, _typeManager.GetType("Boolean"),
                new[] { ("key", _typeManager.GetType("Integer")) });
            RegisterStdLibFunction("IsKeyDown", SymbolKind.Function, _typeManager.GetType("Boolean"),
                new[] { ("key", _typeManager.GetType("Integer")) });
            RegisterStdLibFunction("IsKeyReleased", SymbolKind.Function, _typeManager.GetType("Boolean"),
                new[] { ("key", _typeManager.GetType("Integer")) });
            RegisterStdLibFunction("IsMouseButtonPressed", SymbolKind.Function, _typeManager.GetType("Boolean"),
                new[] { ("button", _typeManager.GetType("Integer")) });
            RegisterStdLibFunction("IsMouseButtonDown", SymbolKind.Function, _typeManager.GetType("Boolean"),
                new[] { ("button", _typeManager.GetType("Integer")) });
            RegisterStdLibFunction("GetMouseX", SymbolKind.Function, _typeManager.GetType("Integer"),
                Array.Empty<(string, TypeInfo)>());
            RegisterStdLibFunction("GetMouseY", SymbolKind.Function, _typeManager.GetType("Integer"),
                Array.Empty<(string, TypeInfo)>());

            // Drawing
            RegisterStdLibFunction("ClearBackground", SymbolKind.Subroutine, _typeManager.VoidType,
                new[] { ("r", _typeManager.GetType("Integer")), ("g", _typeManager.GetType("Integer")), ("b", _typeManager.GetType("Integer")) });
            // ⛔ MIRRORED PAIR — this block and BasicLang/StdLib/FrameworkStdLib.cs declare the SAME contract twice.
            // Change both in the same commit or the checker and the stdlib disagree. Positions are Integer because
            // framework.h says int; only an engine `float` may be Single (DrawCircle's radius, DrawTextureEx's
            // Vector2/rotation/scale). Transcribing these as Single is what made every game template fail to build
            // on the C# backend with CS1503 "cannot convert from 'float' to 'int'".
            RegisterStdLibFunction("DrawRectangle", SymbolKind.Subroutine, _typeManager.VoidType,
                new[] { ("x", _typeManager.GetType("Integer")), ("y", _typeManager.GetType("Integer")), ("w", _typeManager.GetType("Integer")), ("h", _typeManager.GetType("Integer")),
                        ("r", _typeManager.GetType("Integer")), ("g", _typeManager.GetType("Integer")), ("b", _typeManager.GetType("Integer")), ("a", _typeManager.GetType("Integer")) });
            RegisterStdLibFunction("DrawCircle", SymbolKind.Subroutine, _typeManager.VoidType,
                new[] { ("x", _typeManager.GetType("Integer")), ("y", _typeManager.GetType("Integer")), ("radius", _typeManager.GetType("Single")),
                        ("r", _typeManager.GetType("Integer")), ("g", _typeManager.GetType("Integer")), ("b", _typeManager.GetType("Integer")), ("a", _typeManager.GetType("Integer")) });
            RegisterStdLibFunction("DrawLine", SymbolKind.Subroutine, _typeManager.VoidType,
                new[] { ("x1", _typeManager.GetType("Integer")), ("y1", _typeManager.GetType("Integer")), ("x2", _typeManager.GetType("Integer")), ("y2", _typeManager.GetType("Integer")),
                        ("r", _typeManager.GetType("Integer")), ("g", _typeManager.GetType("Integer")), ("b", _typeManager.GetType("Integer")), ("a", _typeManager.GetType("Integer")) });
            RegisterStdLibFunction("DrawText", SymbolKind.Subroutine, _typeManager.VoidType,
                new[] { ("text", _typeManager.GetType("String")), ("x", _typeManager.GetType("Integer")), ("y", _typeManager.GetType("Integer")), ("fontSize", _typeManager.GetType("Integer")),
                        ("r", _typeManager.GetType("Integer")), ("g", _typeManager.GetType("Integer")), ("b", _typeManager.GetType("Integer")), ("a", _typeManager.GetType("Integer")) });
            // #123 (Samples/SpaceShooter): FrameworkStdLib's DrawTriangle row had no mirror here, so a call
            // was accepted with NO signature — Single positions reached C# uncoerced (CS1503) and C++ stored
            // the Sub's "result" in a temp ("assigning to 'void *' from incompatible type 'void'").
            RegisterStdLibFunction("DrawTriangle", SymbolKind.Subroutine, _typeManager.VoidType,
                new[] { ("x1", _typeManager.GetType("Integer")), ("y1", _typeManager.GetType("Integer")), ("x2", _typeManager.GetType("Integer")), ("y2", _typeManager.GetType("Integer")),
                        ("x3", _typeManager.GetType("Integer")), ("y3", _typeManager.GetType("Integer")),
                        ("r", _typeManager.GetType("Integer")), ("g", _typeManager.GetType("Integer")), ("b", _typeManager.GetType("Integer")), ("a", _typeManager.GetType("Integer")) });

            // Textures
            RegisterStdLibFunction("LoadTexture", SymbolKind.Function, _typeManager.GetType("Integer"),
                new[] { ("path", _typeManager.GetType("String")) });
            RegisterStdLibFunction("UnloadTexture", SymbolKind.Subroutine, _typeManager.VoidType,
                new[] { ("handle", _typeManager.GetType("Integer")) });
            RegisterStdLibFunction("DrawTexture", SymbolKind.Subroutine, _typeManager.VoidType,
                new[] { ("handle", _typeManager.GetType("Integer")), ("x", _typeManager.GetType("Integer")), ("y", _typeManager.GetType("Integer")),
                        ("r", _typeManager.GetType("Integer")), ("g", _typeManager.GetType("Integer")), ("b", _typeManager.GetType("Integer")), ("a", _typeManager.GetType("Integer")) });
        }

        /// <summary>
        /// A numeric literal may initialize any numeric type, including a
        /// narrowing one (Dim x As Single = 5.0), matching VB constant
        /// conversion. Only literals (optionally with a unary +/-) qualify.
        /// </summary>
        private static bool IsNumericLiteralAssignable(ExpressionNode initializer, TypeInfo target, TypeInfo source)
        {
            if (target == null || source == null || !target.IsNumeric() || !source.IsNumeric())
                return false;

            // A floating-point literal reaching this check against a Decimal
            // target was NOT retyped by the Decimal-context rule
            // (TryRetypeLiteralToDecimal runs first and pre-empts this path):
            // it has no source text to convert exactly, so keep rejecting it
            // rather than smuggle it into a Decimal through double space
            // (spec 6.1). Integral literals widen fine.
            if (target.Name == "Decimal" && source.IsFloatingPoint())
                return false;

            var expr = initializer;
            if (expr is UnaryExpressionNode u && (u.Operator == "-" || u.Operator == "+"))
                expr = u.Operand;

            return expr is LiteralExpressionNode lit
                && lit.Value is int or long or float or double or decimal or short or byte;
        }

        /// <summary>
        /// VB's <b>BC30439</b>, "Constant expression not representable in type 'X'": a value the
        /// compiler can compute now, stored somewhere it does not fit.
        ///
        /// <para>⛔ Measured before this existed, for <c>Dim b As Byte = 300</c> at LOCAL scope —
        /// four backends, THREE answers, one of them not a program at all:
        /// <b>C#</b> CS0031 ("Constant value '300' cannot be converted to a 'byte'"), so the
        /// emitted source DOES NOT BUILD; <b>JavaScript</b> printed <b>300</b>, because a JS number
        /// has no width to overflow; <b>C++</b> printed <b>44</b>, narrowing implicitly at the
        /// declaration; <b>MSIL</b> also 44, from <c>ldc.i4 300</c> into a <c>uint8</c> slot. The
        /// same split appears at every other store site — <c>b = 300</c>, <c>a(0) = 300</c>,
        /// <c>x.F = 300</c>, <c>Return 300</c> and <c>Take(300)</c> — where C# adds CS0221 and
        /// CS1503 to the tally.</para>
        ///
        /// <para>⚠ MODULE scope was the one place the backends agreed, on the WRAP (44), because
        /// <c>IRBuilder.NarrowModuleScopeConstant</c> folds it there. That agreement is what the
        /// old note in <c>docs/HANDOFF.md</c> generalized from, and it was wrong about locals: it
        /// recorded the wrap as measured "on both" scopes. Agreeing on a wrap was never the goal —
        /// real VB rejects all of these — so the fix is here, in the front end, ahead of every
        /// backend and both scopes at once.</para>
        ///
        /// <para>⚠ The check runs AFTER half-to-even rounding, because that is what the narrowing
        /// itself now does (<c>IRBuilder.TryConvertConstant</c>): <c>Dim b As Byte = 255.4</c> is
        /// 255 and legal, <c>= 255.6</c> rounds to 256 and is not.</para>
        ///
        /// <para>⚠ Reports only what it can FOLD. A value that does not fold is not diagnosed
        /// here — <c>Dim b As Byte = someInteger</c> is a run-time conversion, not a constant
        /// expression, and VB does not report BC30439 for it either.</para>
        /// </summary>
        private void CheckConstantFitsNumericTarget(
            ExpressionNode value, TypeInfo target, string context, int line, int column)
        {
            if (value == null || target?.Name == null) return;
            if (!TryFoldConstantDouble(value, out var folded) || double.IsNaN(folded)) return;

            // ⚠ Single is a RANGE check, not a precision one. `Dim s As Single = 0.1` loses bits
            // and is perfectly legal VB; `= 1.0E+40` has no Single to round to at all. Measured
            // without this arm: JavaScript printed `Infinity` and the C++ backend emitted
            // `s = Infinityf;`, which does not compile.
            if (string.Equals(target.Name, "Single", StringComparison.Ordinal))
            {
                if (!double.IsInfinity(folded) && float.IsInfinity((float)folded))
                {
                    Error($"Constant expression not representable in type 'Single': {context} is "
                        + $"{FormatConstant(folded)}, but 'Single' holds magnitudes up to "
                        + $"{float.MaxValue.ToString("R", CultureInfo.InvariantCulture)}.",
                        line, column);
                }
                return;
            }

            if (!TryGetIntegralRange(target.Name, out var min, out var max)) return;

            var rounded = double.IsInfinity(folded)
                ? folded
                : Math.Round(folded, MidpointRounding.ToEven);
            if (rounded >= min && rounded <= max) return;

            Error($"Constant expression not representable in type '{target.Name}': {context} is "
                + $"{FormatConstant(folded)}, but '{target.Name}' holds {FormatConstant(min)} "
                + $"through {FormatConstant(max)}.", line, column);
        }

        /// <summary>
        /// The inclusive range of each integral type, in <c>double</c> space so one comparison
        /// serves every width.
        ///
        /// <para>⚠ <c>Long</c> and <c>ULong</c> are DELIBERATELY imprecise at the boundary:
        /// <c>(double)long.MaxValue</c> rounds UP to 2^63, so a constant of exactly 2^63 is
        /// accepted although it does not fit. That is a missed diagnostic, not a false one, which
        /// is the direction to err in — and the shape is unreachable anyway, since a literal that
        /// large does not lex as an integer.</para>
        ///
        /// <para>⚠ <c>UByte</c> is listed beside <c>Byte</c> because <c>TypeInfo.IsNumeric</c>
        /// names both; the language's <c>Byte</c> is already the unsigned one.</para>
        /// </summary>
        private static bool TryGetIntegralRange(string typeName, out double min, out double max)
        {
            switch (typeName)
            {
                case "Byte":
                case "UByte": min = byte.MinValue; max = byte.MaxValue; return true;
                case "SByte": min = sbyte.MinValue; max = sbyte.MaxValue; return true;
                case "Short": min = short.MinValue; max = short.MaxValue; return true;
                case "UShort": min = ushort.MinValue; max = ushort.MaxValue; return true;
                case "Integer": min = int.MinValue; max = int.MaxValue; return true;
                case "UInteger": min = uint.MinValue; max = uint.MaxValue; return true;
                case "Long": min = long.MinValue; max = long.MaxValue; return true;
                case "ULong": min = ulong.MinValue; max = ulong.MaxValue; return true;
                default: min = 0; max = 0; return false;
            }
        }

        /// <summary>
        /// Folds an expression to a compile-time <c>double</c>, or returns false when it does not
        /// fold.
        ///
        /// <para>⚠ The sibling of <see cref="TryFoldConstantInt"/>, and NOT a replacement for it:
        /// that one answers "how many elements does this array have" and must refuse anything it
        /// cannot size a declaration with, so it rejects floating values and any integer outside
        /// <c>int</c>. This one exists to answer "does this value FIT", which those are exactly
        /// the cases of — <c>3000000000</c> and <c>255.6</c> both have to survive folding to be
        /// reported.</para>
        ///
        /// <para>⛔ Only <c>+ - * /</c>, though <c>TryFoldConstantInt</c> also folds
        /// <c>\ Mod &lt;&lt; &gt;&gt;</c>. Those four are exact in double space below 2^53 and
        /// evaluate the same way the IR's folders do; the integral-only operators would have to
        /// re-derive an integral width here to agree, and a fold that DISAGREES with the IR
        /// produces a false error — the one outcome worse than the silent wrap this replaces.
        /// Declining to fold them only costs a diagnostic.</para>
        ///
        /// <para>⚠ Every leaf must be a numeric literal or a folded <c>Const</c>, so a
        /// user-defined operator, a string concatenation with <c>+</c>, or a variable reference
        /// stops the fold rather than being guessed at.</para>
        /// </summary>
        private bool TryFoldConstantDouble(ExpressionNode expr, out double value)
        {
            value = 0;
            switch (expr)
            {
                case LiteralExpressionNode literal:
                    return TryConvertConstantToDouble(literal.Value, out value);

                case IdentifierExpressionNode identifier:
                {
                    var symbol = _currentScope?.Resolve(identifier.Name);
                    if (symbol == null || !symbol.IsConstant || symbol.ConstantValue == null)
                        return false;
                    return TryConvertConstantToDouble(symbol.ConstantValue, out value);
                }

                case UnaryExpressionNode unary when unary.Operator is "-" or "+":
                {
                    if (!TryFoldConstantDouble(unary.Operand, out var operand)) return false;
                    value = unary.Operator == "-" ? -operand : operand;
                    return true;
                }

                case BinaryExpressionNode binary:
                {
                    if (!TryFoldConstantDouble(binary.Left, out var left)) return false;
                    if (!TryFoldConstantDouble(binary.Right, out var right)) return false;
                    switch (binary.Operator)
                    {
                        case "+": value = left + right; return true;
                        case "-": value = left - right; return true;
                        case "*": value = left * right; return true;
                        // ⚠ Division by a constant zero does NOT fold: VB's `/` is floating, so
                        // the answer is an infinity, and reporting "not representable" for a
                        // program whose real defect is the division would point at the wrong
                        // thing.
                        case "/": if (right == 0) return false; value = left / right; return true;
                        default: return false;
                    }
                }

                default:
                    return false;
            }
        }

        /// <summary>
        /// Every numeric CLR constant as a <c>double</c>. Unlike
        /// <see cref="TryConvertConstantToInt"/> nothing is refused for being too large or
        /// fractional — those are the values this check exists to report.
        /// </summary>
        private static bool TryConvertConstantToDouble(object constant, out double value)
        {
            value = 0;
            switch (constant)
            {
                case int i: value = i; return true;
                case long l: value = l; return true;
                case short s: value = s; return true;
                case byte b: value = b; return true;
                case sbyte sb: value = sb; return true;
                case ushort us: value = us; return true;
                case uint u: value = u; return true;
                case ulong ul: value = ul; return true;
                case float f: value = f; return true;
                case double d: value = d; return true;
                case decimal m: value = (double)m; return true;
                default: return false;
            }
        }

        /// <summary>
        /// A number for a diagnostic: whole values print without a decimal point, so the message
        /// says "300" and "255" rather than "300" and "255.0" — and a fractional one keeps enough
        /// digits to round-trip, so <c>255.6</c> is not reported as <c>256</c>.
        /// </summary>
        private static string FormatConstant(double value)
        {
            if (!double.IsInfinity(value) && !double.IsNaN(value)
                && value == Math.Floor(value) && Math.Abs(value) < 1e18)
            {
                return ((long)value).ToString(CultureInfo.InvariantCulture);
            }
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Spec 6.1 "Decimal literals": in a Decimal context a numeric LITERAL
        /// converts at compile time from its SOURCE TEXT — never through the
        /// double value — so 'Dim d As Decimal = 1.50' keeps its scale and
        /// 'd * 1.08' is exact. This helper detects the literal shape
        /// (optionally under unary +/-), verifies the exact conversion is
        /// possible via <see cref="TryConvertDecimalLiteral"/>, and RETYPES the
        /// literal node (and its unary wrapper) to Decimal so the IRBuilder
        /// emits a System.Decimal constant. Callers invoke it AFTER visiting
        /// the expression (Visit(LiteralExpressionNode) would overwrite the
        /// retype) and re-read the node type on success. Returns false when
        /// 'expr' is not a convertible literal — callers then fall through to
        /// the normal (rejecting) type checks.
        /// </summary>
        private bool TryRetypeLiteralToDecimal(ExpressionNode expr, TypeInfo contextType)
        {
            if (expr == null || contextType == null || contextType.Name != "Decimal")
                return false;

            var inner = expr;
            if (inner is UnaryExpressionNode unary && (unary.Operator == "-" || unary.Operator == "+"))
                inner = unary.Operand;

            if (inner is not LiteralExpressionNode literal)
                return false;
            if (literal.LiteralType is not (TokenType.IntegerLiteral or TokenType.LongLiteral
                or TokenType.SingleLiteral or TokenType.DoubleLiteral))
                return false;
            if (!TryConvertDecimalLiteral(literal, out _))
                return false;

            SetNodeType(literal, contextType);
            if (!ReferenceEquals(inner, expr))
                SetNodeType(expr, contextType);
            return true;
        }

        /// <summary>
        /// The single source of truth for converting a numeric literal to
        /// System.Decimal (spec 6.1): parse the SOURCE TEXT with
        /// InvariantCulture (stripping a trailing F/f/L/l type suffix;
        /// NumberStyles.Float admits exponent forms like 1.5E2). The greedy
        /// TrimEnd assumes at most one lexer suffix — true for every real
        /// lexeme; a synthesized "1FL" would parse as 1. Integral
        /// literals whose lexeme is not decimal-parseable (hex '&amp;HFF')
        /// convert exactly from the boxed value instead — integers are exact in
        /// decimal. A floating literal with no usable text does NOT convert
        /// (that would round-trip through double and violate text
        /// faithfulness). Used by the analyzer to decide retyping and by the
        /// IRBuilder to build the IR constant, so the two can never drift.
        /// </summary>
        public static bool TryConvertDecimalLiteral(LiteralExpressionNode literal, out decimal value)
        {
            value = 0m;
            if (literal == null)
                return false;

            if (literal.Text is string text)
            {
                var trimmed = text.TrimEnd('F', 'f', 'L', 'l', 'D', 'd');
                if (decimal.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                    return true;
            }

            // Integral (or already-decimal) fallback: exact by construction.
            switch (literal.Value)
            {
                case int i: value = i; return true;
                case long l: value = l; return true;
                case short s: value = s; return true;
                case byte b: value = b; return true;
                case sbyte sb: value = sb; return true;
                case double dbl: value = (decimal)dbl; return true;
                case float fl: value = (decimal)fl; return true;
                case decimal d: value = d; return true;
            }

            return false;
        }

        /// <summary>
        /// True when one operand is Decimal and the other is Single/Double —
        /// the pair with no implicit conversion in either direction (spec 6.1).
        /// Used by the ordering, EQUALITY, and compound-assignment gates; the
        /// arithmetic gate reaches the same error via GetCommonType's null
        /// sentinel.
        /// </summary>
        private static bool IsDecimalFloatingMix(TypeInfo left, TypeInfo right)
        {
            return (left.Name == "Decimal" && right.IsFloatingPoint())
                || (right.Name == "Decimal" && left.IsFloatingPoint());
        }

        private void RegisterStdLibFunction(string name, SymbolKind kind, TypeInfo returnType, (string name, TypeInfo type)[] parameters)
        {
            var symbol = new Symbol(name, kind, returnType, 0, 0)
            {
                ReturnType = returnType,
                IsDefined = true
            };

            foreach (var param in parameters)
            {
                symbol.Parameters.Add(new Symbol(param.name, SymbolKind.Parameter, param.type, 0, 0));
            }

            GlobalScope.Define(symbol);
        }

        private void Error(string message, int line, int column)
        {
            // Add context to error message if available
            var contextualMessage = _errorContext.FormatErrorWithContext(message);
            _errors.Add(new SemanticError(contextualMessage, line, column));
        }

        private void ErrorWithPoisoning(string message, int line, int column, string symbolName)
        {
            // Record the error and poison the symbol to prevent cascade errors
            Error(message, line, column);
            if (!string.IsNullOrEmpty(symbolName))
            {
                _errorContext.PoisonSymbol(symbolName);
            }
        }

        private bool IsSymbolPoisoned(string symbolName)
        {
            return _errorContext.IsSymbolPoisoned(symbolName);
        }

        private void Warning(string message, int line, int column)
        {
            _errors.Add(new SemanticError(message, line, column, ErrorSeverity.Warning));
        }

        /// <summary>
        /// Get grouped errors for better error reporting
        /// </summary>
        public List<ErrorGroup> GetGroupedErrors()
        {
            return ErrorGrouper.GroupErrors(_errors);
        }

        /// <summary>
        /// Collect all available symbol names from current scope and parent scopes
        /// </summary>
        private IEnumerable<string> GetAvailableSymbolNames()
        {
            var symbols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Collect from current scope and all parent scopes
            var scope = _currentScope;
            while (scope != null)
            {
                foreach (var name in scope.Symbols.Keys)
                {
                    symbols.Add(name);
                }
                scope = scope.Parent;
            }

            // Also include common .NET types
            foreach (var netType in CommonNetTypes)
            {
                symbols.Add(netType);
            }

            return symbols;
        }

        /// <summary>
        /// Find the most similar identifier using Levenshtein distance
        /// </summary>
        private string GetSimilarIdentifierSuggestion(string target, IEnumerable<string> candidates)
        {
            string bestMatch = null;
            double bestScore = double.MaxValue;

            foreach (var candidate in candidates)
            {
                var score = CalculateSimilarityScore(target.ToLower(), candidate.ToLower());
                if (score < bestScore && score <= 0.6) // Require at least 40% similarity
                {
                    bestScore = score;
                    bestMatch = candidate;
                }
            }

            return bestMatch;
        }

        /// <summary>
        /// Calculate a similarity score (lower is better, 0 = identical)
        /// Takes into account edit distance, length difference, and common prefix
        /// </summary>
        private double CalculateSimilarityScore(string target, string candidate)
        {
            // Don't suggest much longer/shorter words for short identifiers
            int lengthDiff = Math.Abs(target.Length - candidate.Length);
            if (target.Length <= 2 && lengthDiff > 1)
                return double.MaxValue; // Don't suggest "Exp" for "x"

            // Calculate Levenshtein distance
            int editDistance = LevenshteinDistance(target, candidate);
            int maxLen = Math.Max(target.Length, candidate.Length);

            // Normalize edit distance by length
            double normalizedDistance = (double)editDistance / maxLen;

            // Bonus for common prefix (good for typos at the end)
            int commonPrefix = 0;
            for (int i = 0; i < Math.Min(target.Length, candidate.Length); i++)
            {
                if (target[i] == candidate[i])
                    commonPrefix++;
                else
                    break;
            }
            double prefixBonus = (double)commonPrefix / maxLen * 0.3;

            // Bonus for same first character (common for typos)
            double firstCharBonus = (target.Length > 0 && candidate.Length > 0 && target[0] == candidate[0]) ? 0.1 : 0;

            return normalizedDistance - prefixBonus - firstCharBonus;
        }

        /// <summary>
        /// Calculate Levenshtein distance between two strings
        /// </summary>
        private static int LevenshteinDistance(string s, string t)
        {
            if (string.IsNullOrEmpty(s))
                return string.IsNullOrEmpty(t) ? 0 : t.Length;
            if (string.IsNullOrEmpty(t))
                return s.Length;

            int[,] d = new int[s.Length + 1, t.Length + 1];

            for (int i = 0; i <= s.Length; i++)
                d[i, 0] = i;
            for (int j = 0; j <= t.Length; j++)
                d[0, j] = j;

            for (int j = 1; j <= t.Length; j++)
            {
                for (int i = 1; i <= s.Length; i++)
                {
                    int cost = (s[i - 1] == t[j - 1]) ? 0 : 1;
                    d[i, j] = Math.Min(
                        Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1),
                        d[i - 1, j - 1] + cost);
                }
            }

            return d[s.Length, t.Length];
        }

        /// <summary>
        /// Get a hint for how to convert between types
        /// </summary>
        private string GetTypeConversionHint(TypeInfo fromType, TypeInfo toType)
        {
            if (fromType == null || toType == null) return null;

            // Numeric to String
            if (toType.Name == "String" && fromType.IsNumeric())
                return $"Use {fromType.Name}.ToString() or CStr()";

            // String to Numeric
            if (fromType.Name == "String")
            {
                if (toType.Name == "Integer") return "Use CInt() or Integer.Parse()";
                if (toType.Name == "Long") return "Use CLng() or Long.Parse()";
                if (toType.Name == "Double") return "Use CDbl() or Double.Parse()";
                if (toType.Name == "Single") return "Use CSng() or Single.Parse()";
            }

            // Narrowing numeric conversions
            if (fromType.IsNumeric() && toType.IsNumeric())
            {
                if (toType.Name == "Integer") return "Use CInt() for explicit conversion";
                if (toType.Name == "Short") return "Use CShort() for explicit conversion";
                if (toType.Name == "Byte") return "Use CByte() for explicit conversion";
                if (toType.Name == "Decimal") return "Use CType(value, Decimal) for explicit conversion";
            }

            // Object to specific type
            if (fromType.Name == "Object")
                return $"Use CType(value, {toType.Name}) or DirectCast()";

            return DelegateValueConversionHint(fromType, toType);
        }

        /// <summary><see cref="DelegateValueConversionHint"/> as a sentence to append to a
        /// refusal, or nothing.</summary>
        private static string WithDelegateValueHint(TypeInfo fromType, TypeInfo toType) =>
            DelegateValueConversionHint(fromType, toType) is { } hint ? $". {hint}" : "";

        /// <summary>
        /// #187's stated boundary: a delegate VALUE of one type never converts to a different
        /// delegate type — <c>Dim n As Notify = someAction</c> stays refused, as in C# (VB itself
        /// needs <c>AddressOf a.Invoke</c>, ADR-0010 D7). Only a lambda or <c>AddressOf</c> is
        /// target-typed. Said in the message when either side is a user <c>Delegate</c>; null
        /// otherwise, so no other refusal's wording moves.
        /// </summary>
        private static string DelegateValueConversionHint(TypeInfo fromType, TypeInfo toType)
        {
            if (fromType?.Kind != TypeKind.Delegate || toType?.Kind != TypeKind.Delegate) return null;
            if (!IsUserDelegate(fromType) && !IsUserDelegate(toType)) return null;

            return $"A delegate value does not convert to a different delegate type ('{FormatTypeForMessage(fromType)}' " +
                   $"to '{FormatTypeForMessage(toType)}'), as in C#. Assign a lambda or AddressOf instead — " +
                   "a lambda that calls the value works";
        }

        /// <summary>
        /// Format a function signature for error messages
        /// </summary>
        private string FormatFunctionSignature(Symbol functionSymbol)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(functionSymbol.Name);
            sb.Append("(");

            for (int i = 0; i < functionSymbol.Parameters.Count; i++)
            {
                if (i > 0) sb.Append(", ");

                var param = functionSymbol.Parameters[i];
                if (param.IsOptional) sb.Append("Optional ");
                if (param.IsParamArray) sb.Append("ParamArray ");

                sb.Append(param.Name);
                sb.Append(" As ");
                sb.Append(param.Type?.Name ?? "Object");
            }

            sb.Append(")");

            if (functionSymbol.Kind == SymbolKind.Function && functionSymbol.Type != null &&
                functionSymbol.Type.Name != "Void")
            {
                sb.Append(" As ");
                sb.Append(functionSymbol.Type.Name);
            }

            return sb.ToString();
        }

        /// <summary>
        /// Format a delegate type signature (e.g. Func(Of Integer, Integer)) for error messages
        /// </summary>
        private static string FormatDelegateSignature(TypeInfo delegateType)
        {
            // A user Delegate reads as it was declared: `Notify(msg As String)`,
            // `Transform(n As Integer) As Integer` (#187).
            if (delegateType.DelegateSignature is { } signature)
            {
                var parameters = signature.Parameters.Select(p => $"{p.Name} As {FormatTypeForMessage(p.Type)}");
                var text = $"{delegateType.Name}({string.Join(", ", parameters)})";
                var returnType = signature.ReturnType;
                if (returnType != null && returnType.Kind != TypeKind.Void &&
                    !returnType.Name.Equals("Void", StringComparison.OrdinalIgnoreCase))
                    text += $" As {FormatTypeForMessage(returnType)}";
                return text;
            }

            if (delegateType.GenericArguments.Count == 0)
                return delegateType.Name;

            return $"{delegateType.Name}(Of {string.Join(", ", delegateType.GenericArguments.Select(t => t.ToString()))})";
        }

        /// <summary>
        /// Get available members of a module for suggestions
        /// </summary>
        private IEnumerable<string> GetModuleMemberNames(string moduleName)
        {
            // Check ProjectSymbolTable
            if (_projectSymbols != null && _projectSymbols.HasModule(moduleName))
            {
                return _projectSymbols.GetModule(moduleName)?.GetAllPublicSymbols()?.Select(s => s.Name) ?? Enumerable.Empty<string>();
            }

            // Check ModuleRegistry
            if (_moduleRegistry != null)
            {
                var unit = FindModuleByName(moduleName);
                if (unit != null && unit.IsComplete)
                {
                    return unit.ExportedSymbols.Select(s => s.Name);
                }
            }

            return Enumerable.Empty<string>();
        }

        private Scope EnterScope(string name, ScopeKind kind)
        {
            var newScope = new Scope(name, kind, _currentScope);
            _currentScope = newScope;
            return newScope;
        }

        private void ExitScope()
        {
            if (_currentScope.Parent != null)
            {
                _currentScope = _currentScope.Parent;
            }
        }

        /// <summary>
        /// True when the current declaration sits inside a control-flow body (If/For/While/Try
        /// block or loop), as opposed to directly in the function body. A function/subroutine
        /// body is itself exactly ONE <see cref="ScopeKind.Block"/> scope directly under the
        /// enclosing Function/Subroutine scope; any additional Block/Loop scope in between means
        /// the declaration is control-flow-nested. Used to reject type-inferred opaque foreign
        /// captures whose `auto` declaration would be jumped over by a goto (MSVC C2362).
        /// </summary>
        private bool IsInsideControlFlowBlock()
        {
            int blockDepth = 0;
            for (var scope = _currentScope; scope != null; scope = scope.Parent)
            {
                if (scope.Kind == ScopeKind.Function || scope.Kind == ScopeKind.Subroutine)
                    break;
                if (scope.Kind == ScopeKind.Block || scope.Kind == ScopeKind.Loop)
                    blockDepth++;
            }
            return blockDepth > 1;
        }

        private TypeInfo ResolveTypeReference(TypeReference typeRef)
        {
            if (typeRef == null)
                return _typeManager.VoidType;

            // Handle tuple types: (Integer, String) or (x As Integer, y As String)
            if (typeRef.IsTuple)
            {
                var elementTypes = typeRef.TupleElementTypes
                    .Select(t => ResolveTypeReference(t))
                    .ToList();
                var typeNames = string.Join(", ", elementTypes.Select(t => t.Name));
                var tupleType = new TypeInfo($"({typeNames})", TypeKind.Tuple);
                tupleType.TupleElementTypes = elementTypes;
                tupleType.TupleElementNames = typeRef.TupleElementNames?.ToList() ?? new List<string>();
                if (typeRef.IsNullable)
                {
                    tupleType.IsNullable = true;
                }
                return tupleType;
            }

            // ::-qualified foreign C++ passthrough type (e.g. std::mutex,
            // std::deque(Of Integer), ::GlobalType). Handled here — ahead of the
            // pointer/array/generic/type-manager paths — so a foreign name never
            // degrades to Object via CreateGenericType/IsNetType. Generic arguments
            // are resolved recursively and carried on the TypeInfo so the C++
            // backend's MapType foreign branch emits std::deque<int32_t>.
            if (typeRef.Name != null && typeRef.Name.Contains("::"))
            {
                var foreignType = new TypeInfo(typeRef.Name, TypeKind.Foreign);
                if (typeRef.GenericArguments.Count > 0)
                {
                    foreignType.GenericArguments.AddRange(
                        typeRef.GenericArguments.Select(ResolveTypeReference));
                }
                foreignType.ForeignSuffix = typeRef.ForeignSuffix;
                if (typeRef.IsNullable)
                {
                    foreignType.IsNullable = true;
                }
                return foreignType;
            }

            // Handle pointer types
            if (typeRef.IsPointer)
            {
                var baseType = ResolveTypeReference(new TypeReference(typeRef.Name));
                return _typeManager.CreatePointerType(baseType);
            }

            // Handle array types
            if (typeRef.IsArray)
            {
                // A GENERIC element (`Dim arr[] As List(Of Integer)`) resolves through the generic
                // path below: resolving it by bare name dropped the type arguments, and the array
                // was emitted as `List[]` (CS0305) / `std::shared_ptr<List>` (C++) — an array of
                // an unnamed generic.
                var elementType = typeRef.GenericArguments.Count > 0
                    ? ResolveTypeReference(new TypeReference(typeRef.Name) { GenericArguments = typeRef.GenericArguments })
                    : ResolveTypeName(typeRef.Name);
                if (elementType == null)
                {
                    Error($"Unknown type '{typeRef.Name}'", 0, 0);
                    return _typeManager.ObjectType;
                }
                return _typeManager.CreateArrayType(
                    elementType, ResolveArrayDimensionSizes(typeRef, report: true));
            }

            // Handle generic types
            if (typeRef.GenericArguments.Count > 0)
            {
                var typeArgs = typeRef.GenericArguments
                    .Select(t => ResolveTypeReference(t))
                    .ToList();
                var genericType = BuildGenericType(typeRef.Name, typeArgs);

                // If BuildGenericType returns null (base type not registered),
                // create a synthetic generic type for .NET types like List, Dictionary, etc.
                if (genericType == null && IsNetType(typeRef.Name))
                {
                    genericType = WithNetWidening(new TypeInfo(typeRef.Name, TypeKind.Class));
                    genericType.GenericArguments.AddRange(typeArgs);
                    // P2a-1 §6.5: warning-only. Arity is known here, which is what lets an
                    // UNCLAIMED generic (Queue(Of T), SortedDictionary(Of K,V), …) be asked for
                    // as Queue`1 rather than answering NotFound and warning on a valid program.
                    // The user-type guard mirrors ResolveTypeName's fallback: a shadowed or
                    // sibling-declared generic user class must never be probed (factory-null
                    // first so un-armed paths skip the walk).
                    if (_netResolverFactory != null && !IsUserDefinedTypeName(typeRef.Name))
                        ProbeNetTypeReference(typeRef.Name, typeArgs.Count);
                }

                // Func(Of ...) / Action(Of ...) are delegate types - mark them so lambdas
                // can be assigned to them and so delegate invocation is recognized
                if (genericType != null && IsDelegateTypeName(typeRef.Name))
                {
                    genericType.Kind = TypeKind.Delegate;
                }

                return genericType ?? _typeManager.ObjectType;
            }

            // Regular type lookup (check scope for type parameters first, then type manager)
            var type = ResolveTypeName(typeRef.Name);
            if (type == null)
            {
                Error($"Unknown type '{typeRef.Name}'", 0, 0);
                return _typeManager.ObjectType;
            }

            // P2a-2 Task 4: the probe moved INTO ResolveTypeName's .NET synthetic fallback
            // branch. Probing here — after ANY channel resolved the name — would put a BL6016 on
            // every user-defined type once the native path judges bare names (§6.5's evidence-bar
            // replacement); the fallback branch is the one place "no user meaning exists" is known.

            // Handle fixed-length strings
            if (typeRef.IsFixedLengthString)
            {
                var fixedStringType = new TypeInfo($"String*{typeRef.FixedStringLength}", TypeKind.Primitive);
                fixedStringType.IsFixedLengthString = true;
                fixedStringType.FixedStringLength = typeRef.FixedStringLength;
                return fixedStringType;
            }

            // Handle nullable types
            if (typeRef.IsNullable)
            {
                var nullableType = new TypeInfo($"{type.Name}?", TypeKind.Nullable);
                nullableType.IsNullable = true;
                nullableType.UnderlyingType = type;
                return nullableType;
            }

            return type;
        }

        /// <summary>
        /// Array-size expressions already reported as non-constant, by reference identity.
        /// <see cref="ResolveTypeReference"/> can run over the same declaration more than once
        /// (signature pre-passes, re-analysis), and one bad declaration must produce one
        /// diagnostic, not one per visit.
        /// </summary>
        private readonly HashSet<ExpressionNode> _reportedNonConstantArraySizes =
            new HashSet<ExpressionNode>();

        /// <summary>
        /// Folds a declaration's dimension list into per-dimension element counts, one entry per
        /// dimension (0 = that dimension was declared empty, e.g. <c>Dim a() As Integer</c>).
        ///
        /// <para>THIS IS WHERE A SIZE BECOMES A NUMBER. Sizes reach here as expressions because
        /// the parser cannot evaluate them (<c>Const N As Integer = 5</c> is not known until
        /// constants are in scope), and a size that never becomes a number is the memory-safety
        /// bug this fixes: <c>TypeInfo.ArraySize</c> stayed 0, so both backends emitted an EMPTY
        /// array for a program that indexes it — <c>std::vector&lt;int32_t&gt; a = {}</c> then
        /// <c>a[0] = 1</c> (access violation under C++), <c>int[] a = default!</c> then
        /// <c>a[0] = 1</c> (NullReferenceException under C#). Both compiled clean.</para>
        ///
        /// <para>A size expression that will not fold is therefore REFUSED rather than dropped.
        /// A declaration's size is baked into its allocation; a size known only at run time
        /// belongs to <c>ReDim</c> (ArrayResizeExpressionNode), which the diagnostic points to.</para>
        /// </summary>
        /// <param name="report">
        /// False on the sibling-signature path, which must never accuse the current unit.
        /// </param>
        private List<int> ResolveArrayDimensionSizes(TypeReference typeRef, bool report)
        {
            var sizes = new List<int>();
            if (typeRef?.ArrayDimensions == null) return sizes;

            foreach (var dimension in typeRef.ArrayDimensions)
            {
                // An empty dimension is legitimately unsized: `Dim a() As Integer` declares an
                // array variable that something else (an assignment) supplies storage for.
                if (dimension == null)
                {
                    sizes.Add(0);
                    continue;
                }

                if (TryFoldConstantInt(dimension, out var size))
                {
                    if (size < 0)
                    {
                        if (report && _reportedNonConstantArraySizes.Add(dimension))
                            Error($"Array size cannot be negative (got {size})",
                                  dimension.Line, dimension.Column);
                        sizes.Add(0);
                    }
                    else
                    {
                        sizes.Add(size);
                    }
                    continue;
                }

                if (report && _reportedNonConstantArraySizes.Add(dimension))
                {
                    Error("Array size must be a compile-time constant (an integer literal, a "
                          + "Const, or arithmetic over them). For a size computed at run time, "
                          + "declare the array unsized (Dim a[] As Integer) and ReDim it: "
                          + "ReDim a[n].",
                          dimension.Line, dimension.Column);
                }
                sizes.Add(0);
            }

            return sizes;
        }

        /// <summary>
        /// Refuses using a MULTI-DIMENSIONAL array as a WHOLE VALUE, at the sites that consume one
        /// element-by-element or ask it for a single count. Returns true when it reported.
        ///
        /// <para>Rank &gt; 1 is supported for what a declaration means — declaring the storage and
        /// indexing an element with the full set of indices — and that is deliberately the whole
        /// surface. The two backends represent it differently on purpose (C++ nests one
        /// <c>std::vector</c> per rank and indexes <c>g[i][j]</c>; C# uses a rectangular
        /// <c>int[,]</c> indexed <c>g[i, j]</c>), which is invisible for declaration and indexing
        /// but NOT for whole-array operations: <c>g.Length</c> is the row count natively and the
        /// FLATTENED count on .NET, and <c>For Each</c> yields rows natively but elements on .NET.
        /// Those are silent wrong answers, so they are refused here — in the analyzer, once, so
        /// both backends refuse identically — rather than left to diverge per target.</para>
        /// </summary>
        private bool RefuseWholeMultiDimensionalArrayUse(TypeInfo type, string usage, int line, int column)
        {
            if (type?.Kind != TypeKind.Array || type.ArrayRank <= 1) return false;

            Error($"A {type.ArrayRank}-dimensional array cannot be used {usage}. Multi-dimensional "
                  + "arrays support declaration and indexing with all their indices "
                  + "(for example 'g(x, y)'); index it in nested loops instead.",
                  line, column);
            return true;
        }

        /// <summary>
        /// Folds an expression to a compile-time integer, or returns false when it does not fold.
        /// Deliberately small: integer literals, references to a <c>Const</c> that itself folded,
        /// unary +/-, and the integer arithmetic/shift operators over those. Anything else — a
        /// variable, a call, a floating-point value — is not constant and must not be guessed at,
        /// because the only consumer bakes the result into a storage declaration.
        /// </summary>
        private bool TryFoldConstantInt(ExpressionNode expr, out int value)
        {
            value = 0;
            switch (expr)
            {
                case LiteralExpressionNode literal:
                    return TryConvertConstantToInt(literal.Value, out value);

                case IdentifierExpressionNode identifier:
                {
                    var symbol = _currentScope?.Resolve(identifier.Name);
                    if (symbol == null || !symbol.IsConstant || symbol.ConstantValue == null)
                        return false;
                    return TryConvertConstantToInt(symbol.ConstantValue, out value);
                }

                case UnaryExpressionNode unary when unary.Operator is "-" or "+":
                {
                    if (!TryFoldConstantInt(unary.Operand, out var operand)) return false;
                    value = unary.Operator == "-" ? -operand : operand;
                    return true;
                }

                case BinaryExpressionNode binary:
                {
                    if (!TryFoldConstantInt(binary.Left, out var left)) return false;
                    if (!TryFoldConstantInt(binary.Right, out var right)) return false;
                    switch (binary.Operator)
                    {
                        case "+": value = left + right; return true;
                        case "-": value = left - right; return true;
                        case "*": value = left * right; return true;
                        // Both division spellings truncate here: the result is an element count,
                        // and `/` on two integer constants cannot yield a fractional size.
                        case "/":
                        case "\\": if (right == 0) return false; value = left / right; return true;
                        case "%":
                        case "Mod": if (right == 0) return false; value = left % right; return true;
                        case "<<":
                        case "Shl": value = left << right; return true;
                        case ">>":
                        case "Shr": value = left >> right; return true;
                        default: return false;
                    }
                }

                default:
                    return false;
            }
        }

        /// <summary>
        /// Narrows a folded constant to <see cref="int"/>. Integral types convert when they fit;
        /// floating-point and everything else do not convert at all, since an array size written
        /// as <c>2.5</c> is a mistake to report, not a value to round.
        /// </summary>
        private static bool TryConvertConstantToInt(object constant, out int value)
        {
            value = 0;
            switch (constant)
            {
                case int i: value = i; return true;
                case short s: value = s; return true;
                case byte b: value = b; return true;
                case sbyte sb: value = sb; return true;
                case ushort us: value = us; return true;
                case long l when l >= int.MinValue && l <= int.MaxValue: value = (int)l; return true;
                case uint u when u <= int.MaxValue: value = (int)u; return true;
                case ulong ul when ul <= int.MaxValue: value = (int)ul; return true;
                default: return false;
            }
        }

        /// <summary>
        /// Resolves a type name by checking the current scope for type parameters first,
        /// then falling back to the type manager, and finally checking for .NET types.
        /// </summary>
        private TypeInfo ResolveTypeName(string name)
        {
            // ::-qualified foreign C++ passthrough type (e.g. std::mutex, ::GlobalType).
            // These are opaque: the compiler never checks their members and the C++
            // backend emits them verbatim as value types (CppCodeGenerator.MapType's
            // foreign branch). Resolve BEFORE any scope/type-manager lookup so a stray
            // symbol named "std" can never shadow the foreign name.
            if (name != null && name.Contains("::"))
            {
                return new TypeInfo(name, TypeKind.Foreign);
            }

            // First, a type parameter or a class/struct/interface symbol in scope — including one
            // imported from a sibling project file, which carries the full type with its members.
            // Preferred over the permissive .NET fallback below, which would otherwise return a
            // bare member-less TypeInfo and make cross-file field access resolve to Object.
            var symbol = ResolveTypeSymbol(name);
            if (symbol != null)
            {
                return symbol.Type;
            }

            // Fall back to the type manager
            var type = _typeManager.GetType(name);
            if (type != null)
            {
                return type;
            }

            // Cross-file project type (LSP path): a class/struct/interface defined in
            // a sibling file lives in the ProjectSymbolTable, not in scope or the type
            // manager. Consult it BEFORE the permissive .NET fallback so the type keeps
            // its members (e.g. Player.Name : String) and member access does not degrade
            // to Object. The CLI injects sibling classes into scope instead (see the
            // scope branch above), so _projectSymbols is null there and this is a no-op.
            var projectType = ResolveProjectSymbolType(name);
            if (projectType != null)
            {
                return projectType;
            }

            // Check if this could be a .NET type
            if (IsNetType(name))
            {
                // P2a-2 Task 4 (§6.5): THE probe seam for non-generic type spellings. This
                // branch is only reached after every user channel above declined the name, so
                // probing here is what makes "the analyzer thinks this is .NET" true rather
                // than lexical. ONE user channel is deliberately re-checked through
                // IsUserDefinedTypeName: scope lookup is CASE-INSENSITIVE and a LOCAL can
                // shadow a type name — `Dim player As New Player("Hero")` defines `player`
                // BEFORE its initializer is visited, so the initializer's `Player` resolves to
                // the variable and falls through to here. Same-file classes are rescued by the
                // type manager above; SIBLING-file classes live only in GlobalScope symbols,
                // which the shadow hides — probing would then put a BL6016 on the stock game
                // template (caught by NetInertnessTests). Typing is UNCHANGED either way
                // (synthetic fallback, both backends, §6.3); only the probe is suppressed.
                // Factory-null first: the LSP and every un-armed path must not pay the
                // user-type walk for a probe that cannot run.
                if (_netResolverFactory != null && !IsUserDefinedTypeName(name))
                    ProbeNetTypeReference(name, 0);

                // Create a synthetic type for .NET types
                return WithNetWidening(new TypeInfo(name, TypeKind.Class));
            }

            return null;
        }

        /// <summary>
        /// #194: arms a type minted for a .NET name with its widening fact
        /// (<see cref="TypeInfo.NetWidensTo"/>, judged by <see cref="NetWidens"/>). Lazy: nothing is
        /// resolved until <see cref="TypeInfo.IsAssignableFrom"/> has refused by every other rule,
        /// so a program that compiles today never builds the resolver for this. A no-op without a
        /// resolver factory — the LSP and every un-armed path keep today's answer.
        /// </summary>
        private TypeInfo WithNetWidening(TypeInfo type)
        {
            if (_netResolverFactory != null)
                type.NetWidensTo = target => NetWidens(type, target);
            return type;
        }

        /// <summary>
        /// #194: whether <paramref name="source"/>, a type minted for a .NET name, WIDENS to
        /// <paramref name="target"/> by the .NET facts — VB's widening from a class to its base
        /// classes and the interfaces it implements, legal under Option Strict On
        /// (<c>Dim s As Stream = New MemoryStream()</c>,
        /// <c>Dim e As IEnumerable(Of Integer) = New List(Of Integer)()</c>,
        /// <c>Dim ex As Exception = New ArgumentException("x")</c>). The resolver decides
        /// (<see cref="NetTypeResolver.WidensByReference"/>); no type is listed here.
        ///
        /// <para>Both sides are spelled as .NET exactly as a call argument is
        /// (<see cref="TryMapNetArgumentType"/>: the unit's <c>Using</c>s, the ambient namespaces,
        /// generic arity), so a user type on either side is never judged. The target must be a
        /// class or an interface: a source never widens to <c>String</c>, a numeric or an array by
        /// this rule. A narrowing (<c>Stream</c> → <c>MemoryStream</c>, BC30512) and an unrelated
        /// pair (<c>ArrayList</c> → <c>Stream</c>, BC30311) are not implicit reference conversions,
        /// so their refusals stand.</para>
        /// </summary>
        private bool NetWidens(TypeInfo source, TypeInfo target)
        {
            if (source == null || target == null) return false;
            if (target.Kind != TypeKind.Class && target.Kind != TypeKind.Interface) return false;

            // The TARGET first: a user type answers before any metadata is read, so asking about
            // one never builds the resolver.
            if (!TryMapNetArgumentType(target, out var to, out _)) return false;
            if (!TryMapNetArgumentType(source, out var from, out _)) return false;
            return NetResolver()?.WidensByReference(from, to) == true;
        }

        private static bool IsTypeSymbolKind(SymbolKind kind) =>
            kind == SymbolKind.TypeParameter || kind == SymbolKind.Class || kind == SymbolKind.Structure ||
            kind == SymbolKind.Interface || kind == SymbolKind.Type;

        /// <summary>
        /// The nearest symbol named <paramref name="name"/> that can stand in a TYPE position, or null.
        ///
        /// <para>⛔ A value of the same name does not hide a type here. Scope lookup is
        /// case-insensitive and <c>Dim c As New C()</c> defines the local <c>c</c> BEFORE its
        /// initializer is analyzed, so a plain <c>Resolve</c> answered the variable and never reached
        /// a class <c>C</c> declared in a SIBLING file — that class lives only in the global scope.
        /// The build was refused ("Cannot assign value of type 'Object' to variable of type 'C'");
        /// a two-letter-or-longer name compiled only because the .NET fallback minted a member-less
        /// phantom of it. In a type position only types are candidates, so values are skipped.</para>
        /// </summary>
        private Symbol ResolveTypeSymbol(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            for (var scope = _currentScope; scope != null; scope = scope.Parent)
            {
                var symbol = scope.ResolveLocal(name);
                if (symbol?.Type != null && IsTypeSymbolKind(symbol.Kind))
                    return symbol;
            }
            return null;
        }

        /// <summary>
        /// Look up a user-defined class/structure/interface by unqualified name across
        /// every module in the project symbol table (the LSP cross-file channel).
        /// Returns the member-bearing <see cref="TypeInfo"/>, or null when there is no
        /// such project type. Mirrors the in-scope class branch of
        /// <see cref="ResolveTypeName"/> for the channel the LSP populates, so cross-file
        /// member access does not silently resolve to Object in the editor.
        /// </summary>
        private TypeInfo ResolveProjectSymbolType(string name)
        {
            if (_projectSymbols == null || string.IsNullOrEmpty(name))
                return null;

            foreach (var (_, symbol) in _projectSymbols.GetAllPublicSymbols())
            {
                if (symbol?.Type != null &&
                    string.Equals(symbol.Name, name, StringComparison.OrdinalIgnoreCase) &&
                    (symbol.Kind == SymbolKind.Class ||
                     symbol.Kind == SymbolKind.Structure ||
                     symbol.Kind == SymbolKind.Interface))
                {
                    return symbol.Type;
                }
            }

            return null;
        }

        /// <summary>
        /// Checks if a type name could be a .NET type
        /// </summary>
        private bool IsNetType(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;

            // Fully qualified .NET type (e.g., System.IO.File)
            if (name.Contains('.'))
            {
                var parts = name.Split('.');
                var rootNamespace = parts[0];
                // Check if it starts with a known .NET root namespace
                if (rootNamespace.Equals("System", StringComparison.OrdinalIgnoreCase) ||
                    rootNamespace.Equals("Microsoft", StringComparison.OrdinalIgnoreCase) ||
                    rootNamespace.Equals("Windows", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            // Check if it's a commonly known .NET type
            if (CommonNetTypes.Contains(name))
            {
                return true;
            }

            // Be VERY permissive: any PascalCase identifier could be a .NET type
            // The C# compiler will validate the actual type existence
            if (char.IsUpper(name[0]) && name.Length > 1 && !name.Contains('_'))
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Look up a member on a .NET type and return its type info
        /// </summary>
        private TypeInfo LookupNetTypeMember(string typeName, string memberName)
        {
            // P1 native-BCL surface (spec §4): the single-source member table
            // is consulted FIRST for the P1 type names — BEFORE the LSP's
            // reflection TypeRegistry — so compile-path and LSP answers are
            // identical for P1 types (e.g. DateTime.DayOfWeek is the surface's
            // Integer, not reflection's DayOfWeek enum). Misses fall through
            // to the existing permissive behavior: the C# backend stays
            // permissive on unknown members; clean-diagnostic enforcement is
            // C++-only and arrives with Task 10's checker pass.
            if (NativeBclSurface.TryGetMemberReturnType(typeName, memberName, out var surfaceReturnType))
            {
                return ResolveNetTypeName(surfaceReturnType);
            }

            // The Shared members of the type keywords (String.Empty, Integer.Parse, Integer.MaxValue,
            // Double.IsNaN, Char.IsDigit, …) — typed from the table every native backend implements,
            // so `Dim n As Integer = Integer.Parse(s)` is an Integer and not an Object no typed store
            // accepts.
            if (PrimitiveStaticSurface.TryGet(typeName, memberName, out var primitiveStatic))
            {
                return ResolveNetTypeName(primitiveStatic.ReturnTypeName);
            }

            // First try the TypeRegistry for loaded .NET assemblies
            if (_typeRegistry != null)
            {
                var netType = _typeRegistry.GetType(typeName);
                if (netType != null)
                {
                    var member = netType.Members.FirstOrDefault(m =>
                        m.Name.Equals(memberName, StringComparison.OrdinalIgnoreCase));
                    if (member != null && !string.IsNullOrEmpty(member.ReturnType))
                    {
                        return ResolveNetTypeName(member.ReturnType);
                    }
                }
            }

            // Fallback: known return types for common String methods
            if (typeName.Equals("String", StringComparison.OrdinalIgnoreCase) ||
                typeName.Equals("System.String", StringComparison.OrdinalIgnoreCase))
            {
                var returnType = GetStringMethodReturnType(memberName);
                if (returnType != null)
                    return returnType;
            }

            // Fallback for other common types
            var commonReturnType = GetCommonMethodReturnType(typeName, memberName);
            if (commonReturnType != null)
                return commonReturnType;

            return null;
        }

        #region Spec §6.5 — .NET name resolution (native errors / C# warnings per §6.3)

        /// <summary>
        /// Supplies the .NET type resolver. Severity follows §6.3's backend split (see
        /// <see cref="NetWarning"/>): with this ONE-argument overload the analyzer defaults
        /// to the NATIVE backend, so everything the probes report is a build error.
        /// (Historical: P2a-1 shipped this warning-only on every path; the P2a-2 flip,
        /// 2026-08-02, promoted the native row.)
        /// </summary>
        /// <param name="resolverFactory">
        /// Memoized by the caller and invoked at most once per analyzer, and only if the unit
        /// actually names something that needs resolving. Null (the default) disables every probe
        /// below, which is what keeps the LSP and every existing test path byte-identical.
        /// </param>
        internal void ConfigureNetResolution(Func<NetTypeResolver> resolverFactory)
        {
            _netResolverFactory = resolverFactory;
        }

        /// <summary>
        /// P2a-2 Task 4 (§6.3): same as above plus the backend split. <paramref name="nativeBackend"/>
        /// selects the evidence bar — real §6.5 resolution for bare names on the native path, the
        /// legacy System.-rooted lexical bar on the C# path — and gates BL6024 (native-only).
        /// The one-argument overload defaults to NATIVE, which is every pre-Task-4 caller's
        /// semantics (the factory was only ever set on the native path before this task).
        /// </summary>
        internal void ConfigureNetResolution(Func<NetTypeResolver> resolverFactory, bool nativeBackend)
        {
            _netResolverFactory = resolverFactory;
            _netNativeBackend = nativeBackend;
        }

        private NetTypeResolver NetResolver()
        {
            if (!_netResolverCreated)
            {
                _netResolverCreated = true;
                _netResolver = _netResolverFactory?.Invoke();
            }
            return _netResolver;
        }

        /// <summary>
        /// The §6.5 findings, kept OUT of <see cref="Errors"/>.
        ///
        /// <para>These are typed diagnostics (code + message + IsWarning), not
        /// <see cref="SemanticError"/>s: the caller routes them into
        /// <c>CppEmitOutcome.NetReferences.Diagnostics</c>, which <c>CppProjectBuilder</c>
        /// renders per severity — since the P2a-2 flip, native-path findings are
        /// <c>IsWarning: false</c> and fail the build through <c>MergeNetDiagnostics</c>'
        /// <c>Fail()</c> arm; C#-path findings stay warnings (§6.3). Keeping them off
        /// <see cref="Errors"/> keeps that channel — and its per-code rendering — intact.</para>
        ///
        /// <para>(Historical note: this separation originally also carried the load of keeping
        /// them non-fatal — <see cref="Analyze"/> used to return <c>_errors.Count == 0</c> with
        /// no severity filter, so every <c>Warning(...)</c> was build-fatal. <see cref="Analyze"/>
        /// and <c>CompilationResult.HasErrors</c> now count only
        /// <see cref="ErrorSeverity.Error"/> entries, making ordinary analyzer warnings
        /// non-fatal; the .NET findings simply stay on their own channel.)</para>
        /// </summary>
        internal IReadOnlyList<NetReferenceDiagnostic> NetDiagnostics => _netDiagnostics;

        private readonly List<NetReferenceDiagnostic> _netDiagnostics = new();

        /// <summary>The line of the user's file behind a line of the source analyzed (an
        /// <c>#Include</c> and a <c>.mod</c>/<c>.cls</c> wrapper both move lines). A finding here
        /// carries its line inside its text, so nothing can correct it afterwards.</summary>
        internal Func<int, int> ReportedLine { get; set; } = line => line;

        private void NetWarning(string code, string message, int line, int column)
        {
            if (!_netReportedFindings.Add(code + "|" + message)) return;
            if (line > 0) line = ReportedLine(line);
            var where = line > 0 ? $" (line {line.ToString(CultureInfo.InvariantCulture)})" : string.Empty;
            // P2a-2 THE FLIP (spec §6.3): on the NATIVE backend every §6.5 finding this
            // method emits (BL6016/17/18/19/23/24) is a build ERROR — the backend cannot
            // emit a proxy for an unresolved member, so a warning would defer the failure
            // to raw C++. CppProjectBuilder's MergeNetDiagnostics routes IsWarning:false
            // through Fail(). The C# backend keeps §6.3's warning row (late-csc behavior),
            // which is what lets valid programs behave identically on both backends while
            // only BROKEN programs differ in how early they are caught.
            _netDiagnostics.Add(new NetReferenceDiagnostic(
                code, message + where, IsWarning: !_netNativeBackend));
        }

        /// <summary>
        /// Where an unqualified .NET type name is searched, in spec §6.5's order: the unit's
        /// <c>Using</c> directives first, then the ambient set the C# backend auto-imports, then
        /// the name as written (which covers a fully-qualified spelling).
        ///
        /// <para><b>The ambient set is READ from <see cref="NetAmbientNamespaces.All"/>, never
        /// copied.</b> Task 6 extracted that constant so the C# backend and this resolver cannot
        /// drift; hand-copying the list here would make that guard hollow on the resolver side, and
        /// a namespace the C# backend auto-imports but this does not know becomes a spurious BL6016
        /// natively — the exact §6.3 violation the shared constant exists to prevent.</para>
        ///
        /// <para><b>Generic arity is mapped onto the metadata name here.</b>
        /// <see cref="NetTypeResolver"/> requires arity and never guesses, so
        /// <c>Queue(Of Integer)</c> must be asked for as <c>System.Collections.Generic.Queue`1</c>.
        /// Without this every UNCLAIMED generic a program can name with
        /// <c>System.Collections.Generic</c> ambient — <c>Queue</c>, <c>Stack</c>,
        /// <c>SortedDictionary</c>, <c>LinkedList</c>, <c>Comparer</c>, <c>KeyValuePair</c>,
        /// <c>Nullable</c> — would answer NotFound and draw a spurious warning on a valid
        /// program. (<c>List</c>/<c>Dictionary</c>/<c>HashSet</c>/<c>Task</c>/<c>Func</c>/
        /// <c>Action</c> are safe only because §6.5 row (b) CLAIMS them, so they never get here.)</para>
        /// </summary>
        private IEnumerable<string> NetCandidateNames(string name, int genericArgumentCount)
        {
            var suffix = genericArgumentCount > 0
                ? "`" + genericArgumentCount.ToString(CultureInfo.InvariantCulture)
                : string.Empty;

            foreach (var ns in _netNamespaces)
                yield return ns + "." + name + suffix;

            foreach (var ns in NetAmbientNamespaces.All)
                yield return ns + "." + name + suffix;

            yield return name + suffix;
        }

        /// <summary>
        /// Resolves a BasicLang type spelling against the .NET closure. Answers
        /// <see cref="NetTypeLookupOutcome.Resolved"/> with the metadata full name,
        /// <see cref="NetTypeLookupOutcome.Ambiguous"/> when the only answers are ambiguous ones,
        /// or <see cref="NetTypeLookupOutcome.NotFound"/>.
        ///
        /// <para>A RESOLVED candidate always wins over an ambiguous one: an ambiguity under a
        /// namespace the program never meant is not a finding about the program.</para>
        /// </summary>
        private NetTypeLookupOutcome ResolveNetType(string name, int genericArgumentCount, out string fullName)
        {
            fullName = null;
            if (string.IsNullOrEmpty(name)) return NetTypeLookupOutcome.NotFound;

            // The Using count is PART OF THE KEY. NetCandidateNames enumerates _netNamespaces,
            // which Visit(UsingDirectiveNode) grows as analysis proceeds — so a name probed before
            // its `Using` was visited would otherwise cache a NEGATIVE answer permanently and
            // report BL6016 for a type the program legitimately imports. Unreachable while only
            // System.-rooted names are probed (those resolve independently of _netNamespaces), but
            // live the moment Tasks 9-16 widen the evidence bar — at which point a stale null here
            // would be a spurious warning that no test in this plan would catch.
            var cacheKey = name + "`" + genericArgumentCount.ToString(CultureInfo.InvariantCulture)
                           + "@" + _netNamespaces.Count.ToString(CultureInfo.InvariantCulture);
            if (_netTypeNameCache.TryGetValue(cacheKey, out var cached))
            {
                fullName = cached;
                return cached == null ? NetTypeLookupOutcome.NotFound : NetTypeLookupOutcome.Resolved;
            }

            var resolver = NetResolver();
            if (resolver == null) return NetTypeLookupOutcome.NotFound;

            var sawAmbiguous = false;
            foreach (var candidate in NetCandidateNames(name, genericArgumentCount))
            {
                var lookup = resolver.ResolveTypeDetailed(candidate);
                if (lookup.Outcome == NetTypeLookupOutcome.Resolved)
                {
                    // The CANDIDATE, not NetTypeDescriptor.FullName: the descriptor reports the
                    // readable form ("List<T>"), which deliberately does not round-trip back
                    // through ResolveTypeDetailed/GetMembers. The candidate does.
                    _netTypeNameCache[cacheKey] = candidate;
                    fullName = candidate;
                    return NetTypeLookupOutcome.Resolved;
                }
                if (lookup.Outcome == NetTypeLookupOutcome.Ambiguous)
                    sawAmbiguous = true;
            }

            if (sawAmbiguous) return NetTypeLookupOutcome.Ambiguous;

            _netTypeNameCache[cacheKey] = null;
            return NetTypeLookupOutcome.NotFound;
        }

        /// <summary>
        /// The C#-PATH evidence bar for a BL6016 (P2a-1's bar, retained per §6.5's "superseded
        /// lexical mechanisms … retained on the C# path").
        ///
        /// <para>On the C# path a program may legitimately name types the shared-framework
        /// closure cannot see — WinForms, WPF, anything the generated csproj's TFM or SDK brings
        /// in that <see cref="Net.NetReferenceResolver"/>'s closure does not — so "not resolvable
        /// here" is not evidence of anything for a bare name. Only a name the user SPELLED as
        /// .NET (dotted, rooted at <c>System</c>) is judged. <c>Microsoft</c> and <c>Windows</c>
        /// roots are deliberately excluded: those live in assemblies the closure does not
        /// contain, so "not found" there means "not referenced", not "does not exist".</para>
        ///
        /// <para><b>The NATIVE path no longer consults this</b> (P2a-2 Task 4, §6.5): its
        /// closure IS the whole world the backend can reach, so real resolution replaced the
        /// lexical bar — <see cref="ProbeNetTypeReference"/>'s callers sit in the .NET synthetic
        /// fallback branches of <see cref="ResolveTypeName"/>/<see cref="ResolveTypeReference"/>,
        /// where every probed name is one no user type, type parameter or type-manager entry
        /// claimed, and an unresolvable one is a genuine finding (warning here; the Task-5 flip
        /// makes it a native error).</para>
        /// </summary>
        private static bool IsExplicitlyNetQualified(string name) =>
            !string.IsNullOrEmpty(name)
            && name.IndexOf('.') > 0
            && name.StartsWith("System.", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Type-reference seam. A CLAIMED name never reaches the resolver at all (spec §6.5's
        /// direction rule: <c>Dim a As Action</c> stays <c>std::function</c>). CALLERS SIT IN THE
        /// .NET-FALLBACK BRANCHES ONLY — a name that resolved as a user type, type parameter,
        /// project symbol or type-manager entry must never be probed, or a valid program's own
        /// class names draw BL6016.
        /// </summary>
        private void ProbeNetTypeReference(string name, int genericArgumentCount)
        {
            if (_netResolverFactory == null) return;
            if (string.IsNullOrEmpty(name)) return;
            if (name.IndexOf("::", StringComparison.Ordinal) >= 0) return;   // foreign C++ passthrough
            if (NetClaimPredicate.IsClaimedTypeName(name, genericArgumentCount)) return;
            if (!_netNativeBackend && !IsExplicitlyNetQualified(name)) return;

            var outcome = ResolveNetType(name, genericArgumentCount, out _);
            if (outcome == NetTypeLookupOutcome.Resolved) return;

            // ResolveTypeReference has no position information — the pre-existing "Unknown type"
            // errors beside it report 0,0 too (SemanticAnalyzer.cs:1864/1902). Threading a position
            // through every one of its ~25 call sites is a change to existing diagnostics, which
            // P2a-1 does not make.
            if (outcome == NetTypeLookupOutcome.Ambiguous)
            {
                NetWarning("BL6023",
                    $"'{name}' is declared in more than one referenced assembly. Qualify it or drop "
                    + "one of the references.", 0, 0);
                return;
            }

            NetWarning("BL6016",
                $".NET type '{name}' was not found in the project's referenced assemblies. Add a "
                + "<Reference> for the assembly that declares it, or correct the name.", 0, 0);
        }

        /// <summary>
        /// Member-access seam. Warns BL6017 only when the receiver's type RESOLVED from metadata —
        /// a member finding about a type that was never found is the least actionable message the
        /// compiler could produce, and <see cref="NetOverloadOutcome.TypeUnavailable"/> exists in
        /// Task 5 precisely to keep those apart. Type-level failures are reported by
        /// <see cref="ProbeNetTypeReference"/> as BL6016/BL6023 instead.
        ///
        /// <para>P2a-2 Task 2: on a NAME MATCH the resolved descriptor is RECORDED in
        /// <see cref="NetResolvedMembers"/> against <paramref name="node"/> instead of being
        /// thrown away — recording is not reporting; severity and diagnostics are untouched.
        /// Overload-precise selection replaces the name match in Task 4; a name-unique member is
        /// already exact.</para>
        /// </summary>
        private void ProbeNetMemberAccess(
            MemberAccessExpressionNode node, TypeInfo objectType, string memberName,
            int line, int column)
        {
            if (_netResolverFactory == null) return;
            if (objectType == null || string.IsNullOrEmpty(memberName)) return;

            var typeName = objectType.Name;
            if (string.IsNullOrEmpty(typeName)) return;

            // §6.5 rows (a)/(b)/(c): claimed names and claimed CALLS never reach the resolver.
            if (NetClaimPredicate.IsClaimedTypeName(typeName, objectType.GenericArguments?.Count ?? 0)) return;
            if (NetClaimPredicate.IsClaimedCall(typeName, memberName)) return;

            // P1's native BCL surface owns these members and is consulted before metadata
            // everywhere else (LookupNetTypeMember:2070); disagreeing here would report a member
            // the compiler demonstrably handles.
            if (NativeBclSurface.TryGetMember(typeName, memberName, out _)) return;

            // System.Object's members are deliberately absent from NetTypeResolver.GetMembers
            // (spec §7.2 excludes them unless overridden). They are callable on EVERY .NET type,
            // so treating their absence as a finding would put a BL6017 on a valid program.
            // P2a-2 Task 4 Step 2a (D-P1): ToString/GetHashCode are LIFTED out of this early-out
            // — CandidateMembers now admits exactly those two from System.Object, so they must
            // flow through to be warned-about, ANNOTATED and eventually surfaced; without the
            // lift the allowlisted members never reach the surface collector or a proxy slot.
            if (ObjectMemberNames.Contains(memberName)
                && !NetObjectAllowlistNames.Contains(memberName))
            {
                return;
            }

            if (ResolveNetType(typeName, objectType.GenericArguments?.Count ?? 0, out var fullName)
                != NetTypeLookupOutcome.Resolved)
            {
                return;
            }

            var members = NetResolver().GetMembers(fullName);
            if (members.Count == 0) return;   // no surface to judge against

            NetMemberDescriptor match = null;
            foreach (var member in members)
            {
                if (string.Equals(member.Name, memberName, StringComparison.OrdinalIgnoreCase))
                {
                    match = member;
                    break;
                }
            }

            // P2a-2 Task 4: the receiver RESOLVED and has a surface — record the eligibility for
            // the invocation-aware overload probe (ProbeNetInvocation gates on this map, so it
            // inherits every early-return above). Task 7a: the record carries the canonical
            // member name + kind so the invocation probe never re-walks GetMembers.
            _netResolvedReceivers[node] = new NetResolvedReceiver(
                fullName, match?.Name, match?.Kind ?? NetMemberCategory.Method);

            if (match != null)
            {
                // P2a-2 Task 2: the descriptor used to be thrown away here. Record it so
                // IRBuilder can stamp the produced IR node (carriage; read by nobody until
                // the surface collector / call lowering). Claimed names returned above and
                // never reach this line, which is what keeps existing surfaces empty.
                // Task 4 replaces this name-match record with the overload WINNER for call
                // sites (ProbeNetInvocation overwrites by node identity); a non-call access
                // or an unprobeable call keeps the name-match record.
                //
                // Task 7a exactness: a PROPERTY or FIELD has no overload axis — the name IS
                // the signature — so its record is exact and the lowering may trust it
                // (getter-shaped slot / synthesized setter). A METHOD name-match is NOT
                // exact (overloads!); only the invocation probe's winner is.
                _netAnnotations.RecordResolvedMember(node, match,
                    exact: match.Kind == NetMemberCategory.Property
                           || match.Kind == NetMemberCategory.Field);
                WarnNetCallInGenericBody(fullName, memberName, line, column);
                return;
            }

            NetWarning("BL6017",
                $".NET type '{fullName}' has no accessible member named '{memberName}'.",
                line, column);
        }

        /// <summary>
        /// <see cref="object"/>'s callable members. See <see cref="ProbeNetMemberAccess"/>.
        /// </summary>
        private static readonly HashSet<string> ObjectMemberNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "ToString", "Equals", "GetHashCode", "GetType", "ReferenceEquals", "MemberwiseClone",
        };

        /// <summary>
        /// The D-P1 two-name allowlist (spec §14.15) — the only <see cref="ObjectMemberNames"/>
        /// entries the probe judges. DERIVED from the single source
        /// (<c>NetTypeResolver.ObjectAllowlistMemberNames</c>, the seam that actually admits
        /// them) so the two halves of Step 2a cannot drift; this is just its
        /// case-insensitive lookup form.
        /// </summary>
        private static readonly HashSet<string> NetObjectAllowlistNames =
            new(NetTypeResolver.ObjectAllowlistMemberNames, StringComparer.OrdinalIgnoreCase);

        // ==================================================================
        // P2a-2 Task 4 — invocation-aware overload resolution (§6.5's argument side)
        // ==================================================================

        /// <summary>
        /// The call-site half of the probe: given a call whose callee
        /// <see cref="ProbeNetMemberAccess"/> resolved (the <see cref="_netResolvedReceivers"/>
        /// gate — which makes every claim/NativeBclSurface/resolution early-return above binding
        /// here too), types the arguments per §6.5's argument-side rule and asks
        /// <c>NetTypeResolver.ResolveOverload</c> — real C# overload resolution — which member
        /// the call selects.
        ///
        /// <para><b>Outcomes:</b> a winner REPLACES the name-only Task-2 annotation (recording
        /// stays severity-independent); <c>Ambiguous</c> → BL6018; <c>NoMatch</c> → BL6017's
        /// "no matching overload" half, argument types in the message. A member name the type
        /// does not have at all is NOT re-judged here — that is the member probe's BL6017,
        /// already reported.</para>
        ///
        /// <para><b>The probe never guesses, but since Task 7a "cannot type" is no longer
        /// silent on the NATIVE path.</b> Typeable shapes grew two rows: a <c>Nothing</c>
        /// argument probes as the null literal (§6.5 — <c>NetTypeResolver.NullArgumentSpelling</c>)
        /// and a .NET-enum member access (<c>FileMode.Open</c>) probes as its enum type. What
        /// remains untypeable — an <c>Object</c>-degraded argument, lambdas/delegates
        /// (§8.4 is Task 11), foreign/tuple/pointer/type-parameter arguments, explicit
        /// method-level generic arguments — is a BL6017-class ERROR at the call site on the
        /// native path: the lowering may only lower an EXACTLY-resolved call, so silence here
        /// would resurface as the generator's positionless refusal. The C# path stays silent
        /// for these (§6.3 — csc judges the call late). A USER-DEFINED
        /// class/structure/interface argument stays BL6019 on both.</para>
        ///
        /// <para><b>The Resolved arm gates §8.3 shapes the lowering cannot carry yet</b>
        /// (native only, standard BL6019 naming the parameter): ref/out parameters (pointer
        /// slots) and enum-typed parameters (underlying-integral wire — the emitters cannot
        /// recover an enum's underlying type from its name yet).</para>
        /// </summary>
        private void ProbeNetInvocation(CallExpressionNode call, MemberAccessExpressionNode callee)
        {
            if (_netResolverFactory == null) return;
            if (!_netResolvedReceivers.TryGetValue(callee, out var receiver)) return;

            var resolver = NetResolver();
            if (resolver == null) return;

            // The canonical member name + kind travel in the receiver record (Task 7a's lift —
            // the member probe already walked the surface once): BasicLang is case-insensitive,
            // ResolveOverload's candidate filter is Ordinal.
            var receiverFullName = receiver.TypeFullName;
            var memberName = receiver.MemberName;
            var memberKind = receiver.MemberKind;
            if (memberName == null) return;   // member-not-found: ProbeNetMemberAccess's BL6017

            // Member-KIND gate: VB spells a property/indexer read with call syntax
            // (`st.Length()`, `sd.Item("k")`), but ResolveOverload's candidate filter is
            // Method-only — asking would answer NoMatch and manufacture a false BL6017 (a
            // false BUILD BREAK now the Task-5 flip promotes severity). A non-method member
            // keeps its EXACT property/field record and lowers as an accessor.
            if (memberKind != NetMemberCategory.Method) return;

            var target = receiverFullName + "." + memberName;

            if (call.GenericArguments != null && call.GenericArguments.Count > 0)
            {
                // ResolveOverload has no input for explicit method-level generic arguments,
                // and §14.13's ceiling applies regardless — never lower a guess.
                NetErrorNativeOnly("BL6017",
                    $"'{target}' is called with explicit generic arguments; generic .NET "
                    + "method calls are not supported on the native backend (spec §8.3 — a "
                    + "monomorphic export cannot carry an open type parameter).",
                    call.Line, call.Column);
                return;
            }

            // Receiver generic arguments (Queue(Of Integer) → ["System.Int32"]). All-or-nothing:
            // an unmappable type argument cannot be judged — a native error, a C# silence.
            var typeArguments = new List<string>();
            var receiverType = GetNodeType(callee.Object);
            if (receiverType?.GenericArguments is { Count: > 0 } receiverTypeArgs)
            {
                foreach (var typeArg in receiverTypeArgs)
                {
                    if (!TryMapNetArgumentType(typeArg, out var argSpelling, out _))
                    {
                        NetErrorNativeOnly("BL6017",
                            $"'{target}': receiver type argument '{typeArg?.Name}' has no .NET "
                            + "spelling the analyzer can present for overload resolution "
                            + "(spec §8.3/§6.4).",
                            call.Line, call.Column);
                        return;
                    }
                    typeArguments.Add(argSpelling);
                }
            }

            var arguments = TryTypeNetCallArguments(target, call.Arguments);
            if (arguments == null) return;

            // NetCallForm.Instance throughout: the probe self-corrects — a static class
            // receiver is retried as Static inside ResolveOverload, and VB's
            // shared-through-instance leniency is its documented CS0176 fallback. The analyzer
            // cannot reliably tell `Guid.NewGuid()` (type receiver) from `g.Frob()` (value
            // receiver) at this seam, and does not need to.
            var result = resolver.ResolveOverload(
                receiverFullName, NetCallForm.Instance, memberName, arguments, typeArguments);

            switch (result.Outcome)
            {
                case NetOverloadOutcome.Resolved:
                    if (ReportUnlowerableWinnerParameters(
                            target, result.Member, call.Arguments, call.Line, call.Column))
                        break;   // native error reported — do not hand codegen a trusted record

                    // THE WINNING descriptor replaces the member probe's name-only record —
                    // same node key, last write wins. EXACT: the probe verified the signature,
                    // so the Task-7a lowering may trust it.
                    _netAnnotations.RecordResolvedMember(callee, result.Member, exact: true);
                    WarnNetCallInGenericBody(receiverFullName, memberName, call.Line, call.Column);
                    break;

                case NetOverloadOutcome.Ambiguous:
                    NetWarning("BL6018",
                        $"Call to '{receiverFullName}.{memberName}({string.Join(", ", arguments)})' "
                        + "is ambiguous between multiple overloads. Cast the arguments to select "
                        + "one overload explicitly.",
                        call.Line, call.Column);
                    break;

                case NetOverloadOutcome.NoMatch:
                    NetWarning("BL6017",
                        $"'{receiverFullName}' has no overload of '{memberName}' matching the "
                        + $"argument types ({string.Join(", ", arguments)}).",
                        call.Line, call.Column);
                    break;

                // TypeUnavailable: a type-level failure is BL6016/BL6023, reported by the
                // type-reference probe — never re-reported as an overload answer.
            }
        }

        /// <summary>
        /// Types one call-site argument list for the overload probe (shared by the invocation
        /// and constructor probes). Null means "do not ask" — and on the NATIVE path the reason
        /// was already reported at the argument's position: a call that cannot be typed cannot
        /// be exactly resolved, and an unresolved call cannot lower (Task 7a's name-only gate,
        /// first line). The C# path stays silent for the untypeable rows (§6.3) and keeps its
        /// BL6019 for user-defined argument types.
        /// </summary>
        private List<string> TryTypeNetCallArguments(string target, List<ExpressionNode> callArguments)
        {
            var arguments = new List<string>(callArguments.Count);
            for (var i = 0; i < callArguments.Count; i++)
            {
                var argument = callArguments[i];
                var position = (i + 1).ToString(CultureInfo.InvariantCulture);

                // §6.5: Nothing participates as a null literal — the probe grammar's
                // dedicated spelling (Task 7a closed the gap the Task-4 pin recorded).
                if (IsNothingLiteral(argument))
                {
                    arguments.Add(NetTypeResolver.NullArgumentSpelling);
                    continue;
                }

                // §6.5: a .NET-enum member access (FileMode.Open) presents the ENUM type.
                // Checked before the static-type mapping, because enums resolve through
                // metadata rather than TypeManager.
                //
                // ⛔ The typing is BACKEND-DEPENDENT and this comment used to claim otherwise.
                // MEASURED: FileMode.Open types as the ENUM on --target=cpp and as Object on
                // --target=csharp, because descriptor retyping is gated on _netNativeBackend
                // (§6.3's preservation row). Anything keying off "it degrades to Object" is
                // wrong on the native path — which is the path T8c-3's enum fold runs on.
                if (TryTypeNetEnumArgument(argument, out var enumSpelling))
                {
                    arguments.Add(enumSpelling);
                    continue;
                }

                // §8.4 / D-P11: a lambda has NO independent .NET type. It is TARGET-TYPED
                // against each candidate by the probe — exactly as C# does it — because a
                // BasicLang lambda types structurally as Func/Action while real delegate
                // parameters are NAMED types (MatchEvaluator, Comparison(Of T), ThreadStart),
                // and nominal matching admits none of the APIs anyone actually calls.
                //
                // Same shape as the Nothing rule above: a reserved non-type spelling, added and
                // skipped past the static-type mapping. This is the arm that used to refuse with
                // BL6017 "delegate arguments to .NET members are not supported on the native
                // backend"; the lowering that replaces it is §8.4's callback registration.
                if (argument is LambdaExpressionNode lambdaArgument)
                {
                    // ⛔ NATIVE ONLY, and this guard is load-bearing — it was added because the
                    // repinned test MEASURED the regression without it. §6.3 promises the C#
                    // path stays SILENT for shapes it cannot type, because csc judges the call
                    // late. Presenting the spelling there routes the lambda into overload
                    // resolution, and a member with no delegate overload then surfaces a BL6017
                    // WARNING on a program that compiles clean today. That is precisely the
                    // C#-preservation violation that got Task 2's ConfigureTypeRegistry wiring
                    // BLOCKED by measurement — the same trap, one task later.
                    if (!_netNativeBackend)
                        return null;

                    arguments.Add(NetTypeResolver.LambdaArgumentSpelling(
                        lambdaArgument.Parameters?.Count ?? 0));
                    continue;
                }

                // §8.4: an `AddressOf f` argument is TARGET-TYPED exactly like a lambda, and for
                // exactly the same reason. DelegateTypeOf gives it a STRUCTURAL Func/Action —
                // built deliberately so the two unify at every consumer — while real .NET
                // delegate parameters are NAMED types (Comparison(Of T), MatchEvaluator,
                // ThreadStart), and nominal matching admits none of the APIs anyone calls.
                //
                // Spec §8.4:694 promises AddressOf alongside lambdas. Without this arm it fell
                // through to the static-type mapping below and drew BL6017 "its static type is
                // 'Func'", while the IDENTICAL call written as a lambda built and ran — measured
                // and pinned as AddressOfAsADotNetDelegateArgument_IsRefused_PinnedDivergence.
                // The refusal was never a marshaling limit: by the time control reaches here the
                // operand's parameter list is already known, which is the only thing the probe
                // needs.
                //
                // DelegateTypeOf returns null for a non-function operand, so `AddressOf someVar`
                // keeps its pointer type and still falls through — this arm claims only the
                // shape §8.4 actually carries.
                if (argument is UnaryExpressionNode { Operator: "AddressOf" } addressOfArgument
                    && GetNodeSymbol(addressOfArgument.Operand) is { } addressOfTarget
                    && DelegateTypeOf(addressOfTarget) != null)
                {
                    // The SAME native-only guard the lambda arm carries, load-bearing for the
                    // same §6.3 reason: presenting a spelling on the C# path routes the argument
                    // into overload resolution, and a member with no delegate overload then
                    // surfaces a BL6017 warning on a program csc compiles clean today.
                    if (!_netNativeBackend)
                        return null;

                    arguments.Add(NetTypeResolver.LambdaArgumentSpelling(
                        addressOfTarget.Parameters?.Count ?? 0));
                    continue;
                }

                if (!TryMapNetArgumentType(GetNodeType(argument), out var spelling, out var userDefined))
                {
                    if (userDefined)
                    {
                        // §6.5's argument-side rule: a user-defined BasicLang class is NEVER an
                        // admissible .NET argument under P2a (Object is Rejected, and no user
                        // type has a metadata identity the shim could name).
                        NetWarning("BL6019",
                            $"Argument {position} of '{target}': BasicLang type "
                            + $"'{GetNodeType(argument)?.Name}' cannot cross the .NET boundary "
                            + "(spec §6.5 — user-defined types are not marshalable under P2a).",
                            argument.Line, argument.Column);
                    }
                    else
                    {
                        var argTypeName = GetNodeType(argument)?.Name;
                        NetErrorNativeOnly("BL6017",
                            $"Argument {position} of '{target}' has no .NET type the analyzer "
                            + $"can present for overload resolution"
                            + (string.IsNullOrEmpty(argTypeName)
                                ? ""
                                : $" (its static type is '{argTypeName}')")
                            + ". The native backend lowers only exactly-resolved .NET calls — "
                            + "assign the value to a variable of a §8.3/§6.4 type first.",
                            argument.Line, argument.Column);
                    }
                    return null;
                }
                arguments.Add(spelling);
            }
            return arguments;
        }

        /// <summary>
        /// The Resolved-arm §8.3 gate (native only): true when a finding was reported and the
        /// winner must NOT be recorded as exact — the lowering cannot carry the shape, and a
        /// positioned analyzer error beats the generator's positionless refusal. The standard
        /// BL6019, naming the parameter (or the result). Gated shapes:
        /// argument-count mismatches (optional-parameter / <c>params</c> binding — the proxy
        /// has one slot per DECLARED parameter, so the call site cannot fill it);
        /// ref/out parameters (§8.3 pointer slots — Task 8); enum-typed parameters (the
        /// underlying-integral wire, unrecoverable from a type NAME by either emitter — their
        /// documented gap); and the multi-slot §6.4 pairs
        /// (<see cref="NetMarshalTable.MultiSlotConversionPairs"/>).
        ///
        /// <para><b>Deliberately NOT gated here</b> (the generator's refusal layer owns them,
        /// positionless but safe): a HANDLE-wire parameter whose BasicLang argument is not
        /// handle-backed (§8.6 outbound copy — e.g. a native <c>Byte()</c> against a
        /// <c>byte[]</c> parameter), and a RESULT type outside what one wire slot can carry
        /// back. Both shapes RESOLVE legitimately — the annotation stays exact and recorded —
        /// and Tasks 9/10 lower them; erroring at resolution would flip pinned
        /// resolution-behavior tests (<c>ConsoleReadKeyResolves…</c>,
        /// <c>ResolvableStaticOverload…</c>) whose churn the plan does not sanction.</para>
        /// </summary>
        private bool ReportUnlowerableWinnerParameters(
            string target, NetMemberDescriptor winner, List<ExpressionNode> callArguments,
            int line, int column)
        {
            if (!_netNativeBackend) return false;

            if (winner.Parameters.Count != callArguments.Count)
            {
                NetWarning("BL6019",
                    $"'{target}' binds through "
                    + (winner.Parameters.Count > callArguments.Count
                        ? "optional parameters"
                        : "a params expansion")
                    + $" ({callArguments.Count.ToString(CultureInfo.InvariantCulture)} "
                    + $"argument(s) against {winner.Parameters.Count.ToString(CultureInfo.InvariantCulture)} "
                    + "declared parameter(s)) — the native boundary lowers only calls that "
                    + "fill every declared parameter (spec §8.3). Pass the omitted arguments "
                    + "explicitly.",
                    line, column);
                return true;
            }

            // The RESULT is judged too, not only the parameters. §8.3 makes a `ref struct`
            // unmarshalable in EVERY position, and a returned one (Regex.EnumerateMatches ->
            // ValueMatchEnumerator) would otherwise sail past this gate, be recorded exact, and
            // reach the lowering — which refuses it, but positionlessly and under the generic
            // "no native representation" message. A constructor's result is its declaring type;
            // `New Span(Of Byte)(...)` is the shape that reaches this arm.
            var resultType = winner.Kind == NetMemberCategory.Constructor
                ? winner.DeclaringTypeFullName
                : winner.TypeFullName;
            if (IsNetRefLikeTypeName(resultType))
            {
                NetWarning("BL6019",
                    $"'{target}' produces '{resultType}', which is a `ref struct` and cannot "
                    + "cross the native .NET boundary (spec §8.3). Every non-ref value type "
                    + "crosses as a BOXED handle, and a ref struct cannot be boxed at all — "
                    + "there is no representation to give it. Use an overload that works in "
                    + "String or an array instead.",
                    line, column);
                return true;
            }

            // §8.3's enum row folds at the SLOT, and folds are STAGED rather than recorded as
            // they are found: a LATER parameter's refusal must not leave a fold recorded on a
            // call that never lowers. Committed after the loop, immediately before `return
            // false`, which is the only path where every parameter was accepted.
            List<(ExpressionNode Node, object Value, TypeInfo Type)> stagedEnumFolds = null;

            for (var i = 0; i < winner.Parameters.Count; i++)
            {
                var parameter = winner.Parameters[i];
                var position = (i + 1).ToString(CultureInfo.InvariantCulture);

                if (IsNetRefLikeTypeName(parameter.TypeFullName))
                {
                    NetWarning("BL6019",
                        $"'{target}': parameter {position} has type "
                        + $"'{parameter.TypeFullName}', which is a `ref struct` and cannot cross "
                        + "the native .NET boundary (spec §8.3). Every non-ref value type "
                        + "crosses as a BOXED handle, and a ref struct cannot be boxed at all. "
                        + "Use an overload that takes a String or an array instead.",
                        line, column);
                    return true;
                }

                if (parameter.RefKind != NetRefKind.None
                    && ReportUnlowerableByRefParameter(
                        target, parameter, position, callArguments[i], line, column))
                {
                    return true;
                }

                // §8.6's outbound copy, analyzer half — the rows v1 has no copy for, reported
                // at the ARGUMENT's position instead of as the generator's positionless refusal.
                if (ReportUncopyableNativeCollectionArgument(
                        target, parameter, position, callArguments[i], line, column))
                {
                    return true;
                }

                // The multi-slot §6.4 refusal that stood here is gone: Decimal and DateTimeOffset
                // now lower across N discrete wire slots (Task 8c-2). SlotCount stays 4 and 2 —
                // it is DATA describing the wire, never a "refuse" flag.

                if (IsNetEnumTypeName(parameter.TypeFullName))
                {
                    // §8.3: an enum crosses as its UNDERLYING INTEGRAL, and only an enum MEMBER
                    // has a value the native boundary can produce at compile time. Fold that
                    // and fall through; everything else keeps the refusal.
                    //
                    // ⛔ NARROWED, NEVER DELETED. With the refusal gone and the wire now
                    // Scalar, a non-literal enum argument — fi.Attributes, a local holding one,
                    // a Flags `Or` — would lower through MarshalNetArgument's Scalar arm as
                    // GetValueName(argument), i.e. a BasicLang::NetRef, into an int32_t slot.
                    // NetRef has no integral conversion, so that is a C++ error inside
                    // generated code the user never wrote: precisely the late failure this
                    // gate exists to turn into a source-positioned diagnostic.
                    if (TryFoldNetEnumArgument(
                            callArguments[i], parameter.TypeFullName,
                            out var enumValue, out var enumType))
                    {
                        (stagedEnumFolds ??=
                            new List<(ExpressionNode, object, TypeInfo)>())
                            .Add((callArguments[i], enumValue, enumType));
                    }
                    else
                    {
                        NetWarning("BL6019",
                            $"'{target}': parameter {position} has enum type "
                            + $"'{parameter.TypeFullName}'. §8.3 crosses an enum as its "
                            + "underlying integral, and only an enum MEMBER (for example "
                            + "FileMode.Open) has a value the native boundary can produce — an "
                            + "enum-typed variable or expression is a .NET handle here. Name "
                            + "the member directly.",
                            line, column);
                        return true;
                    }
                }
            }

            // Every parameter was accepted, so the staged folds are safe to commit.
            if (stagedEnumFolds != null)
            {
                foreach (var fold in stagedEnumFolds)
                    _netAnnotations.RecordNetEnumConstant(fold.Node, fold.Value, fold.Type);
            }

            return false;
        }

        /// <summary>
        /// §8.3's <c>ref</c>/<c>out</c> row, analyzer half: true when a finding was reported.
        ///
        /// <para>A ByRef parameter lowers to a POINTER SLOT and is carried for the by-value
        /// scalar rows plus the rows whose native representation differs from their wire (Char,
        /// §6.4's single-slot pairs, which cross through a converted temporary). Two shapes
        /// still refuse, and neither is guessable:</para>
        /// <list type="bullet">
        /// <item><description>a type with no single by-value wire slot — a <c>String</c>
        /// (<c>const char*</c> in, <c>char**</c> out, opposite ownership in each direction) or a
        /// §6.4 by-value-pointer / multi-slot pair. <c>NetProxyEmitter.PlanMember</c> refuses
        /// exactly these too, and reporting HERE is what gives them a source position instead of
        /// a positionless codegen refusal;</description></item>
        /// <item><description>a .NET object HANDLE — but for a different reason, and only at a
        /// call site. §8.3's <i>ByRef handle ownership</i> (resolved 2026-09-15) specifies the
        /// shape and <c>NetProxyEmitter</c> emits it for declared surfaces; what is missing is
        /// the C++ lowering, which cannot carry a handle through a ByRef argument. ⛔ It is NOT
        /// refused for being a "double release" — that premise was disproven (<c>Table.Create</c>
        /// has no identity map) and must not be reintroduced here;</description></item>
        /// <item><description>an argument that is not a plain variable. The callee writes back
        /// through the slot, and there is nowhere to write an expression or a literal — VB's own
        /// ByRef rules say the same thing.</description></item>
        /// </list>
        /// </summary>
        private bool ReportUnlowerableByRefParameter(
            string target, NetParameterDescriptor parameter, string position,
            ExpressionNode argument, int line, int column)
        {
            var passing = parameter.RefKind.ToString().ToLowerInvariant();

            // §8.6 row 4 — a ref/out ARRAY slot is admitted here rather than exempted
            // downstream. ⛔ Do NOT restate its old justification, "the handle in the slot is
            // one the CALLER minted": §8.3 (ByRef handle ownership, resolved 2026-09-15) says
            // minting is not what makes the write-back sound — Table.Create has no identity
            // map, so a re-handled object yields a second INDEPENDENT reference and the managed
            // side never writes an incoming handle back. §8.6 also makes ref/out the EXEMPTION
            // from §14.11's one-way divergence — refusing it here would make §12.1's parity
            // program unauthorable. The argument-must-be-a-variable rule below still applies, so
            // this admits the shape without skipping the check that has nothing to do with it.
            if (NetArrayCopy.TryGetFormForArray(parameter.TypeFullName, out _))
            {
                if (argument is IdentifierExpressionNode) return false;
            }
            // No marshal row means the type crosses as a HANDLE. §8.3's "ByRef handle
            // ownership" (resolved 2026-09-15) specifies that shape, so the old reason — "a
            // double release" — is false and must not be restated. The real blocker is the C++
            // call-site lowering, which cannot carry a handle through a ByRef argument yet;
            // CppCodeGenerator.NetCalls draws the same line, and reporting it HERE is what
            // gives it a source position.
            else if (!NetMarshalTable.TryGetWireRow(parameter.TypeFullName, out var row))
            {
                NetWarning("BL6019",
                    $"'{target}': parameter {position} ('{parameter}') is passed {passing} and "
                    + $"its type '{parameter.TypeFullName}' crosses as a .NET handle. §8.3 "
                    + "specifies ByRef handles and a <NetProxy> declared surface emits them, "
                    + "but a BasicLang call site cannot pass one yet — the lowering does not "
                    + "carry a handle through ByRef arguments. Use an overload that returns "
                    + "the value instead.",
                    line, column);
                return true;
            }
            else if (!row.HasByValueScalarSlot)
            {
                NetWarning("BL6019",
                    $"'{target}': parameter {position} ('{parameter}') is passed {passing} and "
                    + $"its type '{parameter.TypeFullName}' has no single by-value wire slot. "
                    + "§8.3 pins ByRef slots to by-value scalars and handle rows: a ByRef "
                    + "String has opposite ownership in each direction, and a ByRef §6.4 row "
                    + "points at a buffer the managed side holds a copy of. Pass it by value, "
                    + "or use an overload that returns the value instead.",
                    line, column);
                return true;
            }

            if (argument is not IdentifierExpressionNode)
            {
                NetWarning("BL6019",
                    $"'{target}': parameter {position} is passed {passing}, so the argument must "
                    + "be a variable the call can write back into — an expression or a literal "
                    + "has nowhere to receive the result. Assign it to a local first and pass "
                    + "that.",
                    argument?.Line ?? line, argument?.Column ?? column);
                return true;
            }

            return false;
        }

        /// <summary>
        /// P2a-2 Task 10 (spec §8.6) — the outbound-copy refusals, at the ARGUMENT's position.
        /// True when a finding was reported.
        ///
        /// <para><b>What this judges, and what it deliberately does not.</b> Only arguments whose
        /// static type is a NATIVE BasicLang collection — a <c>std::vector&lt;T&gt;</c> array or
        /// a <c>shared_ptr&lt;BasicLang::List/Dictionary/HashSet&gt;</c>. Those are the values
        /// §8.6 exists for: they have no <c>GCHandle</c> and no handle, so a reference slot can
        /// only receive them by COPY, and v1 copies exactly one shape. A HANDLE-represented value
        /// that merely happens to be spelled <c>List</c> or to have <c>Kind == Array</c> is
        /// already a handle and passes through untouched — which is why every test below asks
        /// <see cref="TypeInfo.NetHandleTypeFullName"/> first and never a type NAME (§8.5's
        /// by-name hazard, in the analyzer this time).</para>
        ///
        /// <para><b>The v1 admitted row, stated once:</b> a one-dimensional native array whose
        /// element is a §8.3 by-value row or <c>String</c>
        /// (<see cref="NetArrayCopy.Forms"/>), against a parameter of the CORRESPONDING
        /// <c>T[]</c> type. Everything else — <c>List</c>/<c>Dictionary</c>/<c>HashSet</c>
        /// outbound, nested element types (<c>List(Of List(Of Integer))</c>, jagged arrays),
        /// element types that are themselves handles, and a simple array against a
        /// non-array parameter such as <c>IEnumerable(Of Integer)</c> — is BL6019 naming the
        /// parameter and the offending type.</para>
        ///
        /// <para><b>Nothing is untouched.</b> A <c>Nothing</c> argument has no native collection
        /// type at all and crosses as handle 0 (§8.2), so it never reaches these tests.</para>
        /// </summary>
        private bool ReportUncopyableNativeCollectionArgument(
            string target, NetParameterDescriptor parameter, string position,
            ExpressionNode argument, int line, int column)
        {
            var argumentType = GetNodeType(argument);
            if (argumentType == null) return false;
            if (argumentType.NetHandleTypeFullName != null) return false;   // already a handle

            var argumentLine = argument?.Line ?? line;
            var argumentColumn = argument?.Column ?? column;

            if (IsNativeCollectionTypeName(argumentType.Name))
            {
                NetWarning("BL6019",
                    $"'{target}': argument {position} is a BasicLang "
                    + $"'{argumentType.Name}', which has no .NET handle and no §8.6 v1 copy — "
                    + $"parameter {position} has type '{parameter.TypeFullName}'. Only a "
                    + "one-dimensional ARRAY of a simple element type (a §8.3 by-value row, or "
                    + "String) is copied outbound. Build the value as an array, or obtain the "
                    + "collection from .NET so it is already a handle.",
                    argumentLine, argumentColumn);
                return true;
            }

            if (argumentType.Kind != TypeKind.Array) return false;

            // A native array. It can only cross into a T[] slot, and only for a v1 element.
            var parameterType = parameter.TypeFullName ?? string.Empty;
            if (!parameterType.EndsWith("[]", StringComparison.Ordinal))
            {
                NetWarning("BL6019",
                    $"'{target}': argument {position} is a native BasicLang array, but parameter "
                    + $"{position} has type '{parameterType}'. §8.6 copies a native array in only "
                    + "against a matching one-dimensional T[] parameter — a native array is a "
                    + "std::vector with no handle, so an interface, Array or Object slot has "
                    + "nothing to receive. Use an overload that declares an array parameter.",
                    argumentLine, argumentColumn);
                return true;
            }

            if (!NetArrayCopy.TryGetFormForArray(parameterType, out var form))
            {
                // The parameter IS an array, so the offending type is its ELEMENT: a nested
                // array (jagged / rank > 1), a collection, or a type that is itself a handle.
                NetWarning("BL6019",
                    $"'{target}': parameter {position} has type '{parameterType}', whose element "
                    + "type has no §8.6 v1 copy — the copy is available only for a SIMPLE element "
                    + "(a §8.3 by-value row, or String). Nested element types such as "
                    + "List(Of List(Of Integer)) or a jagged array, and element types that are "
                    + "themselves .NET handles, have no per-element wire form. Pass a "
                    + "one-dimensional array of a simple type, or call a member that builds the "
                    + "collection on the .NET side.",
                    argumentLine, argumentColumn);
                return true;
            }

            NetMarshalTable.TryGetBasicLangSpelling(form.ElementFullName, out var expected);
            var elementName = argumentType.ArrayRank > 1 ? null : argumentType.ElementType?.Name;
            if (elementName == null
                || argumentType.ElementType.Kind == TypeKind.Array
                || argumentType.ElementType.NetHandleTypeFullName != null
                || expected == null
                || !string.Equals(elementName, expected, StringComparison.OrdinalIgnoreCase))
            {
                NetWarning("BL6019",
                    $"'{target}': argument {position} is a native array of "
                    + $"'{DescribeArrayElement(argumentType)}', which cannot cross into parameter "
                    + $"{position} of type '{parameterType}'. §8.6 copies element by element and "
                    + "cannot convert between representations, so the element types must "
                    + $"correspond exactly — this parameter needs '{expected ?? form.ElementFullName}'.",
                    argumentLine, argumentColumn);
                return true;
            }

            return false;
        }

        /// <summary>
        /// The BasicLang collections the C++ backend lowers as
        /// <c>shared_ptr&lt;BasicLang::…&gt;</c>. Kept in step with
        /// <c>CppCodeGenerator.IsCollectionType</c>, which is the site that decides the
        /// representation; this is the analyzer's read of the same three names.
        /// </summary>
        private static bool IsNativeCollectionTypeName(string name) =>
            name != null
            && (string.Equals(name, "List", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Dictionary", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "HashSet", StringComparison.OrdinalIgnoreCase));

        /// <summary>A native array's element, phrased for a BL6019 message.</summary>
        private static string DescribeArrayElement(TypeInfo arrayType)
        {
            if (arrayType.ArrayRank > 1)
                return arrayType.ArrayRank.ToString(CultureInfo.InvariantCulture) + "-dimensional";
            var element = arrayType.ElementType;
            if (element == null) return "unknown";
            return element.Kind == TypeKind.Array ? element.Name + "()" : element.Name;
        }

        /// <summary>
        /// True when <paramref name="argument"/> is a member access on a bare identifier that
        /// resolves as a .NET ENUM declaring a member with the accessed name — the
        /// <c>FileMode.Open</c> shape §6.5's argument side admits. Every shadowing channel is
        /// checked first (a local/function named like the enum wins), and claimed names never
        /// reach the resolver.
        /// </summary>
        private bool TryTypeNetEnumArgument(ExpressionNode argument, out string spelling)
        {
            spelling = null;
            if (_netResolverFactory == null) return false;
            if (argument is not MemberAccessExpressionNode access) return false;
            if (access.Object is not IdentifierExpressionNode identifier) return false;

            var name = identifier.Name;
            if (string.IsNullOrEmpty(name)) return false;
            if (name.IndexOf("::", StringComparison.Ordinal) >= 0) return false;
            if (_currentScope?.Resolve(name) != null) return false;   // anything in scope shadows
            if (IsUserDefinedTypeName(name)) return false;
            if (NetClaimPredicate.IsClaimedTypeName(name, 0)) return false;
            if (ResolveNetType(name, 0, out var fullName) != NetTypeLookupOutcome.Resolved)
                return false;
            if (!IsNetEnumTypeName(fullName)) return false;

            foreach (var member in NetResolver().GetMembers(fullName))
            {
                if (member.Kind == NetMemberCategory.Field
                    && string.Equals(member.Name, access.MemberName, StringComparison.OrdinalIgnoreCase))
                {
                    spelling = fullName;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// §8.3's enum row, FOLD half: true when <paramref name="argument"/> is an enum MEMBER
        /// access (<c>FileMode.Open</c>) whose enum type is exactly the winner's parameter type
        /// at this index — in which case <paramref name="value"/> is that member's constant,
        /// already coerced to its underlying CLR primitive, and <paramref name="type"/> is the
        /// BasicLang type the folded constant carries.
        ///
        /// <para>Reuses <see cref="TryTypeNetEnumArgument"/>'s shadowing guards wholesale: a
        /// local, a user-defined type or a claimed name beats the enum, and only a member access
        /// on a bare identifier qualifies.</para>
        ///
        /// <para><b>THE FOLD IS DECIDED BY THE SLOT, NOT THE EXPRESSION.</b> The parameter type
        /// must match the enum exactly. An enum member handed to a non-enum parameter is left
        /// alone, which is what keeps this from perturbing overload resolution — the
        /// overload-probe spelling must stay the ENUM, because the probe synthesizes C# that
        /// has to compile and <c>File.Open(a0, System.Int32)</c> is CS1503.</para>
        ///
        /// <para>⛔ Enum VARIABLES are deliberately out of scope. Only a member ACCESS has a
        /// value the native boundary can produce at compile time; an enum-typed local or
        /// expression is a .NET handle here, and folding one would put a <c>NetRef</c> into an
        /// <c>int32_t</c> slot — a wrong value, not a compile error.</para>
        /// </summary>
        private bool TryFoldNetEnumArgument(
            ExpressionNode argument, string parameterTypeFullName,
            out object value, out TypeInfo type)
        {
            value = null;
            type = null;

            if (string.IsNullOrEmpty(parameterTypeFullName)) return false;
            if (!TryTypeNetEnumArgument(argument, out var enumFullName)) return false;
            if (!string.Equals(enumFullName, parameterTypeFullName, StringComparison.Ordinal))
                return false;

            var access = (MemberAccessExpressionNode)argument;
            var constant = NetResolver().EnumMemberConstant(enumFullName, access.MemberName);
            if (constant == null) return false;

            var underlying = NetResolver().EnumUnderlyingTypeFullName(enumFullName);
            if (underlying == null) return false;
            if (!NetMarshalTable.TryGetBasicLangSpelling(underlying, out var spelling)) return false;

            var resolved = ResolveNetTypeName(spelling);
            if (resolved == null) return false;

            value = constant;
            type = resolved;
            return true;
        }

        /// <summary>
        /// P2a-2 Task 7a — the BasicLang <see cref="TypeInfo"/> a resolved member's RESULT
        /// produces natively, or null when the result has no representation the lowering can
        /// type (the caller then keeps its existing Object typing, and the lowering refuses
        /// the shape rather than emitting unsound C++). Three arms:
        /// §8.3/§6.4 by-value rows via <see cref="NetMarshalTable.TryGetBasicLangSpelling"/>
        /// (this is what lifts the flip's documented Object-degrade — <c>Dim ok =
        /// r.IsMatch("x")</c> types Boolean); <c>System.Void</c>; and ManagedOwned registry
        /// names by their short spelling, so <c>MapType</c>'s NetRef arm fires for
        /// <c>Dim r2 = ...ReturnsARegex()</c> exactly as it does for <c>Dim r2 As Regex</c>.
        /// </summary>
        private TypeInfo NetMemberResultTypeInfo(NetMemberDescriptor member)
        {
            var fullName = member?.TypeFullName;
            if (string.IsNullOrEmpty(fullName)) return null;

            if (string.Equals(fullName, "System.Void", StringComparison.Ordinal))
                return _typeManager.VoidType;

            if (NetMarshalTable.TryGetBasicLangSpelling(fullName, out var basicLangName))
                return ResolveNetTypeName(basicLangName);

            if (BoundaryTypeRegistry.Categorize(fullName) == BoundaryTypeCategory.ManagedOwned)
            {
                var lastDot = fullName.LastIndexOf('.');
                return new TypeInfo(
                    lastDot >= 0 ? fullName.Substring(lastDot + 1) : fullName, TypeKind.Class);
            }

            // P2a-2 Task 9 (spec §8.5/§8.3) — the HANDLE row, which is what lifts the flip's
            // "Consuming arbitrary .NET objects lands with §8.5" refusal. Everything §8.3 does
            // not give a by-value row is an opaque handle, so `Dim a = obj.GetValues()` keeps
            // the handle (§8.6's representation table, row 1) instead of degrading to Object and
            // refusing at codegen.
            return NetHandleResultTypeInfo(fullName);
        }

        /// <summary>
        /// P2a-2 Task 9 (spec §8.5), review item 1 — the synthesized <c>get_Length</c> accessor
        /// for <c>arr.Length</c> on a HANDLE-represented .NET array, or null for every other
        /// receiver/member pair.
        ///
        /// <para><b>Why there is nothing to look up.</b> A .NET array declares no members in
        /// metadata — that is the whole reason §8.5 synthesizes its accessors — so the member
        /// probe records no annotation for <c>arr.Length</c> and <c>IRBuilder</c> has nothing to
        /// stamp. Without this the access fell through to <c>CppCodeGenerator</c>'s
        /// name/<c>Kind</c>-keyed <c>.Length</c> arm, which is exactly the by-name decision §8.5
        /// forbids: a handle <c>System.String[]</c> is <c>TypeInfo(Name: "String", Kind: Array)</c>,
        /// so BOTH that arm's branches claimed it and emitted <c>.length()</c>/<c>.size()</c> on
        /// a <c>BasicLang::NetRef</c>.</para>
        ///
        /// <para>Multi-dimensional arrays answer null deliberately: §8.5 v1 is one-dimensional,
        /// and <c>Length</c> on a rank-2 array is the FLATTENED count, which is not what the
        /// synthesized one-index accessors describe.</para>
        /// </summary>
        internal NetMemberDescriptor NetArrayLengthFor(TypeInfo receiverType, string memberName)
        {
            var fullName = receiverType?.NetHandleTypeFullName;
            if (string.IsNullOrEmpty(fullName)) return null;
            if (!fullName.EndsWith("[]", StringComparison.Ordinal)) return null;
            if (!string.Equals(memberName, "Length", StringComparison.OrdinalIgnoreCase)) return null;

            var element = fullName.Substring(0, fullName.Length - 2);
            if (element.EndsWith("]", StringComparison.Ordinal)) return null;
            return NetAccessorSynthesis.ArrayLengthFor(element);
        }

        /// <summary>
        /// P2a-2 Task 9 (spec §8.5) — the indexer accessor a <c>coll(i)</c> READ (or, with
        /// <paramref name="forWrite"/>, a <c>coll(i) = v</c> WRITE) on a HANDLE-represented .NET
        /// collection lowers to, or null when the receiver is not one / declares no usable
        /// indexer. Read by <c>IRBuilder</c>, which stamps it onto the produced
        /// <c>IRIndexerAccess</c>/<c>IRIndexerStore</c>.
        ///
        /// <para><b>An ARRAY is SYNTHESIZED, never resolved</b> — §8.5: .NET arrays expose no
        /// indexer in metadata at all, and <c>Array.GetValue(int)</c> is not a fallback because
        /// it returns <c>Object</c>, which is permanently <c>Rejected</c>. Everything else goes
        /// through the resolver's CONSTRUCTED indexer, so a <c>List(Of Integer)</c> element
        /// arrives as <c>System.Int32</c> rather than the definition's open <c>T</c>.</para>
        ///
        /// <para>Internal, and answered from the analyzer rather than re-derived in
        /// <c>IRBuilder</c>, for the reason every other §8.5/§7 answer is: the analyzer holds the
        /// resolver, and two derivations of one descriptor drift into two different mangled
        /// export names — a §12.4 slots-≡-exports break by construction.</para>
        /// </summary>
        internal NetMemberDescriptor NetIndexerFor(TypeInfo collectionType, bool forWrite)
        {
            var fullName = collectionType?.NetHandleTypeFullName;
            if (string.IsNullOrEmpty(fullName)) return null;

            if (fullName.EndsWith("[]", StringComparison.Ordinal))
            {
                var element = fullName.Substring(0, fullName.Length - 2);
                if (element.EndsWith("]", StringComparison.Ordinal)) return null;
                return forWrite
                    ? NetAccessorSynthesis.ArraySetFor(element)
                    : NetAccessorSynthesis.ArrayGetFor(element);
            }

            var indexer = NetResolver()?.ConstructedIndexer(fullName);
            if (indexer == null) return null;

            // The WRITE half is the synthesized set_Item(index…, value); HasSynthesizableSetter
            // is the one shared predicate (it also gates the analyzer's read-only refusal, which
            // is what keeps a write to a get-only indexer a positioned BL6017 rather than a
            // CS0200 in generated C# after the ~27 s AOT publish).
            if (!forWrite) return indexer;
            if (!indexer.IsSettable || !NetAccessorSynthesis.HasSynthesizableSetter(indexer))
                return null;
            return NetAccessorSynthesis.SetterFor(indexer);
        }

        /// <summary>
        /// P2a-2 Task 9 (spec §8.5) — resolves the enumeration protocol for a <c>For Each</c>
        /// over a HANDLE-represented .NET collection, records the four interface members for
        /// <c>IRBuilder</c>, and replaces <paramref name="elementType"/> with the CONSTRUCTED
        /// element type. Returns false (and reports BL6019 on the native path) when the receiver
        /// implements no generic <c>IEnumerable</c>.
        ///
        /// <para><b>Through <c>IEnumerable&lt;T&gt;</c>, never a concrete
        /// <c>GetEnumerator()</c>.</b> §8.5: for <c>List&lt;T&gt;</c>,
        /// <c>Dictionary&lt;K,V&gt;</c>, <c>HashSet&lt;T&gt;</c> and
        /// <c>ImmutableArray&lt;T&gt;</c> the concrete enumerator is a MUTABLE STRUCT, and
        /// boxing one into a handle makes <c>MoveNext</c> mutate a temporary — an infinite loop
        /// with no diagnostic. "A type with only a struct enumerator and no <c>IEnumerable</c>
        /// is BL6019", which is exactly what
        /// <see cref="NetTypeResolver.EnumerableElementTypeName"/> answering null produces
        /// here.</para>
        ///
        /// <para><b>This is the symbol-carrying seam's one consumer.</b> The element type is a
        /// property of the CONSTRUCTION (<c>List&lt;System.Int32&gt;</c> ⇒ <c>System.Int32</c>),
        /// and every by-name door in the resolver answers with the DEFINITION, where it is the
        /// open <c>T</c>. See <see cref="NetTypeResolver.ConstructedTypeSymbol"/>.</para>
        /// </summary>
        private bool ProbeNetEnumeration(
            ForEachLoopNode node, TypeInfo collectionType, ref TypeInfo elementType)
        {
            var receiverFullName = collectionType.NetHandleTypeFullName;
            var resolver = NetResolver();
            var elementFullName = resolver?.EnumerableElementTypeName(receiverFullName);

            if (string.IsNullOrEmpty(elementFullName))
            {
                NetErrorNativeOnly("BL6019",
                    $"'For Each' cannot iterate '{receiverFullName}' at the native boundary: it "
                    + "implements no IEnumerable(Of T). §8.5 drives every managed enumeration "
                    + "through IEnumerable(Of T)/IEnumerator(Of T) — a type that offers only a "
                    + "struct-returning GetEnumerator() cannot be iterated, because a boxed "
                    + "mutable-struct enumerator would loop forever rather than fail. Call a "
                    + "member that returns an IEnumerable(Of T) instead.",
                    node.Line, node.Column);
                return false;
            }

            var element = NetElementTypeInfo(elementFullName);
            if (element == null)
            {
                NetErrorNativeOnly("BL6019",
                    $"'For Each' over '{receiverFullName}' binds elements of type "
                    + $"'{elementFullName}', which has no representation at the native boundary "
                    + "(spec §8.3). System.Object, a ref struct, a pointer and an open generic "
                    + "can never cross.",
                    node.Line, node.Column);
                return false;
            }

            elementType = element;
            _netAnnotations.RecordNetEnumeration(node, new Compiler.IR.IRNetEnumeration(
                NetAccessorSynthesis.EnumerableGetEnumeratorFor(elementFullName),
                NetAccessorSynthesis.EnumeratorMoveNext(),
                NetAccessorSynthesis.EnumeratorCurrentFor(elementFullName),
                NetAccessorSynthesis.EnumeratorDispose()));
            return true;
        }

        /// <summary>
        /// P2a-2 Task 9 — the BasicLang <see cref="TypeInfo"/> for a .NET value that crosses as
        /// an opaque HANDLE (§8.3's reference-type row plus "other non-<c>ref</c> value types →
        /// handle (boxed)"), or null when <paramref name="fullName"/> is one of the shapes §8.3
        /// cannot carry at all.
        ///
        /// <para><b>The admissibility test mirrors
        /// <c>NetSurfaceCollector.FirstUnmarshalable</c> deliberately</b>, from the one side that
        /// can only see a NAME: <c>System.Object</c> is permanently <c>Rejected</c> (void*
        /// erasure is unsound), a <c>ref struct</c> cannot be boxed at all
        /// (<c>GCHandle.Alloc</c> has nothing to take), a pointer has no handle, and an OPEN
        /// generic cannot be spelled in a monomorphic C export. Admitting one here would type a
        /// local as a handle the collector will never mint an export for, turning a positioned
        /// analyzer answer into a positionless codegen refusal.</para>
        ///
        /// <para><b>The <c>Name</c> is deliberately the ordinary short spelling</b> — a
        /// <c>List&lt;System.Int32&gt;</c> result is named <c>"List"</c>, a
        /// <c>System.Int32[]</c> result is <see cref="TypeKind.Array"/> with an element type —
        /// because that is what the rest of the analyzer, the LSP and diagnostics want to show.
        /// It is precisely why the decision must NOT be made by name downstream: those are the
        /// two spellings <c>CppCodeGenerator</c> lowers to a native <c>shared_ptr</c> collection
        /// and a <c>std::vector</c>. <see cref="TypeInfo.NetHandleTypeFullName"/> is the marker
        /// that overrides both, and the three mapping sites test it first.</para>
        /// </summary>
        private TypeInfo NetHandleResultTypeInfo(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return null;
            if (fullName.IndexOf('*') >= 0) return null;          // pointer / function pointer
            if (fullName.IndexOf('`') >= 0) return null;          // raw metadata spelling — not ours

            // An ARRAY is judged by its ELEMENT: an array of an unmarshalable element would hand
            // out handles no export can ever consume (FirstUnmarshalable's own rule).
            if (fullName.EndsWith("[]", StringComparison.Ordinal))
            {
                var elementFullName = fullName.Substring(0, fullName.Length - 2);
                if (elementFullName.EndsWith("]", StringComparison.Ordinal))
                    return null;                                  // rank > 1 / jagged: §8.5 v1 is 1-D
                var element = NetElementTypeInfo(elementFullName);
                if (element == null) return null;

                // Through the PRODUCTION array factory, not hand-rolled (P2a-2 Task 10). Task 9
                // built this TypeInfo directly and named it after the ELEMENT ("Byte"), while
                // every declared BasicLang array is named by _typeManager.CreateArrayType
                // ("Byte[]"). TypeInfo.Equals compares Name, so the two spellings made a handle
                // array and a native array of the same element NON-equal — and §8.6 row 2
                // (`Dim a() As Byte = obj.GetValues()`) failed semantic analysis with "cannot
                // assign value of type 'Byte' to variable of type 'Byte[]'" before any lowering
                // could run. Identity comes from the factory; the MARKER below is the only thing
                // that distinguishes the two representations, which is the §8.5 rule restated.
                var arrayType = _typeManager.CreateArrayType(element, rank: 1);
                arrayType.NetHandleTypeFullName = fullName;
                return arrayType;
            }

            var category = BoundaryTypeRegistry.Categorize(ShortNetName(fullName));
            if (category == BoundaryTypeCategory.Rejected
                || category == BoundaryTypeCategory.NativeOwned
                || category == BoundaryTypeCategory.Bridged)
            {
                // Rejected is §8.3's permanent no; the other two are natively represented and
                // reach their own arms (NetMarshalTable above, or a native lowering) — a handle
                // for one of them is §6.4's "a native value must never become a handle".
                return null;
            }

            var resolver = NetResolver();
            if (resolver == null) return null;

            var lookup = resolver.ResolveTypeDetailed(fullName);
            if (lookup.Outcome != NetTypeLookupOutcome.Resolved || lookup.Type == null) return null;
            if (!lookup.Type.IsPublic) return null;               // CS0122 in the generated shim
            if (resolver.IsRefLikeType(fullName)) return null;    // §8.3: cannot be boxed

            var handle = new TypeInfo(ShortNetName(fullName), TypeKind.Class)
            {
                NetHandleTypeFullName = fullName,
            };
            return handle;
        }

        /// <summary>
        /// The BasicLang element type for a handle-represented .NET array: a §8.3 by-value row
        /// keeps its native spelling (an <c>Int32()</c> element is <c>Integer</c>), anything else
        /// recurses through <see cref="NetHandleResultTypeInfo"/> and becomes a nested handle.
        /// </summary>
        /// <summary>
        /// P2a-2 Task 9 — <see cref="NetElementTypeInfo"/> as an <c>IRBuilder</c> seam. The
        /// destination of a §8.5 indexer READ must be typed from the DESCRIPTOR's result type,
        /// not from whatever the legacy element inference produced: an <c>Object</c>-typed
        /// destination lowers to <c>void*</c>, and assigning an <c>int32_t</c> proxy result into
        /// it is invalid C++. Answered here so the one admissibility rule (§8.3's rows, then the
        /// handle row) is applied in exactly one place.
        /// </summary>
        internal TypeInfo NetTypeInfoForResult(string netTypeFullName) =>
            NetElementTypeInfo(netTypeFullName);

        private TypeInfo NetElementTypeInfo(string elementFullName)
        {
            if (NetMarshalTable.TryGetBasicLangSpelling(elementFullName, out var basicLangName))
                return ResolveNetTypeName(basicLangName);
            return NetHandleResultTypeInfo(elementFullName);
        }

        /// <summary>
        /// The last dotted segment of a .NET full name, ignoring anything inside a type-argument
        /// list — <c>System.Collections.Generic.List&lt;System.Int32&gt;</c> is <c>"List"</c>, not
        /// <c>"Int32&gt;"</c>. Splitting on the last raw '.' is the bug this avoids.
        /// </summary>
        internal static string ShortNetName(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return fullName;

            // Erase every type-argument list first: a '.' inside one belongs to an ARGUMENT's
            // namespace, not to this name's own qualification. Splitting on the last raw '.'
            // answers "Int32>" for List<System.Int32>, which is the bug this exists to avoid.
            var bare = new System.Text.StringBuilder(fullName.Length);
            var depth = 0;
            foreach (var c in fullName)
            {
                if (c == '<') { depth++; continue; }
                if (c == '>') { if (depth > 0) depth--; continue; }
                if (depth == 0) bare.Append(c);
            }

            var text = bare.ToString();
            var lastDot = text.LastIndexOf('.');
            return lastDot >= 0 ? text.Substring(lastDot + 1) : text;
        }

        /// <summary>
        /// True when the metadata full name resolves as a <c>ref struct</c> — §8.3's
        /// permanently-unmarshalable row. See <see cref="NetTypeResolver.IsRefLikeType"/> for
        /// why it is structural rather than a gap.
        /// </summary>
        private bool IsNetRefLikeTypeName(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return false;
            var resolver = NetResolver();
            return resolver != null && resolver.IsRefLikeType(fullName);
        }

        /// <summary>True when the metadata full name resolves as a .NET enum.</summary>
        private bool IsNetEnumTypeName(string fullName) =>
            NetEnumUnderlyingTypeFullName(fullName) != null;

        /// <summary>
        /// §8.3's enum row, as a capability: the metadata full name of an enum's UNDERLYING
        /// integral type (<c>System.Int32</c> for <c>System.IO.FileMode</c>), or null when
        /// <paramref name="fullName"/> is not a resolvable .NET enum.
        ///
        /// <para>Neither emitter can recover this from a type NAME — which is precisely why
        /// enum-typed parameters had no wire form and refused — so the analyzer, which holds
        /// the resolver, answers it and it travels on the descriptor. Also the enum-ness
        /// predicate itself (<see cref="IsNetEnumTypeName"/>), so "is it an enum" and "what
        /// does it cross as" can never disagree.</para>
        /// </summary>
        private string NetEnumUnderlyingTypeFullName(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return null;
            var resolver = NetResolver();
            if (resolver == null) return null;
            var lookup = resolver.ResolveTypeDetailed(fullName);
            if (lookup.Outcome != NetTypeLookupOutcome.Resolved
                || lookup.Type?.Kind != NetTypeCategory.Enum)
            {
                return null;
            }
            return resolver.EnumUnderlyingTypeFullName(fullName);
        }

        /// <summary>
        /// A finding that exists only where it blocks lowering: reported (as the flip's native
        /// ERROR) on the native path, SILENT on the C# path — unlike <see cref="NetWarning"/>'s
        /// warning row, because these shapes are perfectly compilable C# (§6.3's permissive row)
        /// and a manufactured warning there would be pure noise.
        /// </summary>
        private void NetErrorNativeOnly(string code, string message, int line, int column)
        {
            if (!_netNativeBackend) return;
            NetWarning(code, message, line, column);
        }

        /// <summary>
        /// P2a-2 Task 7b (the Task-7a handoff): refuses <c>x.Prop = v</c> when <c>Prop</c> is a
        /// resolved .NET property or field with no usable setter.
        ///
        /// <para><b>What this moves earlier.</b> <c>IRBuilder</c> stamps such a write with
        /// <see cref="NetAccessorSynthesis.SetterFor"/>'s synthesized <c>set_X</c> descriptor —
        /// which for a read-only member names a method that does not exist. The surface collector
        /// then mints a proxy slot and a shim export for it, the generated <c>Exports.g.cs</c>
        /// spells <c>target.Prop = value</c>, and <c>csc</c> rejects it (CS0200) — AFTER the ~27 s
        /// AOT publish, in a file under <c>obj/gen/shim</c>, with no BasicLang line anywhere in
        /// the message. Here it is a positioned BL6017 before phase 4 emits anything.</para>
        ///
        /// <para><b>Native-only, like every other lowering-blocking finding.</b> The C# backend
        /// compiles the same source into C# where <c>csc</c> reports CS0200 at the user's own line
        /// — a manufactured warning there would be noise (§6.3's permissive row).</para>
        ///
        /// <para>⚠ #222: a property with NO setter at all is also VB's own BC30526, which
        /// <see cref="CheckPropertyWrite"/> reports on EVERY backend from the same descriptor
        /// (<see cref="NetMemberDescriptor.IsGetOnly"/>) — a language rule, not a lowering limit,
        /// so it is not this finding's to keep native-only. This finding stays as it was: it is
        /// the native backend's own fact (there is no setter export to generate), it also covers
        /// what BC30526 does not — a non-public or <c>init</c> setter and a read-only field — and
        /// on a get-only property the native build reports both.</para>
        ///
        /// <para><b>BL6017, not a new code.</b> §11.4 reads it as ".NET member not found / no
        /// matching overload", and the member this write needs — the setter — is exactly what does
        /// not exist. A read of the same property is perfectly legal, which is why the finding
        /// belongs to the ASSIGNMENT and not to <see cref="ProbeNetMemberAccess"/>.</para>
        /// </summary>
        private void RefuseWriteToUnsettableNetMember(ExpressionNode target, int line, int column)
        {
            if (!_netNativeBackend) return;
            if (target is not MemberAccessExpressionNode memberAccess) return;
            if (!_netAnnotations.ResolvedMembers.TryGetValue(memberAccess, out var annotation)) return;

            var member = annotation.Member;
            if (!annotation.Exact) return;
            // The SAME predicate IRBuilder uses before stamping the synthesized set_X and
            // NetAstAnnotations uses before attributing it — one copy, in NetAccessorSynthesis.
            // Its Parameters.Count == 0 clause is the indexer refusal (§8.5 / Task 9), and this
            // is the copy whose omission would re-open the CS0200-after-27s failure.
            if (!NetAccessorSynthesis.HasSynthesizableSetter(member)) return;
            if (member.IsSettable) return;

            NetErrorNativeOnly("BL6017",
                $"'{member.DeclaringTypeFullName}.{member.Name}' cannot be assigned: the .NET "
                // "non-init" is not pedantry: NetTypeResolver.IsSettable answers false for THREE
                // shapes — no setter, a non-public setter, and an `init`-only one — and an init
                // property HAS a visible setter. Saying "no public setter" about it sends the user
                // looking for something that is right there in the metadata.
                + (member.Kind == NetMemberCategory.Property
                    ? "property has no public, non-init setter"
                    : "field is read-only")
                + ". A native (BL+C++) project reaches .NET members through generated accessor "
                + "exports, and there is no setter export to generate. Read the member instead, or "
                + "use a method/constructor that sets it.",
                line, column);
        }

        /// <summary>
        /// §6.5's admissible argument set — §8.3's rows plus §6.4's conversion pairs — projected
        /// onto C# type spellings (<c>ResolveOverload</c>'s argument grammar). The projection
        /// itself LIVES in <see cref="Net.NetMarshalTable"/> (P2a-2 Task 7a's lift: the call
        /// lowering consumes the same table instead of re-deriving §8.3); this wrapper injects
        /// the two judgments only the analyzer can make — user-declared-type lookup and
        /// namespace-contextual .NET name resolution. False means "do not ask":
        /// <paramref name="isUserDefined"/> distinguishes the BL6019 case (a user-declared
        /// class/structure/interface) from the silent leave-name-only cases.
        /// </summary>
        private bool TryMapNetArgumentType(TypeInfo type, out string spelling, out bool isUserDefined) =>
            NetMarshalTable.TryMapArgumentType(type, NetTypeEnv, out spelling, out isUserDefined);

        /// <summary>
        /// The three capabilities <see cref="NetMarshalTable"/>'s projection needs from this
        /// analyzer, built ONCE (P2a-2 Task-8 Step 0, M2). Lazily, not in the constructor: the
        /// three delegates capture <c>this</c> and every compilation that never touches .NET —
        /// which is all of them without a <c>NetResolverFactory</c> — must not pay for them.
        /// </summary>
        private NetTypeEnvironment? _netTypeEnvironment;

        private NetTypeEnvironment NetTypeEnv =>
            _netTypeEnvironment ??= new NetTypeEnvironment(
                IsUserDefinedTypeName, ResolveNetType, NetEnumUnderlyingTypeFullName);

        /// <summary>True for the `Nothing` literal (§6.5: participates as a null literal).</summary>
        private static bool IsNothingLiteral(ExpressionNode node) =>
            node is LiteralExpressionNode literal && literal.LiteralType == TokenType.Nothing;

        /// <summary>
        /// True when <paramref name="name"/> denotes a BasicLang-declared class / structure /
        /// interface — in scope (the CLI channel), in the GLOBAL scope (the sibling-unit
        /// channel, consulted separately because scope lookup is case-insensitive and a local
        /// variable can shadow a type name — <c>Dim player As New Player(...)</c>), or in the
        /// project symbol table (the LSP channel). Used to keep user types out of metadata
        /// resolution — probes must never judge a name the project itself declares.
        /// </summary>
        private bool IsUserDefinedTypeName(string name)
        {
            static bool IsTypeSymbol(Symbol symbol) =>
                symbol != null &&
                (symbol.Kind == SymbolKind.Class || symbol.Kind == SymbolKind.Structure ||
                 symbol.Kind == SymbolKind.Interface || symbol.Kind == SymbolKind.Type);

            if (IsTypeSymbol(_currentScope?.Resolve(name))) return true;
            if (IsTypeSymbol(GlobalScope?.Resolve(name))) return true;
            return ResolveProjectSymbolType(name) != null;
        }

        /// <summary>
        /// BL6024 (spec §15.5 decision / §14.13): a .NET-annotated call inside a generic
        /// BasicLang body, NATIVE PATH ONLY — BasicLang generics emit real C++ templates, so the
        /// set of .NET instantiations cannot be enumerated at phase 3 and no proxy can be
        /// generated for the call. A build ERROR since the P2a-2 flip (native-only, so
        /// <see cref="NetWarning"/>'s severity split always answers error here).
        /// Fired wherever an annotation is recorded; <see cref="NetWarning"/>'s de-dup keeps one
        /// finding per site. The CONSTRUCTOR half is
        /// <see cref="ProbeNetConstructorInGenericBody"/>.
        /// </summary>
        private void WarnNetCallInGenericBody(string typeFullName, string memberName, int line, int column)
        {
            if (!_netNativeBackend) return;
            if (!IsInsideGenericBody()) return;

            NetWarning("BL6024",
                $"'{typeFullName}.{memberName}' is called inside a generic BasicLang body. "
                + "BasicLang generics compile to real C++ templates, so .NET instantiations "
                + "cannot be enumerated at build time — .NET member calls are not supported "
                + "inside generic bodies on the native backend (spec §14.13). Move the call to a "
                + "non-generic method.",
                line, column);
        }

        /// <summary>
        /// P2a-2 Task 5, Flag 2: BL6024's CONSTRUCTOR half. Pre-flip, `New Regex(...)` inside
        /// a generic body was covered by the checker's IRNewObject rejection (Regex was
        /// Rejected); the flip removes that rejection, and <see cref="WarnNetCallInGenericBody"/>
        /// fires only on member-access annotations — so without this probe a ManagedOwned (or
        /// any resolved-.NET) construction inside a BL generic body would hand Task 7a a .NET
        /// call inside a C++ template. Same trigger discipline as the type-reference probe:
        /// claimed names, user-defined types, foreign types and NativeOwned/Bridged registry
        /// names are never judged; an unresolvable name is silent here (the type-reference
        /// probe owns BL6016). Native path only, like the member half.
        /// </summary>
        private void ProbeNetConstructorInGenericBody(TypeInfo type, int line, int column)
        {
            if (_netResolverFactory == null) return;
            if (!_netNativeBackend) return;
            var name = type?.Name;
            if (string.IsNullOrEmpty(name)) return;
            if (name.IndexOf("::", StringComparison.Ordinal) >= 0) return;   // foreign C++
            if (!IsInsideGenericBody()) return;

            var genericCount = type.GenericArguments?.Count ?? 0;
            if (NetClaimPredicate.IsClaimedTypeName(name, genericCount)) return;
            if (IsUserDefinedTypeName(name)) return;

            // The 12 CppExceptionTypes names lower NATIVELY (`Throw New ArgumentException(x)`
            // → std::runtime_error, no proxy, template-safe) — judging them would put a
            // false BUILD BREAK on a valid generic body. Same exemption CheckType grants.
            if (BasicLang.Compiler.CodeGen.CPlusPlus.CppExceptionTypes.IsNetException(name)) return;

            var category = BoundaryTypeRegistry.Categorize(name);
            if (category == BoundaryTypeCategory.NativeOwned
                || category == BoundaryTypeCategory.Bridged)
            {
                return;   // native constructions — legal in a template
            }

            string fullName = null;
            if (category != BoundaryTypeCategory.ManagedOwned
                && ResolveNetType(name, genericCount, out fullName) != NetTypeLookupOutcome.Resolved)
            {
                return;
            }

            NetWarning("BL6024",
                $"'New {fullName ?? name}' constructs a .NET object inside a generic BasicLang "
                + "body. BasicLang generics compile to real C++ templates, so .NET "
                + "instantiations cannot be enumerated at build time — .NET constructions are "
                + "not supported inside generic bodies on the native backend (spec §14.13). "
                + "Move the construction to a non-generic method.",
                line, column);
        }

        /// <summary>
        /// P2a-2 Task 7a — the CONSTRUCTOR half of strict resolution: <c>New X(args)</c> on a
        /// resolved .NET type is judged by real C# overload resolution
        /// (<see cref="NetTypeResolver.ResolveOverload"/>, <see cref="NetCallForm.Constructor"/>)
        /// and the winner recorded EXACT against the ObjectCreation node, so
        /// <c>IRNewObject</c> can lower to the ctor proxy. Same trigger discipline as
        /// <see cref="ProbeNetConstructorInGenericBody"/>: claimed, user-defined, foreign and
        /// natively-owned names are never judged; an unresolvable name is silent here (the
        /// type-reference probe owns BL6016). Outcomes mirror the invocation probe:
        /// Ambiguous → BL6018, NoMatch → BL6017 with the argument types, argument typing via
        /// the shared <see cref="TryTypeNetCallArguments"/> rules (Nothing = null literal,
        /// enum member accesses, native errors for untypeable shapes).
        ///
        /// <para><b>The zero-argument VALUE-type construction is deliberately not judged</b> —
        /// <c>New SomeStruct()</c> has no metadata token to call (default(T), the
        /// <c>CandidateMembers</c>-documented consequence), so probing it would manufacture a
        /// BL6017 on a valid program.</para>
        /// </summary>
        private void ProbeNetConstruction(NewExpressionNode node, TypeInfo type)
        {
            if (_netResolverFactory == null) return;
            var name = type?.Name;
            if (string.IsNullOrEmpty(name)) return;
            if (name.IndexOf("::", StringComparison.Ordinal) >= 0) return;   // foreign C++

            var genericCount = type.GenericArguments?.Count ?? 0;
            if (NetClaimPredicate.IsClaimedTypeName(name, genericCount)) return;
            if (IsUserDefinedTypeName(name)) return;

            // The 12 CppExceptionTypes names lower NATIVELY (`Throw New ArgumentException(x)`
            // → std::runtime_error, no proxy) — same exemption the generic-body probe grants.
            if (BasicLang.Compiler.CodeGen.CPlusPlus.CppExceptionTypes.IsNetException(name)) return;

            var category = BoundaryTypeRegistry.Categorize(name);
            if (category == BoundaryTypeCategory.NativeOwned
                || category == BoundaryTypeCategory.Bridged)
            {
                return;   // native constructions
            }

            if (ResolveNetType(name, genericCount, out var fullName) != NetTypeLookupOutcome.Resolved)
                return;   // BL6016 belongs to the type-reference probe

            var resolver = NetResolver();
            if (resolver == null) return;
            var lookup = resolver.ResolveTypeDetailed(fullName);
            if (lookup.Outcome != NetTypeLookupOutcome.Resolved || lookup.Type == null) return;
            if (node.Arguments.Count == 0 && lookup.Type.Kind == NetTypeCategory.Struct)
                return;   // default(T) — no member exists to resolve against

            var target = "New " + fullName;
            var typeArguments = new List<string>();
            if (type.GenericArguments is { Count: > 0 } typeArgs)
            {
                foreach (var typeArg in typeArgs)
                {
                    if (!TryMapNetArgumentType(typeArg, out var argSpelling, out _))
                    {
                        NetErrorNativeOnly("BL6017",
                            $"'{target}': type argument '{typeArg?.Name}' has no .NET spelling "
                            + "the analyzer can present for overload resolution (spec §8.3/§6.4).",
                            node.Line, node.Column);
                        return;
                    }
                    typeArguments.Add(argSpelling);
                }
            }

            var arguments = TryTypeNetCallArguments(target, node.Arguments);
            if (arguments == null) return;

            var result = resolver.ResolveOverload(
                fullName, NetCallForm.Constructor, ".ctor", arguments, typeArguments);

            switch (result.Outcome)
            {
                case NetOverloadOutcome.Resolved:
                    if (ReportUnlowerableWinnerParameters(
                            target, result.Member, node.Arguments, node.Line, node.Column))
                        break;   // native error reported — no trusted record for codegen
                    _netAnnotations.RecordResolvedMember(node, result.Member, exact: true);
                    break;

                case NetOverloadOutcome.Ambiguous:
                    NetWarning("BL6018",
                        $"'{target}({string.Join(", ", arguments)})' is ambiguous between "
                        + "multiple constructors. Cast the arguments to select one overload "
                        + "explicitly.",
                        node.Line, node.Column);
                    break;

                case NetOverloadOutcome.NoMatch:
                    NetWarning("BL6017",
                        $"'{fullName}' has no accessible constructor matching the argument "
                        + $"types ({string.Join(", ", arguments)}).",
                        node.Line, node.Column);
                    break;

                // TypeUnavailable: unreachable — the type resolved two gates above; if a race
                // ever surfaces it, the type-reference probe owns the report.
            }
        }

        /// <summary>
        /// True when any enclosing scope declares a type parameter — a generic function/sub, or
        /// any body nested inside a generic class.
        /// </summary>
        private bool IsInsideGenericBody()
        {
            for (var scope = _currentScope; scope != null; scope = scope.Parent)
            {
                foreach (var symbol in scope.Symbols.Values)
                {
                    if (symbol.Kind == SymbolKind.TypeParameter)
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Spec §11.1's ladder-trigger completion (P2a-2 Task 4): a catch clause whose type name
        /// is OUTSIDE <c>CppExceptionTypes</c>' 12-name set but RESOLVES as a .NET exception type
        /// records the resolver-supplied fully-qualified name, which IRBuilder stamps onto the
        /// <c>IRCatchClause</c> so the C++ NetException ladder emits an arm for it. Without this,
        /// <c>Catch e As FileNotFoundException</c> silently binds to a later <c>Exception</c>
        /// clause. Recording only — no diagnostic; an unresolvable catch type already drew its
        /// BL6016 from the type-reference probe when the clause type was resolved.
        /// </summary>
        private void ProbeNetCatchClause(CatchClauseNode node)
        {
            if (_netResolverFactory == null) return;
            // NATIVE-ONLY: the recording's single consumer is the C++ NetException ladder.
            // On a C# build this probe's ResolveNetType call would be the unit's first — and
            // possibly only — resolver touch, paying the full ~170-assembly metadata read for
            // an annotation nothing reads.
            if (!_netNativeBackend) return;
            var name = node?.ExceptionType?.Name;
            if (string.IsNullOrEmpty(name)) return;
            if (name.IndexOf("::", StringComparison.Ordinal) >= 0) return;   // foreign C++
            if (BasicLang.Compiler.CodeGen.CPlusPlus.CppExceptionTypes.IsNetException(name)) return;
            if (IsUserDefinedTypeName(name)) return;   // a BL exception type never arrives managed

            var arity = node.ExceptionType.GenericArguments?.Count ?? 0;
            if (ResolveNetType(name, arity, out var fullName) != NetTypeLookupOutcome.Resolved)
                return;
            var resolver = NetResolver();
            if (resolver == null || !resolver.IsExceptionType(fullName)) return;

            _netAnnotations.RecordResolvedExceptionType(node, fullName);
        }

        #endregion

        /// <summary>
        /// Resolve a .NET type name string to a TypeInfo
        /// </summary>
        private TypeInfo ResolveNetTypeName(string netTypeName)
        {
            if (string.IsNullOrEmpty(netTypeName))
                return _typeManager.ObjectType;

            // Handle common type aliases
            switch (netTypeName.ToLowerInvariant())
            {
                case "string":
                case "system.string":
                    return _typeManager.StringType;
                case "int":
                case "int32":
                case "system.int32":
                case "integer":
                    return _typeManager.IntegerType;
                case "long":
                case "int64":
                case "system.int64":
                    return _typeManager.LongType;
                case "bool":
                case "boolean":
                case "system.boolean":
                    return _typeManager.BooleanType;
                case "double":
                case "system.double":
                    return _typeManager.DoubleType;
                case "single":
                case "float":
                case "system.single":
                    return _typeManager.SingleType;
                case "char":
                case "system.char":
                    return _typeManager.CharType;
                case "void":
                case "system.void":
                    return _typeManager.VoidType;
                case "object":
                case "system.object":
                    return _typeManager.ObjectType;
            }

            // Handle arrays
            if (netTypeName.EndsWith("[]"))
            {
                var elementTypeName = netTypeName.Substring(0, netTypeName.Length - 2);
                var elementType = ResolveNetTypeName(elementTypeName);
                return new TypeInfo(elementType.Name, TypeKind.Array) { ElementType = elementType };
            }

            // For other types, try to get or create
            var typeInfo = _typeManager.GetType(netTypeName);
            if (typeInfo != null)
                return typeInfo;

            // Create a synthetic type for .NET types
            return new TypeInfo(netTypeName, TypeKind.Class);
        }

        /// <summary>
        /// Get return type for common String methods
        /// </summary>
        private TypeInfo GetStringMethodReturnType(string methodName)
        {
            switch (methodName.ToLowerInvariant())
            {
                // Methods that return String
                case "trim":
                case "trimstart":
                case "trimend":
                case "toupper":
                case "tolower":
                case "toupperinvariant":
                case "tolowerinvariant":
                case "substring":
                case "replace":
                case "remove":
                case "insert":
                case "padleft":
                case "padright":
                case "normalize":
                case "tostring":
                case "concat":
                case "join":
                case "format":
                    return _typeManager.StringType;

                // Methods that return Int32
                case "length":
                case "indexof":
                case "lastindexof":
                case "compareto":
                case "gethashcode":
                    return _typeManager.IntegerType;

                // Methods that return Boolean
                case "startswith":
                case "endswith":
                case "contains":
                case "equals":
                case "isnullorempty":
                case "isnullorwhitespace":
                    return _typeManager.BooleanType;

                // Methods that return Char
                case "chars":
                    return _typeManager.CharType;

                // Methods that return String[]
                case "split":
                    return new TypeInfo("String", TypeKind.Array) { ElementType = _typeManager.StringType };

                // Methods that return Char[]
                case "tochararray":
                    return new TypeInfo("Char", TypeKind.Array) { ElementType = _typeManager.CharType };

                default:
                    return null;
            }
        }

        /// <summary>
        /// Get return type for common methods on other .NET types
        /// </summary>
        private TypeInfo GetCommonMethodReturnType(string typeName, string methodName)
        {
            var lowerTypeName = typeName.ToLowerInvariant();
            var lowerMethodName = methodName.ToLowerInvariant();

            // StringBuilder methods. NOTE: NativeBclSurface's StringBuilder
            // rows were copied IDENTICALLY from this table (spec §5) and the
            // surface is consulted FIRST in LookupNetTypeMember — keep the two
            // in agreement if either ever changes. This fallback stays for
            // callers that reach it without going through the surface.
            if (lowerTypeName == "stringbuilder" || lowerTypeName == "system.text.stringbuilder")
            {
                switch (lowerMethodName)
                {
                    case "append":
                    case "appendline":
                    case "appendformat":
                    case "insert":
                    case "remove":
                    case "replace":
                    case "clear":
                        return new TypeInfo("StringBuilder", TypeKind.Class);
                    case "tostring":
                        return _typeManager.StringType;
                    case "length":
                    case "capacity":
                        return _typeManager.IntegerType;
                }
            }

            // Concrete collection member return types (List/Dictionary/HashSet). These make
            // typed assignments faithful — e.g. `l.Add(x)` is Void (not Object, which would
            // otherwise force a bogus temp), `d.ContainsKey(k)` is Boolean, etc.
            if (lowerTypeName is "list" or "dictionary" or "hashset")
            {
                switch (lowerMethodName)
                {
                    case "add":
                        // List.Add / Dictionary.Add return Void; HashSet.Add returns Boolean.
                        return lowerTypeName == "hashset" ? _typeManager.BooleanType : _typeManager.VoidType;
                    case "clear":
                    case "insert":
                    case "removeat":
                        return _typeManager.VoidType;
                    // ⛔ Unlisted, List.Sort was Object, and the C++ backend stored its void
                    // result in a temp ("void value not ignored as it ought to be").
                    case "sort" when lowerTypeName == "list":
                        return _typeManager.VoidType;
                    case "count":
                    case "indexof":
                        return _typeManager.IntegerType;
                    case "contains":
                    case "containskey":
                    case "trygetvalue":
                        return _typeManager.BooleanType;
                    case "remove":
                        // List/Dictionary/HashSet Remove all return Boolean in .NET
                        // (List<T>.Remove and HashSet<T>.Remove return whether an element
                        // was removed; Dictionary<K,V>.Remove returns whether the key existed).
                        return _typeManager.BooleanType;
                }
            }

            // Common collection methods
            if (lowerMethodName == "count" || lowerMethodName == "length")
                return _typeManager.IntegerType;

            if (lowerMethodName == "tostring")
                return _typeManager.StringType;

            if (lowerMethodName == "equals" || lowerMethodName == "contains" ||
                lowerMethodName == "any" || lowerMethodName == "all")
                return _typeManager.BooleanType;

            return null;
        }

        /// <summary>
        /// Resolve the type of a member on a List/Dictionary/HashSet receiver, using the
        /// receiver's generic arguments where needed (Keys -> List(Of K), Values -> List(Of V)).
        /// Returns null when the receiver isn't a collection or the member isn't recognized,
        /// so the caller falls through to the generic .NET lookup.
        /// </summary>
        private TypeInfo ResolveCollectionMemberType(TypeInfo receiver, string memberName)
        {
            if (receiver?.Name == null) return null;
            var lowerType = receiver.Name.ToLowerInvariant();

            // #224: an IEnumerable(Of T) — what a query is — ended the usual ways. Without these the
            // result of `q.ToList()` was Object, and `l.Count` / `l(0)` on it failed to compile (C#) or
            // ran as a call of an Array (JavaScript).
            if (lowerType == "ienumerable" && receiver.GenericArguments?.Count == 1)
            {
                var element = receiver.GenericArguments[0];
                return memberName.ToLowerInvariant() switch
                {
                    "tolist" => MakeListOf(element),
                    "toarray" => _typeManager.CreateArrayType(element, 1),
                    "count" => _typeManager.IntegerType,
                    _ => null,
                };
            }

            if (lowerType is not ("list" or "dictionary" or "hashset")) return null;

            var lowerMember = memberName.ToLowerInvariant();
            var genArgs = receiver.GenericArguments;

            switch (lowerMember)
            {
                case "count":
                    return _typeManager.IntegerType;
                case "keys":
                    // Dictionary(Of K, V).Keys -> List(Of K)
                    if (lowerType == "dictionary" && genArgs != null && genArgs.Count >= 1)
                        return MakeListOf(genArgs[0]);
                    return null;
                case "values":
                    // Dictionary(Of K, V).Values -> List(Of V)
                    if (lowerType == "dictionary" && genArgs != null && genArgs.Count >= 2)
                        return MakeListOf(genArgs[1]);
                    return null;
                default:
                    return null;
            }
        }

        /// <summary>Build a List(Of element) TypeInfo carrying the element generic argument.</summary>
        private TypeInfo MakeListOf(TypeInfo element)
        {
            var listType = new TypeInfo("List", TypeKind.Class);
            listType.GenericArguments = new List<TypeInfo> { element };
            return listType;
        }

        /// <summary>
        /// First pass: Register all function/sub declarations to support forward references
        /// </summary>
        private void RegisterDeclarations(ProgramNode program)
        {
            // ⛔ Class TYPES first, and in their own sweep. A class declared after the code that
            // uses it did not merely lack members — `ResolveTypeName` fell through every user
            // channel to its .NET fallback and returned `new TypeInfo(name, TypeKind.Class)`, a
            // SYNTHETIC member-less type that is not the user's class at all. Measured:
            // `New Box(7 / 2)` with `Class Box` below the module saw `members=0`, so the
            // constructor arity check was skipped silently (`hasAnyConstructor` false — not even
            // an error) and the argument coercion had no parameter list to read. It emitted
            // `new Box((double)(7) / (double)(2))` — CS1503, a build that does not build — while
            // the identical program with the class first emitted the cast and ran.
            //
            // ⚠ A SEPARATE sweep from the members below, so that when a constructor signature is
            // registered every class type already exists and a class-typed parameter resolves to
            // the real class rather than degrading to Object.
            foreach (var decl in program.Declarations)
            {
                RegisterClassTypes(decl);
            }

            RecordExtensionMethods(program.Declarations);

            // ⛔ Then each class's BASE, before anything is analyzed. `BaseType` used to be set
            // only when Visit(ClassNode) reached the class body, so for a class declared BELOW
            // the code using it, `Dim a As Animal = New Dog()`, `Return New Dog()` from an
            // `As Animal` function, an argument and a field assignment were all refused
            // ("Cannot assign value of type 'Dog' to variable of type 'Animal'") — measured.
            foreach (var decl in program.Declarations)
            {
                RegisterClassBases(decl);
            }

            // ⛔ Class MEMBERS next, in their own sweep, because a class type with no members is
            // only half a forward reference. Measured on a class declared AFTER the module that
            // uses it, with a plain literal field: every member kind read as Object, so the temp
            // holding it was emitted `void* t1` on C++ (2 compile errors) and MSIL threw
            // `MissingFieldException: Field not found: 'Box.N'`. Field, method and PROPERTY all
            // three, identically — the class type existed, its Members did not.
            //
            // ⚠ AFTER the type sweep so a member typed by a sibling class resolves to the real
            // class, and BEFORE the signature sweep for the same reason a function's parameters
            // want it. Pass 2's Visit(ClassNode) overwrites every entry with the fully resolved
            // symbol, so this is a forward-reference stand-in and not a second source of truth.
            foreach (var decl in program.Declarations)
            {
                RegisterClassMemberSignatures(decl);
            }

            // Module-level variables and constants inside Module blocks, AFTER the class sweeps
            // so a class-typed one resolves to the real class. See _moduleMembers.
            foreach (var decl in program.Declarations)
            {
                RegisterModuleMemberDeclarations(decl, moduleName: null);
            }

            foreach (var decl in program.Declarations)
            {
                RegisterDeclaration(decl);
            }
        }

        /// <summary>
        /// Pass 1, sweep 3: record every <c>Dim</c>/<c>Const</c> declared directly inside a
        /// <c>Module</c> block, typed from its declaration. A file-scope declaration (no enclosing
        /// Module) is not recorded — it already lives in the global scope and resolves lexically.
        ///
        /// <para>⛔ Typed through <see cref="ResolveSiblingSignatureType"/>, NOT
        /// <see cref="ResolveTypeReference"/>. The first draft used the latter, and it FOLDS an
        /// array's declared size — in pass 1, before any <c>Const</c> exists in scope — so
        /// <c>Dim g(K) As Integer</c> inside a Module, with <c>K</c> a file-scope Const, reported
        /// "Array size must be a compile-time constant" and failed two previously-green C++
        /// array tests. The sibling resolver exists for exactly this: it resolves the element type
        /// and passes <c>report: false</c> for the dimensions. Pass 2 replaces this stand-in with
        /// the real, fully typed symbol regardless.</para>
        /// </summary>
        private void RegisterModuleMemberDeclarations(ASTNode node, string moduleName)
        {
            switch (node)
            {
                case ModuleNode module:
                    foreach (var member in module.Members)
                        RegisterModuleMemberDeclarations(member, module.Name);
                    break;
                case NamespaceNode ns:
                    foreach (var member in ns.Members)
                        RegisterModuleMemberDeclarations(member, moduleName);
                    break;
                case VariableDeclarationNode field when moduleName != null:
                    RecordModuleMember(new Symbol(field.Name, SymbolKind.Variable,
                        (field.IsAuto ? null : ResolveSiblingSignatureType(field.Type)) ?? _typeManager.ObjectType,
                        field.Line, field.Column)
                    {
                        Access = field.Access,
                        OwningModule = moduleName,
                        SourceModule = moduleName
                    });
                    break;
                case ConstantDeclarationNode constant when moduleName != null:
                    RecordModuleMember(new Symbol(constant.Name, SymbolKind.Constant,
                        SignatureTypeOfConstant(constant) ?? _typeManager.ObjectType,
                        constant.Line, constant.Column)
                    {
                        Access = constant.Access,
                        IsConstant = true,
                        OwningModule = moduleName,
                        SourceModule = moduleName
                    });
                    break;
            }
        }

        /// <summary>Last writer wins: pass 2's real symbol replaces pass 1's stand-in.</summary>
        private void RecordModuleMember(Symbol symbol)
        {
            if (symbol?.Name == null || string.IsNullOrEmpty(symbol.OwningModule)) return;
            if (!_moduleMembers.TryGetValue(symbol.OwningModule, out var members))
            {
                members = new Dictionary<string, Symbol>(StringComparer.OrdinalIgnoreCase);
                _moduleMembers[symbol.OwningModule] = members;
            }
            members[symbol.Name] = symbol;
        }

        /// <summary>Every procedure of this unit's Modules, whatever name another unit's holds in the
        /// global scope.</summary>
        internal IEnumerable<Symbol> ModuleProcedures => _moduleMembers.Values.SelectMany(m => m.Values).Where(IsProcedure);

        /// <summary>
        /// A bare name this unit took from another file, which the Modules of TWO other files
        /// declare: the global scope keeps whichever came first, so it is refused and has to be
        /// qualified, as within one file.
        /// </summary>
        private void RefuseNameTwoFilesDeclare(string name, Symbol resolved, int line, int column)
        {
            if (resolved is not { IsImported: true }
                || !(IsProcedure(resolved) || resolved.Kind is SymbolKind.Variable or SymbolKind.Constant)) return;
            if (EnclosingModuleName() is { } current && _moduleMembers.TryGetValue(current, out var own)
                && own.ContainsKey(name)) return;
            if (_currentScope.GetClassScope()?.ClassType?.ResolveMember(name) != null) return;

            var owners = _implicitImportUnits
                .SelectMany(u => u?.AST?.Declarations?.OfType<ModuleNode>() ?? Enumerable.Empty<ModuleNode>())
                .Where(m => m.Members.Any(d => DeclaresVisible(d, name)))
                .Select(m => m.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(o => o, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (owners.Count > 1)
            {
                // `Import A` says which one is meant.
                var imported = owners.Where(_writtenImports.Contains).ToList();
                if (imported.Count == 1 && (resolved.OwningModule ?? resolved.SourceModule) is { } owner
                    && owner.Equals(imported[0], StringComparison.OrdinalIgnoreCase)) return;
                Error($"'{name}' is ambiguous between modules '{string.Join("', '", owners)}'. Qualify it with the module name", line, column);
            }
        }

        private static bool DeclaresVisible(ASTNode declaration, string name)
        {
            (string Name, AccessModifier Access) declared = declaration switch
            {
                FunctionNode f => (f.Name, f.Access),
                SubroutineNode s => (s.Name, s.Access),
                VariableDeclarationNode v => (v.Name, v.Access),
                ConstantDeclarationNode c => (c.Name, c.Access),
                _ => (null, AccessModifier.Private),
            };
            return string.Equals(declared.Name, name, StringComparison.OrdinalIgnoreCase)
                   && declared.Access is AccessModifier.Public or AccessModifier.Friend;
        }

        /// <summary>
        /// Pass 2's half of the registration: a variable or constant declared directly in a
        /// Module scope is stamped with its owner and replaces the pass-1 stand-in.
        /// </summary>
        private void AttachOwningModule(Symbol symbol)
        {
            if (_currentScope?.Kind != ScopeKind.Module || string.IsNullOrEmpty(_currentScope.Name)) return;
            symbol.OwningModule = _currentScope.Name;
            symbol.SourceModule ??= _currentScope.Name;
            RecordModuleMember(symbol);
        }

        /// <summary>The <c>Module</c> block the current scope is inside, or null.</summary>
        private string EnclosingModuleName()
        {
            for (var s = _currentScope; s != null; s = s.Parent)
                if (s.Kind == ScopeKind.Module) return s.Name;
            return null;
        }

        private static bool IsVisibleOutsideItsModule(Symbol symbol) =>
            symbol.Access == AccessModifier.Public || symbol.Access == AccessModifier.Friend;

        /// <summary>
        /// <c>Module.Member</c> for a Module declared in THIS unit. Returns false when the module
        /// is not one of this unit's or has no such variable/constant, so the caller can go on to
        /// the cross-unit channels. A member that exists but is Private to another module is an
        /// error here rather than a fall-through: falling through is what typed it Object.
        /// </summary>
        private bool TryResolveModuleMember(string moduleName, string memberName, int line, int column, out Symbol symbol)
        {
            symbol = null;
            if (!_moduleMembers.TryGetValue(moduleName, out var members)
                || !members.TryGetValue(memberName, out var found)) return false;

            var sameModule = string.Equals(EnclosingModuleName(), found.OwningModule, StringComparison.OrdinalIgnoreCase);
            if (!sameModule && IsAccessChecked(found) && !IsVisibleOutsideItsModule(found))
            {
                Error($"'{found.Name}' is Private to module '{found.OwningModule}' and cannot be accessed from here", line, column);
            }
            symbol = found;
            return true;
        }

        /// <summary>
        /// <c>Module.Member</c> where <c>Module</c> is a Module BLOCK declared in ANOTHER unit of the
        /// project. Returns false when <paramref name="moduleName"/> is not such a Module, so the caller
        /// goes on as before. Returns true with a symbol when the member resolves, and true with a null
        /// symbol after reporting that the Module has no such member.
        ///
        /// <para>⛔ The cross-unit channels above find a unit by its FILE name, which is also the name
        /// of the implicit module a file's top-level code lives in. A Module block is named by its
        /// author: <c>Module Program</c> holding <c>Main</c> sits in <c>Main.bas</c> in every template,
        /// and <c>Program.Helper()</c> from a class in another file found no unit called Program, fell to
        /// the permissive path, and was lowered as an INSTANCE call on a phantom receiver —
        /// <c>ReferenceError: Program is not defined</c> on JavaScript, <c>C2065</c> on C++, <c>CS0103</c>
        /// on C#, from a build that reported success on the first. It worked when the file happened to
        /// share the Module's name, which is why the report did not reproduce for everyone.</para>
        ///
        /// <para>The declaring unit's AST is the authority on what the Module declares (both compile
        /// orders have it); a completed unit's exported symbol is preferred as the full-fidelity form,
        /// and a not-yet-compiled one's procedure gets a signature built from its declaration — never
        /// the global-scope flattening, which is first-wins across Modules. So is a Module's
        /// variable or constant with a declared type.</para>
        /// </summary>
        private bool TryResolveOtherUnitModuleBlockMember(string moduleName, string memberName, int line, int column,
            out Symbol symbol)
        {
            symbol = null;
            if (_moduleRegistry == null) return false;

            var moduleSymbol = GlobalScope.Resolve(moduleName);
            if (moduleSymbol == null || moduleSymbol.Kind != SymbolKind.Module || !moduleSymbol.IsImported) return false;

            var unit = FindModuleByName(moduleSymbol.SourceModule);
            if (unit == null || unit == _currentUnit || unit.AST?.Declarations == null) return false;

            var moduleNode = FindModuleBlock(unit.AST.Declarations, moduleName);
            if (moduleNode == null) return false;

            var declaration = moduleNode.Members.FirstOrDefault(m =>
                string.Equals(DeclaredName(m), memberName, StringComparison.OrdinalIgnoreCase));

            if (unit.IsComplete)
            {
                symbol = unit.ExportedSymbols.FirstOrDefault(s =>
                    string.Equals(s.Name, memberName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(s.OwningModule, moduleName, StringComparison.OrdinalIgnoreCase));
                if (symbol != null) return true;
            }

            if (declaration is FunctionNode || declaration is SubroutineNode)
            {
                symbol = BuildSiblingProcedureSignature(declaration, unit, applyDeclaredAccess: true, owningModule: moduleNode.Name);
                // Written QUALIFIED, so it is never mistaken for a bare self-call of a same-named
                // method of the calling class (the IR builder's guard for imports reached by bare name).
                symbol.IsImported = false;
                return true;
            }

            // A file compiled later exports nothing yet, but its declaration says all a use needs: the
            // type and the owner. Left to the permissive path, `M2.N = 5` stored a field on an object
            // called M2, which only C# happened to have.
            var (name, type, access, kind) = declaration switch
            {
                VariableDeclarationNode { IsAuto: false } v => (v.Name, v.Type, v.Access, SymbolKind.Variable),
                ConstantDeclarationNode c => (c.Name, c.Type, c.Access, SymbolKind.Constant),
                _ => (null, null, AccessModifier.Private, SymbolKind.Variable),
            };
            if (type != null && access is AccessModifier.Public or AccessModifier.Friend
                && ResolveSiblingSignatureType(type) is { } declaredType)
            {
                symbol = new Symbol(name, kind, declaredType, 0, 0)
                {
                    IsImported = true,
                    IsSiblingSignature = true,
                    SourceModule = unit.ModuleName,
                    OwningModule = moduleNode.Name,
                    Access = access,
                };
                return true;
            }

            if (declaration != null)
            {
                // A nested type, or a member with no declared type: unchanged.
                return false;
            }

            var memberNames = moduleNode.Members.Select(DeclaredName).Where(n => !string.IsNullOrEmpty(n)).ToList();
            var suggestion = GetSimilarIdentifierSuggestion(memberName, memberNames);
            var errorMsg = $"Module '{moduleNode.Name}' does not have a public member '{memberName}'";
            if (suggestion != null)
                errorMsg += $". Did you mean '{suggestion}'?";
            else if (memberNames.Count > 0 && memberNames.Count <= 5)
                errorMsg += $". Available members: {string.Join(", ", memberNames)}";
            Error(errorMsg, line, column);
            return true;
        }

        /// <summary>
        /// Records on <paramref name="classType"/> every member name <paramref name="classNode"/>
        /// declares, and its <c>Inherits</c> name (see <see cref="TypeInfo.DeclaredMemberNames"/>).
        /// Left null — "not known, stay permissive" — for an <c>Extern Class</c> (its members are the
        /// runtime's) and for a declaration holding a member this cannot name.
        /// </summary>
        private static void RecordDeclaredMembers(ClassNode classNode, TypeInfo classType)
        {
            if (classNode?.Members == null || classType == null || classNode.IsExtern) return;

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool Add(ASTNode member)
            {
                switch (member)
                {
                    case BlockNode block:
                        return block.Statements.All(s => Add(s));
                    case ConstructorNode:
                    case OperatorDeclarationNode:
                        return true;
                }
                var name = DeclaredName(member);
                if (string.IsNullOrEmpty(name)) return false;
                names.Add(name);
                return true;
            }

            if (!classNode.Members.All(Add)) return;
            classType.DeclaredMemberNames = names;
            classType.DeclaredBaseName = classNode.BaseClass;
        }

        /// <summary>
        /// True only when <paramref name="type"/> is a BasicLang class whose whole member set is known
        /// — its own declaration and every base's, up a chain of BasicLang classes — and none of them
        /// declares <paramref name="memberName"/>. False whenever anything is unknown: a .NET or
        /// unresolved base, an <c>Extern Class</c>, a type no declaration was recorded for.
        ///
        /// <para>⛔ Asked BEFORE the permissive .NET arm of a member access, which claims any receiver
        /// whose name is PascalCase and two letters or longer. A user class named <c>LoginForm</c> went
        /// down that arm, so <c>Me.InitializeComponent()</c> with no such method compiled clean on every
        /// backend and died at load on JavaScript (<c>TypeError: this.InitializeComponent is not a
        /// function</c>); csc caught it on C# only because csc runs. A class named <c>F</c> fell through
        /// to "does not have a member" — which is why the one-file probe looked right. Not a cross-file
        /// defect: the name decided it.</para>
        /// </summary>
        private static bool LacksDeclaredMember(TypeInfo type, string memberName)
        {
            // Object's own members belong to every class.
            if (string.IsNullOrEmpty(memberName) || ObjectMemberNames.Contains(memberName)
                || string.Equals(memberName, "Finalize", StringComparison.OrdinalIgnoreCase)) return false;

            var seen = new HashSet<TypeInfo>(ReferenceEqualityComparer.Instance);
            for (var current = type; current != null; current = current.BaseType)
            {
                if (!seen.Add(current) || current.DeclaredMemberNames == null) return false;
                if (current.DeclaredMemberNames.Contains(memberName)) return false;
                if (string.IsNullOrEmpty(current.DeclaredBaseName)) return true;
                // An Inherits whose base was not resolved to a type here: unknown, stay permissive.
                if (current.BaseType == null) return false;
            }
            return false;
        }

        /// <summary>Extension method name → the type names it extends, from this unit and every unit it sees.</summary>
        private readonly Dictionary<string, HashSet<string>> _extensionMethods = new(StringComparer.OrdinalIgnoreCase);

        private void RecordExtensionMethods(IEnumerable<ASTNode> declarations)
        {
            if (declarations == null) return;
            foreach (var declaration in declarations)
            {
                switch (declaration)
                {
                    case ExtensionMethodNode ext when !string.IsNullOrEmpty(ext.Method?.Name):
                        if (!_extensionMethods.TryGetValue(ext.Method.Name, out var extended))
                            _extensionMethods[ext.Method.Name] = extended = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        extended.Add(ext.ExtendedType ?? "Object");
                        break;
                    case ModuleNode module:
                        RecordExtensionMethods(module.Members);
                        break;
                    case NamespaceNode ns:
                        RecordExtensionMethods(ns.Members);
                        break;
                }
            }
        }

        /// <summary>
        /// Whether an <c>Extension</c> method named <paramref name="memberName"/> extends
        /// <paramref name="type"/>, a base of it, or Object — a member the class declaration cannot
        /// list, so <see cref="LacksDeclaredMember"/> must not refuse it (it is bound by the backend, as
        /// before). ⚠ The LSP analyzes a file against the project symbol table with no sibling ASTs to
        /// read, so there any project FUNCTION of that name keeps the access permissive.
        /// </summary>
        private bool HasExtensionMethod(TypeInfo type, string memberName)
        {
            if (string.IsNullOrEmpty(memberName)) return false;

            if (_extensionMethods.TryGetValue(memberName, out var extended))
            {
                if (extended.Contains("Object")) return true;
                var seen = new HashSet<TypeInfo>(ReferenceEqualityComparer.Instance);
                for (var current = type; current != null && seen.Add(current); current = current.BaseType)
                {
                    if (extended.Contains(current.Name)) return true;
                }
            }

            if (_moduleRegistry == null && _projectSymbols != null)
            {
                return _projectSymbols.GetAllPublicSymbols().Any(entry =>
                    entry.Item2?.Kind == SymbolKind.Function &&
                    string.Equals(entry.Item2.Name, memberName, StringComparison.OrdinalIgnoreCase));
            }

            return false;
        }

        /// <summary>Whether <paramref name="type"/> or a recorded base DECLARES <paramref name="memberName"/>.</summary>
        private static bool DeclaresMember(TypeInfo type, string memberName)
        {
            if (string.IsNullOrEmpty(memberName)) return false;
            var seen = new HashSet<TypeInfo>(ReferenceEqualityComparer.Instance);
            for (var current = type; current != null && seen.Add(current); current = current.BaseType)
            {
                if (current.DeclaredMemberNames?.Contains(memberName) == true) return true;
            }
            return false;
        }

        /// <summary>
        /// <c>Game.Version</c> where <c>Game</c> is BOTH a class and the file <c>Game.bas</c>, and
        /// <c>Version</c> is declared at FILE level there, not in the class. Refused, naming the real
        /// problem. Returns false (nothing reported) for every other shape.
        ///
        /// <para>⛔ Before, the answer depended on compile order and was wrong both ways: with
        /// <c>Game.bas</c> compiled first the file channel bound the constant and the IR lowered a read
        /// of it off the CLASS — JavaScript printed an empty line from a clean build
        /// (<c>Game.Version</c> is undefined on <c>class Game</c>); compiled second, the class won and
        /// the message was "Type 'Game' does not have a member 'Version'", true but no help. (C# also
        /// refuses the pair outright: the file becomes <c>static class Game</c> beside the class, CS0101.)</para>
        /// </summary>
        private bool RefuseFileMemberQualifiedByAClassName(string qualifier, MemberAccessExpressionNode node)
        {
            if (_moduleRegistry == null) return false;
            if (ResolveTypeSymbol(qualifier) is not { Kind: SymbolKind.Class } classSymbol) return false;

            var classType = classSymbol.Type;
            if (classType?.ResolveMember(node.MemberName) != null || DeclaresMember(classType, node.MemberName)) return false;

            var unit = FindModuleByName(qualifier);
            if (unit?.AST?.Declarations == null) return false;

            var fileLevel = unit.AST.Declarations.FirstOrDefault(d =>
                d is not ClassNode && d is not ModuleNode && d is not NamespaceNode &&
                string.Equals(DeclaredName(d), node.MemberName, StringComparison.OrdinalIgnoreCase));
            if (fileLevel == null) return false;

            Error($"'{qualifier}' here is the class '{classSymbol.Name}', which has no member '{node.MemberName}'. " +
                  $"'{node.MemberName}' is declared at file level in {Path.GetFileName(unit.FilePath)} — refer to it " +
                  $"unqualified ('{node.MemberName}'), or rename the class or the file so they differ",
                  node.Line, node.Column);
            SetNodeType(node, _typeManager.ObjectType);
            return true;
        }

        /// <summary>The Module block named <paramref name="name"/> among these declarations, Namespaces and nested Modules included.</summary>
        private static ModuleNode FindModuleBlock(IEnumerable<ASTNode> declarations, string name)
        {
            foreach (var declaration in declarations)
            {
                switch (declaration)
                {
                    case ModuleNode module when string.Equals(module.Name, name, StringComparison.OrdinalIgnoreCase):
                        return module;
                    case ModuleNode module when FindModuleBlock(module.Members, name) is { } nested:
                        return nested;
                    case NamespaceNode ns when FindModuleBlock(ns.Members, name) is { } inNamespace:
                        return inNamespace;
                }
            }
            return null;
        }

        /// <remarks>
        /// ⚠ ONE name per node. That holds because the parser gives every declared name its own node;
        /// if a multi-name declaration (<c>Public A, B As Integer</c>) ever parses into ONE node, the
        /// second name is missed here — <see cref="TryResolveOtherUnitModuleBlockMember"/> would then
        /// report it as not a member, and <see cref="RecordDeclaredMembers"/> would let
        /// <see cref="LacksDeclaredMember"/> refuse it. Enumerate every name if that node shape changes.
        /// </remarks>
        private static string DeclaredName(ASTNode member) => member switch
        {
            FunctionNode f => f.Name,
            SubroutineNode s => s.Name,
            VariableDeclarationNode v => v.Name,
            ConstantDeclarationNode c => c.Name,
            ClassNode c => c.Name,
            ModuleNode m => m.Name,
            // Every other declaration kind (Structure, Enum, Delegate, Declare, …) by its Name, so a
            // member of a kind not listed here is never reported as missing.
            null => null,
            _ => member.GetType().GetProperty("Name")?.GetValue(member) as string
        };

        /// <summary>
        /// A bare name that resolved to nothing in scope: is it a Public/Friend variable or
        /// constant of ANOTHER Module in this unit? Exactly one such module means the reference
        /// is that member; more than one is ambiguous and must be qualified; a match that is
        /// Private is reported as such. All three are stated rather than left to the permissive
        /// .NET-type fallback, which is how a bare cross-module name used to be typed Object.
        /// </summary>
        private bool TryResolveUnqualifiedModuleMember(string name, int line, int column, out Symbol symbol,
                                                       bool report = true)
        {
            symbol = null;
            var current = EnclosingModuleName();
            var visible = new List<Symbol>();
            Symbol hidden = null;
            foreach (var members in _moduleMembers.Values)
            {
                if (!members.TryGetValue(name, out var candidate)) continue;
                if (string.Equals(candidate.OwningModule, current, StringComparison.OrdinalIgnoreCase)) continue;
                if (!IsAccessChecked(candidate) || IsVisibleOutsideItsModule(candidate)) visible.Add(candidate);
                else hidden ??= candidate;
            }

            if (visible.Count == 1)
            {
                symbol = visible[0];
                return true;
            }
            if (visible.Count > 1)
            {
                var owners = string.Join("', '", visible.Select(v => v.OwningModule).OrderBy(o => o, StringComparer.OrdinalIgnoreCase));
                if (report)
                    Error($"'{name}' is ambiguous between modules '{owners}'. Qualify it with the module name", line, column);
                symbol = visible[0];
                return true;
            }
            if (hidden != null)
            {
                if (report)
                    Error($"'{name}' is Private to module '{hidden.OwningModule}' and cannot be accessed from here", line, column);
                symbol = hidden;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Pass 1, sweep 2: give every class its members, from the declaration alone.
        ///
        /// <para>⚠ Walks the same shapes <see cref="RegisterClassTypes"/> does, so a class nested
        /// in a Module or Namespace is reached by both or neither.</para>
        ///
        /// <para>⛔ The recursion is LOAD-BEARING, and a correction is recorded here because the
        /// first version of this comment got it wrong. It claimed a class nested in a Module and
        /// declared after its use was still broken, and that removing the recursion therefore
        /// changed nothing. Both halves were false: that measurement was taken against a compiler
        /// binary still carrying the no-recursion mutation, because the mutation harness restores
        /// the SOURCE without rebuilding. Re-measured on a clean build, a nested class resolves its
        /// members in either order, and removing this recursion emits <c>void* t1</c> with 2 C++
        /// errors for the nested shape while every top-level case stays green. What was actually
        /// missing was a test, which is why the mutation survived the suite; there is one now
        /// (<c>ClassDeclarationOrderTests.AClassNestedInAModule_ResolvesItsMembers_WhicheverOrder</c>
        /// and its Namespace sibling).</para>
        ///
        /// <para>⛔ Constructors are deliberately NOT written here — see
        /// <see cref="PopulateClassMemberSignatures"/> for why handing them to a second builder
        /// would silently change constructor resolution.</para>
        /// </summary>
        private void RegisterClassMemberSignatures(ASTNode node)
        {
            switch (node)
            {
                case ClassNode cls:
                    PopulateClassMemberSignatures(
                        cls, _typeManager.GetType(cls.Name), includeConstructors: false);
                    RecordDeclaredMembers(cls, _typeManager.GetType(cls.Name));
                    RegisterUserOperators(cls);
                    foreach (var member in cls.Members)
                        RegisterClassMemberSignatures(member);
                    break;
                case InterfaceNode iface:
                    PopulateInterfaceMemberSignatures(iface, _typeManager.GetType(iface.Name));
                    break;
                case ModuleNode module:
                    foreach (var member in module.Members)
                        RegisterClassMemberSignatures(member);
                    break;
                case NamespaceNode ns:
                    foreach (var member in ns.Members)
                        RegisterClassMemberSignatures(member);
                    break;
            }
        }

        /// <summary>
        /// Each class's <c>Operator</c> declarations, by class name — recorded in pass 1 so a
        /// use ahead of the class still binds. See <see cref="TryBindUserOperator"/>.
        /// </summary>
        private readonly Dictionary<string, List<OperatorDeclarationNode>> _userOperators =
            new Dictionary<string, List<OperatorDeclarationNode>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The binary operators a class may declare. Each lowers to a static <c>op_*</c> function
        /// the IR builder calls; C# renders the call back as the infix operator, so the set is
        /// what C# can declare. VB's <c>\</c>, <c>^</c>, <c>&amp;</c> and <c>Like</c> have no C#
        /// operator (C# would emit <c>operator Exponent</c>, which does not compile).
        /// </summary>
        private static readonly HashSet<string> SupportedBinaryUserOperators = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "+", "-", "*", "/", "Mod", "=", "<>", "<", ">", "<=", ">=", "And", "Or", "Xor"
        };

        /// <summary>VB (BC33033) and C# (CS0216) both require these to be declared in pairs.</summary>
        private static readonly (string, string)[] PairedUserOperators = { ("=", "<>"), ("<", ">"), ("<=", ">=") };

        /// <summary>
        /// Pass 1: record <paramref name="cls"/>'s operators and check each declaration — a
        /// supported symbol, two parameters, one of them the containing class, and the pairs
        /// VB and C# require. Every refusal names its fix.
        /// </summary>
        private void RegisterUserOperators(ClassNode cls)
        {
            if (!string.IsNullOrEmpty(cls.BaseClass))
                _declaredBaseClass[cls.Name] = cls.BaseClass;

            var operators = cls.Members.OfType<OperatorDeclarationNode>().ToList();
            if (operators.Count == 0) return;
            _userOperators[cls.Name] = operators;

            foreach (var op in operators)
            {
                var symbol = op.OperatorSymbol;
                if (!SupportedBinaryUserOperators.Contains(symbol))
                {
                    Error($"'Operator {symbol}' is not supported yet: only the binary operators " +
                          $"{string.Join(" ", SupportedBinaryUserOperators)} can be declared. " +
                          "Declare a Shared Function instead and call it by name",
                          op.Line, op.Column);
                    continue;
                }
                if (op.Parameters.Count != 2)
                {
                    Error($"'Operator {symbol}' must take exactly two parameters " +
                          $"(unary operators are not supported yet); it takes {op.Parameters.Count}",
                          op.Line, op.Column);
                    continue;
                }
                if (!op.Parameters.Any(p => string.Equals(p.Type?.Name, cls.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    Error($"At least one parameter of 'Operator {symbol}' must be of the containing type '{cls.Name}'",
                          op.Line, op.Column);
                }
            }

            foreach (var (a, b) in PairedUserOperators)
            {
                var hasA = operators.Any(o => o.OperatorSymbol == a);
                var hasB = operators.Any(o => o.OperatorSymbol == b);
                if (hasA == hasB) continue;
                var (present, missing) = hasA ? (a, b) : (b, a);
                var decl = operators.First(o => o.OperatorSymbol == present);
                Error($"'Operator {present}' requires a matching 'Operator {missing}' in class '{cls.Name}'",
                      decl.Line, decl.Column);
            }
        }

        /// <summary>
        /// The VB operator symbol a binary expression's operator spells, for matching against a
        /// user <c>Operator</c> declaration; null for an operator a class cannot declare.
        /// </summary>
        private static string UserOperatorSymbolFor(string op) => NormalizeOperator(op) switch
        {
            "=" or "==" or "IsEqual" => "=",
            "<>" or "!=" or "NotEqual" => "<>",
            "%" or "Mod" => "Mod",
            var s when SupportedBinaryUserOperators.Contains(s) => s,
            _ => null
        };

        /// <summary>
        /// <c>a op b</c> where a CLASS operand declares <c>Operator op</c> taking both operands:
        /// types the expression as the operator's return type and records the binding on the
        /// node for the IR builder. Without it `Box = Box` compared REFERENCES on C++ and
        /// JavaScript (silently wrong) and `Box + Box` was refused as non-numeric.
        /// </summary>
        private bool TryBindUserOperator(BinaryExpressionNode node, TypeInfo leftType, TypeInfo rightType)
        {
            var symbol = UserOperatorSymbolFor(node.Operator);
            if (symbol == null) return false;

            foreach (var candidate in DeclaringClassesOf(leftType).Concat(DeclaringClassesOf(rightType)))
            {
                if (!_userOperators.TryGetValue(candidate, out var declared)) continue;

                foreach (var op in declared)
                {
                    if (op.OperatorSymbol != symbol || op.Parameters.Count != 2) continue;
                    var p0 = ResolveTypeReference(op.Parameters[0].Type);
                    var p1 = ResolveTypeReference(op.Parameters[1].Type);
                    if (!OperandFits(p0, leftType) || !OperandFits(p1, rightType))
                        continue;

                    node.UserOperatorClass = candidate;
                    node.UserOperatorSymbol = symbol;
                    SetNodeType(node, ResolveTypeReference(op.ReturnType) ?? _typeManager.ObjectType);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// An operand converts to an operator parameter: the ordinary rule, or — for a class the
        /// ordinary rule cannot see through yet (see <see cref="DeclaringClassesOf"/>) — the
        /// parameter's class is one of the operand's declared bases.
        ///
        /// <para>#184: NOT through the Char → String widening. The binding records only the
        /// operator's class and symbol, so the IR call has no parameter type to convert the Char
        /// to, and a char passed for a string parameter does not build (C# CS1503) — the operand
        /// stays unfitted, as before #184.</para>
        /// </summary>
        private bool OperandFits(TypeInfo parameter, TypeInfo operand) =>
            parameter != null && operand != null
            && !TypeInfo.IsCharToStringWidening(operand, parameter)
            && (parameter.IsAssignableFrom(operand)
                || (parameter.Kind == TypeKind.Class
                    && DeclaringClassesOf(operand).Contains(parameter.Name, StringComparer.OrdinalIgnoreCase)));

        /// <summary>Each class's <c>Inherits</c> name, recorded in pass 1 — see <see cref="DeclaringClassesOf"/>.</summary>
        private readonly Dictionary<string, string> _declaredBaseClass =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// A class operand's name and its base classes' names, nearest first: VB finds an operator
        /// a BASE declares (`Derived = Derived` calls Base's `Operator =`), and missing it falls
        /// through to a reference comparison — silently, on C++.
        ///
        /// <para>⚠ Walked by NAME through <see cref="_declaredBaseClass"/>, not through
        /// <c>TypeInfo.BaseType</c>: that is set when the derived class's own body is visited, so
        /// for a class declared below the code using it, it was still null — measured,
        /// `Tip = Tip` compared references on C++ while C# (which resolves the operator itself)
        /// printed True.</para>
        /// </summary>
        private IEnumerable<string> DeclaringClassesOf(TypeInfo type)
        {
            // #230: a Structure declares operators too (it has no base, so it is its own only one).
            if (type?.Kind is not (TypeKind.Class or TypeKind.Structure) || type.Name == null) yield break;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var name = type.Name; name != null && seen.Add(name);
                 name = _declaredBaseClass.TryGetValue(name, out var baseName) ? baseName : null)
                yield return name;
        }

        /// <summary>
        /// Pass 1, sweep 1: give every class declaration its <see cref="TypeInfo"/> up front.
        ///
        /// <para>⚠ Duplicate detection stays where it was. <c>DefineType</c> answering null IS the
        /// "class is already defined" signal, so a name pre-registered here is remembered and
        /// <see cref="Visit(ClassNode)"/> CONSUMES that record: the first declaration reuses the
        /// type, and a genuine second <c>Class Box</c> finds nothing to consume and reports at its
        /// own line exactly as before.</para>
        /// </summary>
        private void RegisterClassTypes(ASTNode node)
        {
            switch (node)
            {
                case ClassNode cls:
                    if (_typeManager.DefineType(cls.Name, TypeKind.Class) is { } registered)
                    {
                        _preRegisteredClasses.Add(cls.Name);
                        registered.TypeParameterNames = cls.GenericParameters.ToList();
                    }
                    foreach (var member in cls.Members)
                        RegisterClassTypes(member);
                    break;
                // An interface declared below its use was not a type at all until its own visit:
                // `Implements IShape` above it was "Unknown interface 'IShape'", and a variable of
                // it resolved to a fabricated member-less class.
                case InterfaceNode iface:
                    if (_typeManager.DefineType(iface.Name, TypeKind.Interface) != null)
                    {
                        _preRegisteredInterfaces.Add(iface.Name);
                    }
                    break;
                case ModuleNode module:
                    foreach (var member in module.Members)
                        RegisterClassTypes(member);
                    break;
                case NamespaceNode ns:
                    foreach (var member in ns.Members)
                        RegisterClassTypes(member);
                    break;
            }
        }

        /// <summary>
        /// Pass 1, sweep 1b: link each class to its base when the base is a class declared in
        /// this program, so a class declared below its use is judged on its real ancestry.
        /// Visit(ClassNode) still owns every diagnostic (unknown base, not a class, a cycle) and
        /// the .NET-base fallback; this only sets what it would set, earlier.
        ///
        /// <para>⛔ Never closes a cycle. Several walks of the base chain have no loop guard
        /// (<c>TypeInfo.IsAssignableFrom</c>, <c>GetCommonType</c>), so `A Inherits B` /
        /// `B Inherits A` linked both ways would spin forever; the link that would close it is
        /// left for Visit(ClassNode) to refuse (BC30257).</para>
        /// </summary>
        private void RegisterClassBases(ASTNode node)
        {
            switch (node)
            {
                case ClassNode cls:
                    if (!string.IsNullOrEmpty(cls.BaseClass))
                    {
                        var classType = _typeManager.GetType(cls.Name);
                        var baseType = ResolveDeclaredTypeAcrossUnits(cls.BaseClass);
                        if (classType != null && classType.BaseType == null
                            && baseType != null && baseType.Kind == TypeKind.Class
                            && !InheritanceWouldCycle(classType, baseType))
                        {
                            classType.BaseType = baseType;
                        }
                    }
                    // …and its interfaces, for `Dim s As IShape = New Sq()` above `Class Sq`.
                    var implementing = _typeManager.GetType(cls.Name);
                    if (implementing != null)
                    {
                        foreach (var interfaceName in cls.Interfaces)
                        {
                            var interfaceType = ResolveDeclaredTypeAcrossUnits(interfaceName);
                            if (interfaceType?.Kind == TypeKind.Interface && !implementing.Interfaces.Contains(interfaceType))
                                implementing.Interfaces.Add(interfaceType);
                        }
                    }
                    foreach (var member in cls.Members)
                        RegisterClassBases(member);
                    break;
                case ModuleNode module:
                    foreach (var member in module.Members)
                        RegisterClassBases(member);
                    break;
                case NamespaceNode ns:
                    foreach (var member in ns.Members)
                        RegisterClassBases(member);
                    break;
            }
        }

        /// <summary>
        /// True when making <paramref name="baseType"/> the base of <paramref name="classType"/>
        /// would put <paramref name="classType"/> among its own ancestors. Guarded, so it
        /// terminates even on a chain that already loops.
        /// </summary>
        private static bool InheritanceWouldCycle(TypeInfo classType, TypeInfo baseType)
        {
            var guard = 0;
            for (var t = baseType; t != null && guard++ < 256; t = t.BaseType)
            {
                if (ReferenceEquals(t, classType)) return true;
            }
            return guard >= 256;
        }

        /// <summary>
        /// Class names whose <see cref="TypeInfo"/> <see cref="RegisterClassTypes"/> created, each
        /// consumed by that class's own <see cref="Visit(ClassNode)"/>. See there for why.
        /// </summary>
        private readonly HashSet<string> _preRegisteredClasses =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The interface twin of <see cref="_preRegisteredClasses"/>, consumed by Visit(InterfaceNode).</summary>
        private readonly HashSet<string> _preRegisteredInterfaces =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private void RegisterDeclaration(ASTNode node, ClassNode owner = null, string moduleName = null)
        {
            // DEBUG: Console.WriteLine($"RegisterDeclaration: {node?.GetType()?.Name}");
            switch (node)
            {
                case FunctionNode func:
                    // DEBUG: Console.WriteLine($"  -> Function: {func.Name} returns {func.ReturnType?.Name}");
                    RegisterFunctionSignature(func, moduleName);
                    break;
                case SubroutineNode sub:
                    // DEBUG: Console.WriteLine($"  -> Subroutine: {sub.Name}");
                    RegisterSubSignature(sub, moduleName);
                    break;
                case ConstructorNode ctor when owner != null:
                    RegisterConstructorSignature(ctor, owner);
                    break;
                case ModuleNode module:
                    // The Module's name rides along so its procedures are recorded as ITS members
                    // (see RecordModuleProcedure) — the flattened global-scope symbol alone cannot
                    // say which Module a procedure belongs to, and a second Module's same-named
                    // procedure never reaches the global scope at all.
                    foreach (var member in module.Members)
                        RegisterDeclaration(member, moduleName: module.Name);
                    break;
                case ClassNode cls:
                    foreach (var member in cls.Members)
                        RegisterDeclaration(member, cls);
                    break;
                case NamespaceNode ns:
                    foreach (var member in ns.Members)
                        RegisterDeclaration(member, moduleName: moduleName);
                    break;
            }
        }

        /// <summary>
        /// "Already defined" — naming WHAT it collides with, and WHERE.
        ///
        /// <para>⚠ The bare message cost real debugging time: a class with a field <c>tag</c> and a
        /// function <c>Tag</c> reported only "Function 'Tag' is already defined in this scope" at the
        /// FUNCTION's line, so the field eleven lines above — differing only in case — was invisible,
        /// and the error read like a cross-class collision. BasicLang is case-insensitive, so those
        /// are one identifier; when that is what happened, the message now says so outright.</para>
        /// </summary>
        private static string AlreadyDefinedMessage(string kindWord, string name, Symbol existing)
        {
            if (existing == null)
            {
                return $"{kindWord} '{name}' is already defined in this scope";
            }

            var where = existing.Line > 0 ? $" at line {existing.Line}" : "";
            var collidesWith = $"the {existing.Kind} '{existing.Name}'{where}";

            // Only worth saying when the spellings actually differ — otherwise it is noise on an
            // ordinary duplicate.
            var caseOnly = !string.Equals(existing.Name, name, StringComparison.Ordinal)
                && string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase);
            var note = caseOnly
                ? $" Names are case-insensitive, so '{existing.Name}' and '{name}' are the same identifier."
                : string.Empty;

            return $"{kindWord} '{name}' is already defined in this scope — it collides with {collidesWith}.{note}";
        }

        /// <summary>
        /// Pass 1, sweep 2: record a constructor's signature on its class, so a <c>New</c> written
        /// ABOVE the class declaration binds to the real constructor.
        ///
        /// <para>⛔ Without this the arity check was skipped ENTIRELY for that order — not failed,
        /// skipped: <c>hasAnyConstructor</c> is false when no <c>.ctor</c> key exists, so there was
        /// no error either. Nothing validated the argument count, nothing coerced the argument
        /// types, and an omitted <c>Optional</c> was never filled.</para>
        ///
        /// <para>⚠ Pass 2's <c>Visit(ConstructorNode)</c> OVERWRITES this entry with the fully
        /// resolved one, so this is a forward-reference stand-in and not a second source of truth.
        /// It is written from the same <c>ParameterNode</c>s, carrying <c>IsOptional</c> and
        /// <c>DefaultValueExpression</c>, so <c>ResolveConstructor</c> and the IR builder's
        /// Optional fill behave identically whichever one they read.</para>
        ///
        /// <para>⚠ The FIRST declaration of an arity wins here. Two constructors of the same arity
        /// are a shape the analyzer rejects downstream anyway, and pass 2 will replace whatever
        /// this left; taking the first keeps this sweep from deciding something it has no business
        /// deciding.</para>
        /// </summary>
        private void RegisterConstructorSignature(ConstructorNode node, ClassNode owner)
        {
            // A `Shared Sub New` is the type initializer — no `New` binds to it (#208).
            if (node.IsShared) return;

            var classType = _typeManager.GetType(owner.Name);
            if (classType?.Members == null) return;

            var ctorName = $".ctor{node.Parameters.Count}";
            if (classType.Members.ContainsKey(ctorName)) return;

            var parameters = new List<Symbol>();
            foreach (var param in node.Parameters)
            {
                var paramType = _typeManager.GetType(param.Type?.Name ?? "Object") ?? _typeManager.ObjectType;
                parameters.Add(new Symbol(param.Name, SymbolKind.Parameter, paramType, param.Line, param.Column)
                {
                    IsOptional = param.IsOptional,
                    IsByRef = param.IsByRef,
                    IsParamArray = param.IsParamArray,
                    DefaultValueExpression = param.DefaultValue
                });
            }

            classType.Members[ctorName] = new Symbol(".ctor", SymbolKind.Function, classType, node.Line, node.Column)
            {
                Parameters = parameters,
                ReturnType = classType
            };
        }

        private void RegisterFunctionSignature(FunctionNode node, string moduleName = null)
        {
            // Get return type
            var returnType = PreliminaryType(node.ReturnType, node.GenericParameters);

            // Build parameter list
            var parameters = new List<Symbol>();
            foreach (var param in node.Parameters)
            {
                var paramType = PreliminaryType(param.Type, node.GenericParameters);
                parameters.Add(new Symbol(param.Name, SymbolKind.Parameter, paramType, param.Line, param.Column) { IsOptional = param.IsOptional, IsByRef = param.IsByRef, IsParamArray = param.IsParamArray, DefaultValueExpression = param.DefaultValue, AlsoAccepts = BareNameType(param.Type) });
            }

            var symbol = new Symbol(node.Name, SymbolKind.Function, returnType, node.Line, node.Column);
            symbol.ReturnType = returnType;
            symbol.Parameters = parameters;
            symbol.GenericParameters = TypeParametersNamed(node.GenericParameters);
            symbol.Access = node.Access;
            RecordModuleProcedure(symbol, moduleName);

            // Check if already defined
            if (_currentScope.Resolve(node.Name) == null)
            {
                _currentScope.Define(symbol);
            }
        }

        /// <summary>
        /// A procedure's parameter or return type as pass 1 knows it: by bare name, except in a
        /// GENERIC procedure, where a type that mentions its T has to keep it — the call above the
        /// declaration replaces T by the type argument, and an Object cannot be replaced.
        /// </summary>
        private TypeInfo PreliminaryType(TypeReference type, List<string> typeParameters)
        {
            if (typeParameters is { Count: > 0 } && type != null)
            {
                using var names = NameSignatureTypeParameters(typeParameters);
                return ResolveSiblingSignatureType(type);
            }
            // `As List(Of Integer)` by bare name was Object, and `As Integer()` was Integer.
            if (type != null && (type.IsArray || type.GenericArguments.Count > 0))
                return ResolveSiblingSignatureType(type);
            return _typeManager.GetType(type?.Name ?? "Object") ?? _typeManager.ObjectType;
        }

        /// <summary>See <see cref="Symbol.AlsoAccepts"/>.</summary>
        private TypeInfo BareNameType(TypeReference type) =>
            type != null && (type.IsArray || type.GenericArguments.Count > 0)
                ? _typeManager.GetType(type.Name ?? "Object") ?? _typeManager.ObjectType
                : null;

        private void RegisterSubSignature(SubroutineNode node, string moduleName = null)
        {
            // Build parameter list
            var parameters = new List<Symbol>();
            foreach (var param in node.Parameters)
            {
                var paramType = PreliminaryType(param.Type, node.GenericParameters);
                parameters.Add(new Symbol(param.Name, SymbolKind.Parameter, paramType, param.Line, param.Column) { IsOptional = param.IsOptional, IsByRef = param.IsByRef, IsParamArray = param.IsParamArray, DefaultValueExpression = param.DefaultValue, AlsoAccepts = BareNameType(param.Type) });
            }

            var symbol = new Symbol(node.Name, SymbolKind.Subroutine, _typeManager.VoidType, node.Line, node.Column);
            symbol.Parameters = parameters;
            symbol.GenericParameters = TypeParametersNamed(node.GenericParameters);
            symbol.Access = node.Access;
            RecordModuleProcedure(symbol, moduleName);

            // Check if already defined
            if (_currentScope.Resolve(node.Name) == null)
            {
                _currentScope.Define(symbol);
            }
        }

        /// <summary>
        /// Pass 1's half for a Module's PROCEDURE: stamp the owner and record it in
        /// <see cref="_moduleMembers"/> beside the Module's variables and constants — ALWAYS,
        /// whether or not the name is also defined in the global scope.
        ///
        /// <para>⛔ Pass 1 flattens every procedure signature into the global scope by bare name,
        /// first wins. So <c>Module A / Function F</c> and <c>Module B / Function F</c> left B's
        /// with no symbol anywhere: <c>B.F()</c> could not resolve, a bare <c>F()</c> from a third
        /// module silently bound to A's, and — because IR functions were then deduplicated by
        /// bare name in <c>CombineIRModules</c> — B's <c>F</c> was DROPPED from the output
        /// entirely, body and all, from a build that reported success. Recording both here is
        /// what lets the qualified form resolve, the bare form be refused as ambiguous, and the
        /// IR builder name them apart.</para>
        /// </summary>
        private void RecordModuleProcedure(Symbol symbol, string moduleName)
        {
            if (symbol == null || string.IsNullOrEmpty(moduleName)) return;
            symbol.OwningModule = moduleName;
            RecordModuleMember(symbol);
        }

        private static bool IsProcedure(Symbol s) =>
            s != null && (s.Kind == SymbolKind.Function || s.Kind == SymbolKind.Subroutine);

        /// <summary>
        /// The Module members whose declared access is enforced at a use site outside their
        /// Module: variables, constants, and — since the parser defaults a no-modifier procedure
        /// to Public, as the language does — procedures too.
        ///
        /// <para>⛔ Procedures were exempt while the parser defaulted them to <c>Private</c>:
        /// enforcing that would have refused every plain <c>Function</c> called across modules.
        /// So nothing in the front end enforced a procedure's access, and an explicit
        /// <c>Private Function</c> ran from any module on C++, JavaScript and MSIL while csc
        /// alone refused it (CS0122) — the one backend that enforces the <c>private static</c>
        /// the C# backend emits. Now all four agree, from the front end.</para>
        /// </summary>
        private static bool IsAccessChecked(Symbol s) =>
            s != null && (s.Kind == SymbolKind.Variable || s.Kind == SymbolKind.Constant || IsProcedure(s));

        /// <summary>
        /// A procedure reached across a Module or unit boundary whose declared access does not
        /// allow it, refused with the message a Private variable gets. <paramref name="moduleName"/>
        /// is the module the message names: the written qualifier, or the owner the symbol carries.
        /// </summary>
        private void RefuseHiddenProcedure(Symbol symbol, string moduleName, int line, int column)
        {
            if (IsProcedure(symbol) && !IsVisibleOutsideItsModule(symbol))
                Error($"'{symbol.Name}' is Private to module '{moduleName}' and cannot be accessed from here", line, column);
        }

        /// <summary>
        /// The procedure a BARE call binds to, given what lexical scope resolved.
        ///
        /// <para>⛔ Two things scope resolution gets wrong for a Module procedure, both
        /// order-dependent: (1) inside Module B, a call to B's own <c>F</c> written ABOVE
        /// <c>F</c>'s declaration resolved to A's <c>F</c> in the global scope — pass 2 defines
        /// B's copy in B's scope only when it reaches the declaration; (2) from a third module,
        /// <c>F()</c> with two candidates silently took whichever pass 1 registered first. The
        /// enclosing Module's own procedure wins here whatever the order, and a bare name two
        /// OTHER modules both declare is refused as ambiguous. A local or parameter of the same
        /// name still shadows both, exactly as before.</para>
        ///
        /// <para>Access is decided here as well, because it decides WHICH candidates there are:
        /// the enclosing Module's own procedure is reachable whatever its access; of the other
        /// modules' procedures only the Public/Friend ones count — one is the answer, two are
        /// ambiguous, and none with a Private one present is refused as Private. ⛔ Before, a
        /// Private procedure counted as a candidate: a Private <c>F</c> beside a Public <c>F</c> was
        /// "ambiguous" on all four backends, and a lone Private <c>F</c> bound and ran on three. A
        /// procedure imported from another unit is refused the same way when its declared access
        /// is not Public/Friend — the exporting unit exports every procedure with the access it
        /// was declared with, precisely so this can name the module.</para>
        /// </summary>
        private Symbol PreferModuleProcedure(string name, Symbol resolved, int line, int column)
        {
            if (resolved != null && !IsProcedure(resolved)) return resolved;

            var current = EnclosingModuleName();
            if (current != null && _moduleMembers.TryGetValue(current, out var own)
                && own.TryGetValue(name, out var ownProcedure) && IsProcedure(ownProcedure))
                return ownProcedure;

            if (resolved == null) return null;
            if (resolved.IsImported)
            {
                RefuseHiddenProcedure(resolved, resolved.OwningModule ?? resolved.SourceModule, line, column);
                return resolved;
            }
            if (string.IsNullOrEmpty(resolved.OwningModule)) return resolved;

            var others = _moduleMembers
                .Where(kv => !string.Equals(kv.Key, current, StringComparison.OrdinalIgnoreCase)
                             && kv.Value.TryGetValue(name, out var p) && IsProcedure(p))
                .Select(kv => kv.Value[name])
                .OrderBy(p => p.OwningModule, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var visible = others.Where(IsVisibleOutsideItsModule).ToList();
            if (visible.Count > 1)
            {
                var owners = string.Join("', '", visible.Select(v => v.OwningModule));
                Error($"'{name}' is ambiguous between modules '{owners}'. Qualify it with the module name", line, column);
                return visible[0];
            }
            if (visible.Count == 1) return visible[0];
            if (others.Count > 0)
            {
                RefuseHiddenProcedure(others[0], others[0].OwningModule, line, column);
                return others[0];
            }
            return resolved;
        }

        /// <summary>
        /// A procedure symbol reached through a cross-unit channel carries no owner of its own;
        /// the written qualifier IS the declaring module, so it is stamped here for the IR
        /// builder, which lowers every module-procedure call the same way.
        /// </summary>
        private static void StampProcedureOwner(Symbol symbol, string moduleName)
        {
            if (IsProcedure(symbol) && string.IsNullOrEmpty(symbol.OwningModule) && !string.IsNullOrEmpty(moduleName))
                symbol.OwningModule = moduleName;
        }

        /// <summary>
        /// The qualified cross-unit binding: <see cref="StampProcedureOwner"/>, then the declared
        /// access is enforced — a sibling unit's <c>Private Function</c> is reachable through
        /// every cross-unit channel (exports carry it with its access), so the refusal lives at
        /// the binding, where the written qualifier names the module.
        /// </summary>
        private void BindCrossUnitProcedure(Symbol symbol, string moduleName, int line, int column)
        {
            StampProcedureOwner(symbol, moduleName);
            RefuseHiddenProcedure(symbol, moduleName, line, column);
        }


        // ====================================================================
        // Program Structure
        // ====================================================================

        public void Visit(ProgramNode node)
        {
            foreach (var declaration in node.Declarations)
            {
                declaration.Accept(this);
            }
        }

        // ====================================================================
        // Declarations
        // ====================================================================

        public void Visit(NamespaceNode node)
        {
            EnterScope(node.Name, ScopeKind.Namespace);

            var symbol = new Symbol(node.Name, SymbolKind.Namespace, null, node.Line, node.Column);
            _currentScope.Parent.Define(symbol);

            foreach (var member in node.Members)
            {
                member.Accept(this);
            }

            ExitScope();
        }

        public void Visit(ModuleNode node)
        {
            EnterScope(node.Name, ScopeKind.Module);

            var symbol = new Symbol(node.Name, SymbolKind.Module, null, node.Line, node.Column);
            _currentScope.Parent.Define(symbol);

            foreach (var member in node.Members)
            {
                member.Accept(this);
            }

            // For .mod files, promote all public members to the global (parent) scope
            // so they are accessible without Import or ModuleName. prefix
            if (_currentUnit != null && _currentUnit.IsModFile)
            {
                var globalScope = _currentScope.Parent;
                if (globalScope != null)
                {
                    foreach (var memberSymbol in _currentScope.Symbols.Values)
                    {
                        // Public members, classes and constants; and EVERY procedure, with the
                        // access it was declared with — the same surface pass 1 flattens for an
                        // explicit Module block, so an importing unit refuses a Private one at
                        // the use site by name (see BindCrossUnitProcedure) rather than "Undefined".
                        if (memberSymbol.Access == AST.AccessModifier.Public ||
                            memberSymbol.Kind == SymbolKind.Function ||
                            memberSymbol.Kind == SymbolKind.Subroutine ||
                            memberSymbol.Kind == SymbolKind.Class ||
                            memberSymbol.Kind == SymbolKind.Constant)
                        {
                            if (globalScope.Resolve(memberSymbol.Name) == null)
                            {
                                globalScope.Define(memberSymbol);
                            }
                        }
                    }
                }
            }

            ExitScope();
        }

        public void Visit(ClassNode node)
        {
            // Define the class type
            var classType = _typeManager.DefineType(node.Name, TypeKind.Class);
            if (classType == null)
            {
                // ⚠ Pass 1 pre-registered it — consume the record and reuse the type. Consuming
                // rather than peeking is what keeps duplicate detection: a SECOND `Class Box`
                // finds nothing left and falls through to the error below, at its own line, with
                // the message it always had.
                if (_preRegisteredClasses.Remove(node.Name))
                {
                    classType = _typeManager.GetType(node.Name);
                }

                if (classType == null)
                {
                    Error($"Class '{node.Name}' is already defined", node.Line, node.Column);
                    return;
                }
            }

            classType.TypeParameterNames = node.GenericParameters.ToList();

            // Set abstract flag
            classType.IsAbstract = node.IsAbstract;
            // ⛔ Both registration sites must set this. The other is the IMPORTED-class path;
            // a flag set in only one place is correct for single-file programs and silently
            // wrong the moment the declaration arrives from another unit.
            classType.IsExtern = node.IsExtern;

            // Set base class
            if (node.BaseClass != null)
            {
                var baseType = ResolveDeclaredTypeAcrossUnits(node.BaseClass);
                if (baseType == null)
                {
                    if (_netNamespaces.Count > 0)
                    {
                        // A Using directive brought in .NET namespaces, so an
                        // unresolved base is assumed to be an external .NET class
                        // (e.g. Form, Window). Treat it as opaque; the backend
                        // emits the name as-is and csc validates it.
                        classType.BaseType = new TypeInfo(node.BaseClass, TypeKind.Class);
                    }
                    else if (BasicLang.Compiler.CodeGen.CPlusPlus.CppExceptionTypes
                             .TryGetFullName(node.BaseClass, out var fullName))
                    {
                        // The 12 known .NET exception types are admitted even without a
                        // Using System: the base carries its QUALIFIED name
                        // (System.ArgumentException) so the C# backend emits a name csc
                        // accepts with no using directive. The other backends decide
                        // (as they do for the Using System path) whether they can lower it.
                        classType.BaseType = new TypeInfo(fullName, TypeKind.Class);
                    }
                    else
                    {
                        Error($"Unknown base class '{node.BaseClass}'", node.Line, node.Column);
                    }
                }
                else if (baseType.Kind != TypeKind.Class)
                {
                    Error($"'{node.BaseClass}' is not a class", node.Line, node.Column);
                }
                else if (InheritanceWouldCycle(classType, baseType))
                {
                    // VB BC30257. Linking it would loop every unguarded base-chain walk; before
                    // the pass-1 link (RegisterClassBases) the cycle was closed here silently and
                    // `Class A Inherits B` / `Class B Inherits A` reported "Compilation successful".
                    Error(string.Equals(node.Name, node.BaseClass, StringComparison.OrdinalIgnoreCase)
                            ? $"Class '{node.Name}' cannot inherit from itself"
                            : $"Class '{node.Name}' cannot inherit from itself: '{node.BaseClass}' already " +
                              $"inherits from '{node.Name}'",
                          node.Line, node.Column);
                }
                else
                {
                    classType.BaseType = baseType;
                }
            }

            // Add interfaces
            foreach (var interfaceName in node.Interfaces)
            {
                var interfaceType = ResolveDeclaredTypeAcrossUnits(interfaceName);
                if (interfaceType == null)
                {
                    Error($"Unknown interface '{interfaceName}'", node.Line, node.Column);
                }
                else if (interfaceType.Kind != TypeKind.Interface)
                {
                    Error($"'{interfaceName}' is not an interface", node.Line, node.Column);
                }
                else if (!classType.Interfaces.Contains(interfaceType))   // pass 1 may have linked it (RegisterClassBases)
                {
                    classType.Interfaces.Add(interfaceType);
                }
            }

            // Define class symbol
            var symbol = new Symbol(node.Name, SymbolKind.Class, classType, node.Line, node.Column);
            if (!_currentScope.Define(symbol))
            {
                Error($"Symbol '{node.Name}' is already defined in this scope", node.Line, node.Column);
            }

            // Enter class scope
            var classScope = EnterScope(node.Name, ScopeKind.Class);
            classScope.ClassType = classType;
            RecordSharedMembers(node, classType);   // ADR-0016 D4

            // Register generic type parameters in the class scope
            foreach (var genericParam in node.GenericParameters)
            {
                // Create a type parameter type
                var typeParamType = MakeTypeParameter(genericParam, node.GenericTypeParams);

                // Define type parameter as a symbol in the class scope (not global type manager)
                var typeParamSymbol = new Symbol(genericParam, SymbolKind.TypeParameter, typeParamType, node.Line, node.Column);
                classScope.Define(typeParamSymbol);

                // Track it in the class symbol
                symbol.GenericParameters.Add(typeParamType);
            }

            // Process members
            bool hasAbstractMembers = false;
            foreach (var member in node.Members)
            {
                member.Accept(this);

                // Check for abstract methods
                if (member is FunctionNode func)
                {
                    if (func.IsAbstract)
                    {
                        hasAbstractMembers = true;
                        // Validate: abstract methods can't have a body
                        if (func.Body != null && func.Body.Statements.Count > 0)
                        {
                            Error($"Abstract method '{func.Name}' cannot have a body", func.Line, func.Column);
                        }
                        // Validate: abstract methods must be in abstract classes
                        if (!node.IsAbstract)
                        {
                            Error($"Abstract method '{func.Name}' can only be declared in an abstract class. Mark class '{node.Name}' as MustInherit", func.Line, func.Column);
                        }
                    }
                    if (_nodeSymbols.TryGetValue(func, out var funcSymbol))
                    {
                        classType.Members[func.Name] = funcSymbol;
                    }
                }
                else if (member is SubroutineNode sub)
                {
                    if (sub.IsAbstract)
                    {
                        hasAbstractMembers = true;
                        // Validate: abstract methods can't have a body
                        if (sub.Body != null && sub.Body.Statements.Count > 0)
                        {
                            Error($"Abstract method '{sub.Name}' cannot have a body", sub.Line, sub.Column);
                        }
                        // Validate: abstract methods must be in abstract classes
                        if (!node.IsAbstract)
                        {
                            Error($"Abstract method '{sub.Name}' can only be declared in an abstract class. Mark class '{node.Name}' as MustInherit", sub.Line, sub.Column);
                        }
                    }
                    if (_nodeSymbols.TryGetValue(sub, out var subSymbol))
                    {
                        classType.Members[sub.Name] = subSymbol;
                    }
                }
                else if (member is VariableDeclarationNode varDecl && _nodeSymbols.TryGetValue(varDecl, out var varSymbol))
                {
                    classType.Members[varDecl.Name] = varSymbol;
                }
                else if (member is PropertyNode prop && _nodeSymbols.TryGetValue(prop, out var propSymbol))
                {
                    classType.Members[prop.Name] = propSymbol;
                }
                else if (member is EventDeclarationNode evt && classScope.ResolveLocal(evt.Name) is { Kind: SymbolKind.Event } eventSymbol)
                {
                    // A class that inherits it may name it bare: `AddHandler Done, AddressOf Mine`.
                    classType.Members[evt.Name] = eventSymbol;
                }
            }

            // Validate: abstract classes should have at least one abstract member (warning, not error)
            // This is not enforced in VB.NET, but it's a good practice

            // ⛔ A class with NO constructor gets an implicit one that calls the base with no
            // arguments. If the base cannot be called that way, the program is not buildable on ANY
            // backend and nothing said so: measured, MSIL threw
            // `MissingMethodException: Void Base..ctor()`, C# was CS7036 and JavaScript printed
            // `base:undefined`. None of them can invent the arguments, so this is the front end's
            // to catch — VB reports BC30387 here.
            // ⚠ An INSTANCE constructor (#208): a `Shared Sub New` constructs nothing, so a class
            // declaring only that one still has VB's implicit instance constructor.
            if (classType.BaseType != null && !node.Members.Any(m => m is ConstructorNode { IsShared: false }))
            {
                var implicitBase = ResolveImplicitBaseConstructor(
                    classType.BaseType, out var baseNeedsArgs);

                // ⚠ Recorded on the CLASS node, because there is no constructor node to key it on —
                // this class declares none. The IR builder uses it to SYNTHESIZE one when the base
                // constructor takes Optional parameters that an implicit call must fill; without
                // that, `Inherits Base` against `Sub New(Optional a As Integer = 3)` is a legal
                // program with nowhere to put the filled arguments, and every backend emits a bare
                // no-argument base call (CS7036 on C#, MissingMethodException on MSIL).
                if (implicitBase != null)
                {
                    _constructorBindings[node] = implicitBase;
                }

                if (baseNeedsArgs)
                {
                    Error($"Class '{node.Name}' must declare a 'Sub New' because its base class "
                        + $"'{classType.BaseType.Name}' does not have an accessible 'Sub New' that "
                        + "can be called with no arguments", node.Line, node.Column);
                }
            }

            // #208: a class has ONE type initializer (IRClass.TypeInitializer holds one), and a
            // second used to be emitted as a second constructor. VB: BC30269.
            var typeInitializers = node.Members.OfType<ConstructorNode>().Where(c => c.IsShared).ToList();
            if (typeInitializers.Count > 1)
            {
                VbCodedError("BC30269",
                    $"'Shared Sub New()' has multiple definitions with identical signatures in class '{node.Name}'.",
                    typeInitializers[1]);
            }

            ExitScope();
        }

        public void Visit(InterfaceNode node)
        {
            var interfaceType = _typeManager.DefineType(node.Name, TypeKind.Interface);
            // Pass 1 pre-registered it (RegisterClassTypes): consume the record and reuse the type,
            // exactly as Visit(ClassNode) does, so a genuine second `Interface I` still reports.
            if (interfaceType == null && _preRegisteredInterfaces.Remove(node.Name))
                interfaceType = _typeManager.GetType(node.Name);
            if (interfaceType == null)
            {
                Error($"Interface '{node.Name}' is already defined", node.Line, node.Column);
                return;
            }

            var symbol = new Symbol(node.Name, SymbolKind.Interface, interfaceType, node.Line, node.Column);
            if (!_currentScope.Define(symbol))
            {
                Error($"Symbol '{node.Name}' is already defined in this scope", node.Line, node.Column);
            }

            EnterScope(node.Name, ScopeKind.Interface);

            foreach (var method in node.Methods)
            {
                method.Accept(this);

                // ⛔ REGISTER IT AS A MEMBER, as the properties below are. Without this a call
                // through an interface-typed variable found no member and typed as Object:
                // `Dim t As String = s.Name()` was refused as Object→String and `s.Area() + 1` as
                // "Arithmetic operator '+' requires numeric operands" — the interface was usable
                // only by casting back to the class.
                if (GetNodeSymbol(method) is Symbol methodSymbol)
                    interfaceType.Members[method.Name] = methodSymbol;

                // Validate default implementations
                if (!method.IsAbstract && method.Body != null)
                {
                    // Default implementation - validate it
                    // For now, we allow any implementation - the C# compiler will catch issues
                    // Future: Add more strict validation for default interface methods
                }
            }

            // An interface property's type goes through the SAME resolver, and is recorded the
            // SAME way, as a class property's (Visit(PropertyNode)) — so the IR builder reads it
            // with GetNodeType on both paths and the two cannot disagree (ADR-0005 D3: a parallel
            // resolver is forbidden). Nothing else of Visit(PropertyNode) applies: an interface
            // property has no accessor bodies to analyse and declares no symbol here.
            //
            // ⛔ BEFORE THIS NOTHING RESOLVED THEM, and the IR builder invented a class-kinded
            // type from the bare NAME — so `Integer` was a class, a typo'd type name compiled,
            // and on C++ an interface accessor passed a class-kinded type by const& while the
            // implementing class passed it by value.
            foreach (var prop in node.Properties)
            {
                TypeInfo propertyType;
                if (prop.PropertyType != null)
                {
                    propertyType = ResolveTypeReference(prop.PropertyType);
                    if (propertyType == null)
                    {
                        Error($"Unknown property type '{prop.PropertyType.Name}'", prop.Line, prop.Column);
                        propertyType = _typeManager.ObjectType;
                    }
                }
                else
                {
                    propertyType = _typeManager.ObjectType;
                }
                SetNodeType(prop, propertyType);

                // #210: the parser reads `= value` on every property, interface ones included; an
                // interface has no storage to initialize. vbc's number for it is BC36714 (measured).
                if (prop.Initializer != null)
                {
                    VbCodedError("BC36714",
                        $"Expanded Properties cannot be initialized: interface property '{prop.Name}' has no "
                        + "storage, so it cannot take '= value'. Initialize it in the implementing class.",
                        prop);
                }

                // ⛔ AND REGISTER IT AS A MEMBER. Without this a read through an interface-typed
                // variable (`s.Area` with `Dim s As IShape`) found no member and typed as Object:
                // `Dim t As String = s.Area` was refused as Object→String, and on C++ the value
                // landed in a `void*` temp. Accessor-backed by definition — an interface has no
                // storage, so a read always runs the implementing class's getter.
                interfaceType.Members[prop.Name] = new Symbol(prop.Name, SymbolKind.Property, propertyType, prop.Line, prop.Column)
                {
                    Access = AccessModifier.Public,
                    IsAccessorBacked = true,
                    // Task #178: what a use THROUGH the interface is judged by (BC30526/BC30524) —
                    // VB's rule, the receiver's static type decides. Never IsAutoProperty: an
                    // interface has no storage, so the constructor exception cannot apply.
                    IsReadOnly = prop.IsReadOnly,
                    IsWriteOnly = prop.IsWriteOnly
                };
            }

            ExitScope();
        }

        public void Visit(EnumNode node)
        {
            var enumType = _typeManager.GetType(node.Name)
                           ?? _typeManager.DefineType(node.Name, TypeKind.Enum);
            if (enumType == null)
            {
                Error($"Enum '{node.Name}' is already defined", node.Line, node.Column);
                return;
            }

            var symbol = new Symbol(node.Name, SymbolKind.Type, enumType, node.Line, node.Column);
            if (_currentScope.Resolve(node.Name) == null)
            {
                _currentScope.Define(symbol);
            }

            // Define enum members as constants in current scope
            foreach (var member in node.Members)
            {
                var memberName = $"{node.Name}.{member.Name}";
                if (member.Value is LiteralExpressionNode { Value: { } literal })
                    _userEnumMemberValues[memberName] = literal;
                if (_currentScope.Resolve(memberName) == null)
                {
                    _currentScope.Define(new Symbol(
                        memberName,
                        SymbolKind.Constant,
                        enumType,
                        member.Line,
                        member.Column));
                }

                // If member has explicit value, analyze it
                if (member.Value != null)
                {
                    member.Value.Accept(this);
                }
            }
        }

        public void Visit(EnumMemberNode node)
        {
            // Enum members are processed in EnumNode visitor
        }

        public void Visit(TypeNode node)
        {
            var type = _typeManager.DefineType(node.Name, TypeKind.UserDefinedType);
            if (type == null)
            {
                Error($"Type '{node.Name}' is already defined", node.Line, node.Column);
                return;
            }

            var symbol = new Symbol(node.Name, SymbolKind.Type, type, node.Line, node.Column);
            if (!_currentScope.Define(symbol))
            {
                Error($"Symbol '{node.Name}' is already defined in this scope", node.Line, node.Column);
            }

            // Process members
            foreach (var member in node.Members)
            {
                var memberType = ResolveTypeReference(member.Type);
                var memberSymbol = new Symbol(member.Name, SymbolKind.Variable, memberType, member.Line, member.Column);
                type.Members[member.Name] = memberSymbol;
            }
        }

        public void Visit(StructureNode node)
        {
            var type = _typeManager.DefineType(node.Name, TypeKind.Structure);
            if (type == null)
            {
                Error($"Structure '{node.Name}' is already defined", node.Line, node.Column);
                return;
            }

            var symbol = new Symbol(node.Name, SymbolKind.Structure, type, node.Line, node.Column);
            if (!_currentScope.Define(symbol))
            {
                Error($"Symbol '{node.Name}' is already defined in this scope", node.Line, node.Column);
            }

            // #230: a Structure that declares more than fields is analyzed as a class's members are
            // — its own scope, typed as the Structure, so `Me`, a bare member name and a lambda
            // inside a member resolve exactly as they do in a Class. A fields-only Structure
            // takes none of this and is analyzed as it always was.
            Scope structureScope = null;
            if (node.NonFieldMembers.Count > 0)
            {
                // Every member's signature first, so a member names one declared BELOW it (pass 1
                // does this for a Class; a Structure is defined here, in pass 2). Each entry is
                // overwritten below by the fully analyzed symbol. Also records the Shared members;
                // and the Operator declarations, which pass 1 records for a Class.
                var members = node.AsClassMembers();
                PopulateClassMemberSignatures(members, type, includeConstructors: false);
                RegisterUserOperators(members);
                structureScope = EnterScope(node.Name, ScopeKind.Class);
                structureScope.ClassType = type;
            }

            // Process members
            foreach (var member in node.Members)
            {
                var memberType = ResolveTypeReference(member.Type);

                // A SIZED array member of a Structure has no lowering that both backends can
                // honor, so it is refused rather than allowed to diverge. A struct value is
                // produced by default-initialization (`Dim g As Bag`), which in .NET means
                // `default(Bag)` — and `default` bypasses any field initializer, so the array
                // would be null however it was declared. C# says so outright (CS8983: a struct
                // with field initializers must declare a constructor), and VB.NET refuses the
                // same declaration for the same reason. The C++ backend WOULD size it, as a
                // value std::vector member, which is exactly the silent divergence to avoid.
                // An UNSIZED member (`Public Items() As Integer`) is an ordinary reference field
                // and stays legal.
                if (memberType?.Kind == TypeKind.Array && memberType.ArraySize > 0)
                {
                    Error($"Structure member '{member.Name}' cannot declare an array size. A "
                          + "structure is default-initialized, so the storage would never be "
                          + "allocated. Declare it unsized ('" + member.Name + "() As "
                          + (memberType.ElementType?.Name ?? "Object")
                          + "') and assign it, or use a Class.",
                          member.Line, member.Column);
                }

                // #230: VB's BC30435 — nothing derives from a Structure, so nothing in it can be
                // Protected. The class member parser reads the modifier; the old field grammar did not.
                if (member.Access == AccessModifier.Protected)
                    VbCodedError("BC30435", "Members in a Structure cannot be declared 'Protected'.", member);

                // #230: VB's BC31049. The class member parser reads `= value` on a field; a
                // Structure is default-initialized (`Dim s As P` runs no constructor), so an
                // INSTANCE initializer would never run. A Shared one runs once, as a class's does.
                if (member.Initializer != null && !member.IsStatic)
                {
                    VbCodedError("BC31049",
                        "Initializers on structure members are valid only for 'Shared' members and constants.",
                        member);
                }
                else
                {
                    member.Initializer?.Accept(this);
                }

                var memberSymbol = new Symbol(member.Name, SymbolKind.Variable, memberType, member.Line, member.Column);
                type.Members[member.Name] = memberSymbol;
                // #230: in the Structure's own scope too, as a class field is, so a member body
                // finds it before anything of the same name outside the Structure.
                structureScope?.Define(memberSymbol);
                // Record the RESOLVED type on the member node. IRBuilder.Visit(StructureNode)
                // reads it from here; without it that fallback rebuilt a type from the bare
                // NAME, which silently discarded every modifier the type reference carried —
                // so `Public Items() As Integer` became a scalar `int32_t Items`, and the
                // struct's array member could not be indexed on either backend.
                SetNodeType(member, memberType);
            }

            if (structureScope != null)
            {
                AnalyzeStructureNonFieldMembers(node, type);
                ExitScope();
            }
        }

        /// <summary>
        /// #230: a Structure's methods, properties, constructors and constants, analyzed in the
        /// Structure's scope exactly as <see cref="Visit(ClassNode)"/> analyzes a class's, each
        /// registered as a member of the Structure's type; then the constructor rules VB has for a
        /// Structure. A lambda inside one is judged at each name it uses
        /// (<see cref="CheckStructureInstanceMemberInLambda"/>, BC36638).
        /// </summary>
        private void AnalyzeStructureNonFieldMembers(StructureNode node, TypeInfo type)
        {
            foreach (var member in node.NonFieldMembers)
            {
                member.Accept(this);
                switch (member)
                {
                    case FunctionNode func when _nodeSymbols.TryGetValue(func, out var funcSymbol):
                        type.Members[func.Name] = funcSymbol;
                        break;
                    case SubroutineNode sub when _nodeSymbols.TryGetValue(sub, out var subSymbol):
                        type.Members[sub.Name] = subSymbol;
                        break;
                    case PropertyNode prop when _nodeSymbols.TryGetValue(prop, out var propSymbol):
                        type.Members[prop.Name] = propSymbol;
                        break;
                }
            }

            // VB's BC30629: a Structure always has its parameterless constructor — the one that
            // zeroes it, which `Dim s As P` and `New P()` both mean — so none may be declared.
            foreach (var constructor in node.NonFieldMembers.OfType<ConstructorNode>())
            {
                if (!constructor.IsShared && constructor.Parameters.Count == 0)
                    VbCodedError("BC30629",
                        "Structures cannot declare a non-shared 'Sub New' with no parameters.", constructor);
            }

            // VB's BC36713, the auto-property twin of BC31049: an INSTANCE initializer would run in
            // a constructor, and `Dim s As P` runs none.
            foreach (var prop in node.NonFieldMembers.OfType<PropertyNode>())
            {
                if (prop.IsAuto && prop.Initializer != null && !prop.IsStatic)
                    VbCodedError("BC36713",
                        "Auto-implemented Properties contained in Structures cannot have initializers unless they "
                        + "are marked 'Shared'.", prop);
            }

            // VB's BC30435 (see the field loop in Visit(StructureNode)), for the other members.
            foreach (var member in node.NonFieldMembers)
            {
                var access = member switch
                {
                    FunctionNode f => f.Access,
                    SubroutineNode s => s.Access,
                    PropertyNode p => p.Access,
                    ConstructorNode c => c.Access,
                    _ => AccessModifier.Public
                };
                if (access == AccessModifier.Protected)
                    VbCodedError("BC30435", "Members in a Structure cannot be declared 'Protected'.", member);
            }

            // VB's BC30269, as Visit(ClassNode) reports it: one type initializer per type.
            var typeInitializers = node.NonFieldMembers.OfType<ConstructorNode>().Where(c => c.IsShared).ToList();
            if (typeInitializers.Count > 1)
            {
                VbCodedError("BC30269",
                    $"'Shared Sub New()' has multiple definitions with identical signatures in structure '{node.Name}'.",
                    typeInitializers[1]);
            }
        }

        /// <summary>
        /// ⭐ #230 — VB's BC36638, "Instance members and 'Me' cannot be used within a lambda
        /// expression in structures.": inside a lambda, at any nesting depth, written in a member of
        /// a Structure, an explicit <c>Me</c> (<paramref name="symbol"/> null) or a bare name bound
        /// to an INSTANCE member of that Structure — a field, property or method, not Shared and not
        /// a constant (<see cref="IsInstanceMemberUnderConstruction"/>'s rule). The lambda would hold
        /// a COPY of the value, so VB refuses it; this reports it before any backend runs, so every
        /// backend refuses it alike (ClosureLowering's ADR-0010 D6 refusal stays as the backstop).
        /// A local, a parameter and a Shared member are not reported.
        /// </summary>
        private void CheckStructureInstanceMemberInLambda(Symbol symbol, IdentifierExpressionNode at)
        {
            if (InnermostLambdaScope() == null) return;
            if (_currentScope.GetClassScope()?.ClassType is not { Kind: TypeKind.Structure }) return;
            if (symbol != null && !IsInstanceMemberUnderConstruction(symbol, at.Name)) return;

            LambdaBoundaryError(
                "BC36638", "Instance members and 'Me' cannot be used within a lambda expression in structures.", at);
        }

        public void Visit(UnionNode node)
        {
            var type = _typeManager.DefineType(node.Name, TypeKind.Union);
            if (type == null)
            {
                Error($"Union '{node.Name}' is already defined", node.Line, node.Column);
                return;
            }

            var symbol = new Symbol(node.Name, SymbolKind.Type, type, node.Line, node.Column);
            if (!_currentScope.Define(symbol))
            {
                Error($"Symbol '{node.Name}' is already defined in this scope", node.Line, node.Column);
            }

            // Process members - in a union, all members share the same memory location
            foreach (var member in node.Members)
            {
                var memberType = ResolveTypeReference(member.Type);
                var memberSymbol = new Symbol(member.Name, SymbolKind.Variable, memberType, member.Line, member.Column);
                type.Members[member.Name] = memberSymbol;
            }
        }

        public void Visit(FunctionNode node)
        {
            // Check if there's an existing symbol (could be pre-registered or stdlib)
            var existing = _currentScope.ResolveLocal(node.Name);
            Symbol symbol;
            
            if (existing != null)
            {
                // Allow overriding stdlib functions (line 0 means stdlib)
                if (existing.Line == 0 && existing.Column == 0)
                {
                    // Remove the stdlib definition to allow user override
                    _currentScope.Symbols.Remove(node.Name);
                    symbol = new Symbol(node.Name, SymbolKind.Function, null, node.Line, node.Column);
                    _currentScope.Define(symbol);
                }
                else if (existing.Line == node.Line && existing.Column == node.Column)
                {
                    // Pre-registered by RegisterFunctionSignature - use existing symbol
                    symbol = existing;
                }
                else
                {
                    Error(AlreadyDefinedMessage("Function", node.Name, existing), node.Line, node.Column);
                    symbol = new Symbol(node.Name, SymbolKind.Function, null, node.Line, node.Column);
                }
            }
            else
            {
                symbol = new Symbol(node.Name, SymbolKind.Function, null, node.Line, node.Column);
                _currentScope.Define(symbol);
            }
            
            // ⛔ LOAD-BEARING, and it was removed once on a wrong measurement. This re-records
            // the fully typed pass-2 symbol over pass 1's stand-in, and every call a Module makes
            // to its own procedure BELOW the declaration resolves through that record
            // (PreferModuleProcedure). Pass 1 types a RETURN type by bare name — `Task(Of
            // Integer)` is looked up as "Task" and lands on Object — so without this,
            // `Dim t As Task(Of Integer) = GetCount()` was refused: "Cannot assign value of type
            // 'Object' to variable of type 'Task'" (TaskResultTests, three rows). The mutation
            // that drops this survived the fixture because it probed PARAMETER types only; the
            // full suite found the return-type shape, and the fixture now has it.
            symbol.Access = node.Access;
            AttachOwningModule(symbol);

            // Enter function scope
            var functionScope = EnterScope(node.Name, ScopeKind.Function);

            // Register generic type parameters as symbols in the function scope BEFORE resolving return type
            var genericTypeParams = new List<TypeInfo>();
            foreach (var genericParam in node.GenericParameters)
            {
                var typeParamType = MakeTypeParameter(genericParam, node.GenericTypeParams);
                var typeParamSymbol = new Symbol(genericParam, SymbolKind.TypeParameter, typeParamType, node.Line, node.Column);
                functionScope.Define(typeParamSymbol);
                genericTypeParams.Add(typeParamType);
            }
            symbol.GenericParameters.Clear();
            symbol.GenericParameters.AddRange(genericTypeParams);

            // Now resolve return type (type parameters are in scope)
            var returnType = ResolveTypeReference(node.ReturnType);
            symbol.ReturnType = returnType;
            symbol.Type = returnType;
            functionScope.ReturnType = returnType;
            functionScope.IsAsync = node.IsAsync;

            // #219 / #249: `F = v` inside F names F's implicit return variable.
            DeclareReturnVariable(functionScope, node, node.Name, returnType, SymbolKind.Function,
                inaccessible: node.IsAsync || node.IsIterator, node.Line, node.Column);

            SetNodeSymbol(node, symbol);
            SetNodeType(node, returnType);

            // Process parameters (clear first — may have been pre-populated by RegisterFunctionSignature)
            symbol.Parameters.Clear();
            foreach (var param in node.Parameters)
            {
                param.Accept(this);
                if (_nodeSymbols.TryGetValue(param, out var paramSymbol))
                {
                    symbol.Parameters.Add(paramSymbol);
                }
            }

            // Set static context if this is a static function
            var wasInStaticContext = _inStaticContext;
            if (node.IsStatic)
            {
                _inStaticContext = true;
            }

            // Process body
            if (node.Body != null && !node.IsAbstract)
            {
                node.Body.Accept(this);
            }

            // Restore static context
            _inStaticContext = wasInStaticContext;

            ExitScope();
        }

        public void Visit(SubroutineNode node)
        {
            // Check if there's an existing symbol (could be pre-registered or stdlib)
            var existing = _currentScope.ResolveLocal(node.Name);
            Symbol symbol;
            
            if (existing != null)
            {
                // Allow overriding stdlib functions (line 0 means stdlib)
                if (existing.Line == 0 && existing.Column == 0)
                {
                    _currentScope.Symbols.Remove(node.Name);
                    symbol = new Symbol(node.Name, SymbolKind.Subroutine, _typeManager.VoidType, node.Line, node.Column);
                    _currentScope.Define(symbol);
                }
                else if (existing.Line == node.Line && existing.Column == node.Column)
                {
                    // Pre-registered by RegisterSubSignature - use existing symbol
                    symbol = existing;
                }
                else
                {
                    Error(AlreadyDefinedMessage("Subroutine", node.Name, existing), node.Line, node.Column);
                    symbol = new Symbol(node.Name, SymbolKind.Subroutine, _typeManager.VoidType, node.Line, node.Column);
                }
            }
            else
            {
                symbol = new Symbol(node.Name, SymbolKind.Subroutine, _typeManager.VoidType, node.Line, node.Column);
                _currentScope.Define(symbol);
            }
            
            symbol.ReturnType = _typeManager.VoidType;
            symbol.Access = node.Access;
            AttachOwningModule(symbol);
            SetNodeSymbol(node, symbol);

            // Enter subroutine scope
            var subScope = EnterScope(node.Name, ScopeKind.Subroutine);
            subScope.ReturnType = _typeManager.VoidType;
            subScope.IsAsync = node.IsAsync;

            // Register generic type parameters as symbols in the subroutine scope
            var genericTypeParams = new List<TypeInfo>();
            foreach (var genericParam in node.GenericParameters)
            {
                var typeParamType = MakeTypeParameter(genericParam, node.GenericTypeParams);
                var typeParamSymbol = new Symbol(genericParam, SymbolKind.TypeParameter, typeParamType, node.Line, node.Column);
                subScope.Define(typeParamSymbol);
                genericTypeParams.Add(typeParamType);
            }
            symbol.GenericParameters.Clear();
            symbol.GenericParameters.AddRange(genericTypeParams);

            // Process parameters (clear first — may have been pre-populated by RegisterSubSignature)
            symbol.Parameters.Clear();
            foreach (var param in node.Parameters)
            {
                param.Accept(this);
                if (_nodeSymbols.TryGetValue(param, out var paramSymbol))
                {
                    symbol.Parameters.Add(paramSymbol);
                }
            }

            // Set static context if this is a static subroutine
            var wasInStaticContext = _inStaticContext;
            if (node.IsStatic)
            {
                _inStaticContext = true;
            }

            // Process body
            if (node.Body != null)
            {
                node.Body.Accept(this);
            }

            // Restore static context
            _inStaticContext = wasInStaticContext;

            ExitScope();
        }

        public void Visit(ParameterNode node)
        {
            var paramType = ResolveTypeReference(node.Type);
            var symbol = new Symbol(node.Name, SymbolKind.Parameter, paramType, node.Line, node.Column)
            {
                IsOptional = node.IsOptional,
                IsParamArray = node.IsParamArray,
                IsByRef = node.IsByRef,
                DefaultValueExpression = node.DefaultValue
            };

            if (!_currentScope.Define(symbol))
            {
                Error($"Parameter '{node.Name}' is already defined", node.Line, node.Column);
            }

            SetNodeSymbol(node, symbol);
            SetNodeType(node, paramType);

            // Check default value type
            if (node.DefaultValue != null)
            {
                node.DefaultValue.Accept(this);
                var defaultType = GetNodeType(node.DefaultValue);

                // `Optional c As C = Nothing` (#173)
                if (JudgeNothingConversion(node.DefaultValue, paramType))
                {
                    // admitted: a null reference, or a value type's default (#186)
                }
                else if (!paramType.IsAssignableFrom(defaultType))
                {
                    Error($"Default value type '{defaultType}' is not compatible with parameter type '{paramType}'",
                          node.Line, node.Column);
                }
            }
        }

        public void Visit(VariableDeclarationNode node)
        {
            TypeInfo varType;

            if (node.IsAuto)
            {
                // Type inference from initializer
                if (node.Initializer == null)
                {
                    Error($"Auto variable '{node.Name}' must have an initializer", node.Line, node.Column);
                    varType = _typeManager.ObjectType;
                }
                else if (node.Initializer is LiteralExpressionNode nothingLit &&
                         nothingLit.LiteralType == TokenType.Nothing)
                {
                    Error($"Cannot infer type for variable '{node.Name}' from 'Nothing'. Specify a type: Dim {node.Name} As <Type> = Nothing",
                          node.Line, node.Column);
                    varType = _typeManager.ObjectType;
                }
                else
                {
                    node.Initializer.Accept(this);
                    varType = GetNodeType(node.Initializer);
                    if (varType == null)
                    {
                        Error($"Cannot infer type for variable '{node.Name}'", node.Line, node.Column);
                        varType = _typeManager.ObjectType;
                    }
                    // A type-inferred capture of an OPAQUE foreign (::-qualified) C++ expression
                    // has no real inferred type — the member-access result is a synthetic
                    // member-path pseudo-type (e.g. "probe::Widget::compute"), not a C++ type.
                    // The C++ backend emits `auto x = expr;` for these, which is only legal when
                    // the declaration folds into its initializer at a point no `goto` can jump
                    // over (MSVC C2362). A declaration directly in the function body (entry block)
                    // is fine; one nested inside an If/For/While/Try body is not, so reject it
                    // with an actionable diagnostic rather than emit non-compiling C++.
                    if (varType != null && varType.Kind == TypeKind.Foreign
                        && IsInsideControlFlowBlock())
                    {
                        Error($"Cannot infer the type of an opaque C++ expression for variable '{node.Name}' " +
                              $"inside a control-flow block. Declare an explicit type, e.g. " +
                              $"'Dim {node.Name} As <cpp::type> = ...'",
                              node.Line, node.Column);
                    }
                }
            }
            else
            {
                varType = ResolveTypeReference(node.Type);
                if (varType == null)
                {
                    Error($"Unknown type '{node.Type?.Name ?? "null"}' for variable '{node.Name}'", node.Line, node.Column);
                    varType = _typeManager.ObjectType;
                }
            }

            var symbol = new Symbol(node.Name, SymbolKind.Variable, varType, node.Line, node.Column);
            symbol.Access = node.Access;

            if (!_currentScope.Define(symbol))
            {
                Error($"Variable '{node.Name}' is already defined in this scope", node.Line, node.Column);
            }
            AttachOwningModule(symbol);

            // Task #174, before the initializer: VB scopes a local over its own initializer, so a
            // lambda in it that declares the same name hides THIS one.
            CheckLambdaLocalHides(node);
            ReportLambdaLocalsHiddenBy(symbol);

            SetNodeSymbol(node, symbol);
            SetNodeType(node, varType);

            // Check initializer type
            if (node.Initializer != null && !node.IsAuto)
            {
                CheckDeclaredInitializer(node.Initializer, varType, "variable", node.Name, node.Line, node.Column);
            }
        }

        /// <summary>
        /// The checks a declaration's <c>= value</c> gets against its DECLARED type: the value is
        /// analyzed in that type's context, then judged for <c>Nothing</c>, for a type that does not
        /// convert, and for a constant that does not fit (BC30439). One body for the two declarations
        /// that carry one — a <c>Dim</c> (local, module-level or class field) and, #210, an
        /// auto-property — so a property initializer is judged exactly as the field written in its
        /// place would be. <paramref name="kind"/> ("variable" / "property") only words the messages.
        /// </summary>
        private void CheckDeclaredInitializer(
            ExpressionNode initializer, TypeInfo varType, string kind, string name, int line, int column)
        {
            // Let lambdas infer their parameter types from the declared type, and a lambda
            // or AddressOf convert to a user Delegate (#187)
            if (IsDelegateTargetedExpression(initializer))
                _lambdaTargetType = varType;

            initializer.Accept(this);
            // Spec 6.1: a Dim initializer is a Decimal context — a numeric
            // literal converts from its source text and retypes to Decimal.
            TryRetypeLiteralToDecimal(initializer, varType);
            TargetTypeEmptyArrayLiteral(initializer, varType);
            var initType = GetNodeType(initializer);

            // A `::` foreign VALUE converts to whatever it is declared as — `Dim v As Integer
            // = ::getValue()` used to die here ("Cannot assign value of type '::getValue' to
            // variable of type 'Integer'"), the first wall a `::` user hit. Plan 2 Task 7.
            // `= Nothing` is judged on its own (#173) — a class field's and a module-level
            // Dim's initializer come through here too.
            if (JudgeNothingConversion(initializer, varType))
            {
                // admitted: a null reference, or a value type's default (#186)
            }
            else if (initType != null && initType.Kind != TypeKind.Foreign && !varType.IsAssignableFrom(initType)
                && !IsNumericLiteralAssignable(initializer, varType, initType))
            {
                var errorMsg = $"Cannot assign value of type '{initType.Name}' to {kind} of type '{varType.Name}'";
                var hint = GetTypeConversionHint(initType, varType);
                if (hint != null)
                    errorMsg += $". {hint}";
                Error(errorMsg, line, column);
            }

            // ⛔ BC30439. The check above asks whether the TYPE converts; this one asks
            // whether the VALUE survives it. `Dim b As Byte = 300` passes the first (a
            // numeric literal may initialize any numeric type) and then means four different
            // things — see CheckConstantFitsNumericTarget. Covers LOCAL and MODULE scope
            // together: the IR builder has two separate narrowing paths for them, and this is
            // the one node both come through.
            CheckConstantFitsNumericTarget(
                initializer, varType, $"the initializer for {kind} '{name}'",
                line, column);
        }

        public void Visit(TupleDeconstructionNode node)
        {
            // Analyze the initializer
            node.Initializer.Accept(this);
            var initType = GetNodeType(node.Initializer);

            // Define each variable in the tuple
            for (int i = 0; i < node.Variables.Count; i++)
            {
                var (varName, varTypeRef) = node.Variables[i];

                TypeInfo varType;
                if (varTypeRef != null)
                {
                    varType = ResolveTypeReference(varTypeRef);
                }
                else if (initType?.TupleElementTypes != null && i < initType.TupleElementTypes.Count)
                {
                    varType = initType.TupleElementTypes[i];
                }
                else
                {
                    varType = _typeManager.ObjectType;
                }

                var symbol = new Symbol(varName, SymbolKind.Variable, varType, node.Line, node.Column);

                if (!_currentScope.Define(symbol))
                {
                    Error($"Variable '{varName}' is already defined in this scope", node.Line, node.Column);
                }
            }
        }

        public void Visit(ConstantDeclarationNode node)
        {
            // #123: `Const X = expr` with no As clause takes the type of its constant expression,
            // as VB does — 800 is Integer, 800L Long, 3.14 Double, "s" String, A * 2.0 Double. It is
            // decided AFTER the value is analyzed, and every rule below then runs against it
            // unchanged (it trivially fits the type it came from).
            var inferred = node.Type == null;
            var constType = inferred ? null : ResolveTypeReference(node.Type);

            if (node.Value == null)
            {
                Error($"Constant '{node.Name}' must have a value", node.Line, node.Column);
                if (inferred) constType = _typeManager.ObjectType;
            }
            else
            {
                node.Value.Accept(this);
                if (inferred) constType = InferUntypedConstantType(node);
                // Same two rules as a Dim initializer (see Visit(VariableDeclarationNode)), which
                // this site used to skip: `Const X As Single = 2.5` and `Const D As Decimal = 2.5`
                // were rejected ("Constant value type 'Double' is not compatible with declared type
                // 'Single'") while `Dim x As Single = 2.5` compiled — so a Single constant needed
                // an F suffix that no Dim did. Spec 6.1 makes the initializer a Decimal context,
                // and a numeric literal may initialise any numeric type (VB constant conversion);
                // CheckConstantFitsNumericTarget below still rejects a value that does not fit.
                TryRetypeLiteralToDecimal(node.Value, constType);
                var valueType = GetNodeType(node.Value);

                if (!constType.IsAssignableFrom(valueType)
                    && !IsNumericLiteralAssignable(node.Value, constType, valueType))
                {
                    Error($"Constant value type '{valueType}' is not compatible with declared type '{constType}'",
                          node.Line, node.Column);
                }

                // A Const is a constant expression by construction, so this is the site BC30439
                // is named for. Measured before the check: `Const KB As Byte = 300` narrowed to
                // 44 on JavaScript, where the `Dim` spelling of the same thing kept 300 — the two
                // did not even agree with each other.
                CheckConstantFitsNumericTarget(
                    node.Value, constType, $"the value of constant '{node.Name}'",
                    node.Line, node.Column);
            }

            var symbol = new Symbol(node.Name, SymbolKind.Constant, constType, node.Line, node.Column);
            symbol.IsConstant = true;
            // Record the folded value so later declarations can consume it — `Dim a(N) As Integer`
            // needs N's value at analysis time to size the array. Best-effort: a constant whose
            // initializer does not fold simply has no value here, and a use that REQUIRES one
            // reports at the use site (where the diagnostic can point at the failing expression).
            if (node.Value != null && TryFoldConstantInt(node.Value, out var constantInt))
                symbol.ConstantValue = constantInt;

            if (!_currentScope.Define(symbol))
            {
                Error($"Constant '{node.Name}' is already defined in this scope", node.Line, node.Column);
            }
            AttachOwningModule(symbol);
            ReportLambdaLocalsHiddenBy(symbol);   // task #174: a local Const declared below a lambda

            SetNodeSymbol(node, symbol);
            SetNodeType(node, constType);
        }

        /// <summary>
        /// #123 — the type of <c>Const X = expr</c> written without an As clause: the analyzed type
        /// of the (already visited) value, exactly as VB types it. ⚠ <c>Nothing</c> has no type to
        /// give, and is refused with the same advice as <c>Dim x = Nothing</c>: VB would make the
        /// constant Object, which BasicLang does not infer for a Dim either.
        /// </summary>
        private TypeInfo InferUntypedConstantType(ConstantDeclarationNode node)
        {
            if (IsNothingLiteral(node.Value))
            {
                Error($"Cannot infer a type for constant '{node.Name}' from 'Nothing'. Specify a type: " +
                      $"Const {node.Name} As <Type> = Nothing", node.Line, node.Column);
                return _typeManager.ObjectType;
            }

            var valueType = GetNodeType(node.Value);
            if (valueType == null || valueType.Kind == TypeKind.Void)
            {
                Error($"Cannot infer a type for constant '{node.Name}'. Specify a type: " +
                      $"Const {node.Name} As <Type> = ...", node.Line, node.Column);
                return _typeManager.ObjectType;
            }

            return valueType;
        }

        /// <summary>
        /// #123 — the type a SIGNATURE pass (a sibling unit's stand-in, a module member recorded
        /// before its unit is analyzed) gives a constant: its declared type, or for an untyped
        /// <c>Const X = 800</c> the type of a literal initializer (optionally signed), by the SAME
        /// mapping <see cref="Visit(LiteralExpressionNode)"/> uses. Anything else is null — the
        /// caller's Object stand-in, exactly what an untyped <c>Dim x = …</c> gets there — until the
        /// unit's own analysis records the real type.
        /// </summary>
        private TypeInfo SignatureTypeOfConstant(ConstantDeclarationNode constant)
        {
            if (constant.Type != null) return ResolveSiblingSignatureType(constant.Type);

            var value = constant.Value is UnaryExpressionNode { Operator: "-" or "+", IsPostfix: false } sign
                ? sign.Operand
                : constant.Value;
            return value is LiteralExpressionNode literal && literal.LiteralType != TokenType.Nothing
                ? LiteralTypeOf(literal.LiteralType)
                : null;
        }

        public void Visit(TypeDefineNode node)
        {
            var baseType = ResolveTypeReference(node.BaseType);

            // Create alias
            var aliasType = new TypeInfo(node.AliasName, baseType.Kind)
            {
                BaseType = baseType
            };

            if (_typeManager.DefineType(node.AliasName, baseType.Kind) == null)
            {
                Error($"Type alias '{node.AliasName}' is already defined", node.Line, node.Column);
            }
        }

        public void Visit(TemplateDeclarationNode node)
        {
            // Register generic type parameters in the current scope before processing declaration
            var registeredTypeParams = new List<TypeInfo>();

            foreach (var typeParamName in node.TypeParameters)
            {
                // Create a type parameter type
                var typeParamType = new TypeInfo(typeParamName, TypeKind.TypeParameter);
                registeredTypeParams.Add(typeParamType);

                // Define type parameter as a symbol in the current scope
                var typeParamSymbol = new Symbol(typeParamName, SymbolKind.TypeParameter, typeParamType, node.Line, node.Column);
                _currentScope.Define(typeParamSymbol);
            }

            // If the declaration is a class or function, inject the generic parameters
            if (node.Declaration != null)
            {
                // Pass type parameters to the inner declaration if it supports them
                if (node.Declaration is ClassNode classNode)
                {
                    // Add type parameters to the class if not already present
                    foreach (var typeParam in node.TypeParameters)
                    {
                        if (!classNode.GenericParameters.Contains(typeParam))
                        {
                            classNode.GenericParameters.Add(typeParam);
                        }
                    }
                }
                else if (node.Declaration is FunctionNode funcNode)
                {
                    foreach (var typeParam in node.TypeParameters)
                    {
                        if (!funcNode.GenericParameters.Contains(typeParam))
                        {
                            funcNode.GenericParameters.Add(typeParam);
                        }
                    }
                }
                else if (node.Declaration is SubroutineNode subNode)
                {
                    foreach (var typeParam in node.TypeParameters)
                    {
                        if (!subNode.GenericParameters.Contains(typeParam))
                        {
                            subNode.GenericParameters.Add(typeParam);
                        }
                    }
                }

                node.Declaration.Accept(this);
            }
        }

        public void Visit(DelegateDeclarationNode node)
        {
            var delegateType = _typeManager.DefineType(node.Name, TypeKind.Delegate);
            if (delegateType == null)
            {
                Error($"Delegate '{node.Name}' is already defined", node.Line, node.Column);
                return;
            }

            var returnType = ResolveTypeReference(node.ReturnType);
            var parameters = new List<Symbol>();

            // ⛔ The parameters are the DECLARATION's own, so they get a scope of their own. They
            // used to be defined in the ENCLOSING scope — the global one, for a top-level
            // Delegate — so `msg` of `Delegate Sub Notify(msg As String)` leaked as a name every
            // procedure could read, and a second delegate with a parameter of the same name was
            // refused ("Parameter 'msg' is already defined"). Measured on the pre-#187 compiler.
            EnterScope($"Delegate {node.Name}", ScopeKind.Function);
            try
            {
                foreach (var param in node.Parameters)
                {
                    param.Accept(this);
                    if (_nodeSymbols.TryGetValue(param, out var paramSymbol))
                    {
                        parameters.Add(paramSymbol);
                    }
                }
            }
            finally
            {
                ExitScope();
            }

            // #187: the signature a lambda, an AddressOf and an invocation are judged against —
            // see TypeInfo.DelegateSignature and DelegateShapeOf. On the node too, for the IR
            // builder's IRDelegate, which declared its types from bare names.
            var symbol = RecordDelegateSignature(delegateType, node, returnType, parameters);
            SetNodeSymbol(node, symbol);

            if (!_currentScope.Define(symbol))
            {
                Error($"Delegate '{node.Name}' is already defined in this scope", node.Line, node.Column);
            }
        }

        /// <summary>
        /// The symbol a <c>Delegate</c> declaration defines — <see cref="SymbolKind.Class"/>, as a
        /// type's is — recorded as <paramref name="delegateType"/>'s signature
        /// (<see cref="TypeInfo.DelegateSignature"/>), which is what makes the type a user delegate
        /// to every consumer (<see cref="DelegateShapeOf"/>). <paramref name="returnType"/> is
        /// <c>Void</c> (or null) for a <c>Delegate Sub</c>.
        ///
        /// <para>#202: ONE shape for the three places a delegate type is built from its declaration —
        /// the declaring file's own visit, a not-yet-compiled sibling file's signature sweep
        /// (<see cref="RegisterSiblingDelegateSignatures"/>) and the LSP's project collector — each
        /// resolving the parameter and return types its own way.</para>
        /// </summary>
        internal static Symbol RecordDelegateSignature(TypeInfo delegateType, DelegateDeclarationNode node,
            TypeInfo returnType, IEnumerable<Symbol> parameters)
        {
            var symbol = new Symbol(node.Name, SymbolKind.Class, delegateType, node.Line, node.Column)
            {
                ReturnType = returnType
            };
            symbol.Parameters.AddRange(parameters);
            delegateType.DelegateSignature = symbol;
            return symbol;
        }

        public void Visit(ExtensionMethodNode node)
        {
            // Verify extended type exists
            var extendedType = ResolveDeclaredTypeAcrossUnits(node.ExtendedType);
            if (extendedType == null)
            {
                Error($"Cannot extend unknown type '{node.ExtendedType}'", node.Line, node.Column);
            }

            if (node.Method != null)
            {
                node.Method.Accept(this);
            }
        }

        public void Visit(ExternDeclarationNode node)
        {
            // Validate extern declaration
            if (string.IsNullOrEmpty(node.Name))
            {
                Error("Extern declaration must have a name", node.Line, node.Column);
                return;
            }

            // Validate parameters
            foreach (var param in node.Parameters)
            {
                param.Accept(this);
            }

            // Determine return type
            var returnType = _typeManager.GetType("Void");
            if (node.IsFunction && node.ReturnType != null)
            {
                returnType = _typeManager.GetType(node.ReturnType.Name);
                if (returnType == null)
                {
                    Error($"Unknown return type '{node.ReturnType.Name}' for extern '{node.Name}'", node.Line, node.Column);
                    returnType = _typeManager.GetType("Void");
                }
            }

            // Register extern as a function/sub in the symbol table
            var symbolKind = node.IsFunction ? SymbolKind.Function : SymbolKind.Subroutine;
            var externSymbol = new Symbol(node.Name, symbolKind, returnType, node.Line, node.Column)
            {
                ReturnType = returnType,
                IsExtern = true,
                ExternImplementations = new Dictionary<string, string>(node.PlatformImplementations)
            };

            // Add parameters to the symbol
            foreach (var param in node.Parameters)
            {
                var paramType = _typeManager.GetType(param.Type?.Name ?? "Object");
                var paramSymbol = new Symbol(param.Name, SymbolKind.Parameter, paramType, param.Line, param.Column);
                externSymbol.Parameters.Add(paramSymbol);
            }

            if (!_currentScope.Define(externSymbol))
            {
                Error($"Extern '{node.Name}' is already defined in this scope", node.Line, node.Column);
            }
        }

        public void Visit(UsingDirectiveNode node)
        {
            // Track the using directive for module resolution
            UsingInfo usingInfo = null;
            if (_moduleRegistry != null && _currentUnit != null)
            {
                usingInfo = new UsingInfo(node.Namespace, node.Line, node.Column, node.IsNetNamespace, node.Alias);
                _currentUnit.Usings.Add(usingInfo);
            }

            if (!node.IsNetNamespace)
            {
                // Resolve namespace and import symbols (for BasicLang modules)
                var files = usingInfo != null
                    ? _moduleResolver?.ResolveNamespace(node.Namespace, _currentUnit.FilePath)
                    : null;
                if (files != null && files.Count > 0)
                {
                    usingInfo.ResolvedPaths.AddRange(files);

                    // Import symbols from each file
                    foreach (var file in files)
                    {
                        ImportSymbolsFromFile(file, node.Line, node.Column);
                    }
                    return;
                }

                // Not a resolvable BasicLang module — treat it as an external
                // .NET namespace root (e.g. 'Using Avalonia'). The parser only
                // whitelists System/Microsoft/Windows/Mono as single-word .NET
                // namespaces, so third-party roots land here; dropping them
                // silently made the generated C# fail with CS0246 on every
                // type from that namespace.
                node.IsNetNamespace = true;
                if (usingInfo != null)
                {
                    usingInfo.IsNetNamespace = true;
                }
            }

            // Track .NET namespaces for type resolution; passed through to the
            // backend which emits the C# using directive.
            _netNamespaces.Add(node.Namespace);
            _typeRegistry?.LoadNamespace(node.Namespace);
        }

        public void Visit(ImportDirectiveNode node)
        {
            // Check if this is an external library import
            if (node.IsExternalLibrary)
            {
                LoadExternalLibrary(node);
                return;
            }

            // Track the imported module for shorthand access (no prefix needed)
            _importedModules.Add(node.Module);
            _writtenImports.Add(node.Module);

            // Verify the module exists in the project symbol table
            if (_projectSymbols != null && !_projectSymbols.HasModule(node.Module))
            {
                // Module not found in project. When a module registry is
                // configured (multi-file compiler pipeline) it resolves imports
                // below and reports its own error. Without one (LSP / project
                // symbol table analysis) the import is unresolvable — unless the
                // caller marked it indeterminate (unparseable sibling, module-
                // named subdirectory), in which case erroring would flag valid
                // code the compiler accepts.
                if (_moduleRegistry == null &&
                    (_indeterminateImports == null || !_indeterminateImports.Contains(node.Module)))
                {
                    Error($"Cannot resolve import '{node.Module}'", node.Line, node.Column);
                }
            }

            // Track the import directive for module resolution (legacy support)
            if (_moduleRegistry != null && _currentUnit != null)
            {
                var importInfo = new ImportInfo(node.Module, node.Line, node.Column);
                _currentUnit.Imports.Add(importInfo);

                // Resolve the module path
                var resolvedPath = _moduleResolver?.ResolveModule(node.Module, _currentUnit.FilePath);
                if (resolvedPath != null)
                {
                    importInfo.ResolvedPath = resolvedPath;
                    _currentUnit.Dependencies.Add(ModuleResolver.GetModuleId(resolvedPath));

                    // Import symbols from the module
                    ImportSymbolsFromFile(resolvedPath, node.Line, node.Column);
                }
                else if (_projectSymbols == null || !_projectSymbols.HasModule(node.Module))
                {
                    // Only error if the module wasn't found in project symbols either
                    Error($"Cannot resolve import '{node.Module}'", node.Line, node.Column);
                }
            }
        }

        /// <summary>
        /// Load an external library and make its symbols available
        /// </summary>
        private void LoadExternalLibrary(ImportDirectiveNode node)
        {
            if (_libraryLoader == null)
            {
                // Create a default loader if not configured
                _libraryLoader = new ExternalLibraryLoader();
            }

            // Resolve the library path relative to current file if needed
            var libraryPath = node.LibraryPath;
            if (!System.IO.Path.IsPathRooted(libraryPath) && _currentUnit != null)
            {
                var currentDir = System.IO.Path.GetDirectoryName(_currentUnit.FilePath);
                if (!string.IsNullOrEmpty(currentDir))
                {
                    var relativePath = System.IO.Path.Combine(currentDir, libraryPath);
                    if (System.IO.File.Exists(relativePath))
                    {
                        libraryPath = relativePath;
                    }
                }
            }

            // Load the library
            var library = _libraryLoader.LoadLibrary(libraryPath);
            if (library == null)
            {
                foreach (var error in _libraryLoader.Errors)
                {
                    Error(error, node.Line, node.Column);
                }
                return;
            }

            // Store the library for symbol resolution
            _externalLibraries[node.Module] = library;
            _importedModules.Add(node.Module);

            // Register symbols in the global scope for immediate access
            foreach (var kvp in library.Symbols)
            {
                var symbol = kvp.Value;
                if (symbol.IsPublic)
                {
                    // Mark as imported
                    symbol.IsImported = true;
                    symbol.SourceModule = node.Module;

                    // Register in global scope if not already defined
                    if (_currentScope.Resolve(symbol.Name) == null)
                    {
                        _currentScope.Define(symbol);
                    }
                }
            }
        }

        /// <summary>
        /// Import public symbols from a compiled module
        /// </summary>
        private void ImportSymbolsFromFile(string filePath, int line, int column)
        {
            if (_moduleRegistry == null) return;

            var moduleId = ModuleResolver.GetModuleId(filePath);
            var unit = _moduleRegistry.Get(moduleId);

            if (unit == null || !unit.IsComplete)
            {
                // Module hasn't been compiled yet - this will be handled by the Compiler
                return;
            }

            RecordExtensionMethods(unit.AST?.Declarations);

            // Import exported symbols into current scope
            foreach (var symbol in unit.ExportedSymbols)
            {
                // Only import if not already defined
                if (_currentScope.Resolve(symbol.Name) == null)
                {
                    // Preserve original SourceModule if this symbol was itself imported
                    // (transitive imports should keep the original source, not the intermediate module)
                    var sourceModule = !string.IsNullOrEmpty(symbol.SourceModule)
                        ? symbol.SourceModule
                        : unit.ModuleName;

                    // Clone the symbol for the current scope
                    var importedSymbol = new Symbol(
                        symbol.Name,
                        symbol.Kind,
                        symbol.Type,
                        line,
                        column)
                    {
                        IsImported = true,
                        SourceModule = sourceModule,
                        // Copy function-related properties
                        Parameters = symbol.Parameters,
                        ReturnType = symbol.ReturnType,
                        Access = symbol.Access,
                        IsExtern = symbol.IsExtern
                    };

                    _currentScope.Define(importedSymbol);
                }
            }
        }

        public void Visit(ConstructorNode node)
        {
            // Enter constructor scope
            var constructorScope = EnterScope("Constructor", ScopeKind.Function);

            // Task #178: the scope VB's BC30526 exception tests the nearest function scope against.
            // Saved and restored rather than cleared, so nothing outlives this body.
            var outerConstructorScope = _constructorScope;
            var outerConstructorIsShared = _constructorIsShared;
            _constructorScope = constructorScope;
            _constructorIsShared = node.IsShared;
            try
            {
                VisitConstructorBody(node);
            }
            finally
            {
                _constructorScope = outerConstructorScope;
                _constructorIsShared = outerConstructorIsShared;
            }
        }

        private void VisitConstructorBody(ConstructorNode node)
        {
            if (node.IsShared)
            {
                VisitTypeInitializerBody(node);
                return;
            }

            // Register parameters
            var parameterSymbols = new List<Symbol>();
            foreach (var param in node.Parameters)
            {
                param.Accept(this);
                // Capture parameter symbols for constructor registration
                if (_nodeSymbols.TryGetValue(param, out var paramSymbol))
                {
                    parameterSymbols.Add(paramSymbol);
                }
            }

            // Register constructor in the class type
            var classScope = _currentScope.Parent; // Constructor's parent is class scope
            if (classScope != null && classScope.ClassType != null)
            {
                // Create constructor symbol with ".ctor" name
                var ctorSymbol = new Symbol(".ctor", SymbolKind.Function, classScope.ClassType, node.Line, node.Column);
                ctorSymbol.Parameters = parameterSymbols;
                ctorSymbol.ReturnType = classScope.ClassType;

                // Use ".ctor" + param count to support overloading
                var ctorName = $".ctor{node.Parameters.Count}";
                classScope.ClassType.Members[ctorName] = ctorSymbol;
            }

            // ⛔ NO MyBase.New means an IMPLICIT base call with no arguments, and that is the same
            // unbuildable program as a class with no constructor at all when the base cannot be
            // called that way — measured identically: MissingMethodException on MSIL, CS7036 on C#.
            // The sibling of the check in Visit(ClassNode); VB reports BC30148 here.
            if (node.BaseConstructorArgs.Count == 0 && classScope?.ClassType?.BaseType != null)
            {
                var implicitBase = ResolveImplicitBaseConstructor(
                    classScope.ClassType.BaseType, out var baseNeedsArgs);

                // ⚠ Recorded even with no arguments written, because the base constructor may still
                // take OPTIONAL parameters that the implicit call has to fill. Without this,
                // `Inherits Base` against `Sub New(Optional a As Integer = 3)` is a legal program
                // every backend miscompiles — MissingMethodException on MSIL, CS7036 on C#.
                if (implicitBase != null)
                {
                    _constructorBindings[node] = implicitBase;
                }

                if (baseNeedsArgs)
                {
                    Error("First statement of this 'Sub New' must be a call to 'MyBase.New' because "
                        + $"base class '{classScope.ClassType.BaseType.Name}' of "
                        + $"'{classScope.ClassType.Name}' does not have an accessible 'Sub New' "
                        + "that can be called with no arguments", node.Line, node.Column);
                }
            }

            // Validate base constructor call if present
            if (node.BaseConstructorArgs.Count > 0)
            {
                // Analyze arguments first to get their types — a lambda or AddressOf one
                // target-typed by the base constructor's parameter, as `New` does (#187)
                var targetBaseConstructor = classScope?.ClassType?.BaseType != null
                    ? ResolveConstructor(classScope.ClassType.BaseType, node.BaseConstructorArgs.Count)
                    : null;
                var argTypes = new List<TypeInfo>();
                var outerInBaseArguments = _inBaseConstructorArguments;
                _inBaseConstructorArguments = true;   // ADR-0016 D4: BC31095 / BC31096
                try
                {
                    for (int i = 0; i < node.BaseConstructorArgs.Count; i++)
                    {
                        var arg = node.BaseConstructorArgs[i];
                        VisitWithDelegateTarget(arg,
                            ArgumentTargetType(targetBaseConstructor, i, node.BaseConstructorArgs.Count, null));
                        var argType = GetNodeType(arg);
                        argTypes.Add(argType ?? _typeManager.ObjectType);
                    }
                }
                finally
                {
                    _inBaseConstructorArguments = outerInBaseArguments;
                }

                // Validate base constructor exists and arguments match
                if (classScope != null && classScope.ClassType?.BaseType != null)
                {
                    var baseType = classScope.ClassType.BaseType;
                    var baseCtorSymbol = ResolveConstructor(baseType, node.BaseConstructorArgs.Count);

                    if (baseCtorSymbol != null)
                    {
                        _constructorBindings[node] = baseCtorSymbol;

                        // Validate argument types
                        if (baseCtorSymbol.Parameters != null)
                        {
                            for (int i = 0; i < argTypes.Count; i++)
                            {
                                var expectedType = ArgumentTargetType(baseCtorSymbol, i, argTypes.Count, argTypes[i]);
                                if (expectedType == null) continue;
                                if (JudgeNothingConversion(node.BaseConstructorArgs[i], expectedType))
                                    continue;   // `MyBase.New(Nothing)` (#173)
                                var actualType = argTypes[i];
                                if (expectedType != null && actualType != null && !expectedType.IsAssignableFrom(actualType))
                                {
                                    Error($"Base constructor argument {i + 1} of type '{actualType.Name}' is not compatible with parameter '{baseCtorSymbol.Parameters[Math.Min(i, baseCtorSymbol.Parameters.Count - 1)].Name}' of type '{expectedType.Name}'",
                                        node.BaseConstructorArgs[i].Line, node.BaseConstructorArgs[i].Column);
                                }
                            }
                        }
                    }
                    else
                    {
                        // Check if base class has any constructors defined
                        var hasAnyBaseCtor = baseType.Members?.Keys.Any(k => k.StartsWith(".ctor")) ?? false;
                        if (hasAnyBaseCtor)
                        {
                            var availableCtors = baseType.Members.Keys
                                .Where(k => k.StartsWith(".ctor"))
                                .Select(k => int.TryParse(k.Substring(5), out var n) ? n : 0)
                                .OrderBy(x => x)
                                .ToList();
                            var ctorList = string.Join(", ", availableCtors.Select(n => n == 0 ? "no arguments" : $"{n} argument(s)"));
                            Error($"No constructor for base class '{baseType.Name}' takes {node.BaseConstructorArgs.Count} argument(s). Available constructors take: {ctorList}",
                                node.Line, node.Column);
                        }
                    }
                }

                // #209 BL4004: a property's ByRef write-back cannot run inside the base call.
                RefusePropertyCopyOutInBaseConstructorArguments(node,
                    _constructorBindings.TryGetValue(node, out var boundBaseConstructor) ? boundBaseConstructor : null);
            }

            // Analyze body
            if (node.Body != null)
            {
                node.Body.Accept(this);
            }

            ExitScope();
        }

        /// <summary>
        /// ⭐ #208: a <c>Shared Sub New</c> — the class's TYPE INITIALIZER. It is not a constructor
        /// anything calls: no <c>.ctorN</c> is registered for it (a <c>New C()</c> binding to it was
        /// how an instance <c>Sub New(x)</c> beside it let <c>New C()</c> through, where VB reports
        /// BC30455), and it calls no base constructor, so no implicit base binding is recorded
        /// either — before, a derived class's type initializer was told it "must call MyBase.New".
        /// <para>Refused as VB refuses them, because every backend's type initializer is
        /// parameterless and static: parameters (BC30479) and <c>MyBase.New(…)</c> (BC30043). ⚠ A
        /// bare <c>MyBase.New()</c> is indistinguishable from none in the parse (no arguments are
        /// recorded either way), so only one WITH arguments can be named.</para>
        /// </summary>
        private void VisitTypeInitializerBody(ConstructorNode node)
        {
            if (node.Parameters.Count > 0)
            {
                VbCodedError("BC30479", "Shared 'Sub New' cannot have any parameters.", node);
            }
            foreach (var param in node.Parameters)
            {
                param.Accept(this);
            }

            if (node.BaseConstructorArgs.Count > 0)
            {
                VbCodedError("BC30043", "'MyBase' is valid only within an instance method.", node);
            }

            if (node.Body != null)
            {
                node.Body.Accept(this);
            }

            ExitScope();
        }

        public void Visit(PropertyNode node)
        {
            // Validate property type
            TypeInfo propertyType = null;
            if (node.PropertyType != null)
            {
                propertyType = ResolveTypeReference(node.PropertyType);
                if (propertyType == null)
                {
                    Error($"Unknown property type '{node.PropertyType.Name}'", node.Line, node.Column);
                    propertyType = _typeManager.ObjectType;
                }
            }
            else
            {
                // Default to Object type if not specified
                propertyType = _typeManager.ObjectType;
            }

            // Validate ReadOnly/WriteOnly combinations
            if (node.IsReadOnly && node.IsWriteOnly)
            {
                Error($"Property '{node.Name}' cannot be both ReadOnly and WriteOnly", node.Line, node.Column);
            }

            // Validate that ReadOnly properties have only getter
            if (node.IsReadOnly && node.Setter != null)
            {
                Error($"ReadOnly property '{node.Name}' cannot have a setter", node.Line, node.Column);
            }

            // Validate that WriteOnly properties have only setter
            if (node.IsWriteOnly && node.Getter != null)
            {
                Error($"WriteOnly property '{node.Name}' cannot have a getter", node.Line, node.Column);
            }

            // Ensure property has at least one accessor. An AUTO-PROPERTY is exempt: it has
            // no accessor block by definition, and each backend supplies the storage itself
            // (C# auto-property syntax; a C++ data member plus inline accessors).
            // `Property V As Integer` followed by an explicit `End Property` and nothing else
            // is still an error — the parser distinguishes the two via IsAuto.
            if (node.Getter == null && node.Setter == null && !node.IsAuto)
            {
                Error($"Property '{node.Name}' must have at least one accessor (Get or Set)", node.Line, node.Column);
            }

            // Create a symbol for the property
            var symbol = new Symbol(node.Name, SymbolKind.Property, propertyType, node.Line, node.Column);
            symbol.Access = node.Access;
            // ADR-0007: what IRBuilder's bare-name lowering reads (see Symbol.IsAccessorBacked).
            symbol.IsAccessorBacked = node.IsAccessorBacked;
            symbol.IsShared = node.IsStatic;
            // Task #178: what CheckPropertyWrite / CheckPropertyRead judge (see Symbol.IsReadOnly).
            symbol.IsReadOnly = node.IsReadOnly;
            symbol.IsWriteOnly = node.IsWriteOnly;
            symbol.IsAutoProperty = node.IsAuto;

            // Try to define in current scope
            if (!_currentScope.Define(symbol))
            {
                Error($"Property '{node.Name}' is already defined in this scope", node.Line, node.Column);
            }

            SetNodeSymbol(node, symbol);
            SetNodeType(node, propertyType);

            // Set static context if this is a static property
            var wasInStaticContext = _inStaticContext;
            if (node.IsStatic)
            {
                _inStaticContext = true;
            }

            // #210: `= value`. VB takes it on an AUTO-property only — vbc refuses it on one with a
            // Get/Set block, BC36714 "Expanded Properties cannot be initialized" (measured) — and
            // judges it exactly as the field written in its place: the same Nothing, conversion and
            // constant-fit (BC30439) rules, through the same body (CheckDeclaredInitializer). A
            // Shared one is analyzed in the static context set just above, as its accessors are.
            if (node.Initializer != null)
            {
                if (node.IsAuto)
                {
                    CheckDeclaredInitializer(node.Initializer, propertyType, "property", node.Name, node.Line, node.Column);
                }
                else
                {
                    VbCodedError("BC36714",
                        $"Expanded Properties cannot be initialized: '{node.Name}' has a Get or Set block, "
                        + "and only an auto-implemented property takes '= value'. Initialize its backing field instead.",
                        node);
                }
            }

            // Analyze getter
            if (node.Getter != null)
            {
                var getterScope = EnterScope($"get_{node.Name}", ScopeKind.Function);
                getterScope.ReturnType = propertyType;
                _propertyAccessorScopes.Add(getterScope);

                // Analyze getter body. Task #178 / #219: inside it, a bare `P` names the accessor's
                // implicit return variable, not the property — so `P = v` is never BC30526, because
                // it is not a store into the property at all (BoundProperty finds none).
                DeclareReturnVariable(getterScope, node, node.Name, propertyType, SymbolKind.Property,
                    inaccessible: false, node.Line, node.Column);
                node.Getter.Accept(this);

                // Validate that getter returns the correct type
                // Check if all return statements in getter return the property type
                ValidateGetterReturns(node.Getter, propertyType, node.Name, node.Line, node.Column);

                ExitScope();
            }

            // Analyze setter
            if (node.Setter != null)
            {
                var setterScope = EnterScope($"set_{node.Name}", ScopeKind.Function);
                setterScope.ReturnType = _typeManager.VoidType;
                _propertyAccessorScopes.Add(setterScope);

                // Register setter parameter (value)
                if (node.SetterParameter != null)
                {
                    node.SetterParameter.Accept(this);

                    // Validate setter parameter type matches property type. #184: a Char `value` on
                    // a String property stays refused, as VB refuses any type but the property's
                    // own (BC31064) — the Char → String widening is for values, not this.
                    var paramType = GetNodeType(node.SetterParameter);
                    if (paramType != null && (!propertyType.IsAssignableFrom(paramType)
                                              || TypeInfo.IsCharToStringWidening(paramType, propertyType)))
                    {
                        Error($"Setter parameter type '{paramType}' does not match property type '{propertyType}'",
                              node.SetterParameter.Line, node.SetterParameter.Column);
                    }
                }
                else
                {
                    // Create implicit 'value' parameter with the property's type
                    var valueSymbol = new Symbol("value", SymbolKind.Parameter, propertyType, node.Line, node.Column);
                    _currentScope.Define(valueSymbol);
                }

                node.Setter.Accept(this);
                ExitScope();
            }

            // Restore static context
            _inStaticContext = wasInStaticContext;
        }

        /// <summary>
        /// Validate that all return statements in a getter return the correct type
        /// </summary>
        private void ValidateGetterReturns(BlockNode getterBlock, TypeInfo expectedType, string propertyName, int line, int column)
        {
            if (getterBlock == null) return;

            foreach (var statement in getterBlock.Statements)
            {
                if (statement is ReturnStatementNode returnStmt && returnStmt.Value != null)
                {
                    var returnType = GetNodeType(returnStmt.Value);
                    if (returnType != null && !expectedType.IsAssignableFrom(returnType))
                    {
                        Error($"Property '{propertyName}' getter must return type '{expectedType}', but returns '{returnType}'",
                              returnStmt.Line, returnStmt.Column);
                    }
                }
                else if (statement is BlockNode nestedBlock)
                {
                    ValidateGetterReturns(nestedBlock, expectedType, propertyName, line, column);
                }
                else if (statement is IfStatementNode ifStmt)
                {
                    ValidateGetterReturns(ifStmt.ThenBlock, expectedType, propertyName, line, column);
                    if (ifStmt.ElseBlock != null)
                        ValidateGetterReturns(ifStmt.ElseBlock, expectedType, propertyName, line, column);
                }
            }
        }

        public void Visit(MyBaseExpressionNode node)
        {
            ReportReferenceToObjectUnderConstruction(node, implicitReference: false);   // ADR-0016 D4

            // MyBase refers to the base class
            // Validate we're inside a class that has a base class
            var classScope = _currentScope.GetClassScope();
            if (classScope == null)
            {
                Error("MyBase can only be used within a class", node.Line, node.Column);
                return;
            }

            var classType = classScope.ClassType;
            if (classType == null || classType.BaseType == null)
            {
                Error("MyBase can only be used in a class that inherits from another class", node.Line, node.Column);
            }

            // Set node type to base class type
            if (classType?.BaseType != null)
            {
                _nodeTypes[node] = classType.BaseType;
            }
        }

        public void Visit(LambdaExpressionNode node)
        {
            // Consume the target delegate type (if any) provided by the surrounding
            // context (variable declaration, assignment, or return statement)
            var targetType = _lambdaTargetType;
            _lambdaTargetType = null;

            // #187: a user Delegate target supplies what its structural Func/Action would —
            // parameters, a curried lambda's target, a multi-line lambda's R — and the lambda is
            // then converted to it (ConvertToUserDelegate, below).
            var targetShape = DelegateShapeOf(targetType);

            var lambdaScope = EnterScope("Lambda", ScopeKind.Function);
            _lambdaScopes.Add(lambdaScope);   // task #174: the lambda boundary, by identity

            // Parameter types supplied by the target delegate type (Func/Action, or a user
            // Delegate's own list — known even when empty)
            var targetParamTypes = GetDelegateParameterTypes(targetType);

            // Register parameters in the lambda scope and analyze their types
            var paramTypes = new List<TypeInfo>();
            for (int i = 0; i < node.Parameters.Count; i++)
            {
                var param = node.Parameters[i];
                TypeInfo paramType;
                if (param.Type != null)
                {
                    paramType = ResolveTypeReference(param.Type);
                }
                else if (targetParamTypes != null && i < targetParamTypes.Count)
                {
                    // Infer the parameter type from the target delegate type
                    paramType = targetParamTypes[i];
                }
                else if (IsUserDelegate(targetType))
                {
                    // More parameters than the user delegate takes: the conversion below names
                    // the arity, which is the actual mistake — "cannot infer … or assign the
                    // lambda to a typed delegate variable" would be advice already followed.
                    paramType = _typeManager.ObjectType;
                }
                else
                {
                    Error($"Cannot infer type for lambda parameter '{param.Name}'. Add a type annotation (e.g. Function({param.Name} As Integer) ...) or assign the lambda to a typed delegate variable",
                          param.Line > 0 ? param.Line : node.Line, param.Column > 0 ? param.Column : node.Column);
                    paramType = _typeManager.GetType("Object");
                }
                var paramSymbol = new Symbol(param.Name, SymbolKind.Parameter, paramType, param.Line, param.Column);
                _currentScope.Define(paramSymbol);
                _lambdaParameterSymbols.Add(paramSymbol);
                CheckLambdaParameterHides(param, lambdaScope);   // task #217: BC36641
                SetNodeSymbol(param, paramSymbol);
                SetNodeType(param, paramType);
                paramTypes.Add(paramType);
            }

            // Analyze the body to discover captured variables
            TypeInfo bodyType = null;
            if (node.Body != null)
            {
                // If the body is itself a lambda (curried form: Function(x) Function(y) ...),
                // propagate the target delegate's RETURN type (last Func generic argument)
                // so the inner lambda's parameters can be inferred too
                if (node.Body is LambdaExpressionNode && targetShape != null &&
                    targetShape.Name.Equals("Func", StringComparison.OrdinalIgnoreCase) &&
                    targetShape.GenericArguments.Count > 0)
                {
                    _lambdaTargetType = targetShape.GenericArguments[targetShape.GenericArguments.Count - 1];
                }
                node.Body.Accept(this);
                bodyType = GetNodeType(node.Body) ?? _typeManager.GetType("Object");
            }
            else if (node.StatementBody != null)
            {
                // A multi-line lambda's return type, in VB's order (#164): a written `As T`; else,
                // for a Function, the R of the Func(Of …, R) it is target-typed by; else INFERRED
                // from its own Return expressions. A Sub is Void, so `Return 1` in it stays an error.
                //
                // ⛔ A Function with no `As` used to be given Void here, exactly like a Sub: its
                // `Return c` was refused ("Cannot return a value from a subroutine") and the lambda
                // typed Func(Of Void), which then failed every Func(Of Integer) it met.
                TypeInfo targetReturnType;
                if (node.ReturnType != null)
                {
                    lambdaScope.ReturnType = ResolveTypeReference(node.ReturnType);
                }
                else if (!node.IsFunction)
                {
                    lambdaScope.ReturnType = _typeManager.GetType("Void");
                }
                else if ((targetReturnType = TargetedLambdaReturnType(targetShape, node.Parameters.Count)) != null)
                {
                    lambdaScope.ReturnType = targetReturnType;
                }
                else
                {
                    lambdaScope.InferredReturnTypes = new List<TypeInfo>();
                }

                node.StatementBody.Accept(this);

                if (lambdaScope.InferredReturnTypes != null)
                {
                    lambdaScope.ReturnType = DominantReturnType(lambdaScope.InferredReturnTypes);
                    lambdaScope.InferredReturnTypes = null;
                }
                bodyType = lambdaScope.ReturnType;
            }

            // Find captured variables (variables from outer scopes used in lambda)
            // This happens automatically through scope resolution - variables resolved
            // from parent scopes are captured variables

            // Determine the delegate type (structural: Name = "Func"/"Action" with
            // GenericArguments filled in, matching how Func(Of ...) declarations resolve)
            TypeInfo delegateType;
            if (node.IsFunction)
            {
                // Function lambda - returns a value
                var returnType = node.ReturnType != null
                    ? ResolveTypeReference(node.ReturnType)
                    : bodyType ?? _typeManager.GetType("Object");

                delegateType = new TypeInfo("Func", TypeKind.Delegate);
                delegateType.GenericArguments.AddRange(paramTypes);
                delegateType.GenericArguments.Add(returnType);
            }
            else
            {
                // Sub lambda - returns void
                delegateType = new TypeInfo("Action", TypeKind.Delegate);
                delegateType.GenericArguments.AddRange(paramTypes);
            }

            // #187: converted to a user Delegate target, the lambda IS of that type.
            if (IsUserDelegate(targetType))
            {
                delegateType = ConvertToUserDelegate(
                    delegateType, targetType,
                    $"lambda '{FormatLambdaSignature(node, paramTypes, delegateType)}'",
                    node.Line, node.Column);
            }

            SetNodeType(node, delegateType);
            ExitScope();
        }

        /// <summary>
        /// The return type a multi-line <c>Function</c> lambda with no <c>As</c> clause takes from
        /// its TARGET (#164): the R of a <c>Func(Of T1, …, R)</c> whose arity matches the lambda's
        /// parameter list. Null — so the lambda infers its return type instead — when there is no
        /// target, the target is not a Func, the arity disagrees (the mismatch is reported where
        /// the lambda is stored), or R mentions a type parameter: a generic callee's parameter is
        /// not substituted before its argument is visited, so R there is the callee's own
        /// <c>T</c>, and it is the lambda's INFERRED type that the call's inference needs.
        /// </summary>
        private static TypeInfo TargetedLambdaReturnType(TypeInfo targetType, int parameterCount)
        {
            if (targetType == null ||
                !targetType.Name.Equals("Func", StringComparison.OrdinalIgnoreCase) ||
                targetType.GenericArguments == null ||
                targetType.GenericArguments.Count != parameterCount + 1)
                return null;

            var returnType = targetType.GenericArguments[parameterCount];
            return MentionsTypeParameter(returnType) ? null : returnType;
        }

        private static bool MentionsTypeParameter(TypeInfo type, int depth = 0)
        {
            if (type == null || depth > 32) return false;
            if (type.Kind == TypeKind.TypeParameter) return true;
            return MentionsTypeParameter(type.ElementType, depth + 1) ||
                   (type.GenericArguments?.Any(a => MentionsTypeParameter(a, depth + 1)) ?? false);
        }

        /// <summary>
        /// VB's DOMINANT TYPE of a multi-line <c>Function</c> lambda's returned values, for a lambda
        /// with neither an <c>As</c> clause nor a Func target (#164): the returned type to which
        /// every other returned type widens, by the analyzer's own widening rule
        /// (<see cref="WidensTo"/> — so Integer and Double give Double, Byte and Short give
        /// Short). <c>Object</c> when no returned type is dominant (String and Integer; two
        /// unrelated classes) and when nothing is returned — VB's answer without Option Strict,
        /// which BasicLang does not have. A <c>Return Nothing</c> converts to any type, so it is
        /// never recorded as a candidate.
        /// </summary>
        private TypeInfo DominantReturnType(List<TypeInfo> returnedTypes)
        {
            var candidates = new List<TypeInfo>();
            foreach (var type in returnedTypes)
            {
                if (type != null && !candidates.Any(c => c.Equals(type)))
                    candidates.Add(type);
            }

            foreach (var candidate in candidates)
            {
                if (candidates.All(other => candidate.Equals(other) || WidensTo(other, candidate)))
                    return candidate;
            }

            return _typeManager.ObjectType;
        }

        /// <summary>
        /// Extracts the parameter types from a Func/Action delegate type.
        /// For Func(Of T1, ..., TResult) the last generic argument is the return type.
        /// Returns null if the type is not a known delegate type. Internal: the IR builder reads it
        /// to type a Nothing argument to a delegate invocation (#173).
        /// </summary>
        internal static List<TypeInfo> GetDelegateParameterTypes(TypeInfo delegateType)
        {
            // #187: a user Delegate's parameter list is always known — EMPTY for `Delegate Sub
            // D()`, which its structural shape (a bare `Action`) cannot say: the null below means
            // "unknown", and a bare Action is also the placeholder some callers build.
            if (delegateType?.DelegateSignature is { } signature)
                return signature.Parameters.Select(p => p.Type).ToList();

            if (delegateType == null || delegateType.GenericArguments == null ||
                delegateType.GenericArguments.Count == 0)
                return null;

            if (delegateType.Name.Equals("Func", StringComparison.OrdinalIgnoreCase))
                return delegateType.GenericArguments.Take(delegateType.GenericArguments.Count - 1).ToList();

            if (delegateType.Name.Equals("Action", StringComparison.OrdinalIgnoreCase))
                return delegateType.GenericArguments.ToList();

            return null;
        }

        /// <summary>
        /// True if the type name is a known .NET delegate type (Func/Action).
        /// </summary>
        private static bool IsDelegateTypeName(string name)
        {
            return name != null &&
                   (name.Equals("Func", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Action", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>True for a type declared with <c>Delegate Sub</c>/<c>Delegate Function</c>.</summary>
        private static bool IsUserDelegate(TypeInfo type) => type?.DelegateSignature != null;

        /// <summary>
        /// Every delegate type this analyzer MODELS — knows the parameters and result of: a user
        /// <c>Delegate</c> or a typed <c>Func(Of …)</c> / <c>Action(Of …)</c>
        /// (<see cref="TypeKind.Delegate"/>), or a bare <c>Action</c>, which the type table
        /// resolves as a member-less CLASS named Action (<see cref="IsDelegateTypeName"/>). A .NET
        /// delegate class (<c>EventHandler</c>, <c>Predicate(Of T)</c>) is not one: neither its
        /// parameters nor its result are known here.
        ///
        /// <para>#202: the gate on the <c>.Invoke</c> redirect — <c>v.Invoke(args)</c> IS
        /// <c>v(args)</c> for exactly these — read by the analyzer and the IR builder alike, so the
        /// call cannot be typed as one thing and lowered as another. It was
        /// <see cref="IsUserDelegate"/>, so <c>f.Invoke(5)</c> on a <c>Func(Of Integer, Integer)</c>
        /// typed Object (refused into an Integer) and lowered as a METHOD call that only C# has:
        /// "no member named 'Invoke'" from clang, "f.Invoke is not a function" from node,
        /// MissingMethodException on MSIL.</para>
        ///
        /// <para>⛔ The name alone is not enough: a BasicLang <c>Class Action</c> (or <c>Func</c>)
        /// with its own <c>Function Invoke</c> is a class, and its <c>Invoke</c> a METHOD. Measured
        /// on the first draft, which asked only the name: <c>a.Invoke()</c> on such a class went
        /// from printing 42 to "Cannot assign value of type 'Void'". A declared class carries
        /// <see cref="TypeInfo.DeclaredMemberNames"/>, an <c>Extern Class</c>
        /// <see cref="TypeInfo.IsExtern"/>; the bare .NET <c>Action</c> neither.</para>
        /// </summary>
        internal static bool IsModeledDelegate(TypeInfo type) =>
            type != null &&
            (type.Kind == TypeKind.Delegate ||
             type.Kind == TypeKind.Class && IsDelegateTypeName(type.Name)
                 && type.DeclaredMemberNames == null && !type.IsExtern);

        /// <summary>
        /// ⭐ #187 — THE one mapping from a user <c>Delegate</c> to the machinery <c>Func</c>/<c>Action</c>
        /// already have: <c>Action(Of T1, …)</c> for a <c>Delegate Sub D(p1 As T1, …)</c>,
        /// <c>Func(Of T1, …, R)</c> for a <c>Delegate Function … As R</c>, built from its signature
        /// (<see cref="TypeInfo.DelegateSignature"/>) exactly as a lambda's own type is built
        /// (<see cref="Visit(LambdaExpressionNode)"/>). A user delegate is target-typed EXACTLY as
        /// this shape is — its parameters inferred, its R handed to a multi-line lambda, its
        /// signature compared with <see cref="TypeInfo.Equals(TypeInfo)"/> — so the two cannot
        /// drift. Every other type, <c>Func</c>/<c>Action</c> included, is returned unchanged, so a
        /// caller maps unconditionally. Internal: the IR builder reads it for a lambda's return type.
        /// </summary>
        internal static TypeInfo DelegateShapeOf(TypeInfo type)
        {
            var signature = type?.DelegateSignature;
            if (signature == null) return type;

            var returnType = signature.ReturnType;
            var isSub = returnType == null ||
                        returnType.Kind == TypeKind.Void ||
                        returnType.Name.Equals("Void", StringComparison.OrdinalIgnoreCase);

            var shape = new TypeInfo(isSub ? "Action" : "Func", TypeKind.Delegate);
            foreach (var parameter in signature.Parameters)
                shape.GenericArguments.Add(parameter.Type ?? new TypeInfo("Object", TypeKind.Class));
            if (!isSub) shape.GenericArguments.Add(returnType);
            return shape;
        }

        /// <summary>
        /// The result of invoking a value of a delegate type: a user delegate's R (Void for a
        /// <c>Delegate Sub</c>), a <c>Func(Of …, R)</c>'s R, otherwise Void. ⛔ Invoking a user
        /// <c>Delegate Function</c> was typed Void — the name is not "Func" — so
        /// <c>Return f(x, y)</c> from an Integer function was refused (#187 D3).
        /// </summary>
        private TypeInfo DelegateInvocationResultType(TypeInfo delegateType)
        {
            var shape = DelegateShapeOf(delegateType);
            return shape != null &&
                   shape.Name.Equals("Func", StringComparison.OrdinalIgnoreCase) &&
                   shape.GenericArguments.Count > 0
                ? shape.GenericArguments[shape.GenericArguments.Count - 1]
                : _typeManager.VoidType;
        }

        /// <summary>
        /// ⭐ #188 — the delegate-typed FIELD or PROPERTY a call's <paramref name="callee"/> names,
        /// or null for anything else. The member is the one this analyzer BOUND the callee to
        /// (<paramref name="calleeSymbol"/>, else the callee node's own symbol), and it must be
        /// exactly the member its owner resolves by that name — the class being analyzed (or a
        /// base) for a bare name, the receiver's type for <c>Me.X</c> / <c>obj.X</c> /
        /// <c>MyBase.X</c> / <c>Class.X</c>. So every other binding keeps its own path: a local, a
        /// parameter or a module variable (lexical resolution found it, not the class), a method
        /// (a method of that name shadows, exactly as resolution already decided), a Module's
        /// member, a .NET member (no symbol).
        ///
        /// <para>"Delegate-typed" is the type the callee was given: a <c>Func</c>/<c>Action</c>
        /// or a user <c>Delegate</c> (<see cref="TypeKind.Delegate"/>), or a bare <c>Action</c>,
        /// which the type table resolves as a CLASS named Action (<see cref="IsDelegateTypeName"/>).
        /// A .NET delegate class (<c>EventHandler</c>, <c>Predicate(Of T)</c>) is NOT admitted:
        /// neither its parameters nor its result are known here, and typing its call Void would
        /// be wrong for a Predicate.</para>
        /// </summary>
        private Symbol DelegateMemberCallee(ExpressionNode callee, Symbol calleeSymbol, TypeInfo calleeType)
        {
            if (calleeType == null || calleeType.Kind == TypeKind.Array
                || !(calleeType.Kind == TypeKind.Delegate || IsDelegateTypeName(calleeType.Name)))
            {
                return null;
            }

            TypeInfo owner;
            string memberName;
            switch (callee)
            {
                case IdentifierExpressionNode bare when !bare.IsForeignQualified:
                    owner = _currentScope?.GetClassScope()?.ClassType;
                    memberName = bare.Name;
                    break;
                case MemberAccessExpressionNode access:
                    owner = GetNodeType(access.Object);
                    memberName = access.MemberName;
                    break;
                default:
                    return null;
            }

            var bound = calleeSymbol ?? GetNodeSymbol(callee);
            if (bound == null || (bound.Kind != SymbolKind.Variable && bound.Kind != SymbolKind.Property))
                return null;

            return owner != null && ReferenceEquals(owner.ResolveMember(memberName), bound) ? bound : null;
        }

        /// <summary>
        /// True for the two expressions a delegate TARGET types (#187): a lambda, whose parameters
        /// and return type it supplies, and <c>AddressOf M</c>, which it converts. Every conversion
        /// site hands its slot's type to exactly these, through <see cref="_lambdaTargetType"/>.
        /// </summary>
        private static bool IsDelegateTargetedExpression(ExpressionNode expression) =>
            expression is LambdaExpressionNode ||
            expression is UnaryExpressionNode { Operator: "AddressOf" };

        /// <summary>
        /// #187 — a lambda or <c>AddressOf</c> whose target is the user delegate
        /// <paramref name="target"/>. <paramref name="structural"/> is the expression's own
        /// Func/Action type; it must EQUAL the delegate's shape (<see cref="DelegateShapeOf"/>) —
        /// the rule a Func/Action target already applies through <c>IsAssignableFrom</c>: a Sub only
        /// into a <c>Delegate Sub</c>, a Function only into a <c>Delegate Function</c>, the same
        /// arity, each parameter the SAME type (no widening), and a Function's R the same type.
        /// (A multi-line Function lambda is handed R as its return type before its body is
        /// analysed, so its <c>Return</c>s are judged by the ordinary Return rule; a single-line
        /// lambda's body type must be R itself — both exactly as for Func.)
        ///
        /// <para>The expression is then typed AS THE DELEGATE, as VB and C# type a converted
        /// lambda, so the site's own check passes D to D and every backend sees the slot's
        /// type on the value. On a mismatch it is typed D too, after the error here names both
        /// signatures and the first difference: the site must not add the generic
        /// "Cannot assign value of type 'Action'" on top.</para>
        /// </summary>
        private TypeInfo ConvertToUserDelegate(TypeInfo structural, TypeInfo target, string source,
                                               int line, int column)
        {
            var shape = DelegateShapeOf(target);
            if (structural != null && !shape.Equals(structural))
            {
                Error($"Cannot convert {source} to delegate '{FormatDelegateSignature(target)}': " +
                      DescribeDelegateMismatch(structural, target),
                      line, column);
            }

            return target;
        }

        /// <summary>
        /// The first difference between a lambda's or method's structural Func/Action type and a
        /// user delegate's signature, for <see cref="ConvertToUserDelegate"/>'s message.
        /// </summary>
        private string DescribeDelegateMismatch(TypeInfo structural, TypeInfo target)
        {
            var shape = DelegateShapeOf(target);
            var targetIsSub = shape.Name.Equals("Action", StringComparison.OrdinalIgnoreCase);
            var sourceIsSub = structural.Name.Equals("Action", StringComparison.OrdinalIgnoreCase);
            var targetReturn = targetIsSub ? null : shape.GenericArguments[shape.GenericArguments.Count - 1];
            var sourceReturn = sourceIsSub || structural.GenericArguments.Count == 0
                ? null
                : structural.GenericArguments[structural.GenericArguments.Count - 1];

            if (sourceIsSub && !targetIsSub)
                return $"it is a Sub, which returns no value; the delegate is a Function returning {FormatTypeForMessage(targetReturn)}";
            if (!sourceIsSub && targetIsSub)
                return $"it is a Function returning {FormatTypeForMessage(sourceReturn)}; the delegate is a Sub";

            var expected = GetDelegateParameterTypes(target) ?? new List<TypeInfo>();
            var actual = GetDelegateParameterTypes(structural) ?? new List<TypeInfo>();
            if (expected.Count != actual.Count)
                return $"it takes {actual.Count} parameter(s), the delegate takes {expected.Count}";

            for (var i = 0; i < expected.Count; i++)
            {
                if (actual[i] == null || !actual[i].Equals(expected[i]))
                    return $"parameter {i + 1} is {FormatTypeForMessage(actual[i])}, the delegate takes {FormatTypeForMessage(expected[i])}";
            }

            if (sourceReturn != null && targetReturn != null && !sourceReturn.Equals(targetReturn))
                return $"it returns {FormatTypeForMessage(sourceReturn)}, the delegate returns {FormatTypeForMessage(targetReturn)}";

            return "the signatures differ";
        }

        /// <summary>The operand of an <c>AddressOf</c> as written, for a message: <c>Handler</c>,
        /// <c>obj.Handler</c>, <c>Me.Handler</c> (<c>Me</c> is an identifier); otherwise the
        /// method's own name.</summary>
        private static string DescribeAddressOfOperand(ExpressionNode operand, Symbol method)
        {
            switch (operand)
            {
                case IdentifierExpressionNode identifier:
                    return identifier.Name;
                case MemberAccessExpressionNode member when member.Object is IdentifierExpressionNode receiver:
                    return $"{receiver.Name}.{member.MemberName}";
                default:
                    return method?.Name ?? "?";
            }
        }

        /// <summary>A lambda as its source reads, for a message: <c>Sub(m As Integer)</c>,
        /// <c>Function(n As Integer) As Long</c>.</summary>
        private static string FormatLambdaSignature(LambdaExpressionNode lambda, IReadOnlyList<TypeInfo> parameterTypes,
                                                    TypeInfo structural)
        {
            var parameters = new List<string>();
            for (var i = 0; i < lambda.Parameters.Count; i++)
            {
                var type = i < parameterTypes.Count ? parameterTypes[i] : null;
                parameters.Add($"{lambda.Parameters[i].Name} As {FormatTypeForMessage(type)}");
            }

            var text = $"{(lambda.IsFunction ? "Function" : "Sub")}({string.Join(", ", parameters)})";
            if (lambda.IsFunction && structural?.GenericArguments.Count > 0)
                text += $" As {FormatTypeForMessage(structural.GenericArguments[structural.GenericArguments.Count - 1])}";
            return text;
        }

        /// <summary>A type as BasicLang source spells it, for a message: <c>Func(Of Integer, Long)</c>,
        /// <c>Integer()</c>, <c>Notify</c>.</summary>
        private static string FormatTypeForMessage(TypeInfo type)
        {
            if (type == null) return "Object";
            if (type.Kind == TypeKind.Array && type.ElementType != null)
                return FormatTypeForMessage(type.ElementType) + "(" + new string(',', Math.Max(0, type.ArrayRank - 1)) + ")";
            if (type.GenericArguments != null && type.GenericArguments.Count > 0)
                return $"{type.Name}(Of {string.Join(", ", type.GenericArguments.Select(FormatTypeForMessage))})";
            return type.Name;
        }

        /// <summary>
        /// Visits a call argument, target-typing it when the argument is a lambda and
        /// the corresponding parameter type is a Func/Action delegate. This lets
        /// untyped lambda parameters be inferred from the callee's signature, e.g.
        /// Apply(5, Function(x) x * 2) where Apply takes a Func(Of Integer, Integer).
        /// The previous target type is saved/restored so nested lambdas and nested
        /// calls each see only their own target context (and non-lambda arguments
        /// never inherit an outer target type).
        /// </summary>
        private void VisitArgumentWithLambdaTarget(ExpressionNode argument, TypeInfo parameterType)
        {
            VisitWithDelegateTarget(argument, parameterType);
            TargetTypeEmptyArrayLiteral(argument, parameterType);
        }

        /// <summary>
        /// Visits <paramref name="expression"/> with <paramref name="targetType"/> as its delegate
        /// target when it is a lambda or <c>AddressOf</c> (<see cref="IsDelegateTargetedExpression"/>)
        /// and the target is a delegate — a Func/Action, or a user <c>Delegate</c> (#187). The
        /// previous target is saved and restored, so a nested lambda or call sees only its own.
        /// </summary>
        private void VisitWithDelegateTarget(ExpressionNode expression, TypeInfo targetType)
        {
            var savedTarget = _lambdaTargetType;
            _lambdaTargetType = (IsDelegateTargetedExpression(expression) &&
                                 targetType != null &&
                                 targetType.Kind == TypeKind.Delegate &&
                                 (IsDelegateTypeName(targetType.Name) || IsUserDelegate(targetType)))
                ? targetType
                : null;
            try
            {
                expression.Accept(this);
            }
            finally
            {
                _lambdaTargetType = savedTarget;
            }
        }

        /// <summary>
        /// An EMPTY array literal takes its type from where it is used, as in VB: `{}` stored in
        /// an Integer array is an empty Integer array. ⛔ Visit(CollectionInitializerNode) types a
        /// literal from its elements, and `{}` has none, so it fell back to Object[] and
        /// `Dim a() As Integer = {}` was refused ("Cannot assign value of type 'Object[]' to
        /// variable of type 'Integer[]'"). Called at every target-typed site: a typed Dim, an
        /// assignment, a call argument and a Return. With no target (`Dim x = {}`) it stays
        /// Object[], which is also VB's answer.
        /// </summary>
        private void TargetTypeEmptyArrayLiteral(ExpressionNode value, TypeInfo target)
        {
            if (value is not CollectionInitializerNode { Elements.Count: 0 } literal) return;
            if (target?.Kind != TypeKind.Array || target.ElementType == null) return;

            var arrayType = new TypeInfo(target.Name, TypeKind.Array)
            {
                ElementType = target.ElementType,
                ArrayRank = 1,
            };
            SetNodeType(literal, arrayType);
        }

        public void Visit(CollectionInitializerNode node)
        {
            if (node.ElementType != null)
            {
                VisitTypedCollectionInitializer(node);
                return;
            }

            TypeInfo commonType = null;

            // Analyze each element
            foreach (var element in node.Elements)
            {
                element.Accept(this);
                var elementType = GetNodeType(element);

                if (elementType != null)
                {
                    if (commonType == null)
                    {
                        commonType = elementType;
                    }
                    else if (!commonType.Equals(elementType))
                    {
                        // For mixed types, use Object
                        Warning($"Collection contains mixed types: {commonType.Name} and {elementType.Name}", node.Line, node.Column);
                        commonType = _typeManager.GetType("Object");
                    }
                }
            }

            // Set the type to array of the common element type
            var arrayType = new TypeInfo($"{(commonType?.Name ?? "Object")}[]", TypeKind.Array);
            arrayType.ElementType = commonType ?? _typeManager.GetType("Object");
            arrayType.ArrayRank = 1;  // Collection initializers create 1D arrays
            SetNodeType(node, arrayType);
        }

        /// <summary>
        /// <c>New T() { … }</c> (Task 24a, spec §9). The element type is STATED, so nothing is inferred
        /// and the "mixed types" warning never applies. Three policies, deliberately distinct from the
        /// Dim path's (<see cref="IsNumericLiteralAssignable"/>, which admits <c>Dim i As Integer = 1.5</c>)
        /// and from <c>RejectImpossibleConversion</c>'s (which exempts only the target):
        /// <list type="bullet">
        /// <item><description>a numeric LITERAL: an integral literal into any numeric target, a floating
        /// literal into Single/Double/Decimal only, and BC30439 per element;</description></item>
        /// <item><description><c>Nothing</c>: into any reference or unresolvable .NET <c>T</c>, never into
        /// a value type — it is typed <c>Object</c>, so the non-literal rule would refuse
        /// <c>New String() {"a", Nothing}</c>;</description></item>
        /// <item><description>otherwise: <c>T</c>, or a WIDENING to <c>T</c> (<see cref="WidensTo"/>:
        /// IsAssignableFrom minus its permissive narrowing arm);</description></item>
        /// <item><description>either side an unresolvable .NET type → accepted, csc decides.</description></item>
        /// </list>
        /// The parser discards the <c>NewExpressionNode</c>, so <c>Visit(NewExpressionNode)</c>'s
        /// abstract/Extern refusals are never reached: an array OF an abstract type is legal.
        /// </summary>
        private void VisitTypedCollectionInitializer(CollectionInitializerNode node)
        {
            // ResolveTypeReference reports "Unknown type" itself and answers Object for it; it never
            // returns null. The fallback is belt-and-braces, not a second diagnostic.
            var elementType = ResolveTypeReference(node.ElementType) ?? _typeManager.ObjectType;
            var targetIsUnresolvedNet = IsUnresolvableNetType(elementType);

            foreach (var element in node.Elements)
            {
                element.Accept(this);
                CheckTypedLiteralElement(element, elementType, targetIsUnresolvedNet);
            }

            var arrayType = new TypeInfo($"{elementType.Name}[]", TypeKind.Array)
            {
                ElementType = elementType,
                ArrayRank = 1
            };
            SetNodeType(node, arrayType);
        }

        /// <summary>
        /// "ResolveTypeName fell to its synthetic .NET branch", re-derived from the NAME in that
        /// method's own order — a TypeInfo carries no synthetic marker, and a sibling-file BasicLang
        /// class lives in scope rather than in _typeManager, which is what makes the bare
        /// <c>_typeManager.GetType(name) == null &amp;&amp; IsNetType(name)</c> spelling exempt too much.
        ///
        /// <para>⚠ The KIND guard is load-bearing. <see cref="IsNetType"/> is PascalCase-permissive, so
        /// it also says yes to an array's <c>Integer[]</c> and to a type parameter's <c>TItem</c>,
        /// neither of which any user channel or the type manager answers for. Every synthetic .NET
        /// handle is minted as <see cref="TypeKind.Class"/> (the four mint sites) or flipped to
        /// <see cref="TypeKind.Delegate"/> (<c>Func</c>/<c>Action</c>); every user-declared type —
        /// class, interface, enum, structure, delegate — is registered in <c>_typeManager</c> and so
        /// never reaches the name test.</para>
        /// </summary>
        private bool IsUnresolvableNetType(TypeInfo type) =>
            type != null &&
            (type.Kind == TypeKind.Class || type.Kind == TypeKind.Delegate) &&
            !string.IsNullOrEmpty(type.Name) &&
            !IsUserDefinedTypeName(type.Name) &&
            _typeManager.GetType(type.Name) == null &&
            IsNetType(type.Name);

        private void CheckTypedLiteralElement(ExpressionNode element, TypeInfo target, bool targetIsUnresolvedNet)
        {
            var elementType = GetNodeType(element);

            // Admitted into any T, as at every other conversion site (#186): a null reference, or a
            // value type's default (`New Integer() {1, Nothing}` is {1, 0}, as vbc gives).
            if (JudgeNothingConversion(element, target))
            {
                return;
            }

            // ⚠ `-1` and `-1.5` are a UnaryExpressionNode WRAPPING the literal (no constant folding in
            // the parser), typed as the operand. Unwrap a leading +/- before the literal test, exactly
            // as TryRetypeLiteralToDecimal does — or every negative literal takes the non-literal path
            // and `New Single() {-1.5}` / `New Short() {-1}` are refused.
            var bare = element is UnaryExpressionNode { Operator: "-" or "+" } sign ? sign.Operand : element;

            if (bare is LiteralExpressionNode && elementType != null && elementType.IsNumeric() && target.IsNumeric())
            {
                if (target.Name == "Decimal" && TryRetypeLiteralToDecimal(element, target))
                {
                    return;
                }

                if (elementType.IsFloatingPoint() && target.IsIntegral())
                {
                    Error($"cannot put {Article(elementType.Name)} '{elementType.Name}' in {Article(target.Name)} '{target.Name}()' — " +
                          "a floating literal never narrows into an integral array; write an integer or change the element type",
                          element.Line, element.Column);
                    return;
                }

                // BC30439 per element: `New Byte() {300}` is refused exactly as `Dim b As Byte = 300`.
                CheckConstantFitsNumericTarget(element, target, "an element of the array initializer",
                    element.Line, element.Column);
                return;
            }

            if (elementType == null)
            {
                return;   // an unresolved expression; the untyped visitor skips these too
            }

            if (targetIsUnresolvedNet || IsUnresolvableNetType(elementType))
            {
                return;   // csc decides — ToolStripMenuItem into ToolStripItem() is exactly this
            }

            if (target.Equals(elementType) || WidensTo(elementType, target))
            {
                return;
            }

            Error($"cannot put {Article(elementType.Name)} '{elementType.Name}' in {Article(target.Name)} '{target.Name}()'",
                element.Line, element.Column);
        }

        /// <summary>
        /// The <c>Nothing</c> literal at a conversion site (#173). It is typed <c>Object</c>
        /// (<c>Visit(LiteralExpressionNode)</c>'s default), so every site's own
        /// <c>IsAssignableFrom</c> refused it into anything but <c>Object</c> — <c>Dim f As Action =
        /// Nothing</c>, <c>Take(Nothing)</c>, <c>Return Nothing</c>, <c>o = Nothing</c> were all
        /// "cannot convert 'Object' to …".
        ///
        /// <para>⭐ #186: VB converts <c>Nothing</c> to EVERY type — a reference type gets a null
        /// reference, and a value type gets its default value
        /// (<see cref="TypeInfo.NothingIsDefaultValue"/>). So the literal is admitted at every
        /// site, the typed array literal (<see cref="CheckTypedLiteralElement"/>) included. The IR
        /// gives it its value where it is stored, passed, returned or compared
        /// (<c>IRBuilder.NothingAs</c>). Before #186 a value type was refused with advice ("Nothing
        /// has no value of type 'Integer'; write 0"), where vbc gives 0.</para>
        ///
        /// <para>What stays refused is IDENTITY on a value type: <c>n Is Nothing</c> and
        /// <c>Case Is Nothing</c> (BC30020, <see cref="CheckIdentityOperand"/>). VB refuses those
        /// too.</para>
        ///
        /// <para>True when <paramref name="value"/> is the Nothing literal, so the caller skips its
        /// own type check. False for anything else, and for a null <paramref name="target"/> (an
        /// unresolved one reports itself).</para>
        /// </summary>
        private static bool JudgeNothingConversion(ExpressionNode value, TypeInfo target) =>
            target != null && IsNothingLiteral(value);

        /// <summary>
        /// "a Double", "an Integer" — the spec's messages use both, so the article is computed.
        /// ⚠ The unsigned family is the exception a letter test gets wrong: <c>UInteger</c> is spoken
        /// "you-integer", so it takes "a" — a leading 'U' followed by another capital is that family.
        /// </summary>
        private static string Article(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return "a";
            if (typeName[0] == 'U' && typeName.Length > 1 && char.IsUpper(typeName[1])) return "a";
            return "AEIOUaeiou".IndexOf(typeName[0]) >= 0 ? "an" : "a";
        }

        /// <summary>
        /// <see cref="TypeInfo.IsAssignableFrom"/> WITHOUT its permissive narrowing arm (the single
        /// <c>if</c> that admits integral ← floating AND integral ← integral, so that
        /// <c>Dim i As Integer = a / b</c> keeps compiling). Into an integral target only a genuine
        /// widening is admitted: never a floating or Decimal source, and an integral source only when
        /// EVERY value of it fits the target (Byte → Integer, Integer → Long; not Long → Integer, not
        /// Integer → UInteger). IsAssignableFrom lists just one of those pairs (Long ← Integer) ahead of
        /// the arm — the others were only ever admitted BY the arm, so excluding it wholesale would
        /// refuse <c>New Integer() {aByte}</c>, which VB widens.
        /// </summary>
        private static bool WidensTo(TypeInfo source, TypeInfo target)
        {
            if (source.IsNumeric() && target.IsNumeric() && target.IsIntegral())
            {
                if (!source.IsIntegral())
                {
                    return false;   // floating or Decimal into an integral array is the narrowing arm
                }

                return TryGetIntegralRange(source.Name, out var sourceMin, out var sourceMax)
                    && TryGetIntegralRange(target.Name, out var targetMin, out var targetMax)
                    && sourceMin >= targetMin && sourceMax <= targetMax;
            }

            return target.IsAssignableFrom(source);
        }

        public void Visit(TupleLiteralNode node)
        {
            var elementTypes = new List<TypeInfo>();

            // Analyze each element
            foreach (var element in node.Elements)
            {
                element.Accept(this);
                var elementType = GetNodeType(element) ?? _typeManager.GetType("Object");
                elementTypes.Add(elementType);
            }

            // Create tuple type
            var typeNames = string.Join(", ", elementTypes.Select(t => t.Name));
            var tupleType = new TypeInfo($"({typeNames})", TypeKind.Tuple);
            tupleType.TupleElementTypes = elementTypes;
            tupleType.TupleElementNames = node.ElementNames.ToList();
            SetNodeType(node, tupleType);
        }

        public void Visit(OperatorDeclarationNode node)
        {
            // Operators must be Shared/Static
            if (!node.IsShared)
            {
                Warning("Operators must be Shared (static)", node.Line, node.Column);
            }

            // Resolve the return type
            var returnType = ResolveTypeReference(node.ReturnType);

            // Create a scope for the operator body
            var operatorScope = EnterScope($"Operator {node.OperatorSymbol}", ScopeKind.Function);
            operatorScope.ReturnType = returnType;

            // Register parameters
            foreach (var param in node.Parameters)
            {
                var paramType = ResolveTypeReference(param.Type);
                var paramSymbol = new Symbol(param.Name, SymbolKind.Parameter, paramType, param.Line, param.Column);
                _currentScope.Define(paramSymbol);
            }

            // Analyze the body
            if (node.Body != null)
            {
                node.Body.Accept(this);
            }

            ExitScope();
        }

        public void Visit(EventDeclarationNode node)
        {
            // Resolve the event type (delegate type):
            //   Event X As T            → T
            //   Event X(p As P, …)      → Action(Of P, …), built structurally like a lambda's type
            //   Event X                 → EventHandler (the .NET default)
            TypeInfo eventType;
            if (node.EventType != null)
            {
                eventType = ResolveTypeReference(node.EventType);
            }
            else if (node.HasParameterList)
            {
                eventType = new TypeInfo("Action", TypeKind.Delegate);
                foreach (var p in node.Parameters)
                    eventType.GenericArguments.Add(
                        (p.Type != null ? ResolveTypeReference(p.Type) : null) ?? _typeManager.ObjectType);
            }
            else
            {
                eventType = _typeManager.GetType("EventHandler");
            }

            // Recorded on the node so IRBuilder can carry the REAL type — the IR used to keep
            // only a name, which dropped `Action(Of Integer)` to `Action` on C#.
            SetNodeType(node, eventType);

            // Register the event as a symbol
            var eventSymbol = new Symbol(node.Name, SymbolKind.Event, eventType, node.Line, node.Column);
            _currentScope.Define(eventSymbol);
        }

        public void Visit(RaiseEventStatementNode node)
        {
            // Look up the event
            var eventSymbol = _currentScope.Resolve(node.EventName);
            if (eventSymbol == null)
            {
                Error($"Event '{node.EventName}' is not defined", node.Line, node.Column);
            }

            // ⭐ #124 (ADR-0013 D7): the event is RECORDED, at the one recording point, so the IR
            // builder raises it by its declared spelling. Cleared first, so a re-analysis that no
            // longer resolves an event keeps none.
            node.EventReference = null;
            if (eventSymbol?.Kind == SymbolKind.Event)
            {
                var eventReference = new IdentifierExpressionNode(node.Line, node.Column) { Name = node.EventName };
                SetNodeSymbol(eventReference, eventSymbol);
                node.EventReference = eventReference;
            }

            // Analyze arguments
            foreach (var arg in node.Arguments)
            {
                arg.Accept(this);
            }
        }

        public void Visit(AddHandlerStatementNode node)
        {
            // Analyze the event expression
            node.EventExpression?.Accept(this);

            // Analyze the handler expression
            node.HandlerExpression?.Accept(this);

            ValidateHandlerWiring(node.EventExpression, node.HandlerExpression, "AddHandler",
                node.Line, node.Column);
        }

        public void Visit(RemoveHandlerStatementNode node)
        {
            // Analyze the event expression
            node.EventExpression?.Accept(this);

            // Analyze the handler expression
            node.HandlerExpression?.Accept(this);

            ValidateHandlerWiring(node.EventExpression, node.HandlerExpression, "RemoveHandler",
                node.Line, node.Column);
        }

        /// <summary>
        /// What <c>AddHandler</c>/<c>RemoveHandler</c> can actually be checked for here.
        ///
        /// <para>⛔⛔ Deliberately silent whenever the event side is UNRESOLVED, which on the
        /// target this matters most for is nearly always. <c>EnableNetResolution</c> returns early
        /// for <c>UseWindowsForms</c> (<c>Compiler.cs:145</c>) and the resolver closure cannot reach
        /// <c>System.Windows.Forms.dll</c>, so <c>btnLogin.Click</c> types as <c>Object</c> with no
        /// symbol and no diagnostic. Requiring <c>SymbolKind.Event</c> outright would therefore
        /// reject every correct WinForms program — including the code this designer generates for
        /// D8. The check fires only where there is real evidence of a mistake: a resolved symbol
        /// that is plainly not an event, or two delegate shapes we can both see and that disagree.
        /// </para>
        /// </summary>
        private void ValidateHandlerWiring(
            ExpressionNode eventExpression, ExpressionNode handlerExpression,
            string keyword, int line, int column)
        {
            if (eventExpression == null || handlerExpression == null)
            {
                return;
            }

            var eventSymbol = GetNodeSymbol(eventExpression);
            var eventType = GetNodeType(eventExpression);

            // A resolved symbol that is neither an event nor delegate-typed is a real mistake:
            // `AddHandler someInteger, AddressOf Foo` wires nothing and reports nothing today.
            if (eventSymbol != null &&
                eventSymbol.Kind != SymbolKind.Event &&
                eventSymbol.Kind != SymbolKind.Property &&
                eventType != null &&
                eventType.Kind != TypeKind.Delegate &&
                !IsUnresolvedType(eventType))
            {
                Error($"'{eventSymbol.Name}' is a {eventSymbol.Kind}, not an event, so " +
                      $"{keyword} cannot attach a handler to it.", line, column);
                return;
            }

            // Shape comparison, only when BOTH shapes are visible. GetDelegateParameterTypes
            // returns null for anything it cannot read, and a null on either side means "no
            // evidence", never "mismatch".
            var expected = GetDelegateParameterTypes(eventType);
            var actual = GetDelegateParameterTypes(GetNodeType(handlerExpression));

            if (expected == null || actual == null)
            {
                return;
            }

            if (expected.Count != actual.Count)
            {
                Error($"the handler passed to {keyword} takes {actual.Count} parameter(s) but the " +
                      $"event supplies {expected.Count}.", line, column);
                return;
            }

            for (var i = 0; i < expected.Count; i++)
            {
                if (IsDefiniteParameterMismatch(expected[i], actual[i]))
                {
                    Error($"the handler passed to {keyword} takes '{actual[i].Name}' as parameter " +
                          $"{i + 1}, but the event supplies '{expected[i].Name}'.", line, column);
                    return;
                }
            }
        }

        /// <summary>
        /// True only when two parameter types CANNOT be the same type — never merely "these look
        /// different".
        ///
        /// <para>⛔ Restricted to primitives on both sides, and there is no general
        /// assignability helper in this analyzer to widen it with. Comparing class names would
        /// report <c>EventArgs</c> against <c>MouseEventArgs</c> as a mismatch, which is the
        /// ordinary correct shape of an event handler; primitives have no inheritance, so a
        /// difference between two of them is a real disagreement and not a widening. Anything
        /// outside that — an unresolved type, a class, an interface, a foreign type — is treated
        /// as no evidence, because a false error on a hot path is worse than a missed one.</para>
        /// </summary>
        private bool IsDefiniteParameterMismatch(TypeInfo expected, TypeInfo actual)
        {
            if (expected == null || actual == null ||
                IsUnresolvedType(expected) || IsUnresolvedType(actual))
            {
                return false;
            }

            if (expected.Kind != TypeKind.Primitive || actual.Kind != TypeKind.Primitive)
            {
                return false;
            }

            return !expected.Name.Equals(actual.Name, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// True when the type is the resolver's stand-in for "I could not work this out" rather
        /// than a type the user wrote. Everything unresolved lands on Object here (IsNetType), so
        /// treating Object as evidence would turn every unreadable .NET member into a false error.
        /// </summary>
        private bool IsUnresolvedType(TypeInfo type) =>
            type == null ||
            type.Name.Equals("Object", StringComparison.OrdinalIgnoreCase) ||
            type.Kind == TypeKind.Foreign;

        public void Visit(TypePatternNode node)
        {
            // Resolve the match type
            if (node.MatchType != null)
            {
                var resolvedType = ResolveTypeReference(node.MatchType);
                if (resolvedType == null)
                {
                    Error($"Unknown type '{node.MatchType.Name}' in type pattern", node.Line, node.Column);
                }
            }

            // If there's a variable binding, add it to scope
            if (!string.IsNullOrEmpty(node.VariableName) && node.MatchType != null)
            {
                var resolvedType = ResolveTypeReference(node.MatchType);
                if (resolvedType != null)
                {
                    var symbol = new Symbol(node.VariableName, SymbolKind.Variable, resolvedType, node.Line, node.Column);
                    _currentScope.Define(symbol);
                    // The IR builder registers the binding from this (#169, ADR-0013 D5).
                    SetNodeType(node, resolvedType);
                }
            }

            // Analyze When guard if present
            node.WhenGuard?.Accept(this);
        }

        public void Visit(ConstantPatternNode node)
        {
            // Analyze the constant value
            node.Value?.Accept(this);

            // Analyze When guard if present
            node.WhenGuard?.Accept(this);
        }

        public void Visit(RangePatternNode node)
        {
            // Analyze bounds. ⚠ No "bounds should be numeric" warning: `Case "a" To "z"` is valid VB
            // (strings and Chars range too). The warning here was never reached while this visitor
            // had no caller; once CaseClauseNode began analyzing its patterns it fired on every
            // string range, at a column the parser never set.
            node.LowerBound?.Accept(this);
            node.UpperBound?.Accept(this);

            // Analyze When guard if present
            node.WhenGuard?.Accept(this);
        }

        public void Visit(ComparisonPatternNode node)
        {
            // Analyze the comparison value
            node.Value?.Accept(this);

            // Validate operator
            var validOperators = new[] { ">", "<", ">=", "<=", "=", "<>" };
            if (!validOperators.Contains(node.Operator))
            {
                Error($"Invalid comparison operator '{node.Operator}' in pattern", node.Line, node.Column);
            }

            // Analyze When guard if present
            node.WhenGuard?.Accept(this);
        }

        public void Visit(NothingPatternNode node)
        {
            // Nothing pattern matches null values
            // Analyze When guard if present
            node.WhenGuard?.Accept(this);
        }

        public void Visit(OrPatternNode node)
        {
            // Or pattern combines multiple alternative patterns
            foreach (var alt in node.Alternatives)
            {
                alt.Accept(this);
            }
            // Analyze When guard if present
            node.WhenGuard?.Accept(this);
        }

        public void Visit(TuplePatternNode node)
        {
            // Tuple pattern matches tuple values by deconstructing elements
            foreach (var element in node.Elements)
            {
                element.Accept(this);
            }
            // Analyze When guard if present
            node.WhenGuard?.Accept(this);
        }

        public void Visit(BindingPatternNode node)
        {
            // Binding pattern captures the matched value with a variable name, typed as the
            // Select subject; the variable is used in the When guard expression.
            if (!string.IsNullOrEmpty(node.VariableName))
            {
                var bindingType = _selectSubjectType ?? _typeManager.ObjectType;
                _currentScope.Define(new Symbol(node.VariableName, SymbolKind.Variable,
                    bindingType, node.Line, node.Column));
                // The IR builder registers the binding from this (#169, ADR-0013 D5).
                SetNodeType(node, bindingType);
            }

            // Analyze When guard if present
            node.WhenGuard?.Accept(this);
        }

        public void Visit(AwaitExpressionNode node)
        {
            // Check that we're inside an async function
            var funcScope = _currentScope.GetFunctionScope();
            // Note: In a full implementation, we would check if the function has IsAsync set
            // For now, just analyze the expression

            node.Expression?.Accept(this);

            // Await unwraps Task(Of T) to T; awaiting a non-generic Task yields no value.
            // Async functions declared with a bare return type (As Integer) already report T.
            var exprType = node.Expression != null ? GetNodeType(node.Expression) : null;
            SetNodeType(node, UnwrapTaskType(exprType) ?? _typeManager.ObjectType);
        }

        /// <summary>
        /// Returns true if the type is System.Threading.Tasks.Task (generic or not)
        /// </summary>
        private static bool IsTaskType(TypeInfo type)
        {
            return type != null &&
                   (type.Name == "Task" || type.Name == "System.Threading.Tasks.Task");
        }

        /// <summary>
        /// Unwraps Task(Of T) to T. A non-generic Task unwraps to Void.
        /// Non-Task types are returned unchanged.
        /// </summary>
        private TypeInfo UnwrapTaskType(TypeInfo type)
        {
            if (!IsTaskType(type))
                return type;

            return type.GenericArguments != null && type.GenericArguments.Count == 1
                ? type.GenericArguments[0]
                : _typeManager.VoidType;
        }

        public void Visit(YieldStatementNode node)
        {
            // Check that we're inside an iterator function
            var funcScope = _currentScope.GetFunctionScope();
            if (funcScope == null)
            {
                Error("Yield statement must be inside a function", node.Line, node.Column);
            }

            // Analyze the value if not a yield break
            if (!node.IsBreak && node.Value != null)
            {
                node.Value.Accept(this);
            }
        }

        public void Visit(LinqQueryExpressionNode node)
        {
            // Create a new scope for LINQ query to manage range variables
            EnterScope("LinqQuery", ScopeKind.Block);

            TypeInfo currentResultType = _typeManager.ObjectType;

            // Analyze each clause
            foreach (var clause in node.Clauses)
            {
                // #169: what this clause brings into scope, for the IR builder (ADR-0013 D5).
                var declared = new List<Symbol>();
                _linqRangeVariables[clause] = declared;

                switch (clause)
                {
                    case FromClause from:
                        from.Collection?.Accept(this);
                        var collectionType = GetNodeType(from.Collection);

                        // #224: the range variable is the ELEMENT of the source — an array's element
                        // type, or the T of a List(Of T) / IEnumerable(Of T). Only arrays were read
                        // before, so a List's range variable was Object and `x * 10` was refused.
                        TypeInfo elementType = _typeManager.ObjectType;
                        var multiDimensional = RefuseWholeMultiDimensionalArrayUse(
                            collectionType, "as a query source", from.Line, from.Column);
                        if (QuerySourceElementType(collectionType) is TypeInfo sourceElement)
                        {
                            elementType = sourceElement;
                        }
                        else if (!multiDimensional && collectionType != null)
                        {
                            Error($"A query source must be an array, a List(Of T) or an IEnumerable(Of T); " +
                                  $"'{collectionType}' is not supported as a query source", from.Line, from.Column);
                        }

                        // Define the range variable with inferred type
                        var symbol = new Symbol(from.VariableName, SymbolKind.Variable, elementType, from.Line, from.Column);
                        DefineRangeVariable(symbol, declared);
                        currentResultType = elementType;
                        break;

                    case WhereClause where:
                        AnalyzeQueryLambdaBody(where.Condition);
                        var condType = GetNodeType(where.Condition);
                        if (condType != null && !condType.Equals(_typeManager.BooleanType))
                        {
                            Warning($"Where condition should be Boolean, got '{condType}'", where.Line, where.Column);
                        }
                        break;

                    case SelectClause select:
                        AnalyzeQueryLambdaBody(select.Selector);
                        currentResultType = GetNodeType(select.Selector) ?? _typeManager.ObjectType;
                        break;

                    case OrderByClause orderBy:
                        AnalyzeQueryLambdaBody(orderBy.KeySelector);
                        break;

                    case GroupByClause groupBy:
                        RefuseUnloweredQueryClause("Group By", groupBy);
                        groupBy.KeySelector?.Accept(this);
                        if (groupBy.ElementSelector != null)
                        {
                            groupBy.ElementSelector.Accept(this);
                        }

                        // If there's an Into variable, define it in scope
                        if (!string.IsNullOrEmpty(groupBy.IntoVariable))
                        {
                            // The into variable represents IGrouping<TKey, TElement>
                            var groupingType = _typeManager.ObjectType;  // Simplified
                            var intoSymbol = new Symbol(groupBy.IntoVariable, SymbolKind.Variable, groupingType, groupBy.Line, groupBy.Column);
                            DefineRangeVariable(intoSymbol, declared);
                        }
                        break;

                    case JoinClause join:
                        RefuseUnloweredQueryClause("Join", join);
                        join.Collection?.Accept(this);
                        join.OuterKeySelector?.Accept(this);
                        join.InnerKeySelector?.Accept(this);

                        // Define the join range variable
                        var joinCollectionType = GetNodeType(join.Collection);
                        TypeInfo joinElementType = _typeManager.ObjectType;
                        RefuseWholeMultiDimensionalArrayUse(
                            joinCollectionType, "as a query source", join.Line, join.Column);
                        if (joinCollectionType?.Kind == TypeKind.Array)
                        {
                            joinElementType = joinCollectionType.ElementType ?? _typeManager.ObjectType;
                        }

                        var joinSymbol = new Symbol(join.VariableName, SymbolKind.Variable, joinElementType, join.Line, join.Column);
                        DefineRangeVariable(joinSymbol, declared);

                        // Validate key types match
                        var outerKeyType = GetNodeType(join.OuterKeySelector);
                        var innerKeyType = GetNodeType(join.InnerKeySelector);
                        if (outerKeyType != null && innerKeyType != null && !_typeManager.AreCompatible(outerKeyType, innerKeyType))
                        {
                            Warning($"Join key types '{outerKeyType}' and '{innerKeyType}' are not compatible", join.Line, join.Column);
                        }

                        // If there's an Into variable, it's a group join
                        if (!string.IsNullOrEmpty(join.IntoVariable))
                        {
                            var groupJoinType = _typeManager.ObjectType;  // Simplified: should be IEnumerable<joinElementType>
                            var intoSymbol = new Symbol(join.IntoVariable, SymbolKind.Variable, groupJoinType, join.Line, join.Column);
                            DefineRangeVariable(intoSymbol, declared);
                        }
                        break;

                    case AggregateClause aggregate:
                        RefuseUnloweredQueryClause("Aggregate", aggregate);
                        aggregate.Collection?.Accept(this);
                        if (aggregate.Selector != null)
                        {
                            aggregate.Selector.Accept(this);
                        }

                        var aggCollectionType = GetNodeType(aggregate.Collection);
                        TypeInfo aggElementType = _typeManager.ObjectType;
                        RefuseWholeMultiDimensionalArrayUse(
                            aggCollectionType, "as a query source", aggregate.Line, aggregate.Column);
                        if (aggCollectionType?.Kind == TypeKind.Array)
                        {
                            aggElementType = aggCollectionType.ElementType ?? _typeManager.ObjectType;
                        }

                        var aggSymbol = new Symbol(aggregate.VariableName, SymbolKind.Variable, aggElementType, aggregate.Line, aggregate.Column);
                        DefineRangeVariable(aggSymbol, declared);

                        if (!string.IsNullOrEmpty(aggregate.IntoVariable))
                        {
                            var intoSymbol = new Symbol(aggregate.IntoVariable, SymbolKind.Variable, _typeManager.ObjectType, aggregate.Line, aggregate.Column);
                            DefineRangeVariable(intoSymbol, declared);
                        }
                        break;

                    case LetClause let:
                        RefuseUnloweredQueryClause("Let", let);
                        let.Value?.Accept(this);
                        var letType = GetNodeType(let.Value) ?? _typeManager.ObjectType;
                        var letSymbol = new Symbol(let.VariableName, SymbolKind.Variable, letType, let.Line, let.Column);
                        DefineRangeVariable(letSymbol, declared);
                        break;

                    case TakeClause take:
                        take.Count?.Accept(this);
                        var takeCountType = GetNodeType(take.Count);
                        if (takeCountType != null && !takeCountType.IsIntegral())
                        {
                            Error($"Take count must be an integer type, got '{takeCountType}'", take.Line, take.Column);
                        }
                        break;

                    case SkipClause skip:
                        skip.Count?.Accept(this);
                        var skipCountType = GetNodeType(skip.Count);
                        if (skipCountType != null && !skipCountType.IsIntegral())
                        {
                            Error($"Skip count must be an integer type, got '{skipCountType}'", skip.Line, skip.Column);
                        }
                        break;

                    case DistinctClause distinct:
                        // No additional validation needed
                        break;
                }
            }

            // #224: a query is an IEnumerable(Of T) of its last projection — VB's own type for it,
            // and what its lowering (IRBuilder: a chain of Where/Select/OrderBy calls) produces. It
            // was typed as an ARRAY, which no lowering ever produced: `Return From …` in a Function
            // `As IEnumerable(Of Integer)` was refused, and C# declared the local `object[]`.
            SetNodeType(node, QuerySequenceType(currentResultType));

            ExitScope();
        }

        /// <summary>
        /// #224 — the element type a query over <paramref name="source"/> ranges over, or null when
        /// the source is not one the lowering supports: a one-dimensional array (its element type), or a
        /// <c>List(Of T)</c> / <c>IEnumerable(Of T)</c> (its T — a query's own result is the latter). A
        /// String, a Dictionary, a HashSet and the rest are refused: the lowering calls the source's LINQ
        /// operators, and the JavaScript backend lowers those onto Array methods for exactly these shapes
        /// (a JS string or Set has no <c>filter</c>, so admitting one would be a run-time TypeError).
        /// </summary>
        internal static TypeInfo QuerySourceElementType(TypeInfo source)
        {
            if (source == null) return null;
            if (source.Kind == TypeKind.Array)
                return source.ArrayRank <= 1 ? source.ElementType : null;

            var bare = source.Name ?? "";
            var dot = bare.LastIndexOf('.');
            if (dot >= 0) bare = bare.Substring(dot + 1);
            var isSequence = bare.Equals("List", StringComparison.OrdinalIgnoreCase)
                || bare.Equals("IEnumerable", StringComparison.OrdinalIgnoreCase);
            return isSequence && source.GenericArguments?.Count == 1 ? source.GenericArguments[0] : null;
        }

        /// <summary>
        /// #224 — <c>IEnumerable(Of element)</c>, built the way a written <c>IEnumerable(Of T)</c> resolves
        /// (<see cref="ResolveTypeReference"/>'s generic arm), so a query assigns to and returns as one.
        /// </summary>
        internal TypeInfo QuerySequenceType(TypeInfo element)
        {
            var arguments = new List<TypeInfo> { element ?? _typeManager.ObjectType };
            var sequence = _typeManager.CreateGenericType("IEnumerable", arguments);
            if (sequence == null)
            {
                sequence = WithNetWidening(new TypeInfo("IEnumerable", TypeKind.Class));
                sequence.GenericArguments.AddRange(arguments);
            }
            return sequence;
        }

        /// <summary>
        /// #224 — a query clause the lowering does not build (it needs a composite or grouped range
        /// variable). Refused here, once, for every backend: before, each was lowered to a call of a
        /// free function of the clause's name, which no backend could run.
        /// </summary>
        private void RefuseUnloweredQueryClause(string clause, LinqClause node)
        {
            Error($"The '{clause}' query clause is not supported. Queries support From (one range " +
                  "variable), Where, Select, Order By [Descending], Take, Skip and Distinct.",
                  node.Line, node.Column);
        }

        /// <summary>
        /// #224 — the query scope whose clause LAMBDA is being analyzed (a Where condition, a Select
        /// selector, an Order By key — each lowers to a lambda over the range variable), or null.
        /// A From collection and a Take/Skip count are values evaluated where the query is built,
        /// and are analyzed outside it, as VB does.
        /// </summary>
        private Scope _queryLambdaScope;

        /// <summary>#224 — analyzes a clause expression that lowers to a lambda (see <see cref="_queryLambdaScope"/>).</summary>
        private void AnalyzeQueryLambdaBody(ExpressionNode body)
        {
            var saved = _queryLambdaScope;
            _queryLambdaScope = _currentScope;
            try { body?.Accept(this); }
            finally { _queryLambdaScope = saved; }
        }

        /// <summary>
        /// #224 — VB's BC36533, "'ByRef' parameter 'n' cannot be used in a query expression.": a ByRef
        /// parameter read inside a clause that lowers to a lambda. Without it C# failed with CS1628
        /// (a ref parameter inside a lambda) — the query twin of <see cref="CheckByRefParameterInLambda"/>.
        /// </summary>
        private void CheckByRefParameterInQuery(Symbol symbol, ASTNode at)
        {
            if (_queryLambdaScope == null || symbol == null || symbol.Kind != SymbolKind.Parameter || !symbol.IsByRef) return;
            if (!IsStrictAncestor(symbol.DeclaringScope, _queryLambdaScope)) return;

            LambdaBoundaryError(
                "BC36533", $"'ByRef' parameter '{symbol.Name}' cannot be used in a query expression.", at);
        }

        /// <summary>
        /// Defines one LINQ range variable in the query scope and, when the scope accepts it,
        /// records it among <paramref name="declared"/> — the clause's entry in
        /// <see cref="LinqRangeVariables"/>.
        /// </summary>
        private void DefineRangeVariable(Symbol symbol, List<Symbol> declared)
        {
            if (_currentScope.Define(symbol)) declared.Add(symbol);
        }

        public void Visit(InlineCodeNode node)
        {
            // Validate the language is one of the supported targets.
            //
            // ⛔ THE SECOND LIST. The lexer's keyword table (BasicLangLexer._keywords) decides
            // which tags LEX as an inline block; this decides which ones ANALYZE. They are
            // independent, and a tag present in one and missing from the other is a construct
            // the compiler accepts at one stage and rejects at the next. Adding a backend means
            // adding it here too — which is exactly what was missed when javascript{ } landed,
            // and only a test that compiled a real block caught it.
            var supportedLanguages = new[] { "csharp", "cpp", "llvm", "msil", "javascript" };
            if (!supportedLanguages.Contains(node.Language.ToLower()))
            {
                Error($"Unsupported inline code language '{node.Language}'. Supported languages: {string.Join(", ", supportedLanguages)}", node.Line, node.Column);
            }

            // Note: The actual code content is not validated during semantic analysis.
            // It will be passed through to the appropriate code generator.
            // The code generator may perform additional validation or simply emit the code as-is.
        }

        // ====================================================================
        // Preprocessor Directives
        // ====================================================================

        public void Visit(PreprocessorDefineNode node)
        {
            // Register the preprocessor symbol in the preprocessor context
            // This is typically handled during a preprocessing phase before parsing
            // For now, just validate the name
            if (string.IsNullOrEmpty(node.Name))
            {
                Error("Preprocessor #Define requires a symbol name", node.Line, node.Column);
            }
        }

        public void Visit(PreprocessorUndefineNode node)
        {
            if (string.IsNullOrEmpty(node.Name))
            {
                Error("Preprocessor #Undefine requires a symbol name", node.Line, node.Column);
            }
        }

        public void Visit(PreprocessorIfNode node)
        {
            // Evaluate the condition at compile time
            // The condition should reference defined preprocessor symbols
            node.Condition?.Accept(this);

            // Analyze the then body
            foreach (var stmt in node.ThenBody)
            {
                stmt.Accept(this);
            }

            // Analyze else-if clauses
            foreach (var elseIf in node.ElseIfClauses)
            {
                elseIf.Condition?.Accept(this);
                foreach (var stmt in elseIf.Body)
                {
                    stmt.Accept(this);
                }
            }

            // Analyze else body
            foreach (var stmt in node.ElseBody)
            {
                stmt.Accept(this);
            }
        }

        public void Visit(PreprocessorIncludeNode node)
        {
            if (string.IsNullOrEmpty(node.FilePath))
            {
                Error("Preprocessor #Include requires a file path", node.Line, node.Column);
            }
        }

        public void Visit(PreprocessorConstNode node)
        {
            if (string.IsNullOrEmpty(node.Name))
            {
                Error("Preprocessor #Const requires a constant name", node.Line, node.Column);
            }

            node.Value?.Accept(this);

            // The constant should evaluate to a compile-time constant value
        }

        public void Visit(PreprocessorRegionNode node)
        {
            // Regions are purely organizational - just analyze the body
            foreach (var stmt in node.Body)
            {
                stmt.Accept(this);
            }
        }

        public void Visit(DeclareNode node)
        {
            // Validate the declare statement
            if (string.IsNullOrEmpty(node.Name))
            {
                Error("Declare statement requires a function/sub name", node.Line, node.Column);
                return;
            }

            if (string.IsNullOrEmpty(node.LibraryName))
            {
                Error("Declare statement requires a Lib clause specifying the library name", node.Line, node.Column);
            }

            // Resolve parameter types
            foreach (var param in node.Parameters)
            {
                param.Accept(this);
            }

            // Resolve return type
            TypeInfo returnType = _typeManager.VoidType;
            if (node.IsFunction && node.ReturnType != null)
            {
                returnType = ResolveTypeReference(node.ReturnType);
            }

            // Register the declared function in the current scope
            var symbol = new Symbol(node.Name, node.IsFunction ? SymbolKind.Function : SymbolKind.Subroutine, returnType, node.Line, node.Column)
            {
                IsExtern = true,
                ReturnType = returnType
            };

            // Add parameters to the symbol
            foreach (var param in node.Parameters)
            {
                var paramType = ResolveTypeReference(param.Type);
                var paramSymbol = new Symbol(param.Name, SymbolKind.Parameter, paramType, param.Line, param.Column)
                {
                    IsByRef = param.IsByRef,
                    IsOptional = param.IsOptional
                };
                symbol.Parameters.Add(paramSymbol);
            }

            if (!_currentScope.Define(symbol))
            {
                Error($"Duplicate declaration of '{node.Name}'", node.Line, node.Column);
            }
        }

        // ====================================================================
        // Statements
        // ====================================================================

        public void Visit(BlockNode node)
        {
            EnterScope("Block", ScopeKind.Block);

            foreach (var statement in node.Statements)
            {
                statement.Accept(this);
            }

            ExitScope();
        }

        public void Visit(IfStatementNode node)
        {
            // Check condition
            node.Condition.Accept(this);
            var condType = GetNodeType(node.Condition);

            if (condType != null && !condType.Equals(_typeManager.BooleanType))
            {
                Warning($"Condition should be Boolean, got '{condType}'", node.Line, node.Column);
            }

            // Check branches
            node.ThenBlock.Accept(this);

            foreach (var (condition, block) in node.ElseIfClauses)
            {
                condition.Accept(this);
                var elseIfCondType = GetNodeType(condition);
                if (elseIfCondType != null && !elseIfCondType.Equals(_typeManager.BooleanType))
                {
                    Warning($"ElseIf condition should be Boolean, got '{elseIfCondType}'", node.Line, node.Column);
                }
                block.Accept(this);
            }

            if (node.ElseBlock != null)
            {
                node.ElseBlock.Accept(this);
            }
        }

        /// <summary>The type of the innermost Select Case subject — what a binding pattern binds.</summary>
        private TypeInfo _selectSubjectType;

        public void Visit(SelectStatementNode node)
        {
            node.Expression.Accept(this);
            var exprType = GetNodeType(node.Expression);

            var savedSubjectType = _selectSubjectType;
            _selectSubjectType = exprType;
            try
            {
                foreach (var caseClause in node.Cases)
                    caseClause.Accept(this);
            }
            finally
            {
                _selectSubjectType = savedSubjectType;
            }

            foreach (var caseClause in node.Cases)
            {
                // (Each clause was already visited above, with the subject type in scope — visiting
                // it again here would analyze it twice and report every error twice.)

                // ADR-0011 D2 (2): `Case Is Nothing` obeys `x Is Nothing`'s operand rule.
                if (exprType != null && caseClause.Patterns != null)
                    foreach (var pattern in caseClause.Patterns)
                        CheckCaseIsNothingOperand(pattern, exprType);

                // Check case values are compatible with expression
                foreach (var value in caseClause.Values)
                {
                    var valueType = GetNodeType(value);
                    if (valueType != null && exprType != null &&
                        !_typeManager.AreCompatible(exprType, valueType))
                    {
                        Error($"Case value type '{valueType}' is not compatible with select expression type '{exprType}'",
                              value.Line, value.Column);
                    }
                }
            }
        }

        public void Visit(CaseClauseNode node)
        {
            foreach (var value in node.Values)
            {
                value.Accept(this);
            }

            // ⛔ The PATTERNS — and so every `When` guard — used to be skipped: the parser puts
            // every Case in Patterns (never Values), so nothing in a Case line was analyzed. A
            // guard's calls reached the backends untyped, an array index `arr(2)` was built as a
            // CALL to the local `arr` (C# CS1955, JavaScript "arr is not a function", a g++
            // error), a member of a call result guessed `.` for a class on C++, and a misspelled
            // name compiled green. The pattern visitors were written and complete; nothing called
            // them. Its own scope, so a binding (`Case n When n > 0`, `Case x As Integer`) is
            // visible to its guard and body and not to the next Case.
            EnterScope("Case", ScopeKind.Block);
            try
            {
                foreach (var pattern in node.Patterns)
                {
                    pattern.Accept(this);
                }

                node.Body.Accept(this);
            }
            finally
            {
                ExitScope();
            }
        }

        public void Visit(ForLoopNode node)
        {
            // Determine loop variable type (use specified type or default to Integer).
            // ResolveTypeName backs up the bare TypeManager lookup: Decimal (and
            // other .NET-fallback types) are not in the built-in table, and
            // silently falling back to Integer would mistype the loop variable —
            // the spec 6.1 For...Step Decimal context needs the real type here.
            TypeInfo loopVarType = _typeManager.IntegerType;
            if (!string.IsNullOrEmpty(node.VariableType))
            {
                loopVarType = _typeManager.GetType(node.VariableType)
                    ?? ResolveTypeName(node.VariableType)
                    ?? _typeManager.IntegerType;
            }

            // `For P = …` with no `As` DRIVES whatever P already denotes — IRBuilder reuses existing
            // storage — so the loop STORES into P and reads it back every iteration, like `P += 1`.
            // A name still bound to a PROPERTY is VB's BC30039 (#221, RefuseLoopControlProperty);
            // in its own Get it binds to the Get's implicit return variable instead (#219), a Local
            // the loop drives. Asked BEFORE the loop scope exists, which is where the IR builder
            // resolves it too.
            //
            // ⭐ #124 (ADR-0013 D3/D6): the same question, asked once, is also RECORDED — the loop's
            // ControlReference is bound at the one recording point (SetNodeSymbol) to whatever the
            // name already denotes, so the IR builder decides "drive existing storage" from this
            // binding and reaches that storage by its DECLARED spelling. Before, it re-resolved the
            // written spelling through its own Ordinal maps: `For total = …` over a local or
            // parameter `Total` declared a second, shadowing local, and over a field `Total` wrote
            // a variable named `total` (an undeclared identifier on C++, a different property on
            // JavaScript).
            node.ControlReference = null;
            if (string.IsNullOrEmpty(node.VariableType)
                && ResolveBareName(node.Variable, node.Line, node.Column, report: false) is Symbol existing)
            {
                var controlReference = new IdentifierExpressionNode(node.Line, node.Column) { Name = node.Variable };
                if (existing.Kind == SymbolKind.Property)
                    RefuseLoopControlProperty(controlReference);   // #221: BC30039; records the binding too
                else
                    SetNodeSymbol(controlReference, AsReturnVariable(controlReference, existing));   // #219: `For F = …` in F
                node.ControlReference = controlReference;
            }

            // Task #174: `For n = …` with no `As` drives an existing `n` too, so inside a lambda it
            // WRITES a ByRef parameter of the procedure around it — VB's BC36639 (E06). The loop
            // variable defined below would hide `n` from every reference in the body, so this is
            // the one place the write is seen.
            if (string.IsNullOrEmpty(node.VariableType))
                CheckByRefParameterInLambda(_currentScope.Resolve(node.Variable), node);

            // Define loop variable
            var loopVarSymbol = new Symbol(node.Variable, SymbolKind.Variable,
                                          loopVarType, node.Line, node.Column);

            EnterScope("ForLoop", ScopeKind.Loop);

            if (!_currentScope.Define(loopVarSymbol))
            {
                Error($"Loop variable '{node.Variable}' conflicts with existing symbol", node.Line, node.Column);
            }

            // Check start, end, and step expressions. Spec 6.1: the bounds of a
            // Decimal loop variable are Decimal contexts — 'For d As Decimal =
            // 0 To 1 Step 0.25' converts each literal from its source text.
            node.Start.Accept(this);
            TryRetypeLiteralToDecimal(node.Start, loopVarType);
            var startType = GetNodeType(node.Start);
            if (startType != null && !startType.IsNumeric())
            {
                Error($"For loop start value must be numeric, got '{startType}'", node.Line, node.Column);
            }

            node.End.Accept(this);
            TryRetypeLiteralToDecimal(node.End, loopVarType);
            var endType = GetNodeType(node.End);
            if (endType != null && !endType.IsNumeric())
            {
                Error($"For loop end value must be numeric, got '{endType}'", node.Line, node.Column);
            }

            if (node.Step != null)
            {
                node.Step.Accept(this);
                TryRetypeLiteralToDecimal(node.Step, loopVarType);
                var stepType = GetNodeType(node.Step);
                if (stepType != null && !stepType.IsNumeric())
                {
                    Error($"For loop step value must be numeric, got '{stepType}'", node.Line, node.Column);
                }
            }

            // Task #168: a `For Each i` nested in this loop may not REUSE its control variable.
            _activeLoopControlSymbols.Add(loopVarSymbol);
            try
            {
                node.Body.Accept(this);
            }
            finally
            {
                _activeLoopControlSymbols.RemoveAt(_activeLoopControlSymbols.Count - 1);
            }

            ExitScope();
        }

        public void Visit(ForEachLoopNode node)
        {
            // Check collection
            node.Collection.Accept(this);
            var collectionType = GetNodeType(node.Collection);

            RefuseWholeMultiDimensionalArrayUse(
                collectionType, "as a For Each collection", node.Line, node.Column);

            // Determine element type - either from explicit type declaration or inferred from collection
            TypeInfo elementType;

            if (node.VariableType != null)
            {
                // Explicit type declaration: For Each n As Integer In ...
                elementType = ResolveTypeReference(node.VariableType);

                if (collectionType != null && collectionType.Kind == TypeKind.Array)
                {
                    if (!elementType.IsAssignableFrom(collectionType.ElementType))
                    {
                        Error($"Cannot assign array element type '{collectionType.ElementType}' to loop variable of type '{elementType}'",
                              node.Line, node.Column);
                    }
                }
                else if (elementType != null && IsStringForEachCollection(collectionType)
                         && !elementType.IsAssignableFrom(_typeManager.CharType))
                {
                    // Task #171: a String's element is a Char, so the loop variable must accept one
                    // — the Array arm's rule, with the element the string enumerates. Before this
                    // `For Each n As Integer In "ab"` compiled and the backends disagreed, all
                    // measured: C# printed 97 98, C++ 97 98 0, JavaScript a b, and MSIL died with
                    // InvalidCastException.
                    Error($"Cannot assign String element type 'Char' to loop variable of type '{elementType}'",
                          node.Line, node.Column);
                }
            }
            else
            {
                // Infer type from collection: For Each n In ...
                if (collectionType != null)
                {
                    if (collectionType.Kind == TypeKind.Array)
                    {
                        elementType = collectionType.ElementType ?? _typeManager.ObjectType;
                    }
                    else if (IsStringForEachCollection(collectionType))
                    {
                        // Task #171: a String enumerates as Char (VB's rule; String implements
                        // IEnumerable(Of Char)). It used to fall to the Object arm below, which
                        // refused `Dim c As Char : For Each c In s` (Object → Char), typed
                        // `ch = "a"c` as an Object comparison (CS0019 in C#, a REFERENCE compare
                        // printing 0 in MSIL), and made `acc & ch` print garbage in MSIL.
                        elementType = _typeManager.CharType;
                    }
                    else if (collectionType.GenericArguments != null && collectionType.GenericArguments.Count > 0)
                    {
                        // For generic collections like List<T>, use the first type argument
                        elementType = collectionType.GenericArguments[0];
                    }
                    else
                    {
                        elementType = _typeManager.ObjectType;
                    }
                }
                else
                {
                    elementType = _typeManager.ObjectType;
                }
            }

            // P2a-2 Task 9 (spec §8.5): a HANDLE-represented .NET collection is iterated through
            // IEnumerable<T>/IEnumerator<T>. This runs AFTER the legacy inference above and
            // OVERRIDES its answer on purpose — the legacy arms key on Kind == Array and on
            // GenericArguments, and a handle-typed List(Of Integer)/Int32() would otherwise bind
            // the loop variable from a shape that has no native storage behind it.
            if (collectionType?.NetHandleTypeFullName != null
                && ProbeNetEnumeration(node, collectionType, ref elementType))
            {
                // elementType was replaced with the constructed element type.
            }

            // #184: `For Each s As String In "ab"` (or over a Char()) — the elements are Chars and
            // the loop variable is a String, VB's Char → String widening. No backend's foreach
            // converts a char to a string (C# CS0030), so the loop iterates a hidden Char and the
            // body begins with `Dim s As String = hidden` (below), whose store converts it.
            var widensCharElement = node.VariableType != null && elementType != null
                && collectionType != null && collectionType.NetHandleTypeFullName == null
                && TypeInfo.IsCharToStringWidening(
                    collectionType.Kind == TypeKind.Array ? collectionType.ElementType
                        : IsStringForEachCollection(collectionType) ? _typeManager.CharType : null,
                    elementType);

            // Set the node type to the element type (used by IRBuilder) — the type the loop
            // ITERATES, which for a widened element is the Char, not the declared String.
            SetNodeType(node, widensCharElement ? _typeManager.CharType : elementType);

            // Task #168: `For Each x In coll` with NO `As` clause names an EXISTING variable when
            // there is one, and REUSES it (VB) — see ForEachControlBinding. Asked BEFORE the loop
            // scope opens, and only without `As`: `For Each x As T` always declares its own `x`
            // (hiding an outer one, as it did before; VB's BC30616 is deliberately not reported).
            // Cleared first, so a re-analysis of this node never keeps a stale binding.
            _forEachControlBindings.Remove(node);
            var reused = node.VariableType == null ? ExistingForEachControlVariable(node) : null;

            EnterScope("ForEachLoop", ScopeKind.Loop);

            Symbol controlSymbol;
            if (reused != null)
            {
                // The loop iterates a hidden variable of the element type, and the body begins
                // with `x = hidden` — analyzed here exactly as a written assignment is, in the loop
                // scope where the hidden name is defined and `x` still resolves outward. Its checks
                // (type compatibility, the constant-fit rule) and its annotations (the target's
                // symbol and declared type, which IRBuilder's assignment lowering reads) come from
                // Visit(AssignmentStatementNode), not from a second copy of them.
                var hiddenName = $"__foreach_{_forEachHiddenVariableCounter++}";
                var hiddenSymbol = new Symbol(hiddenName, SymbolKind.Variable, elementType, node.Line, node.Column);
                _currentScope.Define(hiddenSymbol);
                _synthesizedSymbols.Add(hiddenSymbol);   // #169: no NameBinding (ADR-0013 D5)

                var assignment = new AssignmentStatementNode(node.Line, node.Column)
                {
                    Target = new IdentifierExpressionNode(node.Line, node.Column) { Name = node.Variable },
                    Operator = "=",
                    Value = new IdentifierExpressionNode(node.Line, node.Column) { Name = hiddenName },
                };
                assignment.Accept(this);

                _forEachControlBindings[node] = new ForEachControlBinding(hiddenName, assignment);
                controlSymbol = reused;
            }
            else if (widensCharElement)
            {
                // #184: the #168 shape with a DECLARATION in place of the assignment — the hidden
                // variable holds the Char, and `Dim s As String = hidden` declares the loop's own
                // `s`, analyzed exactly as a written Dim (so IRBuilder's store coercion converts).
                var hiddenName = $"__foreach_{_forEachHiddenVariableCounter++}";
                var hiddenSymbol = new Symbol(hiddenName, SymbolKind.Variable, _typeManager.CharType, node.Line, node.Column);
                _currentScope.Define(hiddenSymbol);
                _synthesizedSymbols.Add(hiddenSymbol);   // #169: no NameBinding (ADR-0013 D5)

                var declaration = new VariableDeclarationNode(node.Line, node.Column)
                {
                    Name = node.Variable,
                    Type = node.VariableType,
                    Initializer = new IdentifierExpressionNode(node.Line, node.Column) { Name = hiddenName },
                };
                declaration.Accept(this);

                _forEachControlBindings[node] = new ForEachControlBinding(hiddenName, declaration);
                controlSymbol = GetNodeSymbol(declaration);
            }
            else
            {
                var loopVarSymbol = new Symbol(node.Variable, SymbolKind.Variable, elementType, node.Line, node.Column);
                if (!_currentScope.Define(loopVarSymbol))
                {
                    Error($"Loop variable '{node.Variable}' conflicts with existing symbol", node.Line, node.Column);
                }
                controlSymbol = loopVarSymbol;
            }

            _activeLoopControlSymbols.Add(controlSymbol);
            try
            {
                node.Body.Accept(this);
            }
            finally
            {
                _activeLoopControlSymbols.RemoveAt(_activeLoopControlSymbols.Count - 1);
            }

            ExitScope();
        }

        /// <summary>
        /// Task #171: whether a For Each collection is a String, which enumerates as
        /// <c>Char</c>. Never an array: a handle <c>System.String[]</c> is
        /// <c>TypeInfo(Name: "String", Kind: Array)</c> and belongs to the Array arm.
        /// </summary>
        private static bool IsStringForEachCollection(TypeInfo collectionType)
        {
            if (collectionType == null || collectionType.Kind == TypeKind.Array) return false;
            return string.Equals(collectionType.Name, "String", StringComparison.OrdinalIgnoreCase)
                || string.Equals(collectionType.Name, "System.String", StringComparison.OrdinalIgnoreCase)
                || string.Equals(collectionType.NetHandleTypeFullName, "System.String", StringComparison.Ordinal);
        }

        /// <summary>
        /// Task #168: the EXISTING variable a <c>For Each x In coll</c> (no <c>As</c>) reuses, or
        /// null when the loop declares its own <c>x</c> (a new loop-scoped variable of the element
        /// type, as before).
        ///
        /// <para>Resolved by the SAME chain a bare read of <c>x</c> uses
        /// (<see cref="ResolveBareName"/>), silently: "not found" is not an error here, it is the
        /// declaring form. What it finds decides (<see cref="ClassifyForEachControlName"/>):</para>
        /// <list type="bullet">
        /// <item><b>a variable</b> — a local, a parameter (by value or ByRef), a module variable
        /// (this module's, another's, an imported one's) or a field of the enclosing class or a
        /// base, read bare — is REUSED;</item>
        /// <item><b>a constant, a property or an event</b> is refused. Each used to be SHADOWED
        /// without a word: the loop declared a same-named variable, and after <c>Next</c> the name
        /// meant the constant again. A property is VB's own BC30039 (#221,
        /// <see cref="LoopControlPropertyMessage"/>, the counted <c>For</c>'s refusal too); a
        /// constant or an event is named in BasicLang's own message;</item>
        /// <item><b>anything else</b> — a type, a module, a namespace, a METHOD — declares a new
        /// variable, as before. For a type that is VB's own rule (Roslyn declares a fresh local
        /// when the name binds only to a type). For a method it is a deliberate departure from VB:
        /// BasicLang's pass 1 flattens EVERY procedure signature, class methods included, into the
        /// global scope, and the standard library puts <c>Day</c>, <c>Hour</c>, <c>Year</c>,
        /// <c>Min</c>, <c>Str</c>, <c>Val</c>, <c>Left</c>, … there too — so "resolves to a
        /// method" is true of ordinary loop-variable names that mean no method at the loop.
        /// MEASURED: refusing it broke <c>For Each val In d.Values</c>
        /// (<c>CppCollectionTests.Cpp_DictionaryOperations_CompileAndRun</c>).</item>
        /// </list>
        ///
        /// <para>⛔ A variable that is ALREADY the control variable of an enclosing <c>For</c> /
        /// <c>For Each</c> is refused too — VB's BC30069. Reusing it is not merely VB-illegal: an
        /// enclosing <c>For Each</c> DECLARED it, so the backends emit it as that loop's own
        /// iteration variable, and the inner loop's store into it does not compile or run there.
        /// MEASURED with this refusal removed: CS1656 ("cannot assign to a foreach iteration
        /// variable") on C#, and "TypeError: Assignment to constant variable" on JavaScript,
        /// while C++ and MSIL ran.</para>
        ///
        /// <para>After an error the loop declares its own variable, as it did before, so the body
        /// is analyzed without a cascade.</para>
        /// </summary>
        private Symbol ExistingForEachControlVariable(ForEachLoopNode node)
        {
            var symbol = ResolveBareName(node.Variable, node.Line, node.Column, report: false);
            if (symbol == null) return null;

            var kind = ClassifyForEachControlName(symbol, out var what);
            if (kind == ForEachControlName.DeclaresNew) return null;
            if (kind == ForEachControlName.Refused && symbol.Kind == SymbolKind.Property)
            {
                VbCodedError("BC30039", LoopControlPropertyMessage, node);   // #221
                return null;
            }
            if (kind == ForEachControlName.Refused)
            {
                Error($"'{node.Variable}' is {what} and cannot be used as a For Each control variable. " +
                      $"Use a variable, or declare a new one with 'For Each {node.Variable} As <type>'",
                      node.Line, node.Column);
                return null;
            }

            if (_activeLoopControlSymbols.Contains(symbol))
            {
                Error($"For Each control variable '{node.Variable}' is already in use by an enclosing For or For Each loop",
                      node.Line, node.Column);
                return null;
            }

            return symbol;
        }

        private enum ForEachControlName { Reused, Refused, DeclaresNew }

        /// <summary>vbc's own text for BC30039 (#221), measured.</summary>
        private const string LoopControlPropertyMessage =
            "Loop control variable cannot be a property or a late-bound indexed array.";

        /// <summary>
        /// ⭐ #221 — VB's BC30039: a counted <c>For</c> with no <c>As</c> whose control name binds
        /// to a PROPERTY — instance or Shared, auto or Get/Set, ReadOnly or WriteOnly, own or
        /// inherited — is refused (the <c>For Each</c> arm is <see cref="ExistingForEachControlVariable"/>).
        /// Before, a ReadWrite one was DRIVEN, a ReadOnly one was BC30526 and a WriteOnly one
        /// BC30524; vbc reports BC30039 alone for all three (measured), so neither is judged here.
        ///
        /// <para>Decided by the symbol the name BINDS to, never its spelling: the name is visited
        /// as the pure write target (no BC30524), so in its own <c>Get</c> it becomes the Get's
        /// implicit return variable (#219, <see cref="AsReturnVariable"/>) — a Local the loop
        /// drives, as vbc does. <c>For F = …</c> in <c>Function F</c> never reaches here (a
        /// Function symbol, bound by the caller), nor does a field, a local or a parameter spelled
        /// like a property, which lookup finds first.</para>
        /// </summary>
        private void RefuseLoopControlProperty(IdentifierExpressionNode controlReference)
        {
            var outer = _pureWriteTarget;
            _pureWriteTarget = controlReference;
            try
            {
                controlReference.Accept(this);
            }
            finally
            {
                _pureWriteTarget = outer;
            }

            if (BoundProperty(controlReference) != null)
                VbCodedError("BC30039", LoopControlPropertyMessage, controlReference);
        }

        /// <summary>
        /// What a <c>For Each</c> control name that RESOLVED does — see
        /// <see cref="ExistingForEachControlVariable"/> for the three answers and why.
        /// <paramref name="what"/> names a refused symbol for the diagnostic ("'x' is ___"). A
        /// constant is Constant-kind or anything flagged <see cref="Symbol.IsConstant"/> — the flag
        /// is what the assignment check asks.
        /// </summary>
        private static ForEachControlName ClassifyForEachControlName(Symbol symbol, out string what)
        {
            what = null;
            if (symbol.IsConstant || symbol.Kind == SymbolKind.Constant)
            {
                what = "a constant";
                return ForEachControlName.Refused;
            }
            switch (symbol.Kind)
            {
                case SymbolKind.Variable:
                case SymbolKind.Parameter:
                    return ForEachControlName.Reused;
                case SymbolKind.Property:
                    return ForEachControlName.Refused;   // #221: VB's BC30039, its own message
                case SymbolKind.Event:
                    what = "an event";
                    return ForEachControlName.Refused;
                default:
                    return ForEachControlName.DeclaresNew;
            }
        }

        // Stack of With object types for nested With blocks
        private Stack<TypeInfo> _withObjectTypes = new Stack<TypeInfo>();

        public void Visit(WithStatementNode node)
        {
            // Create a scope for the With block where member access can be implicit. The carrier
            // (`Dim __withN = Object`) is declared INSIDE it, so it is gone after End With.
            EnterScope("WithBlock", ScopeKind.Block);

            // Analyze the object expression — through the carrier's declaration when there is one
            // (it is the carrier's initializer), so it is analyzed exactly once.
            if (node.Carrier != null)
                node.Carrier.Accept(this);
            else
                node.Object.Accept(this);
            var objectType = GetNodeType(node.Object);

            // Push the With object type for implicit member access resolution
            _withObjectTypes.Push(objectType);

            node.Body.Accept(this);

            _withObjectTypes.Pop();
            ExitScope();
        }

        public void Visit(ImplicitWithMemberNode node)
        {
            if (_withObjectTypes.Count == 0 || node.Object == null)
            {
                Error("Implicit member access (.) is only valid inside a With block", node.Line, node.Column);
                SetNodeType(node, _typeManager.ObjectType);
                return;
            }

            // `.W` is `receiver.W` (the parser filled Object), so it takes the member-access path
            // whole: base-chain lookup, .NET members, property-read checks, the web library's
            // unavailable-member report — one implementation, not a second copy of each.
            Visit((MemberAccessExpressionNode)node);
        }

        public void Visit(WhileLoopNode node)
        {
            node.Condition.Accept(this);
            var condType = GetNodeType(node.Condition);

            if (condType != null && !condType.Equals(_typeManager.BooleanType))
            {
                Warning($"While condition should be Boolean, got '{condType}'", node.Line, node.Column);
            }

            EnterScope("WhileLoop", ScopeKind.Loop);
            node.Body.Accept(this);
            ExitScope();
        }

        public void Visit(DoLoopNode node)
        {
            EnterScope("DoLoop", ScopeKind.Loop);
            node.Body.Accept(this);
            ExitScope();

            if (node.Condition != null)
            {
                node.Condition.Accept(this);
                var condType = GetNodeType(node.Condition);

                if (condType != null && !condType.Equals(_typeManager.BooleanType))
                {
                    Warning($"Loop condition should be Boolean, got '{condType}'", node.Line, node.Column);
                }
            }
        }

        public void Visit(TryStatementNode node)
        {
            node.TryBlock.Accept(this);

            foreach (var catchClause in node.CatchClauses)
            {
                catchClause.Accept(this);
            }

            // ⛔ The Finally body was NEVER analyzed, so nothing in it had a type and nothing in it
            // was checked. MEASURED: `Finally : If n = 7 Then ...` left the comparison untyped, and
            // the C++ backend declared its temp `void*` — "cannot convert 'bool' to 'void*'", a
            // build break for any Finally holding a condition.
            node.FinallyBlock?.Accept(this);
        }

        public void Visit(CatchClauseNode node)
        {
            var exceptionType = ResolveTypeReference(node.ExceptionType);

            // P2a-2 Task 4 (§11.1 ladder-trigger completion): record the resolver-supplied FQ
            // name for a resolved .NET exception type outside the 12-name set. Recording only.
            ProbeNetCatchClause(node);

            EnterScope("Catch", ScopeKind.Block);

            if (!string.IsNullOrEmpty(node.ExceptionVariable))
            {
                var exSymbol = new Symbol(node.ExceptionVariable, SymbolKind.Variable,
                                         exceptionType, node.Line, node.Column);
                _currentScope.Define(exSymbol);
            }

            node.Body.Accept(this);

            ExitScope();
        }

        public void Visit(ThrowStatementNode node)
        {
            if (node.Exception != null)
            {
                node.Exception.Accept(this);
            }
        }

        public void Visit(ReturnStatementNode node)
        {
            var functionScope = _currentScope.GetFunctionScope();
            if (functionScope == null)
            {
                Error("Return statement outside of function", node.Line, node.Column);
                return;
            }

            // A multi-line Function lambda whose return type is being INFERRED (#164) has no
            // expected type yet: record what is returned instead of checking it.
            if (functionScope.InferredReturnTypes != null)
            {
                VisitReturnInInferringLambda(node, functionScope);
                return;
            }

            // Inside an Async function declared As Task(Of T), Return expressions
            // type-check against the unwrapped T (VB.NET semantics)
            var expectedReturnType = functionScope.IsAsync
                ? UnwrapTaskType(functionScope.ReturnType)
                : functionScope.ReturnType;

            if (node.Value != null)
            {
                // Let lambdas infer their parameter types from the function return type, and a
                // lambda or AddressOf convert to a user Delegate (#187)
                if (IsDelegateTargetedExpression(node.Value))
                    _lambdaTargetType = functionScope.ReturnType;

                node.Value.Accept(this);
                // Spec 6.1: Return in a Decimal function is a Decimal context —
                // 'Return 1.5' converts the literal from its source text.
                TryRetypeLiteralToDecimal(node.Value, expectedReturnType);
                TargetTypeEmptyArrayLiteral(node.Value, expectedReturnType);
                var returnType = GetNodeType(node.Value);

                // BC30439 at the return: `Return 300` from a `Function … As Byte` was CS0031 on
                // C#, 300 on JavaScript and 44 on C++.
                CheckConstantFitsNumericTarget(
                    node.Value, expectedReturnType, "the returned value", node.Line, node.Column);

                if (expectedReturnType.Equals(_typeManager.VoidType))
                {
                    Error("Cannot return a value from a subroutine", node.Line, node.Column);
                }
                // Allow returning any type when the expected type is a type parameter (generics)
                else if (expectedReturnType.Kind == TypeKind.TypeParameter ||
                         returnType?.Kind == TypeKind.TypeParameter)
                {
                    // Type parameters are checked at instantiation time
                }
                else if (JudgeNothingConversion(node.Value, expectedReturnType))
                {
                    // `Return Nothing` (#173): a null reference, or a value type's default (#186)
                }
                else if (!expectedReturnType.IsAssignableFrom(returnType))
                {
                    Error($"Cannot return type '{returnType}' from function expecting '{expectedReturnType}'" +
                          WithDelegateValueHint(returnType, expectedReturnType),
                          node.Line, node.Column);
                }
            }
            else
            {
                if (!expectedReturnType.Equals(_typeManager.VoidType))
                {
                    Error($"Function must return a value of type '{expectedReturnType}'",
                          node.Line, node.Column);
                }
            }
        }

        /// <summary>
        /// A <c>Return</c> in a multi-line <c>Function</c> lambda whose return type is being
        /// inferred (#164): the value is analyzed and its type recorded as a candidate for
        /// <see cref="DominantReturnType"/>. <c>Return Nothing</c> is analyzed but not recorded — it
        /// converts to any type. A bare <c>Return</c> is refused, as in any Function.
        /// </summary>
        private void VisitReturnInInferringLambda(ReturnStatementNode node, Scope lambdaScope)
        {
            if (node.Value == null)
            {
                Error("Function lambda must return a value", node.Line, node.Column);
                return;
            }

            node.Value.Accept(this);

            if (IsNothingLiteral(node.Value))
                return;

            var returnedType = GetNodeType(node.Value);
            if (returnedType != null)
                lambdaScope.InferredReturnTypes.Add(returnedType);
        }

        public void Visit(ExitStatementNode node)
        {
            // Exit Sub/Function should be inside a sub/function
            if (node.Kind == ExitKind.Sub || node.Kind == ExitKind.Function)
            {
                var functionScope = _currentScope.GetFunctionScope();
                if (functionScope == null)
                {
                    Error($"Exit {node.Kind} outside of {node.Kind.ToString().ToLower()}", node.Line, node.Column);
                }
            }
            // #219: Exit Property only inside a property accessor (its own body, not a lambda there)
            else if (node.Kind == ExitKind.Property)
            {
                if (!_propertyAccessorScopes.Contains(_currentScope.GetFunctionScope()))
                {
                    VbCodedError("BC30066", "'Exit Property' is not valid in a Function or Sub.", node);
                }
            }
            // Exit For/Do/While should be inside a loop
            else if (node.Kind == ExitKind.For || node.Kind == ExitKind.Do || node.Kind == ExitKind.While)
            {
                if (!IsInsideLoop(node.Kind.ToString()))
                {
                    var code = node.Kind switch { ExitKind.Do => "BC30089", ExitKind.For => "BC30096", _ => "BC30097" };
                    VbCodedError(code, $"'Exit {node.Kind}' can only appear inside a '{node.Kind}' statement.", node);
                }
            }
        }

        /// <summary>
        /// Whether a <c>Do</c> / <c>For</c> (or <c>For Each</c>) / <c>While</c> loop of THIS
        /// procedure encloses the statement being visited. A lambda is a procedure of its own:
        /// it cannot leave the loop that created it.
        /// </summary>
        private bool IsInsideLoop(string keyword)
        {
            for (var scope = _currentScope; scope != null; scope = scope.Parent)
            {
                if (scope.Kind is ScopeKind.Function or ScopeKind.Subroutine) return false;
                if (scope.Kind == ScopeKind.Loop && scope.Name.StartsWith(keyword, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        public void Visit(ContinueStatementNode node)
        {
            // Continue For/Do/While should be inside a loop
            if (!IsInsideLoop(node.Kind.ToString()))
            {
                var code = node.Kind switch { ContinueKind.Do => "BC30782", ContinueKind.For => "BC30783", _ => "BC30784" };
                VbCodedError(code, $"'Continue {node.Kind}' can only appear inside a '{node.Kind}' statement.", node);
            }
        }

        /// <summary>
        /// ⭐ Task #178 — THE ONE PLACE a statement decides "this expression is being WRITTEN",
        /// and so the one place BC30526 is judged. Every statement that stores into an expression
        /// visits its target through here instead of <c>Accept</c>:
        /// <list type="bullet">
        /// <item><see cref="Visit(AssignmentStatementNode)"/> — <c>=</c>, every compound operator,
        /// the bare-name form ADR-0007 lowers to the qualified one, <c>Me.</c> / <c>MyBase.</c> /
        /// <c>obj.</c> / <c>Class.</c>, a <c>With</c> block's <c>.P = v</c>, and <c>ReDim</c>, which
        /// the parser lowers to an assignment;</item>
        /// <item><see cref="Visit(UnaryExpressionNode)"/> — <c>++</c> / <c>--</c>.</item>
        /// </list>
        /// Nothing else in the language stores into an EXISTING property: a <c>For</c> or
        /// <c>For Each</c> refuses a property as its control variable (VB's BC30039, #221,
        /// <see cref="RefuseLoopControlProperty"/>; <c>For o.P =</c> does not parse), there are no object
        /// initializers and no parameterized properties, and a ByRef argument is not a write — VB
        /// passes a ReadOnly property's value and skips the write-back (#209: IRBuilder's
        /// <c>CopyOutPropertyArgument</c> lowers that copy-in / copy-out for every backend).
        ///
        /// <para><paramref name="alsoRead"/>: a compound assignment or <c>++</c> READS its target
        /// first, so the target is judged by <see cref="CheckPropertyRead"/> as well (BC30524 on
        /// <c>o.W += 1</c>). A plain <c>=</c> exempts exactly the target node from the read
        /// judgment; everything inside it (a receiver, an index) is still a read.</para>
        /// </summary>
        private void VisitWriteTarget(ExpressionNode target, bool alsoRead)
        {
            var outer = _pureWriteTarget;
            _pureWriteTarget = alsoRead ? null : target;
            try
            {
                target.Accept(this);
            }
            finally
            {
                _pureWriteTarget = outer;
            }

            CheckPropertyWrite(target);
        }

        /// <summary>
        /// BC30526, "Property 'P' is 'ReadOnly'." — a store into a property declared
        /// <c>ReadOnly</c>, as seen through the receiver's STATIC type (the symbol the target
        /// bound to): an interface's ReadOnly property is ReadOnly through that interface even when
        /// the implementing class adds a setter, and writable through the class. A .NET property
        /// binds no symbol; its fact is <see cref="ReadOnlyNetPropertyName"/>'s (#222). Called by
        /// <see cref="VisitWriteTarget"/> only.
        /// </summary>
        private void CheckPropertyWrite(ExpressionNode target)
        {
            var property = BoundProperty(target);
            if (property == null)
            {
                if (ReadOnlyNetPropertyName(target) is { } netProperty)
                    PropertyAccessError("BC30526", $"Property '{netProperty}' is 'ReadOnly'.", target);
                return;
            }
            if (!property.IsReadOnly) return;
            if (IsReadOnlyAutoPropertyInitialization(target, property)) return;

            PropertyAccessError("BC30526", $"Property '{property.Name}' is 'ReadOnly'.", target);
        }

        /// <summary>
        /// ⭐ Task #178 — THE ONE PLACE a property READ is judged: BC30524, "Property 'W' is
        /// 'WriteOnly'." Called by the three visitors that bind a name to a member — a bare
        /// identifier, <c>x.M</c> and a <c>With</c> block's <c>.M</c> — the moment they bind it, so
        /// every rvalue position is covered without listing them (an initializer, an argument, a
        /// condition, an operand of <c>&amp;</c>, a receiver, a ByRef argument, the read half of a
        /// compound assignment). The ONE node exempted is the target of a plain <c>=</c>
        /// (<see cref="_pureWriteTarget"/>).
        /// </summary>
        private void CheckPropertyRead(ExpressionNode node, Symbol symbol)
        {
            if (symbol == null || symbol.Kind != SymbolKind.Property || !symbol.IsWriteOnly) return;
            if (ReferenceEquals(node, _pureWriteTarget)) return;

            PropertyAccessError("BC30524", $"Property '{symbol.Name}' is 'WriteOnly'.", node);
        }

        /// <summary>
        /// The property an assignment target names, or null. Only the three NAMING forms can be a
        /// property; an element (<c>o.Items(0) = 1</c>) or a call result is a store into something
        /// the property RETURNED, which a ReadOnly property allows.
        /// </summary>
        private Symbol BoundProperty(ExpressionNode expression)
        {
            var symbol = expression switch
            {
                // A With block's `.M` is a MemberAccessExpressionNode too (ImplicitWithMemberNode).
                IdentifierExpressionNode or MemberAccessExpressionNode => GetNodeSymbol(expression),
                _ => null,
            };
            return symbol?.Kind == SymbolKind.Property ? symbol : null;
        }

        /// <summary>
        /// ⭐ #222 — THE ONE ANSWER to "is this a .NET property VB calls ReadOnly": its name as .NET
        /// spells it (for vbc's BC30526 message) when it is, else null. Asked by
        /// <see cref="CheckPropertyWrite"/> (the write, every backend) and
        /// <see cref="IsCopyOutPropertyArgument"/> (a ByRef argument is copied in and never written
        /// back) for a target that bound no BasicLang symbol — a .NET member never does.
        ///
        /// <para>Decided from a recorded settability FACT, never from the member's spelling:</para>
        /// <list type="bullet">
        /// <item>metadata — the resolver's descriptor for this node, when the probe recorded an
        /// exact one: a property with no setter at all (<see cref="NetMemberDescriptor.IsGetOnly"/>);</item>
        /// <item>the hand-built tables, for the receivers the claim predicate keeps away from the
        /// resolver: a P1 type's surface row (<see cref="NativeBclMember.IsReadOnly"/>), the
        /// built-in <c>Exception</c>'s own members (#220) for a .NET exception class, which inherits
        /// them, and <see cref="BclReadOnlyProperties"/> for String, the collections and arrays.</item>
        /// </list>
        /// <para>Anything else is unknown and answers null: an unresolved or <c>Object</c>-degraded
        /// receiver (a WinForms member), a BasicLang-declared type, a settable property, a
        /// non-public or <c>init</c> setter and a read-only field (vbc's other codes; on the native
        /// backend <see cref="RefuseWriteToUnsettableNetMember"/>'s BL6017 still covers those).</para>
        /// </summary>
        private string ReadOnlyNetPropertyName(ExpressionNode target)
        {
            // Only `x.P`: a bare name binds a symbol or nothing, and a `With` block's `.P` on a .NET
            // receiver is refused when it binds ("Type 'List' does not have a member 'Count'"), a
            // read included — a gap of its own, which a second error here would only contradict.
            if (target is not MemberAccessExpressionNode member || GetNodeSymbol(member) != null)
                return null;

            if (_netAnnotations.ResolvedMembers.TryGetValue(member, out var net))
            {
                var descriptor = net.Member;
                return net.Exact
                       && descriptor.Kind == NetMemberCategory.Property
                       && descriptor.Parameters.Count == 0
                       && descriptor.IsGetOnly
                    ? descriptor.Name
                    : null;
            }

            var receiver = GetNodeType(member.Object);
            var memberName = member.MemberName;
            if (receiver == null || string.IsNullOrEmpty(memberName)) return null;

            // An array is named after its ELEMENT type (`Box()` is "Box"), so it is judged by kind,
            // before the user-type check below would mistake it for a Box. A multi-dimensional
            // array's whole-array member is already refused (RefuseWholeMultiDimensionalArrayUse).
            if (receiver.Kind == TypeKind.Array)
            {
                return receiver.ArrayRank <= 1
                       && BclReadOnlyProperties.TryGet(null, isArray: true, memberName, out var arrayProperty)
                    ? arrayProperty
                    : null;
            }

            var typeName = receiver.Name;
            if (string.IsNullOrEmpty(typeName) || IsUserDefinedTypeName(typeName)) return null;

            if (NativeBclSurface.TryGetMember(typeName, memberName, out var surfaceMember))
                return surfaceMember.IsReadOnly ? surfaceMember.MemberName : null;

            if (BasicLang.Compiler.CodeGen.CPlusPlus.CppExceptionTypes.IsNetException(typeName))
            {
                return _typeManager.ExceptionType.Members.TryGetValue(memberName, out var inherited)
                       && inherited.Kind == SymbolKind.Property && inherited.IsReadOnly
                    ? inherited.Name
                    : null;
            }

            return BclReadOnlyProperties.TryGet(typeName, isArray: false, memberName, out var property)
                ? property
                : null;
        }

        /// <summary>
        /// VB's ONE exception to BC30526 (Roslyn's <c>PropertySymbol.IsWritable</c>): a ReadOnly
        /// AUTO-property — no Get body, so it has a backing field — may be assigned
        /// <list type="bullet">
        /// <item>directly in a constructor of its DECLARING class — not a derived class's, not
        /// another method, and not a lambda written inside the constructor (the lambda is its own
        /// function; C# refuses it too, CS0200);</item>
        /// <item>of the matching kind: an instance <c>Sub New</c> for an instance property, a
        /// <c>Shared Sub New</c> for a Shared one;</item>
        /// <item>through <c>Me</c>: bare <c>P</c> or <c>Me.P</c> — not <c>obj.P</c> (even another
        /// instance of the same class), not <c>MyBase.P</c>, not a <c>With</c> block's
        /// <c>.P</c>. A Shared property has no <c>Me</c>; bare <c>S</c> or <c>Class.S</c>.</item>
        /// </list>
        /// Every backend compiles the store to the backing field (the MSIL backend in
        /// <c>EmitPropertySet</c>), because there is no setter to call.
        /// </summary>
        private bool IsReadOnlyAutoPropertyInitialization(ExpressionNode target, Symbol property)
        {
            if (!property.IsAutoProperty) return false;

            var function = _currentScope?.GetFunctionScope();
            if (function == null || !ReferenceEquals(function, _constructorScope)) return false;
            if (_constructorIsShared != property.IsShared) return false;

            // Declared by THIS class. Resolution is nearest-first, so when this class declares a
            // property of that name the target bound to it; an inherited one is not ours.
            var declaring = _currentScope.GetClassScope()?.ClassType;
            if (declaring?.Members == null
                || !declaring.Members.TryGetValue(property.Name, out var own)
                || own?.Kind != SymbolKind.Property)
            {
                return false;
            }

            return target switch
            {
                IdentifierExpressionNode => true,
                MemberAccessExpressionNode { Object: IdentifierExpressionNode receiver } => property.IsShared
                    ? GetNodeSymbol(receiver) is { Kind: SymbolKind.Class } receiverClass
                      && string.Equals(receiverClass.Name, declaring.Name, StringComparison.OrdinalIgnoreCase)
                    : receiver.Name.Equals("Me", StringComparison.OrdinalIgnoreCase),
                _ => false,
            };
        }

        /// <summary>
        /// ⭐ #219 / #249 — declares <paramref name="procedureScope"/>'s implicit return variable: a
        /// Local of that scope, spelled as the procedure is DECLARED and typed as its return type.
        /// It is NOT defined in the scope — every lookup of the name still finds the procedure, so a
        /// call (<c>F(n - 1)</c>) stays a call — and a bare reference is moved onto it afterwards, by
        /// <see cref="AsReturnVariable"/>. A Sub, and a Function with no return type, has none.
        /// </summary>
        private void DeclareReturnVariable(Scope procedureScope, ASTNode procedure, string name, TypeInfo returnType,
            SymbolKind ownerKind, bool inaccessible, int line, int column)
        {
            if (procedureScope == null || returnType == null || returnType.Kind == TypeKind.Void) return;
            var symbol = new Symbol(name, SymbolKind.Variable, returnType, line, column)
            {
                DeclaringScope = procedureScope,
            };
            _returnVariableScopes[procedureScope] = new ReturnVariable(procedure, symbol, ownerKind, inaccessible);
        }

        /// <summary>
        /// ⭐ #219 / #249 — THE ONE PLACE a bare reference to a procedure's own name becomes its
        /// implicit return variable: <paramref name="resolved"/> is what lexical lookup found for
        /// <paramref name="reference"/>, and the answer is the symbol to bind it to.
        ///
        /// <para>VB's rule, measured with vbc: inside <c>Function F</c> (or the <c>Get</c> of
        /// <c>P</c>), the name — in any case — denotes the return variable as an assignment target,
        /// a read, a compound target, a ByRef argument, a receiver (<c>F.Length</c>) and inside a
        /// lambda written there; it denotes the PROCEDURE when it is called (<see cref="_procedureNameUse"/>).
        /// Only when lookup found the procedure itself: a local, a parameter or a lambda parameter
        /// spelled like it is nearer and is what the name means.</para>
        ///
        /// <para>An <c>Async</c> or <c>Iterator</c> function's return variable cannot be accessed
        /// (vbc's BC36946); the reference is refused and keeps the procedure.</para>
        /// </summary>
        private Symbol AsReturnVariable(IdentifierExpressionNode reference, Symbol resolved)
        {
            if (resolved == null || ReferenceEquals(reference, _procedureNameUse)) return resolved;
            if (resolved.Kind != SymbolKind.Function && resolved.Kind != SymbolKind.Property) return resolved;

            var returnVariable = EnclosingReturnVariable();
            if (returnVariable == null || returnVariable.OwnerKind != resolved.Kind
                || !string.Equals(returnVariable.Symbol.Name, resolved.Name, StringComparison.OrdinalIgnoreCase))
            {
                return resolved;
            }

            if (returnVariable.Inaccessible)
            {
                VbCodedError("BC36946",
                    "The implicit return variable of an Iterator or Async method cannot be accessed.", reference);
                return resolved;
            }

            _referencedReturnVariables[returnVariable.Procedure] = returnVariable.Symbol;
            return returnVariable.Symbol;
        }

        /// <summary>
        /// The return variable of the procedure the current scope is inside — through any block,
        /// loop or lambda scope, and never past the type or module that holds the procedure.
        /// </summary>
        private ReturnVariable EnclosingReturnVariable()
        {
            for (var scope = _currentScope; scope != null; scope = scope.Parent)
            {
                if (_returnVariableScopes.TryGetValue(scope, out var returnVariable)) return returnVariable;
                if (scope.Kind is ScopeKind.Class or ScopeKind.Interface or ScopeKind.Module
                    or ScopeKind.Namespace or ScopeKind.Global)
                {
                    return null;
                }
            }
            return null;
        }

        /// <summary>
        /// #219 / #249 — the implicit return variable of <paramref name="procedure"/> (a
        /// <see cref="FunctionNode"/>, or a <see cref="PropertyNode"/> for its <c>Get</c>) when its
        /// body names it, else null: the IR builder declares the variable's storage for exactly
        /// these procedures, and returns it wherever the procedure ends without a <c>Return</c>.
        /// </summary>
        internal Symbol ReferencedReturnVariable(ASTNode procedure) =>
            procedure != null && _referencedReturnVariables.TryGetValue(procedure, out var symbol) ? symbol : null;

        /// <summary>
        /// Visits <paramref name="expression"/> — when it is a bare name — as the PROCEDURE it names,
        /// never the return variable (<see cref="_procedureNameUse"/>).
        /// </summary>
        private void VisitAsProcedureName(ExpressionNode expression)
        {
            var outer = _procedureNameUse;
            _procedureNameUse = expression as IdentifierExpressionNode;
            try
            {
                expression.Accept(this);
            }
            finally
            {
                _procedureNameUse = outer;
            }
        }

        /// <summary>
        /// A BC3052x diagnostic at the property use: VB's number as the code (the IDE's error
        /// list and the native build print it) and at the head of the message, as BL6014 does, so
        /// the CLI shows it too.
        /// </summary>
        private void PropertyAccessError(string code, string message, ASTNode at) =>
            VbCodedError(code, message, at);

        /// <summary>
        /// An error carrying VB's own number: as the code (the IDE's error list and the native build
        /// print it) and at the head of the message, as BL6014 does, so the CLI shows it too.
        /// </summary>
        private void VbCodedError(string code, string message, ASTNode at)
        {
            _errors.Add(new SemanticError(
                _errorContext.FormatErrorWithContext($"{code}: {message}"), at.Line, at.Column)
            {
                ErrorCode = code
            });
        }

        // ====================================================================
        // Task #174 — VB's diagnostics at the LAMBDA BOUNDARY. Each backend did something
        // different with these shapes (C++ and JavaScript printed wrong answers, C# failed with a
        // C# error, MSIL refused inside ClosureLowering), so the front end reports VB's own code
        // before any backend runs. ClosureLowering's two refusals (ADR-0010 D4 and N9) stay as
        // backstops for what this does not cover.
        // ====================================================================

        /// <summary>
        /// ⭐ Task #174 — VB's BC36639, "'ByRef' parameter 'n' cannot be used in a lambda
        /// expression.": a reference, read or write, at any lambda nesting depth, to a ByRef
        /// parameter declared OUTSIDE the innermost lambda around it. Decided by the resolved
        /// SYMBOL, never by spelling (ADR-0013): a lambda parameter spelled like the ByRef one
        /// resolves to itself, declared inside the lambda, and is not reported HERE (R7) — the
        /// parameter itself is VB's BC36641 (<see cref="CheckLambdaParameterHides"/>, #217).
        /// BasicLang's lambda parameters cannot be ByRef (the parser takes a bare name), so the
        /// parameter is always an enclosing procedure's.
        /// </summary>
        private void CheckByRefParameterInLambda(Symbol symbol, ASTNode at)
        {
            if (symbol == null || symbol.Kind != SymbolKind.Parameter || !symbol.IsByRef) return;

            var lambda = InnermostLambdaScope();
            if (lambda == null || !IsStrictAncestor(symbol.DeclaringScope, lambda)) return;

            LambdaBoundaryError(
                "BC36639", $"'ByRef' parameter '{symbol.Name}' cannot be used in a lambda expression.", at);
        }

        /// <summary>
        /// ⭐ Task #174 — a <c>Dim</c> inside a lambda that hides a name declared OUTSIDE that
        /// lambda, within the procedure around it: the nearest such declaration decides the code
        /// (<see cref="ReportLambdaLocalHiding"/>). A class field or a module global is not in a
        /// procedure scope and may be hidden (N8, N9). The lambda's OWN blocks are not searched:
        /// a nested-block <c>Dim</c> hiding a local with no lambda between them is task #231.
        /// A <c>Dim</c> that hides nothing yet is remembered for a local declared later in an
        /// enclosing block (<see cref="ReportLambdaLocalsHiddenBy"/>).
        /// </summary>
        private void CheckLambdaLocalHides(VariableDeclarationNode node)
        {
            var lambda = InnermostLambdaScope();
            if (lambda == null) return;

            // The nearest declaration is what the name means outside; one we do not report hides nothing.
            var hidden = NearestEnclosingProcedureLocal(lambda, node.Name);
            if (hidden != null && ReportLambdaLocalHiding(node, hidden)) return;

            if (!_lambdaLocals.TryGetValue(node.Name, out var locals))
                _lambdaLocals[node.Name] = locals = new List<(VariableDeclarationNode Local, Scope Lambda)>();
            locals.Add((node, lambda));
        }

        /// <summary>
        /// ⭐ Task #217 — VB's BC36641: a lambda parameter named (case-insensitively) like a local
        /// or parameter declared OUTSIDE its lambda, within the procedure around it — a
        /// <c>Dim</c>, a local <c>Const</c>, a <c>For</c> / <c>For Each</c> / <c>Catch</c>
        /// variable, a parameter of the procedure or of an enclosing lambda — is an error, never a
        /// silent shadow. The same lookup as <see cref="CheckLambdaLocalHides"/>: a class member or
        /// a module global is not in a procedure scope and may be hidden, and a sibling lambda's
        /// parameter encloses nothing. A parameter that hides nothing yet is remembered for a
        /// local declared later in an enclosing block (<see cref="ReportLambdaLocalsHiddenBy"/>).
        /// </summary>
        private void CheckLambdaParameterHides(ParameterNode parameter, Scope lambda)
        {
            var hidden = NearestEnclosingProcedureLocal(lambda, parameter.Name);
            if (hidden != null && ReportLambdaParameterHiding(parameter, hidden)) return;

            if (!_lambdaParameters.TryGetValue(parameter.Name, out var parameters))
                _lambdaParameters[parameter.Name] = parameters = new List<(ParameterNode Parameter, Scope Lambda)>();
            parameters.Add((parameter, lambda));
        }

        /// <summary>
        /// The nearest declaration of <paramref name="name"/> OUTSIDE <paramref name="lambda"/> and
        /// within the procedure around it (<see cref="IsProcedureLocalScope"/>), skipping what the
        /// analyzer synthesized; null when there is none.
        /// </summary>
        private Symbol NearestEnclosingProcedureLocal(Scope lambda, string name)
        {
            for (var scope = lambda.Parent; scope != null && IsProcedureLocalScope(scope); scope = scope.Parent)
            {
                var hidden = scope.ResolveLocal(name);
                if (hidden != null && !_synthesizedSymbols.Contains(hidden)) return hidden;
            }
            return null;
        }

        /// <summary>VB's BC36641 at <paramref name="parameter"/> when <paramref name="hidden"/> is a
        /// local, a local <c>Const</c> or a parameter; false for anything else.</summary>
        private bool ReportLambdaParameterHiding(ParameterNode parameter, Symbol hidden)
        {
            if (hidden.Kind is not (SymbolKind.Variable or SymbolKind.Constant or SymbolKind.Parameter)) return false;
            LambdaBoundaryError(
                "BC36641",
                $"Lambda parameter '{parameter.Name}' hides a variable in an enclosing block, a previously defined "
                + "range variable, or an implicitly declared variable in a query expression.",
                parameter);
            return true;
        }

        /// <summary>
        /// Task #174 — the later-declaration half of BC30616 (N7, N12): <paramref name="declared"/>,
        /// a local just defined, is hidden by every earlier lambda <c>Dim</c> of the same name
        /// whose lambda it ENCLOSES. VB's block scope is the whole block, so the order of the two
        /// declarations does not matter; a local of a sibling block encloses nothing and is not
        /// reported. Task #217: the same for every earlier lambda PARAMETER (BC36641).
        /// </summary>
        private void ReportLambdaLocalsHiddenBy(Symbol declared)
        {
            var scope = declared?.DeclaringScope;
            if (scope == null || !IsProcedureLocalScope(scope)) return;

            if (_lambdaLocals.TryGetValue(declared.Name, out var locals))
                foreach (var (local, lambda) in locals)
                    if (IsStrictAncestor(scope, lambda))
                        ReportLambdaLocalHiding(local, declared);

            if (_lambdaParameters.TryGetValue(declared.Name, out var parameters))
                foreach (var (parameter, lambda) in parameters)
                    if (IsStrictAncestor(scope, lambda))
                        ReportLambdaParameterHiding(parameter, declared);
        }

        /// <summary>
        /// VB's code for a lambda <c>Dim</c> that hides <paramref name="hidden"/>: a local of an
        /// enclosing block, of the creator or of an enclosing lambda (a <c>For</c>, <c>For Each</c>,
        /// <c>Catch</c> or <c>Using</c> variable and a local <c>Const</c> included), is BC30616; a
        /// parameter of the enclosing procedure BC30734; a parameter of an enclosing lambda
        /// BC36667. False for anything else (a type parameter is VB's BC32089, not reported here).
        /// </summary>
        private bool ReportLambdaLocalHiding(VariableDeclarationNode local, Symbol hidden)
        {
            switch (hidden.Kind)
            {
                case SymbolKind.Variable:
                case SymbolKind.Constant:
                    LambdaBoundaryError(
                        "BC30616", $"Variable '{local.Name}' hides a variable in an enclosing block.", local);
                    return true;
                case SymbolKind.Parameter when _lambdaParameterSymbols.Contains(hidden):
                    LambdaBoundaryError(
                        "BC36667",
                        $"Variable '{local.Name}' is already declared as a parameter of this or an enclosing lambda expression.",
                        local);
                    return true;
                case SymbolKind.Parameter:
                    LambdaBoundaryError(
                        "BC30734", $"'{local.Name}' is already declared as a parameter of this method.", local);
                    return true;
                default:
                    return false;
            }
        }

        private void LambdaBoundaryError(string code, string message, ASTNode at)
        {
            if (_lambdaDiagnosticSites.Add(at)) VbCodedError(code, message, at);
        }

        /// <summary>The function scope of the innermost lambda being analyzed, or null outside one.</summary>
        private Scope InnermostLambdaScope()
        {
            for (var scope = _currentScope; scope != null; scope = scope.Parent)
                if (_lambdaScopes.Contains(scope)) return scope;
            return null;
        }

        /// <summary>Whether <paramref name="ancestor"/> encloses <paramref name="scope"/> and is not it.</summary>
        private static bool IsStrictAncestor(Scope ancestor, Scope scope)
        {
            if (ancestor == null) return false;
            for (var s = scope?.Parent; s != null; s = s.Parent)
                if (ReferenceEquals(s, ancestor)) return true;
            return false;
        }

        /// <summary>
        /// A scope that holds a procedure's or a lambda's locals and parameters — everything
        /// between a lambda and the class, module or file around its procedure.
        /// </summary>
        private static bool IsProcedureLocalScope(Scope scope) =>
            scope.Kind is ScopeKind.Function or ScopeKind.Subroutine or ScopeKind.Block or ScopeKind.Loop;

        public void Visit(AssignmentStatementNode node)
        {
            VisitWriteTarget(node.Target, alsoRead: node.Operator != "=");

            // P2a-2 Task 7b: a WRITE to a .NET member that has no usable setter. Checked here,
            // before every early return below, because this is the one place that knows both
            // "the target is a resolved .NET member" (the annotation ProbeNetMemberAccess just
            // recorded during Accept) and "this is an assignment".
            RefuseWriteToUnsettableNetMember(node.Target, node.Line, node.Column);

            var targetType = GetNodeType(node.Target);

            // Let lambdas infer their parameter types from the assignment target, and a lambda
            // or AddressOf convert to a user Delegate (#187)
            if (IsDelegateTargetedExpression(node.Value))
                _lambdaTargetType = targetType;

            node.Value.Accept(this);

            // Spec 6.1: plain and compound assignment to a Decimal target are
            // Decimal contexts — a numeric literal value converts from its
            // source text and retypes ('d = 1.5', 'd += 0.5').
            TryRetypeLiteralToDecimal(node.Value, targetType);
            TargetTypeEmptyArrayLiteral(node.Value, targetType);
            var valueType = GetNodeType(node.Value);

            if (targetType == null || valueType == null)
                return;

            // BC30439 at every STORE the assignment statement covers — a plain variable, an array
            // element and a field all arrive here, and all three were CS0221 or CS0031 on C#, 300
            // on JavaScript and 44 on C++. Placed after the null guard above, so an unresolved
            // target reports its own error rather than acquiring a second one.
            //
            // ⚠ Compound assignment is NOT range-checked: `b += 200` is not a constant
            // expression, since its value depends on b.
            if (node.Operator == "=")
            {
                CheckConstantFitsNumericTarget(
                    node.Value, targetType, "the assigned value", node.Line, node.Column);
            }

            // Check if target is assignable
            if (node.Target is IdentifierExpressionNode idExpr)
            {
                // The inherited half needs the same walk the read side got, or an inherited
                // Const is silently writable by bare name.
                var symbol = _currentScope.Resolve(idExpr.Name) ?? ResolveClassMember(idExpr.Name);
                if (symbol != null && symbol.IsConstant)
                {
                    Error($"Cannot assign to constant '{idExpr.Name}'", node.Line, node.Column);
                }
            }

            // Check type compatibility
            if (node.Operator == "=")
            {
                // Allow assignment when either type is a type parameter (generics)
                if (targetType.Kind == TypeKind.TypeParameter || valueType.Kind == TypeKind.TypeParameter)
                {
                    // Type checking deferred to instantiation time
                }
                // A `::` FOREIGN member has no knowable type, so an assignment to it has nothing
                // to check; a foreign VALUE likewise converts to whatever it is stored in. This
                // used to refuse `::document.title = "hi"` ("Cannot assign value of type 'String'
                // to '::document::title'"), which made `::` call-only — plan 2 Task 7.
                else if (targetType.Kind == TypeKind.Foreign || valueType.Kind == TypeKind.Foreign)
                {
                    // Opaque on both sides; the backend renders the member verbatim.
                }
                // `x = Nothing` (#173) — a variable, a field, a property set and an element alike.
                else if (JudgeNothingConversion(node.Value, targetType))
                {
                    // admitted: a null reference, or a value type's default (#186)
                }
                else if (!targetType.IsAssignableFrom(valueType))
                {
                    var errorMsg = $"Cannot assign value of type '{valueType.Name}' to '{targetType.Name}'";
                    var hint = GetTypeConversionHint(valueType, targetType);
                    if (hint != null)
                        errorMsg += $". {hint}";
                    Error(errorMsg, node.Line, node.Column);
                }
            }
            else if (node.Operator == "&=" &&
                     targetType.Kind != TypeKind.TypeParameter && targetType.Kind != TypeKind.Foreign)
            {
                // `a &= b` is `a = a & b`: the target supplies the string operand `&` needs, and
                // the String result is stored back — so the TARGET must be a String, whatever b
                // is. The numeric check below would refuse `s &= "b"` and pass `x &= 1`.
                if (!string.Equals(targetType.Name, "String", StringComparison.OrdinalIgnoreCase))
                    Error($"Operator '&=' requires a String target: the result of '&' is a String and cannot be stored in '{targetType.Name}'",
                          node.Line, node.Column);
            }
            else if ((node.Operator == "<<=" || node.Operator == ">>=") &&
                     targetType.Kind != TypeKind.TypeParameter && valueType.Kind != TypeKind.TypeParameter &&
                     !(targetType.IsIntegral() && valueType.IsIntegral()))
            {
                Error($"Operator '{node.Operator}' requires integral operands, not '{targetType.Name}' and '{valueType.Name}'",
                      node.Line, node.Column);
            }
            else // Compound assignment
            {
                // P1 surface gate (spec 6.1): when a non-numeric P1 type is
                // involved, 'x op= y' is legal iff 'x op y' has a table row
                // AND the row's result type equals the target's type
                // (dt += ts and ts -= ts2 work; dt += dt has no row and
                // d1 -= d2 yields TimeSpan, not DateTime — both error).
                // Decimal compound assignment stays on the numeric path below.
                if ((NativeBclSurface.IsNonNumericSurfaceType(targetType.Name) ||
                     NativeBclSurface.IsNonNumericSurfaceType(valueType.Name)) &&
                    targetType.Kind != TypeKind.TypeParameter && valueType.Kind != TypeKind.TypeParameter)
                {
                    var baseOp = node.Operator.EndsWith("=")
                        ? node.Operator.Substring(0, node.Operator.Length - 1)
                        : node.Operator;
                    if (!(NativeBclSurface.TryGetBinaryOperatorResult(targetType.Name, baseOp, valueType.Name,
                              out var compoundResult) &&
                          compoundResult.Equals(targetType.Name, StringComparison.OrdinalIgnoreCase)))
                    {
                        Error($"The operator '{node.Operator}' is not defined for operand types '{targetType.Name}' and '{valueType.Name}'",
                              node.Line, node.Column);
                    }
                }
                // Operators like +=, -= require numeric types (allow type parameters)
                else if (!targetType.IsNumeric() && !valueType.IsNumeric() &&
                    targetType.Kind != TypeKind.TypeParameter && valueType.Kind != TypeKind.TypeParameter)
                {
                    Error($"Operator '{node.Operator}' requires numeric operands", node.Line, node.Column);
                }
                else if (IsDecimalFloatingMix(targetType, valueType))
                {
                    // A non-literal Single/Double value mixing with a Decimal
                    // target - a literal was already retyped by the
                    // Decimal-context rule above (spec 6.1).
                    Error($"Operator '{node.Operator}' cannot mix Decimal and floating-point operands. Use CType(value, Decimal) for explicit conversion",
                          node.Line, node.Column);
                }
            }
        }

        public void Visit(ExpressionStatementNode node)
        {
            // #219 / #249: a name standing alone is an invocation, never a return variable — `F` in F
            // calls F, and `P` in P's Get is a property access (BC30545), as vbc reads them.
            VisitAsProcedureName(node.Expression);

            // ⛔ A literal or an operator expression on a line of its own does nothing: VB
            // refuses it ("Expression is not a statement"). MEASURED on master dc949a24:
            // `42` alone, or `a + b`, reported "Compilation successful!" on every backend and
            // the value was silently discarded — usually a typo for an assignment or a call.
            // A bare name or member access is NOT refused: in VB `Foo` / `obj.Method` is a call
            // to a parameterless Sub. `x++` / `x--` are statements with an effect.
            if (IsValueOnlyExpression(node.Expression))
                Error("Expression is not a statement: its value would be discarded. " +
                      "Assign it, pass it to a call, or remove it.", node.Line, node.Column);
            else if (NonInvocationStatement(node) is { } refusal)
                VbCodedError(refusal.Code, refusal.Message, node.Expression);   // #267
        }

        /// <summary>
        /// An expression that can never have an effect as a statement: a literal (plain or
        /// interpolated), a tuple literal, or an operator applied to operands.
        /// </summary>
        private static bool IsValueOnlyExpression(ExpressionNode expression) => expression switch
        {
            LiteralExpressionNode => true,
            InterpolatedStringNode => true,
            TupleLiteralNode => true,
            BinaryExpressionNode => true,
            UnaryExpressionNode unary => unary.Operator is not ("++" or "--"),
            _ => false,
        };

        private const string DiscardedValueHint =
            " Only a call can stand alone as a statement: assign the value, or pass it to a call.";

        /// <summary>
        /// ⭐ #267 — VB accepts an expression as a statement only when it is an INVOCATION, and
        /// refuses the rest with three numbers, each matched here (vbc, measured):
        /// <list type="bullet">
        /// <item>BC30035 "Syntax error." — a statement that begins with <c>New</c> or <c>(</c>,
        /// whatever follows: <c>New C()</c>, <c>New C(F())</c>, <c>New C().M()</c>, <c>(F())</c>.</item>
        /// <item>BC30545 "Property access must assign to the property or use its value." — a property
        /// read: <c>b.P</c>, <c>Me.P</c>, <c>MyBase.P</c>, a bare <c>P</c>, <c>b.P()</c>,
        /// <c>l.Item(0)</c>; BC30057 when arguments go to a property that takes none
        /// (<c>b.Items(0)</c>). A WriteOnly property is left to BC30524, which vbc reports alone.</item>
        /// <item>BC30454 "Expression is not a method." — any other value: a field, local, parameter
        /// or constant (<c>b.K</c>, <c>Make().K</c>, <c>x</c>), an array element or indexer
        /// (<c>a(5)</c>, <c>l(F())</c>, <c>d("k")</c>), a cast (<c>CType</c>, <c>DirectCast</c>,
        /// <c>TryCast</c>, <c>CInt(x)</c>).</item>
        /// </list>
        /// <para>⛔ Before, only literals and operator expressions were refused, and the backends
        /// disagreed about the rest: C# DROPPED the statement, any call inside it included
        /// (<c>New Box(Tag())</c> never called <c>Tag</c>), JavaScript dropped more of them, C++ and
        /// MSIL ran them.</para>
        /// <para>Decided by what the expression was ANALYZED as — its node kind and the symbol it
        /// bound — never by its spelling. ⚠ Permissive wherever the analyzer does not know: a .NET
        /// member binds no symbol here (<c>sb.Clear</c> and <c>l.Clear</c> are calls in VB; the
        /// property <c>l.Count</c>, which vbc refuses, stays accepted), and an unresolved name binds
        /// none. ⚠ VB INVOKES a delegate-typed variable, parameter or field named alone (<c>f</c>,
        /// <c>b.Cb</c>, <c>Make().Cb</c> run the delegate; measured), so that one shape is never
        /// refused — and ONLY that shape: a delegate-typed property is still BC30545 and a delegate
        /// element (<c>fs(0)</c>, <c>dd("k")</c>) still BC30454, as vbc reports them.</para>
        /// </summary>
        private (string Code, string Message)? NonInvocationStatement(ExpressionStatementNode statement)
        {
            var expression = statement.Expression;
            if (statement.BeginsWithParenthesis || LeftmostOperand(expression) is NewExpressionNode)
                return ("BC30035", "Syntax error. A statement cannot begin with 'New' or '(':" +
                                   " assign the value to a variable, or call a method on one.");

            const string notAMethod = "Expression is not a method." + DiscardedValueHint;
            const string propertyAccess = "Property access must assign to the property or use its value.";
            switch (expression)
            {
                case CastExpressionNode { IsTypeOfTest: false }:
                    return ("BC30454", notAMethod);

                case ArrayAccessExpressionNode:
                    return ("BC30454", notAMethod);

                case IdentifierExpressionNode or MemberAccessExpressionNode:
                {
                    var symbol = GetNodeSymbol(expression);
                    if (symbol == null) return null;
                    // A property is read, never invoked — a delegate-typed one too (vbc: `b.CbP` is BC30545).
                    if (symbol.Kind == SymbolKind.Property)
                        return symbol.IsWriteOnly ? null : ("BC30545", propertyAccess);
                    if (!IsValueSymbol(symbol)) return null;
                    // The ONE shape VB invokes: a delegate-typed variable, parameter or field named alone.
                    return MayBeDelegateValue(GetNodeType(expression)) ? null : ("BC30454", notAMethod);
                }

                case CallExpressionNode call:
                {
                    var callee = call.Callee is IdentifierExpressionNode or MemberAccessExpressionNode
                        ? GetNodeSymbol(call.Callee)
                        : null;
                    if (callee != null && _conversionOperators.Contains(callee))
                        return ("BC30454", notAMethod);
                    if (_delegateMemberInvocations.Contains(call))
                        return null;
                    if (callee?.Kind == SymbolKind.Property)
                    {
                        if (callee.IsWriteOnly) return null;
                        return call.Arguments.Count > (callee.Parameters?.Count ?? 0)
                            ? ("BC30057", $"Too many arguments to '{callee.Name}'.")
                            : ("BC30545", propertyAccess);
                    }
                    // An element is read, never invoked — a delegate element too (vbc: `fs(0)`,
                    // `fl(0)`, `dd("k")` are BC30454; `fl.Item(0)` is BC30545).
                    if (_elementReadCalls.TryGetValue(call, out var viaItemProperty))
                        return viaItemProperty ? ("BC30545", propertyAccess) : ("BC30454", notAMethod);
                    return callee != null && IsValueSymbol(callee) && !MayBeDelegateValue(GetNodeType(call.Callee))
                        ? ("BC30454", notAMethod)
                        : null;
                }

                default:
                    return null;
            }
        }

        /// <summary>#267: a symbol that names a stored VALUE — a field, local, parameter or constant.</summary>
        private static bool IsValueSymbol(Symbol symbol) =>
            symbol.Kind is SymbolKind.Variable or SymbolKind.Parameter or SymbolKind.Constant;

        /// <summary>
        /// #267: the operand an expression's receiver chain starts from — <c>New C()</c> for
        /// <c>New C().M()(0)</c> — which is where the statement begins.
        /// </summary>
        private static ExpressionNode LeftmostOperand(ExpressionNode expression)
        {
            while (true)
            {
                switch (expression)
                {
                    case CallExpressionNode call when call.Callee != null: expression = call.Callee; break;
                    case MemberAccessExpressionNode access when access.Object != null: expression = access.Object; break;
                    case ArrayAccessExpressionNode element when element.Array != null: expression = element.Array; break;
                    default: return expression;
                }
            }
        }

        /// <summary>
        /// #267: whether a value of <paramref name="type"/> may be a DELEGATE — which VB invokes when a
        /// VARIABLE, parameter or field of that type stands alone as a statement (<c>f</c>, <c>b.Cb</c>;
        /// measured; never a property or an element), so such a statement is never refused. True for a
        /// delegate and for whatever this analyzer cannot rule out: no type,
        /// a foreign type, and a .NET class (one <see cref="IsNetDelegateType"/> cannot resolve may
        /// still be a delegate). Object, a BasicLang type, a primitive, an array, an Enum or Structure
        /// and the collections BasicLang models are not.
        /// </summary>
        private bool MayBeDelegateValue(TypeInfo type) =>
            type == null
            || type.Kind is TypeKind.Foreign or TypeKind.Delegate
            || IsDelegateForIdentity(type)
            || (type.Kind == TypeKind.Class
                && !ReferenceEquals(type, _typeManager.ObjectType)
                && !IsUserDefinedTypeName(type.Name)
                && !IsIndexableGenericType(type));

        /// <summary>
        /// #267: VB's conversion operators among the intrinsics <see cref="RegisterStdLibFunctions"/>
        /// just registered — named once, here where they are defined; every use is judged by the
        /// SYMBOL, so a user's own <c>Function CInt</c> shadows these and is a call. <c>Asc</c>,
        /// <c>Chr</c>, <c>Str</c> and <c>Val</c> are library functions in VB and stay calls. ⚠ VB's
        /// <c>CDec</c>, <c>CChar</c>, <c>CObj</c> and <c>CDate</c> are conversion operators too (vbc:
        /// BC30454 alone), but nothing registers them as intrinsics, so they bind no symbol and stay
        /// accepted until they are registered.
        /// </summary>
        private void RecordConversionOperators()
        {
            _conversionOperators.Clear();
            foreach (var name in new[] { "CBool", "CByte", "CDbl", "CInt", "CLng", "CSByte", "CShort", "CSng",
                                         "CStr", "CUInt", "CULng", "CUShort" })
            {
                if (GlobalScope.Resolve(name) is { } conversion) _conversionOperators.Add(conversion);
            }
        }

        // ====================================================================
        // Expressions
        // ====================================================================

        /// <summary>
        /// #190: whether a non-String operand of <c>&amp;</c> converts to String the VB way — a
        /// scalar number, Boolean, Char or Object (the Nothing literal is Object-typed). The front
        /// end's half of the rule <c>IRBuilder.ConcatOperandAsString</c> lowers through <c>CStr</c>,
        /// and the one test both read, so the two cannot disagree about which pairs are converted.
        /// </summary>
        internal static bool ConvertsToStringForConcat(TypeInfo type) =>
            type != null && type.Kind != TypeKind.Array && type.ArrayRank == 0 && !type.IsPointer &&
            (type.IsNumeric() || type.Name is "Boolean" or "Char" or "Object");

        /// <summary>
        /// Canonical casing for BasicLang's WORD operators.
        ///
        /// <para>BasicLang is case-insensitive — the lexer's keyword table is
        /// OrdinalIgnoreCase — but the AST stores the RAW SOURCE LEXEME, and the operator
        /// switches below match string literals exactly. So <c>If a and b Then</c> fell
        /// through to "Unknown binary operator 'and'" on every backend while <c>And</c>
        /// worked. Symbol operators are returned untouched; an unrecognised word is returned
        /// untouched too, so the resulting diagnostic still quotes what the user actually
        /// wrote.</para>
        /// </summary>
        private static string NormalizeOperator(string op)
        {
            if (string.IsNullOrEmpty(op) || !char.IsLetter(op[0])) return op;

            return op.ToLowerInvariant() switch
            {
                "and" => "And",
                "andalso" => "AndAlso",
                "or" => "Or",
                "orelse" => "OrElse",
                "not" => "Not",
                "mod" => "Mod",
                "xor" => "Xor",
                "shl" => "Shl",
                "shr" => "Shr",
                "isequal" => "IsEqual",
                "notequal" => "NotEqual",
                "addressof" => "AddressOf",
                "is" => "Is",
                "isnot" => "IsNot",
                _ => op
            };
        }

        public void Visit(BinaryExpressionNode node)
        {
            // `Is` / `IsNot` are typed by their own rule (ADR-0011), before either operand is
            // visited: a `Not`-shaped left operand must be judged as a whole, not first reported
            // as "Logical NOT requires Boolean operand" (D1 (3)).
            if (NormalizeOperator(node.Operator) is "Is" or "IsNot")
            {
                VisitIdentityComparison(node);
                return;
            }

            node.Left.Accept(this);
            node.Right.Accept(this);

            var leftType = GetNodeType(node.Left);
            var rightType = GetNodeType(node.Right);

            if (leftType == null || rightType == null)
            {
                SetNodeType(node, _typeManager.ObjectType);
                return;
            }

            // A class operand's own `Operator` answers first (#198) — before any built-in rule,
            // which would compare references (`=`) or refuse non-numeric operands (`+`).
            if (TryBindUserOperator(node, leftType, rightType))
                return;

            // Spec 6.1: operand position is a Decimal context when the OTHER
            // operand is Decimal — 'd * 1.08' converts the literal from its
            // source text; 'd * x' (non-literal Double) stays the CType-hinted
            // error below. Two literals never trigger this (neither is Decimal).
            // #190: `&` is never a Decimal context — each operand is converted to String on its
            // own, so `m & 1.50` is "…1.5" in VB, never the retyped Decimal's "…1.50".
            var isConcat = NormalizeOperator(node.Operator) == "&";
            if (!isConcat && leftType.Name == "Decimal" && TryRetypeLiteralToDecimal(node.Right, leftType))
                rightType = GetNodeType(node.Right);
            else if (!isConcat && rightType.Name == "Decimal" && TryRetypeLiteralToDecimal(node.Left, rightType))
                leftType = GetNodeType(node.Left);

            TypeInfo resultType;

            switch (NormalizeOperator(node.Operator))
            {
                case "+":
                case "-":
                case "*":
                case "/":
                case "%":
                case "Mod":
                    // P1 surface operator rows (spec 6.1) come BEFORE the
                    // numeric gate: DateTime/TimeSpan cross-type arithmetic is
                    // legal per the table even though neither operand
                    // IsNumeric() (dt - dt -> TimeSpan, dt ± ts -> DateTime,
                    // ts ± ts -> TimeSpan). Decimal-Decimal rows also hit here;
                    // Decimal-integral widening stays on the GetCommonType path.
                    if (NativeBclSurface.TryGetBinaryOperatorResult(leftType.Name, node.Operator, rightType.Name,
                            out var surfaceArithResult))
                    {
                        resultType = ResolveNetTypeName(surfaceArithResult);
                    }
                    else if (NativeBclSurface.IsNonNumericSurfaceType(leftType.Name) ||
                             NativeBclSurface.IsNonNumericSurfaceType(rightType.Name))
                    {
                        // A P1 operand pair with no table row (dt + dt,
                        // ts * ts, dt + Integer): a clean targeted error
                        // instead of the misleading numeric-operands message.
                        Error($"The operator '{node.Operator}' is not defined for operand types '{leftType.Name}' and '{rightType.Name}'",
                              node.Line, node.Column);
                        // Type the node as the surface-typed side so downstream
                        // checks don't cascade a second, misleading error.
                        resultType = NativeBclSurface.IsNonNumericSurfaceType(leftType.Name) ? leftType : rightType;
                    }
                    else if (!leftType.IsNumeric() || !rightType.IsNumeric())
                    {
                        Error($"Arithmetic operator '{node.Operator}' requires numeric operands",
                              node.Line, node.Column);
                        resultType = _typeManager.IntegerType;
                    }
                    else
                    {
                        resultType = _typeManager.GetCommonType(leftType, rightType);
                        if (resultType == null)
                        {
                            // GetCommonType's null sentinel: Decimal mixed with
                            // Single/Double has no implicit conversion in either
                            // direction (spec 6.1) — require an explicit CType.
                            Error($"Arithmetic operator '{node.Operator}' cannot mix Decimal and floating-point operands. Use CType(value, Decimal) for explicit conversion",
                                  node.Line, node.Column);
                            // Type the node as the Decimal side so downstream
                            // checks don't cascade a second, misleading error.
                            resultType = leftType.Name == "Decimal" ? leftType : rightType;
                        }

                        // VB.NET: `/` is FLOATING-POINT division ALWAYS. 7 / 2 is 3.5, typed
                        // Double; `\` is the integer operator. Sharing this arm's
                        // GetCommonType typed Integer / Integer as Integer, and BOTH backends
                        // then inherited C-family truncation — neither backend was at fault.
                        //
                        // Decimal and Single keep their own width: Decimal has no implicit
                        // conversion to Double in either direction (promoting it would lose
                        // precision), and promoting Single would change the result type.
                        if (NormalizeOperator(node.Operator) == "/"
                            && resultType != null
                            && !resultType.Name.Equals("Decimal", StringComparison.OrdinalIgnoreCase)
                            && !resultType.Name.Equals("Single", StringComparison.OrdinalIgnoreCase))
                        {
                            resultType = _typeManager.DoubleType;
                        }
                    }
                    break;

                case "\\":
                    // Integer division. VB.NET types the result by the WIDENED operand type
                    // — Long \ Integer is Long, Byte \ Byte is Byte — not by a fixed Integer.
                    //
                    // Hardcoding Integer here was wrong in both directions. Downward it
                    // truncated: the C++ backend hoists the quotient into a temp of THIS
                    // type, so `Long \ Long` produced `int32_t t0 = a / b` under an int64_t
                    // return, and 9000000000 \ 2 yields 205032704 — well-defined modulo 2^32,
                    // a plain assignment rather than brace-init, so no narrowing diagnostic
                    // fires anywhere. Upward it leaked as a spurious user-visible error:
                    // returning `a \ b` from a Byte function was rejected as a narrowing
                    // conversion from the phantom Integer.
                    if (!leftType.IsNumeric() || !rightType.IsNumeric())
                    {
                        Error($"Integer division requires numeric operands", node.Line, node.Column);
                        resultType = _typeManager.IntegerType;
                    }
                    else if (!leftType.IsIntegral() || !rightType.IsIntegral())
                    {
                        // A floating operand is NOT an error: VB.NET rounds it to Long and
                        // then divides. Rejecting it used to be harmless because `/` yielded
                        // an integral type, so `(a / b) \ c` type-checked. Now that `/` is
                        // correctly Double, keeping the old rejection would turn that
                        // expression — which compiles today — into a hard error. This
                        // relaxation is REQUIRED BY the `/` change, not optional cleanup.
                        //
                        // This arm only TYPES the result; the rounding itself is inserted
                        // once, in IRBuilder.ConvertIntegerDivisionOperand (ADR-0005 D1), so
                        // no backend ever sees a floating operand of `\`.
                        resultType = _typeManager.LongType;
                    }
                    else
                    {
                        resultType = _typeManager.GetCommonType(leftType, rightType)
                                     ?? _typeManager.IntegerType;
                    }
                    break;

                case "&":
                    // String concatenation. #190: VB's rule — `&` converts EACH operand to String
                    // (as CStr does) and is String whatever its operands, so `1 & 2` is "12" and
                    // `True & 1` is "True1". IRBuilder.ConcatOperandAsString makes the conversion
                    // explicit when neither side is a String; with one String side every backend
                    // already stringifies the other.
                    //
                    // ⛔ Only operands CStr converts the VB way are admitted with no String side: a
                    // number, Boolean, Char or Object (the Nothing literal included). A class or
                    // structure stays refused as vbc refuses it (BC30452); a foreign `::` value
                    // stays refused because foreign & foreign would reach the C++ emitter's
                    // unwrappable fall-through (CppForeignConcatTests). An enum, array, type
                    // parameter or DateTime stays refused too although vbc admits some of them —
                    // the refusal predates #190, and CStr has no VB spelling for them on every
                    // backend (C#'s Convert.ToString of an enum is the member NAME, VB's the number).
                    if (leftType.Name == "String" || rightType.Name == "String" ||
                        (ConvertsToStringForConcat(leftType) && ConvertsToStringForConcat(rightType)))
                    {
                        resultType = _typeManager.StringType;
                    }
                    else
                    {
                        Error($"Operator '&' is not defined for '{leftType.Name}' and '{rightType.Name}': it needs at least one string operand, or operands that convert to String (a number, Boolean, Char or Object)",
                              node.Line, node.Column);
                        resultType = _typeManager.StringType;
                    }
                    break;

                case "<":
                case "<=":
                case ">":
                case ">=":
                    // P1 surface ordering rows (spec 6.1): same-type ordering
                    // on DateTime/TimeSpan/Decimal/DateTimeOffset -> Boolean.
                    // (DateTimeOffset ordering compares the UTC instant at
                    // runtime; the front end just types Boolean.)
                    if (NativeBclSurface.TryGetBinaryOperatorResult(leftType.Name, node.Operator, rightType.Name, out _))
                    {
                        // Legal per the table — Boolean below.
                    }
                    else if ((NativeBclSurface.IsNonNumericSurfaceType(leftType.Name) ||
                              NativeBclSurface.IsNonNumericSurfaceType(rightType.Name)) &&
                             leftType.Kind != TypeKind.TypeParameter && rightType.Kind != TypeKind.TypeParameter)
                    {
                        // No row: ordering on Guid/StringBuilder, or a mixed
                        // pair (dt < ts, dt < 5) — a clean targeted error.
                        Error($"The comparison operator '{node.Operator}' is not defined for operand types '{leftType.Name}' and '{rightType.Name}'",
                              node.Line, node.Column);
                    }
                    // Comparison operators - allow type parameters (generics)
                    else if (!leftType.IsNumeric() && !rightType.IsNumeric() &&
                        leftType.Kind != TypeKind.TypeParameter && rightType.Kind != TypeKind.TypeParameter)
                    {
                        Error($"Comparison operator '{node.Operator}' requires numeric operands",
                              node.Line, node.Column);
                    }
                    else if (IsDecimalFloatingMix(leftType, rightType))
                    {
                        // Same rule as arithmetic (spec 6.1): no implicit
                        // Decimal <-> Single/Double conversion for ordering either.
                        Error($"Comparison operator '{node.Operator}' cannot mix Decimal and floating-point operands. Use CType(value, Decimal) for explicit conversion",
                              node.Line, node.Column);
                    }
                    resultType = _typeManager.BooleanType;
                    break;

                case "=":
                case "<>":
                case "!=":
                case "==":
                case "IsEqual":
                    // Equality operators. P1 surface equality rows (spec 6.1)
                    // first: same-type equality on the five value types plus
                    // Guid/StringBuilder ('=' '<>' only; reference equality
                    // for StringBuilder) -> Boolean.
                    if (NativeBclSurface.TryGetBinaryOperatorResult(leftType.Name, node.Operator, rightType.Name, out _))
                    {
                        // Legal per the table — Boolean below.
                    }
                    else if (IsDecimalFloatingMix(leftType, rightType))
                    {
                        // Carried Task-3 item: Decimal vs Single/Double
                        // EQUALITY is the same hard mixing error as ordering
                        // and arithmetic (C# hard-errors on decimal == double),
                        // not the generic incompatible-comparison warning.
                        Error($"Equality operator '{node.Operator}' cannot mix Decimal and floating-point operands. Use CType(value, Decimal) for explicit conversion",
                              node.Line, node.Column);
                    }
                    else if (NativeBclSurface.IsSurfaceType(leftType.Name) &&
                             NativeBclSurface.IsSurfaceType(rightType.Name) &&
                             leftType.Kind != TypeKind.TypeParameter && rightType.Kind != TypeKind.TypeParameter)
                    {
                        // A MIXED P1 pair (DateTime = TimeSpan): a clean error,
                        // not a warning — no table row exists and neither
                        // backend can compare them. Surface-vs-other pairs
                        // (DateTime = Nothing, Decimal = Integer) keep the
                        // pre-existing permissive/warning behavior below.
                        Error($"The equality operator '{node.Operator}' is not defined for operand types '{leftType.Name}' and '{rightType.Name}'",
                              node.Line, node.Column);
                    }
                    else if (!_typeManager.AreCompatible(leftType, rightType) &&
                        !_typeManager.AreCompatible(rightType, leftType))
                    {
                        Warning($"Comparing incompatible types '{leftType}' and '{rightType}'",
                               node.Line, node.Column);
                    }
                    resultType = _typeManager.BooleanType;
                    break;

                case "And":
                case "&&":
                case "Or":
                case "||":
                case "AndAlso":
                case "OrElse":
                    // Logical operators.
                    //
                    // ⚠ BOOLEAN-ONLY, which is narrower than real VB: there, And/Or are also
                    // BITWISE over integral operands. BasicLang has never supported that half
                    // — `&` is string concatenation and BinaryOpKind.BitwiseAnd/BitwiseOr have
                    // no producer anywhere in the compiler — so `flags And &H0F` is a type
                    // error here. Admitting it would be a language change, not a codegen fix.
                    // This gate is what lets every backend lower And unconditionally as a
                    // LOGICAL operator without inspecting operand types.
                    if (!leftType.Equals(_typeManager.BooleanType) ||
                        !rightType.Equals(_typeManager.BooleanType))
                    {
                        Error($"Logical operator '{node.Operator}' requires Boolean operands",
                              node.Line, node.Column);
                    }
                    resultType = _typeManager.BooleanType;
                    break;

                default:
                    Error($"Unknown binary operator '{node.Operator}'", node.Line, node.Column);
                    resultType = _typeManager.ObjectType;
                    break;
            }

            SetNodeType(node, resultType);
        }

        /// <summary>
        /// <c>a Is b</c> / <c>a IsNot b</c> — REFERENCE IDENTITY (task #185, ADR-0011). Always
        /// typed Boolean, refused or not, so a refusal never cascades into a second error.
        ///
        /// <para>The operand rule (D2, D4), in order — each refusal names its fix:</para>
        /// <list type="number">
        /// <item>a <c>Not</c>-shaped LEFT operand, <c>(Not x) Is Nothing</c>. Since #195 the parser
        /// gives <c>Not</c> VB's precedence, so <c>Not x Is Nothing</c> is
        /// <c>Not (x Is Nothing)</c>; only an explicitly parenthesised <c>(Not x) Is …</c> (the AST
        /// keeps no paren node) reaches here. Refused as a whole, naming
        /// <c>x IsNot Nothing</c> (D1 (3)) — it can never be right: <c>Not</c> yields a Boolean,
        /// a value type;</item>
        /// <item>each operand is the <c>Nothing</c> literal or a type <c>Nothing</c> is a null
        /// reference of. ⛔ The predicate IS <see cref="TypeInfo.NothingIsDefaultValue"/> — the ONE
        /// list of value types, never a second one (D2 (1)). A value type is refused
        /// BC30020-style: since #186 <c>Nothing</c> converts to it, but as its default value, which
        /// has no identity to test;</item>
        /// <item>against the <c>Nothing</c> literal, every admitted type is legal — a String, a
        /// delegate, a nullable included (D4 (2));</item>
        /// <item>two non-<c>Nothing</c> operands: a nullable is admitted only against
        /// <c>Nothing</c> (VB BC32127); a String or a delegate is refused on EVERY backend — String
        /// identity depends on interning on .NET and is a value comparison on JavaScript and C++,
        /// and a C++ <c>std::function</c> has no identity at all (D4); and the two types must be
        /// RELATED — one converts to the other, or one is <c>Object</c> — or the result would
        /// always be False (and unrelated <c>shared_ptr</c>s do not compile on C++).</item>
        /// </list>
        /// </summary>
        private void VisitIdentityComparison(BinaryExpressionNode node)
        {
            var op = NormalizeOperator(node.Operator);

            if (node.Left is UnaryExpressionNode unary && !unary.IsPostfix
                && NormalizeOperator(unary.Operator) is "Not" or "!")
            {
                unary.Operand.Accept(this);
                node.Right.Accept(this);
                SetNodeType(unary, _typeManager.BooleanType);
                SetNodeType(node, _typeManager.BooleanType);

                var subject = DescribeIdentityOperand(unary.Operand);
                var other = DescribeIdentityOperand(node.Right);
                var negation = op == "Is" ? "IsNot" : "Is";
                Error($"'(Not {subject}) {op} {other}' applies '{op}' to a Boolean, which is a value and " +
                      $"never Nothing. Write '{subject} {negation} {other}' " +
                      $"(or 'Not {subject} {op} {other}')", node.Line, node.Column);
                return;
            }

            node.Left.Accept(this);
            node.Right.Accept(this);
            SetNodeType(node, _typeManager.BooleanType);

            var leftType = GetNodeType(node.Left);
            var rightType = GetNodeType(node.Right);
            if (leftType == null || rightType == null)
            {
                return;   // an unresolved operand has already reported itself
            }

            var leftIsNothing = IsNothingLiteral(node.Left);
            var rightIsNothing = IsNothingLiteral(node.Right);

            // `Nothing Is Nothing` is legal; the optimizer folds it (D5).
            if (leftIsNothing && rightIsNothing)
            {
                return;
            }

            if ((!leftIsNothing && !CheckIdentityOperand(op, node.Left, leftType, node))
                || (!rightIsNothing && !CheckIdentityOperand(op, node.Right, rightType, node)))
            {
                return;
            }

            // A Nothing test: every type the operand check admitted is legal here.
            if (leftIsNothing || rightIsNothing)
            {
                return;
            }

            if (leftType.Kind == TypeKind.Nullable || rightType.Kind == TypeKind.Nullable)
            {
                var nullable = leftType.Kind == TypeKind.Nullable ? leftType : rightType;
                Error($"'{op}' compares a nullable ('{nullable.Name}') only with Nothing. " +
                      "Test '.HasValue' to ask whether it holds a value, or compare values with '='",
                      node.Line, node.Column);
                return;
            }

            if (IsStringForIdentity(leftType) || IsStringForIdentity(rightType))
            {
                Error($"'{op}' between String operands is refused: String identity is not portable " +
                      "(it depends on interning on .NET, and is a value comparison on JavaScript and " +
                      "C++). Compare values with '=', or test a String against Nothing " +
                      $"('s {op} Nothing')", node.Line, node.Column);
                return;
            }

            if (IsDelegateForIdentity(leftType) || IsDelegateForIdentity(rightType))
            {
                var delegateType = IsDelegateForIdentity(leftType) ? leftType : rightType;
                Error($"'{op}' between delegate operands ('{delegateType.Name}') is refused: delegate " +
                      "identity is not portable (a C++ delegate has none). Test a delegate against " +
                      $"Nothing instead ('f {op} Nothing')", node.Line, node.Column);
                return;
            }

            if (!AreRelatedForIdentity(leftType, rightType))
            {
                Error($"'{op}' compares '{leftType.Name}' and '{rightType.Name}', unrelated types: neither " +
                      $"converts to the other, so '{op}' could never be {(op == "Is" ? "True" : "False")}. " +
                      "Compare values with '=' if that is what you meant", node.Line, node.Column);
            }
        }

        /// <summary>
        /// One non-<c>Nothing</c> operand of <c>Is</c> / <c>IsNot</c>: legal exactly when
        /// <c>Nothing</c> is a null reference of its type — not a value type
        /// (<see cref="TypeInfo.NothingIsDefaultValue"/>, the one list), the one answer
        /// (ADR-0011 D2 (1)). Refused BC30020-style otherwise, naming <c>=</c> (D2 (3)).
        /// </summary>
        private bool CheckIdentityOperand(string op, ExpressionNode operand, TypeInfo type, ExpressionNode node)
        {
            if (!TypeInfo.NothingIsDefaultValue(type))
            {
                return true;
            }

            var what = type.Kind == TypeKind.TypeParameter
                ? $"'{type.Name}', a type parameter that may be a value type"
                : $"'{type.Name}', a value type";
            Error($"'{op}' requires operands of a reference or nullable type, but " +
                  $"'{DescribeIdentityOperand(operand)}' is {what}. Compare values with '=' instead",
                  node.Line, node.Column);
            return false;
        }

        /// <summary>A scalar String — the type whose identity D4 refuses as not portable.</summary>
        private static bool IsStringForIdentity(TypeInfo type) =>
            type.Kind != TypeKind.Array && type.ArrayRank == 0
            && (string.Equals(type.Name, "String", StringComparison.OrdinalIgnoreCase)
                || string.Equals(type.Name, "System.String", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// A delegate type (ADR-0011 D4):
        /// <list type="bullet">
        /// <item>a user <c>Delegate</c> or a typed <c>Action(Of …)</c> / <c>Func(Of …)</c>
        /// (<see cref="TypeKind.Delegate"/>);</item>
        /// <item>a bare <c>Action</c>, which the type table resolves as a CLASS named Action
        /// (<see cref="IsDelegateTypeName"/>);</item>
        /// <item>a .NET delegate — <c>EventHandler</c>, <c>Predicate(Of T)</c>, … — which the type
        /// table ALSO types as a class. It is asked of its CLR type through the analyzer's own .NET
        /// resolver (<see cref="IsNetDelegateType"/>), never a list of names.</item>
        /// </list>
        /// </summary>
        private bool IsDelegateForIdentity(TypeInfo type) =>
            type.Kind == TypeKind.Delegate
            || (type.Kind != TypeKind.Array && IsDelegateTypeName(type.Name))
            || IsNetDelegateType(type);

        /// <summary>
        /// Whether <paramref name="type"/> names a .NET type whose CLR type is a delegate — one that
        /// derives from <c>System.MulticastDelegate</c> (Roslyn's <c>TypeKind.Delegate</c>, carried as
        /// <see cref="NetTypeCategory.Delegate"/>), or is one of the two delegate roots
        /// <c>System.Delegate</c> / <c>System.MulticastDelegate</c> themselves.
        ///
        /// <para>Resolved exactly as every other .NET name in this analyzer is
        /// (<see cref="ResolveNetType"/>: the unit's <c>Using</c>s, the ambient namespaces, generic
        /// arity). ⚠ When there is no resolver — a WinForms/WPF project, the LSP, an analyzer
        /// constructed without <c>ConfigureNetResolution</c> — or the name does not resolve, the
        /// answer is FALSE: the type is admitted and the target compiler decides, the same
        /// admit-and-defer rule <see cref="AreRelatedForIdentity"/> applies to an unresolvable .NET
        /// type. A user type shadowing a .NET name is never asked.</para>
        /// </summary>
        private bool IsNetDelegateType(TypeInfo type)
        {
            if (type == null || type.Kind != TypeKind.Class || string.IsNullOrEmpty(type.Name)
                || IsUserDefinedTypeName(type.Name))
            {
                return false;
            }

            if (ResolveNetType(type.Name, type.GenericArguments?.Count ?? 0, out var fullName)
                    != NetTypeLookupOutcome.Resolved)
            {
                return false;
            }

            if (string.Equals(fullName, "System.Delegate", StringComparison.Ordinal)
                || string.Equals(fullName, "System.MulticastDelegate", StringComparison.Ordinal))
            {
                return true;
            }

            return NetResolver()?.ResolveType(fullName)?.Kind == NetTypeCategory.Delegate;
        }

        /// <summary>
        /// Whether two non-<c>Nothing</c> identity operands can denote the same object: one converts
        /// to the other (<see cref="TypeInfo.IsAssignableFrom"/>, the rule <c>Dim</c> and assignment
        /// use), or one is <c>Object</c>. An opaque <c>::</c> C++ type or an unresolvable .NET type
        /// is admitted: the target compiler decides, as it does for every other use of one.
        /// </summary>
        private bool AreRelatedForIdentity(TypeInfo left, TypeInfo right)
        {
            if (IsScalarObject(left) || IsScalarObject(right)) return true;
            if (left.Kind == TypeKind.Foreign || right.Kind == TypeKind.Foreign) return true;
            if (IsUnresolvableNetType(left) || IsUnresolvableNetType(right)) return true;
            return left.IsAssignableFrom(right) || right.IsAssignableFrom(left);
        }

        private static bool IsScalarObject(TypeInfo type) =>
            type.Kind != TypeKind.Array && type.ArrayRank == 0
            && string.Equals(type.Name, "Object", StringComparison.OrdinalIgnoreCase);

        /// <summary>A short source-like rendering of an identity operand, for diagnostics.</summary>
        private static string DescribeIdentityOperand(ExpressionNode operand) => operand switch
        {
            IdentifierExpressionNode identifier => identifier.Name,
            LiteralExpressionNode literal when literal.LiteralType == TokenType.Nothing => "Nothing",
            MemberAccessExpressionNode member when member.Object is IdentifierExpressionNode owner
                => $"{owner.Name}.{member.MemberName}",
            _ => "x"
        };

        /// <summary>
        /// ADR-0011 D2 (2): <c>Case Is Nothing</c> is an identity test, held to the SAME operand
        /// rule as <c>x Is Nothing</c> — the Select Case value must be a type <c>Nothing</c>
        /// is a null reference of (<see cref="TypeInfo.NothingIsDefaultValue"/>). On a value type it
        /// compiled to four different things (CS0037 on C#, a clang error on C++, never-matches on
        /// JavaScript, matches-zero on MSIL). <c>Case Nothing</c> (no <c>Is</c>) is VB's VALUE
        /// comparison with the type's default (#186, <c>IRBuilder.ConvertPatternToIR</c>) and is not
        /// judged here.
        /// </summary>
        private void CheckCaseIsNothingOperand(PatternNode pattern, TypeInfo selectType)
        {
            switch (pattern)
            {
                case NothingPatternNode { WrittenWithIs: true } nothing:
                    if (TypeInfo.NothingIsDefaultValue(selectType))
                    {
                        var what = selectType.Kind == TypeKind.TypeParameter
                            ? $"'{selectType.Name}', a type parameter that may be a value type"
                            : $"'{selectType.Name}', a value type";
                        Error($"'Case Is Nothing' requires a Select Case value of a reference or nullable " +
                              $"type, but it is {what}. Compare values instead ('Case …' / 'Case Is = …')",
                              nothing.Line, nothing.Column);
                    }
                    break;
                case OrPatternNode or:
                    foreach (var alternative in or.Alternatives)
                        CheckCaseIsNothingOperand(alternative, selectType);
                    break;
            }
        }

        /// <summary>
        /// The delegate type <c>AddressOf f</c> denotes — <c>Action(Of P…)</c> for a Sub,
        /// <c>Func(Of P…, R)</c> for a Function — built structurally, exactly as a lambda's type
        /// is (Visit(LambdaExpressionNode)), so the two unify at every consumer.
        ///
        /// <para>⛔ Not <c>Pointer To &lt;return type&gt;</c>. That discarded the parameter list
        /// entirely and LEAKED as a type NAME into every backend for the everyday
        /// <c>Dim f = AddressOf Greet</c>: <c>Pointer To Void f = Greet;</c> (CS1002) on C#,
        /// <c>'Pointer' was not declared</c> on C++, BL7007 on JavaScript — chips task_4392b185
        /// and task_e7c50371. A non-function operand keeps the pointer type.</para>
        /// </summary>
        private TypeInfo DelegateTypeOf(Symbol symbol)
        {
            if (symbol == null) return null;
            if (symbol.Kind != SymbolKind.Function && symbol.Kind != SymbolKind.Subroutine) return null;

            var returnType = symbol.ReturnType;
            var isSub = symbol.Kind == SymbolKind.Subroutine ||
                        returnType == null ||
                        returnType.Name.Equals("Void", StringComparison.OrdinalIgnoreCase);

            var delegateType = new TypeInfo(isSub ? "Action" : "Func", TypeKind.Delegate);
            foreach (var p in symbol.Parameters ?? new List<Symbol>())
                delegateType.GenericArguments.Add(p.Type ?? _typeManager.ObjectType);
            if (!isSub) delegateType.GenericArguments.Add(returnType);
            return delegateType;
        }

        public void Visit(UnaryExpressionNode node)
        {
            // #187: an AddressOf's delegate target, set by the conversion site and consumed here,
            // before the operand is visited, exactly as a lambda consumes its own.
            TypeInfo delegateTarget = null;
            if (node.Operator == "AddressOf")
            {
                delegateTarget = _lambdaTargetType;
                _lambdaTargetType = null;
            }

            // Task #178: `x++` / `x--` read AND store their operand — judged like `x += 1`.
            if (node.Operator is "++" or "--")
                VisitWriteTarget(node.Operand, alsoRead: true);
            else if (node.Operator == "AddressOf")
                VisitAsProcedureName(node.Operand);   // #219 / #249: `AddressOf F` inside F is F
            else
                node.Operand.Accept(this);
            var operandType = GetNodeType(node.Operand);

            if (operandType == null)
            {
                SetNodeType(node, _typeManager.ObjectType);
                return;
            }

            TypeInfo resultType;

            switch (NormalizeOperator(node.Operator))
            {
                case "-":
                case "+":
                    // P1 surface unary rows (spec 6.1): '-' on TimeSpan (and
                    // Decimal, which also passes IsNumeric) is legal and keeps
                    // the operand's type. Unary '+' has no table row.
                    if (NativeBclSurface.TryGetUnaryOperatorResult(node.Operator, operandType.Name, out var surfaceUnaryResult))
                    {
                        resultType = ResolveNetTypeName(surfaceUnaryResult);
                        break;
                    }
                    if (!operandType.IsNumeric())
                    {
                        Error($"Unary '{node.Operator}' requires numeric operand", node.Line, node.Column);
                    }
                    resultType = operandType;
                    break;

                case "Not":
                case "!":
                    if (!operandType.Equals(_typeManager.BooleanType))
                    {
                        Error($"Logical NOT requires Boolean operand", node.Line, node.Column);
                    }
                    resultType = _typeManager.BooleanType;
                    break;

                case "++":
                case "--":
                    if (!operandType.IsNumeric())
                    {
                        Error($"Operator '{node.Operator}' requires numeric operand", node.Line, node.Column);
                    }
                    resultType = operandType;
                    break;

                case "^":
                    // Pointer dereference
                    if (!operandType.IsPointer)
                    {
                        Error($"Cannot dereference non-pointer type '{operandType}'", node.Line, node.Column);
                        resultType = _typeManager.ObjectType;
                    }
                    else
                    {
                        resultType = operandType; // Should be base type, but simplified here
                    }
                    break;

                case "AddressOf":
                {
                    // ⛔ This arm could not fail, and the accidental guarantee it gave was
                    // PUNCTUATION-DEPENDENT: `AddressOf OnClick` naming a handler the user had
                    // deleted produced NO diagnostic, while `AddressOf On_Click` produced
                    // "Undefined identifier". The difference is IsNetType, which treats any
                    // PascalCase identifier without an underscore as a .NET type — so the
                    // un-punctuated name typed as Object, the symbol lookup returned null, and the
                    // ungated pointer fallback below accepted it. D8 wires every generated handler
                    // through AddressOf, so that silence is a handler that never fires.
                    var handlerSymbol = GetNodeSymbol(node.Operand);
                    var handlerDelegate = DelegateTypeOf(handlerSymbol);

                    if (handlerDelegate != null && IsUserDelegate(delegateTarget))
                    {
                        // #187: `AddressOf M` into a user Delegate — M's signature judged by the
                        // rule a lambda's is, and the expression typed as the delegate.
                        var kind = handlerDelegate.Name.Equals("Action", StringComparison.OrdinalIgnoreCase)
                            ? "Sub" : "Function";
                        resultType = ConvertToUserDelegate(
                            handlerDelegate, delegateTarget,
                            $"'AddressOf {DescribeAddressOfOperand(node.Operand, handlerSymbol)}' " +
                            $"({kind} {FormatFunctionSignature(handlerSymbol)})",
                            node.Line, node.Column);
                    }
                    else if (handlerDelegate != null)
                    {
                        resultType = handlerDelegate;
                    }
                    else if (node.Operand is IdentifierExpressionNode bareName &&
                             !bareName.IsForeignQualified &&
                             GetNodeSymbol(node.Operand) == null &&
                             !operandType.IsPointer)
                    {
                        // ⛔⛔ The ONLY new error, and deliberately the narrowest one that catches
                        // the defect: a BARE NAME that resolved to no symbol whatsoever. A member
                        // access is left alone because the resolver genuinely cannot see through it
                        // — EnableNetResolution returns early for UseWindowsForms (Compiler.cs:145)
                        // and the closure cannot reach System.Windows.Forms.dll, so every
                        // `AddressOf Me.Handler` and `AddressOf obj.Method` in a WinForms program
                        // has a null symbol and always will. Erroring on those would make every
                        // AddHandler this designer generates a build failure. IsNetType is NOT
                        // narrowed — the plan is explicit that doing so fails programs across the
                        // suite, and this arm does not need it to.
                        Error($"'{bareName.Name}' is not a Sub or Function in scope, so " +
                              "AddressOf cannot take its address. If this names an event handler, " +
                              "check it has not been renamed or deleted.",
                              node.Line, node.Column);
                        resultType = _typeManager.ObjectType;
                    }
                    else
                    {
                        resultType = _typeManager.CreatePointerType(operandType);
                    }

                    break;
                }

                case "Deref":
                    // Dereference pointer
                    if (!operandType.IsPointer)
                    {
                        Error($"Cannot dereference non-pointer type '{operandType}'", node.Line, node.Column);
                        resultType = _typeManager.ObjectType;
                    }
                    else
                    {
                        // For pointer types, return the element type
                        resultType = operandType.ElementType ?? _typeManager.ObjectType;
                    }
                    break;

                default:
                    Error($"Unknown unary operator '{node.Operator}'", node.Line, node.Column);
                    resultType = _typeManager.ObjectType;
                    break;
            }

            SetNodeType(node, resultType);
        }

        public void Visit(LiteralExpressionNode node)
        {
            SetNodeType(node, LiteralTypeOf(node.LiteralType));
        }

        /// <summary>The type of a literal of this token kind — the one mapping, shared with the
        /// signature pass's untyped-Const stand-in (<see cref="SignatureTypeOfConstant"/>).</summary>
        private TypeInfo LiteralTypeOf(TokenType literalType) => literalType switch
        {
            TokenType.IntegerLiteral => _typeManager.IntegerType,
            TokenType.LongLiteral => _typeManager.LongType,
            TokenType.SingleLiteral => _typeManager.SingleType,
            TokenType.DoubleLiteral => _typeManager.DoubleType,
            TokenType.StringLiteral => _typeManager.StringType,
            TokenType.CharLiteral => _typeManager.CharType,
            TokenType.BooleanLiteral => _typeManager.BooleanType,
            _ => _typeManager.ObjectType,
        };

        public void Visit(InterpolatedStringNode node)
        {
            // Analyze each expression part
            foreach (var part in node.Parts)
            {
                if (part is ExpressionNode expr)
                {
                    expr.Accept(this);
                }
            }

            // Interpolated strings always result in String type
            SetNodeType(node, _typeManager.StringType);
        }

        public void Visit(IdentifierExpressionNode node)
        {
            // #169: recorded afresh on every pass, by SetNodeSymbol below; every early return in
            // this method (Me, a foreign name, a VB constant, an unresolved name) leaves none.
            node.Binding = null;

            // A ::-qualified foreign C++ name (free function / global) in expression position
            // is opaque: type it Foreign as a WHOLE. Short-circuit BEFORE scope resolution so
            // the namespace head (e.g. 'mathlib' in mathlib::kAnswer) is never looked up as a
            // variable — that would raise "Undefined identifier". The C++ backend emits the
            // verbatim name; the managed backends reject it via the Foreign type guard.
            if (node.IsForeignQualified)
            {
                SetNodeType(node, new TypeInfo(node.Name, TypeKind.Foreign));
                return;
            }

            // Handle 'Me' keyword - refers to current class instance
            if (node.Name.Equals("Me", StringComparison.OrdinalIgnoreCase))
            {
                ReportReferenceToObjectUnderConstruction(node, implicitReference: false);   // ADR-0016 D4
                var classScope = _currentScope.GetClassScope();
                if (classScope == null)
                {
                    Error("'Me' can only be used within a class", node.Line, node.Column);
                    SetNodeType(node, _typeManager.ObjectType);
                }
                else if (_inStaticContext)
                {
                    Error("'Me' cannot be used in a static (Shared) context", node.Line, node.Column);
                    SetNodeType(node, _typeManager.ObjectType);
                }
                else
                {
                    var classType = classScope.ClassType;
                    if (classType != null)
                    {
                        SetNodeType(node, classType);
                    }
                    else
                    {
                        SetNodeType(node, _typeManager.ObjectType);
                    }
                    CheckStructureInstanceMemberInLambda(null, node);   // #230: BC36638
                }
                return;
            }

            var symbol = AsReturnVariable(node, ResolveBareName(node.Name, node.Line, node.Column, report: true));
            // The enclosing Module's own procedure, when it is declared further down and the global
            // scope holds another Module's: a call prefers it already, `AddressOf H` took the other.
            if (IsProcedure(symbol) && (symbol.IsImported || symbol.OwningModule != null)
                && EnclosingModuleName() is { } enclosing && _moduleMembers.TryGetValue(enclosing, out var siblings)
                && siblings.TryGetValue(node.Name, out var ownProcedure) && IsProcedure(ownProcedure))
                symbol = ownProcedure;
            RefuseNameTwoFilesDeclare(node.Name, symbol, node.Line, node.Column);

            // VB's control-character constants (vbCrLf, vbTab, ...). Backslash is not an escape
            // in a string literal, so these are how source spells a newline or tab. Only when
            // nothing user-declared has the name: a user's vbTab shadows the built-in.
            // Cleared first so a re-analysis that now finds a user symbol is not overruled.
            node.BuiltinConstantValue = null;
            if (symbol == null && VbStringConstants.TryGetValue(node.Name, out var vbConstant))
            {
                node.BuiltinConstantValue = vbConstant;
                SetNodeType(node, _typeManager.StringType);
                return;
            }

            if (symbol == null)
            {
                // Check if this could be a .NET static class (e.g., Console, Math, File)
                if (IsNetType(node.Name))
                {
                    // Treat as a .NET type reference - create synthetic type
                    SetNodeType(node, new TypeInfo(node.Name, TypeKind.Class));
                }
                else
                {
                    // Collect available symbols for "did you mean" suggestions
                    var availableSymbols = GetAvailableSymbolNames();
                    var suggestion = GetSimilarIdentifierSuggestion(node.Name, availableSymbols);

                    var errorMessage = $"Undefined identifier '{node.Name}'";
                    if (suggestion != null)
                    {
                        errorMessage += $". Did you mean '{suggestion}'?";
                    }

                    Error(errorMessage, node.Line, node.Column);
                    SetNodeType(node, _typeManager.ObjectType);
                }
            }
            else
            {
                SetNodeSymbol(node, symbol);
                SetNodeType(node, symbol.Type);
                CheckPropertyRead(node, symbol);   // task #178: bare `W` read
                CheckByRefParameterInLambda(symbol, node);   // task #174: BC36639, read or write
                CheckStructureInstanceMemberInLambda(symbol, node);   // #230: BC36638
                CheckByRefParameterInQuery(symbol, node);    // #224: BC36533
                if (_inBaseConstructorArguments && IsInstanceMemberUnderConstruction(symbol, node.Name))
                    ReportReferenceToObjectUnderConstruction(node, implicitReference: true);   // ADR-0016 D4
            }
        }

        /// <summary>
        /// ⭐ ADR-0016 D4 — VB's BC31095 ("Reference to object under construction is not valid when
        /// calling another constructor.") for an explicit <c>Me</c> / <c>MyBase</c>, and BC31096
        /// ("Implicit reference ...") for an instance member named bare, anywhere in a
        /// <c>MyBase.New(...)</c> call's arguments — a lambda written there, at any nesting depth,
        /// included. It is the precondition of D3's closure lowering: a lambda there never needs a
        /// <c>Me</c> that does not exist yet. Here, in the analyzer, so the compiler and the LSP
        /// report it alike.
        /// </summary>
        private void ReportReferenceToObjectUnderConstruction(ASTNode at, bool implicitReference)
        {
            if (!_inBaseConstructorArguments || !_baseArgumentDiagnosticSites.Add(at)) return;
            if (implicitReference)
                VbCodedError("BC31096",
                    "Implicit reference to object under construction is not valid when calling another constructor.", at);
            else
                VbCodedError("BC31095",
                    "Reference to object under construction is not valid when calling another constructor.", at);
        }

        /// <summary>
        /// ⭐ #209 — THE ONE ANSWER to "does this ByRef argument get VB's copy-in / copy-out", asked
        /// by IRBuilder before it copies an argument in and back out, and by
        /// <see cref="RefusePropertyCopyOutInBaseConstructorArguments"/> — so the lowering and the
        /// BL4004 refusal cannot disagree about which arguments they mean. True for a USER property
        /// (<see cref="SymbolKind.Property"/>), qualified or bare; <paramref name="writable"/> is
        /// false for a <c>ReadOnly</c> one, which VB copies in and never writes back. A field, a
        /// module variable, an array or collection element is storage and is not one.
        ///
        /// <para>⚠ <paramref name="inBaseConstructorArguments"/> — anywhere in a
        /// <c>MyBase.New(...)</c> argument list, a lambda written there excluded: only an
        /// ACCESSOR-BACKED property (<see cref="Symbol.IsAccessorBacked"/>: a Get/Set block,
        /// Overridable/Overrides, an interface's) is one. A plain auto-property there lowers exactly
        /// as it did before #209 — as its storage — because its write-back has nowhere to run in the
        /// base call (ADR-0016 D5(c)) and C++ already passes its backing field by reference and
        /// prints VB's answer; refusing it (BL4004) would break a program that runs.</para>
        ///
        /// <para>⚠ A .NET member is one ONLY when it is a known ReadOnly property
        /// (<see cref="ReadOnlyNetPropertyName"/>, #222: <c>l.Count</c>, <c>s.Length</c>), and then
        /// it is never written back — a fact, not a guess, and VB drops the callee's write too.
        /// Any other .NET member is never one, deliberately: a settable native-BCL-surface member
        /// (<c>sb.Length</c>) is bound by a type-name table with no property symbol, so it cannot be
        /// told from a field, and guessing "not writable" would turn a loud CS0206 into a silently
        /// dropped write. A resolver-bound .NET property (<c>ub.Port</c>, <c>a.Capacity</c>) types as
        /// Object on every path measured and is refused as an argument before this is reached, so a
        /// copy-out for one could not be measured. In a <c>MyBase.New(...)</c> argument list a .NET
        /// member lowers exactly as it did before #222.</para>
        /// </summary>
        internal bool IsCopyOutPropertyArgument(ExpressionNode argument, bool inBaseConstructorArguments,
            out bool writable)
        {
            writable = false;
            Symbol property;
            switch (argument)
            {
                case MemberAccessExpressionNode member when !NetMemberAnnotations.ContainsKey(member):
                    property = GetNodeSymbol(member);
                    if (property == null)
                        return !inBaseConstructorArguments && ReadOnlyNetPropertyName(member) != null;
                    break;
                case IdentifierExpressionNode bare when !bare.IsForeignQualified:
                    property = GetNodeSymbol(bare);
                    break;
                default:
                    return false;
            }
            if (property == null || property.Kind != SymbolKind.Property) return false;
            if (inBaseConstructorArguments && !property.IsAccessorBacked) return false;
            writable = !property.IsReadOnly;
            return true;
        }

        /// <summary>
        /// ⭐ #209 BL4004 — a WRITABLE, ACCESSOR-BACKED property (a Get/Set block, Overridable /
        /// Overrides, an interface's) passed ByRef anywhere in a <c>MyBase.New(...)</c> argument
        /// list: to the base constructor itself (<c>MyBase.New(b.P)</c>) or to a call or <c>New</c>
        /// nested in an argument (<c>MyBase.New(F(b.P))</c>). Refused, on every backend. Which
        /// arguments those are is <see cref="IsCopyOutPropertyArgument"/>'s answer — the one IRBuilder
        /// lowers by — so the two cannot disagree.
        ///
        /// <para>Everywhere else such an argument is copied in, passed, and written back after the
        /// call through the setter (IRBuilder's <c>CopyOutPropertyArgument</c>). Here that
        /// write-back cannot exist: the base constructor's arguments are evaluated by an
        /// expression-only, CLOSED prologue (ADR-0016 D5(c)) — nothing it computes may be used
        /// after the call, and a Set inside it is a statement — and C# has nowhere to put it at all,
        /// because no statement can precede <c>: base(...)</c>. Measured before this refusal: C++
        /// and MSIL ran it with the IR verifier off and broke Invariant P with it on, and C# refused
        /// it by a route of its own.</para>
        ///
        /// <para>Not refused: a <c>ReadOnly</c> property — VB copies it in and writes nothing back,
        /// so its carrier is an ordinary argument temporary; a PLAIN auto-property, which lowers as
        /// its storage there exactly as before #209 (C++ passes the backing field and was always
        /// right, measured); and anything in a lambda written in the arguments — its body is a
        /// function of its own, not the prologue.</para>
        ///
        /// <para>The ByRef test reads the same bindings IRBuilder lowers the call with: the callee
        /// symbol's parameter (a user procedure, method or constructor), or a static .NET target's
        /// ref kind.</para>
        /// </summary>
        private void RefusePropertyCopyOutInBaseConstructorArguments(ConstructorNode node, Symbol baseConstructor)
        {
            void Judge(ExpressionNode argument, bool byRef)
            {
                if (!byRef || !IsCopyOutPropertyArgument(argument, inBaseConstructorArguments: true, out var writable)
                    || !writable) return;
                if (!_baseArgumentDiagnosticSites.Add(argument)) return;
                var name = argument is MemberAccessExpressionNode m ? m.MemberName
                    : (argument as IdentifierExpressionNode)?.Name;
                VbCodedError("BL4004",
                    $"Property '{name}' cannot be passed ByRef inside a 'MyBase.New' call. VB writes a ByRef "
                    + "property back through its setter after the call, and that write-back cannot run inside "
                    + "a base-constructor call. Copy the value to a local first (in the caller, passing it in "
                    + "as a parameter) and pass the local.", argument);
            }

            static bool ByRefParameter(Symbol callee, int index) =>
                callee?.Parameters != null && index < callee.Parameters.Count && callee.Parameters[index].IsByRef;

            bool CallArgumentByRef(CallExpressionNode call, int index)
            {
                if (call.Callee is MemberAccessExpressionNode member
                    && NetMemberAnnotations.TryGetValue(member, out var net))
                {
                    var parameters = net.Member.Parameters;
                    return net.Member.IsStatic && index < parameters.Count
                        && parameters[index].RefKind != NetRefKind.None;
                }
                var callee = GetNodeSymbol(call.Callee);
                return callee != null && (callee.Kind == SymbolKind.Function || callee.Kind == SymbolKind.Subroutine)
                    && ByRefParameter(callee, index);
            }

            void Walk(ExpressionNode expression)
            {
                switch (expression)
                {
                    case null:
                    case LambdaExpressionNode:
                    case LinqQueryExpressionNode:
                        return;
                    case CallExpressionNode call:
                        Walk(call.Callee);
                        for (var i = 0; i < call.Arguments.Count; i++)
                        {
                            Judge(call.Arguments[i], CallArgumentByRef(call, i));
                            Walk(call.Arguments[i]);
                        }
                        return;
                    case NewExpressionNode create:
                        _constructorBindings.TryGetValue(create, out var constructor);
                        for (var i = 0; i < create.Arguments.Count; i++)
                        {
                            Judge(create.Arguments[i], ByRefParameter(constructor, i));
                            Walk(create.Arguments[i]);
                        }
                        return;
                    case BinaryExpressionNode binary: Walk(binary.Left); Walk(binary.Right); return;
                    case UnaryExpressionNode unary: Walk(unary.Operand); return;
                    case MemberAccessExpressionNode member: Walk(member.Object); return;
                    case ArrayAccessExpressionNode access:
                        Walk(access.Array);
                        foreach (var index in access.Indices) Walk(index);
                        return;
                    case CastExpressionNode cast: Walk(cast.Expression); return;
                    case ConditionalExpressionNode conditional:
                        Walk(conditional.Condition); Walk(conditional.WhenTrue); Walk(conditional.WhenFalse);
                        return;
                    case ArrayResizeExpressionNode resize: Walk(resize.Array); Walk(resize.Size); return;
                    case CollectionInitializerNode collection:
                        foreach (var element in collection.Elements) Walk(element);
                        return;
                    case TupleLiteralNode tuple:
                        foreach (var element in tuple.Elements) Walk(element);
                        return;
                    case AwaitExpressionNode await: Walk(await.Expression); return;
                    case InterpolatedStringNode interpolated:
                        foreach (var part in interpolated.Parts.OfType<ExpressionNode>()) Walk(part);
                        return;
                }
            }

            for (var i = 0; i < node.BaseConstructorArgs.Count; i++)
            {
                Judge(node.BaseConstructorArgs[i], ByRefParameter(baseConstructor, i));
                Walk(node.BaseConstructorArgs[i]);
            }
        }

        /// <summary>
        /// ADR-0016 D4: whether a bare name resolved to <paramref name="symbol"/> is an INSTANCE member
        /// of the object under construction — a field, property or method of the class, or of a
        /// BasicLang base, that is not <c>Shared</c> and not a constant. A parameter, a local (the
        /// constructor's, or a lambda's), a module member and a type are not; neither is a member of a
        /// .NET base, whose shared-ness nothing here records (left to the backend, as before).
        /// </summary>
        private bool IsInstanceMemberUnderConstruction(Symbol symbol, string name)
        {
            if (symbol == null) return false;
            if (symbol.IsConstant || symbol.Kind is not (SymbolKind.Variable or SymbolKind.Property
                    or SymbolKind.Function or SymbolKind.Subroutine))
                return false;
            if (symbol.DeclaringScope != null && symbol.DeclaringScope.Kind != ScopeKind.Class) return false;

            var classScope = _currentScope?.GetClassScope();
            var classType = classScope?.ClassType;
            var guard = 0;
            for (var type = classType; type != null && guard++ < 64; type = type.BaseType)
            {
                // Declared by THIS class: in its member table, or — a member defined in pass 2 before
                // the table has it — in its own class scope.
                var declaresIt = (type.Members != null && type.Members.ContainsKey(name))
                                 || (ReferenceEquals(type, classType) && ReferenceEquals(symbol.DeclaringScope, classScope));
                if (!declaresIt) continue;
                if (!_sharedMemberNames.TryGetValue(type, out var shared)) return false;
                return !shared.Contains(name) && !symbol.IsShared;
            }
            return false;
        }

        /// <summary>ADR-0016 D4: record the members <paramref name="classNode"/> declares
        /// <c>Shared</c> (and its constants), for <see cref="IsInstanceMemberUnderConstruction"/>.</summary>
        private void RecordSharedMembers(ClassNode classNode, TypeInfo classType)
        {
            if (classNode?.Members == null || classType == null) return;
            if (!_sharedMemberNames.TryGetValue(classType, out var shared))
                _sharedMemberNames[classType] = shared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var member in classNode.Members)
            {
                switch (member)
                {
                    case FunctionNode f when f.IsStatic: shared.Add(f.Name); break;
                    case SubroutineNode sub when sub.IsStatic: shared.Add(sub.Name); break;
                    case VariableDeclarationNode v when v.IsStatic: shared.Add(v.Name); break;
                    case PropertyNode prop when prop.IsStatic: shared.Add(prop.Name); break;
                    case ConstantDeclarationNode c: shared.Add(c.Name); break;
                }
            }
        }

        /// <summary>
        /// VB's Microsoft.VisualBasic.Constants string members, by (case-insensitive) name.
        /// The IR builder lowers each to a plain string constant, so every backend gets it.
        /// ⚠ Only characters every backend's string escaper handles (\r \n \t). vbNullChar is
        /// deliberately absent: the C++ backend's strings are built from const char*, so an
        /// embedded NUL would silently truncate.
        /// </summary>
        internal static readonly IReadOnlyDictionary<string, string> VbStringConstants =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["vbCrLf"] = "\r\n",
                ["vbNewLine"] = "\r\n",
                ["vbCr"] = "\r",
                ["vbLf"] = "\n",
                ["vbTab"] = "\t",
            };

        /// <summary>
        /// What a BARE name denotes at this point — the symbol-resolution chain of a bare
        /// identifier, in its order, and nothing past it (not the VB string constants, not the
        /// permissive .NET-type arm). ONE chain with two callers: <see cref="Visit(IdentifierExpressionNode)"/>
        /// and the <c>For Each</c> control-variable question (task #168), which must agree with
        /// it about what <c>x</c> means or the loop would reuse one thing and the body read
        /// another. <paramref name="report"/> false asks silently: the cross-module arm's
        /// ambiguity / Private diagnostics are left to the read (or assignment) that follows.
        /// </summary>
        private Symbol ResolveBareName(string name, int line, int column, bool report)
        {
            var symbol = _currentScope.Resolve(name);

            // A member of the class being analyzed, or of one of its BASES, by bare name.
            // ⛔ BEFORE every channel below. Two things forced that position, both measured:
            // the .NET-type arm further down is deliberately permissive ("any PascalCase
            // identifier could be a .NET type"), so an inherited `Total` was swallowed into a
            // phantom type named Total with NO diagnostic — only a one-character or lowercase
            // name ever reached "Undefined identifier"; and class scope is NEARER than module
            // scope, which the IR builder already assumes (IsCurrentClassMember suppresses the
            // module-global fallback for a name it classifies as a class member), so binding a
            // module global here would leave the two halves disagreeing about where the value
            // lives. Lexical resolution still wins: a local, a parameter and the class's own
            // already-defined members are found above.
            if (symbol == null)
            {
                symbol = ResolveClassMember(name);
            }

            if (symbol == null)
            {
                // Try project symbol table for cross-module references (ModuleName.Symbol or imported symbols)
                symbol = ResolveQualifiedName(name);
            }

            // A Public/Friend variable or constant of another Module in this unit, by bare name.
            // ⛔ BEFORE the .NET-type arm in Visit(IdentifierExpressionNode), which is deliberately
            // permissive ("any PascalCase identifier could be a .NET type") and used to swallow
            // exactly this reference: it typed `Value` as a phantom class named Value, no error,
            // and the IR builder then minted a fresh local of that name. See Symbol.OwningModule.
            if (symbol == null && TryResolveUnqualifiedModuleMember(name, line, column, out var crossModule, report))
            {
                symbol = crossModule;
            }

            return symbol;
        }

        /// <summary>
        /// The member of the class currently being analyzed — its own, or an inherited one —
        /// named <paramref name="name"/>, or null outside a class.
        ///
        /// <para>⚠ Own members are included, not only inherited ones. A class's own member is
        /// normally found by lexical resolution before this is reached, but not one declared
        /// BELOW the method that names it: pass 2 defines members into the class scope in source
        /// order while analyzing each body inline, so the later declaration does not exist yet.
        /// <c>TypeInfo.Members</c> is complete from pass 1 whatever the order, so including self
        /// closes that at no cost.</para>
        /// </summary>
        private Symbol ResolveClassMember(string name) =>
            _currentScope?.GetClassScope()?.ClassType?.ResolveMember(name);

        public void Visit(MemberAccessExpressionNode node)
        {
            BindMemberAccess(node);

            // Task #178: judged once, after whichever channel below bound the member — a class
            // member, an interface member through an interface receiver, a module member alike.
            CheckPropertyRead(node, GetNodeSymbol(node));
        }

        private void BindMemberAccess(MemberAccessExpressionNode node)
        {
            // A USER ENUM member: `DockStyle.Top`, `Keys.Enter`, `MouseButtons.Left`. The enum
            // visitor defines the member as a `Type.Member` constant in the declaring scope; a
            // member access must find that constant and present the enum type, or every library
            // use of an enum member types as Object.
            if (node.Object is IdentifierExpressionNode enumId
                && ResolveTypeSymbol(enumId.Name) is { Kind: SymbolKind.Type, Type.Kind: TypeKind.Enum } enumSymbol)
            {
                var qualified = enumId.Name + "." + node.MemberName;
                var member = _currentScope?.Resolve(qualified) ?? GlobalScope.Resolve(qualified);
                if (member != null)
                {
                    SetNodeSymbol(node, member);
                    SetNodeType(node, enumSymbol.Type);
                    if (_userEnumMemberValues.TryGetValue(qualified, out var value))
                        _userEnumConstants[node] = (value, enumSymbol.Type);
                    return;
                }
            }

            // First, check if this is a module reference (ModuleName.Symbol).
            // Skip this when the identifier is a local variable/parameter: a
            // variable named like a module/file (e.g. "player" vs class "Player"
            // in Player.cls) is an instance, not a module reference — otherwise
            // FindModuleByName matches the sibling unit case-insensitively.
            if (node.Object is IdentifierExpressionNode objId && !ResolvesToValueSymbol(objId.Name))
            {
                var moduleName = objId.Name;

                if (RefuseFileMemberQualifiedByAClassName(moduleName, node))
                {
                    return;
                }

                // A Module declared in THIS unit, before any cross-unit channel: its variables and
                // constants are in _moduleMembers whatever the declaration order. Not found here
                // means "not one of this unit's module variables" — a procedure, or another unit's
                // module — and the channels below still get their turn.
                if (TryResolveModuleMember(moduleName, node.MemberName, node.Line, node.Column, out var moduleMember))
                {
                    SetNodeSymbol(node, moduleMember);
                    SetNodeType(node, moduleMember.Type);
                    return;
                }

                // Check ProjectSymbolTable (used by IDE)
                if (_projectSymbols != null && _projectSymbols.HasModule(moduleName))
                {
                    var symbol = _projectSymbols.LookupQualified(moduleName, node.MemberName);
                    if (symbol != null)
                    {
                        BindCrossUnitProcedure(symbol, moduleName, node.Line, node.Column);
                        SetNodeSymbol(node, symbol);
                        SetNodeType(node, symbol.Type);
                        return;
                    }
                    else
                    {
                        var memberNames = GetModuleMemberNames(moduleName).ToList();
                        var suggestion = GetSimilarIdentifierSuggestion(node.MemberName, memberNames);
                        var errorMsg = $"Module '{moduleName}' does not have a public member '{node.MemberName}'";
                        if (suggestion != null)
                            errorMsg += $". Did you mean '{suggestion}'?";
                        else if (memberNames.Count > 0 && memberNames.Count <= 5)
                            errorMsg += $". Available members: {string.Join(", ", memberNames)}";
                        Error(errorMsg, node.Line, node.Column);
                        SetNodeType(node, _typeManager.ObjectType);
                        return;
                    }
                }

                // Check ModuleRegistry (used by CLI)
                if (_moduleRegistry != null)
                {
                    var unit = FindModuleByName(moduleName);
                    if (unit != null && unit.IsComplete)
                    {
                        var symbol = unit.ExportedSymbols.FirstOrDefault(s =>
                            s.Name.Equals(node.MemberName, StringComparison.OrdinalIgnoreCase));
                        if (symbol != null)
                        {
                            BindCrossUnitProcedure(symbol, moduleName, node.Line, node.Column);
                            SetNodeSymbol(node, symbol);
                            SetNodeType(node, symbol.Type);
                            return;
                        }
                        else
                        {
                            var memberNames = unit.ExportedSymbols.Select(s => s.Name).ToList();
                            var suggestion = GetSimilarIdentifierSuggestion(node.MemberName, memberNames);
                            var errorMsg = $"Module '{moduleName}' does not have a public member '{node.MemberName}'";
                            if (suggestion != null)
                                errorMsg += $". Did you mean '{suggestion}'?";
                            else if (memberNames.Count > 0 && memberNames.Count <= 5)
                                errorMsg += $". Available members: {string.Join(", ", memberNames)}";
                            Error(errorMsg, node.Line, node.Column);
                            SetNodeType(node, _typeManager.ObjectType);
                            return;
                        }
                    }
                    else if (unit != null && unit != _currentUnit)
                    {
                        // Parsed-but-not-yet-compiled sibling: its declaration
                        // signatures were flattened into the global scope by
                        // the implicit-import signature pass, so a qualified
                        // ModuleName.Member resolves regardless of compile
                        // order. An unresolved member falls through to the
                        // permissive path WITHOUT erroring — signature
                        // coverage is narrower than a completed unit's
                        // exports, and a false error here would be worse than
                        // the pre-existing permissive typing.
                        var signature = GlobalScope.Resolve(node.MemberName);
                        if (signature != null && signature.IsSiblingSignature &&
                            !string.IsNullOrEmpty(signature.SourceModule) &&
                            signature.SourceModule.Equals(unit.ModuleName, StringComparison.OrdinalIgnoreCase))
                        {
                            BindCrossUnitProcedure(signature, moduleName, node.Line, node.Column);
                            SetNodeSymbol(node, signature);
                            SetNodeType(node, signature.Type);
                            return;
                        }
                    }
                }

                // A Module BLOCK of another unit — `Module Program` inside Main.bas — reached by its
                // own name, which no FILE carries. See TryResolveOtherUnitModuleBlockMember.
                if (TryResolveOtherUnitModuleBlockMember(moduleName, node.MemberName, node.Line, node.Column,
                        out var blockMember))
                {
                    if (blockMember == null)
                    {
                        SetNodeType(node, _typeManager.ObjectType);
                        return;
                    }

                    BindCrossUnitProcedure(blockMember, moduleName, node.Line, node.Column);
                    SetNodeSymbol(node, blockMember);
                    SetNodeType(node, blockMember.Type);
                    return;
                }

                // Check external libraries
                if (_externalLibraries.TryGetValue(moduleName, out var library))
                {
                    var symbol = library.GetSymbol(node.MemberName);
                    if (symbol != null)
                    {
                        SetNodeSymbol(node, symbol);
                        SetNodeType(node, symbol.Type);
                        return;
                    }
                }
            }

            node.Object.Accept(this);
            var objectType = GetNodeType(node.Object);

            if (objectType == null)
            {
                SetNodeType(node, _typeManager.ObjectType);
                return;
            }

            // Task 34: `.Element` is the web escape hatch. On a desktop build the receiver's
            // DECLARED type name decides; a receiver typed Object is left to csc.
            if (!_isJavaScriptTarget
                && string.Equals(node.MemberName, "Element", StringComparison.OrdinalIgnoreCase)
                && PortableLibraryTypes.IsLibraryReceiver(objectType))
            {
                Error("ElementOnDesktop: '.Element' is web-only; wrap it in #If WEB Then ... #End If.",
                    node.Line, node.Column);
                SetNodeType(node, _typeManager.ObjectType);
                return;
            }

            // `g.Length` on a rank-2 array is the row count natively and the FLATTENED count on
            // .NET — a silent wrong answer on one target or the other. Whole-array members are
            // refused for the same reason For Each is.
            if (RefuseWholeMultiDimensionalArrayUse(
                    objectType, $"with the member '{node.MemberName}'", node.Line, node.Column))
            {
                SetNodeType(node, _typeManager.ObjectType);
                return;
            }

            // Task(Of T).Result unwraps to T; otherwise the generic .NET member
            // lookup below yields Object and member chaining off .Result breaks.
            if (node.MemberName == "Result" && IsTaskType(objectType))
            {
                var resultType = UnwrapTaskType(objectType);
                if (resultType != null)
                {
                    SetNodeType(node, resultType);
                    return;
                }
            }

            // Look up member in type — including the BASE CHAIN. ⛔ A flat lookup here typed every
            // inherited member access Object without a diagnostic, because the .NET arm below
            // claims any PascalCase receiver: `b.InheritedField + 1` was "Arithmetic operator '+'
            // requires numeric operands" and `Dim n As Integer = b.InheritedField` was a
            // conversion error, on all four backends, from a receiver whose class really does
            // have the member.
            if (objectType.ResolveMember(node.MemberName) is Symbol memberSymbol)
            {
                // The symbol stays the DECLARED one — backends and bindings know a member by it —
                // and the node has the type this receiver gives it: `b.Value` on a
                // Box(Of Integer) is an Integer.
                SetNodeSymbol(node, memberSymbol);
                SetNodeType(node, memberSymbol.Type?.Substitute(objectType.TypeArgumentMap()));
            }
            else if (objectType.Kind == TypeKind.TypeParameter
                     && ResolveConstraintMember(objectType, node.MemberName, out var unlistedConstraint) is var constrained
                     && (constrained != null || unlistedConstraint != null))
            {
                if (constrained != null)
                {
                    SetNodeSymbol(node, constrained);
                    SetNodeType(node, constrained.Type);
                }
                else
                {
                    SetNodeType(node, LookupNetTypeMember(unlistedConstraint.Name, node.MemberName) ?? _typeManager.ObjectType);
                }
            }
            // Collection members (List/Dictionary/HashSet) — resolved with access to the
            // receiver's generic arguments so Keys/Values yield List(Of K)/List(Of V), letting
            // typed assignments and For Each infer element types instead of degrading to Object.
            else if (ResolveCollectionMemberType(objectType, node.MemberName) is { } collMemberType)
            {
                SetNodeType(node, collMemberType);
            }
            else if (objectType.Kind == TypeKind.Foreign)
            {
                // Opaque member access on a ::-qualified foreign C++ type. The compiler
                // never checks these members (it can't see the C++ type); it types the
                // access as another Foreign so the C++ backend emits it verbatim with '.'
                // and chained access (a.b.c / m.foo().bar()) stays opaque recursively.
                SetNodeType(node, new TypeInfo(objectType.Name + "::" + node.MemberName, TypeKind.Foreign));
            }
            // Declared on the class but not in Members — a Private member reached through Me, an
            // Event, a nested type. Unbound and untyped as before, but never "does not have a member":
            // that false error used to reach only classes with one-letter names, which alone missed
            // the .NET arm below. An Extension method on the class (or a base, or Object) is the same:
            // not in the declaration, bound by the backend, never refused here.
            else if (DeclaresMember(objectType, node.MemberName)
                     || (objectType.DeclaredMemberNames != null && HasExtensionMethod(objectType, node.MemberName)))
            {
                SetNodeType(node, _typeManager.ObjectType);
            }
            // A portable-library receiver's unknown member is the named web refusal, before the
            // .NET fallback can accept a WinForms-only member (`Me.ShowDialog`, `btn.Nope`).
            // `.Element` and Object's own members are the deliberate exceptions.
            else if (_isJavaScriptTarget && !_inPortableLibrary
                     && PortableLibraryTypes.LibraryTypeName(objectType) is { } libraryReceiver
                     && !string.Equals(node.MemberName, "Element", StringComparison.OrdinalIgnoreCase)
                     && !ObjectMemberNames.Contains(node.MemberName)
                     && LacksDeclaredMember(objectType, node.MemberName))
            {
                ReportWebUnavailableMember(libraryReceiver, node.MemberName, node.Line, node.Column);
                SetNodeType(node, _typeManager.ObjectType);
            }
            // A BasicLang class whose members are all known is never a .NET type, whatever its name.
            else if (!LacksDeclaredMember(objectType, node.MemberName) && IsNetType(objectType.Name))
            {
                // For .NET types, try to look up the member to get its return type
                var memberType = LookupNetTypeMember(objectType.Name, node.MemberName);
                // P2a-1 §6.5: warning-only. The line above swallows a miss (`?? ObjectType`);
                // this reports one, but ONLY when the receiver type actually resolved from
                // metadata. Emits no diagnostic and changes no type. P2a-2 Task 2: on a resolve
                // it also RECORDS the descriptor against this node (see NetResolvedMembers).
                ProbeNetMemberAccess(node, objectType, node.MemberName, node.Line, node.Column);

                // P2a-2 Task 7a: when the legacy lookup has no answer but the probe recorded
                // an EXACT property/field, type the read from the descriptor (st.Position →
                // Long) instead of degrading to Object — the lowering needs a sound local
                // type. NATIVE PATH ONLY: retyping inferred locals on the C# path would be
                // a behavior change for existing programs (§6.3's preservation row — the
                // exact lesson the spec's dated ConfigureTypeRegistry correction records).
                if (_netNativeBackend
                    && memberType == null
                    && _netAnnotations.ResolvedMembers.TryGetValue(node, out var netAccess)
                    && netAccess.Exact
                    && (netAccess.Member.Kind == NetMemberCategory.Property
                        || netAccess.Member.Kind == NetMemberCategory.Field))
                {
                    memberType = NetMemberResultTypeInfo(netAccess.Member);
                }

                SetNodeType(node, memberType ?? _typeManager.ObjectType);
            }
            // `Me.New(3)` inside a constructor is VB's constructor chaining, which this compiler does
            // not lower — say that, rather than "does not have a member 'New'. Did you mean 'N'?".
            else if (string.Equals(node.MemberName, "New", StringComparison.OrdinalIgnoreCase)
                     && node.Object is IdentifierExpressionNode { Name: var receiver }
                     && string.Equals(receiver, "Me", StringComparison.OrdinalIgnoreCase))
            {
                Error("Constructor chaining via Me.New is not supported. Move the shared initialization " +
                      "into a Private Sub and call it from each constructor", node.Line, node.Column);
                SetNodeType(node, _typeManager.ObjectType);
            }
            else if (_isJavaScriptTarget && !_inPortableLibrary
                     && PortableLibraryTypes.LibraryTypeName(objectType) is { } libraryType)
            {
                ReportWebUnavailableMember(libraryType, node.MemberName, node.Line, node.Column);
                SetNodeType(node, _typeManager.ObjectType);
            }
            else
            {
                // Build helpful error message with suggestions
                var errorMsg = $"Type '{objectType.Name}' does not have a member '{node.MemberName}'";

                // Find similar member names
                var memberNames = objectType.Members.Keys.ToList();
                var suggestion = GetSimilarIdentifierSuggestion(node.MemberName, memberNames);
                if (suggestion != null)
                {
                    errorMsg += $". Did you mean '{suggestion}'?";
                }
                else if (memberNames.Count > 0 && memberNames.Count <= 5)
                {
                    // Show available members if there are only a few
                    errorMsg += $". Available members: {string.Join(", ", memberNames)}";
                }

                Error(errorMsg, node.Line, node.Column);
                SetNodeType(node, _typeManager.ObjectType);
            }
        }

        public void Visit(CallExpressionNode node)
        {
            _elementReadCalls.Remove(node);   // #267: recorded afresh on every pass, below

            // A ::-qualified foreign C++ free-function call (mathlib::freeAdd(3, 4),
            // ::globalFn(x), ns::sub::compute()). The whole call is opaque foreign: type its
            // result Foreign so the C++ backend renders it verbatim & inline, evaluate the
            // arguments (so they lower), and never try to resolve the foreign name as a
            // declared function (which would report an undefined identifier / bad arg count).
            if (node.Callee is IdentifierExpressionNode foreignCallee && foreignCallee.IsForeignQualified)
            {
                node.Callee.Accept(this);
                foreach (var arg in node.Arguments)
                    arg.Accept(this);
                SetNodeType(node, new TypeInfo(foreignCallee.Name, TypeKind.Foreign));
                return;
            }

            // #219 / #249: a called name is the procedure, even inside its own body — `F(n - 1)`,
            // and `F()`, whose parentheses call it even when its result is an array (vbc).
            VisitAsProcedureName(node.Callee);

            var calleeType = GetNodeType(node.Callee);
            Symbol calleeSymbol = null;
            var invokesThroughDotInvoke = false;   // #202: `v.Invoke(args)` on a modeled delegate

            if (node.Callee is IdentifierExpressionNode idExpr)
            {
                calleeSymbol = _currentScope.Resolve(idExpr.Name);
                calleeSymbol = PreferModuleProcedure(idExpr.Name, calleeSymbol, node.Line, node.Column);
                // ⛔ Written back onto the callee node. The identifier visit above bound the node
                // to what lexical scope found; the IR builder reads THAT, not this local. With
                // only the local corrected, the call was typed against A's F and lowered to
                // B's — measured: "1" expected, "2" on all four backends.
                if (calleeSymbol != null) SetNodeSymbol(idExpr, calleeSymbol);
                // DEBUG: Console.WriteLine($"DEBUG: Resolving call to '{idExpr.Name}': symbol={calleeSymbol?.Name}, kind={calleeSymbol?.Kind}, returnType={calleeSymbol?.ReturnType?.Name}");
                // If not found in local scope, check imported modules from project symbol table
                if (calleeSymbol == null)
                {
                    calleeSymbol = ResolveQualifiedName(idExpr.Name);
                    if (calleeSymbol != null)
                        RefuseHiddenProcedure(calleeSymbol, calleeSymbol.SourceModule, node.Line, node.Column);
                }
            }
            else if (node.Callee is MemberAccessExpressionNode memberExpr)
            {
                calleeSymbol = GetNodeSymbol(memberExpr);

                // #187: `d.Invoke(args)` on a delegate value IS `d(args)` — the same argument
                // checks, the same result type — so it takes the delegate-invocation path below
                // with the RECEIVER as the callee. The member itself resolves to nothing (a user
                // delegate declares no members), which typed the call Object.
                // #202: every delegate the analyzer models, not only a user Delegate — a
                // `Func(Of Integer, Integer)`'s `.Invoke(5)` typed Object too (IsModeledDelegate).
                // A bare `Action` is a CLASS to the type table, so the arm below is entered by the
                // flag rather than by the kind.
                if (string.Equals(memberExpr.MemberName, "Invoke", StringComparison.OrdinalIgnoreCase)
                    && GetNodeType(memberExpr.Object) is { } invokedType
                    && IsModeledDelegate(invokedType))
                {
                    calleeType = invokedType;
                    calleeSymbol = null;
                    invokesThroughDotInvoke = true;
                }
            }

            // `f(args)` is a CALL, not an index, whenever f is itself callable (a Function or
            // Subroutine/method). Its calleeType is the RETURN type — if that return type is an
            // array or an indexable collection (e.g. `Function MakeList() As List(Of Integer)`),
            // the array/collection-indexer branches below would wrongly lower `MakeList(3)` to
            // `MakeList[3]`. Only VALUE receivers (variables/parameters/fields) index.
            bool calleeIsCallable = calleeSymbol != null &&
                (calleeSymbol.Kind == SymbolKind.Function || calleeSymbol.Kind == SymbolKind.Subroutine);

            // Explicit VB indexer `l.Item(i)` / `d.Item(k)` on a collection: type it as the
            // element/value type (like `l(i)`), so `Dim x As Integer = l.Item(0)` type-checks and
            // the backends see the right result type instead of Object.
            if (node.Callee is MemberAccessExpressionNode itemAccess
                && string.Equals(itemAccess.MemberName, "Item", StringComparison.OrdinalIgnoreCase)
                && node.Arguments.Count > 0)
            {
                var itemReceiver = GetNodeType(itemAccess.Object);
                if (itemReceiver != null && IsIndexableGenericType(itemReceiver))
                {
                    foreach (var index in node.Arguments)
                        index.Accept(this);
                    SetNodeType(node, GetGenericCollectionElementType(itemReceiver));
                    _elementReadCalls[node] = true;
                    return;
                }
            }

            // Check if this is actually an array access (VB-style arr(i) syntax)
            if (!calleeIsCallable && calleeType != null && calleeType.Kind == TypeKind.Array && node.Arguments.Count > 0)
            {
                // This is array access - validate indices and set element type
                foreach (var index in node.Arguments)
                {
                    index.Accept(this);
                    var indexType = GetNodeType(index);
                    if (indexType != null && !indexType.IsIntegral())
                    {
                        Error($"Array index must be an integer type, got '{indexType}'", index.Line, index.Column);
                    }
                }
                // The index COUNT must match the rank. The bracket spelling has always checked
                // this (Visit(ArrayAccessExpressionNode)); the paren spelling — which is how VB
                // code actually indexes — never did, and a wrong count silently produced an
                // element-typed node over a partial index. `g(0)` on a rank-2 array would then be
                // typed Integer while both backends handed back a whole ROW.
                if (node.Arguments.Count != Math.Max(1, calleeType.ArrayRank))
                {
                    Error($"Array expects {Math.Max(1, calleeType.ArrayRank)} indices, got {node.Arguments.Count}",
                          node.Line, node.Column);
                }
                SetNodeType(node, calleeType.ElementType ?? _typeManager.ObjectType);
                _elementReadCalls[node] = false;
                return;
            }

            // Check if this is a generic collection indexer (List(i), Dictionary(key))
            if (!calleeIsCallable && calleeType != null && node.Arguments.Count > 0 && IsIndexableGenericType(calleeType))
            {
                foreach (var index in node.Arguments)
                {
                    index.Accept(this);
                }
                var elementType = GetGenericCollectionElementType(calleeType);
                SetNodeType(node, elementType);
                _elementReadCalls[node] = false;
                return;
            }

            // LINQ METHOD SYNTAX — `receiver.Select(Function(x) ...)`, `.Where`, `.OrderBy`,
            // `.OrderByDescending`, `.Take`, `.Skip`, `.Distinct` on a sequence with a known
            // element type. Types exactly like the query expression it is sugar for (#224):
            // the result is IEnumerable(Of U), and a lambda argument target-types its
            // parameter from the source element. The IR builder lowers the same
            // IRInstanceMethodCall shape a query emits, so C#/JavaScript run it and
            // C++/MSIL refuse it by the same rule.
            if (node.Callee is MemberAccessExpressionNode linqAccess
                && calleeSymbol == null
                && LinqMethodSyntaxOperators.Contains(linqAccess.MemberName)
                && TrySequenceElementType(GetNodeType(linqAccess.Object), out var sourceElement))
            {
                var opName = linqAccess.MemberName;
                var takesLambda = opName != "Take" && opName != "Skip" && opName != "Distinct";
                var lambdaArg = takesLambda ? node.Arguments.ElementAtOrDefault(0) : null;

                if (takesLambda && lambdaArg is not LambdaExpressionNode)
                {
                    Error($"'{opName}' expects a lambda argument (e.g. Function(x) ...)",
                          node.Line, node.Column);
                    SetNodeType(node, QuerySequenceType(sourceElement));
                    return;
                }

                if (lambdaArg != null)
                {
                    // Target the lambda's parameter from the source element. The Func's R slot
                    // is a placeholder — an expression lambda infers its own return type from
                    // its body, and its node type becomes the real Func(Of T, U).
                    var funcTarget = new TypeInfo("Func", TypeKind.Delegate);
                    funcTarget.GenericArguments.Add(sourceElement);
                    funcTarget.GenericArguments.Add(_typeManager.ObjectType);
                    VisitArgumentWithLambdaTarget(lambdaArg, funcTarget);
                }
                foreach (var extra in node.Arguments.Skip(takesLambda ? 1 : 0))
                    extra.Accept(this);

                // Select's result element is the lambda's return type; every other operator
                // preserves the source element.
                var resultElement = sourceElement;
                if (opName == "Select" && lambdaArg != null)
                {
                    var shape = DelegateShapeOf(GetNodeType(lambdaArg));
                    if (shape != null && shape.GenericArguments != null && shape.GenericArguments.Count > 0)
                        resultElement = shape.GenericArguments[shape.GenericArguments.Count - 1];
                }
                SetNodeType(node, QuerySequenceType(resultElement));
                return;
            }

            // #188: a delegate-typed FIELD or PROPERTY member is invoked as its value — including
            // a bare `Action`, which the type table resolves as a CLASS, and a property, which the
            // arm below never admitted. Recorded for the IR builder (IsDelegateMemberInvocation).
            var invokesDelegateMember = DelegateMemberCallee(node.Callee, calleeSymbol, calleeType) != null;
            _delegateMemberInvocations.Remove(node);
            if (invokesDelegateMember) _delegateMemberInvocations.Add(node);

            // Check if this is a delegate invocation: f(...) where f is a Func/Action variable
            if (invokesDelegateMember || invokesThroughDotInvoke ||
                calleeType != null && calleeType.Kind == TypeKind.Delegate &&
                (calleeSymbol == null || calleeSymbol.Kind == SymbolKind.Variable ||
                 calleeSymbol.Kind == SymbolKind.Parameter))
            {
                // Compute parameter types first so lambda arguments can be target-typed
                // (Func(Of T1, ..., TResult) excludes the trailing return type; Action(Of T1, ...) uses all;
                // a user Delegate its declared list, #187)
                var delegateParamTypes = GetDelegateParameterTypes(calleeType);

                for (int i = 0; i < node.Arguments.Count; i++)
                {
                    var targetParamType = delegateParamTypes != null && i < delegateParamTypes.Count
                        ? delegateParamTypes[i]
                        : null;
                    VisitArgumentWithLambdaTarget(node.Arguments[i], targetParamType);
                    // Spec 6.1: a Decimal delegate parameter is a Decimal
                    // context for a literal argument, same as the function path.
                    TryRetypeLiteralToDecimal(node.Arguments[i], targetParamType);
                }

                // Validate arguments against the delegate's parameter types
                if (delegateParamTypes != null)
                {
                    var delegateName = calleeSymbol?.Name ?? calleeType.Name;
                    var signature = FormatDelegateSignature(calleeType);

                    if (node.Arguments.Count != delegateParamTypes.Count)
                    {
                        Error($"Delegate '{delegateName}' expects {delegateParamTypes.Count} argument(s), got {node.Arguments.Count}. Expected: {signature}",
                              node.Line, node.Column);
                    }
                    else
                    {
                        for (int i = 0; i < node.Arguments.Count; i++)
                        {
                            var argType = GetNodeType(node.Arguments[i]);
                            var paramType = delegateParamTypes[i];

                            // Allow any type when the parameter is a type parameter (generics)
                            if (paramType?.Kind == TypeKind.TypeParameter || argType?.Kind == TypeKind.TypeParameter)
                            {
                                continue;
                            }

                            if (JudgeNothingConversion(node.Arguments[i], paramType))
                            {
                                continue;   // `f(Nothing)` (#173)
                            }

                            if (argType != null && paramType != null && !paramType.IsAssignableFrom(argType))
                            {
                                Error($"Argument {i + 1}: cannot convert from '{argType}' to '{paramType}'. Expected: {signature}" +
                                      WithDelegateValueHint(argType, paramType),
                                      node.Arguments[i].Line, node.Arguments[i].Column);
                            }
                        }
                    }
                }

                // Func(Of T1, ..., TResult): last generic argument is the return type; a user
                // Delegate Function's R through its shape (#187 — it was typed Void)
                SetNodeType(node, DelegateInvocationResultType(calleeType));
                return;
            }

            if (calleeSymbol != null &&
                (calleeSymbol.Kind == SymbolKind.Function || calleeSymbol.Kind == SymbolKind.Subroutine))
            {
                // Count required parameters and check for ParamArray
                int requiredCount = calleeSymbol.Parameters.Count(p => !p.IsOptional && !p.IsParamArray);
                bool hasParamArray = calleeSymbol.Parameters.Any(p => p.IsParamArray);
                int totalParams = calleeSymbol.Parameters.Count;

                // What T means in this call: the receiver's type arguments (`b.Put(1)` on a
                // Box(Of Integer)) and the call's own (`Same(Of Dog)(d)`). An argument is checked
                // against those. What an UNWRITTEN type argument is can only be read off the
                // arguments, as they are visited, so it types the result and checks nothing.
                var typeArguments = CallTypeArguments(node, calleeSymbol);
                var inferred = new Dictionary<string, TypeInfo>(StringComparer.OrdinalIgnoreCase);
                var open = calleeSymbol.GenericParameters
                    .Select(p => p.Name).Where(name => !typeArguments.ContainsKey(name))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                // Check argument count
                bool validArgCount = node.Arguments.Count >= requiredCount &&
                                     (hasParamArray || node.Arguments.Count <= totalParams);

                if (!validArgCount)
                {
                    var signature = FormatFunctionSignature(calleeSymbol);
                    if (hasParamArray)
                    {
                        Error($"Function '{calleeSymbol.Name}' requires at least {requiredCount} argument(s), got {node.Arguments.Count}. Expected: {signature}",
                              node.Line, node.Column);
                    }
                    else if (requiredCount == totalParams)
                    {
                        Error($"Function '{calleeSymbol.Name}' expects {totalParams} argument(s), got {node.Arguments.Count}. Expected: {signature}",
                              node.Line, node.Column);
                    }
                    else
                    {
                        Error($"Function '{calleeSymbol.Name}' expects {requiredCount} to {totalParams} argument(s), got {node.Arguments.Count}. Expected: {signature}",
                              node.Line, node.Column);
                    }
                }
                else
                {
                    // Check argument types
                    for (int i = 0; i < node.Arguments.Count; i++)
                    {
                        // Resolve the parameter type BEFORE visiting the argument so that
                        // an untyped lambda argument can infer its parameter types from
                        // a Func/Action-typed parameter (target-typing)
                        TypeInfo paramType = null;
                        if (i < calleeSymbol.Parameters.Count)
                        {
                            var param = calleeSymbol.Parameters[i];
                            if (param.IsParamArray)
                            {
                                // ParamArray element type (array element type)
                                paramType = param.Type?.ElementType ?? param.Type;
                            }
                            else
                            {
                                paramType = param.Type;
                            }
                        }
                        else if (hasParamArray)
                        {
                            // Extra args go to ParamArray - use element type
                            var paramArrayParam = calleeSymbol.Parameters.Last();
                            paramType = paramArrayParam.Type?.ElementType ?? paramArrayParam.Type;
                        }

                        var declaredParamType = paramType;
                        paramType = paramType?.Substitute(typeArguments);

                        VisitArgumentWithLambdaTarget(node.Arguments[i], paramType);
                        if (open.Count > 0)
                            InferTypeArguments(declaredParamType, GetNodeType(node.Arguments[i]), open, inferred);
                        // Spec 6.1: an argument to a Decimal parameter is a
                        // Decimal context — the literal converts from its text.
                        TryRetypeLiteralToDecimal(node.Arguments[i], paramType);
                        var argType = GetNodeType(node.Arguments[i]);

                        // VB: the ONE argument in a ParamArray's slot may be an array, and then it
                        // IS the ParamArray (`Sum(arr)`), not its first element. It was checked
                        // against the ELEMENT type and refused as "cannot convert Integer[] to
                        // Integer". IRBuilder.IsParamArrayPassedWhole makes the same call.
                        if (hasParamArray && i == totalParams - 1 && node.Arguments.Count == totalParams
                            && argType?.Kind == TypeKind.Array)
                        {
                            paramType = calleeSymbol.Parameters[totalParams - 1].Type?.Substitute(typeArguments) ?? paramType;
                        }

                        if (paramType == null)
                        {
                            continue;
                        }

                        // BC30439 at the call: `Take(300)` against `v As Byte` was CS1503 on C#,
                        // 300 on JavaScript and 44 on C++. Named by POSITION rather than by the
                        // parameter, because a ParamArray tail has no per-argument name.
                        CheckConstantFitsNumericTarget(
                            node.Arguments[i], paramType, $"argument {i + 1}",
                            node.Line, node.Column);

                        // Allow any type when the parameter is a type parameter (generics)
                        if (paramType?.Kind == TypeKind.TypeParameter || argType?.Kind == TypeKind.TypeParameter
                            || (open.Count > 0 && MentionsTypeParameter(paramType)))
                        {
                            // Type checking deferred to instantiation time
                            continue;
                        }

                        if (JudgeNothingConversion(node.Arguments[i], paramType))
                        {
                            continue;   // `Take(Nothing)`, `obj.M(Nothing)` (#173)
                        }

                        // #184: a Char into a ByRef String stays refused — the value would be copied
                        // BACK String → Char, a narrowing (VB's BC32029 under Option Strict On), and
                        // a ByRef argument is passed as the variable itself, never a converted copy.
                        if (argType != null && paramType != null
                            && calleeSymbol.Parameters[Math.Min(i, totalParams - 1)].AlsoAccepts?.IsAssignableFrom(argType) != true
                            && (!paramType.IsAssignableFrom(argType)
                                || (i < calleeSymbol.Parameters.Count && calleeSymbol.Parameters[i].IsByRef
                                    && TypeInfo.IsCharToStringWidening(argType, paramType))))
                        {
                            Error($"Argument {i + 1}: cannot convert from '{argType}' to '{paramType}'" +
                                  WithDelegateValueHint(argType, paramType),
                                  node.Arguments[i].Line, node.Arguments[i].Column);
                        }
                    }
                }

                foreach (var pair in inferred)
                    if (pair.Value != null) typeArguments[pair.Key] = pair.Value;
                SetNodeType(node, calleeSymbol.ReturnType?.Substitute(typeArguments) ?? _typeManager.VoidType);

                _callTypeArguments.Remove(node);
                if (calleeSymbol.GenericParameters.Count > 0
                    && calleeSymbol.GenericParameters.All(p => typeArguments.ContainsKey(p.Name)))
                    _callTypeArguments[node] = calleeSymbol.GenericParameters.Select(p => typeArguments[p.Name]).ToList();
            }
            else
            {
                // Process arguments anyway
                foreach (var arg in node.Arguments)
                {
                    VisitArgumentWithLambdaTarget(arg, ListLambdaTarget(node.Callee, arg));
                }

                // P2a-2 Task 4 (§6.5's argument side): the callee visit above ran
                // ProbeNetMemberAccess; if it RESOLVED the receiver, judge the whole invocation
                // — real overload resolution over the now-typed arguments. The winner replaces
                // the name-only annotation (and is recorded EXACT for the Task-7a lowering).
                if (node.Callee is MemberAccessExpressionNode netCallee)
                {
                    ProbeNetInvocation(node, netCallee);

                    // Task 7a: type the CALL from the winner's return type when the probe
                    // resolved it exactly — `Dim ok = r.IsMatch("x")` types Boolean instead of
                    // the flip's documented Object-degrade. Unrepresentable returns (arbitrary
                    // handle types outside the registry) keep the legacy typing; the lowering
                    // refuses those shapes rather than emitting unsound C++. NATIVE PATH ONLY
                    // (§6.3's preservation row): on the C# path a retyped inferred local could
                    // break a valid program that reassigns it — the spec's dated
                    // ConfigureTypeRegistry correction records exactly this failure class.
                    if (_netNativeBackend
                        && _netAnnotations.ResolvedMembers.TryGetValue(netCallee, out var netCall)
                        && netCall.Exact
                        && netCall.Member.Kind == NetMemberCategory.Method
                        && NetMemberResultTypeInfo(netCall.Member) is { } netResultType)
                    {
                        SetNodeType(node, netResultType);
                        return;
                    }
                }

                // For method calls on .NET types, use the type we computed for the member access
                // (which is the method's return type)
                if (node.Callee is MemberAccessExpressionNode && calleeType != null &&
                    calleeType != _typeManager.ObjectType)
                {
                    SetNodeType(node, calleeType);
                }
                else
                {
                    SetNodeType(node, _typeManager.ObjectType);
                }
            }
        }

        /// <summary>The type argument of each of the callee's own type parameters, written or read off
        /// the arguments, for the calls where all are known. C++ has to be told: it deduces nothing
        /// from a string literal (a <c>const char*</c>) or a lambda.</summary>
        private readonly Dictionary<CallExpressionNode, List<TypeInfo>> _callTypeArguments =
            new Dictionary<CallExpressionNode, List<TypeInfo>>(ReferenceEqualityComparer.Instance);

        internal IReadOnlyList<TypeInfo> TypeArgumentsOf(CallExpressionNode call) =>
            _callTypeArguments.TryGetValue(call, out var arguments) ? arguments : Array.Empty<TypeInfo>();

        /// <summary>The type arguments a call is made with, by type parameter name; empty for a call that has none.</summary>
        private Dictionary<string, TypeInfo> CallTypeArguments(CallExpressionNode node, Symbol callee)
        {
            var map = node.Callee is MemberAccessExpressionNode member
                ? GetNodeType(member.Object)?.TypeArgumentMap()
                : null;
            map ??= new Dictionary<string, TypeInfo>(StringComparer.OrdinalIgnoreCase);

            // A method's own T hides its class's, so it is written second.
            foreach (var parameter in callee.GenericParameters)
                map.Remove(parameter.Name);
            if (node.GenericArguments is { Count: > 0 } written && written.Count == callee.GenericParameters.Count)
            {
                for (var i = 0; i < written.Count; i++)
                    map[callee.GenericParameters[i].Name] = ResolveTypeReference(written[i]);
            }
            return map;
        }

        /// <summary>
        /// Reads type arguments off an argument: <c>T</c> against an Integer makes T Integer,
        /// <c>List(Of T)</c> against a List(Of Dog) makes it Dog. Two arguments that disagree make it
        /// the one the other converts to (<c>Max(1, 2.5)</c> is Double), and leave it unknown when
        /// neither does (null in <paramref name="inferred"/>) — the target compiler picks the common
        /// type by its own rules — and so does an argument whose own type is not known.
        /// </summary>
        private void InferTypeArguments(TypeInfo declared, TypeInfo actual, HashSet<string> open,
            Dictionary<string, TypeInfo> inferred, int depth = 0)
        {
            if (declared == null || actual == null || depth > 8) return;

            if (declared.Kind == TypeKind.TypeParameter)
            {
                if (!open.Contains(declared.Name)) return;
                var known = actual.Name is not ("Object" or "Nothing" or "Void") && actual.Kind != TypeKind.Void;
                if (!inferred.TryGetValue(declared.Name, out var earlier))
                    inferred[declared.Name] = known ? actual : null;
                else if (!known || earlier == null)
                    inferred[declared.Name] = null;
                else if (!earlier.Equals(actual))
                    inferred[declared.Name] = WidensTo(actual, earlier) ? earlier
                        : WidensTo(earlier, actual) ? actual : null;
                return;
            }

            InferTypeArguments(declared.ElementType, actual.ElementType, open, inferred, depth + 1);
            if (declared.GenericArguments.Count == actual.GenericArguments.Count)
            {
                for (var i = 0; i < declared.GenericArguments.Count; i++)
                    InferTypeArguments(declared.GenericArguments[i], actual.GenericArguments[i], open, inferred, depth + 1);
            }
        }

        /// <summary>
        /// What a lambda handed to one of List's own methods takes and returns, so its parameters
        /// need no types: <c>l.Sort(Function(a, b) b - a)</c>. Null for anything else.
        /// </summary>
        private TypeInfo ListLambdaTarget(ExpressionNode callee, ExpressionNode argument)
        {
            if (argument is not LambdaExpressionNode lambda
                || callee is not MemberAccessExpressionNode member
                || GetNodeType(member.Object) is not { Name: var receiver, GenericArguments: { Count: 1 } element }
                || !string.Equals(receiver, "List", StringComparison.OrdinalIgnoreCase))
                return null;

            var (arity, result) = member.MemberName.ToLowerInvariant() switch
            {
                "sort" => (2, _typeManager.IntegerType),
                "find" or "findall" or "findindex" or "findlast" or "findlastindex"
                    or "exists" or "removeall" or "trueforall" => (1, _typeManager.BooleanType),
                "foreach" => (1, null),
                _ => (0, (TypeInfo)null)
            };
            if (arity == 0 || lambda.Parameters.Count != arity) return null;

            var target = new TypeInfo(result == null ? "Action" : "Func", TypeKind.Delegate);
            for (var i = 0; i < arity; i++) target.GenericArguments.Add(element[0]);
            if (result != null) target.GenericArguments.Add(result);
            return target;
        }

        public void Visit(ArrayAccessExpressionNode node)
        {
            node.Array.Accept(this);
            var arrayType = GetNodeType(node.Array);

            if (arrayType == null)
            {
                SetNodeType(node, _typeManager.ObjectType);
                return;
            }

            // Check indices
            foreach (var index in node.Indices)
            {
                index.Accept(this);
            }

            // ⛔ The parser folds chained brackets into ONE index list — `a[i][j]` arrives as
            // `a[i, j]`, which is right for a RANK-2 array (C-style `grid[1][2]`) and wrong for
            // anything that takes fewer indices: `lst[0][3]` over a List(Of Integer()) became
            // `lst[0, 3]` (CS1501 on C#). Split off the indices the base actually takes and
            // index the result with the rest — `(lst[0])[3]`. The base and every index are
            // already analysed above, so the split re-visits nothing.
            while (arrayType != null && IndicesTakenBy(arrayType) is int takes && takes > 0 && node.Indices.Count > takes)
            {
                var inner = new ArrayAccessExpressionNode(node.Line, node.Column) { Array = node.Array };
                inner.Indices.AddRange(node.Indices.Take(takes));
                SetNodeType(inner, ElementTypeOfIndexing(arrayType));
                node.Array = inner;
                node.Indices = node.Indices.Skip(takes).ToList();
                arrayType = GetNodeType(inner);
            }

            // Handle actual arrays
            if (arrayType.Kind == TypeKind.Array)
            {
                // Validate integer indices for arrays
                foreach (var index in node.Indices)
                {
                    var indexType = GetNodeType(index);
                    if (indexType != null && !indexType.IsIntegral())
                    {
                        Error($"Array index must be an integer type, got '{indexType}'",
                              index.Line, index.Column);
                    }
                }

                if (node.Indices.Count != arrayType.ArrayRank)
                {
                    Error($"Array expects {arrayType.ArrayRank} indices, got {node.Indices.Count}",
                          node.Line, node.Column);
                }

                SetNodeType(node, arrayType.ElementType ?? _typeManager.ObjectType);
                return;
            }

            // Allow indexing on .NET collection types (List, Dictionary, etc.)
            // These have indexers that the C# compiler will validate
            if (IsNetType(arrayType.Name) || IsIndexableNetType(arrayType.Name))
            {
                // For generic types like List<String>, try to infer the element type
                if (arrayType.GenericArguments != null && arrayType.GenericArguments.Count > 0)
                {
                    // List<T> returns T, Dictionary<K,V> returns V
                    var elementType = arrayType.GenericArguments[arrayType.GenericArguments.Count - 1];
                    SetNodeType(node, elementType);
                }
                else
                {
                    SetNodeType(node, _typeManager.ObjectType);
                }
                return;
            }

            // Not an array or known indexable type
            Error($"Cannot index non-array type '{arrayType}'", node.Line, node.Column);
            SetNodeType(node, _typeManager.ObjectType);
        }

        /// <summary>
        /// How many indices one bracket pair over <paramref name="type"/> takes: an array's rank,
        /// one for an indexable collection, or null when the type is not indexable here (the
        /// caller then reports it as written).
        /// </summary>
        private int? IndicesTakenBy(TypeInfo type)
        {
            if (type.Kind == TypeKind.Array) return Math.Max(1, type.ArrayRank);
            if (IsNetType(type.Name) || IsIndexableNetType(type.Name)) return 1;
            return null;
        }

        /// <summary>What one index into <paramref name="type"/> yields — the same answers <see cref="Visit(ArrayAccessExpressionNode)"/> gives.</summary>
        private TypeInfo ElementTypeOfIndexing(TypeInfo type)
        {
            if (type.Kind == TypeKind.Array) return type.ElementType ?? _typeManager.ObjectType;
            if (type.GenericArguments != null && type.GenericArguments.Count > 0)
                return type.GenericArguments[type.GenericArguments.Count - 1];
            return _typeManager.ObjectType;
        }

        /// <summary>
        /// Check if a type name is a known .NET collection type that supports indexing
        /// </summary>
        private bool IsIndexableNetType(string typeName)
        {
            // Extract base type name (handle generics like "List<String>" -> "List")
            var baseName = typeName;
            var genericStart = typeName.IndexOf('<');
            if (genericStart > 0)
                baseName = typeName.Substring(0, genericStart);

            // Also handle VB-style generics "List(Of String)" -> "List"
            var ofIndex = typeName.IndexOf("(Of", StringComparison.OrdinalIgnoreCase);
            if (ofIndex > 0)
                baseName = typeName.Substring(0, ofIndex).Trim();

            return baseName switch
            {
                "List" => true,
                "Dictionary" => true,
                "ArrayList" => true,
                "Hashtable" => true,
                "SortedList" => true,
                "SortedDictionary" => true,
                "Collection" => true,
                "ObservableCollection" => true,
                "IList" => true,
                "IDictionary" => true,
                "ICollection" => true,
                _ => false
            };
        }

        /// <summary>
        /// The LINQ method-syntax operator names a direct call lowers as a query (#224):
        /// <c>receiver.Select(Function(x) ...)</c> and friends. Shared with the IR builder,
        /// which recognizes the same call shape by the analyzer's result type.
        /// </summary>
        internal static readonly HashSet<string> LinqMethodSyntaxOperators =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Select", "Where", "OrderBy", "OrderByDescending", "Take", "Skip", "Distinct",
            };

        /// <summary>
        /// The element a LINQ method-syntax call can iterate/project from: a generic sequence
        /// (List, IEnumerable — the query result type — and the collection interfaces) or a
        /// one-dimensional array. Null-returning (unlike
        /// <see cref="GetGenericCollectionElementType"/>, whose Object fallback cannot say
        /// "this is not a sequence").
        /// </summary>
        private static bool TrySequenceElementType(TypeInfo type, out TypeInfo element)
        {
            element = null;
            if (type == null) return false;
            if (type.Kind == TypeKind.Array)
            {
                element = type.ElementType;
                return element != null;
            }
            if (type.GenericArguments == null || type.GenericArguments.Count == 0) return false;

            var baseName = type.Name;
            var tick = baseName.IndexOf('`');
            if (tick > 0) baseName = baseName.Substring(0, tick);
            switch (baseName)
            {
                case "List":
                case "IEnumerable":
                case "Collection":
                case "ObservableCollection":
                case "ICollection":
                case "IList":
                    element = type.GenericArguments[0];
                    return true;
                case "Dictionary":
                case "SortedDictionary":
                case "IDictionary":
                case "SortedList":
                    if (type.GenericArguments.Count >= 2)
                    {
                        element = type.GenericArguments[1];
                        return true;
                    }
                    return false;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Check if a TypeInfo represents an indexable generic collection
        /// </summary>
        private bool IsIndexableGenericType(TypeInfo type)
        {
            if (type == null)
                return false;

            // Check if it has generic arguments (indicates it's a generic type)
            if (type.GenericArguments == null || type.GenericArguments.Count == 0)
                return false;

            // Check the base type name
            var baseName = type.Name;
            var tickIndex = baseName.IndexOf('`');
            if (tickIndex > 0)
                baseName = baseName.Substring(0, tickIndex);

            return baseName switch
            {
                "List" => true,
                "Dictionary" => true,
                "SortedList" => true,
                "SortedDictionary" => true,
                "Collection" => true,
                "ObservableCollection" => true,
                "IList" => true,
                "IDictionary" => true,
                _ => false
            };
        }

        /// <summary>
        /// Get the element/value type for a generic collection indexer
        /// </summary>
        private TypeInfo GetGenericCollectionElementType(TypeInfo type)
        {
            if (type == null || type.GenericArguments == null || type.GenericArguments.Count == 0)
                return _typeManager.ObjectType;

            var baseName = type.Name;
            var tickIndex = baseName.IndexOf('`');
            if (tickIndex > 0)
                baseName = baseName.Substring(0, tickIndex);

            // For Dictionary<TKey, TValue>, return the value type (second generic arg)
            if (baseName == "Dictionary" || baseName == "SortedDictionary" ||
                baseName == "IDictionary" || baseName == "SortedList")
            {
                if (type.GenericArguments.Count >= 2)
                    return type.GenericArguments[1];
            }

            // For List<T>, Collection<T>, etc., return the element type (first generic arg)
            return type.GenericArguments[0];
        }

        /// <summary>
        /// The base constructor an IMPLICIT base call binds to — the one a derived class gets when
        /// it writes no <c>MyBase.New(…)</c> — or null when the base declares constructors and none
        /// of them can be called with no arguments.
        ///
        /// <para>⚠ <c>null</c> means two different things, so callers must check
        /// <paramref name="baseRequiresArguments"/>: a base with NO constructors at all is
        /// perfectly constructible (it gets the implicit default), while a base whose every
        /// constructor needs an argument is the error case.</para>
        ///
        /// <para>⚠ It reuses <see cref="ResolveConstructor"/> so that "callable with no arguments"
        /// means exactly what it means at a <c>New</c> site — an all-<c>Optional</c> constructor
        /// counts, because its defaults fill. Asking the question a second way here is how the two
        /// would come to disagree about the same program.</para>
        /// </summary>
        private static Symbol ResolveImplicitBaseConstructor(TypeInfo baseType, out bool baseRequiresArguments)
        {
            baseRequiresArguments = false;
            if (baseType?.Members == null) return null;

            var declaresAny = baseType.Members.Keys.Any(k => k.StartsWith(".ctor"));
            if (!declaresAny) return null;

            var zeroArg = ResolveConstructor(baseType, 0);
            baseRequiresArguments = zeroArg == null;
            return zeroArg;
        }

        /// <summary>
        /// The constructor of <paramref name="type"/> a call with <paramref name="argumentCount"/>
        /// arguments binds to, allowing trailing <c>Optional</c> parameters to be omitted.
        ///
        /// <para>⛔ Constructors are keyed by ARITY in <c>TypeInfo.Members</c> — <c>.ctor1</c>,
        /// <c>.ctor2</c> — so an exact-key lookup is why an omitted Optional was refused outright:
        /// <c>New Box(4)</c> against <c>Sub New(a As Integer, Optional b As Integer = 5)</c> asked
        /// for <c>.ctor1</c>, which does not exist, and got "No constructor for 'Box' takes 1
        /// argument(s)". The same key shape refused <c>New Box()</c> against an all-Optional
        /// constructor and <c>MyBase.New(7)</c> against an Optional base constructor.</para>
        ///
        /// <para>⚠ ONE rule for all three sites rather than three copies: they disagreeing about
        /// which constructor a call binds to is exactly the bug class the arity key already
        /// produced. An EXACT arity always wins, so nothing that resolved before resolves
        /// differently now; only when no exact key exists does this look for the unique longer
        /// constructor whose extra trailing parameters are ALL Optional.</para>
        ///
        /// <para>⚠ Ambiguity answers null and leaves the caller's existing error in place — two
        /// candidates mean the language would have to pick, and picking silently is worse than the
        /// diagnostic that exists today.</para>
        ///
        /// <para>⚠ This can only see constructors already registered, which is why
        /// <see cref="RegisterConstructorSignature"/> exists: pass 1 writes <c>.ctorN</c> before any
        /// body is analyzed. Without it, a class declared AFTER the code using it had no
        /// <c>.ctor</c> key here and every constructor check was skipped SILENTLY —
        /// <c>hasAnyConstructor</c> is false with no key, so not even an error.</para>
        /// </summary>
        /// <summary>
        /// The type argument <paramref name="index"/> of <paramref name="argumentCount"/> must convert
        /// to: its parameter's type, or — in a trailing ParamArray's slot — the array's ELEMENT
        /// type, unless the argument is one array passed alone as the whole ParamArray. Null past
        /// the end of a callee that has no ParamArray (the arity check reports that). The call path
        /// in Visit(CallExpressionNode) applies the same rule inline.
        /// </summary>
        private static TypeInfo ArgumentTargetType(Symbol callee, int index, int argumentCount, TypeInfo argumentType)
        {
            var parameters = callee?.Parameters;
            if (parameters == null || parameters.Count == 0) return null;

            var last = parameters[^1];
            if (!last.IsParamArray)
                return index < parameters.Count ? parameters[index].Type : null;

            var slot = parameters.Count - 1;
            if (index < slot) return parameters[index].Type;
            if (index == slot && argumentCount == parameters.Count && argumentType?.Kind == TypeKind.Array)
                return last.Type;
            return last.Type?.ElementType ?? last.Type;
        }

        private static Symbol ResolveConstructor(TypeInfo type, int argumentCount)
        {
            if (type?.Members == null || argumentCount < 0) return null;

            if (type.Members.TryGetValue($".ctor{argumentCount}", out var exact)) return exact;

            Symbol found = null;
            foreach (var entry in type.Members)
            {
                if (!entry.Key.StartsWith(".ctor")) continue;
                if (!int.TryParse(entry.Key.Substring(5), out var arity)) continue;

                var parameters = entry.Value?.Parameters;
                if (parameters == null || parameters.Count != arity) continue;

                // A trailing ParamArray takes any number of arguments, none included:
                // `New Bag("x", "y", "z")` and `New Bag()` against `Sub New(ParamArray names() As
                // String)` asked for .ctor3 / .ctor0 and were refused. The arguments are packed
                // into the array by IRBuilder.PackParamArrayArguments.
                if (arity > 0 && parameters[arity - 1].IsParamArray && argumentCount >= arity - 1)
                {
                    if (found != null) return null;   // two candidates — do not guess
                    found = entry.Value;
                    continue;
                }

                if (arity <= argumentCount) continue;

                var fillable = true;
                for (var i = argumentCount; i < parameters.Count; i++)
                {
                    if (parameters[i].IsOptional) continue;
                    fillable = false;
                    break;
                }
                if (!fillable) continue;

                if (found != null) return null;   // two candidates — do not guess
                found = entry.Value;
            }

            return found;
        }

        /// <summary>
        /// Whether <paramref name="node"/> binds to a declared <c>Sub New</c> of <paramref name="type"/>:
        /// always for a Class; for a Structure (#230) only WITH arguments. A Structure always has
        /// its parameterless constructor — the one that zeroes it, which VB forbids declaring
        /// (BC30629) — so <c>New P()</c> is that one, never a declared constructor whose parameters
        /// are all Optional, and never "no constructor takes 0 arguments". A fields-only Structure
        /// declares no constructor at all, so nothing binds and its <c>New P()</c> is unchanged.
        /// </summary>
        private static bool BindsDeclaredConstructor(TypeInfo type, NewExpressionNode node) =>
            type != null && type.Members != null
            && (type.Kind == TypeKind.Class || (type.Kind == TypeKind.Structure && node.Arguments.Count > 0));

        public void Visit(NewExpressionNode node)
        {
            var type = ResolveTypeReference(node.Type);

            // Validate: cannot instantiate abstract classes
            if (type != null && type.IsAbstract)
            {
                Error($"Cannot create an instance of abstract class '{type.Name}'", node.Line, node.Column);
            }

            // ⛔ Nor an EXTERN class. Nothing is emitted for it, so there is no constructor to
            // call — left alone this reaches the browser as "Element is not a constructor", a
            // runtime error from a build that reported success. An extern value is OBTAINED
            // from the runtime (a call that returns one, or a javascript{ } block), never built.
            if (type != null && type.IsExtern)
            {
                Error($"Cannot create an instance of Extern Class '{type.Name}' — it declares a " +
                      "type that already exists in the target runtime, so BasicLang emits no " +
                      "constructor for it. Obtain one from the runtime instead (a function that " +
                      "returns one, or a javascript{ } block).", node.Line, node.Column);
            }

            // Analyze arguments first to get their types. A lambda or AddressOf argument is
            // target-typed by its constructor parameter, exactly as a call argument is (#187) —
            // ResolveConstructor needs only the argument COUNT, so the constructor is known here.
            var targetConstructor = BindsDeclaredConstructor(type, node)
                ? ResolveConstructor(type, node.Arguments.Count)
                : null;
            var classTypeArguments = type?.TypeArgumentMap();
            var argTypes = new List<TypeInfo>();
            for (int i = 0; i < node.Arguments.Count; i++)
            {
                var arg = node.Arguments[i];
                VisitWithDelegateTarget(arg, ArgumentTargetType(targetConstructor, i, node.Arguments.Count, null)
                    ?.Substitute(classTypeArguments));
                var argType = GetNodeType(arg);
                argTypes.Add(argType ?? _typeManager.ObjectType);
            }

            // Validate constructor arguments for user-defined types
            if (BindsDeclaredConstructor(type, node))
            {
                var ctorSymbol = ResolveConstructor(type, node.Arguments.Count);
                if (ctorSymbol != null)
                {
                    _constructorBindings[node] = ctorSymbol;

                    // Validate argument types
                    if (ctorSymbol.Parameters != null)
                    {
                        for (int i = 0; i < argTypes.Count; i++)
                        {
                            var expectedType = ArgumentTargetType(ctorSymbol, i, argTypes.Count, argTypes[i])
                                ?.Substitute(classTypeArguments);
                            if (expectedType == null) continue;
                            // Spec 6.1: a constructor argument to a Decimal
                            // parameter is a Decimal context — same rule as the
                            // function-call path.
                            if (TryRetypeLiteralToDecimal(node.Arguments[i], expectedType))
                                argTypes[i] = GetNodeType(node.Arguments[i]);
                            if (JudgeNothingConversion(node.Arguments[i], expectedType))
                                continue;   // `New H(Nothing)` (#173)
                            var actualType = argTypes[i];
                            if (expectedType != null && actualType != null && !expectedType.IsAssignableFrom(actualType))
                            {
                                Error($"Argument {i + 1} of type '{actualType.Name}' is not compatible with parameter '{ctorSymbol.Parameters[Math.Min(i, ctorSymbol.Parameters.Count - 1)].Name}' of type '{expectedType.Name}'" +
                                    WithDelegateValueHint(actualType, expectedType),
                                    node.Arguments[i].Line, node.Arguments[i].Column);
                            }
                        }
                    }
                }
                else
                {
                    // Check if there's any constructor defined for this class
                    var hasAnyConstructor = type.Members.Keys.Any(k => k.StartsWith(".ctor"));
                    if (hasAnyConstructor)
                    {
                        // User-defined class with constructors - validate argument count
                        var availableCtors = type.Members.Keys
                            .Where(k => k.StartsWith(".ctor"))
                            .Select(k => int.TryParse(k.Substring(5), out var n) ? n : 0)
                            .OrderBy(x => x)
                            .ToList();
                        var ctorList = string.Join(", ", availableCtors.Select(n => n == 0 ? "no arguments" : $"{n} argument(s)"));
                        Error($"No constructor for '{type.Name}' takes {node.Arguments.Count} argument(s). Available constructors take: {ctorList}",
                            node.Line, node.Column);
                    }
                }
            }

            // P2a-2 Task 5, Flag 2: a .NET construction inside a generic body is BL6024
            // (native path only) — the checker rejection that used to cover it left with
            // the registry flip. The resolved TypeInfo carries name + generic arity; a
            // null type (unresolved) is the type-reference probe's BL6016, not ours.
            ProbeNetConstructorInGenericBody(type, node.Line, node.Column);

            // P2a-2 Task 7a: strict constructor resolution — the winner is recorded EXACT so
            // IRNewObject lowers to the ctor proxy.
            ProbeNetConstruction(node, type);

            SetNodeType(node, type);
        }

        /// <summary>
        /// #123 — <c>If(condition, whenTrue, whenFalse)</c>. The condition is judged as an If
        /// statement's is (a warning when it is not Boolean). The result type is VB's: the DOMINANT
        /// type of the two operands, by the same rule a multi-line lambda's returns use
        /// (<see cref="DominantReturnType"/> — the operand type the other one widens to, Object
        /// when neither widens); a <c>Nothing</c> operand is not a candidate, so it takes the
        /// other operand's type, as any <c>= Nothing</c> does (#186: a null reference, or a value
        /// type's default — the IR coerces both operands to the result type, so
        /// <c>If(c, 1, Nothing)</c> is 0 when c is False, as vbc gives).
        /// </summary>
        public void Visit(ConditionalExpressionNode node)
        {
            node.Condition.Accept(this);
            var conditionType = GetNodeType(node.Condition);
            if (conditionType != null && !conditionType.Equals(_typeManager.BooleanType))
            {
                Warning($"If() condition should be Boolean, got '{conditionType}'",
                        node.Condition.Line, node.Condition.Column);
            }

            node.WhenTrue.Accept(this);
            node.WhenFalse.Accept(this);

            var candidates = new List<TypeInfo>();
            foreach (var operand in new[] { node.WhenTrue, node.WhenFalse })
            {
                if (IsNothingLiteral(operand)) continue;
                var operandType = GetNodeType(operand);
                if (operandType != null && operandType.Kind == TypeKind.Void)
                {
                    Error("An operand of If() does not produce a value", operand.Line, operand.Column);
                    continue;
                }
                candidates.Add(operandType);
            }

            var resultType = candidates.Count == 0 ? _typeManager.ObjectType : DominantReturnType(candidates);

            SetNodeType(node, resultType);
        }

        public void Visit(CastExpressionNode node)
        {
            node.Expression.Accept(this);
            var targetType = ResolveTypeReference(node.TargetType);

            if (node.IsTypeOfTest)
            {
                CheckTypeOfTest(node, targetType);
                SetNodeType(node, targetType);
                return;
            }

            // TryCast maps to C# 'as', which requires a reference target type
            if (node.IsTryCast && targetType != null &&
                (targetType.IsNumeric() || targetType.Name == "Boolean" || targetType.Name == "Char"))
            {
                Error($"'TryCast' target type must be a reference type, but '{targetType.Name}' is a value type. Use CType(value, {targetType.Name}) instead",
                      node.Line, node.Column);
            }

            RejectImpossibleConversion(node, targetType);

            SetNodeType(node, targetType);
        }

        /// <summary>
        /// <c>TypeOf x Is T</c> (#197), which the parser desugars to a flagged TryCast. Each
        /// refusal names its fix:
        /// <list type="bullet">
        /// <item>T must be a class or an interface — a value-type T (VB allows <c>TypeOf o Is
        /// Integer</c> on an Object) is not supported: the TryCast it lowers to has no value
        /// form;</item>
        /// <item>x must be a reference — a value never changes type;</item>
        /// <item>two unrelated classes can never match (VB BC31430) — and C# refuses the
        /// <c>as</c> outright (CS0039).</item>
        /// </list>
        /// </summary>
        private void CheckTypeOfTest(CastExpressionNode node, TypeInfo targetType)
        {
            var sourceType = GetNodeType(node.Expression);
            if (targetType == null || sourceType == null) return;

            static bool IsClassOrInterface(TypeInfo t) =>
                (t.Kind == TypeKind.Class || t.Kind == TypeKind.Interface)
                && !t.IsNumeric() && t.Name != "Boolean" && t.Name != "Char" && t.Name != "String";

            if (!IsClassOrInterface(targetType) || targetType.Name == "Object")
            {
                Error($"'TypeOf … Is {targetType.Name}' is not supported: the type must be a class " +
                      "or an interface", node.Line, node.Column);
                return;
            }

            var sourceIsReference = IsClassOrInterface(sourceType) || sourceType.Name == "Object"
                || sourceType.Kind is TypeKind.TypeParameter or TypeKind.Foreign;
            if (!sourceIsReference)
            {
                Error($"'TypeOf' needs a reference, but the expression has type '{sourceType.Name}', " +
                      "which is a value and never changes type", node.Line, node.Column);
                return;
            }

            // BC31430: two CLASSES neither of which derives from the other. Walked by declared
            // `Inherits` name (DeclaringClassesOf), so a class declared below the test is judged
            // on its real ancestry.
            if (sourceType.Kind == TypeKind.Class && targetType.Kind == TypeKind.Class
                && sourceType.Name != "Object"
                && _typeManager.GetType(sourceType.Name) != null && _typeManager.GetType(targetType.Name) != null
                && !DeclaringClassesOf(sourceType).Contains(targetType.Name, StringComparer.OrdinalIgnoreCase)
                && !DeclaringClassesOf(targetType).Contains(sourceType.Name, StringComparer.OrdinalIgnoreCase)
                && !targetType.IsAssignableFrom(sourceType) && !sourceType.IsAssignableFrom(targetType))
            {
                Error($"Expression of type '{sourceType.Name}' can never be of type '{targetType.Name}': " +
                      "neither class derives from the other", node.Line, node.Column);
            }
        }

        /// <summary>
        /// A <c>ReDim</c>'s value (see <see cref="ArrayResizeExpressionNode"/>). The array must
        /// already be a one-dimensional array variable, the size an integer, and an
        /// <c>As Type</c> must name the element type it already has: ReDim resizes, it does not
        /// retype. The node takes the array's own type, so the assignment it sits in type-checks
        /// as array-to-same-array.
        /// </summary>
        public void Visit(ArrayResizeExpressionNode node)
        {
            // Task #178: only `ReDim Preserve` READS the old array; a plain ReDim replaces it, so
            // its array is not a read and a WriteOnly array property may be ReDim'd (VB accepts).
            // The store itself is judged on the assignment target the parser built.
            if (node.Preserve)
            {
                node.Array.Accept(this);
            }
            else
            {
                var outer = _pureWriteTarget;
                _pureWriteTarget = node.Array;
                try
                {
                    node.Array.Accept(this);
                }
                finally
                {
                    _pureWriteTarget = outer;
                }
            }
            node.Size.Accept(this);

            var arrayType = GetNodeType(node.Array);
            if (arrayType?.Kind != TypeKind.Array)
            {
                Error($"ReDim needs an array, but '{(node.Array as IdentifierExpressionNode)?.Name}' "
                      + $"{(arrayType == null ? "is not declared" : $"has type {arrayType.Name}")}. Declare it "
                      + "as an array first, for example Dim a[] As Integer.", node.Line, node.Column);
                SetNodeType(node, arrayType ?? _typeManager.ObjectType);
                return;
            }

            if (arrayType.ArrayRank > 1)
                Error($"ReDim resizes a one-dimensional array; this one has {arrayType.ArrayRank} dimensions.",
                      node.Line, node.Column);

            var sizeType = GetNodeType(node.Size);
            if (sizeType != null && !sizeType.IsIntegral())
                Error($"A ReDim size must be an integer, not {sizeType.Name}.", node.Size.Line, node.Size.Column);

            if (node.ElementType != null)
            {
                var declared = ResolveTypeReference(node.ElementType);
                if (declared != null && arrayType.ElementType != null
                    && !string.Equals(declared.Name, arrayType.ElementType.Name, StringComparison.OrdinalIgnoreCase))
                    Error($"ReDim cannot change the element type: the array holds {arrayType.ElementType.Name}, "
                          + $"not {declared.Name}.", node.Line, node.Column);
            }

            SetNodeType(node, arrayType);
        }

        /// <summary>
        /// Refuse a <c>CType</c>/<c>DirectCast</c> between categories that have no conversion
        /// in either direction — a reference and a scalar.
        ///
        /// <para>Nothing in this visitor read the SOURCE type, so a cast between ANY two types
        /// type-checked and the breakage surfaced downstream: <c>CS0030</c> from csc, an
        /// invalid <c>static_cast</c> from g++, or — for a Boolean target on the native
        /// backend — no error at all, because a handle type has an
        /// <c>explicit operator bool()</c> that the cast binds to as an exact match, silently
        /// yielding handle-truthiness instead of a value. That last row is why this check
        /// belongs in the front end rather than in the C++ capability checker: no
        /// "does the generated code compile" gate can catch a program that compiles and lies.
        /// It is also why this is not a C++ bug — the C# backend has the same hole.</para>
        ///
        /// <para>DELIBERATELY NOT REFUSED HERE:</para>
        /// <list type="bullet">
        /// <item><description><c>Object</c> in either position — the universal box, legal in
        /// VB both ways, and the type a .NET enum member takes on the C#-backend path, so
        /// refusing it would regress a currently-working program.</description></item>
        /// <item><description><b>BasicLang</b> enums — enum-to-integral is a real VB conversion.
        /// ⚠ MEASURED, and NOT what an earlier version of this comment claimed: a <b>.NET</b>
        /// enum never reaches this arm, because on the native path it types as a Class-kind
        /// handle rather than <c>TypeKind.Enum</c>. So <c>CType(FileMode.Open, Integer)</c> is
        /// refused by the reference/scalar rule below — and that is what CLOSED chip
        /// task_0c803e75, which was previously a GREEN build emitting
        /// <c>static_cast&lt;int32_t&gt;(NetRef)</c>. The C# leg is unaffected: there the same
        /// expression types as <c>Object</c>, takes the exemption above, and still emits
        /// <c>(int)(FileMode.Open)</c>. That leaves a deliberate and LOUD backend divergence
        /// instead of a silent miscompile; making the native side actually convert is a
        /// lowering change, not a change to this check.</description></item>
        /// <item><description><c>String</c> — real conversions exist in both directions.</description></item>
        /// <item><description>Unrelated class-to-class, which is also broken, but where
        /// inheritance, interfaces and generics make the judgement materially different.</description></item>
        /// </list>
        /// </summary>
        private void RejectImpossibleConversion(CastExpressionNode node, TypeInfo targetType)
        {
            var sourceType = GetNodeType(node.Expression);
            if (sourceType == null || targetType == null)
                return;

            if (sourceType.Name == "Object" || targetType.Name == "Object")
                return;
            if (sourceType.Kind == TypeKind.Enum || targetType.Kind == TypeKind.Enum)
                return;
            if (sourceType.Name == "String" || targetType.Name == "String")
                return;

            static bool IsScalar(TypeInfo t) =>
                t.IsNumeric() || t.Name == "Boolean" || t.Name == "Char";

            // ⛔ SCALAR-NESS WINS OVER Kind. Not every primitive is registered with a
            // primitive TypeKind — SByte reports Class — so keying purely on Kind refused
            // CType(sbyteValue, Integer), a perfectly ordinary widening. Anything numeric,
            // Boolean or Char is a value here no matter how its Kind was registered.
            static bool IsReference(TypeInfo t) =>
                (t.Kind == TypeKind.Class || t.Kind == TypeKind.Interface) && !IsScalar(t);

            // ⛔⛔ AN UNRESOLVABLE .NET TYPE IS NOT A JUDGEMENT THIS CHECK CAN MAKE.
            //
            // `ResolveTypeName` falls back to the permissive .NET branch only after the type
            // manager and the project-symbol channel have both declined the name, so a type that
            // is absent from _typeManager AND looks like a .NET name is one the analyzer has
            // never seen a declaration for. It registers as a Class-kind handle — which is why
            // `AnchorStyles` is not TypeKind.Enum and does not take the enum exemption above.
            //
            // MEASURED 2026-09-18 against csc: `btn.Anchor = (AnchorStyles)7;` is ACCEPTED, and
            // `btn.Anchor = 7` is rejected with CS0266. So `CType(7, AnchorStyles)` is both
            // correct and necessary, and refusing it here is the ONLY reason the form designer
            // could not emit a multi-edge `Anchor` — every stage downstream was already able to.
            var targetIsUnresolvedNet =
                _typeManager.GetType(targetType.Name) == null && IsNetType(targetType.Name);

            // ⛔ The reference→scalar arm is UNTOUCHED. It is what closed chip task_0c803e75 — a
            // GREEN build emitting `static_cast<int32_t>(NetRef)` — and its worst row is silent:
            // any reference cast to Boolean compiles AND RUNS on the C++ backend, binding to the
            // handle's `explicit operator bool()`. Loosening this direction would reopen that.
            if (IsReference(sourceType) && IsScalar(targetType))
            {
                Error($"Cannot convert '{sourceType.Name}' to '{targetType.Name}': no such " +
                      $"conversion exists",
                      node.Line, node.Column);
                return;
            }

            // ⚠ The native path stays protected without this check's help: CppCapabilityChecker
            // refuses unmapped .NET types outright, and records that refusal as permanent until a
            // .NET-surface design exists. So exempting this arm cannot put a .NET handle through
            // a `static_cast` on C++ — it only stops refusing what the C# backend already emits
            // correctly.
            if (IsScalar(sourceType) && IsReference(targetType) && !targetIsUnresolvedNet)
            {
                Error($"Cannot convert '{sourceType.Name}' to '{targetType.Name}': no such " +
                      $"conversion exists",
                      node.Line, node.Column);
            }
        }
    }
}