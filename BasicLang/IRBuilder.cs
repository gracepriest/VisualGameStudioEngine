using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using BasicLang.Compiler.AST;
using BasicLang.Compiler.SemanticAnalysis;

namespace BasicLang.Compiler.IR
{
    /// <summary>
    /// Builds IR from AST with SSA transformation
    /// </summary>
    public class IRBuilder : IASTVisitor
    {
        private readonly SemanticAnalyzer _semanticAnalyzer;
        private IRModule _module;
        private IRFunction _currentFunction;
        private int _lambdaCounter;
        private BasicBlock _currentBlock;
        private readonly Stack<LoopContext> _loopStack;
        private readonly Dictionary<string, Stack<IRVariable>> _variableVersions;
        private readonly Dictionary<string, IRVariable> _globalVariables;

        /// <summary>
        /// Module-level globals by OWNING MODULE and bare name, beside <see cref="_globalVariables"/>
        /// which keys by bare name alone and so can hold only one of two Modules' same-named
        /// globals. This is what a resolved module member reference binds through.
        /// </summary>
        private readonly Dictionary<string, IRVariable> _moduleGlobals;

        /// <summary>
        /// Bare names that more than one Module (the file scope counts as one) declares at
        /// module level, collected up front from the AST. Such a global gets an IR NAME
        /// qualified by its owner — <c>Alpha_Scale</c>, <c>Beta_Scale</c> — so that every backend,
        /// every by-name table in them, and every value the builder renames after its
        /// assignment target (<c>Scale = Scale + 1</c>) stay distinct BY CONSTRUCTION.
        ///
        /// <para>⛔ Measured before, with both declared bare: C++ "redefinition of 'int32_t Value'",
        /// JavaScript refused outright, and MSIL keyed its field table by bare name and SILENTLY
        /// kept the last one — <c>A.GetA()</c> printed B's 2. Renaming in the IR fixes all three
        /// at once and needs no per-backend collision special case, which would also have had to
        /// thread the owner through the renamed-value path or lose writes.</para>
        ///
        /// <para>Project-wide: the other files' declarations (<see cref="OtherUnits"/>) count too.
        /// Two FILES each declaring <c>Scale</c> used to meet only in CombineIRModules, where C++
        /// got two definitions of one name and JavaScript refused the program.</para>
        /// </summary>
        private readonly HashSet<string> _sharedGlobalNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The program's other files, parsed: what <see cref="_sharedGlobalNames"/> also reads.</summary>
        public IReadOnlyList<(ProgramNode Ast, string ModuleName)> OtherUnits { get; set; } =
            Array.Empty<(ProgramNode, string)>();

        /// <summary>The line of the user's file that a line of the processed source came from (an
        /// <c>#Include</c> is spliced in, so they differ below one).</summary>
        public Func<int, int> SourceLineOf { get; set; } = line => line;

        private readonly Dictionary<string, IRAlloca> _locals;
        private string _currentClassName;

        /// <summary>
        /// Method names declared by the class currently being built, from its AST. Empty outside a
        /// class. See <see cref="IsCurrentClassMethod"/> for why this exists.
        /// </summary>
        private HashSet<string> _currentClassMethodNames;

        /// <summary>
        /// The one <c>Me</c> of each function built inside a class, keyed by the function itself.
        /// Read and written only by <see cref="MeOfCurrentMember"/>.
        /// </summary>
        private readonly Dictionary<IRFunction, IRVariable> _meByFunction =
            new Dictionary<IRFunction, IRVariable>(ReferenceEqualityComparer.Instance);
        private string _currentNamespace;
        private string _currentModuleName;  // Track current module for constants/globals
        private string _sourceFilePath;

        // For SSA construction
        private int _nextVersion = 0;

        // For unique block naming
        private int _ifCounter = 0;
        private int _switchCounter = 0;
        private int _forCounter = 0;
        private int _foreachCounter = 0;
        private int _whileCounter = 0;
        private int _doCounter = 0;
        private int _tryCounter = 0;

        // Flag to suppress instruction emission (used for When guard expressions)
        private bool _suppressEmit = false;

        // Current source line being processed (set from AST nodes)
        private int _currentSourceLine = 0;

        public IRModule Module => _module;

        public IRBuilder(SemanticAnalyzer semanticAnalyzer)
        {
            _semanticAnalyzer = semanticAnalyzer;
            _loopStack = new Stack<LoopContext>();
            _variableVersions = new Dictionary<string, Stack<IRVariable>>();
            _globalVariables = new Dictionary<string, IRVariable>();
            _moduleGlobals = new Dictionary<string, IRVariable>(StringComparer.OrdinalIgnoreCase);
            _locals = new Dictionary<string, IRAlloca>();
        }

        /// <summary>
        /// Build IR from program AST
        /// </summary>
        public IRModule Build(ProgramNode program, string moduleName = "main", string sourceFilePath = null)
        {
            _sourceFilePath = sourceFilePath;
            _module = new IRModule(moduleName);
            _currentFunction = null;
            _currentBlock = null;
            _bodyLocalSites.Clear();
            _lambdaCreator.Clear();
            _pendingReservations.Clear();
            _storageMemberReads.Clear();
            _localsByDeclaration.Clear();
            _ownNamedLocals.Clear();
            _spellingsInUse = null;

            CollectSharedModuleGlobalNames(program);

            program.Accept(this);

            CanonicaliseMemberNames();

            CompleteReservations();

            SeparateTempsFromUserNames();

            AssignBodyLocals();

            // LAST: every rename (TryRenameToVariable, SeparateTempsFromUserNames) has happened.
            MarkCompilerTemps();

            return _module;
        }

        /// <summary>
        /// ⭐ ADR-0017: the ONE place <see cref="IRValue.IsCompilerTemp"/> is set. A value is a
        /// compiler temp when its function's minter handed out its name
        /// (<see cref="IRFunction.IsMintedTempName"/>) and it is not storage the program declared:
        /// <list type="bullet">
        /// <item>not an <see cref="IRVariable"/> or <see cref="IRConstant"/> — a user's local,
        /// parameter, global or field is an <c>IRVariable</c>;</item>
        /// <item>not <see cref="IRValue.NamedAfterVariable"/> — <c>Dim t5 = a + b</c> is ONE
        /// IRBinaryOp renamed <c>t5</c> (<see cref="TryRenameToVariable"/>), whose later reads are
        /// reads of the VARIABLE, so it has no operand use and must never be taken for dead;</item>
        /// <item>and a name the program itself declares never survives on a value that is neither:
        /// <see cref="SeparateTempsFromUserNames"/>, which runs first, renames every such
        /// collision to a freshly minted name.</item>
        /// </list>
        /// <para>Run after the builder's last rename, so what it records is final. The spelling
        /// of the name is never consulted (a user <c>T5</c> is not the minted <c>t5</c>; a user
        /// <c>t5</c> is NamedAfterVariable or an IRVariable).</para>
        /// </summary>
        private void MarkCompilerTemps()
        {
            foreach (var fn in IRTempNames.AllFunctions(_module))
                foreach (var v in ValuesReachableFrom(fn))
                    if (v is not IRVariable && v is not IRConstant && !v.NamedAfterVariable
                        && fn.IsMintedTempName(v.Name))
                        v.IsCompilerTemp = true;
        }

        /// <summary>
        /// ⭐ ADR-0018 D1 / E1 / E3: PUBLISHES the reservation, once the whole module is built and
        /// before anything reads it (<see cref="SeparateTempsFromUserNames"/>, then the optimizer and
        /// every backend). From here on <see cref="IRFunction.GetNextTempName"/> skips the full set.
        /// <list type="bullet">
        /// <item><b>What the walk recorded</b> (<see cref="_pendingReservations"/>): every name the
        /// push and <c>__with</c> saw, into its function's <see cref="IRFunction.ReservedNames"/>.</item>
        /// <item><b>A lambda reserves every name of the function that creates it</b>, transitively.
        /// Its body reads the creator's names — a captured <c>For Each t0</c> is an IR variable
        /// <c>t0</c> in the lambda — and the lambda mints from its own counter, so without this the
        /// lambda's <see cref="IRFunction.ReservedNames"/> would not hold a name that appears in it.
        /// Written at the END of the build, not when the lambda is created: a name the creator
        /// declares later cannot be read by the lambda, and seeding late changes no temp number
        /// IRBuilder hands out (over-reserving is safe; the renamer reads the module-wide union
        /// either way).</item>
        /// <item><b>The module-level names</b> (globals, class members, every function's name), as
        /// one set every function shares (<see cref="IRTempNames.PublishModuleNames"/>, E3).</item>
        /// <item><b>Every function built here tracks its reservations</b>
        /// (<see cref="IRFunction.TracksReservedNames"/>), which is what the verifier's
        /// reservation invariant is checked on; hand-built IR does not.</item>
        /// </list>
        /// <para>Byte-neutral for every program whose temp-shaped names were already reserved:
        /// nothing here changes a number the walk handed out, and the renamer's re-mint loop
        /// already skipped everything <see cref="IRTempNames.UserOwned"/> holds.</para>
        /// </summary>
        private void CompleteReservations()
        {
            foreach (var (fn, names) in _pendingReservations)
                foreach (var n in names) fn.Reserve(n);
            _pendingReservations.Clear();

            var seeded = new HashSet<IRFunction>(ReferenceEqualityComparer.Instance);
            void Seed(IRFunction lambda)
            {
                if (!seeded.Add(lambda) || !_lambdaCreator.TryGetValue(lambda, out var creator) || creator == null) return;
                Seed(creator);   // a lambda inside a lambda: its creator's set is complete first
                lambda.ReservedNames.UnionWith(creator.ReservedNames);
            }
            foreach (var lambda in _lambdaCreator.Keys) Seed(lambda);

            IRTempNames.PublishModuleNames(_module);

            foreach (var fn in IRTempNames.AllFunctions(_module))
                fn.TracksReservedNames = true;
        }

        /// <summary>Every value reachable from <paramref name="fn"/>'s body: its block instructions
        /// and their operand trees (a When guard's tree lives in no block).</summary>
        private static List<IRValue> ValuesReachableFrom(IRFunction fn)
        {
            var values = new List<IRValue>();
            var seen = new HashSet<IRInstruction>();
            var pending = new Stack<IRInstruction>(fn.Blocks.SelectMany(b => b.Instructions).Reverse());
            while (pending.Count > 0)
            {
                var inst = pending.Pop();
                if (inst == null || !seen.Add(inst)) continue;
                if (inst is IRValue v) values.Add(v);
                foreach (var operand in CodeGen.IROperandWalker.EnumerateOperands(inst))
                    pending.Push(operand);
            }
            return values;
        }

        /// <summary>
        /// Renames any compiler temp whose <c>t{N}</c> name is also a USER name — a local,
        /// parameter, global, field, property, method or function the program declares.
        ///
        /// <para>⛔ Temps come from <see cref="IRFunction.GetNextTempName"/> as <c>t0, t1, ...</c>,
        /// while a store into a variable is the value itself renamed to the variable
        /// (<see cref="TryRenameToVariable"/>). Nothing kept the two apart, so a program with a
        /// local named <c>t1</c> gave the optimizer and the backends two unrelated values sharing
        /// one name. MEASURED on master 883fb1d, all silent:
        /// <c>Dim t1 = n + 1 : Dim t2 = n + 1 : Dim t3 = 6 \ 2 : Return t1 + t2 + t3</c>
        /// returned 10 for n = 4, not 13 — CSE merged the store to t2 into t1's, constant folding
        /// deleted the store to t3, and the C# backend emitted <c>t3 = t1 + t2</c> because the
        /// return's temp was also called t3. With Singles, the <c>Console.WriteLine</c> call's temp
        /// was called t4 and C# emitted <c>t4 = Console.WriteLine(...)</c>.</para>
        ///
        /// <para>Renaming the TEMP, never the user's name, keeps every emitted identifier the user
        /// wrote. A program without a temp-shaped name is left exactly as it was: the reserved set
        /// is empty and this returns before touching anything.</para>
        /// </summary>
        private void SeparateTempsFromUserNames()
        {
            var reserved = IRTempNames.UserOwned(_module);
            if (reserved.Count == 0) return;

            foreach (var fn in IRTempNames.AllFunctions(_module))
            {
                // Every value reachable from the body: instructions and their operand trees.
                var values = ValuesReachableFrom(fn);

                var taken = new HashSet<string>(reserved, StringComparer.OrdinalIgnoreCase);
                foreach (var v in values)
                    if (v.Name != null) taken.Add(v.Name);

                foreach (var v in values)
                {
                    if (v is IRVariable || v is IRConstant || v.NamedAfterVariable) continue;
                    if (v.Name == null || !reserved.Contains(v.Name)) continue;

                    string fresh;
                    do { fresh = fn.GetNextTempName(); } while (taken.Contains(fresh));
                    taken.Add(fresh);
                    v.Name = fresh;
                }
            }
        }

        /// <summary>See <see cref="_sharedGlobalNames"/>.</summary>
        private void CollectSharedModuleGlobalNames(ProgramNode program)
        {
            _sharedGlobalNames.Clear();
            var owners = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

            void Record(string name, string owner)
            {
                if (string.IsNullOrEmpty(name)) return;
                if (!owners.TryGetValue(name, out var set))
                    owners[name] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                set.Add(owner ?? _module?.Name ?? "");
            }

            void Walk(ASTNode node, string owner)
            {
                switch (node)
                {
                    case ModuleNode module:
                        foreach (var m in module.Members) Walk(m, module.Name);
                        break;
                    case NamespaceNode ns:
                        foreach (var m in ns.Members) Walk(m, owner);
                        break;
                    case VariableDeclarationNode v: Record(v.Name, owner); break;
                    case ConstantDeclarationNode c: Record(c.Name, owner); break;
                    // Procedures too: `Module A / Function F` and `Module B / Function F` used
                    // to collapse into one in CombineIRModules' bare-name dedupe.
                    case FunctionNode f: Record(f.Name, owner); break;
                    case SubroutineNode s: Record(s.Name, owner); break;
                }
            }

            foreach (var decl in program?.Declarations ?? new List<ASTNode>())
                Walk(decl, null);

            // Main is the entry point and keeps its name: two files declaring it is still the error
            // CombineIRModules reports.
            var mainOwners = owners.TryGetValue("Main", out var mains) ? new HashSet<string>(mains, mains.Comparer) : null;
            foreach (var (ast, moduleName) in OtherUnits)
                foreach (var decl in ast?.Declarations ?? new List<ASTNode>())
                    Walk(decl, moduleName);
            if (mainOwners != null) owners["Main"] = mainOwners;
            else owners.Remove("Main");

            foreach (var kv in owners)
                if (kv.Value.Count > 1) _sharedGlobalNames.Add(kv.Key);

            // #229: the owner-qualified IR names GlobalIrName will give them, which a local's own
            // name must never take (EmittedLocalName).
            _sharedGlobalIrNames.Clear();
            foreach (var kv in owners)
                if (kv.Value.Count > 1)
                    foreach (var owner in kv.Value)
                        if (!string.IsNullOrEmpty(owner)) _sharedGlobalIrNames.Add(QualifiedIrName(owner, kv.Key));
        }

        /// <summary>#229: <see cref="GlobalIrName"/>'s owner-qualified names, every one of them, known
        /// before the walk (see <see cref="CollectSharedModuleGlobalNames"/>).</summary>
        private readonly HashSet<string> _sharedGlobalIrNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The IR name of module-level <paramref name="name"/> owned by <paramref name="module"/>.</summary>
        private string GlobalIrName(string module, string name) =>
            _sharedGlobalNames.Contains(name) && !string.IsNullOrEmpty(module) ? QualifiedIrName(module, name) : name;

        /// <summary>Whether any file of the project spells a word. Every file must get the same answer,
        /// since each names the others' globals.</summary>
        internal Func<string, bool> IsSpelledInProject { get; set; } = _ => false;

        private readonly Dictionary<string, string> _qualifiedIrNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary><c>AA_N</c> for AA's N — unless the program itself spells <c>AA_N</c>: a local of
        /// that name hid the global on C++ and JavaScript.</summary>
        private string QualifiedIrName(string module, string name)
        {
            var key = $"{module}_{name}";
            if (!_qualifiedIrNames.TryGetValue(key, out var free))
            {
                free = key;
                while (IsSpelledInProject(free)) free += "_";
                _qualifiedIrNames[key] = free;
            }
            // The casing is the caller's, as ever.
            return key + free.Substring(key.Length);
        }

        private static string ModuleGlobalKey(string module, string name) => $"{module}\0{name}";

        /// <summary>
        /// The IR name of a module-level or file-scope procedure being DECLARED: owner-qualified
        /// when another Module declares the same name, bare otherwise. A class member keeps its
        /// bare name — its identity is its class, and the member-body exemption in
        /// <c>CombineIRModules</c> already keeps same-named methods of different classes apart.
        /// </summary>
        private string ProcedureIrName(string name) =>
            _currentClassName != null ? name : GlobalIrName(_currentModuleName ?? _module?.Name, name);

        /// <summary>
        /// The (IR name, owning module) a call to <paramref name="callee"/> is emitted with.
        ///
        /// <para>⛔ A cross-unit import used to be spelled as the DOTTED <c>"Helpers.Twice"</c>,
        /// and that was honoured by C++ alone (see <see cref="IRCall.CalleeModule"/>). Every
        /// module procedure now goes out under its bare or owner-qualified IR name with the
        /// owner carried beside it — one wire form for a same-unit call, a cross-unit call and a
        /// qualified call alike.</para>
        /// </summary>
        private (string irName, string calleeModule) ProcedureCallTarget(Symbol callee, string writtenName)
        {
            if (callee == null) return (writtenName, null);
            var isProcedure = callee.Kind == SymbolKind.Function || callee.Kind == SymbolKind.Subroutine;
            // An IMPORT carries its Module too (so C# qualifies it by the Module, not the file), and
            // takes the same class-method guard as the arm below.
            if (isProcedure && !string.IsNullOrEmpty(callee.OwningModule)
                && !(callee.IsImported && IsCurrentClassMethod(callee.Name)))
            {
                // The sibling-signature path stamps a library CLASS method with its class as
                // OwningModule. That is a static member, not a module-level free function:
                // `MessageBox.Show` must stay qualified, or JavaScript emits `Show`.
                if (BasicLang.Forms.PortableLibraryTypes.IsLibraryClass(callee.OwningModule)
                    || _semanticAnalyzer.LookupType(callee.OwningModule) != null)
                {
                    return ($"{callee.OwningModule}.{callee.Name}", null);
                }

                return (GlobalIrName(callee.OwningModule, callee.Name), callee.OwningModule);
            }
            // ⛔ ...but NEVER owner an import when the class being built declares that method
            // itself. One symbol table entry per name means the last declaration wins, so without
            // this guard an unqualified self-call is emitted against whichever OTHER class happened
            // to declare the same name last (two forms' InitializeComponent). See
            // IsCurrentClassMethod. A qualified `Module.M()` never reaches this arm — it carries
            // its OwningModule and is answered above.
            if (callee.IsImported && !string.IsNullOrEmpty(callee.SourceModule)
                && !IsCurrentClassMethod(callee.Name))
                return (GlobalIrName(callee.SourceModule, callee.Name), callee.SourceModule);
            if (isProcedure && IsFileScopeProcedure(callee))
                return (GlobalIrName(_module.Name, callee.Name), _module.Name);
            return (callee.Name, null);
        }

        /// <summary>
        /// Whether <paramref name="callee"/> is a procedure declared at the FILE scope of this
        /// unit: its owner is the file's own module, and it is spelled under that owner exactly
        /// as a Module's procedure is under its Module.
        ///
        /// <para>⛔ A file-scope callee used to go out with NO owner, so the one backend that
        /// keeps each module in its own static class (C#) could not qualify it: <c>Twice(4)</c>
        /// from a class body, a constructor, a Shared method, a lambda or a <c>Module</c> block
        /// was CS0103 — measured — while the three flattening backends ran it. And its IR name
        /// was the BARE one even when <see cref="ProcedureIrName"/> had declared it owner-
        /// qualified (a file-scope <c>F</c> beside <c>Module A</c>'s <c>F</c>): a call to a
        /// function that no backend defined, broken on all four.</para>
        ///
        /// <para>⚠ What is NOT file scope, each measured: a stdlib procedure (registered at line
        /// 0 — its IR name must stay the one the backends' tables know); a <c>Declare</c>; and —
        /// the case that needs the class lookup — a method of the class being built or of a
        /// base, whichever symbol the analyzer bound the bare name to. Pass 1 flattens every
        /// method signature into the global scope by bare name, first wins, so a method declared
        /// BELOW its caller, or sharing a name with a file-scope function declared above the
        /// class, arrives here bound to a global-scope symbol; every backend resolves the bare
        /// spelling to the member (the probe printed the member's 3, not the function's 100, on
        /// all four), and this keeps that so. A Module's procedure and an import never reach
        /// here: <see cref="ProcedureCallTarget"/> answers those first.</para>
        ///
        /// <para>⚠ A check on the symbol's DECLARING SCOPE was here and is gone: it survived
        /// mutation. Every class-scope symbol the class lookup already excludes, and every
        /// module-scope one carries its owner, so nothing it refused ever reached it.</para>
        /// </summary>
        private bool IsFileScopeProcedure(Symbol callee)
        {
            if (callee.IsExtern) return false;
            if (callee.Line == 0 && callee.Column == 0) return false;
            return !IsCurrentClassProcedure(callee.Name);
        }

        /// <summary>
        /// Whether the class whose member is being built, or one of its bases, declares a
        /// method or Sub named <paramref name="name"/>. Read from the analyzer's class type,
        /// which is complete for every member once analysis has run — the IR class lists only
        /// the methods built so far, and a method declared below its caller is not among them.
        /// </summary>
        private bool IsCurrentClassProcedure(string name)
        {
            if (string.IsNullOrEmpty(_currentClassName) || string.IsNullOrEmpty(name)) return false;

            var guard = 0;
            for (var type = _semanticAnalyzer.LookupType(_currentClassName); type != null && guard++ < 64;)
            {
                if (type.Members != null && type.Members.TryGetValue(name, out var member) && member != null
                    && (member.Kind == SymbolKind.Function || member.Kind == SymbolKind.Subroutine))
                    return true;

                var baseType = type.BaseType;
                type = baseType == null ? null : (_semanticAnalyzer.LookupType(baseType.Name) ?? baseType);
            }
            return false;
        }

        /// <summary>An accessor-backed property a bare name denotes: its declared spelling, the
        /// class that declares it, and whether it is Shared. See <see cref="AccessorMemberOf"/>.</summary>
        private readonly record struct BareAccessorMember(string MemberName, TypeInfo DeclaringType, bool IsShared);

        /// <summary>
        /// ⭐ ADR-0007 (bare-name property lowering fidelity). The ACCESSOR-BACKED property of the
        /// class being built, or of one of its bases, that the ANALYZER bound the bare name
        /// <paramref name="node"/> to — or null for anything else: a local or parameter (lexical
        /// resolution finds those first, so they shadow the member), a plain field, a plain
        /// auto-property, a module variable, a built-in or .NET property, any name outside a class.
        ///
        /// <para>⛔ WHY. Inside its own class a property can be used by its bare name: <c>P = 10</c>
        /// runs the Set accessor and <c>t = Tick</c> the Get. Both used to lower to a plain
        /// <see cref="IRAssignment"/> / <see cref="IRVariable"/>, so the IR said "variable P is
        /// written" where the program runs user code. The kill vocabulary saw no call, CSE kept
        /// <c>K + q</c> alive across an accessor that writes <c>K</c>, and — MEASURED —
        /// JavaScript and MSIL printed <c>3,3</c> for <c>12,3</c> (P4) and <c>3,3,11</c> for
        /// <c>13,3,11</c> (P5), at every entry point; C# was right only because it re-emits the
        /// text. Each backend already ran the accessor, by re-resolving the bare name privately.
        /// The fact is now stated ONCE, here, where the analyzer's binding exists: the bare name
        /// lowers to EXACTLY the node its qualified form produces — <c>IRFieldStore(Me, P)</c> /
        /// <c>IRFieldAccess(Me, Tick)</c>, or <c>(Box, P)</c> for a Shared property — which the
        /// kill vocabulary already classifies as calls (ADR-0006 D1 step 6c), so every consumer
        /// (CSE, LICM, the verifier, any future pass) is corrected at once. The verifier's
        /// Invariant F (<see cref="Optimization.IRVerifier.CheckInvariantF"/>) catches a bare
        /// property that reaches the IR as a variable again.</para>
        ///
        /// <para>⚠ Scoped by ACCESSOR-BACKED (<see cref="Symbol.IsAccessorBacked"/>), not by
        /// "undeclared": a plain field or plain auto-property runs no user code and lowers as it
        /// always did — ADR-0007 rejected C and A-wide for over-killing exactly those.</para>
        /// </summary>
        private BareAccessorMember? AccessorMemberOf(IdentifierExpressionNode node)
        {
            if (string.IsNullOrEmpty(_currentClassName) || node == null || node.IsForeignQualified) return null;

            var symbol = _semanticAnalyzer?.GetNodeSymbol(node);
            if (symbol == null || symbol.Kind != SymbolKind.Property || !symbol.IsAccessorBacked) return null;

            // A member of the class being built or of a base (the walk IsCurrentClassProcedure
            // makes), which also names the DECLARING class — a Shared property's receiver. The
            // nearest member of that name must be the property itself: anything else there is
            // what the name denotes, and the analyzer and the class disagree.
            // #124: looked up by the DECLARED spelling the analyzer recorded, so the member named is
            // the one it bound, spelled as declared.
            var name = DeclaredSpelling(node);
            var guard = 0;
            for (var type = _semanticAnalyzer.LookupType(_currentClassName); type != null && guard++ < 64;)
            {
                if (type.Members != null && type.Members.TryGetValue(name, out var member) && member != null)
                    return member.Kind == SymbolKind.Property
                        ? new BareAccessorMember(member.Name ?? name, type, symbol.IsShared)
                        : null;

                var baseType = type.BaseType;
                type = baseType == null ? null : (_semanticAnalyzer.LookupType(baseType.Name) ?? baseType);
            }
            return null;
        }

        /// <summary>
        /// The receiver the QUALIFIED form of <paramref name="member"/> evaluates to — exactly
        /// what visiting its receiver identifier produces: <see cref="MeOfCurrentMember"/> for an
        /// instance property, the declaring class's name for a Shared one (<c>Box.P</c>).
        /// </summary>
        private IRValue AccessorMemberReceiver(BareAccessorMember member) =>
            member.IsShared
                ? GetOrCreateVariable(member.DeclaringType.Name, member.DeclaringType)
                : MeOfCurrentMember();

        /// <summary>
        /// ⭐ THE ONE ANSWER to "what is <c>Me</c> here": the receiver of the member being built,
        /// typed as THE CLASS BEING BUILT — one <see cref="IRVariable"/> per function, shared by
        /// every use in it. Both sites that produce <c>Me</c> ask this: an explicit <c>Me</c> /
        /// <c>Me.X</c> (<see cref="Visit(IdentifierExpressionNode)"/>) and the receiver a bare
        /// accessor-backed property lowers onto (<see cref="AccessorMemberReceiver"/>), so the two
        /// spellings of one member reference cannot disagree about its receiver.
        ///
        /// <para>⛔ Both used to call <c>GetOrCreateVariable("Me", …)</c>, and
        /// <c>_variableVersions</c> was not scoped per function until #199
        /// (<see cref="EnterProcedureScope"/>) — nothing ever popped "Me" — so the
        /// FIRST class in the file to use <c>Me</c>, implicitly or explicitly, fixed its type for
        /// every class after it. MSIL spells a member token from the receiver's IR type, so a
        /// later class's bare property became <c>stfld int32 'Animal'::'V'</c> and died with
        /// <c>MissingFieldException: Field not found: 'Animal.V'</c> (#176); C#, JavaScript and C++
        /// print <c>this</c> and never read the type, which is why only MSIL showed it.</para>
        ///
        /// <para>⚠ Kept OUT of <c>_variableVersions</c> altogether, because that stack was exactly
        /// how a binding outlived its function — and a method still shares it with the lambdas
        /// built inside it, which each need their own <c>Me</c>. Keyed by the function, not
        /// cleared on entry: a lambda body is its own function and gets its own <c>Me</c>, while
        /// the method enclosing it keeps the SAME one before and after the lambda is visited. One
        /// instance per function is what the IR always had within a function; it is kept for
        /// that, not because anything is measured to need it — a fresh <c>Me</c> per USE ran
        /// every #176 probe identically.</para>
        ///
        /// <para>⚠ <c>MyBase</c> is the deliberate exception: the same object seen as its BASE
        /// class, so <see cref="Visit(MyBaseExpressionNode)"/> mints its own base-typed variable of
        /// the same name. It never enters <c>_variableVersions</c> either.</para>
        /// </summary>
        private IRVariable MeOfCurrentMember()
        {
            var classType = _semanticAnalyzer.LookupType(_currentClassName);
            if (_currentFunction == null) return CreateVariable("Me", classType);

            if (!_meByFunction.TryGetValue(_currentFunction, out var me))
            {
                me = CreateVariable("Me", classType);
                _meByFunction[_currentFunction] = me;
            }
            return me;
        }

        /// <summary>
        /// The global that a resolved module member reference binds to: the declared one when
        /// its declaration has been visited, else a forward reference carrying the same IR name
        /// and owner — which is all any backend spells it by.
        /// </summary>
        private IRVariable GlobalReference(string name, string module, TypeInfo type)
        {
            if (_moduleGlobals.TryGetValue(ModuleGlobalKey(module, name), out var declared))
                return declared;

            return new IRVariable(GlobalIrName(module, name), type)
            {
                IsGlobal = true,
                ModuleName = module
            };
        }

        /// <summary>The module member a node resolved to, or null for anything else.</summary>
        private Symbol ModuleMemberSymbolOf(ASTNode node)
        {
            var symbol = _semanticAnalyzer?.GetNodeSymbol(node);
            return symbol != null && !string.IsNullOrEmpty(symbol.OwningModule)
                && (symbol.Kind == SymbolKind.Variable || symbol.Kind == SymbolKind.Constant)
                ? symbol : null;
        }

        /// <summary>
        /// Rewrites every member reference to the DECLARED spelling of the member it resolved
        /// to, so the call site's casing stops reaching the backends.
        ///
        /// <para><b>The bug this fixes.</b> BasicLang is case-insensitive, so the front end
        /// correctly accepts <c>b.textContent</c> against a field declared
        /// <c>TextContent</c> — and then the raw source lexeme was carried into
        /// <c>IRFieldAccess.FieldName</c> and emitted verbatim. On JavaScript that produced
        /// TWO distinct properties from one declaration, so a write and a read that disagreed
        /// on casing silently missed each other. On C# it surfaced as a late CS1061 pointing
        /// at generated code rather than at the user's source.</para>
        ///
        /// <para><b>Why a post-pass and not the three construction sites.</b> A class may be
        /// declared AFTER the function that uses it, in which case
        /// <c>_module.Classes</c> has no entry yet when the member reference is built.
        /// Running once at the end makes the result independent of source order.</para>
        ///
        /// <para><b>An unresolvable receiver is left completely alone.</b> A <c>::</c> foreign
        /// name, a .NET type, a collection, a generic type parameter — anything this module did
        /// not declare keeps the spelling it already had, because those names are correct as
        /// written and rewriting them would be the very bug this fixes, inverted.</para>
        /// </summary>
        private void CanonicaliseMemberNames()
        {
            if (_module?.Functions == null) return;

            foreach (var function in _module.Functions)
            {
                if (function?.Blocks == null) continue;
                foreach (var block in function.Blocks)
                    CanonicaliseBlock(block);
            }
        }

        private void CanonicaliseBlock(BasicBlock block)
        {
            if (block?.Instructions == null) return;

            foreach (var instruction in block.Instructions)
            {
                switch (instruction)
                {
                    case IRFieldAccess read:
                        read.FieldName = DeclaredMemberName(read.Object?.Type, read.FieldName);
                        break;

                    case IRFieldStore write:
                        write.FieldName = DeclaredMemberName(write.Object?.Type, write.FieldName);
                        break;

                    // Methods need this as much as fields do: `c.bump()` against a declared
                    // `Bump()` emitted `c.bump()`, which is a TypeError in the browser rather
                    // than a wrong value — loud, but still from a build that reported success.
                    // A collection or stdlib receiver is untouched, because DeclaredMemberName
                    // only rewrites types this module declares.
                    case IRInstanceMethodCall call:
                        call.MethodName = DeclaredMemberName(call.Object?.Type, call.MethodName);
                        break;

                    // Nested blocks are NOT entries in function.Blocks — mirrors the recursion
                    // ForeignFeatureChecker does for the same reason.
                    case IRTryCatch tryCatch:
                        CanonicaliseBlock(tryCatch.TryBlock);
                        if (tryCatch.CatchClauses != null)
                            foreach (var clause in tryCatch.CatchClauses)
                                CanonicaliseBlock(clause?.Block);
                        CanonicaliseBlock(tryCatch.FinallyBlock);
                        CanonicaliseBlock(tryCatch.EndBlock);
                        break;

                    case IRForEach forEach:
                        CanonicaliseBlock(forEach.BodyBlock);
                        CanonicaliseBlock(forEach.EndBlock);
                        break;
                }
            }
        }

        /// <summary>
        /// The declared spelling of <paramref name="written"/> on <paramref name="objectType"/>,
        /// or <paramref name="written"/> unchanged when the type or member is not one this
        /// module declares. Walks the base chain, since an inherited member is declared on an
        /// ancestor.
        /// </summary>
        private string DeclaredMemberName(TypeInfo objectType, string written)
        {
            if (string.IsNullOrEmpty(written) || string.IsNullOrEmpty(objectType?.Name))
                return written;

            var typeName = objectType.Name;
            var guard = 0;   // a malformed base chain must not spin

            while (!string.IsNullOrEmpty(typeName) && guard++ < 64)
            {
                if (!_module.Classes.TryGetValue(typeName, out var irClass) || irClass == null)
                    return DeclaredMemberNameFromSymbols(objectType, written);

                foreach (var field in irClass.Fields)
                    if (string.Equals(field?.Name, written, StringComparison.OrdinalIgnoreCase))
                        return field.Name;

                foreach (var property in irClass.Properties)
                    if (string.Equals(property?.Name, written, StringComparison.OrdinalIgnoreCase))
                        return property.Name;

                foreach (var method in irClass.Methods)
                    if (string.Equals(method?.Name, written, StringComparison.OrdinalIgnoreCase))
                        return method.Name;

                typeName = irClass.BaseClass;
            }

            return written;
        }

        /// <summary>
        /// The declared spelling from the ANALYZER's member table, for a type this unit did not
        /// declare — a class from another file of the project, or from a shipped <c>.bli</c>.
        ///
        /// <para>⛔ <c>_module.Classes</c> is THIS UNIT's classes, so the walk above cannot see a
        /// type declared elsewhere. MEASURED: <c>el.TextContent</c> against <c>Element</c> from
        /// <c>dom-core.bli</c> was emitted verbatim and printed <c>undefined</c>, while the same
        /// program with <c>Element</c> declared in the same file was canonicalised. The symbol
        /// table is shared across units and its entries carry the declared name.</para>
        /// </summary>
        private static string DeclaredMemberNameFromSymbols(TypeInfo objectType, string written)
        {
            var current = objectType;
            var guard = 0;
            while (current != null && guard++ < 64)
            {
                if (current.Members != null && current.Members.TryGetValue(written, out var symbol) &&
                    !string.IsNullOrEmpty(symbol?.Name))
                    return symbol.Name;
                current = current.BaseType;
            }
            return written;
        }

        private IRVariable CreateVariable(string name, TypeInfo type, int version = 0)
        {
            return new IRVariable(name, type, version);
        }

        /// <summary>
        /// ⭐ #229 — the IR name of a local <c>Dim</c> spelled <paramref name="declared"/>: that
        /// spelling, unless a local of it is already declared where this one would meet it, ignoring
        /// case — then a name of its own.
        ///
        /// <para>A declaration is its own symbol. <c>If c Then : Dim x As Integer … Else : Dim x As
        /// String …</c>, two sibling loops' <c>Dim x</c>, two <c>Select Case</c> arms' — each is a
        /// different variable, of its own type and lifetime. But the IR is flat and every backend
        /// identifies a local by NAME, so two locals spelled <c>x</c> were ONE variable: the second
        /// block read the first's value, or its type (C#, JavaScript), or the function did not compile
        /// (a C++ redefinition; MSIL's type clash), and ADR-0014's one-declaration rule left both out
        /// of per-iteration identity (E16, E20).</para>
        ///
        /// <para><b>Where it would meet it</b> (<see cref="ProcedureDeclaresLocal"/>): the function
        /// being built, every function enclosing it, and every lambda created inside it — a lambda
        /// body is not a name scope (ADR-0013 D4), C# and JavaScript write it inside its creator, and
        /// ADR-0014's rule and MSIL's N9 backstop ask a creator's lambdas too. Two sibling lambdas do
        /// not meet. <b>"Declared"</b> is what the backends declare, <see cref="IRFunction.LocalVariables"/>
        /// — the earlier declaration keeps its spelling, so a procedure with no such pair is
        /// byte-identical.</para>
        ///
        /// <para><b>Its own name</b> is <c>{declared}_{k}</c>, the first k that names nothing the
        /// program can name (<see cref="SemanticAnalyzer.SpellingsInUse"/>: every declaration of the
        /// unit in every scope, and every identifier it spells), no module-level IR name, and no
        /// local it would meet. Reserved by the push like any declaration (ADR-0018 D1); never
        /// recognised later by its shape — <see cref="_ownNamedLocals"/> holds the variables, by
        /// identity. The version stack stays keyed by the DECLARED spelling (ADR-0013 D1), and a
        /// reference reaches the variable through its declaration (<see cref="_localsByDeclaration"/>).
        /// ⚠ The debugger and the generated source show the second variable by this name.</para>
        /// </summary>
        private string EmittedLocalName(string declared)
        {
            if (_currentFunction == null || string.IsNullOrEmpty(declared) || !ProcedureDeclaresLocal(declared))
                return declared;

            _spellingsInUse ??= BuildSpellingsInUse();
            var moduleLevel = new HashSet<string>(
                IRTempNames.ModuleLevelNames(_module).Where(n => !string.IsNullOrEmpty(n)),
                StringComparer.OrdinalIgnoreCase);
            for (var k = 1; ; k++)
            {
                var candidate = $"{declared}_{k}";
                if (_spellingsInUse.Contains(candidate) || moduleLevel.Contains(candidate)
                    || ProcedureDeclaresLocal(candidate))
                    continue;
                return candidate;
            }
        }

        private ISet<string> BuildSpellingsInUse()
        {
            var names = new HashSet<string>(
                _semanticAnalyzer?.SpellingsInUse() ?? new HashSet<string>(), StringComparer.OrdinalIgnoreCase);
            names.UnionWith(_sharedGlobalIrNames);
            return names;
        }

        /// <summary>#229: whether a local spelled <paramref name="name"/> (ignoring case) is already
        /// declared where a local of the current function would meet it — in the current function,
        /// in a function enclosing it (its creator chain, <see cref="_lambdaCreator"/>), or in a lambda
        /// created inside it so far (see <see cref="EmittedLocalName"/>). Two SIBLING lambdas never
        /// meet: each is its own function on C++ and MSIL and its own nested scope on C# and
        /// JavaScript, and ADR-0014's rule asks a function's own lambdas only.</summary>
        private bool ProcedureDeclaresLocal(string name)
        {
            static bool Declares(IRFunction f, string n) =>
                f.LocalVariables.Any(v => string.Equals(v?.Name, n, StringComparison.OrdinalIgnoreCase));

            if (_currentFunction == null) return false;
            var guard = 0;
            for (var f = _currentFunction; f != null && guard++ < 256; f = CreatorOf(f))
                if (Declares(f, name)) return true;
            foreach (var lambda in _lambdaCreator.Keys)
                if (!ReferenceEquals(lambda, _currentFunction) && IsCreatedInside(lambda, _currentFunction)
                    && Declares(lambda, name))
                    return true;
            return false;
        }

        /// <summary>The function whose body created lambda <paramref name="function"/>; null for
        /// anything else (<see cref="_lambdaCreator"/>, recorded before the lambda's body is built).</summary>
        private IRFunction CreatorOf(IRFunction function) =>
            function != null && _lambdaCreator.TryGetValue(function, out var creator) ? creator : null;

        /// <summary>Whether <paramref name="lambda"/> was created, directly or through other lambdas,
        /// inside <paramref name="function"/>.</summary>
        private bool IsCreatedInside(IRFunction lambda, IRFunction function)
        {
            var guard = 0;
            for (var f = CreatorOf(lambda); f != null && guard++ < 256; f = CreatorOf(f))
                if (ReferenceEquals(f, function)) return true;
            return false;
        }

        /// <summary>
        /// Renames a freshly-built result to the variable it initialises or assigns — the IR
        /// then carries no separate IRAssignment — and MARKS it (<see cref="IRValue.NamedAfterVariable"/>),
        /// which is how a backend tells that result from a temp that merely shares the name.
        /// False when the value must flow through an IRAssignment instead: constants, variables,
        /// and a `::`-qualified FOREIGN call — its result is an opaque pseudo-type with no
        /// declarable C++ temp, and a renamed foreign call is emitted as a bare statement that
        /// DROPS the assignment (the declaration path always guarded this; the assignment path
        /// did not, and `v = ::next_id()` left v untouched on C++ — found by review).
        /// </summary>
        private static bool TryRenameToVariable(IRValue value, IRVariable target)
        {
            switch (value)
            {
                case IRCall call when call.Type?.Kind == TypeKind.Foreign:
                    return false;
                case IRCall:
                case IRAwait:
                case IRBinaryOp:
                case IRUnaryOp:
                case IRCompare:
                    value.Name = target.Name;
                    value.NamedAfterVariable = true;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Whether <paramref name="name"/> is a method of the class whose member is being built.
        /// The method twin of <see cref="IsCurrentClassMember"/>, and it exists for the same reason:
        /// class scope is NEARER than module scope.
        ///
        /// <para>⛔⛔ Without this, two classes each declaring a method of the same name MISCOMPILE.
        /// The symbol table keeps one entry per name, so the LAST declaration wins and carries its
        /// own <c>SourceModule</c>; the unqualified self-call in the FIRST class was then emitted
        /// qualified with the OTHER class's name. Measured: two classes with a private
        /// <c>Setup()</c> produced <c>Beta.Setup();</c> inside <c>Alpha</c>'s constructor
        /// (CS0122 — inaccessible). The WinForms path hits this every time, because the project
        /// template and the form designer both write <c>InitializeComponent</c>.</para>
        ///
        /// <para>⚠ It failed LOUDLY only because those methods are Private. A colliding
        /// <c>Public Shared</c> pair compiles clean and calls the wrong class's method.</para>
        /// </summary>
        private bool IsCurrentClassMethod(string name) =>
            !string.IsNullOrEmpty(_currentClassName)
            && _currentClassMethodNames != null
            && _currentClassMethodNames.Contains(name);

        /// <summary>
        /// Whether <paramref name="name"/> is a field or property of the class whose member is
        /// being built (or of a base). Class scope is NEARER than module scope, so an unqualified
        /// name inside a method is the member before it is a same-named module-level Dim.
        /// </summary>
        private bool IsCurrentClassMember(string name)
        {
            if (string.IsNullOrEmpty(_currentClassName) || _module?.Classes == null) return false;

            var typeName = _currentClassName;
            var guard = 0;
            while (!string.IsNullOrEmpty(typeName) && guard++ < 64 &&
                   _module.Classes.TryGetValue(typeName, out var cls) && cls != null)
            {
                if (cls.Fields.Any(f => string.Equals(f?.Name, name, StringComparison.OrdinalIgnoreCase)) ||
                    cls.Properties.Any(p => string.Equals(p?.Name, name, StringComparison.OrdinalIgnoreCase)))
                    return true;
                typeName = cls.BaseClass;
            }
            return false;
        }

        private IRVariable GetOrCreateVariable(string name, TypeInfo type)
        {
            // Check for existing version
            if (_variableVersions.ContainsKey(name) && _variableVersions[name].Count > 0)
            {
                return _variableVersions[name].Peek();
            }

            // Check global — unless the name is a member of the class being built: found by
            // review, `Total = Total + n` inside Counter.Add resolved to a module-level `Total`
            // and mutated the global while the field stayed 0.
            //
            // The CURRENT Module's copy first: _globalVariables is bare-keyed and holds whichever
            // same-named global was declared last, which is the wrong one from inside the other.
            if (!IsCurrentClassMember(name))
            {
                if (_moduleGlobals.TryGetValue(ModuleGlobalKey(_currentModuleName ?? _module?.Name, name), out var own))
                    return own;
                if (_globalVariables.ContainsKey(name))
                    return _globalVariables[name];
            }

            // Create new version — through the one push, which reserves the name (ADR-0018 D1).
            var variable = CreateVariable(name, type, _nextVersion++);
            PushVariableVersion(name, variable);

            return variable;
        }

        /// <summary>
        /// Whether <paramref name="name"/> already denotes something with STORAGE at this point
        /// in the current function — a declared local, a parameter, a live SSA version, a field
        /// or property of the enclosing class, or a module global.
        ///
        /// <para>This is the same resolution <see cref="GetOrCreateVariable"/> performs, asked
        /// as a question instead of acted on, so a caller can tell "this name is about to be
        /// CREATED" from "this name already resolves somewhere". The only caller is the counted
        /// <c>For</c>, which must give its induction variable a local when nothing else holds it
        /// and must NOT when something does — see <see cref="Visit(ForLoopNode)"/> for why each
        /// half matters.</para>
        ///
        /// <para>⭐ #124: asked ONLY when the analyzer bound the control name to no storage (the loop's
        /// <c>ControlReference</c> is null, or names a Method or Type). Existing storage is decided by that binding; this
        /// Ordinal test is left guarding one thing — a same-spelled local the function already
        /// declares, which must not be declared twice.</para>
        ///
        /// <para>⚠ Must be asked BEFORE <c>GetOrCreateVariable</c>, which pushes a version and
        /// would then make every name look as though it already existed.</para>
        /// </summary>
        private bool ResolvesToExistingStorage(string name)
        {
            if (_currentFunction == null || string.IsNullOrEmpty(name)) return true;

            // Ordinal, matching the guard this replaced — a case-insensitive test here would
            // change which names the EXPLICIT `For i As Integer` form considers already declared.
            if (_currentFunction.LocalVariables != null
                && _currentFunction.LocalVariables.Any(v => v?.Name == name)) return true;

            // A live SSA version. This covers a PARAMETER, and it covers a module global in
            // the one function that has already touched it.
            if (_variableVersions.TryGetValue(name, out var versions) && versions.Count > 0) return true;

            // A field or property of the enclosing class. The SSA builder never binds one, so
            // this arm is the only thing standing between `For Total = 1 To 3` and a local
            // that shadows the member the loop is supposed to mutate.
            if (IsCurrentClassMember(name)) return true;

            // ⛔ A MODULE GLOBAL, reachable from EVERY function in its module — not only from
            // whichever one happens to have bound a version already. Keyed exactly as
            // GetOrCreateVariable keys it, because the two must agree about what a bare name
            // denotes or this guard says "fresh" for something that resolver says "global".
            //
            // ⛔⛔ THIS ARM WAS DELETED ONCE AND HAD TO COME BACK. It was dropped as provably
            // redundant, on the strength of a probe that put the loop and the read-back in the
            // SAME function — where a spurious shadowing local happens to hold the right value
            // at the end of the loop, so nothing observes the shadowing. The shape that
            // observes it puts them in DIFFERENT functions:
            //     Dim g As Integer = 0
            //     Sub Bump()  : For g = 1 To 3 : Next : End Sub
            //     Sub Main()  : Bump() : PrintLine(CStr(g)) : End Sub
            // Measured 4 on all four backends before the deletion and 0 on all four after —
            // the loop ran against a local nobody could see. A guard arm is not redundant
            // because no shape kills it; it is redundant when no shape CAN.
            if (_moduleGlobals.ContainsKey(ModuleGlobalKey(_currentModuleName ?? _module?.Name, name)))
                return true;

            // The bare-keyed fallback GetOrCreateVariable consults after the module-keyed one.
            return _globalVariables.ContainsKey(name);
        }

        /// <summary>
        /// Makes <paramref name="variable"/> what <paramref name="name"/> denotes from here on, and
        /// ⭐ RECORDS both spellings as reserved in the current function (ADR-0018 D1). This is the
        /// ONE primitive every declaration kind passes through — a <c>Dim</c>, a <c>Const</c>, every
        /// parameter (a lambda's included), a counted <c>For</c>'s and a <c>For Each</c>'s control
        /// variable, a <c>Catch</c> variable, a pattern binding, a LINQ range variable, a name
        /// <see cref="GetOrCreateVariable"/> creates, and the <c>AndAlso</c>/<c>OrElse</c> carrier.
        /// Both spellings, because a setter's declared parameter (<c>nv</c>) is an alias whose
        /// storage is named <c>value</c> (ADR-0013 D5).
        ///
        /// <para>Recorded, not yet published: <see cref="CompleteReservations"/> publishes every
        /// record into <see cref="IRFunction.ReservedNames"/> once the walk is over (see
        /// <see cref="_pendingReservations"/> for why).</para>
        /// </summary>
        private void PushVariableVersion(string name, IRVariable variable)
        {
            if (!_variableVersions.ContainsKey(name))
            {
                _variableVersions[name] = new Stack<IRVariable>();
            }
            _variableVersions[name].Push(variable);

            ReserveInCurrentFunction(name);
            ReserveInCurrentFunction(variable?.Name);
        }

        /// <summary>
        /// ⭐ ADR-0018 D1 / E1: the reservations the walk has RECORDED, per function, which
        /// <see cref="CompleteReservations"/> publishes into <see cref="IRFunction.ReservedNames"/>
        /// before anything reads the set.
        ///
        /// <para>⛔ DEFERRED ON PURPOSE. Published at the push, the set would make
        /// <see cref="IRFunction.GetNextTempName"/> skip a name DURING the walk — a temp minted after
        /// <c>Dim t1</c> would become <c>t2</c> where it has always been <c>t1</c> and renamed at the
        /// end — renumbering the temps of programs whose only temp-shaped name was ALREADY reserved.
        /// MEASURED (ADR-0018, the rejected Variant A): 6 programs / 30 cells changed text outside
        /// the ruled set (U8's JavaScript <c>const t2</c> became <c>t3</c>; C# and JavaScript of the
        /// four <c>ReDim t0()</c> programs; U5's JavaScript). Inside the walk
        /// <see cref="SeparateTempsFromUserNames"/> already separates every collision, as it always
        /// has; the skip is for the minters that run AFTER it — its own re-mint and
        /// <see cref="IRFunction.DeclareTemp"/>.</para>
        /// </summary>
        private readonly Dictionary<IRFunction, HashSet<string>> _pendingReservations = new(ReferenceEqualityComparer.Instance);

        /// <summary>Records <paramref name="name"/> as reserved in the current function (see
        /// <see cref="_pendingReservations"/>). The one entry to the record: the push, and the one
        /// lowering that never pushes (<c>__with</c>).</summary>
        private void ReserveInCurrentFunction(string name)
        {
            if (_currentFunction == null || string.IsNullOrEmpty(name)) return;
            if (!_pendingReservations.TryGetValue(_currentFunction, out var set))
                _pendingReservations[_currentFunction] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            set.Add(name);
        }

        private void PopVariableVersion(string name)
        {
            if (_variableVersions.ContainsKey(name) && _variableVersions[name].Count > 0)
            {
                _variableVersions[name].Pop();
            }
        }

        /// <summary>
        /// What <see cref="_variableVersions"/> and <see cref="_locals"/> held when a procedure
        /// body was entered — the enclosing scope, which <see cref="ExitProcedureScope"/> puts
        /// back exactly.
        /// </summary>
        private sealed class ProcedureScope
        {
            public ProcedureScope(Dictionary<string, IRVariable[]> versions, Dictionary<string, IRAlloca> locals)
            {
                Versions = versions;
                Locals = locals;
            }

            public Dictionary<string, IRVariable[]> Versions { get; }
            public Dictionary<string, IRAlloca> Locals { get; }
        }

        /// <summary>
        /// Opens the name scope of ONE procedure body — a Sub, Function, constructor (declared
        /// or synthesized), property accessor, operator or interface default implementation.
        /// Paired with <see cref="ExitProcedureScope"/> at the body's end (#199, ADR-0013 D4).
        ///
        /// <para>⛔ Neither map was ever scoped: a local's <c>PushVariableVersion</c> was never
        /// popped, nor a constructor's parameters, a setter's <c>value</c>, or a name
        /// <see cref="GetOrCreateVariable"/> minted — so every binding outlived its procedure and
        /// the NEXT procedure's same-named reference bound it. Measured on master 53633acf:
        /// <list type="bullet">
        /// <item><c>Sub A() : Dim i As String</c> then <c>Sub B() : For i = 1 To 3</c> — B's loop
        /// took A's String <c>i</c> as existing storage and declared none of its own: CS0103 on
        /// C#, an undeclared identifier on C++, InvalidProgramException on MSIL.</item>
        /// <item>A file-scope <c>Dim g As Integer</c> read in <c>Main</c> after <c>Sub A</c>
        /// declared <c>Dim g As String</c> — Main's <c>g</c> bound A's String local, and MSIL
        /// fed <c>ldsfld int32 g</c> to <c>WriteLine(string)</c>: InvalidProgramException.</item>
        /// <item>A constructor parameter <c>n</c> — class B's field write <c>n = 4</c> bound it
        /// and JavaScript emitted a bare <c>n = 4;</c>: ReferenceError.</item>
        /// </list>
        /// #176 fixed the same leak for <c>Me</c> alone.</para>
        ///
        /// <para>⚠ A LAMBDA BODY IS NOT A SCOPE. It is built inside its creator's scope,
        /// because it captures the creator's names; its own parameters are pushed and popped
        /// explicitly (<see cref="Visit(LambdaExpressionNode)"/>).</para>
        ///
        /// <para>⚠ Module globals are untouched: they live in <see cref="_moduleGlobals"/> and
        /// <see cref="_globalVariables"/>, never here. A name pushed OUTSIDE any procedure (a
        /// module-scope initializer's scratch lowering) belongs to the enclosing scope and stays
        /// visible, as it always was.</para>
        /// </summary>
        private ProcedureScope EnterProcedureScope()
        {
            var versions = new Dictionary<string, IRVariable[]>(StringComparer.Ordinal);
            foreach (var entry in _variableVersions)
            {
                if (entry.Value.Count > 0)
                    versions[entry.Key] = entry.Value.ToArray();
            }
            return new ProcedureScope(versions, new Dictionary<string, IRAlloca>(_locals));
        }

        /// <summary>
        /// Closes a scope <see cref="EnterProcedureScope"/> opened: every name the body bound is
        /// dropped and the enclosing scope's versions are restored as they were — restored, not
        /// popped by count, so an unbalanced push or pop inside the body cannot shift what the
        /// enclosing scope sees.
        /// </summary>
        private void ExitProcedureScope(ProcedureScope scope)
        {
            _variableVersions.Clear();
            foreach (var entry in scope.Versions)
            {
                // ToArray lists a stack top-first; the constructor pushes in enumeration order.
                _variableVersions[entry.Key] = new Stack<IRVariable>(entry.Value.Reverse());
            }

            _locals.Clear();
            foreach (var entry in scope.Locals)
            {
                _locals[entry.Key] = entry.Value;
            }
        }

        private void EmitInstruction(IRInstruction instruction)
        {
            // Skip emission when building When guard expressions to prevent optimization passes
            // from modifying them (they're not part of block control flow)
            if (_suppressEmit) return;

            // Stamp source line from current AST context
            if (_currentSourceLine > 0 && instruction.SourceLine == 0)
            {
                instruction.SourceLine = _currentSourceLine;
            }

            if (_currentBlock != null)
            {
                _currentBlock.AddInstruction(instruction);
            }
        }

        /// <summary>
        /// Track the source line from an AST node before emitting instructions
        /// </summary>
        private void TrackSourceLine(ASTNode node)
        {
            if (node != null && node.Line > 0)
            {
                _currentSourceLine = SourceLineOf(node.Line);
            }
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

        public void Visit(NamespaceNode node)
        {
            // Save current namespace
            var savedNamespace = _currentNamespace;

            // Set current namespace (support nested namespaces)
            _currentNamespace = _currentNamespace != null
                ? $"{_currentNamespace}.{node.Name}"
                : node.Name;

            // Track namespace in module
            if (!_module.Namespaces.Contains(_currentNamespace))
            {
                _module.Namespaces.Add(_currentNamespace);
            }

            // Process members
            foreach (var member in node.Members)
            {
                member.Accept(this);
            }

            // Restore namespace
            _currentNamespace = savedNamespace;
        }

        public void Visit(ModuleNode node)
        {
            // Track current module name for constants/globals
            var savedModuleName = _currentModuleName;
            _currentModuleName = node.Name;

            // Modules are organizational - process members
            foreach (var member in node.Members)
            {
                member.Accept(this);
            }

            _currentModuleName = savedModuleName;
        }

        public void Visit(UsingDirectiveNode node)
        {
            // If this is a .NET namespace, add it to the module's NetUsings
            if (node.IsNetNamespace)
            {
                _module.NetUsings.Add(new NetUsingDirective(node.Namespace, node.Alias));
            }
            // BasicLang module usings don't need IR generation
        }

        public void Visit(ImportDirectiveNode node)
        {
            // No IR generation needed
        }

        // ====================================================================
        // Functions and Subroutines
        // ====================================================================

        /// <summary>
        /// ⭐ #219 / #249 — the name of the local that holds VB's IMPLICIT RETURN VARIABLE: the
        /// local every <c>Function F</c> and property <c>Get</c> has, named as the procedure, which
        /// <c>F = v</c> assigns and the procedure returns when it ends without a <c>Return</c>.
        ///
        /// <para>A carrier, declared and reserved as the <c>__with</c> carrier is, and never the
        /// procedure's own spelling: a local <c>F</c> inside <c>F</c> would hide the function from
        /// its own recursive call on every backend (C#: "method name expected"; C++ and JavaScript:
        /// the local shadows the function), and the method group <c>F</c> is not assignable
        /// (CS1656) — which is what <c>F = v</c> emitted before. A reference reaches it by the
        /// analyzer's DECLARATION, compared by reference (<see cref="_returnVariableCarriers"/>),
        /// never by name: the name <c>F</c> still means the procedure to everything that asks by
        /// name (<c>AddressOf F</c>, a call). So this is, with a declared setter parameter's alias of
        /// <c>value</c> (ADR-0013 D5), the second place a Local's IR name is not its declared
        /// spelling — chosen at the declaration site, never at a reference. One per procedure, so
        /// one fixed name: a lambda written in the body reaches its creator's carrier and declares
        /// none of its own.</para>
        /// </summary>
        internal const string ReturnVariableCarrierName = "__ret";

        /// <summary>
        /// #219 / #249 — the carrier of each implicit return variable whose procedure is being built,
        /// keyed by the analyzer's return-variable symbol (<see cref="NameBinding.Declaration"/>, by
        /// reference). Asked first by <see cref="BoundVariable"/>'s Local arm; an entry lives exactly
        /// as long as its procedure's build, lambdas built inside it included.
        /// </summary>
        private readonly Dictionary<Symbol, IRVariable> _returnVariableCarriers =
            new Dictionary<Symbol, IRVariable>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// ⭐ #229 — the IR variable of each local <c>Dim</c>, keyed by the analyzer's declaration
        /// (<see cref="NameBinding.Declaration"/>, by reference). Asked by <see cref="BoundVariable"/>'s
        /// Local arm before the version stack, so a reference reaches ITS declaration's variable even
        /// when another declaration of the same spelling was pushed since (a sibling block's
        /// <c>Dim</c> is never popped). For every program without such a pair this is what the stack
        /// top already was.
        /// </summary>
        private readonly Dictionary<Symbol, IRVariable> _localsByDeclaration =
            new Dictionary<Symbol, IRVariable>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// ⭐ #229 — the locals <see cref="EmittedLocalName"/> gave a name of their own (a second
        /// declaration of a spelling the procedure already declares), by identity. Read by the
        /// counted <c>For</c>, whose increment writes back by NAME (<see cref="Visit(ForLoopNode)"/>).
        /// </summary>
        private readonly HashSet<IRVariable> _ownNamedLocals = new HashSet<IRVariable>(ReferenceEqualityComparer.Instance);

        /// <summary>#229: <see cref="SemanticAnalyzer.SpellingsInUse"/> plus the IR names of the
        /// owner-qualified module-level names, computed the first time a local needs a name of its
        /// own (never, for almost every program). Reset per build.</summary>
        private ISet<string> _spellingsInUse;

        /// <summary>
        /// #219 / #249 — the procedure being built that has an implicit return variable (a Function,
        /// not Async or Iterator, or a property Get), its return type, and the carrier that holds the
        /// variable when its body names it (null when it does not). Null outside one; a lambda built
        /// inside one is a different <see cref="IRFunction"/>, so <see cref="ProcedureEndReturn"/>
        /// leaves the lambda's own exits alone.
        /// </summary>
        private sealed class ProcedureReturn
        {
            public ProcedureReturn(IRFunction function, TypeInfo type, Symbol declaration, IRVariable carrier)
            {
                Function = function;
                Type = type;
                Declaration = declaration;
                Carrier = carrier;
            }

            public IRFunction Function { get; }
            public TypeInfo Type { get; }

            /// <summary>The analyzer's return-variable symbol, when the body names it.</summary>
            public Symbol Declaration { get; }
            public IRVariable Carrier { get; }
        }

        private ProcedureReturn _procedureReturn;

        /// <summary>
        /// #219 / #249 — opens the implicit return variable of the procedure just made current
        /// (<paramref name="procedure"/> is the AST node the analyzer recorded it for), and returns
        /// the enclosing one for <see cref="EndProcedureReturn"/> to restore.
        ///
        /// <para>Storage is declared ONLY when the body names the variable
        /// (<see cref="SemanticAnalyzer.ReferencedReturnVariable"/>): a procedure that returns
        /// everywhere, or falls off the end returning the default, is built exactly as before. The
        /// carrier is declared like a <c>Dim</c> with no initializer, which every backend starts at
        /// the type's default — VB's starting value for the variable.</para>
        /// </summary>
        private ProcedureReturn BeginProcedureReturn(ASTNode procedure, TypeInfo returnType, bool hasReturnVariable)
        {
            var outer = _procedureReturn;
            if (!hasReturnVariable || returnType == null || returnType.Kind == TypeKind.Void || returnType.Name == "Void")
            {
                _procedureReturn = null;
                return outer;
            }

            IRVariable carrier = null;
            var declared = _semanticAnalyzer.ReferencedReturnVariable(procedure);
            if (declared != null)
            {
                carrier = CreateVariable(ReturnVariableCarrierName, declared.Type ?? returnType, _nextVersion++);
                ReserveInCurrentFunction(carrier.Name);   // ADR-0018 D1: declared, so reserved
                _currentFunction.LocalVariables.Add(carrier);
                _returnVariableCarriers[declared] = carrier;
            }

            _procedureReturn = new ProcedureReturn(_currentFunction, returnType, declared, carrier);
            return outer;
        }

        /// <summary>
        /// #219 / #249 — closes what <see cref="BeginProcedureReturn"/> opened: the carrier is no
        /// longer reachable, and the enclosing procedure's return variable (<paramref name="outer"/>)
        /// is current again.
        /// </summary>
        private void EndProcedureReturn(ProcedureReturn outer)
        {
            if (_procedureReturn?.Declaration != null)
                _returnVariableCarriers.Remove(_procedureReturn.Declaration);
            _procedureReturn = outer;
        }

        /// <summary>
        /// #219 / #249 — what the procedure being built returns where it ends without a
        /// <c>Return</c>: falling off its end, <c>Exit Function</c> and <c>Exit Property</c>. Its
        /// implicit return variable — the carrier when the body names it, else the type's default,
        /// which is all the variable can hold then. A Sub, a setter, a constructor, a lambda and an
        /// Async or Iterator function return as they always did.
        /// </summary>
        private IRReturn ProcedureEndReturn()
        {
            var procedureReturn = _procedureReturn;
            if (procedureReturn == null || !ReferenceEquals(procedureReturn.Function, _currentFunction))
                return new IRReturn();

            return new IRReturn(procedureReturn.Carrier ?? (IRValue)CreateDefaultValue(procedureReturn.Type));
        }

        public void Visit(FunctionNode node)
        {
            var returnType = _semanticAnalyzer.GetNodeType(node) ?? new TypeInfo("Void", TypeKind.Void);

            var scope = EnterProcedureScope();
            _currentFunction = _module.CreateFunction(ProcedureIrName(node.Name), returnType);

            // Set module name for multi-file compilation
            _currentFunction.ModuleName = _currentModuleName ?? _module.Name;
            _currentFunction.SourceFilePath = _sourceFilePath;

            // Set access modifier (convert from AST to IR enum)
            _currentFunction.Access = (IR.AccessModifier)(int)node.Access;

            // Set async/iterator flags
            _currentFunction.IsAsync = node.IsAsync;
            _currentFunction.IsIterator = node.IsIterator;

            // Copy generic parameters and constraints
            foreach (var genericParam in node.GenericParameters)
            {
                _currentFunction.GenericParameters.Add(genericParam);
            }
            if (node.GenericTypeParams != null)
            {
                foreach (var typeParam in node.GenericTypeParams)
                {
                    _currentFunction.GenericTypeParams.Add(typeParam);
                }
            }

            // Create parameters
            foreach (var param in node.Parameters)
            {
                var paramType = _semanticAnalyzer.GetNodeType(param);
                var irParam = new IRVariable(param.Name, paramType)
                {
                    IsParameter = true,
                    IsOptional = param.IsOptional,
                    IsParamArray = param.IsParamArray,
                    IsByRef = param.IsByRef,
                    DefaultValue = BuildParameterDefault(param)
                };
                _currentFunction.Parameters.Add(irParam);
                PushVariableVersion(param.Name, irParam);
            }

            // Create entry block
            _currentBlock = _currentFunction.CreateBlock("entry");

            // #219 / #249: `F = v` assigns F's implicit return variable (an Async or Iterator one
            // cannot be named — the analyzer refuses it, BC36946).
            var outerReturn = BeginProcedureReturn(node, returnType, hasReturnVariable: !node.IsAsync && !node.IsIterator);

            // Process body
            if (node.Body != null)
            {
                node.Body.Accept(this);
            }

            // Ensure function ends with return
            if (!_currentBlock.IsTerminated())
            {
                if (returnType.Name == "Void")
                {
                    EmitInstruction(new IRReturn());
                }
                else if (_procedureReturn?.Carrier is { } returnVariable)
                {
                    // #219 / #249: falling off the end returns the implicit return variable
                    EmitInstruction(new IRReturn(returnVariable));
                }
                else
                {
                    // Return default value
                    var defaultValue = CreateDefaultValue(returnType);
                    EmitInstruction(new IRReturn(defaultValue));
                }
            }
            EndProcedureReturn(outerReturn);

            // Clean up variable versions
            foreach (var param in node.Parameters)
            {
                PopVariableVersion(param.Name);
            }
            ExitProcedureScope(scope);

            _currentFunction = null;
            _currentBlock = null;
        }

        public void Visit(SubroutineNode node)
        {
            var voidType = new TypeInfo("Void", TypeKind.Void);

            var scope = EnterProcedureScope();
            _currentFunction = _module.CreateFunction(ProcedureIrName(node.Name), voidType);

            // Set module name for multi-file compilation
            _currentFunction.ModuleName = _currentModuleName ?? _module.Name;
            _currentFunction.SourceFilePath = _sourceFilePath;

            // Set access modifier (convert from AST to IR enum)
            _currentFunction.Access = (IR.AccessModifier)(int)node.Access;

            // Set async flag
            _currentFunction.IsAsync = node.IsAsync;

            // Copy generic parameters and constraints
            foreach (var genericParam in node.GenericParameters)
            {
                _currentFunction.GenericParameters.Add(genericParam);
            }
            if (node.GenericTypeParams != null)
            {
                foreach (var typeParam in node.GenericTypeParams)
                {
                    _currentFunction.GenericTypeParams.Add(typeParam);
                }
            }

            // Create parameters
            foreach (var param in node.Parameters)
            {
                var paramType = _semanticAnalyzer.GetNodeType(param);
                var irParam = new IRVariable(param.Name, paramType)
                {
                    IsParameter = true,
                    IsOptional = param.IsOptional,
                    IsParamArray = param.IsParamArray,
                    IsByRef = param.IsByRef,
                    DefaultValue = BuildParameterDefault(param)
                };
                _currentFunction.Parameters.Add(irParam);
                PushVariableVersion(param.Name, irParam);
            }

            // Create entry block
            _currentBlock = _currentFunction.CreateBlock("entry");

            // Process body
            if (node.Body != null)
            {
                node.Body.Accept(this);
            }

            // Ensure function ends with return
            if (!_currentBlock.IsTerminated())
            {
                EmitInstruction(new IRReturn());
            }

            // Clean up variable versions
            foreach (var param in node.Parameters)
            {
                PopVariableVersion(param.Name);
            }
            ExitProcedureScope(scope);

            _currentFunction = null;
            _currentBlock = null;
        }

        public void Visit(ParameterNode node)
        {
            // Handled in function visit
        }

        // ====================================================================
        // Declarations
        // ====================================================================

        public void Visit(VariableDeclarationNode node)
        {
            TrackSourceLine(node);
            var varType = _semanticAnalyzer.GetNodeType(node) ?? new TypeInfo("Object", TypeKind.Class);

            if (_currentFunction == null)
            {
                // Global variable
                // Built and registered in two steps rather than via CreateGlobalVariable:
                // AddGlobalVariable keys on ModuleName when the bare name collides, so the
                // owning module has to be set BEFORE it is registered or two Modules' globals
                // are attributed to the same key and one is lost.
                var owningModule = _currentModuleName ?? _module?.Name;
                var globalVar = new IRVariable(GlobalIrName(owningModule, node.Name), varType) { IsGlobal = true };
                globalVar.ModuleName = owningModule;
                globalVar.Access = MapAccessModifier(node.Access);
                _module.AddGlobalVariable(globalVar);
                _globalVariables[node.Name] = globalVar;
                _moduleGlobals[ModuleGlobalKey(owningModule, node.Name)] = globalVar;

                if (node.Initializer != null)
                {
                    globalVar.InitialValue = BuildModuleScopeInitializer(
                        node.Initializer, node.Name, "variable", varType);
                }
            }
            else
            {
                // Local variable - register it for declaration. #229: under a name of its own when
                // the procedure already declares this spelling (a sibling block's Dim).
                var localVar = CreateVariable(EmittedLocalName(node.Name), varType, _nextVersion++);
                if (!string.Equals(localVar.Name, node.Name, StringComparison.Ordinal)) _ownNamedLocals.Add(localVar);
                // Record when the type was INFERRED (`Dim x = expr` / `Auto x = expr`, no
                // `As` clause) rather than explicitly declared. The C++ backend uses this to
                // emit `auto` for opaque foreign initializers whose inferred type is a
                // synthetic member-path pseudo-type (not a real C++ type).
                localVar.IsInferredType = node.IsAuto;
                PushVariableVersion(node.Name, localVar);
                if (_semanticAnalyzer.GetNodeSymbol(node) is { } declaration)
                    _localsByDeclaration[declaration] = localVar;
                _currentFunction.LocalVariables.Add(localVar);
                RecordBodyLocal(localVar);   // ADR-0014: before the initializer, which is ordinary IR (D4)

                // Only emit IRAlloca for variables that need memory semantics
                // (arrays, ByRef parameters, address-of operations)
                bool needsMemory = varType.Kind == TypeKind.Array;

                if (needsMemory)
                {
                    var alloca = new IRAlloca($"{localVar.Name}_addr", varType);
                    EmitInstruction(alloca);
                }

                // Initialize if there's an initializer
                if (node.Initializer != null)
                {
                    node.Initializer.Accept(this);

                    // ⚠ `varType` and NOT `initValue.Type`: the point is the DECLARED type.
                    // `Dim d As Integer = 7 / 2` carries a Double, and without this the rename
                    // below makes the Double temp *be* `d`, so the Integer is never honoured.
                    // An inferred declaration (`Dim x = expr`, node.IsAuto) has no declared type
                    // to disagree with — varType IS the initializer's type, so this no-ops.
                    var initValue = CoerceToDeclaredType(_expressionResult, varType);

                    // For memory-backed variables, emit a store
                    if (needsMemory)
                    {
                        var alloca = _currentBlock.Instructions
                            .OfType<IRAlloca>()
                            .LastOrDefault(a => a.Name == $"{localVar.Name}_addr");
                        if (alloca != null)
                        {
                            EmitInstruction(new IRStore(initValue, alloca) { IsDimInitializer = true });
                        }
                    }

                    // Optimization: If the value is a direct call or op result,
                    // rename it to the variable instead of creating a separate assignment.
                    // EXCEPT a ::-qualified foreign C++ free-function call: its result is an
                    // opaque Foreign pseudo-type with no declarable C++ temp, so it must flow
                    // through an IRAssignment (like a foreign field read) — the C++ backend
                    // then folds declaration + init into `auto x = ns::f(args);` and renders
                    // the call inline. Renaming it to the local would emit a bare statement
                    // that DROPS the assignment.
                    if (!TryRenameToVariable(initValue, localVar))
                    {
                        // For constants, variables, or other values, emit an assignment
                        EmitInstruction(new IRAssignment(localVar, initValue) { IsDimInitializer = true });
                    }
                    else
                    {
                        initValue.IsDimInitializer = true;   // ADR-0016 D3: the renamed value IS the Dim
                    }
                }
                else if (AllocatesAtTheStatement(varType))
                {
                    // #228 (ADR-0014 D4: array bounds are an initializer): a sized `Dim a(2)` in a
                    // loop body gets a NEW array each time the statement runs, as in VB. Named after
                    // the variable, as a ReDim's call is, and never stored through `a_addr` (that
                    // pair writes the local twice).
                    var storage = new IRCall(localVar.Name, SizedArrayDimIntrinsic, varType);
                    EmitInstruction(storage);
                    TryRenameToVariable(storage, localVar);
                    storage.IsDimInitializer = true;   // ADR-0016 D3, as for `Dim x = f()`
                }
                // No initializer - C# backend will use default(T), no IR needed
            }
        }

        /// <summary>
        /// #228: whether a local <c>Dim</c> of <paramref name="varType"/> with no initializer
        /// allocates where the statement runs (<see cref="SizedArrayDimIntrinsic"/>): a sized array
        /// (every dimension a positive count) inside a loop of THIS function — the loop stack's
        /// innermost entry, as <see cref="RecordBodyLocal"/> reads it (ADR-0014 D3: through If,
        /// Select and Try, never across a lambda). Anywhere else the statement runs at most once per
        /// call, so the backend's function-top allocation is the only one and the bytes stay as
        /// they were.
        /// </summary>
        private bool AllocatesAtTheStatement(TypeInfo varType)
        {
            if (varType?.Kind != TypeKind.Array || varType.ElementType == null) return false;
            var sizes = varType.ArrayDimensionSizes;
            if (sizes.Count == 0 || sizes.Any(size => size <= 0)) return false;
            return _loopStack.Count > 0 && ReferenceEquals(_loopStack.Peek().Function, _currentFunction);
        }

        public void Visit(TupleDeconstructionNode node)
        {
            TrackSourceLine(node);
            // Evaluate the tuple expression
            node.Initializer.Accept(this);
            var tupleValue = _expressionResult;

            // Get the tuple type
            var tupleType = _semanticAnalyzer.GetNodeType(node.Initializer);

            // Create local variables for each element and emit deconstruction
            for (int i = 0; i < node.Variables.Count; i++)
            {
                var (varName, varTypeRef) = node.Variables[i];

                // Determine the type - from explicit type or inferred from tuple
                TypeInfo varType;
                if (varTypeRef != null)
                {
                    varType = new TypeInfo(varTypeRef.Name, TypeKind.Primitive);
                }
                else if (tupleType?.TupleElementTypes != null && i < tupleType.TupleElementTypes.Count)
                {
                    varType = tupleType.TupleElementTypes[i];
                }
                else
                {
                    varType = new TypeInfo("Object", TypeKind.Class);
                }

                // Create the local variable — #229: under a name of its own when the procedure
                // already declares this spelling, as a Dim's (EmittedLocalName).
                var localVar = CreateVariable(EmittedLocalName(varName), varType, _nextVersion++);
                if (!string.Equals(localVar.Name, varName, StringComparison.Ordinal)) _ownNamedLocals.Add(localVar);
                PushVariableVersion(varName, localVar);
                _currentFunction.LocalVariables.Add(localVar);
                RecordBodyLocal(localVar);   // ADR-0014: `Dim (a, b) = …` is a Dim too

                // Emit instruction to get tuple element
                var elementAccess = new IRTupleElement(tupleValue, i, varType)
                {
                    Name = localVar.Name,
                    IsDimInitializer = true,   // ADR-0016 D3: `Dim (a, b) = …` declares
                };
                EmitInstruction(elementAccess);
            }
        }

        public void Visit(ConstantDeclarationNode node)
        {
            TrackSourceLine(node);
            // Store constants as global variables with IsConst = true
            if (node.Value != null)
            {
                // ⚠ Evaluated HERE only for the LOCAL case. A module-scope Const takes the
                // folding path below instead: this line lowers the expression through
                // _currentFunction, which is null at module scope, and that is the same crash
                // the global Dim branch had.
                IRValue value = null;
                if (_currentFunction != null)
                {
                    node.Value.Accept(this);
                    value = _expressionResult;
                }

                // Resolve the type
                var typeName = node.Type?.Name ?? "Integer";
                var typeInfo = _semanticAnalyzer.GetNodeType(node) ?? new TypeInfo(typeName, TypeKind.Primitive);

                // A Const declared INSIDE a procedure is local to that procedure, exactly like
                // a local Dim. Hoisting it into the module's flat, unqualified, name-keyed
                // global table silently MERGED distinct constants: the write below is
                // first-wins, so two procedures each declaring `Const Scale` collapsed into
                // one, and the second procedure read the first one's value. The build
                // succeeded and the emitted code compiled — it just computed the wrong
                // answer.
                //
                // Mirrors the local branch of Visit(VariableDeclarationNode): register the
                // local, then emit an assignment. A Const's value is a constant expression,
                // which is precisely the case that path materializes via IRAssignment.
                if (_currentFunction != null)
                {
                    var localConst = CreateVariable(node.Name, typeInfo, _nextVersion++);
                    localConst.IsConst = true;
                    PushVariableVersion(node.Name, localConst);
                    _currentFunction.LocalVariables.Add(localConst);
                    // Coerced like a local Dim's initializer. Without it `Const L As Single = 0.5`
                    // stored the Double literal as-is and C# emitted `L = 0.5;` into a float
                    // local — CS0664. (Unreachable before the SemanticAnalyzer accepted a Double
                    // literal for a Single constant; module scope already narrowed via
                    // BuildModuleScopeInitializer.)
                    EmitInstruction(new IRAssignment(localConst, CoerceToDeclaredType(value, typeInfo)));
                    return;
                }

                // Create the constant as a global variable
                var owningModule = _currentModuleName ?? _module?.Name;
                var constVar = new IRVariable(GlobalIrName(owningModule, node.Name), typeInfo)
                {
                    IsGlobal = true,
                    IsConst = true,
                    InitialValue = BuildModuleScopeInitializer(
                        node.Value, node.Name, "constant", typeInfo),
                    ModuleName = owningModule,
                    Access = MapAccessModifier(node.Access)
                };
                // Registered like a Dim so a reference binds to THIS instance rather than
                // minting a fresh local that merely shares the name.
                _globalVariables[node.Name] = constVar;
                _moduleGlobals[ModuleGlobalKey(owningModule, node.Name)] = constVar;

                // Add to the module's globals. This used to be first-wins, on the reasoning
                // that "at module scope a repeated name is a genuine redeclaration" — WRONG.
                // Separate Module blocks are separate namespaces, and this dictionary is
                // shared by all of them, so the second Module's constant was silently dropped
                // while the emitted code still referenced it. AddGlobalVariable keeps both by
                // qualifying the key on collision.
                _module?.AddGlobalVariable(constVar);
            }
        }

        /// <summary>
        /// Lowers a MODULE-SCOPE initializer to the single constant that a global's
        /// <see cref="IRVariable.InitialValue"/> is required to be.
        ///
        /// <para>⛔ Both module-scope call sites — a global <c>Dim</c> and a global <c>Const</c> —
        /// used to call <c>node.Initializer.Accept(this)</c> directly, with
        /// <c>_currentFunction</c> null by definition of the branch they sit in. Expression
        /// lowering names its temps through <c>_currentFunction.GetNextTempName()</c>, so EVERY
        /// initializer needing a temp dereferenced null and the compiler died with
        /// <c>Error at line 0: Object reference not set to an instance of an object</c>.
        /// Measured, the crashing set was wide — <c>40 + 2</c>, <c>"a" &amp; "b"</c>,
        /// <c>7 / 2</c>, <c>1 &lt; 2</c>, <c>(1 + 2) * 3</c>, <c>Helper()</c>,
        /// <c>New List(Of Integer)()</c> — and identical on all four backends, because it
        /// happened in the builder before any of them ran.</para>
        ///
        /// <para>⚠ A scratch function gives that lowering somewhere to put its instructions, and
        /// the optimizer's own <c>ConstantFoldingPass</c> then reduces them. Folding has to
        /// happen HERE and not in the optimizer: a global's initializer must be a constant for
        /// the backends to emit it at all, and the optimizer does not run on every path (the
        /// non-optimizing test helper, <c>--O0</c>). An invariant the backends depend on cannot
        /// be established by a pass that is sometimes skipped.</para>
        ///
        /// <para>⚠ The scratch function is deliberately NOT created through
        /// <c>_module.CreateFunction</c>: that registers it, and every backend would emit a
        /// stray function per initialized global.</para>
        ///
        /// <para>⛔ KNOWN GAP, measured rather than assumed: integer-literal division promoted
        /// to Double (<c>Dim G As Double = 7 / 2</c>) is refused although it is arithmetically
        /// constant. <c>/</c> promotes both operands, so the block is
        /// <c>IRCast, IRCast, IRBinaryOp</c> and <c>ConstantFoldingPass</c> does not fold a cast
        /// — the operands never become <c>IRConstant</c>, so neither does the division.
        /// <c>7.0 / 2.0</c> and <c>8 \ 2</c> both fold. Closing it means folding a cast of a
        /// constant, which is a NUMERIC-CONVERSION change and not a crash fix: widening is
        /// lossless, but narrowing has to agree with what the backends emit at run time, and VB's
        /// <c>CInt</c> rounds half-to-even where a C# cast truncates. That deserves its own
        /// characterization across the four backends rather than a ride-along here.</para>
        ///
        /// <para>⛔ What does not fold is REFUSED, not guessed at. <c>Helper()</c> and
        /// <c>New List(Of Integer)()</c> need code to run before first use, which means a module
        /// initializer no backend has — the JavaScript backend already refuses a non-constant
        /// global outright (<c>"a module-level initializer ... that is not a constant"</c>), and
        /// C# and MSIL would have emitted a temp name that is not in scope. One refusal here,
        /// where foldability is decided, is the only way the builder and the backends cannot
        /// disagree about it.</para>
        /// </summary>
        /// <param name="what">"variable" or "constant" — only to word the diagnostic.</param>
        private IRValue BuildModuleScopeInitializer(
            ExpressionNode initializer, string name, string what, TypeInfo declared)
        {
            var folded = TryFoldInitializerToConstant(initializer, name, declared);
            if (folded != null) return NarrowModuleScopeConstant(folded, declared, name, what);

            throw new Exception(
                $"Line {_currentSourceLine}: the module-level {what} '{name}' has an initializer "
                + "that cannot be computed at compile time. Only a constant expression is "
                + "supported at module scope; assign it in Main (or another procedure) instead.");
        }

        /// <summary>
        /// Lower <paramref name="initializer"/> in a throwaway function and fold it to a single
        /// compile-time value, or null when it is not constant.
        ///
        /// <para>⚠ Shared by the two declaration sites that need an initializer to BE a constant
        /// before any backend sees it: module-scope globals
        /// (<see cref="BuildModuleScopeInitializer"/>) and class fields
        /// (<see cref="BuildConstantFieldInitializer"/>). They differ in what they do when this
        /// returns null, not in what counts as constant — one place to decide foldability is the
        /// only way the two cannot drift apart.</para>
        ///
        /// <para>⚠ A scratch function gives expression lowering somewhere to put its
        /// instructions. Without one, lowering names its temps through
        /// <c>_currentFunction.GetNextTempName()</c>, so every initializer needing a temp
        /// dereferenced null and the compiler died with <c>Error at line 0: Object reference not
        /// set to an instance of an object</c>. It is deliberately NOT created through
        /// <c>_module.CreateFunction</c>: that registers it, and every backend would emit a stray
        /// function per initialized declaration.</para>
        ///
        /// <para>⚠ Folding has to happen HERE and not in the optimizer: the initializer must be a
        /// constant for the backends to emit it at all, and the optimizer does not run on every
        /// path (the non-optimizing test helper, <c>--O0</c>). An invariant the backends depend on
        /// cannot be established by a pass that is sometimes skipped.</para>
        ///
        /// <para>⛔ <c>CInt(...)</c> / <c>CDbl(...)</c> are NOT casts — measured, they lower to an
        /// IRCall, so neither pass touches them and they do not fold. That is a separate gap
        /// (constant-folding the conversion FUNCTIONS) and for CInt it is a welcome one, because
        /// the backends do not agree on what it means.</para>
        /// </summary>
        private IRValue TryFoldInitializerToConstant(
            ExpressionNode initializer, string name, TypeInfo declared)
        {
            var savedFunction = _currentFunction;
            var savedBlock = _currentBlock;

            var scratch = new IRFunction($"<init>{name}", new TypeInfo("Void", TypeKind.Void));
            _currentFunction = scratch;
            _currentBlock = scratch.CreateBlock("entry");

            try
            {
                var conditionalsBefore = _conditionalLowerings;
                initializer.Accept(this);

                // #123: an If(c, a, b) is control flow — its value is a carrier written in two
                // blocks, and the fold below reads only the LAST block, which would hand back the
                // carrier of a function that is thrown away. Not constant, so the caller refuses it.
                if (_conditionalLowerings != conditionalsBefore) return null;

                // ⛔ THE COERCION THE GLOBAL PATH NEVER HAD, and the whole reason a module-scope
                // `Dim v As Integer = 7.9` produced GARBAGE. The LOCAL branch of
                // Visit(VariableDeclarationNode) has always coerced to the DECLARED type; this one
                // stored whatever the initializer happened to carry, so a Double literal went
                // straight into an Integer global and each backend reinterpreted its bits. Measured
                // on MSIL at module scope, `Dim v As T = 7.9` printed: Byte 154, SByte -102, Short
                // and UShort an EMPTY STRING, Integer -1717986918, UInteger 2576980378, Long and
                // ULong 4620580627691444634 — which is the IEEE-754 bit pattern of 7.9 read as an
                // integer. The same declarations as LOCALS printed 7 throughout.
                var lowered = CoerceToDeclaredType(_expressionResult, declared);
                var emitted = _currentBlock.Instructions;

                // Nothing emitted: the expression was already a self-contained value — a literal,
                // or a reference to an already-constant global. This is the shape that always
                // worked, and it must keep taking the value lowering produced rather than anything
                // folded. Note this can be a NON-constant IRValue; each caller decides whether it
                // can use one.
                if (emitted.Count == 0) return lowered;

                // #123: a module-level Const is a leaf of a constant expression, as in VB —
                // `Dim ballVY As Single = BALL_SPEED / 2` (Samples/Pong) was refused as "cannot be
                // computed at compile time" because a read of BALL_SPEED lowers to its global, which
                // no fold pass looks through. Each read of a Const global whose OWN initializer
                // already folded is replaced by that value first. Only initializers that were
                // refused change: before this, a Const operand always left the fold incomplete.
                SubstituteFoldedConstGlobals(emitted);

                var scratchModule = new IRModule("<init>");
                scratchModule.Functions.Add(scratch);

                // ⚠ A FIXPOINT over both passes, because neither order alone is enough, measured
                // on two shapes that need OPPOSITE orders:
                //   `7 / 2`        -- the casts must fold first; until they do, the division's
                //                     operands are IRCast and TryFoldBinary declines them.
                //   `(1 + 2) / 4`  -- the addition must fold first; until it does, the promoting
                //                     cast's operand is an IRBinaryOp rather than a constant.
                // Alternating until nothing changes covers both without caring which it was handed.
                // Bounded so a pass reporting a modification without making progress cannot spin.
                var folding = new Optimization.ConstantFoldingPass();
                var wideningCasts = new Optimization.WideningCastFoldingPass();
                for (var round = 0; round < 16; round++)
                {
                    var changed = folding.Run(scratchModule);
                    changed |= wideningCasts.Run(scratchModule);
                    if (!changed) break;
                }

                // Folding rewrites each instruction in place, so a fully constant expression leaves
                // a list of nothing but constants, and the LAST one is the result: lowering is
                // bottom-up and the outermost operation is emitted last.
                return emitted.All(i => i is IRConstant)
                    ? (IRValue)emitted[emitted.Count - 1]
                    : null;
            }
            finally
            {
                // In a finally because a caller may turn "not constant" into a thrown diagnostic,
                // and the builder's cursor must not be left pointing at the scratch block either
                // way. The original inline version restored before folding; folding reads the
                // scratch MODULE, not the cursor, so restoring after it is equivalent.
                _currentFunction = savedFunction;
                _currentBlock = savedBlock;
            }
        }

        /// <summary>
        /// #123 — for <see cref="TryFoldInitializerToConstant"/> only: rewrites, in the SCRATCH
        /// function's instructions, every operand that reads a module-level <c>Const</c> whose
        /// initial value is already a constant into a copy of that constant. The operand kinds are
        /// exactly those the fixpoint's two passes fold (binary, compare, unary, cast); a Const read
        /// anywhere else still leaves the fold incomplete, and the caller still refuses it.
        /// </summary>
        private static void SubstituteFoldedConstGlobals(IEnumerable<IRInstruction> instructions)
        {
            static IRValue Folded(IRValue operand) =>
                operand is IRVariable { IsGlobal: true, IsConst: true, InitialValue: IRConstant value }
                    ? new IRConstant(value.Value, value.Type)
                    : operand;

            foreach (var instruction in instructions)
            {
                switch (instruction)
                {
                    case IRBinaryOp binary:
                        binary.Left = Folded(binary.Left);
                        binary.Right = Folded(binary.Right);
                        break;
                    case IRCompare compare:
                        compare.Left = Folded(compare.Left);
                        compare.Right = Folded(compare.Right);
                        break;
                    case IRUnaryOp unary:
                        unary.Operand = Folded(unary.Operand);
                        break;
                    case IRCast cast:
                        cast.Value = Folded(cast.Value);
                        break;
                }
            }
        }

        public void Visit(TypeDefineNode node)
        {
            // Type aliases don't generate IR
        }

        // ====================================================================
        // Classes and Types
        // ====================================================================

        public void Visit(ClassNode node)
        {
            // Create IR class structure
            var irClass = new IRClass(node.Name)
            {
                BaseClass = node.BaseClass,
                Namespace = _currentNamespace,
                IsAbstract = node.IsAbstract,
                IsExtern = node.IsExtern
            };

            // Copy generic parameters and constraints
            foreach (var genericParam in node.GenericParameters)
            {
                irClass.GenericParameters.Add(genericParam);
            }
            if (node.GenericTypeParams != null)
            {
                foreach (var typeParam in node.GenericTypeParams)
                {
                    irClass.GenericTypeParams.Add(typeParam);
                }
            }

            foreach (var iface in node.Interfaces)
            {
                irClass.Interfaces.Add(iface);
            }

            _module.Classes[node.Name] = irClass;

            // ⛔ Saved and RESTORED, not cleared at the end: a class nested inside another is
            // visited from the outer class's member loop below, and clearing left every outer
            // member declared AFTER it built with no class at all. Measured before, with a
            // property declared after a nested class: CS0103 on its backing field on C#, `3` for
            // `21` on JavaScript and MSIL, "use of undeclared identifier '_v'" on C++; and a bare
            // property used after one lowered to a variable (Invariant F). It would also leave
            // `Me` typed as nothing — MeOfCurrentMember's one answer is only as good as this name.
            var enclosingClassName = _currentClassName;
            var enclosingClassMethodNames = _currentClassMethodNames;
            var enclosingPropertyInitializers = _currentClassPropertyInitializers;
            _currentClassName = node.Name;

            // #210: every auto-property initializer of THIS class, folded once, in declaration
            // order, before the member loop — a constructor declared above the property it
            // initializes needs it first. Saved and restored with the class name, for the same
            // nested-class reason.
            _currentClassPropertyInitializers = FoldPropertyInitializers(node);

            // ⛔ Taken from the AST, BEFORE the loop below, and not from irClass.Methods — that list
            // is filled as each member is PROCESSED, so a constructor declared above the method it
            // calls (the shape every form has: New() then InitializeComponent()) would look up a
            // method that is not in the IR yet. See IsCurrentClassMethod.
            _currentClassMethodNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var member in node.Members)
            {
                switch (member)
                {
                    case FunctionNode f when !string.IsNullOrEmpty(f.Name):
                        _currentClassMethodNames.Add(f.Name);
                        break;
                    case SubroutineNode s when !string.IsNullOrEmpty(s.Name):
                        _currentClassMethodNames.Add(s.Name);
                        break;
                }
            }

            // Process members - they will populate the IRClass
            foreach (var member in node.Members)
            {
                if (member is VariableDeclarationNode varDecl)
                {
                    // Add as field
                    var fieldType = _semanticAnalyzer.GetNodeType(varDecl);
                    var field = new IRField
                    {
                        Name = varDecl.Name,
                        Type = fieldType,
                        Access = MapAccessModifier(varDecl.Access),
                        IsStatic = varDecl.IsStatic,
                        Initializer = BuildConstantFieldInitializer(varDecl.Initializer, fieldType, varDecl.Name)
                    };
                    irClass.Fields.Add(field);
                }
                else if (member is FunctionNode funcNode)
                {
                    // Process function and add as method
                    var declaredAt = _module.Functions.Count;
                    member.Accept(this);

                    var method = new IRMethod
                    {
                        Name = funcNode.Name,
                        ReturnType = _semanticAnalyzer.GetNodeType(funcNode),
                        Access = MapAccessModifier(funcNode.Access),
                        IsStatic = funcNode.IsStatic,
                        IsVirtual = funcNode.IsVirtual,
                        IsOverride = funcNode.IsOverride,
                        IsAbstract = funcNode.IsAbstract,
                        IsSealed = funcNode.IsSealed,
                        Implementation = MemberFunctionAt(declaredAt)
                    };
                    // Copy generic parameters
                    foreach (var genericParam in funcNode.GenericParameters)
                    {
                        method.GenericParameters.Add(genericParam);
                    }
                    irClass.Methods.Add(method);
                }
                else if (member is SubroutineNode subNode)
                {
                    // Process subroutine and add as method
                    var declaredAt = _module.Functions.Count;
                    member.Accept(this);

                    var method = new IRMethod
                    {
                        Name = subNode.Name,
                        ReturnType = new TypeInfo("Void", TypeKind.Void),
                        Access = MapAccessModifier(subNode.Access),
                        IsStatic = subNode.IsStatic,
                        IsVirtual = subNode.IsVirtual,
                        IsOverride = subNode.IsOverride,
                        IsAbstract = subNode.IsAbstract,
                        IsSealed = subNode.IsSealed,
                        Implementation = MemberFunctionAt(declaredAt)
                    };
                    // Copy generic parameters
                    foreach (var genericParam in subNode.GenericParameters)
                    {
                        method.GenericParameters.Add(genericParam);
                    }
                    irClass.Methods.Add(method);
                }
                else if (member is ConstructorNode ctorNode)
                {
                    // Process constructor. Its base call, when it has arguments, is an instruction
                    // of the implementation itself (ADR-0016 D1) — nothing to carry over here.
                    var declaredAt = _module.Functions.Count;
                    member.Accept(this);

                    // ⭐ #208: `Shared Sub New` is the TYPE INITIALIZER, never an instance
                    // constructor — see IRClass.TypeInitializer. The analyzer refuses a second one
                    // (BC30269), so there is nothing here to overwrite.
                    if (ctorNode.IsShared)
                    {
                        irClass.TypeInitializer = MemberFunctionAt(declaredAt);
                        continue;
                    }

                    var ctor = new IRConstructor
                    {
                        Access = MapAccessModifier(ctorNode.Access),
                        Implementation = MemberFunctionAt(declaredAt)
                    };

                    irClass.Constructors.Add(ctor);
                }
                else if (member is PropertyNode propNode)
                {
                    // Process property
                    var prop = new IRProperty
                    {
                        Name = propNode.Name,
                        Type = propNode.PropertyType != null
                            ? _semanticAnalyzer.GetNodeType(propNode)
                            : new TypeInfo("Object", TypeKind.Class),
                        Access = MapAccessModifier(propNode.Access),
                        IsStatic = propNode.IsStatic,
                        IsReadOnly = propNode.IsReadOnly,
                        IsWriteOnly = propNode.IsWriteOnly,
                        IsVirtual = propNode.IsVirtual,
                        IsOverride = propNode.IsOverride,
                        // #210: a SHARED initializer is placed by each backend beside the
                        // property's storage, as a Shared field's is; an instance one never lands
                        // here — it is a store in every constructor (EmitPropertyInitializers).
                        Initializer = propNode.IsStatic
                            ? _currentClassPropertyInitializers.FirstOrDefault(i => i.Property == propNode).Value
                            : null
                    };

                    // Generate getter/setter methods
                    member.Accept(this);

                    // Find the generated getter/setter functions
                    var getterName = $"{node.Name}.get_{propNode.Name}";
                    var setterName = $"{node.Name}.set_{propNode.Name}";
                    prop.Getter = _module.Functions.FirstOrDefault(f => f.Name == getterName);
                    prop.Setter = _module.Functions.FirstOrDefault(f => f.Name == setterName);

                    irClass.Properties.Add(prop);
                }
                else if (member is ConstantDeclarationNode constNode)
                {
                    // ⛔ A class Const REACHED THE else BELOW before this arm existed, and
                    // Visit(ConstantDeclarationNode) with no _currentFunction takes its
                    // MODULE-SCOPE branch — so the constant was emitted as a global. Measured on
                    // C++: `int32_t K = 9;` landed after the class, so a method reading it failed
                    // with "use of undeclared identifier 'K'", and two classes each declaring
                    // `Const K` emitted two globals of that name — "redefinition of 'K'". A class
                    // constant is a MEMBER, and the flat global table has no room for that.
                    //
                    // ⚠ Lowered to a STATIC field carrying the folded value, which is what a VB
                    // class Const is: one per type, not per instance. That reuses the static
                    // member path every backend already has (C++'s out-of-class definition, MSIL's
                    // type initializer) rather than teaching each one a new member kind — and the
                    // initializer goes through the SAME BuildConstantFieldInitializer every other
                    // field uses, so a Const and a field agree about what a constant expression is,
                    // including refusing the same ones.
                    var constType = _semanticAnalyzer.GetNodeType(constNode)
                                    ?? new TypeInfo(constNode.Type?.Name ?? "Integer", TypeKind.Primitive);
                    irClass.Fields.Add(new IRField
                    {
                        Name = constNode.Name,
                        Type = constType,
                        Access = MapAccessModifier(constNode.Access),
                        IsStatic = true,
                        Initializer = BuildConstantFieldInitializer(
                            constNode.Value, constType, constNode.Name)
                    });
                }
                else
                {
                    member.Accept(this);
                }
            }

            SynthesizeImplicitConstructor(node, irClass);

            _currentClassName = enclosingClassName;
            _currentClassMethodNames = enclosingClassMethodNames;
            _currentClassPropertyInitializers = enclosingPropertyInitializers;
        }

        /// <summary>
        /// #210: the auto-property initializers of the class being built (<see cref="FoldPropertyInitializers"/>),
        /// or empty outside a class.
        /// </summary>
        private List<(PropertyNode Property, IRConstant Value)> _currentClassPropertyInitializers = new();

        /// <summary>
        /// #210: each <c>Property P As T = value</c> of <paramref name="node"/>, its value folded to a
        /// constant by the SAME helper a field initializer goes through
        /// (<see cref="BuildConstantFieldInitializer"/>) — so a property and the field written in its
        /// place agree about what is constant, including refusing the same shapes (<c>Twice(3)</c>,
        /// <c>New List(Of Integer)</c>), with the same message naming the property.
        /// Only auto-properties: the analyzer refuses the rest (BC36714) before the IR is built.
        /// </summary>
        private List<(PropertyNode Property, IRConstant Value)> FoldPropertyInitializers(ClassNode node)
        {
            var folded = new List<(PropertyNode Property, IRConstant Value)>();
            foreach (var member in node.Members)
            {
                if (member is not PropertyNode { IsAuto: true, Initializer: not null } prop) continue;
                var type = prop.PropertyType != null
                    ? _semanticAnalyzer.GetNodeType(prop) ?? new TypeInfo("Object", TypeKind.Class)
                    : new TypeInfo("Object", TypeKind.Class);
                folded.Add((prop, BuildConstantFieldInitializer(prop.Initializer, type, prop.Name, "property")));
            }
            return folded;
        }

        /// <summary>
        /// #210: runs the INSTANCE auto-property initializers of the class being built, in declaration
        /// order, as the stores <c>Me.P = value</c> — at the current point of a constructor, which its
        /// two callers make the point right after the base call: <see cref="Visit(ConstructorNode)"/>
        /// and <see cref="SynthesizeImplicitConstructor"/>.
        ///
        /// <para>⭐ That is VB's rule, measured against vbc: an instance initializer runs in every
        /// constructor, after the base constructor, and it is an assignment THROUGH THE PROPERTY —
        /// `Overridable Property V As Integer = 1` in a base reaches a derived class's Set ("derived
        /// set 1"), and a base constructor reading V afterwards sees 1. The node is exactly the one the
        /// qualified spelling <c>Me.P = value</c> lowers to, so every backend already knows it: a setter
        /// call for an accessor-backed property, the member itself for a plain one, the backing storage
        /// for a ReadOnly one (VB's constructor exception, task #178). No backend reads anything new.</para>
        ///
        /// <para>⚠ Not through the backends' field-initializer placement. That placement is BEFORE the
        /// base call on C# (a C# initializer) and after <c>super()</c> as a class field on JavaScript —
        /// measured with a FIELD read from a base constructor through an Overridable method (P07f):
        /// vbc says 0, C# 5, JavaScript undefined — and it stores storage, never a setter. A property
        /// initializer placed there would inherit both.</para>
        ///
        /// <para>⚠ The field initializers of the same class run first (each backend's prologue), so a
        /// property and a field interleaved in the source run fields-then-properties. With constant
        /// initializers that order is observable only through a derived Set that reads a field of the
        /// same object — stated, not handled.</para>
        /// </summary>
        private void EmitPropertyInitializers()
        {
            foreach (var (property, value) in _currentClassPropertyInitializers)
            {
                if (property.IsStatic) continue;   // the type's, not this instance's: IRProperty.Initializer
                // A fresh constant per constructor: an IR value is never shared between functions.
                // Stamped with the DECLARATION's line, where a debugger steps for it (as vbc's
                // sequence point does) — the constructor's own line is not where it is written.
                EmitInstruction(new IRFieldStore(MeOfCurrentMember(), property.Name, new IRConstant(value.Value, value.Type))
                {
                    SourceLine = SourceLineOf(property.Line)
                });
            }
        }

        /// <summary>
        /// Gives a class that declares NO constructor a real one, when its base constructor takes
        /// <c>Optional</c> parameters the implicit base call has to fill.
        ///
        /// <para>⛔ Without it, <c>Inherits Base</c> against
        /// <c>Sub New(Optional a As Integer = 3)</c> is a legal program — the analyzer accepts it,
        /// correctly, because the base IS callable with no arguments — that EVERY backend
        /// miscompiled. There was no <c>IRConstructor</c> to carry the filled arguments, so each
        /// backend fell back to inventing a bare no-argument base call: measured, C# emitted
        /// <c>class Derived : Base</c> with no constructor at all and got <b>CS7036</b>, and MSIL
        /// threw <c>MissingMethodException: Void Base..ctor()</c>.</para>
        ///
        /// <para>⚠ The synthesized constructor is a REAL one — its own <c>IRFunction</c> with an
        /// entry block and a return — not an <c>IRConstructor</c> with a null Implementation.
        /// Deliberately: the shape a declared empty <c>Public Sub New()</c> produces is already
        /// exercised by all four backends, and only MSIL has a synthesize-a-default path at all
        /// (C#, JavaScript and C++ lean on their target language's implicit constructor). Handing
        /// them something no declared constructor ever looks like is how one of them would break in
        /// a way no test covers.</para>
        ///
        /// <para>⚠ <c>_currentFunction</c> is pointed at the synthesized function BEFORE the fill,
        /// so that a default which is an EXPRESSION rather than a literal
        /// (<c>Optional b As Integer = 2 + 3</c>) emits its instructions into this constructor's
        /// body, where they run before the base call consumes them — not into whatever function
        /// happened to be current.</para>
        ///
        /// <para>⚠ Does nothing unless there is something to fill: a base with no parameters, or no
        /// base at all, leaves <c>Constructors</c> empty exactly as before and the backends keep
        /// synthesizing their own default. That early-out is invisible at RUN time — measured, an
        /// empty synthesized constructor and the default each backend invents behave identically —
        /// so <c>BaseConstructorDiagnosticTests.NothingToFill_MeansNoSynthesizedConstructor</c>
        /// asserts the IR structurally instead, and removing either early-out fails it.</para>
        /// </summary>
        private void SynthesizeImplicitConstructor(ClassNode node, IRClass irClass)
        {
            // ⚠ `Constructors.Count > 0` is REDUNDANT with the analyzer today and kept anyway:
            // the analyzer records a class-level binding only for a class that declares no
            // constructor, so it cannot currently fire. Depending on another component's filter to
            // stay exactly as it is, rather than saying the condition here, is the coupling that
            // made the old `UnambiguousConstructorParameters` silently order-dependent. No test
            // can hold this one — it is a fail-safe that does nothing, kept with that said plainly.
            //
            // The parameter-count line IS held, structurally, by
            // BaseConstructorDiagnosticTests.NothingToFill_MeansNoSynthesizedConstructor: it is the
            // only thing stopping a class with nothing to fill from acquiring a constructor it does
            // not need. Note it carries BOTH of that test's shapes, not just the one it is named
            // for — a base declaring no constructor at all records no binding, so `implicitBase`
            // arrives null and the `?.` half of this same line is what stops it. The TryGetValue
            // line cannot be mutated away on its own (it declares `implicitBase`), so it is not
            // separately measurable; it is the lookup, not a third guard.
            //
            // ⚠ There is deliberately NO fourth guard for "the fill produced nothing". Measured by
            // mutation: with the fill emptied, every test still passed, because an empty
            // synthesized constructor behaves exactly like the default each backend invents. A
            // guard protecting nothing observable is a guard no test can hold.
            //
            // #210: the other thing a class with no constructor can need one for is an INSTANCE
            // auto-property initializer — VB runs it in the implicit constructor, after the base
            // call, and there is no other place to put the store (EmitPropertyInitializers). Such a
            // class is synthesized a constructor whether or not there is a base call to fill; with
            // nothing to fill, the base call stays the implicit one each backend emits itself.
            var initializesProperties = _currentClassPropertyInitializers.Any(i => !i.Property.IsStatic);
            if (irClass.Constructors.Count > 0) return;
            if (!_semanticAnalyzer.ConstructorBindings.TryGetValue(node, out var implicitBase) && !initializesProperties) return;
            if ((implicitBase?.Parameters == null || implicitBase.Parameters.Count == 0) && !initializesProperties) return;

            var scope = EnterProcedureScope();
            _currentFunction = _module.CreateFunction(
                $"{node.Name}__ctor", new TypeInfo("Void", TypeKind.Void));
            _currentFunction.SourceFilePath = _sourceFilePath;
            _currentBlock = _currentFunction.CreateBlock("entry");

            var baseArgs = new List<IRValue>();
            var baseByRef = new List<bool>();
            AppendOmittedOptionalArguments(baseArgs, baseByRef, implicitBase);
            CopyInByRefArguments(baseArgs, baseByRef, implicitBase);
            EmitBaseConstructorCall(baseArgs, baseByRef);
            EmitPropertyInitializers();

            if (!_currentBlock.IsTerminated())
            {
                EmitInstruction(new IRReturn());
            }
            ExitProcedureScope(scope);

            // ⚠ Cleared, not save/restored. Measured with a diagnostic: `_currentFunction` is
            // NULL every time this runs — a class is never visited while a function is current,
            // in a Module or a Namespace alike — so a save/restore pair would be restoring null
            // to null. Clearing is what `Visit(ConstructorNode)` does at its own end.
            //
            // The clear is load-bearing, and a test holds it: `Visit(VariableDeclarationNode)`
            // decides global-versus-local on `_currentFunction == null` alone, so leaking the
            // synthesized function sends the next module-level `Dim` down the LOCAL branch — no
            // static field is emitted and the program dies with InvalidProgramException. Dropping
            // these two lines fails MsilBaseConstructorTests
            // .TheSynthesizedConstructor_DoesNotLeakIntoTheNextModuleGlobal and nothing else.
            var synthesized = _currentFunction;
            _currentFunction = null;
            _currentBlock = null;

            var ctor = new IRConstructor
            {
                Access = AccessModifier.Public,
                Implementation = synthesized,
            };
            irClass.Constructors.Add(ctor);
        }

        /// <summary>
        /// ⭐ ADR-0016 D1: the base-constructor call as an INSTRUCTION, emitted right after its
        /// arguments were evaluated into the current block — the constructor's PROLOGUE — and
        /// before anything of the body. Its arguments are its operands, so the capture analysis,
        /// <c>UsesOf</c>, DCE, CSE and the verifier all see them where they are used; before this
        /// they lived in a list outside every block (#170, #240).
        ///
        /// <para>Only when there ARE arguments — written ones, or Optional defaults filled for an
        /// implicit call. The parameterless base call (written <c>MyBase.New()</c> or implicit) is
        /// emitted by each backend on its own, exactly as before, which keeps every program with no
        /// base arguments byte-identical by construction.</para>
        /// </summary>
        private void EmitBaseConstructorCall(List<IRValue> baseArgs, List<bool> baseByRef = null)
        {
            if (baseArgs == null || baseArgs.Count == 0) return;
            EmitInstruction(new IRBaseConstructorCall(baseArgs, baseByRef));
        }

        /// <summary>
        /// Whether parameter <paramref name="index"/> of <paramref name="callee"/> — the symbol the
        /// analyzer bound the call to — is ByRef: the flag every call arm records in its
        /// <c>ByRefArguments</c>, indexed in lockstep with the arguments. False past the parameter
        /// list and for an unbound callee.
        /// </summary>
        private static bool IsByRefParameter(Symbol callee, int index)
        {
            var parameters = callee?.Parameters;
            return parameters != null && index >= 0 && index < parameters.Count && parameters[index].IsByRef;
        }

        /// <summary>Numbers the <c>__copyin{n}</c> carriers of <see cref="CopyInByRefArguments"/>.</summary>
        private int _copyInCounter;

        /// <summary>
        /// #144 — VB's rule for a ByRef parameter given a value with NO STORAGE of its own (a
        /// literal, an expression, a call result, a <c>Const</c>, an omitted Optional's default):
        /// the value is evaluated into a TEMPORARY, the temporary is passed by reference, and the
        /// callee's write back is discarded. Each such argument of a call is replaced
        /// here by a carrier local, <c>__copyin{n}</c>, declared exactly as the <c>AndAlso</c> /
        /// <c>++</c> carriers are, typed as the parameter and flagged
        /// <see cref="IRVariable.IsByRefCopyIn"/>; its flag in <paramref name="byRefFlags"/> is set.
        /// Every backend then sees a variable — C# <c>ref</c>, MSIL <c>ldloca</c>, a C++ lvalue —
        /// and JavaScript, which has no references, passes it by value, which is the same program.
        ///
        /// <para>⛔ Without it the ByRef constructor declaration made <c>New Box(5)</c> CS1510 on C#
        /// and a named refusal on MSIL — a program that ran (by accident, through the by-value
        /// lowering this task removed) stopped building.</para>
        ///
        /// <para>Every call to a procedure the program declares: constructors (<c>New</c>,
        /// <c>MyBase.New</c>) and, since <c>Bump(41)</c> was CS1510 on C#, ordinary, instance and
        /// base calls. A resolved .NET target is left alone.</para>
        ///
        /// <para>An argument WITH storage — a variable, a field, an array element or a collection
        /// element — is left as it is, so the write reaches it; so is anything outside a function
        /// body or inside a <c>When</c> guard, where no carrier can be declared.</para>
        /// </summary>
        private void CopyInByRefArguments(List<IRValue> arguments, List<bool> byRefFlags, Symbol callee)
        {
            if (_currentFunction == null || _currentBlock == null || _suppressEmit) return;

            for (var i = 0; i < arguments.Count; i++)
            {
                if (!IsByRefParameter(callee, i) || HasStorage(arguments[i])) continue;

                // Typed as the PARAMETER (a ByRef `T` of a generic class is refused by the analyzer
                // before it gets here — "Argument 1 of type 'Integer' is not compatible with
                // parameter 'x' of type 'T'", measured — so the declared type is a call-site type).
                var carrierType = callee.Parameters[i].Type ?? arguments[i]?.Type;
                var carrier = CreateVariable($"__copyin{_copyInCounter++}", carrierType, _nextVersion++);
                carrier.IsByRefCopyIn = true;
                PushVariableVersion(carrier.Name, carrier);
                _currentFunction.LocalVariables.Add(carrier);
                EmitInstruction(new IRAssignment(carrier, CoerceToDeclaredType(arguments[i], carrierType)));

                arguments[i] = carrier;
                while (byRefFlags.Count <= i) byRefFlags.Add(false);
                byRefFlags[i] = true;
            }
        }

        /// <summary>Whether a lowered argument names STORAGE a ByRef parameter can write back
        /// into: a (non-<c>Const</c>) variable, a field, an array element or an indexer element.
        /// Anything else is a value — see <see cref="CopyInByRefArguments"/>.</summary>
        private static bool HasStorage(IRValue argument) => argument switch
        {
            IRVariable variable => !variable.IsConst,
            IRFieldAccess => true,
            IRLoad { Address: IRGetElementPtr } => true,
            IRIndexerAccess => true,
            _ => false,
        };

        // ====================================================================
        // #209 — a PROPERTY passed ByRef: VB's copy-in / copy-out
        // ====================================================================

        /// <summary>
        /// One property argument of one call that is passed to a <c>ByRef</c> parameter and has
        /// to be written back once the call returns (see <see cref="CopyOutPropertyArgument"/>).
        /// </summary>
        private sealed class PropertyCopyOut
        {
            /// <summary>The written argument: <c>b.P</c> / <c>Me.P</c> / <c>Box.P</c>, or a bare <c>P</c>.</summary>
            public ExpressionNode Argument;
            /// <summary>The local the property's value was read into and passed by reference.</summary>
            public IRVariable Carrier;
            /// <summary>The carrier's assignment — where the getter's value was taken.</summary>
            public IRAssignment Anchor;
            /// <summary>Qualified form only: the receiver the getter ran on, and its spelling.</summary>
            public IRValue Receiver;
            public string MemberName;
            /// <summary>Qualified form only: the receiver as a #203 operand read, for a receiver
            /// variable the call itself may rebind (<c>Swap(b.P, b)</c>).</summary>
            public OperandRead ReceiverRead;
        }

        /// <summary>Numbers the <c>__copyout{n}</c> carriers of <see cref="CopyOutPropertyArgument"/>
        /// and <see cref="PinCopyOutOperand"/>.</summary>
        private int _copyOutCounter;

        /// <summary>The constructor whose <c>MyBase.New(...)</c> arguments are being lowered — its
        /// prologue (ADR-0016) — or null. A lambda in those arguments is a function of its own and is
        /// not the prologue.</summary>
        private IRFunction _baseConstructorPrologue;

        /// <summary>Whether <paramref name="argument"/> is a property this call copies in and back out —
        /// the analyzer's one answer (<see cref="SemanticAnalyzer.IsCopyOutPropertyArgument"/>), shared
        /// with its BL4004 refusal. In a <c>MyBase.New</c> argument list (the constructor's prologue,
        /// <see cref="_baseConstructorPrologue"/>; a lambda there is a function of its own) only an
        /// accessor-backed property is one: a plain auto-property lowers there exactly as before #209.</summary>
        private bool IsPropertyArgument(ExpressionNode argument, out bool writable)
        {
            writable = false;
            return _semanticAnalyzer != null && _semanticAnalyzer.IsCopyOutPropertyArgument(argument,
                inBaseConstructorArguments: _currentFunction != null
                    && ReferenceEquals(_currentFunction, _baseConstructorPrologue),
                out writable);
        }

        /// <summary>
        /// ⭐ #209 — VB's rule for a PROPERTY passed to a <c>ByRef</c> parameter: a property is an
        /// accessor call, not storage, so VB reads it (the Get) into a temporary, passes the
        /// temporary by reference, and after the call writes the temporary back through the Set —
        /// Get, then the call, then Set. A <c>ReadOnly</c> property is read and passed the same way
        /// and NOT written back, with no diagnostic.
        ///
        /// <para>⛔ Before, the IR passed the property's value — the getter's temp, or the
        /// property's bare name — as if it were storage, and each backend did something different
        /// with it: C++ wrote the callee's change into the getter's temp and dropped it (a silent
        /// wrong answer — <c>Bump(b.P)</c> printed 10 for 22), C# emitted <c>ref b.P</c> (CS0206),
        /// MSIL refused it, and C++ passed a plain auto-property's FIELD, which is right at the end
        /// but lets the callee see its own writes through the object mid-call, which VB's copy does
        /// not.</para>
        ///
        /// <para>Here the value is copied into a carrier, <c>__copyout{n}</c>, declared exactly as the
        /// <c>__copyin</c> and <c>__snap</c> carriers are (pushed, so the name is reserved —
        /// ADR-0018 — and in <see cref="IRFunction.LocalVariables"/>, so every backend declares it),
        /// and the carrier stands in for the argument: an ordinary local passed by reference, which
        /// every backend already handles. A writable property is recorded in
        /// <paramref name="copyOuts"/>; <see cref="CompletePropertyCopyOuts"/> writes it back after
        /// the call. Returns the value unchanged for anything it was not taught — the argument
        /// then lowers exactly as before.</para>
        ///
        /// <para>⚠ The carrier is NOT flagged <see cref="IRVariable.IsByRefCopyIn"/>: that flag means
        /// "VB discards the write-back", which JavaScript and the C# constructor path render by
        /// value, and a writable property's write-back is the point. JavaScript still refuses a
        /// ByRef parameter (BL7002).</para>
        /// </summary>
        private IRValue CopyOutPropertyArgument(ExpressionNode argument, IRValue value, bool writable,
            ref List<PropertyCopyOut> copyOuts)
        {
            if (_currentFunction == null || _currentBlock == null || _suppressEmit) return value;
            if (value?.Type == null || value.Type.Kind == TypeKind.Foreign) return value;

            // The shapes the read lowers to: the qualified form is always the getter's
            // IRFieldAccess; the bare form is that same node (an accessor-backed property, ADR-0007)
            // or the property's name as a variable (a plain auto-property).
            var getter = value as IRFieldAccess;
            if (argument is MemberAccessExpressionNode && getter == null) return value;
            if (argument is IdentifierExpressionNode && getter == null && value is not IRVariable) return value;

            var carrier = DeclareCopyOutCarrier(value.Type);
            var anchor = new IRAssignment(carrier, value);
            EmitInstruction(anchor);
            if (!writable) return carrier;

            var copyOut = new PropertyCopyOut { Argument = argument, Carrier = carrier, Anchor = anchor };
            if (argument is MemberAccessExpressionNode member)
            {
                copyOut.Receiver = getter.Object;
                copyOut.MemberName = getter.FieldName;
                // A REFERENCE-typed receiver is the object VB writes back to, taken before the
                // call: a value-typed one must be written in place, never through a copy.
                var receiverKind = getter.Object?.Type?.Kind;
                if (receiverKind == TypeKind.Class || receiverKind == TypeKind.Interface)
                    copyOut.ReceiverRead = ReadOperand(member.Object, getter.Object);
            }

            (copyOuts ??= new List<PropertyCopyOut>()).Add(copyOut);
            return carrier;
        }

        /// <summary>A <c>__copyout{n}</c> carrier: declared as the <c>__snap</c> carriers are.</summary>
        private IRVariable DeclareCopyOutCarrier(TypeInfo type)
        {
            var carrier = CreateVariable($"__copyout{_copyOutCounter++}", type, _nextVersion++);
            PushVariableVersion(carrier.Name, carrier);
            _currentFunction.LocalVariables.Add(carrier);
            return carrier;
        }

        /// <summary>
        /// Takes <paramref name="value"/> — an operand already built — into a <c>__copyout{n}</c>
        /// carrier HERE, and returns the carrier to stand in for it; anything that is not an
        /// instruction's result (a constant, a variable), or has no declarable type, comes back
        /// unchanged. A call is RENAMED to the carrier (<see cref="TryRenameToVariable"/>), as a
        /// <c>Dim</c> initialiser is, so it stays one statement.
        ///
        /// <para>Needed because the C# backend inlines a single-use value at its USE: the carrier's
        /// assignment and the write-back are statements, so without this <c>Two(Seed(1), b.P)</c>
        /// ran the property's Get before <c>Seed(1)</c>, and <c>r = F(b.P) + 1</c> ran the Set
        /// before <c>F</c>. Every other backend evaluates a temp where it stands, and the copy is
        /// only a copy there.</para>
        /// </summary>
        private IRValue PinCopyOutOperand(IRValue value)
        {
            if (value == null || value is IRConstant || value is IRVariable) return value;
            if (value.Type == null || value.Type.Kind == TypeKind.Foreign
                || string.Equals(value.Type.Name, "Void", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrEmpty(value.Name)) return value;
            if (_currentFunction == null || _currentBlock == null || _suppressEmit) return value;
            // The base call's prologue is closed and expression-only (ADR-0016 D5(c)): a renamed call
            // is a write it does not admit, and C# — the backend a pin is for — refuses any
            // prologue statement by name anyway.
            if (ReferenceEquals(_currentFunction, _baseConstructorPrologue)) return value;

            var carrier = DeclareCopyOutCarrier(value.Type);
            if (!TryRenameToVariable(value, carrier))
                EmitInstruction(new IRAssignment(carrier, value));
            return carrier;
        }

        /// <summary>
        /// Before a property argument's Get runs, every EARLIER by-value argument (from index
        /// <paramref name="from"/>) is taken (<see cref="PinCopyOutOperand"/>): VB evaluates the
        /// arguments left to right. A ByRef argument is never copied — it passes storage.
        /// </summary>
        private void PinArgumentsBeforePropertyRead(List<IRValue> arguments, List<bool> byRefFlags, int from)
        {
            for (var i = Math.Max(from, 0); i < arguments.Count; i++)
            {
                if (i < byRefFlags.Count && byRefFlags[i]) continue;
                arguments[i] = PinCopyOutOperand(arguments[i]);
            }
        }

        /// <summary>Whether any argument of a call to <paramref name="callee"/> is a property passed
        /// to a ByRef parameter — asked before the receiver of an instance call is consumed.</summary>
        private bool HasPropertyByRefArgument(IList<ExpressionNode> written, Symbol callee)
        {
            for (var i = 0; i < written.Count; i++)
                if (IsByRefParameter(callee, i) && IsPropertyArgument(written[i], out _)) return true;
            return false;
        }

        /// <summary>
        /// ⭐ #209 — the copy-OUT half, called right after the call instruction is emitted:
        /// each writable property argument recorded by <see cref="CopyOutPropertyArgument"/> is
        /// stored back through its setter — the IRFieldStore <c>b.P = v</c> produces, or for a bare
        /// name whatever <c>P = v</c> lowers to (<see cref="EmitStoreToTarget"/>). Returns what
        /// stands for the call's value: <paramref name="call"/> itself when nothing is written
        /// back (and then nothing is emitted, so every other call is byte-identical), else a
        /// carrier holding the result, taken BEFORE the first Set (see
        /// <see cref="PinCopyOutOperand"/>).
        ///
        /// <para>⚠ Written back RIGHT TO LEFT. Measured with vbc: <c>Two(b.P, b.Q)</c> runs
        /// <c>set Q</c> before <c>set P</c>, and <c>Two(b.P, b.P)</c> leaves P holding the FIRST
        /// argument's value.</para>
        ///
        /// <para>The qualified form is written to the receiver the getter ran on — evaluated once,
        /// so <c>Bump(GetBox().P)</c> calls GetBox once — and a receiver VARIABLE the call itself
        /// may rebind (<c>Swap(b.P, b)</c>, b ByRef) is taken before the call by #203's own
        /// <see cref="ValueBeforeLaterOperands"/>: VB writes back to the object it read.</para>
        /// </summary>
        private IRValue CompletePropertyCopyOuts(IRValue call, List<PropertyCopyOut> copyOuts)
        {
            if (copyOuts == null || copyOuts.Count == 0) return call;

            var result = PinCopyOutOperand(call);

            for (var i = copyOuts.Count - 1; i >= 0; i--)
            {
                var copyOut = copyOuts[i];
                if (copyOut.Argument is IdentifierExpressionNode bare)
                {
                    EmitStoreToTarget(bare, copyOut.Carrier);
                    continue;
                }

                var receiver = copyOut.Receiver;
                if (copyOut.ReceiverRead.Variable != null)
                {
                    // The receiver read was recorded right after the carrier's assignment; #203's
                    // own copies may since have been inserted ahead of it, so re-anchor it there.
                    var at = copyOut.ReceiverRead.Block.Instructions.IndexOf(copyOut.Anchor);
                    if (at >= 0)
                        receiver = ValueBeforeLaterOperands(copyOut.ReceiverRead.At(at + 1), receiver);
                }

                EmitInstruction(new IRFieldStore(receiver, copyOut.MemberName, copyOut.Carrier));
            }

            return result;
        }

        /// <summary>
        /// The IRFunction a class member's visit DECLARED: the one <c>CreateFunction</c>
        /// appended at the index <c>Functions</c> had just before the visit.
        ///
        /// <para>⛔ Never <c>Functions.LastOrDefault()</c>. <c>Visit(FunctionNode)</c> registers
        /// the member's own function FIRST and then visits the body, so every lambda in the
        /// body is appended AFTER it — and "last" is the last lambda. MEASURED on the C# backend
        /// for a method containing <c>items.ForEach(Sub(x As Integer) Total = Total + x)</c>:
        /// the class got <c>public void AddAll(int x)</c> — the lambda's signature and body —
        /// while the real body was emitted as a stray static function, from a build that
        /// reported success. The JavaScript backend refused the shape, which is how it was found.</para>
        /// </summary>
        private IRFunction MemberFunctionAt(int declaredAt) =>
            declaredAt < _module.Functions.Count ? _module.Functions[declaredAt] : null;

        private AccessModifier MapAccessModifier(BasicLang.Compiler.AST.AccessModifier access)
        {
            return access switch
            {
                BasicLang.Compiler.AST.AccessModifier.Public => AccessModifier.Public,
                BasicLang.Compiler.AST.AccessModifier.Private => AccessModifier.Private,
                BasicLang.Compiler.AST.AccessModifier.Protected => AccessModifier.Protected,
                _ => AccessModifier.Private
            };
        }

        /// <summary>
        /// Convert a call's explicit generic type-argument references (Of T1, T2)
        /// into TypeInfo the backend can render as &lt;T1, T2&gt;.
        /// </summary>
        private List<TypeInfo> BuildGenericArgTypes(List<TypeReference> typeRefs)
        {
            var result = new List<TypeInfo>();
            if (typeRefs == null) return result;

            foreach (var typeRef in typeRefs)
            {
                if (typeRef == null || string.IsNullOrEmpty(typeRef.Name)) continue;
                var info = new TypeInfo(typeRef.Name, TypeKind.Class);
                if (typeRef.GenericArguments != null && typeRef.GenericArguments.Count > 0)
                {
                    info.GenericArguments.AddRange(BuildGenericArgTypes(typeRef.GenericArguments));
                }
                result.Add(info);
            }
            return result;
        }

        /// <summary>
        /// Build a constant IR value for a class field initializer, coercing it to the field's
        /// declared type so the backend emits a valid literal (e.g. a Single field gets a float).
        ///
        /// <para>⛔ A NON-LITERAL initializer used to be dropped SILENTLY, and the field read its
        /// type's zero. Measured before, on every shape that is arithmetically constant:
        /// <c>2 + 3</c>, <c>2 * 3 + 1</c>, <c>(1 + 2) * 3</c>, <c>8 \ 2</c>, <c>7.0 / 2.0</c> and
        /// <c>7 / 2</c> all emitted a bare <c>public int N;</c> on C# and printed <b>0</b> on
        /// JavaScript; <c>"a" &amp; "b"</c> gave <c>public string N;</c> and an empty string;
        /// <c>True And False</c> and <c>1 &lt; 2</c> gave <c>public bool N;</c> and False. Only a
        /// bare literal and unary +/- on one ever survived.</para>
        ///
        /// <para>⚠ ONE path, not two. A literal fast path (the old <c>LiteralExpressionNode</c> /
        /// unary +/- match) was kept here at first so the change would be strictly additive, and
        /// then REMOVED because it was measurably wrong: no test could tell it from the general
        /// fold, and the one shape where the two DID differ, the fast path was the broken one.
        /// <c>Public M As Decimal = 1.5</c> emitted <c>public decimal M = 1.5;</c> through it,
        /// which is not valid C# — the real C#-backend build failed with <b>CS0664</b>, "Literal
        /// of type double cannot be implicitly converted to type 'decimal'; use an 'M' suffix".
        /// The general lowering emits <c>1.5m</c> and builds. So this also fixes a PRE-EXISTING
        /// Decimal-field bug that had nothing to do with non-literal initializers.</para>
        ///
        /// <para>⚠ Everything now goes through the SAME foldability decision module-scope globals
        /// use (<see cref="TryFoldInitializerToConstant"/>), so a field and a global cannot
        /// disagree about what counts as a compile-time constant. Measured, they agree shape for
        /// shape — including where they agree to REFUSE (<c>Long = 3000000000 + 1</c> is declined
        /// by both).</para>
        ///
        /// <para>⚠ Which is also why this returns the folded constant AS IS. A second coercion
        /// here (the old <c>CoerceConstantToType</c>) went with the fast path, and the helper with
        /// it; re-stamping the field's declared type onto the result went too. The fold's own
        /// <c>CoerceToDeclaredType</c> has already done both by the time it returns — measured by
        /// diffing the emitted C# for fifteen literal shapes and seven folded ones across both
        /// removals, identical in every case, and no test could tell either apart. What is left is
        /// the whole of this method's job: ask, and refuse if the answer is no.</para>
        ///
        /// <para>⛔ What genuinely is not constant is REFUSED, not dropped. <c>Helper()</c> and
        /// <c>CInt(2.5)</c> need code to run, and a field initializer that runs code would have to
        /// be lowered into every constructor on every backend — which no backend here does. The
        /// old silent drop turned that into a field reading 0 with no diagnostic anywhere; a
        /// refusal naming the constructor is the honest answer until that lowering exists.</para>
        ///
        /// <para>⚠ A <c>Const</c> inside a class PARSES as of 2026-09-18 and lowers to a static
        /// field through this same helper, so a Const and a field agree about what is constant.
        /// Referencing that named constant from another initializer (<c>= K + 1</c>) is still
        /// refused — the folder substitutes no named constants — but that is a SHARED limit, not a
        /// class one: measured, module scope refuses the identical shape ("the module-level
        /// variable 'G' has an initializer that cannot be computed at compile time").</para>
        ///
        /// <para>⚠ A <c>Structure</c> field initializer still does not parse ("Expected member
        /// name but found Assignment"), which keeps the structure call site unreachable for
        /// initializers. PRE-EXISTING and measured.</para>
        /// </summary>
        /// <param name="kind">"field", or "property" for an auto-property's (#210) — only to word the
        /// refusal.</param>
        private IRConstant BuildConstantFieldInitializer(
            ExpressionNode initializer, TypeInfo fieldType, string fieldName, string kind = "field")
        {
            if (initializer == null) return null;

            if (TryFoldInitializerToConstant(initializer, fieldName, fieldType) is IRConstant folded)
            {
                return folded;
            }

            throw new Exception(
                $"Line {(initializer.Line > 0 ? initializer.Line : _currentSourceLine)}: the {kind} "
                + $"'{fieldName}' has an initializer that cannot be computed at compile time. Only "
                + "a constant expression is supported here; assign it in a constructor instead.");
        }

        public void Visit(InterfaceNode node)
        {
            var irInterface = new IRInterface(node.Name)
            {
                Namespace = _currentNamespace
            };

            foreach (var method in node.Methods)
            {
                // Use the FULLY-resolved return type from semantic analysis (carries generic
                // arguments), falling back to a bare-name TypeInfo. Without the generic args the
                // C#/C++ backends emitted `List GetItems()` (dropping `<string>`), so the
                // signature no longer matched the implementing class (CS0535/CS0305), and the
                // LLVM/MSIL honesty guard (which keys on Type) never saw the collection.
                var resolvedReturn = _semanticAnalyzer.GetNodeType(method);
                var irMethod = new IRInterfaceMethod
                {
                    Name = method.Name,
                    ReturnType = resolvedReturn ?? new TypeInfo(method.ReturnType?.Name ?? "Void", TypeKind.Primitive),
                    HasDefaultImplementation = !method.IsAbstract && method.Body != null
                };

                foreach (var param in method.Parameters)
                {
                    // Populate the full resolved Type (with generic args) — not just TypeName —
                    // so both backends emit `Dictionary<string, int>` and the LLVM/MSIL guard
                    // (ModuleTypeWalker yields p.Type) sees interface collection params.
                    var resolvedParamType = _semanticAnalyzer.GetNodeType(param);
                    irMethod.Parameters.Add(new IRParameter
                    {
                        Name = param.Name,
                        TypeName = param.Type?.Name ?? "Object",
                        Type = resolvedParamType,
                        IsOptional = param.IsOptional,
                        IsParamArray = param.IsParamArray,
                        IsByRef = param.IsByRef,
                        DefaultValue = BuildParameterDefault(param)
                    });
                }

                // Generate IR for default implementation if present
                if (!method.IsAbstract && method.Body != null)
                {
                    var implFunctionName = $"{node.Name}.{method.Name}_DefaultImpl";
                    var savedFunction = _currentFunction;
                    var savedBlock = _currentBlock;
                    var scope = EnterProcedureScope();

                    _currentFunction = _module.CreateFunction(implFunctionName, new TypeInfo(method.ReturnType?.Name ?? "Void", TypeKind.Primitive));
                    _currentFunction.SourceFilePath = _sourceFilePath;

                    // Add parameters
                    foreach (var param in method.Parameters)
                    {
                        var paramType = _semanticAnalyzer.GetNodeType(param);
                        var irParam = new IRVariable(param.Name, paramType) { IsParameter = true };
                        _currentFunction.Parameters.Add(irParam);
                        PushVariableVersion(param.Name, irParam);
                    }

                    // Create entry block and generate body
                    _currentBlock = _currentFunction.CreateBlock("entry");
                    // #219 / #249: the analyzer binds `M = v` in this body to M's return variable too.
                    var outerReturn = BeginProcedureReturn(method, _currentFunction.ReturnType,
                        hasReturnVariable: method.ReturnType != null && !method.IsAsync && !method.IsIterator);
                    method.Body.Accept(this);

                    // Ensure function ends with return
                    if (!_currentBlock.IsTerminated())
                    {
                        if (method.ReturnType == null || method.ReturnType.Name == "Void")
                            EmitInstruction(new IRReturn());
                        else if (_procedureReturn?.Carrier is { } returnVariable)
                            EmitInstruction(new IRReturn(returnVariable));
                        else
                            EmitInstruction(new IRReturn(CreateDefaultValue(new TypeInfo(method.ReturnType.Name, TypeKind.Primitive))));
                    }
                    EndProcedureReturn(outerReturn);

                    // Clean up
                    foreach (var param in method.Parameters)
                    {
                        PopVariableVersion(param.Name);
                    }
                    ExitProcedureScope(scope);

                    irMethod.DefaultImplementation = _currentFunction;

                    _currentFunction = savedFunction;
                    _currentBlock = savedBlock;
                }

                irInterface.Methods.Add(irMethod);
            }

            foreach (var prop in node.Properties)
            {
                // ⛔ HasGetter/HasSetter mean "DECLARES this accessor", not "has a body"
                // (ADR-0002). An interface accessor never has a body, so the old
                // `prop.Getter != null` answered false for every bare `Property Slot As String`,
                // and every backend declared a property with no accessors: C# refused it
                // outright (CS0548), and C++/MSIL declared no slot for the class to fill.
                // ReadOnly/WriteOnly are the source of truth; an explicit (empty) Get/Set block
                // still counts, which is what the old reading got right.
                irInterface.Properties.Add(new IRInterfaceProperty
                {
                    Name = prop.Name,
                    Type = InterfacePropertyType(_semanticAnalyzer.GetNodeType(prop), node.Name, prop),
                    IsReadOnly = prop.IsReadOnly,
                    IsWriteOnly = prop.IsWriteOnly,
                    HasGetter = prop.Getter != null || !prop.IsWriteOnly,
                    HasSetter = prop.Setter != null || !prop.IsReadOnly
                });
            }

            _module.Interfaces[node.Name] = irInterface;
        }

        public void Visit(EnumNode node)
        {
            var irEnum = new IREnum(node.Name)
            {
                Namespace = _currentNamespace,
                UnderlyingType = node.UnderlyingType != null
                    ? new TypeInfo(node.UnderlyingType.Name, TypeKind.Primitive)
                    : new TypeInfo("Int32", TypeKind.Primitive)
            };

            long nextValue = 0;
            foreach (var member in node.Members)
            {
                var irMember = new IREnumMember { Name = member.Name };

                // If member has explicit value, try to evaluate it
                if (member.Value != null)
                {
                    member.Value.Accept(this);
                    if (_expressionResult is IRConstant constant && constant.Value is long lval)
                    {
                        irMember.Value = lval;
                        nextValue = lval + 1;
                    }
                    else if (_expressionResult is IRConstant constant2 && constant2.Value is int ival)
                    {
                        irMember.Value = (long)ival;
                        nextValue = ival + 1;
                    }
                    else
                    {
                        irMember.Value = nextValue++;
                    }
                }
                else
                {
                    irMember.Value = nextValue++;
                }

                irEnum.Members.Add(irMember);
            }

            _module.Enums[node.Name] = irEnum;
        }

        public void Visit(EnumMemberNode node)
        {
            // Enum members are processed in EnumNode visitor
        }

        public void Visit(TypeNode node)
        {
            // User-defined types don't generate IR
        }

        public void Visit(StructureNode node)
        {
            // #230: a Structure that declares methods, properties, constructors or constants is
            // lowered by the CLASS builder — the same members, the same IRMethod / IRProperty /
            // IRConstructor / TypeInitializer shapes, the same bare-member and `Me` lowering — and
            // then flagged IsStruct, which is what every backend reads to emit a value type.
            // Nothing in the member build reads IsStruct, so it is set afterwards. A fields-only
            // Structure keeps the path below, unchanged.
            if (node.NonFieldMembers.Count > 0)
            {
                Visit(node.AsClassMembers());
                _module.Classes[node.Name].IsStruct = true;
                return;
            }

            // Structures lower to an IRClass flagged IsStruct: backends emit value types
            var irStruct = new IRClass(node.Name)
            {
                Namespace = _currentNamespace,
                IsStruct = true
            };

            foreach (var member in node.Members)
            {
                var fieldType = _semanticAnalyzer.GetNodeType(member)
                                ?? new TypeInfo(member.Type?.Name ?? "Object", TypeKind.Structure);
                irStruct.Fields.Add(new IRField
                {
                    Name = member.Name,
                    Type = fieldType,
                    Access = MapAccessModifier(member.Access),
                    IsStatic = member.IsStatic,
                    Initializer = BuildConstantFieldInitializer(member.Initializer, fieldType, member.Name)
                });
            }

            _module.Classes[node.Name] = irStruct;
        }

        public void Visit(UnionNode node)
        {
            // Unions don't generate IR directly - handled by code generators
        }

        public void Visit(TemplateDeclarationNode node)
        {
            // Templates are expanded before IR generation
            if (node.Declaration != null)
            {
                node.Declaration.Accept(this);
            }
        }

        public void Visit(DelegateDeclarationNode node)
        {
            // #187: the signature the analyzer RESOLVED (TypeInfo.DelegateSignature), where it
            // has one. A bare name stamped Primitive made C++ declare
            // `std::function<Widget(std::string)>` — a VALUE Widget, where every Widget is a
            // std::shared_ptr — so a `Delegate Function … As Widget` could hold no lambda and no
            // AddressOf ("no viable overloaded '='"), and a class-typed parameter likewise.
            var resolvedReturn = _semanticAnalyzer.GetNodeSymbol(node)?.ReturnType;
            var irDelegate = new IRDelegate(node.Name)
            {
                Namespace = _currentNamespace,
                ReturnType = node.ReturnType != null
                    ? resolvedReturn ?? new TypeInfo(node.ReturnType.Name, TypeKind.Primitive)
                    : new TypeInfo("Void", TypeKind.Void)
            };

            foreach (var param in node.Parameters)
            {
                irDelegate.Parameters.Add(new IRParameter
                {
                    Name = param.Name,
                    Type = _semanticAnalyzer.GetNodeType(param),
                    TypeName = param.Type?.Name ?? "Object",
                    IsOptional = param.IsOptional,
                    IsParamArray = param.IsParamArray,
                    IsByRef = param.IsByRef,
                    DefaultValue = BuildParameterDefault(param)
                });
            }

            _module.Delegates[node.Name] = irDelegate;
        }

        public void Visit(ExtensionMethodNode node)
        {
            // Extension methods are regular functions with extension marker
            if (node.Method != null)
            {
                node.Method.Accept(this);

                // Mark the function as an extension method
                var irFunc = _module.Functions.FirstOrDefault(f => f.Name == ProcedureIrName(node.Method.Name));
                if (irFunc != null)
                {
                    irFunc.IsExtension = true;
                    irFunc.ExtendedType = node.ExtendedType;
                }
            }
        }

        public void Visit(ExternDeclarationNode node)
        {
            // Extern declarations are recorded in the module's extern table
            // They don't generate code themselves - they're used when the extern is called
            var externInfo = new IRExternDeclaration
            {
                Name = node.Name,
                IsFunction = node.IsFunction,
                ReturnType = new TypeInfo(node.ReturnType?.Name ?? "Void", node.ReturnType?.Name == "Void" || node.ReturnType == null ? TypeKind.Void : TypeKind.Primitive),
                PlatformImplementations = new Dictionary<string, string>(node.PlatformImplementations)
            };

            // Add parameters
            foreach (var param in node.Parameters)
            {
                externInfo.Parameters.Add(new IRParameter
                {
                    Name = param.Name,
                    TypeName = param.Type?.Name ?? "Object",
                    IsOptional = param.IsOptional,
                    IsParamArray = param.IsParamArray,
                    IsByRef = param.IsByRef,
                    DefaultValue = BuildParameterDefault(param)
                });
            }

            _module.ExternDeclarations.Add(node.Name, externInfo);
        }

        public void Visit(ConstructorNode node)
        {
            TrackSourceLine(node);
            // Generate constructor as a special method. A `Shared Sub New` is the type initializer
            // (#208): its own name, and no base call — it has no instance to construct.
            var constructorName = _currentClassName != null
                ? $"{_currentClassName}{(node.IsShared ? "__cctor" : "__ctor")}"
                : "Constructor";
            var returnType = new TypeInfo("Void", TypeKind.Void);

            // ⛔ This path never popped its parameters, so a constructor's `n` bound every later
            // same-named reference in the file — see EnterProcedureScope.
            var scope = EnterProcedureScope();
            _currentFunction = _module.CreateFunction(constructorName, returnType);
            _currentFunction.SourceFilePath = _sourceFilePath;
            _currentBlock = _currentFunction.CreateBlock("entry");

            // Add parameters. ⛔ IsByRef is the DECLARATION half of #144: without it every backend
            // spelled `Sub New(ByRef n As Integer)` as a by-value parameter (C# `int n`, C++
            // `int32_t n`, MSIL `int32`), and JavaScript's BL7002 walk never saw it. The call half
            // is IRNewObject/IRBaseConstructorCall.ByRefArguments, below and in Visit(NewExpressionNode).
            foreach (var param in node.Parameters)
            {
                var paramType = _semanticAnalyzer.GetNodeType(param);
                var irParam = new IRVariable(param.Name, paramType) { IsParameter = true, IsByRef = param.IsByRef };
                _currentFunction.Parameters.Add(irParam);
                PushVariableVersion(param.Name, irParam);
            }

            // The base constructor's arguments: evaluated here, into the entry block (and, for an
            // AndAlso / OrElse argument, the blocks its control flow makes), then consumed by ONE
            // IRBaseConstructorCall before any of the body (ADR-0016 D1).
            var baseArgs = new List<IRValue>();
            var baseByRef = new List<bool>();
            List<PropertyCopyOut> baseCopyOuts = null;   // #209
            if (node.IsShared)
            {
                // A type initializer calls no base constructor: the analyzer refuses MyBase.New in
                // it (BC30043) and records no implicit binding for it, so nothing is filled here.
            }
            else if (node.BaseConstructorArgs.Count > 0)
            {
                // The base constructor the analyzer bound this `MyBase.New(…)` to — the third
                // construction site, and it needs the same coercion and the same Optional fill as
                // the other two. Measured before: `MyBase.New(7)` against
                // `Sub New(a As Integer, Optional b As Integer = 5)` was refused outright by the
                // analyzer ("No constructor for base class 'Base' takes 1 argument(s)").
                var baseCtor = _semanticAnalyzer.ConstructorBindings.TryGetValue(node, out var boundBase)
                    ? boundBase
                    : null;

                // ⚠ Not LowerMethodCallArguments, though it records ByRef the same way: this arm
                // skips an argument that lowered to nothing and has never packed a ParamArray, and
                // the helper does neither — routing it there would change both (#144).
                // #209: here (and in a call nested in these arguments) only an ACCESSOR-BACKED
                // property is copied in (IsPropertyArgument): a ReadOnly one gets a carrier the
                // prologue assigns and only the call uses (ADR-0016 D5(c)); a WRITABLE one never
                // reaches this — its write-back cannot run inside the base call, and the analyzer
                // refuses it (BL4004). A plain auto-property lowers exactly as before #209. Nothing
                // is pinned here (PinCopyOutOperand): a pin is a renamed call, which the closed
                // prologue does not admit.
                var outerPrologue = _baseConstructorPrologue;
                _baseConstructorPrologue = _currentFunction;
                try
                {
                    foreach (var arg in node.BaseConstructorArgs)
                    {
                        var baseWritable = false;
                        var baseProperty = IsByRefParameter(baseCtor, baseArgs.Count)
                            && IsPropertyArgument(arg, out baseWritable);
                        arg.Accept(this);
                        if (_expressionResult != null)
                        {
                            baseArgs.Add(CoerceToParameterType(
                                _expressionResult, baseCtor, baseArgs.Count));
                            baseByRef.Add(IsByRefParameter(baseCtor, baseArgs.Count - 1));
                            if (baseProperty)
                                baseArgs[baseArgs.Count - 1] = CopyOutPropertyArgument(arg, baseArgs[baseArgs.Count - 1],
                                    baseWritable, ref baseCopyOuts);
                        }
                    }
                }
                finally
                {
                    _baseConstructorPrologue = outerPrologue;
                }

                AppendOmittedOptionalArguments(baseArgs, baseByRef, baseCtor);
                CopyInByRefArguments(baseArgs, baseByRef, baseCtor);
            }
            else if (_semanticAnalyzer.ConstructorBindings.TryGetValue(node, out var implicitBase))
            {
                // ⚠ No MyBase.New written, but the base constructor the analyzer bound this to may
                // still take OPTIONAL parameters — the implicit call has to fill them exactly as an
                // explicit one would. The analyzer records a binding here only when the base IS
                // callable with no arguments, so reaching this means filling is all that is left.
                AppendOmittedOptionalArguments(baseArgs, baseByRef, implicitBase);
                CopyInByRefArguments(baseArgs, baseByRef, implicitBase);
            }
            EmitBaseConstructorCall(baseArgs, baseByRef);
            CompletePropertyCopyOuts(null, baseCopyOuts);   // #209: after the base call, before the body

            // #210: the instance auto-property initializers, after the base call and before the
            // body — every instance constructor runs them. A `Shared Sub New` is the type's, not
            // an instance's, and runs none.
            if (!node.IsShared)
            {
                EmitPropertyInitializers();
            }

            // Generate body
            if (node.Body != null)
            {
                node.Body.Accept(this);
            }

            // Add return if not terminated
            if (!_currentBlock.IsTerminated())
            {
                EmitInstruction(new IRReturn());
            }
            ExitProcedureScope(scope);

            _currentFunction = null;
            _currentBlock = null;
        }

        /// <summary>
        /// Lowers a property's accessors into <c>get_X</c>/<c>set_X</c> functions on the module.
        ///
        /// <para>⚠ <b>Saves and restores the build context rather than nulling it</b>, matching
        /// every other site here that creates a nested function (the interface default-impl,
        /// lambda and operator paths all do). This method used to end with
        /// <c>_currentFunction = _currentBlock = null</c>, which is only safe because nothing
        /// today visits a property while a function is being built — BasicLang has no top-level
        /// statements and no function-local classes, so <c>Visit(ClassNode)</c> is only reached
        /// from the declaration walk.</para>
        ///
        /// <para>⛔ That is a thin guarantee for a SILENT failure mode: <see cref="EmitInstruction"/>
        /// discards instructions outright when <c>_currentBlock</c> is null — no error, no
        /// warning — so the day either of those grammar facts changes, everything after a
        /// property would vanish from the output with a clean build. Restoring costs two locals
        /// and removes the trap. <b>This is hardening, not a bug fix: no reachable input
        /// misbehaves today</b> (measured across full/auto properties, classes in Modules, .mod
        /// files, and the multi-file project route, on the C#, C++ and JavaScript backends).</para>
        /// </summary>
        public void Visit(PropertyNode node)
        {
            var savedFunction = _currentFunction;
            var savedBlock = _currentBlock;

            var propertyType = node.PropertyType != null
                ? _semanticAnalyzer.GetNodeType(node) ?? new TypeInfo("Object", TypeKind.Class)
                : new TypeInfo("Object", TypeKind.Class);

            // Generate getter method
            if (node.Getter != null)
            {
                var getterName = _currentClassName != null
                    ? $"{_currentClassName}.get_{node.Name}"
                    : $"get_{node.Name}";

                var getterScope = EnterProcedureScope();
                _currentFunction = _module.CreateFunction(getterName, propertyType);
                _currentFunction.SourceFilePath = _sourceFilePath;
                _currentBlock = _currentFunction.CreateBlock("entry");

                // #219: inside the Get, `P = v` assigns its implicit return variable, not the property.
                var outerReturn = BeginProcedureReturn(node, propertyType, hasReturnVariable: true);

                node.Getter.Accept(this);

                if (!_currentBlock.IsTerminated())
                {
                    // #219: falling off the end of a Get returns its implicit return variable — the
                    // property type's default when the body never names it. It used to return no
                    // value at all from a valued accessor.
                    EmitInstruction(ProcedureEndReturn());
                }
                EndProcedureReturn(outerReturn);
                ExitProcedureScope(getterScope);
            }

            // Generate setter method
            if (node.Setter != null)
            {
                var setterName = _currentClassName != null
                    ? $"{_currentClassName}.set_{node.Name}"
                    : $"set_{node.Name}";

                var voidType = new TypeInfo("Void", TypeKind.Void);
                var setterScope = EnterProcedureScope();
                _currentFunction = _module.CreateFunction(setterName, voidType);
                _currentFunction.SourceFilePath = _sourceFilePath;
                _currentBlock = _currentFunction.CreateBlock("entry");

                // Add value parameter. ⚠ Never popped explicitly — the scope drops it; before
                // #199 every setter's `value` outlived it.
                var valueParam = new IRVariable("value", propertyType) { IsParameter = true };
                _currentFunction.Parameters.Add(valueParam);
                PushVariableVersion("value", valueParam);

                // ⭐ #169 (ADR-0013 D5): a DECLARED setter parameter (`Set(nv As Integer)`) is an ALIAS
                // of that same `value` — the one sanctioned place an IRVariable's name differs
                // from its declaration's, chosen here and never at a reference. The storage and
                // every backend's setter contract stay `value`. Before, the body's `nv` bound
                // nothing and was minted as a stray variable: CS0103 on C#, undeclared on C++,
                // ReferenceError on JavaScript, InvalidProgramException on MSIL. The default
                // `value` spelling registers nothing extra, so its setters are unchanged.
                var declaredSetterParameter = node.SetterParameter?.Name;
                if (!string.IsNullOrEmpty(declaredSetterParameter)
                    && !string.Equals(declaredSetterParameter, valueParam.Name, StringComparison.Ordinal))
                {
                    PushVariableVersion(declaredSetterParameter, valueParam);
                }

                node.Setter.Accept(this);

                if (!_currentBlock.IsTerminated())
                {
                    EmitInstruction(new IRReturn());
                }
                ExitProcedureScope(setterScope);
            }

            _currentFunction = savedFunction;
            _currentBlock = savedBlock;
        }

        public void Visit(MyBaseExpressionNode node)
        {
            // MyBase is the SAME OBJECT seen as its base class — an inherited field lives on this
            // instance, so the receiver is `Me`, carrying the BASE type so a backend that names
            // the declaring class in the access (MSIL's ldfld token) names the right one.
            //
            // ⛔ It used to lower to a variable literally named `__base`, which nothing declares:
            // "use of undeclared identifier '__base'" on C++, "__base is not defined" on
            // JavaScript, CS0103 on C# and an InvalidProgramException on MSIL — `MyBase.Field`
            // was broken on all four, measured. Only `MyBase.Method(...)` escaped it, through the
            // IRBaseMethodCall arm that intercepts the call before the receiver is ever visited.
            //
            // ⚠ The one deliberate exception to MeOfCurrentMember: a DIFFERENT variable of the
            // same name, because its type is the base, not the class being built.
            var baseType = _semanticAnalyzer.GetNodeType(node);
            _expressionResult = new IRVariable("Me", baseType);
        }

        /// <summary>True for the structural <c>Func(Of …, R)</c> the analyzer types a Function lambda as.</summary>
        private static bool IsFuncWithReturnType(TypeInfo delegateType) =>
            delegateType != null &&
            string.Equals(delegateType.Name, "Func", StringComparison.OrdinalIgnoreCase) &&
            delegateType.GenericArguments != null &&
            delegateType.GenericArguments.Count > 0;

        public void Visit(LambdaExpressionNode node)
        {
            // Generate a unique name for the lambda function.
            // NOTE: must use a dedicated counter, not _module.Functions.Count — a nested
            // lambda is visited before its enclosing lambda is added to the module, so
            // both would otherwise get the same name and the backend would inline the
            // wrong function at the call site.
            var lambdaName = $"__lambda_{_lambdaCounter++}";

            // Determine return type from semantic analysis. A lambda converted to a user Delegate
            // is typed AS that delegate (#187); its R is read off the delegate's structural
            // Func shape, the one mapping the analyzer judged it by.
            var lambdaType = _semanticAnalyzer.GetNodeType(node);
            var lambdaShape = SemanticAnalyzer.DelegateShapeOf(lambdaType);
            TypeInfo returnType;
            if (!node.IsFunction)
            {
                returnType = new TypeInfo("Void", TypeKind.Primitive);
            }
            else if (node.StatementBody != null && IsFuncWithReturnType(lambdaShape))
            {
                // A multi-line Function lambda (#164) returns exactly what the analyzer checked
                // its Returns against: the R of the Func it recorded — the `As T`, the target's R
                // or the inferred dominant type. ⛔ This path read GetNodeType(node.Body), and a
                // statement lambda has no Body: Dictionary.TryGetValue(null) threw, and every
                // `Function(…) As T … End Function` died as "Error compiling Main: Value cannot be
                // null. (Parameter 'key')" on every backend and entry point.
                returnType = lambdaShape.GenericArguments[lambdaShape.GenericArguments.Count - 1];
            }
            else
            {
                // An expression lambda keeps its long-standing derivation: the body's type,
                // overridden by an explicit `As T`.
                returnType = (node.Body != null ? _semanticAnalyzer.GetNodeType(node.Body) : null)
                    ?? new TypeInfo("Object", TypeKind.Class);

                // If explicit return type specified, use it
                if (node.ReturnType != null)
                {
                    returnType = new TypeInfo(node.ReturnType.Name, TypeKind.Class);
                }
            }

            // Create the lambda function
            var lambdaFunc = new IRFunction(lambdaName, returnType);
            lambdaFunc.IsLambda = true;

            // A lambda belongs to the module it is written in. With ModuleName null the C#
            // backend grouped it under its DEFAULT class name ("Program") — a phantom module
            // that, for a file named Main.bas (whose own module class is renamed Program),
            // produced two `static class Program` declarations and CS0101.
            lambdaFunc.ModuleName = _currentModuleName ?? _module?.Name;

            // Add parameters
            foreach (var param in node.Parameters)
            {
                var paramSymbol = _semanticAnalyzer.GetNodeSymbol(param);
                var paramType = paramSymbol?.Type ?? new TypeInfo("Object", TypeKind.Class);
                var paramVar = new IRVariable(param.Name, paramType)
                {
                    IsParameter = true
                };
                lambdaFunc.Parameters.Add(paramVar);
            }

            // The result is a reference to the lambda function (delegate)
            _expressionResult = BuildLambda(lambdaFunc,
                lambdaType ?? new TypeInfo("Delegate", TypeKind.Delegate), () =>
            {
                // Generate body
                if (node.Body != null)
                {
                    node.Body.Accept(this);
                    // Return the expression result (Sub lambdas don't return a value)
                    EmitInstruction(new IRReturn(node.IsFunction ? _expressionResult : null));
                }
                else if (node.StatementBody != null)
                {
                    node.StatementBody.Accept(this);
                    // Ensure we have a return for void lambdas
                    if (!_currentBlock.IsTerminated())
                    {
                        // A Function lambda that falls off its end returns its type's default, exactly
                        // as a named Function does (Visit(FunctionNode)). A bare `ret` from a non-void
                        // lambda was an InvalidProgramException on MSIL (#164).
                        EmitInstruction(new IRReturn(node.IsFunction ? CreateDefaultValue(returnType) : null));
                    }
                }
            });
        }

        /// <summary>
        /// Builds a lambda around a body <paramref name="emitBody"/> emits — the ONE place a lambda's
        /// function is made current, its parameters registered, its capture set recorded and the function
        /// added to the module: for a written lambda (<see cref="Visit(LambdaExpressionNode)"/>) and for
        /// each clause of a query (#224, <see cref="Visit(LinqQueryExpressionNode)"/>). Returns the
        /// reference to it — the delegate value — typed <paramref name="delegateType"/>.
        /// </summary>
        private IRVariable BuildLambda(IRFunction lambdaFunc, TypeInfo delegateType, Action emitBody)
        {
            var lambdaName = lambdaFunc.Name;

            // Save current context. ⚠ NOT a name scope (#199, ADR-0013 D4): the body is built inside
            // its creator's scope because it captures the creator's names, so neither
            // `_variableVersions` nor `_locals` is saved here — only the parameters below are
            // pushed and popped.
            var savedFunction = _currentFunction;
            var savedBlock = _currentBlock;

            // Set up lambda function context
            _currentFunction = lambdaFunc;
            _currentFunction.SourceFilePath = _sourceFilePath;
            _currentBlock = lambdaFunc.CreateBlock("entry");

            // Make parameters visible to the lambda body (they're declared by the
            // lambda itself, so no allocas are emitted for them)
            foreach (var paramVar in lambdaFunc.Parameters)
            {
                PushVariableVersion(paramVar.Name, paramVar);
            }

            // Recorded BEFORE the body (#229): a Dim in it asks which functions enclose it
            // (ProcedureDeclaresLocal), and the answer runs through this link.
            if (savedFunction != null) _lambdaCreator[lambdaFunc] = savedFunction;

            emitBody();

            // ⭐ THE CAPTURE SET (task #122, ADR-0006 D1's Obligation), read off the lambda's IR
            // now that its body — and every lambda nested in it, each already recorded on this
            // one — is built. A structural walk of the IR rather than name resolution tracked in
            // every visitor: it sees exactly what the IR references, whichever visitor produced
            // it. The CREATOR records it, because the optimizer asks "which of MY locals can a
            // call write?" (OptimizationPass.IsCallVisible). Null when the lambda's names cannot be
            // enumerated (raw inline code, or a nested lambda that was not recorded): the lambda
            // is then left out of the creator's LambdaCaptureSources, and the creator keeps
            // ADR-0006 D1's interim rule. (This replaces a loop over `_locals`, which nothing
            // ever fills, so CapturedVariables was always empty.)
            var captures = Optimization.OptimizationPass.LambdaCapturesOf(lambdaFunc);
            lambdaFunc.CapturedVariables = captures?.Select(c => (c.Key, c.Value)).ToList()
                ?? new List<(string name, TypeInfo type)>();
            if (captures != null && savedFunction != null)
            {
                (savedFunction.LambdaCapturedNames ??= new HashSet<string>(StringComparer.Ordinal))
                    .UnionWith(captures.Keys);
                (savedFunction.LambdaCaptureSources ??= new HashSet<string>(StringComparer.Ordinal))
                    .Add(lambdaName);
            }

            // Add lambda function to module
            _module.Functions.Add(lambdaFunc);

            // Restore context
            _currentFunction = savedFunction;
            _currentBlock = savedBlock;

            // Remove lambda parameters from the visible variable versions
            foreach (var paramVar in lambdaFunc.Parameters)
            {
                PopVariableVersion(paramVar.Name);
            }

            return new IRVariable(lambdaName, delegateType);
        }

        public void Visit(CollectionInitializerNode node)
        {
            // Get the element type from semantic analysis
            var arrayType = _semanticAnalyzer.GetNodeType(node) as TypeInfo;
            var elementType = arrayType?.ElementType ?? new TypeInfo("Object", TypeKind.Class);

            // Create a list to hold the element values
            var elements = new List<IRValue>();

            foreach (var element in node.Elements)
            {
                element.Accept(this);
                var value = _expressionResult;

                // Task 24a: a TYPED literal (`New T() {…}`) coerces each element to T — a literal is
                // re-typed in place, a non-literal is wrapped in an IRCast (CoerceToDeclaredType's own
                // rules, the ones `Dim x As Double = 1` / `= i` already lower by). The analyzer admitted
                // the element (a literal by range, a non-literal by widening), but without this the
                // store carried the RAW value: an Integer constant and an Integer variable into a
                // Double array. The untyped literal stores raw, as before — its element type is either
                // the type every element already carries or `Object`, and `CoerceToDeclaredType` is a
                // no-op on both. The guard is therefore redundant by analysis today and becomes
                // load-bearing when the untyped literal gains common-base widening (followup 23); keep it.
                if (node.ElementType != null && value != null)
                {
                    value = CoerceToDeclaredType(value, elementType);
                }

                elements.Add(value);
            }

            // Create an array allocation IR
            var tempName = _currentFunction.GetNextTempName();
            var arrayAlloc = new IRArrayAlloc(tempName, elementType, elements.Count);
            // In a When guard the stores below never reach a block; the node carries them.
            if (_suppressEmit) arrayAlloc.InlineElements = elements;
            EmitInstruction(arrayAlloc);

            // Store each element
            for (int i = 0; i < elements.Count; i++)
            {
                var indexConst = new IRConstant(i, new TypeInfo("Integer", TypeKind.Primitive));
                var store = new IRArrayStore(arrayAlloc, indexConst, elements[i]);
                EmitInstruction(store);
            }

            _expressionResult = arrayAlloc;
        }

        public void Visit(TupleLiteralNode node)
        {
            // Get the tuple type from semantic analysis
            var tupleType = _semanticAnalyzer.GetNodeType(node) as TypeInfo;

            // Evaluate all tuple elements
            var elementValues = new List<IRValue>();
            foreach (var element in node.Elements)
            {
                element.Accept(this);
                elementValues.Add(_expressionResult);
            }

            // Create a tuple IR node (represented as a call to tuple constructor)
            var tempName = _currentFunction.GetNextTempName();
            var tupleCall = new IRCall(
                tempName,
                "ValueTuple.Create",
                tupleType ?? new TypeInfo("Object", TypeKind.Class)
            );
            foreach (var arg in elementValues)
            {
                tupleCall.Arguments.Add(arg);
            }
            EmitInstruction(tupleCall);
            _expressionResult = tupleCall;
        }

        /// <summary>
        /// The IR type an <c>Operator</c>'s parameter or return type names: stamped Class by NAME,
        /// as it always was — except (#230) a Structure, which keeps its own type, because it is a
        /// VALUE on every backend. Stamped Class, C++ declared `std::shared_ptr&lt;V2&gt;` for an
        /// operator of a Structure V2 and its `Return r` of a V2 value did not compile.
        /// </summary>
        private TypeInfo OperatorOperandType(string name)
        {
            var typeName = name ?? "Object";
            return _semanticAnalyzer.LookupType(typeName) is { Kind: TypeKind.Structure } structure
                ? structure
                : new TypeInfo(typeName, TypeKind.Class);
        }

        public void Visit(OperatorDeclarationNode node)
        {
            // Generate operator as a static method with special naming
            var opMethodName = $"op_{GetOperatorMethodName(node.OperatorSymbol)}";
            var returnType = OperatorOperandType(node.ReturnType?.Name);

            // Create the function with class-qualified name for the module
            var funcName = _currentClassName != null
                ? $"{_currentClassName}.{opMethodName}"
                : opMethodName;
            var opFunc = _module.CreateFunction(funcName, returnType);
            // Operators are always static (handled at code generation)

            // The scope also saves `_locals`, which this path used to save, clear and restore
            // by hand.
            var scope = EnterProcedureScope();

            // Save context and switch to operator function — BEFORE the parameters are pushed: the
            // push reserves each name in the CURRENT function (ADR-0018 D1), and a parameter pushed
            // while the enclosing function was current was reserved there and not here (MEASURED:
            // the verifier's Invariant R named `Box.op_Equality`'s `a` and `b`).
            var savedFunction = _currentFunction;
            var savedBlock = _currentBlock;

            _currentFunction = opFunc;
            _currentFunction.SourceFilePath = _sourceFilePath;
            _currentBlock = opFunc.CreateBlock("entry");

            // Add parameters
            foreach (var param in node.Parameters)
            {
                var paramType = OperatorOperandType(param.Type?.Name);
                var paramVar = new IRVariable(param.Name, paramType) { IsParameter = true };
                opFunc.Parameters.Add(paramVar);
                PushVariableVersion(param.Name, paramVar);
            }

            // Generate body
            if (node.Body != null)
            {
                node.Body.Accept(this);
            }

            // Ensure return
            if (!_currentBlock.IsTerminated())
            {
                EmitInstruction(new IRReturn(null));
            }

            // Clean up parameter versions
            foreach (var param in node.Parameters)
            {
                PopVariableVersion(param.Name);
            }
            ExitProcedureScope(scope);

            // If inside a class, also add as an IRMethod
            if (_currentClassName != null && _module.Classes.TryGetValue(_currentClassName, out var irClass))
            {
                var irMethod = new IRMethod
                {
                    Name = opMethodName,
                    ReturnType = returnType,
                    Access = MapAccessModifier(node.Access),
                    IsStatic = true,  // Operators are always static
                    IsVirtual = false,
                    IsOverride = false,
                    Implementation = opFunc
                };
                irClass.Methods.Add(irMethod);
            }

            // Restore context
            _currentFunction = savedFunction;
            _currentBlock = savedBlock;
        }

        private string GetOperatorMethodName(string operatorSymbol)
        {
            return operatorSymbol switch
            {
                "+" => "Addition",
                "-" => "Subtraction",
                "*" => "Multiply",
                "/" => "Division",
                "\\" => "IntegerDivision",
                "Mod" => "Modulus",
                "^" => "Exponent",
                "=" => "Equality",
                "<>" => "Inequality",
                "<" => "LessThan",
                ">" => "GreaterThan",
                "<=" => "LessThanOrEqual",
                ">=" => "GreaterThanOrEqual",
                "&" => "Concatenate",
                "And" => "BitwiseAnd",
                "Or" => "BitwiseOr",
                "Xor" => "ExclusiveOr",
                "Not" => "OnesComplement",
                "IsTrue" => "True",
                "IsFalse" => "False",
                "CType" => "Implicit",
                _ => operatorSymbol.Replace(" ", "")
            };
        }

        public void Visit(EventDeclarationNode node)
        {
            // Add event to the current class
            if (_currentClassName != null && _module.Classes.TryGetValue(_currentClassName, out var irClass))
            {
                var eventType = _semanticAnalyzer.GetNodeType(node);
                var irEvent = new IREvent
                {
                    Name = node.Name,
                    Access = MapAccessModifier(node.Access),
                    DelegateType = eventType?.Name ?? node.EventType?.Name ?? "EventHandler",
                    Type = eventType,
                    IsStatic = false
                };
                irClass.Events.Add(irEvent);
            }
        }

        public void Visit(RaiseEventStatementNode node)
        {
            TrackSourceLine(node);
            // Evaluate arguments
            var args = new List<IRValue>();
            foreach (var arg in node.Arguments)
            {
                arg.Accept(this);
                args.Add(_expressionResult);
            }

            // Generate call to event invocation — named after the event as DECLARED when the
            // analyzer bound it (#124, ADR-0013 D7), as written otherwise.
            var eventCall = new IRCall(
                _currentFunction.GetNextTempName(),
                $"raise_{(node.EventReference != null ? DeclaredSpelling(node.EventReference) : node.EventName)}",
                new TypeInfo("Void", TypeKind.Void)
            );
            foreach (var arg in args)
            {
                eventCall.Arguments.Add(arg);
            }
            EmitInstruction(eventCall);
        }

        /// <summary>The event operand of AddHandler / RemoveHandler. A class's own event written bare
        /// is <c>Me.Tick</c>: as a plain name it was no member to a backend that qualifies them.</summary>
        private IRValue EventOperand(ExpressionNode written)
        {
            if (written is IdentifierExpressionNode name && _currentClassName != null && _currentFunction != null
                && _semanticAnalyzer.GetNodeSymbol(name) is { Kind: SymbolKind.Event })
            {
                var access = new IRFieldAccess(_currentFunction.GetNextTempName(), MeOfCurrentMember(),
                    DeclaredSpelling(name), _semanticAnalyzer.GetNodeType(name));
                EmitInstruction(access);
                return access;
            }
            written?.Accept(this);
            return _expressionResult;
        }

        public void Visit(AddHandlerStatementNode node)
        {
            TrackSourceLine(node);
            // Evaluate event and handler expressions
            var eventExpr = EventOperand(node.EventExpression);

            node.HandlerExpression?.Accept(this);
            var handlerExpr = _expressionResult;

            // Generate delegate combination call
            var addCall = new IRCall(
                _currentFunction.GetNextTempName(),
                "Delegate.Combine",
                new TypeInfo("Delegate", TypeKind.Delegate)
            );
            if (eventExpr != null) addCall.Arguments.Add(eventExpr);
            if (handlerExpr != null) addCall.Arguments.Add(handlerExpr);
            EmitInstruction(addCall);
        }

        public void Visit(RemoveHandlerStatementNode node)
        {
            TrackSourceLine(node);
            // Evaluate event and handler expressions
            var eventExpr = EventOperand(node.EventExpression);

            node.HandlerExpression?.Accept(this);
            var handlerExpr = _expressionResult;

            // Generate delegate removal call
            var removeCall = new IRCall(
                _currentFunction.GetNextTempName(),
                "Delegate.Remove",
                new TypeInfo("Delegate", TypeKind.Delegate)
            );
            if (eventExpr != null) removeCall.Arguments.Add(eventExpr);
            if (handlerExpr != null) removeCall.Arguments.Add(handlerExpr);
            EmitInstruction(removeCall);
        }

        public void Visit(TypePatternNode node)
        {
            // Type patterns are handled in the Select Case code generation
            // The pattern generates a type check: If TypeOf expr Is Type Then
            // For now, just ensure the When guard is evaluated if present
            if (node.WhenGuard != null)
            {
                node.WhenGuard.Accept(this);
            }
        }

        public void Visit(ConstantPatternNode node)
        {
            // Constant patterns generate equality checks
            // Evaluate the constant value
            node.Value?.Accept(this);

            if (node.WhenGuard != null)
            {
                node.WhenGuard.Accept(this);
            }
        }

        public void Visit(RangePatternNode node)
        {
            // Range patterns generate: lower <= expr AndAlso expr <= upper
            node.LowerBound?.Accept(this);
            var lowerValue = _expressionResult;

            node.UpperBound?.Accept(this);
            var upperValue = _expressionResult;

            if (node.WhenGuard != null)
            {
                node.WhenGuard.Accept(this);
            }
        }

        public void Visit(ComparisonPatternNode node)
        {
            // Comparison patterns generate: expr op value
            node.Value?.Accept(this);

            if (node.WhenGuard != null)
            {
                node.WhenGuard.Accept(this);
            }
        }

        public void Visit(NothingPatternNode node)
        {
            // Nothing patterns generate: expr Is Nothing
            // The actual code generation is handled in Select Case
            if (node.WhenGuard != null)
            {
                node.WhenGuard.Accept(this);
            }
        }

        public void Visit(OrPatternNode node)
        {
            // Or patterns generate: pattern1 OrElse pattern2 OrElse ...
            foreach (var alt in node.Alternatives)
            {
                alt.Accept(this);
            }

            if (node.WhenGuard != null)
            {
                node.WhenGuard.Accept(this);
            }
        }

        public void Visit(TuplePatternNode node)
        {
            // Tuple patterns generate deconstruction checks
            foreach (var element in node.Elements)
            {
                element.Accept(this);
            }

            if (node.WhenGuard != null)
            {
                node.WhenGuard.Accept(this);
            }
        }

        public void Visit(BindingPatternNode node)
        {
            // Binding pattern captures the value with a variable name
            // The When guard provides the actual matching condition
            if (node.WhenGuard != null)
            {
                node.WhenGuard.Accept(this);
            }
        }

        public void Visit(AwaitExpressionNode node)
        {
            TrackSourceLine(node);
            IRValue taskExpr = null;

            // Special handling for CallExpressionNode - don't emit it separately
            // Instead, create the IRCall and embed it in the IRAwait
            if (node.Expression is CallExpressionNode callNode)
            {
                // ⭐ #124: each name as DECLARED when the analyzer bound it (a user Function, a Type
                // receiver), as written otherwise (Task.Delay) — the spelling every other call site
                // already takes from the resolved symbol.
                string functionName = null;
                if (callNode.Callee is IdentifierExpressionNode idExpr)
                {
                    functionName = DeclaredSpelling(idExpr);
                }
                else if (callNode.Callee is MemberAccessExpressionNode memberExpr &&
                         memberExpr.Object is IdentifierExpressionNode objExpr)
                {
                    // Qualified call like Task.Delay(10)
                    functionName = $"{DeclaredSpelling(objExpr)}.{DeclaredMemberSpelling(memberExpr)}";
                }

                if (functionName != null)
                {
                    var returnType = _semanticAnalyzer.GetNodeType(callNode);
                    var tempName = _currentFunction.GetNextTempName();
                    var call = new IRCall(tempName, functionName, returnType);

                    // Evaluate arguments
                    foreach (var arg in callNode.Arguments)
                    {
                        arg.Accept(this);
                        call.Arguments.Add(_expressionResult);
                    }

                    // Don't emit the call - it will be part of the await
                    taskExpr = call;
                }
            }

            if (taskExpr == null)
            {
                // For other expressions (complex member calls, variables), evaluate normally
                node.Expression?.Accept(this);
                taskExpr = _expressionResult;
            }

            // Generate IRAwait instruction
            // Await unwraps Task(Of T) to T - the semantic analyzer records the awaited type
            var resultName = _currentFunction.GetNextTempName();
            var resultType = _semanticAnalyzer.GetNodeType(node)
                             ?? taskExpr?.Type
                             ?? new TypeInfo("Object", TypeKind.Class);
            var awaitInst = new IRAwait(resultName, taskExpr, resultType);
            EmitInstruction(awaitInst);

            _expressionResult = awaitInst;
        }

        public void Visit(YieldStatementNode node)
        {
            TrackSourceLine(node);
            if (node.IsBreak)
            {
                // Yield Break - generate IRYield with IsBreak = true
                EmitInstruction(new IRYield(null, isBreak: true));
            }
            else
            {
                // Yield Return - yield a value
                node.Value?.Accept(this);
                var yieldValue = _expressionResult;

                // Generate IRYield instruction
                EmitInstruction(new IRYield(yieldValue, isBreak: false));
            }
        }

        public void Visit(LinqQueryExpressionNode node)
        {
            TrackSourceLine(node);

            // ⭐ #224: a query lowers to the IR METHOD SYNTAX already produces — a chain of instance
            // calls on the running sequence, each clause's expression a LAMBDA whose parameter is the
            // range variable: `From x In xs Where x > 2 Select x * 10` is
            // `xs.Where(Function(x) x > 2).Select(Function(x) x * 10)`. No IR node of its own, so each
            // backend runs a query exactly as far as it runs that method syntax (C# through System.Linq,
            // JavaScript onto Array methods) and refuses it where it refuses that.
            //
            // Before, each clause's expression was evaluated ONCE, inline in the creator, and handed to
            // a free call named after the clause (`Where(xs, x > 2)`): no backend could run it.
            //
            // The range variable (#169, ADR-0013 D5) is "registered where the lowering introduces the
            // parameter that carries it": each clause's lambda pushes it as its parameter
            // (BuildLambda). It is reserved in the creator too, as before (ADR-0018 D1): C# inlines
            // the lambda into the creator's body, where a temp of the same name would collide.
            var objectType = new TypeInfo("Object", TypeKind.Class);
            IRValue sequence = null;
            Symbol range = null;
            TypeInfo element = objectType;

            foreach (var clause in node.Clauses)
            {
                switch (clause)
                {
                    case FromClause from:
                        from.Collection?.Accept(this);
                        sequence = _expressionResult;
                        range = _semanticAnalyzer.LinqRangeVariables.TryGetValue(from, out var declared)
                                && declared.Count > 0
                            ? declared[0]
                            : new Symbol(from.VariableName, SymbolKind.Variable, objectType, from.Line, from.Column);
                        element = range.Type ?? objectType;
                        ReserveInCurrentFunction(range.Name);
                        break;

                    case WhereClause where:
                        sequence = QueryOperator(sequence, "Where", element,
                            QueryLambda(range, where.Condition, new TypeInfo("Boolean", TypeKind.Primitive)));
                        break;

                    case SelectClause select:
                        var projected = _semanticAnalyzer.GetNodeType(select.Selector) ?? objectType;
                        sequence = QueryOperator(sequence, "Select", projected,
                            QueryLambda(range, select.Selector, projected));
                        element = projected;
                        break;

                    case OrderByClause orderBy:
                        var key = _semanticAnalyzer.GetNodeType(orderBy.KeySelector) ?? objectType;
                        sequence = QueryOperator(sequence, orderBy.Descending ? "OrderByDescending" : "OrderBy",
                            element, QueryLambda(range, orderBy.KeySelector, key));
                        break;

                    // A count is a VALUE, evaluated once where the query is built — as VB evaluates it.
                    case TakeClause take:
                        take.Count?.Accept(this);
                        sequence = QueryOperator(sequence, "Take", element, _expressionResult);
                        break;

                    case SkipClause skip:
                        skip.Count?.Accept(this);
                        sequence = QueryOperator(sequence, "Skip", element, _expressionResult);
                        break;

                    case DistinctClause:
                        sequence = QueryOperator(sequence, "Distinct", element);
                        break;

                    default:
                        // Group By, Join, Aggregate, Let: SemanticAnalyzer.RefuseUnloweredQueryClause.
                        throw new InvalidOperationException(
                            $"Internal compiler error: the query clause '{clause.GetType().Name}' (line {clause.Line}) "
                            + "reached the IR builder, but the analyzer refuses it (#224); refusing to lower it.");
                }
            }

            _expressionResult = sequence;
        }

        /// <summary>#224: one query operator — <c>sequence.Method(arguments)</c>, an IEnumerable(Of element).</summary>
        private IRValue QueryOperator(IRValue sequence, string method, TypeInfo element, params IRValue[] arguments)
        {
            var call = new IRInstanceMethodCall(_currentFunction.GetNextTempName(), sequence, method,
                _semanticAnalyzer.QuerySequenceType(element));
            foreach (var argument in arguments)
            {
                call.Arguments.Add(argument);
                call.ByRefArguments.Add(false);
            }
            EmitInstruction(call);
            return call;
        }

        /// <summary>
        /// #224: a clause's expression as <c>Function(range) expression</c> — a <c>Func(Of T, R)</c>
        /// whose one parameter is the range variable, built by <see cref="BuildLambda"/> exactly as a
        /// written lambda is.
        /// </summary>
        private IRVariable QueryLambda(Symbol range, ExpressionNode body, TypeInfo returnType)
        {
            var parameterType = range.Type ?? new TypeInfo("Object", TypeKind.Class);
            var lambdaFunc = new IRFunction($"__lambda_{_lambdaCounter++}", returnType)
            {
                IsLambda = true,
                ModuleName = _currentModuleName ?? _module?.Name,
            };
            lambdaFunc.Parameters.Add(new IRVariable(range.Name, parameterType) { IsParameter = true });

            var delegateType = new TypeInfo("Func", TypeKind.Delegate);
            delegateType.GenericArguments.Add(parameterType);
            delegateType.GenericArguments.Add(returnType);

            return BuildLambda(lambdaFunc, delegateType, () =>
            {
                body.Accept(this);
                EmitInstruction(new IRReturn(_expressionResult));
            });
        }

        public void Visit(InlineCodeNode node)
        {
            TrackSourceLine(node);
            // Create an inline code instruction that the code generator will handle
            var inlineInstr = new IRInlineCode(node.Language, node.Code);
            EmitInstruction(inlineInstr);
        }

        // ====================================================================
        // Preprocessor Directives
        // ====================================================================
        // Note: Preprocessor directives are typically processed before IR generation.
        // These methods handle cases where preprocessor nodes reach the IR builder.

        public void Visit(PreprocessorDefineNode node)
        {
            // Preprocessor #Define is typically handled during preprocessing
            _currentBlock.AddInstruction(new IRComment($"#Define {node.Name}" + (node.Value != null ? $" = {node.Value}" : "")));
        }

        public void Visit(PreprocessorUndefineNode node)
        {
            _currentBlock.AddInstruction(new IRComment($"#Undefine {node.Name}"));
        }

        public void Visit(PreprocessorIfNode node)
        {
            // In a true preprocessor, this would conditionally include/exclude code
            // For now, emit all branches with comments
            _currentBlock.AddInstruction(new IRComment("#If block"));
            foreach (var stmt in node.ThenBody)
            {
                stmt.Accept(this);
            }

            foreach (var elseIf in node.ElseIfClauses)
            {
                _currentBlock.AddInstruction(new IRComment("#ElseIf block"));
                foreach (var stmt in elseIf.Body)
                {
                    stmt.Accept(this);
                }
            }

            if (node.ElseBody.Count > 0)
            {
                _currentBlock.AddInstruction(new IRComment("#Else block"));
                foreach (var stmt in node.ElseBody)
                {
                    stmt.Accept(this);
                }
            }
            _currentBlock.AddInstruction(new IRComment("#EndIf"));
        }

        public void Visit(PreprocessorIncludeNode node)
        {
            _currentBlock.AddInstruction(new IRComment($"#Include \"{node.FilePath}\""));
        }

        public void Visit(PreprocessorConstNode node)
        {
            _currentBlock.AddInstruction(new IRComment($"#Const {node.Name}"));
        }

        public void Visit(PreprocessorRegionNode node)
        {
            _currentBlock.AddInstruction(new IRComment($"#Region {node.Name}"));
            foreach (var stmt in node.Body)
            {
                stmt.Accept(this);
            }
            _currentBlock.AddInstruction(new IRComment("#End Region"));
        }

        public void Visit(DeclareNode node)
        {
            TrackSourceLine(node);
            // Create an extern declaration in the IR module
            var externDecl = new IRExternDeclaration
            {
                Name = node.Name,
                IsFunction = node.IsFunction,
                LibraryName = node.LibraryName,
                AliasName = node.AliasName,
                CallingConvention = node.Convention.ToString()
            };

            // Add parameters
            foreach (var param in node.Parameters)
            {
                externDecl.Parameters.Add(new IRParameter
                {
                    Name = param.Name,
                    TypeName = param.Type?.Name ?? "Object",
                    Type = new TypeInfo(param.Type?.Name ?? "Object", TypeKind.Primitive),
                    IsOptional = param.IsOptional,
                    IsParamArray = param.IsParamArray,
                    IsByRef = param.IsByRef,
                    DefaultValue = BuildParameterDefault(param)
                });
            }

            // Set return type
            if (node.IsFunction && node.ReturnType != null)
            {
                externDecl.ReturnType = new TypeInfo(node.ReturnType.Name, TypeKind.Primitive);
            }
            else
            {
                externDecl.ReturnType = new TypeInfo("Void", TypeKind.Void);
            }

            _module.ExternDeclarations[node.Name] = externDecl;
        }

        // ====================================================================
        // Statements
        // ====================================================================

        public void Visit(BlockNode node)
        {
            foreach (var statement in node.Statements)
            {
                TrackSourceLine(statement);
                statement.Accept(this);

                // Stop if we hit a terminator
                if (_currentBlock.IsTerminated())
                    break;
            }
        }

        public void Visit(IfStatementNode node)
        {
            TrackSourceLine(node);
            // Evaluate condition
            node.Condition.Accept(this);
            var condition = _expressionResult;

            // Create blocks with unique names to handle nested ifs
            var ifId = _ifCounter++;
            var thenBlock = _currentFunction.CreateBlock($"if{ifId}.then");
            var elseBlock = node.ElseBlock != null || node.ElseIfClauses.Count > 0
                ? _currentFunction.CreateBlock($"if{ifId}.else")
                : null;
            var mergeBlock = _currentFunction.CreateBlock($"if{ifId}.end");

            // Emit conditional branch
            var branchTarget = elseBlock ?? mergeBlock;
            EmitInstruction(new IRConditionalBranch(condition, thenBlock, branchTarget));

            // Generate then block
            _currentBlock = thenBlock;
            node.ThenBlock.Accept(this);
            if (!_currentBlock.IsTerminated())
            {
                EmitInstruction(new IRBranch(mergeBlock));
            }

            // Generate else/elseif blocks
            if (node.ElseIfClauses.Count > 0 || node.ElseBlock != null)
            {
                _currentBlock = elseBlock;

                // Handle elseif chain. Reuse this If's id plus a per-clause index so each
                // ElseIf gets a UNIQUE label: without it, two ElseIf clauses (in one chain or
                // across two If statements) both emit `elseif_then:`/`elseif_else:` C++ labels
                // -> C2045 "label redefined" (same class of bug as the loop/Try labels).
                int elseIfIdx = 0;
                foreach (var (elseIfCond, elseIfBlock) in node.ElseIfClauses)
                {
                    elseIfCond.Accept(this);
                    var elseIfCondition = _expressionResult;

                    var elseIfThen = _currentFunction.CreateBlock($"if{ifId}.elseif{elseIfIdx}.then");
                    var elseIfNext = _currentFunction.CreateBlock($"if{ifId}.elseif{elseIfIdx}.else");
                    elseIfIdx++;

                    EmitInstruction(new IRConditionalBranch(elseIfCondition, elseIfThen, elseIfNext));

                    _currentBlock = elseIfThen;
                    elseIfBlock.Accept(this);
                    if (!_currentBlock.IsTerminated())
                    {
                        EmitInstruction(new IRBranch(mergeBlock));
                    }

                    _currentBlock = elseIfNext;
                }

                // Final else block
                if (node.ElseBlock != null)
                {
                    node.ElseBlock.Accept(this);
                }

                if (!_currentBlock.IsTerminated())
                {
                    EmitInstruction(new IRBranch(mergeBlock));
                }
            }

            // Continue with merge block
            _currentBlock = mergeBlock;
        }

        public void Visit(SelectStatementNode node)
        {
            TrackSourceLine(node);
            // Evaluate switch expression
            node.Expression.Accept(this);
            var switchValue = _expressionResult;

            // Use unique prefix for this switch statement
            var switchId = _switchCounter++;

            // Create blocks with unique names
            var defaultBlock = _currentFunction.CreateBlock($"switch{switchId}.default");
            var endBlock = _currentFunction.CreateBlock($"switch{switchId}.end");

            var switchInst = new IRSwitch(switchValue, defaultBlock);
            switchInst.EndBlock = endBlock;  // Store reference to end block

            // Generate case blocks
            var caseBlocks = new List<BasicBlock>();
            // The pattern variables each clause declares, re-registered around that clause's
            // body so a body sees its OWN clause's binding, never a sibling's same-named one.
            var clauseBindings = new Dictionary<CaseClauseNode, List<IRVariable>>();
            int caseIndex = 0;
            // #184: a Case value is compared AS the subject's type, so a Char value in a String
            // Select widens to String (CaseValueFor). Saved and restored: Selects nest.
            var outerSelectSubjectType = _selectSubjectType;
            _selectSubjectType = switchValue?.Type;
            try
            {
                foreach (var caseClause in node.Cases)
                {
                    if (caseClause.IsElse)
                    {
                        // Default case
                        continue;
                    }

                    var caseBlock = _currentFunction.CreateBlock($"switch{switchId}_case_{caseIndex++}");
                    caseBlocks.Add(caseBlock);

                    // Add case values (simple constant matching)
                    foreach (var caseValue in caseClause.Values)
                    {
                        caseValue.Accept(this);
                        var value = CaseValueFor(_expressionResult);
                        switchInst.Cases.Add((value, caseBlock));
                    }

                    // Add pattern cases
                    var bindings = new List<IRVariable>();
                    clauseBindings[caseClause] = bindings;
                    try
                    {
                        foreach (var pattern in caseClause.Patterns)
                        {
                            var patternCase = ConvertPatternToIR(pattern, caseBlock, bindings);
                            if (patternCase != null)
                            {
                                switchInst.PatternCases.Add(patternCase);
                            }
                        }
                    }
                    finally
                    {
                        foreach (var bound in bindings) PopVariableVersion(bound.Name);
                    }
                }
            }
            finally
            {
                _selectSubjectType = outerSelectSubjectType;
            }

            EmitInstruction(switchInst);

            // Generate case bodies
            int caseBlockIndex = 0;
            for (int i = 0; i < node.Cases.Count; i++)
            {
                var caseClause = node.Cases[i];

                if (caseClause.IsElse)
                {
                    _currentBlock = defaultBlock;
                }
                else
                {
                    _currentBlock = caseBlocks[caseBlockIndex++];
                }

                var bodyBindings = clauseBindings.TryGetValue(caseClause, out var own)
                    ? own : new List<IRVariable>();
                foreach (var bound in bodyBindings) PushVariableVersion(bound.Name, bound);
                try
                {
                    caseClause.Body.Accept(this);
                }
                finally
                {
                    foreach (var bound in bodyBindings) PopVariableVersion(bound.Name);
                }

                if (!_currentBlock.IsTerminated())
                {
                    EmitInstruction(new IRBranch(endBlock));
                }
            }

            // Default block (if no else case was provided)
            _currentBlock = defaultBlock;
            if (!_currentBlock.IsTerminated())
            {
                EmitInstruction(new IRBranch(endBlock));
            }

            _currentBlock = endBlock;
        }

        /// <summary>The IR type of the innermost Select Case subject while its Case values are built
        /// (#184, <see cref="CaseValueFor"/>); null outside one.</summary>
        private TypeInfo _selectSubjectType;

        /// <summary>
        /// #184: a Case value as the Select compares it — a Char value in a String Select widens to
        /// String, as VB converts each Case expression to the subject's type. Before, the char
        /// reached the String comparison as it stood: CS0029 on C#, a C++ string/char compare that
        /// does not build, and an InvalidProgramException on MSIL. #186: a <c>Nothing</c> Case value
        /// in a value-type Select (<c>Case Is &gt; Nothing</c>, a range bound) is that type's default
        /// (<see cref="NothingAsValueType"/>); a bare <c>Case Nothing</c> is a pattern of its own,
        /// lowered the same way in <see cref="ConvertPatternToIR"/>. Any other value is unchanged.
        /// </summary>
        private IRValue CaseValueFor(IRValue value) =>
            WidenCharToString(NothingAsValueType(value, _selectSubjectType), _selectSubjectType);

        /// <param name="bindings">Receives every pattern variable this pattern declares, each
        /// already pushed onto <see cref="_variableVersions"/> so its When guard (and, re-pushed
        /// by the caller, the clause body) resolves it. The caller pops them. ⛔ A declaration
        /// site (#169, ADR-0013 D5): the analyzer binds a guard's <c>n</c> to the pattern's
        /// Local, and an unregistered Local is an internal compiler error, not a silent create.
        /// </param>
        private IRPatternCase ConvertPatternToIR(PatternNode pattern, BasicBlock target, List<IRVariable> bindings)
        {
            IRPatternCase result = null;

            switch (pattern)
            {
                case TypePatternNode typePattern:
                    var typeCase = new IRTypePatternCase(
                        typePattern.MatchType?.Name ?? "Object",
                        target
                    );
                    typeCase.BindingVariable = typePattern.VariableName;
                    RegisterPatternBinding(typePattern, typePattern.VariableName, bindings);
                    result = typeCase;
                    break;

                case RangePatternNode rangePattern:
                    rangePattern.LowerBound.Accept(this);
                    var lower = CaseValueFor(_expressionResult);
                    rangePattern.UpperBound.Accept(this);
                    var upper = CaseValueFor(_expressionResult);
                    result = new IRRangePatternCase(lower, upper, target);
                    break;

                case ComparisonPatternNode compPattern:
                    compPattern.Value.Accept(this);
                    var compValue = CaseValueFor(_expressionResult);
                    result = new IRComparisonPatternCase(compPattern.Operator, compValue, target);
                    break;

                case ConstantPatternNode constPattern:
                    constPattern.Value.Accept(this);
                    var constValue = CaseValueFor(_expressionResult);
                    result = new IRConstantPatternCase(constValue, target);
                    break;

                case NothingPatternNode nothingPattern:
                    // #186: `Case Nothing` (no Is) is VB's `subject = Nothing`, so on a VALUE-type
                    // subject it is `Case <the default>`, built as `Case 0` would be. Left as a null
                    // test it was CS0037 on C#, did not build on C++ and never matched on
                    // JavaScript. `Case Is Nothing` (identity) and a reference or Object subject
                    // keep the Nothing test, including MSIL's late-bound one for Object (#177).
                    if (!nothingPattern.WrittenWithIs && TypeInfo.NothingIsDefaultValue(_selectSubjectType))
                    {
                        result = new IRConstantPatternCase(NothingAs(_selectSubjectType), target);
                        break;
                    }
                    result = new IRNothingPatternCase(target) { WrittenWithIs = nothingPattern.WrittenWithIs };
                    break;

                case OrPatternNode orPattern:
                    var orCase = new IROrPatternCase(target);
                    foreach (var alt in orPattern.Alternatives)
                    {
                        var altCase = ConvertPatternToIR(alt, target, bindings);
                        if (altCase != null)
                        {
                            orCase.Alternatives.Add(altCase);
                        }
                    }
                    result = orCase;
                    break;

                case TuplePatternNode tuplePattern:
                    var tupleCase = new IRTuplePatternCase(target);
                    foreach (var elem in tuplePattern.Elements)
                    {
                        var elemCase = ConvertPatternToIR(elem, target, bindings);
                        if (elemCase != null)
                        {
                            tupleCase.Elements.Add(elemCase);
                        }
                    }
                    result = tupleCase;
                    break;

                case BindingPatternNode bindingPattern:
                    var bindingCase = new IRBindingPatternCase(target);
                    bindingCase.BindingVariable = bindingPattern.VariableName;
                    RegisterPatternBinding(bindingPattern, bindingPattern.VariableName, bindings);
                    result = bindingCase;
                    break;

                default:
                    return null;
            }

            // Handle When guard
            // Suppress instruction emission so optimization passes won't modify the When guard
            if (result != null && pattern.WhenGuard != null)
            {
                var blockBefore = _currentBlock;
                _suppressEmit = true;
                pattern.WhenGuard.Accept(this);
                _suppressEmit = false;
                result.WhenGuard = _expressionResult;

                // A guard is ONE inline expression tree; nothing in it may move the builder to
                // another block. If something does, everything after the Select Case would be
                // built into a block no branch reaches — the program silently stops there (how
                // AndAlso/OrElse in a guard behaved until BuildShortCircuit learned to stay
                // inline). Refuse instead of truncating.
                if (!ReferenceEquals(_currentBlock, blockBefore))
                {
                    _currentBlock = blockBefore;
                    throw new InvalidOperationException(
                        $"Line {pattern.Line}: this 'When' guard needs control flow the compiler "
                        + "cannot build inside a Case guard. Compute it into a variable before the "
                        + "Select Case and test the variable in the guard.");
                }
            }

            return result;
        }

        /// <summary>
        /// Registers the variable a type or binding pattern declares, typed as the analyzer
        /// declared it (recorded on the pattern node). A pattern the analyzer declared nothing
        /// for — a type pattern whose type did not resolve — registers nothing.
        /// </summary>
        private void RegisterPatternBinding(PatternNode pattern, string name, List<IRVariable> bindings)
        {
            if (string.IsNullOrEmpty(name)) return;
            var type = _semanticAnalyzer?.GetNodeType(pattern);
            if (type == null) return;
            var variable = CreateVariable(name, type, _nextVersion++);
            PushVariableVersion(name, variable);
            bindings.Add(variable);
        }

        public void Visit(CaseClauseNode node)
        {
            // Handled in SelectStatementNode
        }

        /// <summary>
        /// The type of interface property <paramref name="prop"/>, as the semantic analyzer
        /// resolved it — <paramref name="resolved"/> is <c>GetNodeType(prop)</c>, the same
        /// read a class property gets, so an interface property and the class property that
        /// implements it carry the same <see cref="TypeInfo"/> for the same declared text
        /// (ADR-0005 D3).
        ///
        /// <para>⛔ THERE IS NO STAND-IN, ON PURPOSE. This used to invent
        /// <c>new TypeInfo(name, TypeKind.Class)</c> from the bare name, which made every
        /// interface property class-kinded — <c>Integer</c> included — silently. The analyzer
        /// now records a type for every interface property it visits (an unknown name is a
        /// diagnostic there, as it is for a class property), so a null here means an interface
        /// property reached the IR without being analysed: a compiler bug, reported as one in
        /// every build. Not <c>Debug.Assert</c>: the suite runs Release, where that compiles
        /// away. A thrown exception is how this builder already refuses what it cannot lower.</para>
        ///
        /// <para>Internal and static so a test can reach the refusal directly — no parseable
        /// program can.</para>
        /// </summary>
        internal static TypeInfo InterfacePropertyType(TypeInfo resolved, string interfaceName, PropertyNode prop)
        {
            if (resolved != null) return resolved;

            throw new InvalidOperationException(
                $"Internal compiler error: interface property '{interfaceName}.{prop?.Name}' "
                + $"(declared As '{prop?.PropertyType?.Name ?? "<none>"}') reached the IR builder with no "
                + "type from semantic analysis. Refusing to invent one (ADR-0005 D3).");
        }

        /// <summary>
        /// Gets TypeInfo from a type name string for built-in types
        /// </summary>
        private TypeInfo GetTypeInfoFromName(string typeName)
        {
            return typeName?.ToLower() switch
            {
                "integer" => new TypeInfo("Integer", TypeKind.Primitive),
                "int" => new TypeInfo("Integer", TypeKind.Primitive),
                "int32" => new TypeInfo("Integer", TypeKind.Primitive),
                "long" => new TypeInfo("Long", TypeKind.Primitive),
                "int64" => new TypeInfo("Long", TypeKind.Primitive),
                "short" => new TypeInfo("Short", TypeKind.Primitive),
                "int16" => new TypeInfo("Short", TypeKind.Primitive),
                "byte" => new TypeInfo("Byte", TypeKind.Primitive),
                "single" => new TypeInfo("Single", TypeKind.Primitive),
                "float" => new TypeInfo("Single", TypeKind.Primitive),
                "double" => new TypeInfo("Double", TypeKind.Primitive),
                "decimal" => new TypeInfo("Decimal", TypeKind.Primitive),
                "boolean" => new TypeInfo("Boolean", TypeKind.Primitive),
                "bool" => new TypeInfo("Boolean", TypeKind.Primitive),
                "string" => new TypeInfo("String", TypeKind.Class),
                "object" => new TypeInfo("Object", TypeKind.Class),
                _ => null
            };
        }

        /// <summary>
        /// Tries to determine if a For loop step expression is negative at compile time.
        /// </summary>
        private bool IsNegativeStep(ExpressionNode stepExpr)
        {
            if (stepExpr == null)
                return false; // Default step is 1 (positive)

            // Check for unary minus on a literal: -2, -1, etc.
            if (stepExpr is UnaryExpressionNode unary && unary.Operator == "-")
            {
                // -<positive literal> is negative
                if (unary.Operand is LiteralExpressionNode innerLit)
                {
                    if (innerLit.Value is int i && i > 0) return true;
                    if (innerLit.Value is long l && l > 0) return true;
                    if (innerLit.Value is double d && d > 0) return true;
                    if (innerLit.Value is float f && f > 0) return true;
                }
                return true; // Assume negative for unary minus on unknown expression
            }

            // Check for negative literal directly (parser might create this)
            if (stepExpr is LiteralExpressionNode lit)
            {
                if (lit.Value is int i && i < 0) return true;
                if (lit.Value is long l && l < 0) return true;
                if (lit.Value is double d && d < 0) return true;
                if (lit.Value is float f && f < 0) return true;
            }

            return false; // Assume positive for unknown expressions
        }

        public void Visit(ForLoopNode node)
        {
            TrackSourceLine(node);
            // Create loop blocks (suffix keeps labels unique per loop — see ForEachLoopNode).
            var forId = _forCounter++;
            var condBlock = _currentFunction.CreateBlock($"for{forId}.cond");
            var bodyBlock = _currentFunction.CreateBlock($"for{forId}.body");
            var incBlock = _currentFunction.CreateBlock($"for{forId}.inc");
            var endBlock = _currentFunction.CreateBlock($"for{forId}.end");

            // Initialize loop variable
            node.Start.Accept(this);
            var startValue = _expressionResult;

            // Determine loop variable type - use inline type if specified, otherwise use start value type
            TypeInfo loopVarType = startValue.Type;

            // ⚠ THE TWO SPELLINGS ARE DIFFERENT STATEMENTS AND MUST NOT SHARE A GUARD.
            // `For i As Integer = 1 To 3` DECLARES i — it introduces a loop-scoped variable
            // that SHADOWS any same-named field or module global, which is VB's rule and what
            // every backend already did. `For i = 1 To 3` declares nothing; it drives whatever
            // i already denotes. Measured on all four backends against the pre-change build:
            // with a module-level `Dim g`, a `For g As Integer` loop in another Sub leaves g
            // at 0 (correct: it shadowed) while a `For g` loop leaves it at 4 (correct: it
            // drove the global). Collapsing both into one storage-resolving guard broke the
            // second and would equally have broken the first in the other direction.
            if (!string.IsNullOrEmpty(node.VariableType))
            {
                loopVarType = GetTypeInfoFromName(node.VariableType) ?? startValue.Type;

                // The inline declaration: always its own local, deduped only against itself.
                var declared = new IRVariable(node.Variable, loopVarType, 0);
                if (!_currentFunction.LocalVariables.Any(v => v.Name == node.Variable))
                {
                    _currentFunction.LocalVariables.Add(declared);
                }
            }

            // ⛔ THE INDUCTION VARIABLE NEEDS STORAGE, AND THE INFERRED FORM USED TO GET NONE.
            // This registration lived INSIDE the `VariableType` branch above, so
            // `For i As Integer = 1 To n` worked and `For i = 1 To n` — the ordinary VB
            // spelling — produced a loop over a variable no backend had declared. Measured on
            // ALL FOUR backends, compiled and run:
            //   C#     CS0103: The name 'i' does not exist in the current context (×5)
            //   C++    error: use of undeclared identifier 'i'  at  `i = 1;`
            //   JS     ReferenceError: i is not defined         at  `i = 1;`
            //   MSIL   InvalidProgramException  (`// WARNING: Unknown local 'i'` in the IL)
            // One omission, four identical symptoms — every backend writes its declarations
            // from IRFunction.LocalVariables, so this is the shared cause and not a per-backend
            // gap. It is NOT the For Each situation: there IRBuilder deliberately keeps the
            // element variable out of the list because `foreach`/`for(:)` declares it in the
            // target language. A counted For has no such construct; each backend emits a bare
            // assignment.
            //
            // ⚠ Registered only when the name does not ALREADY resolve to storage, which is
            // exactly the resolution GetOrCreateVariable performs on the next line — and it
            // must be asked BEFORE that call, which pushes a version of its own. Without the
            // guard, `For Total = 1 To 3` where Total is a FIELD or a module global would
            // acquire a same-named local and the loop would silently stop mutating the member.
            // The already-a-local case is what keeps `Dim i As Integer = 100` followed by
            // `For i = 1 To 3` (which works today on all four backends) unchanged.
            //
            // ⭐ #124 (ADR-0013 D3/D6): WHICH storage is the analyzer's answer, not a string test.
            // It bound the loop's ControlReference to what the name already denotes (a local, a
            // parameter, a field or property, a module global), and the loop drives THAT, reached
            // by its DECLARED spelling through the one lookup every bound reference uses
            // (BoundVariable) — whatever case the loop spells it in, as VB does. Before, the
            // Ordinal test below missed `For total` over a local or parameter `Total` (a second,
            // shadowing local: the loop left `Total` untouched) and resolved `For total` over a
            // field `Total` to a variable named `total` (undeclared on C++, a different property
            // on JavaScript).
            //
            // ⚠ When the analyzer says the name denotes NOTHING yet, the loop declares it, and the
            // Ordinal test is kept for exactly one job: not declaring twice a same-spelled local the
            // function already declares (a `Dim` in an earlier, closed block), which the analyzer
            // rightly no longer sees.
            IdentifierExpressionNode drivenReference = null;
            if (string.IsNullOrEmpty(node.VariableType)
                && node.ControlReference?.Binding is { } controlBinding
                && IsStorageBinding(controlBinding.Kind))
            {
                drivenReference = node.ControlReference;
            }
            else if (string.IsNullOrEmpty(node.VariableType) && !ResolvesToExistingStorage(node.Variable))
            {
                _currentFunction.LocalVariables.Add(new IRVariable(node.Variable, loopVarType, 0));
            }

            var loopVar = drivenReference != null
                ? BoundVariable(drivenReference, drivenReference.Binding, loopVarType)
                : GetOrCreateVariable(node.Variable, loopVarType);
            EmitInstruction(new IRAssignment(loopVar, startValue));

            // The spelling the increment writes back under: the storage's declared one when the
            // loop drives existing storage (#124), else the loop's own. #219: a driven procedure's
            // return variable is written under its carrier's name — `For F = 1 To 3` inside F.
            // #229: and a local with a name of its own (a second declaration of the spelling) is
            // written under that name, whether the loop drives it or reuses it.
            var storageSpelling = (drivenReference != null
                && ReferenceEquals(loopVar, _procedureReturn?.Carrier)) || _ownNamedLocals.Contains(loopVar)
                    ? loopVar.Name
                    : drivenReference?.Binding.DeclaredName ?? node.Variable;

            // ⭐ #169 (ADR-0013 D5): the analyzer declares the loop's control variable in the loop's
            // own scope, so the body's references to it are bound as a Local of this name — and
            // bind to WHATEVER the line above resolved it to, a module global included, which
            // GetOrCreateVariable returns without registering. Registered for the loop only.
            PushVariableVersion(node.Variable, loopVar);

            // Jump to condition
            EmitInstruction(new IRBranch(condBlock));

            // Condition block
            _currentBlock = condBlock;
            node.End.Accept(this);
            var endValue = _expressionResult;

            var tempName = _currentFunction.GetNextTempName();
            var compareKind = IsNegativeStep(node.Step) ? CompareKind.Ge : CompareKind.Le;
            var cond = new IRCompare(tempName, compareKind, loopVar, endValue,
                new TypeInfo("Boolean", TypeKind.Primitive));
            EmitInstruction(cond);

            EmitInstruction(new IRConditionalBranch(cond, bodyBlock, endBlock));

            // Push loop context (Continue goes to inc block)
            _loopStack.Push(new LoopContext("For", incBlock, endBlock, bodyBlock, _currentFunction));

            // Body block
            _currentBlock = bodyBlock;
            node.Body.Accept(this);

            if (!_currentBlock.IsTerminated())
            {
                EmitInstruction(new IRBranch(incBlock));
            }

            // Increment block
            _currentBlock = incBlock;
            IRValue stepValue;
            if (node.Step != null)
            {
                node.Step.Accept(this);
                stepValue = _expressionResult;
            }
            else
            {
                stepValue = new IRConstant(1, new TypeInfo("Integer", TypeKind.Primitive));
            }

            var incTemp = _currentFunction.GetNextTempName();
            var inc = new IRBinaryOp(incTemp, BinaryOpKind.Add, loopVar, stepValue, loopVar.Type);
            EmitInstruction(inc);

            var newLoopVar = CreateVariable(storageSpelling, loopVar.Type, _nextVersion++);
            EmitInstruction(new IRAssignment(newLoopVar, inc));
            PushVariableVersion(node.Variable, newLoopVar);

            EmitInstruction(new IRBranch(condBlock));

            // Pop loop context
            _loopStack.Pop();
            PopVariableVersion(node.Variable);
            PopVariableVersion(node.Variable);   // the registration above

            // Continue with end block
            _currentBlock = endBlock;
        }

        // ------------------------------------------------------------------------------
        // P2a-2 Task 9 (spec §8.5) — the two indexer producers. Both ask
        // SemanticAnalyzer.NetIndexerFor for the descriptor rather than deriving one: the
        // analyzer holds the resolver, and two derivations of one descriptor drift into two
        // mangled export names, which breaks §12.4's slots ≡ exports by construction.
        //
        // NetCategory is Unknown on purpose. An arbitrary resolved .NET type is Unknown to
        // BoundaryTypeRegistry BY DESIGN (§11.4), and Unknown is exactly what makes the
        // lowering's IsNativelyHandledCategory gate answer "route through the shim". Naming
        // ManagedOwned here would be a lie for every type outside the registry's five.
        // ------------------------------------------------------------------------------

        private bool TryEmitNetIndexerAccess(
            TypeInfo collectionType, ExpressionNode collectionExpr, List<ExpressionNode> indices)
        {
            var target = _semanticAnalyzer?.NetIndexerFor(collectionType, forWrite: false);
            if (target == null) return false;

            collectionExpr.Accept(this);
            var collection = _expressionResult;

            // Typed from the DESCRIPTOR's result type, never from the legacy element inference:
            // an Object-typed destination lowers to void*, and assigning an int32_t proxy
            // result into it is invalid C++ (and for a handle element, unsound).
            var elementType = _semanticAnalyzer.NetTypeInfoForResult(target.TypeFullName)
                              ?? _semanticAnalyzer.GetNodeType(collectionExpr)?.ElementType
                              ?? new TypeInfo("Object", TypeKind.Class);
            var access = new IRIndexerAccess(
                _currentFunction.GetNextTempName(), collection, elementType)
            {
                ResolvedNetTarget = target,
                ResolvedNetTargetIsExact = true,
                NetCategory = BoundaryTypeCategory.Unknown,
            };
            foreach (var index in indices)
            {
                index.Accept(this);
                access.Indices.Add(_expressionResult);
            }
            EmitInstruction(access);
            _expressionResult = access;
            return true;
        }

        private bool TryEmitNetIndexerStore(
            TypeInfo collectionType, ExpressionNode collectionExpr,
            List<ExpressionNode> indices, IRValue value)
        {
            var target = _semanticAnalyzer?.NetIndexerFor(collectionType, forWrite: true);
            if (target == null) return false;

            collectionExpr.Accept(this);
            var store = new IRIndexerStore(_expressionResult, value)
            {
                ResolvedNetTarget = target,
                ResolvedNetTargetIsExact = true,
                NetCategory = BoundaryTypeCategory.Unknown,
            };
            foreach (var index in indices)
            {
                index.Accept(this);
                store.Indices.Add(_expressionResult);
            }
            EmitInstruction(store);
            return true;
        }

        public void Visit(ForEachLoopNode node)
        {
            TrackSourceLine(node);
            // Evaluate collection expression
            node.Collection.Accept(this);
            var collection = _expressionResult;

            // Get element type from semantic analysis
            var elemType = _semanticAnalyzer.GetNodeType(node) ?? new TypeInfo("Object", TypeKind.Class);

            // Note: Don't add loop variable to LocalVariables - the foreach statement declares it

            // Create body and end blocks. The suffix makes labels unique per loop: without it,
            // two For Each loops in one function both emit a `foreach_end:` C++ label (C2045
            // "label redefined"). Backends that emit labels from block names (e.g. C++) rely on
            // this uniqueness; block Id alone isn't part of the emitted label.
            var suffix = _foreachCounter++;
            var bodyBlock = _currentFunction.CreateBlock($"foreach{suffix}.body");
            var endBlock = _currentFunction.CreateBlock($"foreach{suffix}.end");

            // ⭐ Task #168: `For Each x In coll` over an EXISTING `x` (no `As`) iterates a HIDDEN
            // variable, and the body begins with `x = hidden` — the analyzer decided which loops
            // those are and built the assignment (ForEachControlBinding); this never guesses.
            // Before it, every backend declared its own `x` from the IRForEach and the variable
            // the program named was never written (measured on all four, every entry point).
            ForEachControlBinding reusedControl = null;
            _semanticAnalyzer?.ForEachControlBindings?.TryGetValue(node, out reusedControl);

            // Emit IRForEach instruction
            var forEach = new IRForEach(reusedControl?.HiddenName ?? node.Variable, elemType, collection, bodyBlock, endBlock);

            // P2a-2 Task 9 (§8.5): a For Each over a HANDLE-represented .NET collection carries
            // the four IEnumerable<T>/IEnumerator<T> members the analyzer resolved. Absent for
            // every native collection, which is every program that existed before this.
            if (_semanticAnalyzer?.NetEnumerations != null
                && _semanticAnalyzer.NetEnumerations.TryGetValue(node, out var enumeration))
            {
                forEach.NetEnumeration = enumeration;
            }

            EmitInstruction(forEach);

            // Body block
            _currentBlock = bodyBlock;

            _loopStack.Push(new LoopContext("For", endBlock, endBlock, bodyBlock, _currentFunction));  // Continue goes to end (next iteration handled by foreach)

            // ⭐ #169 (ADR-0013 D5): the variable the IRForEach declares is REGISTERED for the body,
            // under the name it was declared with — the loop's own `x` (`As`, or a fresh name),
            // or #168's hidden element variable, which the analyzer synthesized and which is
            // bound by that name alone. Still not a LocalVariables entry: the backend's
            // foreach construct declares it. Before, the body's first reference minted it — by
            // the spelling of THAT reference, so `For Each Item …` read as `item` in a lambda
            // was a second, undeclared variable (CS0103 on C#, undeclared on C++, a
            // ReferenceError on JavaScript).
            var controlVariable = CreateVariable(forEach.VariableName, elemType, _nextVersion++);
            PushVariableVersion(controlVariable.Name, controlVariable);

            // The element reaches `x` FIRST, before any statement of the body can read `x` or
            // leave the iteration — so an `Exit For` leaves `x` holding the element being
            // processed, as VB does. Lowered by the ordinary assignment path, so a field, a module
            // global, a ByRef parameter and the assignment coercion are all its business.
            // #184: or `Dim s As String = hidden`, a Char element widened to the declared String.
            reusedControl?.Prologue.Accept(this);

            node.Body.Accept(this);
            _loopStack.Pop();
            PopVariableVersion(controlVariable.Name);

            // Branch back to foreach (will be handled by C# foreach semantics)
            if (!_currentBlock.IsTerminated())
            {
                EmitInstruction(new IRBranch(endBlock));
            }

            // Continue with end block
            _currentBlock = endBlock;
        }

        public void Visit(WithStatementNode node)
        {
            TrackSourceLine(node);
            // The parser desugared the block: every `.Member` in the body is a member access on
            // either the With's own plain name (nothing to lower here) or the carrier local
            // `Dim __withN = Object`, which lowers through the ordinary declaration path — declared,
            // pushed and reserved like any Dim, so every backend declares it.
            node.Carrier?.Accept(this);
            node.Body.Accept(this);
        }

        public void Visit(ImplicitWithMemberNode node)
        {
            if (node.Object == null)
            {
                // Outside any With block — the semantic analyzer already reported it.
                _expressionResult = new IRConstant(null, new TypeInfo("Object", TypeKind.Class));
                return;
            }

            // `.W` is `receiver.W`: the one member-read path (accessor, .NET descriptor, emission).
            // Stores and calls reach the member-access arms through the base type directly.
            Visit((MemberAccessExpressionNode)node);
        }

        public void Visit(WhileLoopNode node)
        {
            TrackSourceLine(node);
            var whileId = _whileCounter++;
            var condBlock = _currentFunction.CreateBlock($"while{whileId}.cond");
            var bodyBlock = _currentFunction.CreateBlock($"while{whileId}.body");
            var endBlock = _currentFunction.CreateBlock($"while{whileId}.end");

            EmitInstruction(new IRBranch(condBlock));

            // Condition block
            _currentBlock = condBlock;
            node.Condition.Accept(this);
            var condition = _expressionResult;
            EmitInstruction(new IRConditionalBranch(condition, bodyBlock, endBlock));

            // Body block
            _currentBlock = bodyBlock;
            _loopStack.Push(new LoopContext("While", condBlock, endBlock, bodyBlock, _currentFunction));
            node.Body.Accept(this);
            _loopStack.Pop();

            if (!_currentBlock.IsTerminated())
            {
                EmitInstruction(new IRBranch(condBlock));
            }

            // Continue with end block
            _currentBlock = endBlock;
        }

        public void Visit(DoLoopNode node)
        {
            TrackSourceLine(node);
            var doId = _doCounter++;
            var condBlock = _currentFunction.CreateBlock($"do{doId}.cond");
            var bodyBlock = _currentFunction.CreateBlock($"do{doId}.body");
            var endBlock = _currentFunction.CreateBlock($"do{doId}.end");

            if (node.IsConditionAtStart && node.Condition != null)
            {
                // Do While/Until ... Loop - condition at start (like a while loop)
                EmitInstruction(new IRBranch(condBlock));

                // Condition block
                _currentBlock = condBlock;
                node.Condition.Accept(this);
                var condition = _expressionResult;

                // For Until, swap true/false branches
                if (node.IsWhile)
                    EmitInstruction(new IRConditionalBranch(condition, bodyBlock, endBlock));
                else
                    EmitInstruction(new IRConditionalBranch(condition, endBlock, bodyBlock));

                // Body block
                _currentBlock = bodyBlock;
                _loopStack.Push(new LoopContext("Do", condBlock, endBlock, bodyBlock, _currentFunction));
                node.Body.Accept(this);
                _loopStack.Pop();

                if (!_currentBlock.IsTerminated())
                {
                    EmitInstruction(new IRBranch(condBlock));
                }
            }
            else
            {
                // Do ... Loop While/Until - condition at end (or infinite loop)
                EmitInstruction(new IRBranch(bodyBlock));

                // Body block
                _currentBlock = bodyBlock;
                _loopStack.Push(new LoopContext("Do", condBlock, endBlock, bodyBlock, _currentFunction));
                node.Body.Accept(this);
                _loopStack.Pop();

                if (!_currentBlock.IsTerminated())
                {
                    EmitInstruction(new IRBranch(condBlock));
                }

                // Condition block
                _currentBlock = condBlock;
                if (node.Condition != null)
                {
                    node.Condition.Accept(this);
                    var condition = _expressionResult;

                    // For Until, swap true/false branches
                    if (node.IsWhile)
                        EmitInstruction(new IRConditionalBranch(condition, bodyBlock, endBlock));
                    else
                        EmitInstruction(new IRConditionalBranch(condition, endBlock, bodyBlock));
                }
                else
                {
                    // Infinite loop
                    EmitInstruction(new IRBranch(bodyBlock));
                }
            }

            // Continue with end block
            _currentBlock = endBlock;
        }

        public void Visit(TryStatementNode node)
        {
            TrackSourceLine(node);
            // Create all blocks first (suffix keeps labels unique per Try — see ForEachLoopNode).
            var tryId = _tryCounter++;
            var tryBlock = _currentFunction.CreateBlock($"try{tryId}.body");
            var endBlock = _currentFunction.CreateBlock($"try{tryId}.end");

            // Create catch blocks and build IRCatchClause list
            var catchClauses = new List<IRCatchClause>();
            var catchBlockList = new List<(CatchClauseNode clause, BasicBlock block)>();
            int catchIdx = 0;
            foreach (var catchClause in node.CatchClauses)
            {
                var catchBlock = _currentFunction.CreateBlock($"try{tryId}.catch{catchIdx++}");
                var exceptionType = catchClause.ExceptionType != null
                    ? new TypeInfo(catchClause.ExceptionType.Name, TypeKind.Class)
                    : new TypeInfo("Exception", TypeKind.Class);
                var irClause = new IRCatchClause(exceptionType, catchClause.ExceptionVariable, catchBlock);

                // P2a-2 Task 4 (§11.1 ladder-trigger completion): the analyzer resolved this
                // clause's exception type as a .NET exception OUTSIDE the 12-name set — carry
                // the FQ name so the C++ ladder can emit its Matches(...) arm. Absent (null) for
                // the known names, user types, and resolver-less compilations.
                if (_semanticAnalyzer.NetResolvedExceptionTypes.TryGetValue(catchClause, out var netExceptionName))
                    irClause.NetExceptionFullName = netExceptionName;

                catchClauses.Add(irClause);
                catchBlockList.Add((catchClause, catchBlock));
            }

            // Create finally block if present
            BasicBlock finallyBlock = null;
            if (node.FinallyBlock != null)
            {
                finallyBlock = _currentFunction.CreateBlock($"try{tryId}.finally");
            }

            // Emit the try-catch instruction in the current block
            EmitInstruction(new IRTryCatch(tryBlock, catchClauses, finallyBlock, endBlock));

            // Generate try block body
            _currentBlock = tryBlock;
            node.TryBlock.Accept(this);
            if (!_currentBlock.IsTerminated())
            {
                EmitInstruction(new IRBranch(endBlock));
            }

            // Generate catch block bodies
            foreach (var (catchClause, catchBlock) in catchBlockList)
            {
                _currentBlock = catchBlock;

                // Declare the exception variable in scope if present
                var exceptionType = catchClause.ExceptionType != null
                    ? new TypeInfo(catchClause.ExceptionType.Name, TypeKind.Class)
                    : new TypeInfo("Exception", TypeKind.Class);
                if (!string.IsNullOrEmpty(catchClause.ExceptionVariable))
                {
                    // Create a local variable for the exception, and push it so it's accessible in
                    // the catch block — through the one push, which RESERVES the name (ADR-0018 D1).
                    // Not a LocalVariables entry: the catch clause declares it.
                    var exVar = new IRVariable(catchClause.ExceptionVariable, exceptionType);
                    PushVariableVersion(catchClause.ExceptionVariable, exVar);
                }

                catchClause.Body.Accept(this);

                // Pop the exception variable
                if (!string.IsNullOrEmpty(catchClause.ExceptionVariable))
                {
                    PopVariableVersion(catchClause.ExceptionVariable);
                }

                if (!_currentBlock.IsTerminated())
                {
                    EmitInstruction(new IRBranch(endBlock));
                }
            }

            // Generate finally block body if present
            if (finallyBlock != null)
            {
                _currentBlock = finallyBlock;
                node.FinallyBlock.Accept(this);
                if (!_currentBlock.IsTerminated())
                {
                    EmitInstruction(new IRBranch(endBlock));
                }
            }

            _currentBlock = endBlock;
        }

        public void Visit(CatchClauseNode node)
        {
            // Handled in TryStatementNode
        }

        public void Visit(ThrowStatementNode node)
        {
            TrackSourceLine(node);
            if (node.Exception != null)
            {
                node.Exception.Accept(this);
                EmitInstruction(new IRThrow(_expressionResult));
            }
            else
            {
                // Bare Throw inside a Catch block: rethrow
                EmitInstruction(new IRThrow(null));
            }
        }

        public void Visit(ReturnStatementNode node)
        {
            TrackSourceLine(node);
            if (node.Value != null)
            {
                node.Value.Accept(this);
                EmitInstruction(new IRReturn(CoerceToDeclaredReturnType(_expressionResult)));
            }
            else
            {
                EmitInstruction(new IRReturn());
            }
        }

        /// <summary>
        /// Narrows or widens a returned value to the function's DECLARED return type, when both
        /// are numeric and disagree.
        ///
        /// <para>⛔ VB's <c>/</c> is always floating-point division, so <c>Return v / 2</c> from a
        /// <c>Function … As Integer</c> hands back a Double where an Integer was promised. Nothing
        /// inserted the conversion, and what each backend then did with it was measured, not
        /// assumed:</para>
        /// <list type="bullet">
        /// <item>C# emitted <c>return (double)(v) / (double)(2);</c> from an <c>int</c> method —
        /// <b>CS0266, does not compile</b>. The BasicLang build still reported success, because it
        /// only writes the source; nothing invokes csc.</item>
        /// <item>MSIL emitted <c>ret</c> with a float64 on the stack from an int32 method and
        /// returned <b>0</b> — a silent wrong answer.</item>
        /// <item>C++ and JavaScript happened to be RIGHT, and neither because the compiler did
        /// anything: C++ narrows implicitly on return, and JavaScript has no types to disagree
        /// about. Do not read their passing as evidence this seam was ever correct.</item>
        /// </list>
        ///
        /// <para><see cref="IRCast"/> is the seam for exactly the reason
        /// <see cref="WidenDivisionOperand"/> gives: every backend, both interpreters,
        /// <c>IROperandWalker</c>, <c>IRPrettyPrinter</c> and <c>CppCapabilityChecker</c> already
        /// handle it, so one insertion here moves every consumer instead of repeating the coercion
        /// four times.</para>
        ///
        /// <para>⚠ The ROUNDING MODE is left to each backend's existing cast rendering, and
        /// measured rather than assumed: <c>Return v / 2</c> from an <c>As Integer</c> function
        /// now gives 3 for v=7 on ALL FOUR backends — C# renders the cast as <c>(int)</c>, C++ as
        /// a narrowing conversion, JS as <c>Math.trunc</c>, MSIL as <c>conv.i4</c>. Uniform
        /// truncation.</para>
        ///
        /// <para>⛔ That does NOT match VB.NET, and it does not even match this compiler's own
        /// <c>CInt</c> everywhere. VB narrows with banker's rounding, so <c>Return 7 / 2</c>
        /// should be 4. And C# is internally inconsistent: <c>CInt(3.5)</c> emits
        /// <c>Convert.ToInt32</c> and gives 4 while an implicit return gives 3, where C++, JS and
        /// MSIL give 3 for both. Reconciling the two is a decision about the whole narrowing
        /// surface — every <c>IRCast</c> rendering on four backends — and is deliberately NOT made
        /// here. What this fixes is that an implicit narrowing happens AT ALL; before it, the same
        /// program did not compile on C# and returned 0 on MSIL.</para>
        ///
        /// <para>Restricted to numeric primitives on both sides, so a <c>Task(Of Integer)</c>, an
        /// <c>IEnumerable(Of T)</c>, <c>Object</c>, a String or a class type is never touched —
        /// boxing and generic returns keep whatever handling they already had.</para>
        /// </summary>
        private IRValue CoerceToDeclaredReturnType(IRValue value) =>
            CoerceToDeclaredType(value, _currentFunction?.ReturnType);

        /// <summary>
        /// The shared numeric coercion: narrows or widens <paramref name="value"/> to
        /// <paramref name="declared"/> when both are numeric and disagree, and returns it
        /// unchanged otherwise.
        ///
        /// <para>⛔ Used at STORE sites as well as returns, and the store half is not a mirror of
        /// the return half — it was measured separately. <c>Dim d As Integer = 7 / 2</c>,
        /// <c>e = 7 / 2</c>, <c>a(0) = 7 / 2</c> and a module-level <c>G = 7 / 2</c> each failed
        /// differently: five CS0266s on C# (it does not build), <c>3.5</c> at every site on
        /// JavaScript, and on MSIL <c>dim=1074528256 asn=0 arr=0 glob=0</c> followed by a
        /// SEGFAULT — raw float64 bit patterns read as int32. C++ alone was right, by narrowing
        /// implicitly.</para>
        ///
        /// <para>⚠ At an assignment the declared type comes from the TARGET NODE, not from the
        /// target variable: <c>GetOrCreateVariable</c> is handed <c>value.Type</c>, and
        /// <see cref="TryRenameToVariable"/> then renames the Double temp to the target outright,
        /// so the local's declared Integer never enters the picture. Coercing first is what puts
        /// it back — and it also stops the rename, because an <c>IRCast</c> is not one of the
        /// node kinds that helper will rename.</para>
        /// </summary>
        private IRValue CoerceToDeclaredType(IRValue value, TypeInfo declared)
        {
            var actual = value?.Type;

            // #173: the Nothing literal is an Object-typed null constant (the analyzer types it
            // Object and then admits it into any type), so it is re-typed in place to the
            // type it is stored into — the same in-place re-typing a numeric literal gets below.
            // A null is a null to C#, JavaScript and MSIL; the type is for a backend that holds a
            // reference type as a VALUE with no null state, which cannot spell it untyped: C++'s
            // `std::string s = nullptr` is undefined behaviour, and `BasicLang::Array<T> a =
            // nullptr` does not compile (see CppCodeGenerator.EmitConstant).
            // #186: into a VALUE type it is that type's default instead (NothingAs).
            if (IsUntypedNothing(value)
                && declared != null && declared.Kind != TypeKind.Void && !IsObjectTyped(declared))
            {
                return NothingAs(declared);
            }

            // #184: Char → String, the one widening into a non-numeric type that needs a value
            // conversion. Before the numeric guard, which a String target falls out of.
            if (TypeInfo.IsCharToStringWidening(actual, declared))
            {
                return WidenCharToString(value, declared);
            }

            // ⚠ ONE guard, not two. An earlier version also tested a broad
            // `IsNumericPrimitive` (any integral or floating type) before this; it is redundant,
            // because every type this admits is one that would admit — and a mutation removing it
            // killed nothing. Narrow numeric targets (Byte/SByte/Short/unsigned) fall out here and
            // keep exactly what they did before this coercion existed: see TryConvertConstant for
            // why the optimizer cannot be handed their CLR types, and note that an IRCast is no
            // safer for them — it would change the emission of shapes that already work
            // (`Dim b As Byte = 65` is a plain literal today) to buy a case nothing measured as
            // broken. String, Object, class and generic targets fall out here too.
            if (!IsFoldableNumeric(declared) || !IsFoldableNumeric(actual)) return value;
            if (string.Equals(declared.Name, actual.Name, StringComparison.Ordinal)) return value;

            // ⛔ A LITERAL is re-typed in place rather than wrapped. Wrapping regressed
            // PropertySet_LowersToTheSynthesizedSetterSlot: `st.Position = 5` writes an Integer
            // literal to a Long property — a legal widening — and the cast turned the pinned
            // proxy call `…(st, 5)` into a call on a cast temp. Converting the constant is also
            // strictly better code: there is no run-time conversion to perform, and on MSIL it
            // makes `Dim w As Double = 7` emit `ldc.r8` instead of an int32 bit pattern that
            // needs a `conv.r8` to rescue it.
            if (value is IRConstant constant && TryConvertConstant(constant.Value, declared) is object converted)
            {
                return new IRConstant(converted, declared);
            }

            var castName = _currentFunction.GetNextTempName();
            var cast = new IRCast(castName, value, actual, declared,
                                  DetermineCastKind(actual, declared));
            EmitInstruction(cast);
            return cast;
        }

        /// <summary>
        /// #184: converts a Char <paramref name="value"/> to the one-character String VB widens it
        /// to (<see cref="TypeInfo.IsCharToStringWidening"/>); anything else is returned unchanged.
        ///
        /// <para>No backend has an implicit char → string conversion to lean on — C# has none
        /// (CS0029/CS1503), C++ cannot build a <c>std::string</c> from a <c>char</c>, and MSIL
        /// stores the int16 where a string reference belongs (InvalidProgramException) — so the
        /// conversion is made explicit here, once, for every store, return and argument that
        /// <see cref="CoerceToDeclaredType"/> serves.</para>
        ///
        /// <para>A literal is re-typed in place (<c>"q"c</c> → <c>"q"</c>), as a numeric literal
        /// is: there is nothing to convert at run time. Anything else becomes <c>CStr(value)</c> —
        /// the conversion an interpolated string's hole already uses, which every backend lowers
        /// for a Char (C# <c>Convert.ToString</c>, C++ the shared stringifier, MSIL box +
        /// <c>Object::ToString</c>; measured: <c>CStr(c)</c> prints the character on all three).
        /// JavaScript refuses a Char-typed value before this matters (BL7004), and its chars are
        /// one-character strings anyway.</para>
        /// </summary>
        private IRValue WidenCharToString(IRValue value, TypeInfo declared)
        {
            if (!TypeInfo.IsCharToStringWidening(value?.Type, declared)) return value;

            if (value is IRConstant { Value: char ch })
            {
                return new IRConstant(ch.ToString(), declared);
            }

            var conversion = new IRCall(_currentFunction.GetNextTempName(), "CStr", declared);
            conversion.Arguments.Add(value);
            EmitInstruction(conversion);
            return conversion;
        }

        /// <summary>The scalar <c>Object</c> type — what the analyzer types the Nothing literal as.</summary>
        private static bool IsObjectTyped(TypeInfo type) =>
            type != null && type.Kind != TypeKind.Array &&
            string.Equals(type.Name, "Object", StringComparison.OrdinalIgnoreCase);

        /// <summary>The <c>Nothing</c> literal as lowering produces it: an Object-typed null constant
        /// that no conversion site has typed yet.</summary>
        private static bool IsUntypedNothing(IRValue value) =>
            value is IRConstant { Value: null } && IsObjectTyped(value.Type);

        /// <summary>
        /// #186: <c>Nothing</c> converted to <paramref name="type"/>, VB's way. For a reference type
        /// it is a null constant typed <paramref name="type"/> (#173). For a value type
        /// (<see cref="TypeInfo.NothingIsDefaultValue"/>, the list the front end shares) it is that
        /// type's DEFAULT VALUE: <c>Dim n As Integer = Nothing</c> is 0, where the front end used to
        /// refuse it ("write 0") and vbc gives 0.
        ///
        /// <para>A primitive gets the zero LITERAL: false, ChrW(0), 0D, and for a number exactly
        /// the constant a written <c>0</c> lowers to (<see cref="CoerceToDeclaredType"/> re-types it
        /// to Long, Single or Double, and leaves it alone for the narrow types, as it does for a
        /// literal). Every backend already emits that literal at every site, the optimizer folds it,
        /// and a module-level or field initializer needs a constant anyway.</para>
        ///
        /// <para>Any other value type (a Structure, an Enum, a type parameter, a tuple, a P1 native
        /// struct) has no literal. It stays a null constant typed with it, and a null IRConstant of a
        /// value type MEANS that type's default. C# spells it <c>default(T)</c>, C++ <c>T{}</c>.
        /// JavaScript and MSIL emit it as before, i.e. as their own default for an uninitialized
        /// <c>Dim x As T</c>, which is a gap there for these types with or without Nothing:
        /// JavaScript refuses a Structure (BL7005), and its uninitialized enum or <c>T</c> is
        /// <c>null</c>; MSIL spells a Structure and an Enum as a class (#192) and has no generics.</para>
        /// </summary>
        private IRValue NothingAs(TypeInfo type)
        {
            if (!TypeInfo.NothingIsDefaultValue(type)) return new IRConstant(null, type);

            switch (type.Name)
            {
                case "Boolean": return new IRConstant(false, type);
                case "Char": return new IRConstant('\0', type);
                case "Decimal": return new IRConstant(0m, type);
            }

            return type.IsNumeric()
                ? CoerceToDeclaredType(new IRConstant(0, new TypeInfo("Integer", TypeKind.Primitive)), type)
                : new IRConstant(null, type);
        }

        /// <summary>
        /// #186: <paramref name="value"/> converted to the VALUE type <paramref name="type"/> when it
        /// is the untyped <c>Nothing</c> (<see cref="NothingAs"/>), and unchanged otherwise —
        /// against a reference type too, where these sites keep the untyped null every backend
        /// already writes. For the sites that do not go through
        /// <see cref="CoerceToDeclaredType"/>:
        /// <list type="bullet">
        /// <item>a comparison operand (<c>n = Nothing</c>, <c>Nothing &lt; d</c>), which compares
        /// with the default as VB converts the Nothing. Before, <c>n = Nothing</c> was False for
        /// n = 0 on C#, JavaScript and MSIL, and did not build on C++;</item>
        /// <item>a Case value (<see cref="CaseValueFor"/>);</item>
        /// <item>an Optional default (<see cref="BuildParameterDefault"/>);</item>
        /// <item>a ByRef argument (<see cref="CoerceToParameterType"/>), which VB passes as a
        /// temporary holding the default, as it passes <c>0</c>.</item>
        /// </list>
        /// </summary>
        private IRValue NothingAsValueType(IRValue value, TypeInfo type) =>
            IsUntypedNothing(value) && TypeInfo.NothingIsDefaultValue(type) ? NothingAs(type) : value;

        /// <summary>
        /// Coerces one ARGUMENT to the declared type of the parameter it fills.
        ///
        /// <para>⛔ Measured: <c>Take(7 / 2)</c> where the parameter is Integer was <b>CS1503</b>
        /// on C# (does not build), <c>MissingMethodException: Take(Double)</c> on MSIL — the call
        /// site spells its signature from the ARGUMENT's type — and <c>3.5</c> on JavaScript. Same
        /// four backends, same split as the return and store cases; C++ alone was right.</para>
        ///
        /// <para>⚠ <b>ByRef is skipped.</b> A coerced argument is a NEW value, so a
        /// <c>ByRef</c> parameter would write back into a temporary and the caller's variable
        /// would never change — trading a build error for a silently dropped mutation. An index
        /// past the parameter list (an omitted Optional) has no declared type to read at all.
        /// The one exception is a <c>Nothing</c> into a value type (#186), which has no variable
        /// to write back to: it becomes the default, exactly as a written <c>0</c> is passed.</para>
        ///
        /// <para>⛔ There is deliberately NO ParamArray clause, though one was written here first.
        /// <c>ParamArray</c> does not parse in either spelling — <c>ParamArray xs() As Integer</c>
        /// and <c>ParamArray xs As Integer()</c> are both syntax errors — so the clause could not
        /// be tested; and it would be redundant even if it could, because an array-typed parameter
        /// is already rejected by <see cref="IsFoldableNumeric"/>.</para>
        ///
        /// <para>The callee's parameters come from the symbol the analyzer ALREADY resolved for
        /// this call — the same list both loops read <c>IsByRef</c> from. No overload selection is
        /// re-done here; if the analyzer picked an overload, this coerces to that overload's
        /// parameter, which is also what makes the emitted C# re-select the same one.</para>
        /// </summary>
        private IRValue CoerceToParameterType(IRValue value, Symbol callee, int index)
        {
            // #173: invoking a Func/Action VALUE (`f(Nothing)`) has no parameter list on its
            // symbol — the types live in the delegate's generic arguments. Only the Nothing
            // literal is typed from them: a numeric argument to a delegate was never coerced, and
            // coercing it now would change what every such call already emits.
            if (callee != null
                && callee.Kind != SymbolKind.Function && callee.Kind != SymbolKind.Subroutine
                && SemanticAnalyzer.GetDelegateParameterTypes(callee.Type) is { } delegateParameters
                && index >= 0 && index < delegateParameters.Count)
            {
                if (value is IRConstant { Value: null })
                    return CoerceToDeclaredType(value, delegateParameters[index]);

                // #184: a Char into a delegate's String parameter (`f(c)`, f As Action(Of String))
                // is admitted by the analyzer like any argument, so it is converted like one. Only
                // this widening: a numeric argument stays as every such call already emits it.
                if (TypeInfo.IsCharToStringWidening(value?.Type, delegateParameters[index]))
                    return WidenCharToString(value, delegateParameters[index]);
            }

            var parameters = callee?.Parameters;
            if (parameters == null || index < 0 || index >= parameters.Count) return value;

            var parameter = parameters[index];
            if (parameter.IsByRef) return NothingAsValueType(value, parameter.Type);   // #186: S(Nothing) passes 0, as S(0) does

            return CoerceToDeclaredType(value, parameter.Type);
        }

        /// <summary>
        /// Lowers the WRITTEN arguments of a method call — <c>obj.M(args)</c> and
        /// <c>MyBase.M(args)</c> alike — against <paramref name="methodSymbol"/>, the member the
        /// analyzer bound to the call's member access: each argument fitted to its declared
        /// parameter type (<see cref="CoerceToParameterType"/>), its ByRef flag recorded, a
        /// ParamArray tail packed when <paramref name="packParamArray"/>, and every omitted trailing
        /// Optional filled with its default.
        ///
        /// <para>Which parameters the method takes ByRef: the symbol's Parameters carry IsByRef
        /// straight from the ParameterNode. Without it a call is IR that lies about its own
        /// effects exactly the way the static arm used to: the C# backend dropped the `ref` at the
        /// call site (CS1620) and the optimizer kept copy facts across a call that writes
        /// them.</para>
        ///
        /// <para>⛔ ONE path for both arms. The base-call arm used to add the bare argument values
        /// and nothing else, so <c>MyBase.M</c> lost all four facts an instance call carries
        /// (#142/#265/#213).</para>
        ///
        /// <para>Returns the property arguments to write back once the caller has emitted the call
        /// (#209, <see cref="CompletePropertyCopyOuts"/>); null when there are none.</para>
        /// </summary>
        private List<PropertyCopyOut> LowerMethodCallArguments(
            IList<ExpressionNode> written, Symbol methodSymbol,
            List<IRValue> arguments, List<bool> byRefFlags, bool packParamArray)
        {
            // #203: each argument's value is taken before a later one runs (reads[i] is arguments[i]).
            var reads = new List<OperandRead>();
            for (int i = 0; i < arguments.Count; i++) reads.Add(default);
            var firstWritten = arguments.Count;
            List<PropertyCopyOut> copyOuts = null;
            foreach (var arg in written)
            {
                var byRef = IsByRefParameter(methodSymbol, arguments.Count);
                var writable = false;
                var property = byRef && IsPropertyArgument(arg, out writable);
                if (property) PinArgumentsBeforePropertyRead(arguments, byRefFlags, firstWritten);   // #209

                arg.Accept(this);
                arguments.Add(CoerceToParameterType(_expressionResult, methodSymbol, arguments.Count));
                byRefFlags.Add(byRef);
                if (property)
                    arguments[arguments.Count - 1] = CopyOutPropertyArgument(arg, arguments[arguments.Count - 1],
                        writable, ref copyOuts);
                reads.Add(ReadOperand(arg, arguments[arguments.Count - 1], byRef));
            }
            ReadOperandsInOrder(arguments, reads);

            if (packParamArray)
                PackParamArrayArguments(arguments, byRefFlags, methodSymbol, written);
            AppendOmittedOptionalArguments(arguments, byRefFlags, methodSymbol);
            // packParamArray is false exactly for a .NET target, whose ref kinds are its own list.
            if (packParamArray) CopyInByRefArguments(arguments, byRefFlags, methodSymbol);
            return copyOuts;
        }

        /// <summary>
        /// Appends the declared defaults for any trailing <c>Optional</c> parameters the call did
        /// not supply.
        ///
        /// <para>⛔ Only the C# backend handled an omitted Optional, and only because it emits the
        /// default into the SIGNATURE (<c>int b = 5</c>) and lets csc fill it. Measured for
        /// <c>Sub One(a As Integer, Optional b As Integer = 5)</c> called as <c>One(1)</c>:
        /// JavaScript printed <c>one:1,undefined</c> (the function is <c>function One(a, b)</c>,
        /// no default), C++ did not compile ("no matching function for call to 'One'"), and MSIL
        /// could not bind — <c>MissingMethodException: One(Int32)</c>. Filling at the CALL is what
        /// moves all three at once; the emitted C# then passes the value explicitly, which is the
        /// same program.</para>
        ///
        /// <para>⚠ TRAILING only, which is all the language can express: BasicLang has no
        /// named-argument or skipped-argument syntax, so an omitted Optional is always at the end.
        /// The defaults are appended in declaration order and coerced like any other argument, so
        /// <c>Optional d As Double = 7</c> arrives as a Double rather than an int32 bit
        /// pattern.</para>
        ///
        /// <para>⚠ The early returns are FAIL-SAFE and none can be killed by a test today, which
        /// is why they are returns and not <c>continue</c>s. <c>DefaultValueExpression</c> is
        /// populated only from a <c>ParameterNode</c>, and the parser marks a parameter Optional
        /// whenever it parses a default — the sole exception, a <c>ParamArray</c> WITH a default,
        /// does not parse at all ("Expected 'As' but found LeftParen"). So a parameter that is not
        /// Optional never has one recorded, and both guards are reached only if the front end
        /// changes. Kept in that form deliberately: stopping makes this do NOTHING on a shape it
        /// has not been taught, where skipping ahead would silently misalign the argument
        /// list.</para>
        /// </summary>
        /// <summary>
        /// Packs the arguments a call passes to a trailing <c>ParamArray</c> into ONE array
        /// argument, so every backend receives the shape the callee declares.
        ///
        /// <para>⛔ Only C# worked, and only because C# has <c>params</c> of its own and csc packed
        /// the loose arguments. <c>Sum(1, 2, 3)</c> against <c>ParamArray v() As Integer</c> was
        /// "could not convert '1' from 'int' to 'std::vector&lt;int&gt;'" on C++, and printed
        /// <c>undefined</c> on JavaScript — the callee iterated its FIRST argument, the number 1.
        /// Packing here, where the analyzer's resolved callee is known, moves every backend at once;
        /// the emitted C# passes the array explicitly, which <c>params</c> accepts.</para>
        ///
        /// <para>An array passed alone in the ParamArray's slot IS the ParamArray (<c>Sum(arr)</c>)
        /// and is left as it is — the same rule the analyzer's argument check applies.</para>
        /// </summary>
        private void PackParamArrayArguments(
            List<IRValue> arguments, List<bool> byRefFlags, Symbol callee, IList<ExpressionNode> written)
        {
            var parameters = callee?.Parameters;
            if (parameters == null || parameters.Count == 0 || !parameters[^1].IsParamArray) return;

            var slot = parameters.Count - 1;
            if (arguments.Count < slot) return;   // too few for the fixed parameters: the analyzer reported it

            if (arguments.Count == parameters.Count && written != null && written.Count == parameters.Count
                && _semanticAnalyzer.GetNodeType(written[slot])?.Kind == TypeKind.Array)
                return;

            var elementType = parameters[slot].Type?.ElementType
                              ?? new TypeInfo("Object", TypeKind.Class);
            var packed = arguments.Skip(slot).ToList();

            var array = new IRArrayAlloc(_currentFunction.GetNextTempName(), elementType, packed.Count);
            var coerced = packed.Select(p => CoerceToDeclaredType(p, elementType)).ToList();
            // ⛔ In a When guard the stores never reach a block, so the node carries its elements
            // (InlineElements). Without it a ParamArray call in a guard — which packs only since
            // guards are analyzed — was `Total(t2)` with t2 declared nowhere (C# CS0103).
            if (_suppressEmit) array.InlineElements = coerced;
            EmitInstruction(array);
            for (var i = 0; i < coerced.Count; i++)
                EmitInstruction(new IRArrayStore(array,
                    new IRConstant(i, new TypeInfo("Integer", TypeKind.Primitive)),
                    coerced[i]));

            arguments.RemoveRange(slot, arguments.Count - slot);
            arguments.Add(array);
            if (byRefFlags != null)
            {
                if (byRefFlags.Count > slot) byRefFlags.RemoveRange(slot, byRefFlags.Count - slot);
                byRefFlags.Add(false);
            }
        }

        private void AppendOmittedOptionalArguments(
            List<IRValue> arguments, List<bool> byRefFlags, Symbol callee)
        {
            var parameters = callee?.Parameters;
            if (parameters == null) return;

            for (var i = arguments.Count; i < parameters.Count; i++)
            {
                var parameter = parameters[i];
                if (!parameter.IsOptional) return;
                if (!(parameter.DefaultValueExpression is ExpressionNode expression)) return;

                var value = BuildExpressionValue(expression);
                if (value == null) return;

                arguments.Add(CoerceToDeclaredType(value, parameter.Type));

                // ⚠ Always by VALUE. A filled default is a fresh temporary, so there is nothing
                // for a callee to write back into — and IRCall documents ByRefArguments as indexed
                // in lockstep with Arguments, so the entry has to exist either way. A construction
                // keeps the same lockstep since #144 (IRNewObject / IRBaseConstructorCall
                // .ByRefArguments). ⚠ A ByRef Optional of a CONSTRUCTOR does not stay by value:
                // CopyInByRefArguments then gives the default a copy-in carrier and sets its flag.
                byRefFlags?.Add(false);
            }
        }

        /// <summary>
        /// Narrows a module-scope constant to a NARROW numeric declared type — Byte, SByte,
        /// Short, UShort, UInteger — that <see cref="CoerceToDeclaredType"/> deliberately leaves
        /// alone.
        ///
        /// <para>⛔ Without it, `Dim v As Byte = 7.9` at module scope compiled clean and printed
        /// <b>154</b>. <c>CoerceToDeclaredType</c> declines these types on purpose: admitting them
        /// there would put an <c>IRCast</c> in front of LOCAL declarations that already work
        /// (`Dim b As Byte = 65` is a plain literal today), and its <c>TryConvertConstant</c>
        /// cannot return their CLR types at all — measured and still true,
        /// <c>IROptimizer.CompareLt</c> answers <b>false</b> for any pair outside
        /// int/long/float/double, so folding `lo &lt; hi` on two <c>sbyte</c>s silently drops the
        /// branch. So the narrowing happens HERE, on the module-scope path only, where the value
        /// must already be a constant and no local emission can change.</para>
        ///
        /// <para>⚠ The result keeps an <c>int</c> or <c>long</c> CLR value and carries the narrow
        /// type in its <c>TypeInfo</c>. That is what makes it safe: the folders stay inside the
        /// four types they handle, while the backends see the declared width.</para>
        ///
        /// <para>⚠ WRAPS rather than refusing out of range, because that is what the LOCAL path
        /// already does — measured: `Dim v As Byte = 300` prints <b>44</b>, `= -1` prints
        /// <b>255</b>, `Dim v As SByte = 200` prints <b>-56</b>. Real VB rejects those
        /// (BC30439); this compiler does not, and a module-scope declaration disagreeing with the
        /// identical local one would be a worse bug than either answer.</para>
        ///
        /// <para>⛔ ULong is NOT narrowed and is refused instead: its range does not fit the
        /// <c>long</c> the folders can carry, and there is no representation that is both correct
        /// and safe for them. A clean refusal beats the 4620580627691444634 it printed before.</para>
        /// </summary>
        private IRValue NarrowModuleScopeConstant(
            IRValue value, TypeInfo declared, string name, string what)
        {
            if (!(value is IRConstant constant) || declared?.Name == null) return value;
            if (string.Equals(declared.Name, value.Type?.Name, StringComparison.Ordinal)) return value;

            double asDouble;
            switch (constant.Value)
            {
                case int i: asDouble = i; break;
                case long l: asDouble = l; break;
                case short sh: asDouble = sh; break;
                case byte b: asDouble = b; break;
                case sbyte sb: asDouble = sb; break;
                case float f: asDouble = f; break;
                case double d: asDouble = d; break;
                default: return value;
            }

            var truncated = (long)Math.Round(asDouble, MidpointRounding.ToEven);
            object narrowed;
            switch (declared.Name)
            {
                case "Byte": narrowed = (int)unchecked((byte)truncated); break;
                case "SByte": narrowed = (int)unchecked((sbyte)truncated); break;
                case "Short": narrowed = (int)unchecked((short)truncated); break;
                case "UShort": narrowed = (int)unchecked((ushort)truncated); break;
                // ⚠ int WHEN IT FITS, long only when it must. UInteger's range needs a long in
                // general, but handing the JavaScript backend a Long literal makes it refuse the
                // whole program (BL7003: a JS number is exact only to 2^53) — measured, that
                // turned `Dim v As UInteger = 7.9` into a build failure on JS. The narrowest
                // folder-safe type that represents the value exactly keeps every backend able to
                // emit the ordinary cases.
                case "UInteger":
                    var unsigned = unchecked((uint)truncated);
                    narrowed = unsigned <= int.MaxValue ? (object)(int)unsigned : (long)unsigned;
                    break;
                case "ULong":
                    throw new Exception(
                        $"Line {_currentSourceLine}: the module-level {what} '{name}' is declared "
                        + "ULong, whose range cannot be represented in a compile-time constant "
                        + "here. Declare it Long, or assign it in Main (or another procedure).");
                default: return value;
            }

            return new IRConstant(narrowed, declared);
        }

        /// <summary>
        /// A numeric literal converted to <paramref name="declared"/> at COMPILE time, or null
        /// when it cannot be.
        ///
        /// <para>⚠ Narrowing ROUNDS HALF-TO-EVEN, which is what VB does. This note used to say it
        /// TRUNCATES "to match what the run-time cast does on all four backends" — that reasoning
        /// was right and its premise has changed: the run-time cast now rounds on all four too, so
        /// truncating here would recreate exactly the split it was avoiding. The constant-folded
        /// and non-folded paths of one expression must agree, and they now agree on 8 for
        /// <c>Dim d As Integer = 7.9</c>.</para>
        /// </summary>
        private static object TryConvertConstant(object value, TypeInfo declared)
        {
            if (value == null) return null;

            double asDouble;
            switch (value)
            {
                case int i: asDouble = i; break;
                case long l: asDouble = l; break;
                case short sh: asDouble = sh; break;
                case byte b: asDouble = b; break;
                case sbyte sb: asDouble = sb; break;
                case float f: asDouble = f; break;
                case double d: asDouble = d; break;
                default: return null;
            }

            // ⛔ ONLY these four CLR types. `IROptimizer`'s folders — FoldAdd, CompareLt,
            // CompareGt and friends — are written against int/long/float/double and nothing else,
            // and its own comment says CompareLt/CompareGt "blindly report FALSE for type pairs
            // outside int/long/float/double". Handing them an `sbyte` is therefore not a missing
            // optimization, it is a MISCOMPILE: measured, retyping `Dim lo As SByte = -3` folded
            // `lo < hi` to `if (false)` and silently dropped the branch body.
            //
            // A Byte/SByte/Short/unsigned target keeps whatever it did before this coercion
            // existed — nothing. That leaves `Dim b As Byte = 7.9` unnarrowed, which is a real
            // gap; closing it means teaching the optimizer's folders every numeric CLR type,
            // which is its own change with its own blast radius.
            var truncated = Math.Round(asDouble, MidpointRounding.ToEven);
            switch (declared.Name)
            {
                case "Double": return asDouble;
                case "Single": return (float)asDouble;
                case "Long": return (long)truncated;
                case "Integer": return (int)truncated;
                default: return null;
            }
        }

        /// <summary>
        /// A numeric type whose CLR representation <c>IROptimizer</c>'s constant folders handle.
        /// Everything narrower is left uncoerced rather than miscompiled — see
        /// <see cref="TryConvertConstant"/>.
        /// </summary>
        private static bool IsFoldableNumeric(TypeInfo type) => type?.Name switch
        {
            "Integer" or "Long" or "Single" or "Double" => true,
            _ => false,
        };

        public void Visit(ExitStatementNode node)
        {
            TrackSourceLine(node);
            switch (node.Kind)
            {
                case ExitKind.For:
                case ExitKind.Do:
                case ExitKind.While:
                    // Jump to the break target of the nearest loop of the kind the statement names
                    var loopContext = LoopNamed(node.Kind.ToString(), "Exit", out var leavesInner);
                    // ⛔ IsLoopExit is the whole point. This branch and the one that ends an
                    // ordinary iteration both target BreakTarget and are otherwise identical, so
                    // this is the ONLY place the distinction still exists. Dropping it forced
                    // every backend to guess it back from block position — and the C++ backend
                    // guessed `continue;`, turning Exit For into Continue For (task_4cc381f1).
                    EmitInstruction(new IRBranch(loopContext.BreakTarget) { IsLoopExit = true, LeavesInnerLoop = leavesInner });
                    break;

                case ExitKind.Sub:
                case ExitKind.Function:
                case ExitKind.Property:
                    // Exit Sub/Function/Property is like Return — of the implicit return variable
                    // in a Function or a property Get (#219 / #249), with no value elsewhere.
                    EmitInstruction(ProcedureEndReturn());
                    break;
            }
        }

        public void Visit(ContinueStatementNode node)
        {
            TrackSourceLine(node);
            var loopContext = LoopNamed(node.Kind.ToString(), "Continue", out var leavesInner);
            // Not a loop exit: the CFG is an ordinary iteration end's. The flag is for the
            // structured backends, which otherwise cannot tell the two apart.
            EmitInstruction(new IRBranch(loopContext.ContinueTarget) { IsLoopContinue = true, LeavesInnerLoop = leavesInner });
        }

        /// <summary>
        /// The nearest enclosing loop an <c>Exit</c> or <c>Continue</c> names: <c>Exit Do</c> inside
        /// a For inside a Do leaves both. <paramref name="leavesInner"/> says whether a loop of
        /// another kind lies in between. The analyzer has already refused a statement with no such loop.
        /// </summary>
        private LoopContext LoopNamed(string keyword, string statement, out bool leavesInner)
        {
            leavesInner = false;
            foreach (var loop in _loopStack)   // innermost first
            {
                if (!ReferenceEquals(loop.Function, _currentFunction)) break;   // a lambda's creator's loops
                if (loop.Keyword == keyword) return loop;
                leavesInner = true;
            }
            throw new Exception($"{statement} {keyword} outside of a {keyword} loop");
        }



        public void Visit(AssignmentStatementNode node)
        {
            TrackSourceLine(node);
            // Evaluate right-hand side
            node.Value.Accept(this);
            var value = _expressionResult;

            // Handle compound assignments
            if (node.Operator != "=")
            {
                // Load current value
                node.Target.Accept(this);
                var currentValue = _expressionResult;

                // Determine operation
                BinaryOpKind op = node.Operator switch
                {
                    "+=" => BinaryOpKind.Add,
                    "-=" => BinaryOpKind.Sub,
                    "*=" => BinaryOpKind.Mul,
                    "/=" => BinaryOpKind.Div,
                    "\\=" => BinaryOpKind.IntDiv,        // Integer division assignment
                    "%=" or "Mod=" => BinaryOpKind.Mod,  // Modulo assignment
                    "&=" => BinaryOpKind.Concat,         // String concatenation assignment
                    // NON-short-circuit, which is right for a compound assignment: `a And= b`
                    // must evaluate b. (The old "Bitwise" comments were stale — SemanticAnalyzer
                    // rejects integral operands for And/Or, so these are Boolean-only here.)
                    "And=" => BinaryOpKind.And,
                    "Or=" => BinaryOpKind.Or,
                    "Xor=" => BinaryOpKind.Xor,          // Bitwise XOR assignment
                    "<<=" => BinaryOpKind.Shl,           // Left shift assignment
                    ">>=" => BinaryOpKind.Shr,           // Right shift assignment
                    _ => throw new Exception($"Unknown assignment operator: {node.Operator}")
                };

                // ⛔ `/=` is FLOATING division, exactly as binary `/` is, and typing the result
                // from the target (`currentValue.Type`) made it Integer — so the coercion below
                // saw no mismatch and did nothing, while the optimizer later constant-folded
                // `n /= 4` on an Integer 10 to the Double 2.5. Measured: C# emitted `n = 2.5;`
                // (CS0266) and JavaScript printed 2.5 from a variable declared As Integer.
                // Widening the OPERANDS is the same fix, and the same reasoning, as
                // WidenDivisionOperand in Visit(BinaryExpressionNode) — a Double-typed result
                // over two Integer operands still divides as integers on the C-family backends.
                // `\=` (IntDiv) is excluded from that widening here as it is there.
                var resultType = currentValue.Type;
                if (op == BinaryOpKind.Div)
                {
                    resultType = new TypeInfo("Double", TypeKind.Primitive);
                    currentValue = WidenDivisionOperand(currentValue, resultType);
                    value = WidenDivisionOperand(value, resultType);
                }
                else if (op == BinaryOpKind.IntDiv)
                {
                    // ADR-0005 D1, the same conversion as binary `\` — so that NO IntDiv leaves
                    // IRBuilder with a floating operand, whichever site built it. A converted
                    // divide is Long, as the analyzer types `a \ b`; the store coercion below
                    // then narrows or widens it to the target.
                    var convertedLeft = ConvertIntegerDivisionOperand(currentValue);
                    var convertedRight = ConvertIntegerDivisionOperand(value);
                    if (!ReferenceEquals(convertedLeft, currentValue) || !ReferenceEquals(convertedRight, value))
                        resultType = new TypeInfo("Long", TypeKind.Primitive);
                    currentValue = convertedLeft;
                    value = convertedRight;
                }

                var tempName = _currentFunction.GetNextTempName();
                var result = new IRBinaryOp(tempName, op, currentValue, value, resultType);
                EmitInstruction(result);
                value = result;
            }

            // ⛔ AFTER the compound fold, so `n /= 2` on an Integer is narrowed too, and BEFORE
            // every target arm, so the identifier, field, array-element and indexer stores all
            // get it from one place. The target NODE's type is the declared one for all four.
            value = CoerceToDeclaredType(value, _semanticAnalyzer.GetNodeType(node.Target));

            // Store to target
            EmitStoreToTarget(node.Target, value);
        }

        /// <summary>
        /// The store half of an assignment: writes <paramref name="value"/> (already coerced to the
        /// target's declared type) into <paramref name="target"/> — an identifier, a member, an array
        /// element or an indexer. Shared by <see cref="Visit(AssignmentStatementNode)"/> and the
        /// <c>++</c>/<c>--</c> lowering (<see cref="BuildIncrementDecrement"/>), so the two cannot
        /// disagree about where a target lives.
        /// </summary>
        private void EmitStoreToTarget(ExpressionNode target, IRValue value)
        {
            if (target is IdentifierExpressionNode idExpr && idExpr.IsForeignQualified)
            {
                // A `::`-qualified foreign GLOBAL is an opaque target: no local is created for
                // it, it is typed Foreign so every backend renders the name verbatim, and the
                // value always flows through an IRAssignment. Reachable since the analyzer
                // admits a Foreign target (plan 2 Task 7); found by review — it used to become
                // an Integer-typed local named "::counter", which the C++ backend sanitised to
                // `counter = 5;` and so wrote a same-named LOCAL instead of the global.
                var foreignTarget = new IRVariable(idExpr.Name, new TypeInfo(idExpr.Name, TypeKind.Foreign));
                EmitInstruction(new IRAssignment(foreignTarget, value));
            }
            else if (target is IdentifierExpressionNode accessorTarget
                     && AccessorMemberOf(accessorTarget) is { } accessor)
            {
                // ⭐ ADR-0007: a bare accessor-backed property WRITE runs its Set accessor — the
                // IRFieldStore `Me.P = v` / `Box.P = v` produces (the member arm below), never an
                // IRAssignment, and never a rename of the value to `P` either (a renamed value is
                // a variable write to every consumer). See AccessorMemberOf.
                EmitInstruction(new IRFieldStore(AccessorMemberReceiver(accessor), accessor.MemberName, value));
            }
            else if (target is IdentifierExpressionNode idExpr2)
            {
                // Check if this identifier is an imported symbol from another module
                var symbol = _semanticAnalyzer.GetNodeSymbol(idExpr2);

                IRVariable targetVar;
                if (ModuleMemberSymbolOf(idExpr2) is Symbol moduleMember)
                {
                    // A Module's variable, its own or another's — the same global the read binds.
                    targetVar = ModuleMemberGlobal(idExpr2, moduleMember, value.Type);
                }
                else if (symbol != null && symbol.IsImported && !string.IsNullOrEmpty(symbol.SourceModule))
                {
                    // This is an imported variable from another module — by its DECLARED spelling (#124).
                    targetVar = ImportedGlobal(DeclaredSpelling(idExpr2), symbol.SourceModule, value.Type);
                }
                else
                {
                    targetVar = ReferencedVariable(idExpr2, value.Type);
                }

                // Optimization: rename a fresh result to the target instead of a separate
                // assignment — with the same guards as the declaration path.
                if (!TryRenameToVariable(value, targetVar))
                {
                    // For constants, variables, or other values, emit an assignment
                    EmitInstruction(new IRAssignment(targetVar, value));
                }
            }
            else if (target is MemberAccessExpressionNode moduleMemberExpr
                     && ModuleMemberSymbolOf(moduleMemberExpr) is Symbol moduleMemberTarget)
            {
                // `Helpers.Value = 13`: a write to a Module's variable is an assignment to that
                // global — the SAME one the read binds, so the two cannot disagree about where it
                // lives. Never an IRFieldStore on a phantom receiver ("cannot use arrow operator
                // on a type" was the C++ reading of that).
                var targetVar = ModuleMemberGlobal(moduleMemberExpr, moduleMemberTarget, value.Type);
                if (!TryRenameToVariable(value, targetVar))
                {
                    EmitInstruction(new IRAssignment(targetVar, value));
                }
            }
            else if (target is MemberAccessExpressionNode memberExpr)
            {
                // Handle member assignment (both properties and fields use field store syntax in C#)
                memberExpr.Object.Accept(this);
                var obj = _expressionResult;

                var fieldStore = new IRFieldStore(obj, DeclaredMemberSpelling(memberExpr), value)
                {
                    ThroughBase = IsBasePropertyAccess(memberExpr)
                };

                // P2a-2 Task 7a: a .NET PROPERTY/FIELD write carries the SYNTHESIZED set_X
                // accessor-method descriptor (NetAccessorSynthesis — the single synthesis
                // point; the surface collector and the C++ lowering both mangle exactly this
                // stamp, which is what keeps §12.4's slots ≡ exports). The analyzer records
                // property/field annotations as EXACT (no overload axis), so a non-exact
                // record here can only be a foreign shape — left unstamped.
                // HasSynthesizableSetter keeps INDEXERS away from the synthesis point (which
                // refuses them): §8.5's get_Item/set_Item pair is Task 9's. ONE copy of that
                // predicate — the analyzer's refusal and §11.3's attribution ask the same
                // question, and the three disagreeing is a shim that fails to compile.
                if (_semanticAnalyzer.NetMemberAnnotations.TryGetValue(memberExpr, out var netWrite)
                    && netWrite.Exact
                    && BasicLang.Net.NetAccessorSynthesis.HasSynthesizableSetter(netWrite.Member))
                {
                    fieldStore.ResolvedNetTarget =
                        BasicLang.Net.NetAccessorSynthesis.SetterFor(netWrite.Member);
                    fieldStore.ResolvedNetTargetIsExact = true;
                    var receiverTypeName = _semanticAnalyzer.GetNodeType(memberExpr.Object)?.Name;
                    fieldStore.NetCategory = !string.IsNullOrEmpty(receiverTypeName)
                        ? BoundaryTypeRegistry.Categorize(receiverTypeName)
                        : BoundaryTypeCategory.Unknown;
                }

                EmitInstruction(fieldStore);
            }
            else if (target is ArrayAccessExpressionNode arrayExpr)
            {
                // Bracket-indexed write: `x[i] = v`. If the receiver is an indexable generic
                // collection (List/Dictionary), lower to IRIndexerStore so backends can honor
                // per-collection write semantics (e.g. Dictionary insert-or-update). Otherwise
                // it's a raw array store via element pointer.
                var arrayType = _semanticAnalyzer.GetNodeType(arrayExpr.Array);
                // §8.5 FIRST: a handle-represented .NET array/collection is neither a native
                // shared_ptr collection nor a std::vector — it has no storage to index. Tested
                // ahead of both branches for the same reason MapType tests the marker first.
                if (TryEmitNetIndexerStore(arrayType, arrayExpr.Array, arrayExpr.Indices, value))
                {
                    // stamped IRIndexerStore emitted
                }
                else if (arrayType != null && IsIndexableGenericType(arrayType))
                {
                    arrayExpr.Array.Accept(this);
                    var collection = _expressionResult;
                    var indexerStore = new IRIndexerStore(collection, value);
                    foreach (var index in arrayExpr.Indices)
                    {
                        index.Accept(this);
                        indexerStore.Indices.Add(_expressionResult);
                    }
                    EmitInstruction(indexerStore);
                }
                else
                {
                    // Handle array element assignment
                    arrayExpr.Array.Accept(this);
                    var array = _expressionResult;

                    // Get element pointer
                    var gepTemp = _currentFunction.GetNextTempName();
                    var gep = new IRGetElementPtr(gepTemp, array, value.Type);
                    foreach (var index in arrayExpr.Indices)
                    {
                        index.Accept(this);
                        gep.Indices.Add(_expressionResult);
                    }
                    EmitInstruction(gep);

                    // Store to pointer
                    EmitInstruction(new IRStore(value, gep));
                }
            }
            else if (target is CallExpressionNode itemCallTarget
                     && itemCallTarget.Callee is MemberAccessExpressionNode itemTarget
                     && itemCallTarget.Arguments.Count > 0
                     && string.Equals(itemTarget.MemberName, "Item", StringComparison.OrdinalIgnoreCase)
                     && IsIndexableGenericType(_semanticAnalyzer.GetNodeType(itemTarget.Object)))
            {
                // Explicit VB indexer WRITE `l.Item(i) = v` on a collection: lower to the same
                // IRIndexerStore as `l(i) = v` (List -> (*l)[i] = v; Dictionary -> l->Set(k, v)).
                // Otherwise it degraded to a field access + array store on a nonexistent member.
                itemTarget.Object.Accept(this);
                var collection = _expressionResult;
                var indexerStore = new IRIndexerStore(collection, value);
                foreach (var index in itemCallTarget.Arguments)
                {
                    index.Accept(this);
                    indexerStore.Indices.Add(_expressionResult);
                }
                EmitInstruction(indexerStore);
            }
            else if (target is CallExpressionNode callTarget && callTarget.Arguments.Count > 0)
            {
                // VB-style paren-indexed write: `coll(i) = v` / `dict(k) = v`. Because VB uses
                // PARENS for indexing, the parser produces a CallExpressionNode on the LHS.
                // When the callee is an indexable generic collection, lower to IRIndexerStore.
                // (Without this, such assignments were silently DROPPED — see Spike 1b.)
                var calleeType = _semanticAnalyzer.GetNodeType(callTarget.Callee);
                if (TryEmitNetIndexerStore(calleeType, callTarget.Callee, callTarget.Arguments, value))
                {
                    // §8.5 stamped IRIndexerStore emitted — see the ArrayAccess branch above.
                }
                else if (calleeType != null && IsIndexableGenericType(calleeType))
                {
                    callTarget.Callee.Accept(this);
                    var collection = _expressionResult;
                    var indexerStore = new IRIndexerStore(collection, value);
                    foreach (var index in callTarget.Arguments)
                    {
                        index.Accept(this);
                        indexerStore.Indices.Add(_expressionResult);
                    }
                    EmitInstruction(indexerStore);
                }
                else
                {
                    // Not a known indexable target: fall back to array-style store so behavior
                    // is at least defined (raw array element pointer + store).
                    callTarget.Callee.Accept(this);
                    var array = _expressionResult;
                    var gepTemp = _currentFunction.GetNextTempName();
                    var gep = new IRGetElementPtr(gepTemp, array, value.Type);
                    foreach (var index in callTarget.Arguments)
                    {
                        index.Accept(this);
                        gep.Indices.Add(_expressionResult);
                    }
                    EmitInstruction(gep);
                    EmitInstruction(new IRStore(value, gep));
                }
            }
        }

        public void Visit(ExpressionStatementNode node)
        {
            TrackSourceLine(node);
            // #141: `x++` on a line of its own discards its value, so it needs no carrier.
            if (node.Expression is UnaryExpressionNode { Operator: "++" or "--" } step && CanLowerIncrement(step))
            {
                BuildIncrementDecrement(step, resultUsed: false);
                return;
            }
            node.Expression.Accept(this);
        }

        // ====================================================================
        // Expressions
        // ====================================================================

        private IRValue _expressionResult;

        /// <summary>
        /// A parameter's <c>Optional</c> default, as the signature spells it. #184: a Char literal
        /// default of a String parameter (<c>Optional s As String = "d"c</c>) is re-typed to the
        /// String literal, as <see cref="WidenCharToString"/> re-types one at a store — C# writes
        /// the default into the signature, and <c>string s = 'd'</c> is CS1750. Only a constant: a
        /// default is never computed at the declaration, so there is no block to convert in.
        /// </summary>
        private IRValue BuildParameterDefault(ParameterNode param)
        {
            var value = BuildExpressionValue(param.DefaultValue);
            var paramType = _semanticAnalyzer.GetNodeType(param);
            if (value is IRConstant { Value: char ch } && TypeInfo.IsCharToStringWidening(value.Type, paramType))
                return new IRConstant(ch.ToString(), paramType);

            // #186: `Optional n As Integer = Nothing` defaults to 0, as VB gives. Only a value type:
            // a reference-type default keeps the untyped null every backend already writes.
            return NothingAsValueType(value, paramType);
        }

        /// <summary>
        /// Build an expression and return the result. Used for default parameter values.
        /// </summary>
        private IRValue BuildExpressionValue(ExpressionNode expr)
        {
            if (expr == null) return null;

            // Handle literal expressions directly
            if (expr is LiteralExpressionNode literal)
            {
                var type = _semanticAnalyzer.GetNodeType(literal);
                return new IRConstant(literal.Value, type);
            }

            // For other expressions, visit and capture the result
            var savedResult = _expressionResult;
            expr.Accept(this);
            var result = _expressionResult;
            _expressionResult = savedResult;
            return result;
        }

        /// <summary>
        /// Lowers <c>AndAlso</c>/<c>OrElse</c> to real CONTROL FLOW, so the right operand runs
        /// only when the left did not already decide the answer.
        ///
        /// <para>⛔ <b>Why it cannot be a binary operation.</b> The generic path evaluates BOTH
        /// operands into temps and then combines them, destroying short-circuiting before any
        /// backend sees it: <c>t1 = L(); t2 = R(); t3 = t1 &amp;&amp; t2;</c> — the <c>&amp;&amp;</c>
        /// is decorative, both already ran. MEASURED on C++ and JavaScript (chip task_c8db4a58).
        /// The C# backend LOOKED correct only because it renders operand trees inline, so C#'s
        /// own <c>&amp;&amp;</c> short-circuited an already-broken IR.</para>
        ///
        /// <para>⛔⛔ <b>THE BLOCK NAMES ARE LOAD-BEARING — this is not cosmetic.</b> The C#
        /// backend reconstructs structure by MATCHING NAMES, not graph shape:
        /// <c>IsIfThenElse</c> requires the true target to contain <c>.then</c> and the false
        /// target <c>.else</c>, then looks up <c>{prefix}.end</c>; <c>IsIfThen</c> requires
        /// <c>.then</c>/<c>.end</c> with matching prefixes. Anything else falls to a lossy
        /// fallback that emits both arms and NEVER emits the merge — and
        /// <c>HandleUnconditionalBranch</c> separately skips any branch whose target ends in
        /// <c>.end</c>, on the assumption the If construct emitted it. An earlier attempt named
        /// these blocks <c>.rhs</c>/<c>.skip</c> and the whole continuation vanished: the
        /// program printed its first operand and stopped.</para>
        ///
        /// <para>So both forms are emitted as the EXACT shape <see cref="Visit(IfStatementNode)"/>
        /// produces — <c>AndAlso</c> as a bare If (<c>then</c> = evaluate right), <c>OrElse</c>
        /// as an If/Else with an EMPTY then arm (<c>else</c> = evaluate right). Two constructs
        /// both backends already handle thousands of times over, rather than a novel CFG each
        /// would have to learn.</para>
        ///
        /// <para>⛔ <c>And</c>/<c>Or</c> must NOT come through here — they are the
        /// non-short-circuit operators and both operands must run. Lowering all four would be
        /// the mirror miscompile, silently dropping a side effect.</para>
        /// </summary>
        private void BuildShortCircuit(BinaryExpressionNode node, BinaryOpKind kind)
        {
            var resultType = _semanticAnalyzer.GetNodeType(node)
                             ?? new TypeInfo("Boolean", TypeKind.Primitive);

            // Same counter as a real If, so a prefix can never collide with one.
            var id = _ifCounter++;
            var thenBlock = _currentFunction.CreateBlock($"if{id}.then");
            var elseBlock = kind == BinaryOpKind.OrElse
                ? _currentFunction.CreateBlock($"if{id}.else")
                : null;
            var mergeBlock = _currentFunction.CreateBlock($"if{id}.end");

            // The carrier. ⛔ REGISTERED with the function exactly as a Dim is —
            // GetOrCreateVariable only tracks versions, while LocalVariables is what the
            // backends read to DECLARE a local. Without it the C++ backend emitted
            // `__sc0 = …` for a name it had never declared.
            var result = CreateVariable($"__sc{id}", resultType, _nextVersion++);
            PushVariableVersion(result.Name, result);
            _currentFunction.LocalVariables.Add(result);

            node.Left.Accept(this);
            EmitInstruction(new IRAssignment(result, _expressionResult));
            EmitInstruction(new IRConditionalBranch(result, thenBlock, elseBlock ?? mergeBlock));

            // AndAlso keeps going while the left is TRUE, so the right operand IS the then arm.
            // OrElse keeps going while it is FALSE, so the then arm is empty and the right
            // operand is the else arm — the left value already stands as the result.
            _currentBlock = thenBlock;
            if (kind == BinaryOpKind.AndAlso)
            {
                node.Right.Accept(this);
                EmitInstruction(new IRAssignment(result, _expressionResult));
            }
            if (!_currentBlock.IsTerminated())
                EmitInstruction(new IRBranch(mergeBlock));

            if (elseBlock != null)
            {
                _currentBlock = elseBlock;
                node.Right.Accept(this);
                EmitInstruction(new IRAssignment(result, _expressionResult));
                if (!_currentBlock.IsTerminated())
                    EmitInstruction(new IRBranch(mergeBlock));
            }

            _currentBlock = mergeBlock;
            _expressionResult = result;
        }

        /// <summary>
        /// #123 — VB's <c>If(condition, whenTrue, whenFalse)</c>, lowered as CONTROL FLOW so only
        /// the chosen operand is evaluated (<c>If(n &lt;= 1, 1, n * Fact(n - 1))</c> must not
        /// recurse forever, <c>If(d = 0, 0, 10 \ d)</c> must not divide by zero).
        ///
        /// <para>⛔ The shape is exactly <see cref="Visit(IfStatementNode)"/>'s If/Else — condition
        /// first, then <c>if{id}.then</c> / <c>if{id}.else</c> / <c>if{id}.end</c> — with the
        /// <see cref="BuildShortCircuit"/> carrier <c>__sc{id}</c> written in each arm, for the same
        /// reason that method gives: the C# backend recognises structure by those NAMES, and every
        /// backend already lowers this construct. No IR node, no backend change.</para>
        ///
        /// <para>⚠ Each arm is coerced to the result type (the analyzer's dominant type), as a
        /// store is: <c>If(c, 1, 2.5)</c> is Double, so the Integer arm widens in its own arm.</para>
        ///
        /// <para>⚠ Two places cannot hold control flow and refuse it rather than miscompile: a
        /// <c>When</c> guard (built with emission suppressed — its existing block check in
        /// <see cref="ConvertPatternToIR"/> reports it), and an initializer that must fold to a
        /// constant (<see cref="TryFoldInitializerToConstant"/> reads
        /// <see cref="_conditionalLowerings"/> and declines, so the caller's "cannot be computed at
        /// compile time" diagnostic fires).</para>
        /// </summary>
        public void Visit(ConditionalExpressionNode node)
        {
            _conditionalLowerings++;

            var resultType = _semanticAnalyzer.GetNodeType(node)
                             ?? new TypeInfo("Object", TypeKind.Class);

            node.Condition.Accept(this);
            var condition = _expressionResult;

            var id = _ifCounter++;
            var thenBlock = _currentFunction.CreateBlock($"if{id}.then");
            var elseBlock = _currentFunction.CreateBlock($"if{id}.else");
            var mergeBlock = _currentFunction.CreateBlock($"if{id}.end");

            // The carrier, registered with the function exactly as BuildShortCircuit's is.
            var result = CreateVariable($"__sc{id}", resultType, _nextVersion++);
            PushVariableVersion(result.Name, result);
            _currentFunction.LocalVariables.Add(result);

            EmitInstruction(new IRConditionalBranch(condition, thenBlock, elseBlock));

            _currentBlock = thenBlock;
            node.WhenTrue.Accept(this);
            EmitInstruction(new IRAssignment(result, CoerceToDeclaredType(_expressionResult, resultType)));
            if (!_currentBlock.IsTerminated())
                EmitInstruction(new IRBranch(mergeBlock));

            _currentBlock = elseBlock;
            node.WhenFalse.Accept(this);
            EmitInstruction(new IRAssignment(result, CoerceToDeclaredType(_expressionResult, resultType)));
            if (!_currentBlock.IsTerminated())
                EmitInstruction(new IRBranch(mergeBlock));

            _currentBlock = mergeBlock;
            _expressionResult = result;
        }

        /// <summary>How many <see cref="Visit(ConditionalExpressionNode)"/> lowerings have run —
        /// read across a fold by <see cref="TryFoldInitializerToConstant"/>.</summary>
        private int _conditionalLowerings;

        // ====================================================================
        // #203 — operands are READ left to right
        // ====================================================================

        /// <summary>
        /// What a LATER operand of the same expression can do to the storage an earlier operand
        /// read (<see cref="OperandRead"/>): a member or a module global — or a <c>ByRef</c>
        /// parameter, which aliases one — is written by any call (<see cref="Reachable"/>, the
        /// call-visibility rule's "storage a callee can reach"); a by-value local or parameter
        /// only by a write that NAMES it, a <c>ByRef</c> argument (<see cref="Frame"/>).
        /// </summary>
        private enum OperandStorage { None, Frame, Reachable }

        /// <summary>
        /// ⭐ #203: an operand that READ storage — a bare variable, which every backend but C#
        /// renders by name at the instruction that CONSUMES it — recorded right after it was built,
        /// where its value has to be taken if a later operand turns out to write that storage.
        /// The default value records nothing.
        /// </summary>
        private readonly struct OperandRead
        {
            public OperandRead(IRVariable variable, OperandStorage storage, IRFunction function,
                BasicBlock block, int index, int blockCount, int sourceLine)
            {
                Variable = variable;
                Storage = storage;
                Function = function;
                Block = block;
                Index = index;
                BlockCount = blockCount;
                SourceLine = sourceLine;
            }

            /// <summary>The storage read, or null when there is nothing to protect.</summary>
            public IRVariable Variable { get; }
            public OperandStorage Storage { get; }
            public IRFunction Function { get; }
            /// <summary>The block and position the read happened at: everything emitted from here
            /// on — here, and in every block created after <see cref="BlockCount"/> — is LATER.</summary>
            public BasicBlock Block { get; }
            public int Index { get; }
            public int BlockCount { get; }
            public int SourceLine { get; }

            /// <summary>The same read, re-anchored at <paramref name="index"/> in its block — for a
            /// read recorded before other copies were inserted ahead of it (#209).</summary>
            public OperandRead At(int index) =>
                new(Variable, Storage, Function, Block, index, BlockCount, SourceLine);
        }

        /// <summary>Numbers the <c>__snap{n}</c> carriers of <see cref="ValueBeforeLaterOperands"/>.</summary>
        private int _operandSnapshotCounter;

        /// <summary>
        /// The member reads (<see cref="IRFieldAccess"/>) the analyzer resolved to a FIELD, so the
        /// read runs no code and cannot write what an earlier operand read. Asked by <see cref="LaterInstructionWrites"/>
        /// only: the kill vocabulary must keep treating every member read as a possible Property
        /// Get (the node does not say which it is), and this builder-side record changes nothing it
        /// sees.
        /// </summary>
        private readonly HashSet<IRInstruction> _storageMemberReads = new(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// ⭐ #203 — records <paramref name="value"/>, the operand just built from
        /// <paramref name="source"/>, as a READ of storage that a later operand of the same
        /// expression might write. Paired with <see cref="ValueBeforeLaterOperands"/> (or
        /// <see cref="ReadOperandsInOrder"/> for a list), called once every later operand is built.
        ///
        /// <para>Only a bare VARIABLE is recorded. Every other operand is an instruction — a
        /// <c>Me.K</c> (<see cref="IRFieldAccess"/>), a call, an arithmetic temp — already
        /// evaluated where it stands, which is why the qualified spellings were never wrong.
        /// <paramref name="passedByRef"/> is never recorded: a <c>ByRef</c> argument passes the
        /// STORAGE, and a copy would lose the write back. Nor is anything in a <c>When</c> guard,
        /// which every backend renders as one inline expression.</para>
        /// </summary>
        private OperandRead ReadOperand(ExpressionNode source, IRValue value, bool passedByRef = false)
        {
            if (passedByRef || _suppressEmit || _currentFunction == null || _currentBlock == null) return default;
            if (value is not IRVariable variable || variable.IsConst) return default;
            // A carrier has to be DECLARED: an untyped value has no type to declare it with, and a
            // foreign C++ type is opaque (no declarable temp — see TryRenameToVariable).
            if (variable.Type == null || variable.Type.Kind == TypeKind.Foreign) return default;

            var storage = OperandStorageOf(source, variable);
            if (storage == OperandStorage.None) return default;

            return new OperandRead(variable, storage, _currentFunction, _currentBlock,
                _currentBlock.Instructions.Count, _currentFunction.Blocks.Count, _currentSourceLine);
        }

        /// <summary>
        /// Which storage a bare operand names, by the ANALYZER's binding (ADR-0013) — never by the
        /// variable's spelling or flags: a field read bare is an <see cref="IRVariable"/> with no
        /// flag at all, exactly like a local.
        /// </summary>
        private OperandStorage OperandStorageOf(ExpressionNode source, IRVariable variable)
        {
            switch (source)
            {
                case IdentifierExpressionNode { Binding: { } binding }:
                    switch (binding.Kind)
                    {
                        case NameBindingKind.Field:
                        case NameBindingKind.Property:
                        case NameBindingKind.ModuleGlobal:
                            return OperandStorage.Reachable;
                        case NameBindingKind.Local:
                        case NameBindingKind.Parameter:
                        case NameBindingKind.LambdaParameter:
                            return variable.IsByRef || variable.IsGlobal ? OperandStorage.Reachable : OperandStorage.Frame;
                        default:
                            return OperandStorage.None;
                    }

                // `Helpers.Value`: a Module's variable, qualified — the same global, the same read.
                case MemberAccessExpressionNode member when ModuleMemberSymbolOf(member) != null:
                    return OperandStorage.Reachable;

                default:
                    return OperandStorage.None;
            }
        }

        /// <summary>
        /// ⭐ #203 — VB reads operands LEFT TO RIGHT: in <c>K + Bump()</c>, <c>F(K, Bump())</c> and
        /// <c>Handler(Swap(1))</c> the value of <c>K</c> / <c>Handler</c> is taken BEFORE the call
        /// runs, so a call that writes it is not observed. A bare field or global is an
        /// <see cref="IRVariable"/> that C++, JavaScript and MSIL read by name at the CONSUMING
        /// instruction — after every later operand's call has run — so they printed
        /// <c>K</c>'s NEW value (C# renders the expression inline, in source order, and was right).
        ///
        /// <para>So when an instruction emitted since <paramref name="read"/> may write the storage
        /// it read (<see cref="LaterInstructionWrites"/>), the value is copied into a carrier AT the
        /// read's own position — the snapshot <c>Me.K</c>'s <see cref="IRFieldAccess"/> already is —
        /// and the carrier is returned to stand in for <paramref name="value"/>. Otherwise
        /// <paramref name="value"/> comes back untouched and nothing is emitted: <c>K + 1</c>,
        /// <c>K + L</c> and every expression with no later write are byte-identical.</para>
        ///
        /// <para>The carrier is declared exactly as the <c>AndAlso</c> and <c>++</c> carriers are
        /// (<c>__sc</c>, <c>__inc</c> — the second is this same snapshot for <c>x++ + x++</c>):
        /// pushed, so the name is reserved (ADR-0018), and in <see cref="IRFunction.LocalVariables"/>,
        /// so every backend declares it. ⛔ Not a minted <c>tN</c>: a minted name is safe only once
        /// the reservations are published, after the walk (ADR-0018 E1), and an
        /// <see cref="IRVariable"/> is never renamed by <see cref="SeparateTempsFromUserNames"/>.
        /// The bare name itself still lowers to its <see cref="IRVariable"/> (ADR-0007): it is the
        /// copy's source.</para>
        /// </summary>
        private IRValue ValueBeforeLaterOperands(OperandRead read, IRValue value)
        {
            if (read.Variable == null || !ReferenceEquals(read.Function, _currentFunction)
                || !LaterInstructionWrites(read))
                return value;

            var carrier = CreateVariable($"__snap{_operandSnapshotCounter++}", read.Variable.Type, _nextVersion++);
            PushVariableVersion(carrier.Name, carrier);
            _currentFunction.LocalVariables.Add(carrier);

            var copy = new IRAssignment(carrier, read.Variable);
            if (read.SourceLine > 0) copy.SourceLine = read.SourceLine;
            read.Block.Instructions.Insert(read.Index, copy);
            copy.ParentBlock = read.Block;
            return carrier;
        }

        /// <summary>
        /// <see cref="ValueBeforeLaterOperands"/> over an operand LIST — call arguments — with
        /// <paramref name="reads"/>[i] recorded for <paramref name="values"/>[i]; each value that
        /// needs it is replaced in place. Right to left, so that two reads recorded at the same
        /// position (<c>F(K, L, Bump())</c>) keep their source order once both copies are in.
        /// </summary>
        private void ReadOperandsInOrder(IList<IRValue> values, IReadOnlyList<OperandRead> reads)
        {
            for (int i = Math.Min(values.Count, reads.Count) - 1; i >= 0; i--)
                values[i] = ValueBeforeLaterOperands(reads[i], values[i]);
        }

        /// <summary>
        /// Whether anything emitted since <paramref name="read"/> — the later operands — may write
        /// the storage it read, by the ONE kill vocabulary (<see cref="Optimization.OptimizationPass.NamesWrittenBy"/>):
        /// a write that names it (a <c>ByRef</c> argument), anything Universal, and — for storage a
        /// callee can reach — any call. A member read the analyzer resolved to plain storage
        /// (<see cref="_storageMemberReads"/>) is the one refinement: <c>X + o.X</c> reads a field,
        /// runs no code and is left as it was.
        /// </summary>
        private bool LaterInstructionWrites(OperandRead read)
        {
            var block = read.Block;
            for (int i = read.Index; i < block.Instructions.Count; i++)
                if (InstructionWrites(block.Instructions[i], read)) return true;

            var blocks = read.Function.Blocks;
            for (int b = read.BlockCount; b < blocks.Count; b++)
                foreach (var instruction in blocks[b].Instructions)
                    if (InstructionWrites(instruction, read)) return true;
            return false;
        }

        private bool InstructionWrites(IRInstruction instruction, OperandRead read)
        {
            if (instruction is IRFieldAccess && _storageMemberReads.Contains(instruction)) return false;

            var writes = Optimization.OptimizationPass.NamesWrittenBy(instruction, read.Function);
            if (writes.IsUniversal) return true;
            if (writes.IsCall && read.Storage == OperandStorage.Reachable) return true;
            foreach (var name in writes.Names)
                if (string.Equals(name, read.Variable.Name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>
        /// Whether the analyzer resolved this member READ to a FIELD — a BasicLang one, or a .NET
        /// one — so reading it runs no code. Anything else, every property included, answers
        /// false: a possible call.
        /// </summary>
        private bool ReadsPlainStorage(MemberAccessExpressionNode node)
        {
            if (_semanticAnalyzer == null) return false;
            if (_semanticAnalyzer.NetMemberAnnotations.TryGetValue(node, out var net))
                return net.Member.Kind == BasicLang.Net.NetMemberCategory.Field;

            return _semanticAnalyzer.GetNodeSymbol(node) is Symbol { Kind: SymbolKind.Variable };
        }

        public void Visit(BinaryExpressionNode node)
        {
            // `Is` / `IsNot`: reference identity, its OWN node (ADR-0011 D5) — never an
            // IRCompare/IRBinaryOp Eq/Ne, which a user `Operator =`, Delegate.op_Equality or String
            // value equality could answer. `x Is Nothing` is the same node with the Nothing
            // literal (an Object-typed null IRConstant) as an operand.
            if (IsIdentityOperator(node.Operator, out var negated))
            {
                node.Left.Accept(this);
                var identityLeft = _expressionResult;
                var identityLeftRead = ReadOperand(node.Left, identityLeft);
                node.Right.Accept(this);
                var identityRight = _expressionResult;
                identityLeft = ValueBeforeLaterOperands(identityLeftRead, identityLeft);

                var identity = new IRIdentityCompare(_currentFunction.GetNextTempName(),
                    identityLeft, identityRight, negated,
                    _semanticAnalyzer.GetNodeType(node) ?? new TypeInfo("Boolean", TypeKind.Primitive));
                EmitInstruction(identity);
                _expressionResult = identity;
                return;
            }

            // A class's own `Operator` (#198), bound by the analyzer: a call to the class's static
            // op_* function — never an IRCompare/IRBinaryOp, which C++ renders as a shared_ptr
            // comparison or arithmetic on pointers.
            if (node.UserOperatorClass != null)
            {
                node.Left.Accept(this);
                var operatorLeft = _expressionResult;
                var operatorLeftRead = ReadOperand(node.Left, operatorLeft);
                node.Right.Accept(this);
                var operatorRight = _expressionResult;
                operatorLeft = ValueBeforeLaterOperands(operatorLeftRead, operatorLeft);

                var operatorCall = new IRCall(_currentFunction.GetNextTempName(),
                    $"{node.UserOperatorClass}.op_{GetOperatorMethodName(node.UserOperatorSymbol)}",
                    _semanticAnalyzer.GetNodeType(node) ?? new TypeInfo("Object", TypeKind.Class))
                {
                    UserOperatorSymbol = node.UserOperatorSymbol
                };
                operatorCall.Arguments.Add(operatorLeft);
                operatorCall.Arguments.Add(operatorRight);
                EmitInstruction(operatorCall);
                _expressionResult = operatorCall;
                return;
            }

            // ⛔ SHORT-CIRCUIT FIRST, before the right operand is touched. AndAlso/OrElse are
            // CONTROL FLOW, not operators with two ready values — see BuildShortCircuit.
            if (!IsComparisonOperator(node.Operator))
            {
                var scKind = MapBinaryOperator(node.Operator);
                // ⛔ NOT inside a `When` guard. A guard is built with emission suppressed and is
                // rendered INLINE by every backend (C++ RenderInline, MSIL EmitInlineValue, the
                // C#/JS expression renderers), so it must stay one expression TREE: here an
                // AndAlso/OrElse is an IRBinaryOp, which each renderer spells as its own
                // short-circuit operator. Lowered to control flow instead, the blocks were
                // created with nothing emitted into them and _currentBlock was left on the
                // orphan merge block — so every statement AFTER the Select Case landed in a block
                // no branch reaches, and the program silently stopped at the Select, on every
                // backend, from a green build.
                if ((scKind == BinaryOpKind.AndAlso || scKind == BinaryOpKind.OrElse) && !_suppressEmit)
                {
                    BuildShortCircuit(node, scKind);
                    return;
                }
            }

            node.Left.Accept(this);
            var left = _expressionResult;
            var leftRead = ReadOperand(node.Left, left);

            node.Right.Accept(this);
            var right = _expressionResult;

            // #203: the left operand's value is taken BEFORE the right one runs.
            left = ValueBeforeLaterOperands(leftRead, left);

            var resultType = _semanticAnalyzer.GetNodeType(node);
            var tempName = _currentFunction.GetNextTempName();

            // Map operator
            IRValue result;

            if (IsComparisonOperator(node.Operator))
            {
                // #184: `c = "a"` compares STRINGS in VB — the Char operand widens to String. Left
                // as a char against a string it was CS0019 on C#, a C++ pointer/char compare that
                // does not build, and an int16 compared with a string reference on MSIL.
                left = WidenCharToString(left, right?.Type);
                right = WidenCharToString(right, left?.Type);

                // #186: `n = Nothing` compares n with its type's default, as VB converts the Nothing.
                left = NothingAsValueType(left, right?.Type);
                right = NothingAsValueType(right, left?.Type);

                var cmpKind = MapComparisonOperator(node.Operator);
                result = new IRCompare(tempName, cmpKind, left, right, resultType);
            }
            else
            {
                var opKind = MapBinaryOperator(node.Operator);

                // ⛔ NEITHER BACKEND READS IRBinaryOp.Type. Both render `{left} {op} {right}`
                // and let the TARGET language pick the operator semantics, so a Double-typed
                // division of two int32_t operands still performs C-family INTEGER division
                // and merely widens the already-truncated result. Measured: the temp was
                // correctly `double t0` and the program still printed 3 for 7 / 2 — the
                // emission assertion passed while the executable was wrong.
                //
                // So widen the OPERANDS, not just the result. IRCast is the right seam: it is
                // already handled by both interpreters, every backend, IROperandWalker,
                // IRPrettyPrinter and CppCapabilityChecker, so one insertion here moves every
                // consumer at once instead of repeating the coercion per backend.
                //
                // IntDiv is deliberately excluded from this WIDENING — `\` is the integer
                // operator, and its floating operands go the other way (next block).
                if (opKind == BinaryOpKind.Div && resultType != null && resultType.IsFloatingPoint())
                {
                    left = WidenDivisionOperand(left, resultType);
                    right = WidenDivisionOperand(right, resultType);
                }

                // ⛔ ADR-0005 D1: a FLOATING operand of `\` is converted to Long, rounding half
                // to even, BEFORE the divide — VB.NET's rule, and the one the analyzer already
                // states by typing the result Long. See ConvertIntegerDivisionOperand.
                if (opKind == BinaryOpKind.IntDiv)
                {
                    var convertedLeft = ConvertIntegerDivisionOperand(left);
                    var convertedRight = ConvertIntegerDivisionOperand(right);

                    // ⚠ A `When` guard is never analyzed (SemanticAnalyzer.Visit(CaseClauseNode)
                    // skips node.Patterns), so its `\` arrives untyped while its variable operands
                    // still carry their declared types — the conversion fires, the result type
                    // does not. Give a converted divide the type the analyzer gives it everywhere
                    // else: Long. MSIL's operand coercion reads it — measured on `When y \ n`
                    // (Integer n), without it the guard emitted `conv.i8; ldloc n; div`, an
                    // int64/int32 mix ECMA-335 does not allow and the x64 JIT merely tolerates.
                    if (resultType == null
                        && (!ReferenceEquals(convertedLeft, left) || !ReferenceEquals(convertedRight, right)))
                        resultType = new TypeInfo("Long", TypeKind.Primitive);

                    left = convertedLeft;
                    right = convertedRight;
                }

                // #190: VB's `&` converts EACH operand to String. With one String side every
                // backend already stringifies the other, so only the pair the analyzer admitted
                // with NO String side goes through CStr here — both operands — and every backend
                // then sees a String concat of Strings. Read from the ANALYZER's types, so an
                // unanalyzed `When` guard (no node types) keeps the shape it had. The Nothing
                // literal is "" on either side (ConcatOperandAsString).
                if (opKind == BinaryOpKind.Concat)
                {
                    var convert = SemanticAnalyzer.ConvertsToStringForConcat(_semanticAnalyzer.GetNodeType(node.Left))
                                  && SemanticAnalyzer.ConvertsToStringForConcat(_semanticAnalyzer.GetNodeType(node.Right));
                    left = ConcatOperandAsString(left, convert);
                    right = ConcatOperandAsString(right, convert);
                }

                result = new IRBinaryOp(tempName, opKind, left, right, resultType);
            }

            EmitInstruction(result);
            _expressionResult = result;
        }

        /// <summary>
        /// #190: one operand of <c>&amp;</c> as the String VB converts it to. With
        /// <paramref name="convert"/> (no String side) it is <c>CStr(value)</c>, the conversion an
        /// interpolated string's hole already uses, so a Boolean is "True"/"False" and a Double its
        /// shortest round-trip text on every backend whose CStr already says so.
        ///
        /// <para>The <c>Nothing</c> literal is re-typed in place to <c>""</c> (VB's
        /// <c>CStr(Nothing)</c>) on EITHER side, String partner or not: there is nothing to convert
        /// at run time, and C++ had no spelling for it — <c>nullptr + std::string("x")</c> and
        /// <c>to_string(nullptr)</c> both fail to build (measured: <c>Nothing &amp; "x"</c> never
        /// compiled on C++).</para>
        /// </summary>
        private IRValue ConcatOperandAsString(IRValue value, bool convert)
        {
            var stringType = new TypeInfo("String", TypeKind.Primitive);
            if (value is IRConstant { Value: null })
                return new IRConstant("", stringType);
            if (!convert) return value;

            var conversion = new IRCall(_currentFunction.GetNextTempName(), "CStr", stringType);
            conversion.Arguments.Add(value);
            EmitInstruction(conversion);
            return conversion;
        }

        /// <summary>
        /// Widen an integral operand of a floating-point division to the result type, so the
        /// target language divides in floating point rather than truncating first. Non-integral
        /// operands are returned unchanged, so this is a no-op once both sides already match.
        /// </summary>
        private IRValue WidenDivisionOperand(IRValue operand, TypeInfo targetType)
        {
            var sourceType = operand?.Type;
            if (sourceType == null || !sourceType.IsIntegral())
                return operand;

            var castName = _currentFunction.GetNextTempName();
            var cast = new IRCast(castName, operand, sourceType, targetType,
                                  DetermineCastKind(sourceType, targetType));
            EmitInstruction(cast);
            return cast;
        }

        /// <summary>
        /// Converts a FLOATING (Single/Double) operand of <c>\</c> to Long, rounding half to
        /// even; any other operand is returned unchanged. ADR-0005 D1: <c>7.5 \ 2</c> is
        /// <c>CLng(7.5) \ 2</c> = 4, <c>-7.5 \ 2</c> = -4, <c>8.5 \ 2</c> = 4 (8.5 → 8), and the
        /// integral divide then truncates toward zero (<c>-7 \ 2</c> = -3).
        ///
        /// <para>⛔ ONE conversion, here, so that after <c>IRBuilder</c> NO <c>IntDiv</c> has a
        /// floating operand and no backend implements the rule itself. Measured before it, one
        /// program printed three answers: <c>7.5 \ 2</c> was 4 on MSIL (its ADR-0004 D4 operand
        /// coercion already converted), 3 on C++ and JavaScript (they divided in floating point
        /// and truncated the quotient) and 3.75 on C# (plain <c>/</c>, no truncation at
        /// all).</para>
        ///
        /// <para>⚠ An <see cref="IRCast"/>, the node every implicit numeric narrowing lowers to
        /// (<see cref="CoerceToDeclaredType"/>), NOT the <c>IRCall</c> that a written
        /// <c>CLng(x)</c> lowers to. The rounding is the same on every backend — each renders a
        /// floating→integral IRCast half-to-even (<c>Convert.ToInt64</c>,
        /// <c>std::nearbyint</c>, the <c>__blCInt</c> helper, <c>Math::Round</c> + <c>conv.i8</c>)
        /// — but the JavaScript backend deliberately has no <c>CLng</c> lowering (BL7003), so an
        /// IRCall would have turned a wrong answer into a refused build there.</para>
        ///
        /// <para>⛔ A CONSTANT operand is still wrapped, never folded to a Long literal as
        /// <see cref="CoerceToDeclaredType"/> would: the JavaScript renderer refuses every
        /// <c>long</c> constant (BL7003), so <c>7.5 \ 2</c> would stop compiling there.</para>
        /// </summary>
        private IRValue ConvertIntegerDivisionOperand(IRValue operand)
        {
            var sourceType = operand?.Type;
            if (sourceType == null || !sourceType.IsFloatingPoint())
                return operand;

            var longType = new TypeInfo("Long", TypeKind.Primitive);
            var castName = _currentFunction.GetNextTempName();
            var cast = new IRCast(castName, operand, sourceType, longType,
                                  DetermineCastKind(sourceType, longType));
            EmitInstruction(cast);
            return cast;
        }

        /// <summary>
        /// The Module procedure an <c>AddressOf</c> names, qualified (<c>AddressOf Other.H</c>, which
        /// JavaScript has no object <c>Other</c> for) or declared by another Module too: by the name its
        /// declaration and its calls have. Null for anything else.
        /// </summary>
        private IRVariable ModuleProcedureReference(ExpressionNode written)
        {
            if (_semanticAnalyzer.GetNodeSymbol(written) is not { Kind: SymbolKind.Function or SymbolKind.Subroutine } procedure
                || !_sharedGlobalNames.Contains(procedure.Name) && written is not MemberAccessExpressionNode) return null;
            if (written is IdentifierExpressionNode && IsCurrentClassProcedure(procedure.Name)) return null;

            var (irName, module) = ProcedureCallTarget(procedure, procedure.Name);
            if (module == null) return null;
            // `obj.H` is a method that happens to share the name; only `Other.H` names the Module's.
            if (written is MemberAccessExpressionNode member
                && !(member.Object is IdentifierExpressionNode qualifier
                     && qualifier.Name.Equals(module, StringComparison.OrdinalIgnoreCase))) return null;
            return new IRVariable(irName, _semanticAnalyzer.GetNodeType(written)) { IsGlobal = true, ModuleName = module };
        }

        public void Visit(UnaryExpressionNode node)
        {
            if (node.Operator is "++" or "--" && CanLowerIncrement(node))
            {
                BuildIncrementDecrement(node, resultUsed: true);
                return;
            }

            IRValue operand = node.Operator.Equals("AddressOf", StringComparison.OrdinalIgnoreCase)
                ? ModuleProcedureReference(node.Operand) : null;
            if (operand == null)
            {
                node.Operand.Accept(this);
                operand = _expressionResult;
            }

            // Unary '+' is the identity on a numeric operand (the analyzer has already checked
            // it is numeric and typed the node as the operand's type) — there is no IR op for it,
            // so the operand IS the result. `Case +7`, `x = +y`.
            if (node.Operator == "+")
            {
                _expressionResult = operand;
                return;
            }

            var resultType = _semanticAnalyzer.GetNodeType(node);
            var opKind = MapUnaryOperator(node.Operator);

            // For constant folding (especially useful for global variable initializers like -1)
            if (operand is IRConstant constOp && opKind == UnaryOpKind.Neg)
            {
                // Fold the negation at compile time
                object foldedValue = constOp.Value switch
                {
                    int i => -i,
                    long l => -l,
                    float f => -f,
                    double d => -d,
                    decimal m => -m,
                    short s => (short)-s,
                    byte b => -b,
                    _ => null
                };

                if (foldedValue != null)
                {
                    _expressionResult = new IRConstant(foldedValue, resultType);
                    return;
                }
            }

            // If we're outside a function context (global initializer), create an IRUnaryOp without emitting
            if (_currentFunction == null)
            {
                var result = new IRUnaryOp("global_init", opKind, operand, resultType);
                _expressionResult = result;
                return;
            }

            var tempName = _currentFunction.GetNextTempName();
            var unaryResult = new IRUnaryOp(tempName, opKind, operand, resultType);

            EmitInstruction(unaryResult);
            _expressionResult = unaryResult;
        }

        /// <summary>Numbers the <c>__inc{n}</c> carriers of <see cref="BuildIncrementDecrement"/>.</summary>
        private int _incDecCounter;

        /// <summary>
        /// Whether <see cref="BuildIncrementDecrement"/> can lower this <c>++</c>/<c>--</c>: inside a
        /// function, with emission on (a <c>When</c> guard is built as a tree, as
        /// <see cref="BuildShortCircuit"/> also requires), over an operand
        /// <see cref="EmitStoreToTarget"/> has an arm for. Anything else keeps the old
        /// <see cref="IRUnaryOp"/> (a <c>With</c> block's <c>.P</c> — the store chain has no arm for
        /// it, which is why <c>.P = v</c> is dropped there; a literal; a call result).
        /// </summary>
        private bool CanLowerIncrement(UnaryExpressionNode node) =>
            _currentFunction != null && !_suppressEmit && node.Operand switch
            {
                IdentifierExpressionNode => true,
                MemberAccessExpressionNode => true,
                ArrayAccessExpressionNode => true,
                CallExpressionNode call => call.Arguments.Count > 0,
                _ => false,
            };

        /// <summary>
        /// #141 — BasicLang's own <c>++</c>/<c>--</c> (VB has neither), with C's meaning: the operator
        /// WRITES its operand, and its value is the NEW value for the prefix form (<c>++x</c>) and
        /// the OLD value for the postfix form (<c>x++</c>).
        ///
        /// <para>Lowered once, here, to what <c>x += 1</c> / <c>x -= 1</c> lowers to — a read of the
        /// target, an add of 1 typed as the target, the declared-type coercion and the SAME store
        /// (<see cref="EmitStoreToTarget"/>) — so every backend gets IR it already handles. It used
        /// to be an <see cref="IRUnaryOp"/> Inc/Dec over the operand's VALUE, which each backend read
        /// its own way. MEASURED on master: C++ wrote <c>t++;</c> and incremented the temp, so the
        /// variable never changed; JavaScript and MSIL refused the program; C# wrote
        /// <c>t = ++x</c>, so <c>y = x++</c> got the NEW value, and once the optimizer folded the
        /// operand (<c>++10</c> → <c>11</c>) the write to <c>x</c> was gone too.</para>
        ///
        /// <para>A used value goes through a carrier local, <c>__inc{n}</c>, declared exactly as the
        /// <c>AndAlso</c> carrier is: the postfix value must be the one from BEFORE the store, and
        /// neither may be re-read from the target after a later write in the same expression
        /// (<c>x++ + x++</c>). A statement (<c>x++</c> on its own line) has no carrier and lowers
        /// exactly as <c>x += 1</c> does.</para>
        ///
        /// <para>⚠ As with <c>+=</c>, a member's receiver and an element's indices are evaluated
        /// once for the read and again for the store.</para>
        /// </summary>
        private void BuildIncrementDecrement(UnaryExpressionNode node, bool resultUsed)
        {
            var target = node.Operand;
            var targetType = _semanticAnalyzer.GetNodeType(target);

            target.Accept(this);
            var current = _expressionResult;

            IRVariable carrier = null;
            if (resultUsed)
            {
                // ⛔ REGISTERED with the function, as BuildShortCircuit's carrier is — LocalVariables
                // is what a backend reads to DECLARE a local.
                carrier = CreateVariable($"__inc{_incDecCounter++}", targetType ?? current.Type, _nextVersion++);
                PushVariableVersion(carrier.Name, carrier);
                _currentFunction.LocalVariables.Add(carrier);
                if (node.IsPostfix)
                    EmitInstruction(new IRAssignment(carrier, current));
            }

            // The operand `x += 1` would carry: the analyzer types the literal Integer, and Decimal
            // only in a Decimal context (spec 6.1, Visit(LiteralExpressionNode)).
            var one = targetType?.Name == "Decimal"
                ? new IRConstant(1m, targetType)
                : new IRConstant(1, new TypeInfo("Integer", TypeKind.Primitive));
            var step = new IRBinaryOp(_currentFunction.GetNextTempName(),
                node.Operator == "++" ? BinaryOpKind.Add : BinaryOpKind.Sub, current, one, current.Type);
            EmitInstruction(step);
            var value = CoerceToDeclaredType(step, targetType);

            if (carrier != null && !node.IsPostfix)
            {
                EmitInstruction(new IRAssignment(carrier, value));
                value = carrier;
            }

            EmitStoreToTarget(target, value);
            _expressionResult = carrier ?? value;
        }

        public void Visit(LiteralExpressionNode node)
        {
            var type = _semanticAnalyzer.GetNodeType(node);

            // Spec 6.1: the analyzer retyped this literal to Decimal (Decimal
            // context), so the IR constant carries a System.Decimal built from
            // the SOURCE TEXT — '1.50' stays 1.50m (scale preserved), never the
            // double 1.5. The is-double optimizer fold patterns then skip it.
            if (type?.Name == "Decimal")
            {
                if (SemanticAnalyzer.TryConvertDecimalLiteral(node, out var decimalValue))
                {
                    _expressionResult = new IRConstant(decimalValue, type);
                    return;
                }

                // Should be unreachable: the analyzer only retypes a literal to
                // Decimal after TryConvertDecimalLiteral succeeded on it.
                // Last-resort fallback for a synthesized Decimal-typed literal:
                // convert the parsed value (loses text fidelity for floats).
                Debug.Assert(false, "Decimal-typed literal with no convertible text/value");
                _expressionResult = new IRConstant(
                    Convert.ToDecimal(node.Value, CultureInfo.InvariantCulture), type);
                return;
            }

            _expressionResult = new IRConstant(node.Value, type);
        }

        public void Visit(InterpolatedStringNode node)
        {
            var stringType = new TypeInfo("String", TypeKind.Primitive);

            // Build the string by concatenating all parts
            IRValue result = null;

            foreach (var part in node.Parts)
            {
                IRValue partValue;

                if (part is string text)
                {
                    // Literal text part
                    partValue = new IRConstant(text, stringType);
                }
                else if (part is ExpressionNode expr)
                {
                    // Expression part - evaluate and convert to string
                    expr.Accept(this);
                    var exprValue = _expressionResult;

                    // If not already a string, convert to string — through CStr, the conversion
                    // every backend lowers (C# Convert.ToString, C++ StringifyForText, MSIL
                    // box + Object::ToString, JS String with .NET Boolean spelling).
                    // ⛔ Not an IRCall named "ToString": that is a free function no backend has,
                    // so any non-String hole failed — C# CS1501 "No overload for method
                    // 'ToString' takes 1 arguments", C++ "'ToString' was not declared in this
                    // scope", JS a call to an undefined ToString.
                    var exprType = _semanticAnalyzer.GetNodeType(expr);
                    if (exprType?.Name != "String")
                    {
                        var tempName = _currentFunction.GetNextTempName();
                        var toStringCall = new IRCall(tempName, "CStr", stringType);
                        toStringCall.Arguments.Add(exprValue);
                        EmitInstruction(toStringCall);
                        partValue = toStringCall;
                    }
                    else
                    {
                        partValue = exprValue;
                    }
                }
                else
                {
                    continue;
                }

                // Concatenate with previous result
                if (result == null)
                {
                    result = partValue;
                }
                else
                {
                    var tempName = _currentFunction.GetNextTempName();
                    var concat = new IRBinaryOp(tempName, BinaryOpKind.Concat, result, partValue, stringType);
                    EmitInstruction(concat);
                    result = concat;
                }
            }

            _expressionResult = result ?? new IRConstant("", stringType);
        }

        public void Visit(IdentifierExpressionNode node)
        {
            // A ::-qualified foreign C++ global/constant read (mathlib::kAnswer, ::kMax).
            // Emit a bare reference by verbatim name — NOT a declared local (its '::' name is
            // not a real identifier). The C++ backend renders the IRVariable name verbatim
            // because its type is Foreign (SanitizeName would strip the '::').
            if (node.IsForeignQualified)
            {
                _expressionResult = new IRVariable(node.Name, _semanticAnalyzer.GetNodeType(node));
                return;
            }

            // `Me` is the receiver of the member being built, never a variable lookup — see
            // MeOfCurrentMember. Recognised by the analyzer's own rule (Visit(IdentifierExpressionNode)
            // there): the parser spells the keyword "Me" whatever the source casing.
            if (string.Equals(node.Name, "Me", StringComparison.OrdinalIgnoreCase))
            {
                _expressionResult = MeOfCurrentMember();
                return;
            }

            // vbCrLf, vbTab, ... (see SemanticAnalyzer.VbStringConstants).
            if (node.BuiltinConstantValue != null)
            {
                _expressionResult = new IRConstant(node.BuiltinConstantValue, _semanticAnalyzer.GetNodeType(node));
                return;
            }

            // A variable or constant of a Module in this unit, resolved by the analyzer (its own
            // module's by lexical scope, another module's by the cross-module fallback). Bound
            // to the real global, whatever the declaration order.
            if (ModuleMemberSymbolOf(node) is Symbol moduleMember)
            {
                _expressionResult = ModuleMemberGlobal(node, moduleMember, _semanticAnalyzer.GetNodeType(node));
                return;
            }

            // ⭐ ADR-0007: a bare accessor-backed property READ runs its Get accessor — the node
            // `Me.Tick` / `Box.Tick` produces (Visit(MemberAccessExpressionNode)), never a
            // variable read. See AccessorMemberOf.
            if (AccessorMemberOf(node) is { } accessor)
            {
                var read = new IRFieldAccess(_currentFunction.GetNextTempName(),
                    AccessorMemberReceiver(accessor), accessor.MemberName, _semanticAnalyzer.GetNodeType(node));
                EmitInstruction(read);
                _expressionResult = read;
                return;
            }

            // Check if this identifier was resolved as an imported symbol
            var symbol = _semanticAnalyzer.GetNodeSymbol(node);
            if (symbol != null && symbol.IsImported && !string.IsNullOrEmpty(symbol.SourceModule))
            {
                // This is an imported variable from another module — by its DECLARED spelling (#124).
                _expressionResult = ImportedGlobal(DeclaredSpelling(node), symbol.SourceModule,
                    _semanticAnalyzer.GetNodeType(node));
                return;
            }

            // Look up variable normally
            var localVar = ReferencedVariable(node, _semanticAnalyzer.GetNodeType(node));
            _expressionResult = localVar;
        }

        /// <summary>
        /// ⭐ #169 (ADR-0013 D1/D3) — THE ONE place an identifier reference that reaches variable
        /// lookup becomes a variable: the read (<see cref="Visit(IdentifierExpressionNode)"/>)
        /// and the target of an assignment both come here, after every arm that claims the
        /// name for something else (a module global, an accessor-backed property, an import).
        ///
        /// <para>A reference the analyzer bound to a Local, Parameter or LambdaParameter is looked
        /// up by the DECLARED spelling (<see cref="NameBinding.DeclaredName"/>) in
        /// <see cref="_variableVersions"/> ONLY — never a module global or a class member, which
        /// is what a same-spelled field shadowed by a case-differing lambda parameter used to
        /// win (<c>Private n … Function(N) n * 10</c> printed 10, not 40, on C#, C++ and
        /// JavaScript). The map stays Ordinal: the declared spelling is its key by construction,
        /// so a program whose references all match their declarations looks up exactly what it
        /// always did.</para>
        ///
        /// <para>⛔ A bound reference with nothing registered is an INTERNAL COMPILER ERROR, never
        /// a silent create. Silently minting a variable named as WRITTEN is the bug this
        /// replaces: <c>Function(N As Integer) n * 2</c> gave the IR a parameter <c>N</c> and a
        /// second, undeclared <c>n</c> — CS0103 on C#, an undeclared identifier on C++, a
        /// ReferenceError on JavaScript. Every declaration site registers its name first (ADR
        /// D5), so a miss means one was missed.</para>
        ///
        /// <para>⭐ #124 (ADR-0013 D3/D6) extends it to every other kind the analyzer records, each
        /// by its DECLARED spelling and through the store its kind names (<see cref="BoundVariable"/>):
        /// a Field or Property is the member's own variable, a ModuleGlobal the global itself, a
        /// Method or Type the name the declaration spells. Before, those kinds took the written
        /// spelling: a field <c>Total</c> read as <c>total</c> was an undeclared identifier on C++
        /// and a different, undefined property on JavaScript.</para>
        ///
        /// <para>Everything unbound — <c>Me</c>, foreign and .NET names, the For Each hidden
        /// variable, an unresolved name — takes the verbatim path it always took.</para>
        /// </summary>
        private IRVariable ReferencedVariable(IdentifierExpressionNode node, TypeInfo typeIfUnbound)
        {
            var binding = node.Binding;
            return binding == null
                ? GetOrCreateVariable(node.Name, typeIfUnbound)
                : BoundVariable(node, binding, typeIfUnbound);
        }

        /// <summary>
        /// ⭐ #124 (ADR-0013 D1/D3) — THE ONE answer to "which IR variable does this BOUND reference
        /// denote", by <see cref="NameBinding.Kind"/>, keyed by <see cref="NameBinding.DeclaredName"/>
        /// and looked up only in the store the kind names. Asked by <see cref="ReferencedVariable"/>
        /// (a read, an assignment target) and by the counted <c>For</c> that drives existing storage
        /// (<see cref="Visit(ForLoopNode)"/>), so the loop and the body's references cannot disagree
        /// about where a name lives.
        ///
        /// <para>For a program whose references all spell their declarations, every arm looks up
        /// exactly what the verbatim path did — the declared spelling IS the written one.</para>
        /// </summary>
        private IRVariable BoundVariable(IdentifierExpressionNode node, NameBinding binding, TypeInfo type)
        {
            switch (binding.Kind)
            {
                case NameBindingKind.Local:
                case NameBindingKind.Parameter:
                case NameBindingKind.LambdaParameter:
                    // #219 / #249: a procedure's implicit return variable is its carrier, found by
                    // the declaration — the name itself still denotes the procedure.
                    if (binding.Declaration != null
                        && _returnVariableCarriers.TryGetValue(binding.Declaration, out var returnVariable))
                        return returnVariable;
                    // #229: a local Dim is found by its declaration — two declarations of one
                    // spelling are two variables, whichever was pushed last.
                    if (binding.Declaration != null
                        && _localsByDeclaration.TryGetValue(binding.Declaration, out var declaredLocal))
                        return declaredLocal;
                    if (_variableVersions.TryGetValue(binding.DeclaredName, out var versions) && versions.Count > 0)
                        return versions.Peek();

                    throw new InvalidOperationException(
                        $"Internal compiler error: '{node.Name}' (line {node.Line}) resolved to the "
                        + $"{binding.Kind} declared as '{binding.DeclaredName}', but no variable of that name "
                        + "is registered in the IR builder's scope. A declaration site did not register it "
                        + "(#169, ADR-0013 D5); refusing to invent one.");

                case NameBindingKind.Field:
                case NameBindingKind.Property:
                    return MemberVariable(binding, type);

                case NameBindingKind.ModuleGlobal:
                    return GlobalVariable(node, binding, type);

                default:
                    // Method, Type, Event: a name, not storage — the variable the IR has always
                    // carried for one (a Shared receiver `C`, `AddressOf Show`, an event handed to
                    // AddHandler), spelled as declared.
                    return GetOrCreateVariable(binding.DeclaredName, type);
            }
        }

        /// <summary>
        /// The kinds that name STORAGE a counted <c>For</c> with no <c>As</c> can drive (#124): a
        /// local, a parameter (a lambda's included), a field or property, a module global. A Method
        /// or Type name is not storage, and the loop declares its own variable as it always did.
        /// </summary>
        private static bool IsStorageBinding(NameBindingKind kind) =>
            kind == NameBindingKind.Local
            || kind == NameBindingKind.Parameter
            || kind == NameBindingKind.LambdaParameter
            || kind == NameBindingKind.Field
            || kind == NameBindingKind.Property
            || kind == NameBindingKind.ModuleGlobal;

        /// <summary>
        /// A bare Field or Property reference (#124): the variable named as the member is DECLARED —
        /// the form a bare member has always had in the IR, which every backend renders as the
        /// member — and never a module global, which is what the verbatim path consulted for a name
        /// it could not place in the class being built (a base declared later in the file, or in
        /// another one).
        ///
        /// <para>⚠ No "missing" refusal here, unlike a Local's: a member has no IR-side registration
        /// that is complete at the reference. The IR class list is filled in declaration order and
        /// holds this unit's classes only, and a Structure's members, an enclosing class's Shared
        /// field read from a nested class and a base in another file are all members the IR builder
        /// never registers — every one a program VB accepts. The analyzer's own declaration is the
        /// evidence the member exists.</para>
        /// </summary>
        private IRVariable MemberVariable(NameBinding binding, TypeInfo type)
        {
            var name = binding.DeclaredName;
            if (_variableVersions.TryGetValue(name, out var versions) && versions.Count > 0)
                return versions.Peek();

            var variable = CreateVariable(name, type, _nextVersion++);
            PushVariableVersion(name, variable);
            return variable;
        }

        /// <summary>
        /// A ModuleGlobal reference (#124): the global itself, found by its DECLARED spelling where it
        /// was registered — a Module's through <see cref="GlobalReference"/> (which also carries a
        /// forward reference), another file's as the imported global, a file-scope one in the maps
        /// its declaration wrote (<see cref="Visit(VariableDeclarationNode)"/>). Never the version
        /// stack, which holds locals.
        ///
        /// <para>⛔ A file-scope global with nothing registered is an INTERNAL COMPILER ERROR, never a
        /// silent create: the analyzer refuses a file-scope global used before its declaration, so a
        /// miss means the declaration site did not register it.</para>
        /// </summary>
        private IRVariable GlobalVariable(IdentifierExpressionNode node, NameBinding binding, TypeInfo type)
        {
            var name = binding.DeclaredName;
            var declaration = binding.Declaration;

            if (!string.IsNullOrEmpty(declaration?.OwningModule))
                return GlobalReference(name, declaration.OwningModule, type);

            if (declaration != null && declaration.IsImported && !string.IsNullOrEmpty(declaration.SourceModule))
                return ImportedGlobal(name, declaration.SourceModule, type);

            if (_moduleGlobals.TryGetValue(ModuleGlobalKey(_currentModuleName ?? _module?.Name, name), out var own))
                return own;
            if (_globalVariables.TryGetValue(name, out var global))
                return global;

            throw new InvalidOperationException(
                $"Internal compiler error: '{node.Name}' (line {node.Line}) resolved to the module-level "
                + $"variable declared as '{name}', but no global of that name is registered in the IR "
                + "builder (#124, ADR-0013 D3); refusing to invent one.");
        }

        /// <summary>
        /// A reference the analyzer resolved to a Module's variable or constant (<see cref="ModuleMemberSymbolOf"/>),
        /// bare or qualified: through the recorded binding when the node carries one (an identifier),
        /// else by the resolved symbol's name — the same declaration, spelled as declared either way.
        /// </summary>
        private IRVariable ModuleMemberGlobal(ASTNode node, Symbol moduleMember, TypeInfo type) =>
            node is IdentifierExpressionNode { Binding: { Kind: NameBindingKind.ModuleGlobal } binding } reference
                ? GlobalVariable(reference, binding, type)
                : GlobalReference(moduleMember.Name, moduleMember.OwningModule, type);

        /// <summary>A variable of another file's module, as the importing unit refers to it: by name
        /// and owner, resolved when the units are combined.</summary>
        private IRVariable ImportedGlobal(string name, string sourceModule, TypeInfo type) =>
            new IRVariable(GlobalIrName(sourceModule, name), type) { IsGlobal = true, ModuleName = sourceModule };

        /// <summary>
        /// ⭐ #124: the spelling a MEMBER ACCESS (<c>obj.m</c>, <c>C.m</c>, <c>Me.m</c>, <c>MyBase.m</c>)
        /// names its member by — the declaration's, as the ANALYZER resolved it for this node
        /// (<c>GetNodeSymbol</c>), when that is a BasicLang member spelled like the written name but
        /// for case; the written name otherwise. A member access carries no
        /// <see cref="NameBinding"/> (that is an identifier's record), so the analyzer's resolved
        /// symbol is the record here — never a second lookup by name.
        ///
        /// <para>⚠ Replaces the written name ONLY when the two differ by case alone, so a program
        /// that spells every member as declared is emitted exactly as before, and a .NET member
        /// (resolved through its descriptor, <c>NetMemberAnnotations</c>) is left as written.</para>
        ///
        /// <para>Before, only <see cref="CanonicaliseMemberNames"/> corrected a member's case — after
        /// the walk, by looking the name up again in this unit's classes — so a member of another
        /// FILE's module (<c>Data.counter</c>: CS0117 on C#) and a Shared method called through the
        /// fused static form (<c>C.make(1)</c>: undeclared on C++, TypeError on JavaScript) kept the
        /// written spelling.</para>
        /// </summary>
        private string DeclaredMemberSpelling(MemberAccessExpressionNode node)
        {
            var written = node.MemberName;
            if (_semanticAnalyzer == null || string.IsNullOrEmpty(written)) return written;
            if (_semanticAnalyzer.NetMemberAnnotations.ContainsKey(node)) return written;

            var declared = _semanticAnalyzer.GetNodeSymbol(node)?.Name;
            return declared != null && string.Equals(declared, written, StringComparison.OrdinalIgnoreCase)
                ? declared
                : written;
        }

        /// <summary>
        /// <c>MyBase.P</c> where P is a PROPERTY — the base's accessor, bypassing virtual
        /// dispatch. Lowered to <c>this.P</c> before, a derived override called itself (the
        /// portable MenuStrip/StatusStrip <c>Items</c> getters recurse on JavaScript).
        /// ⛔ A FIELD through MyBase is NOT flagged: a field is not virtual and lives on the
        /// instance, so <c>super.field</c> would read the prototype instead.
        /// </summary>
        private bool IsBasePropertyAccess(MemberAccessExpressionNode node) =>
            node.Object is MyBaseExpressionNode
            && _semanticAnalyzer?.GetNodeSymbol(node)?.Kind == SymbolKind.Property;

        /// <summary>
        /// The spelling an identifier reference is emitted by: its declaration's
        /// (<see cref="NameBinding.DeclaredName"/>) when the analyzer bound it, else as written. For
        /// the sites that name a thing rather than look up storage (#124).
        /// </summary>
        private static string DeclaredSpelling(IdentifierExpressionNode node) =>
            node.Binding?.DeclaredName ?? node.Name;

        public void Visit(MemberAccessExpressionNode node)
        {
            // §8.3's enum row (P2a-2 T8c-3). The analyzer folded this member access to its
            // underlying primitive because the winner's parameter at that index is enum-typed,
            // so the value is known at compile time.
            //
            // ⛔ RETURNING HERE IS DOING TWO JOBS, and the position of this arm is both of
            // them. It skips the receiver visit, and — because it returns before any
            // IRFieldAccess is constructed or emitted, and NetSurfaceCollector is IR-driven —
            // it is ALSO what stops a compile-time constant minting a shim export, a proxy slot
            // and a ~27 s Native AOT publish round trip. Measured before this change:
            // FileMode.Open emitted a real bl_net_System_IO_FileMode_Open__… export. Move this
            // arm below the emission and the value stays correct while the export comes back.
            if (_semanticAnalyzer?.UserEnumConstants != null
                && _semanticAnalyzer.UserEnumConstants.TryGetValue(node, out var userEnum))
            {
                _expressionResult = new IRConstant(userEnum.Value, userEnum.Type);
                return;
            }

            if (_semanticAnalyzer?.NetEnumConstants != null
                && _semanticAnalyzer.NetEnumConstants.TryGetValue(node, out var enumConstant))
            {
                _expressionResult = new IRConstant(enumConstant.Value, enumConstant.Type);
                return;
            }

            // `Helpers.Value`: the analyzer resolved this to a Module's variable or constant, so
            // it IS that global — not a field read on a receiver. ⛔ Before the receiver visit,
            // which would materialize a phantom variable named after the module. Measured before:
            // `t0 = Helpers.Value;` on C++ ("'Helpers' was not declared"), ReferenceError on
            // JavaScript, MissingFieldException 'System.Object.Value' on MSIL.
            if (ModuleMemberSymbolOf(node) is Symbol moduleMember)
            {
                _expressionResult = ModuleMemberGlobal(node, moduleMember, _semanticAnalyzer.GetNodeType(node));
                return;
            }

            node.Object.Accept(this);
            var obj = _expressionResult;

            // Generate field access
            var memberType = _semanticAnalyzer.GetNodeType(node);
            var tempName = _currentFunction.GetNextTempName();

            var fieldAccess = new IRFieldAccess(tempName, obj, DeclaredMemberSpelling(node), memberType)
            {
                ThroughBase = IsBasePropertyAccess(node)
            };

            // P2a-2 Task 7a: a .NET PROPERTY/FIELD read carries its descriptor (the
            // getter-shaped slot) into IR. Gated to those two kinds on purpose: a METHOD
            // annotation on a bare member access (a method-group reference) is not a read
            // and must not make this node lower through a proxy. An INDEXER (a Property
            // WITH parameters — DescribeMember records its indices) is excluded too: its
            // get_Item/set_Item pair is §8.5 / Task 9 work, and stamping it here would hand
            // the lowering a descriptor whose declared parameters no call site fills.
            if (_semanticAnalyzer.NetMemberAnnotations.TryGetValue(node, out var netRead)
                && (netRead.Member.Kind == BasicLang.Net.NetMemberCategory.Property
                    || netRead.Member.Kind == BasicLang.Net.NetMemberCategory.Field)
                && netRead.Member.Parameters.Count == 0)
            {
                fieldAccess.ResolvedNetTarget = netRead.Member;
                fieldAccess.ResolvedNetTargetIsExact = netRead.Exact;
                var receiverTypeName = _semanticAnalyzer.GetNodeType(node.Object)?.Name;
                fieldAccess.NetCategory = !string.IsNullOrEmpty(receiverTypeName)
                    ? BoundaryTypeRegistry.Categorize(receiverTypeName)
                    : BoundaryTypeCategory.Unknown;
            }
            else if (_semanticAnalyzer.NetArrayLengthFor(
                         _semanticAnalyzer.GetNodeType(node.Object), node.MemberName) is { } arrayLength)
            {
                // P2a-2 Task-9 review item 1: `arr.Length` on a HANDLE-represented .NET array.
                // There is no annotation to find — a .NET array declares no members in metadata
                // at all (which is why §8.5 synthesizes the accessor), so the probe records
                // nothing and this used to fall through to CppCodeGenerator's name/Kind-keyed
                // `.Length` arm and emit `parts.size()` on a BasicLang::NetRef. It is the very
                // next thing a user writes after `parts(0)`.
                fieldAccess.ResolvedNetTarget = arrayLength;
                fieldAccess.ResolvedNetTargetIsExact = true;
                fieldAccess.NetCategory = BoundaryTypeCategory.Unknown;
            }

            EmitInstruction(fieldAccess);
            if (ReadsPlainStorage(node)) _storageMemberReads.Add(fieldAccess);

            _expressionResult = fieldAccess;
        }

        public void Visit(CallExpressionNode node)
        {
            var returnType = _semanticAnalyzer.GetNodeType(node);
            var tempName = returnType != null && returnType.Name != "Void"
                ? _currentFunction.GetNextTempName()
                : null;

            // LINQ method syntax — `receiver.Select(Function(x) ...)` and friends. The analyzer
            // typed the call as IEnumerable(Of U) and target-typed the lambda; lower it through
            // QueryOperator, the same IRInstanceMethodCall shape a query expression (#224)
            // produces, so every backend runs or refuses it exactly as it does that method
            // syntax (C# through System.Linq, JavaScript onto Array methods, C++/MSIL refused).
            if (node.Callee is MemberAccessExpressionNode linqAccess
                && SemanticAnalyzer.LinqMethodSyntaxOperators.Contains(linqAccess.MemberName)
                && returnType != null
                && returnType.Name.Equals("IEnumerable", StringComparison.OrdinalIgnoreCase)
                && returnType.GenericArguments != null
                && returnType.GenericArguments.Count == 1)
            {
                linqAccess.Object.Accept(this);
                var sequence = _expressionResult;
                var element = returnType.GenericArguments[0];

                var opArgs = new System.Collections.Generic.List<IRValue>();
                switch (linqAccess.MemberName)
                {
                    case "Select":
                    case "Where":
                    case "OrderBy":
                    case "OrderByDescending":
                        node.Arguments[0].Accept(this);   // the lambda, Func-typed by the analyzer
                        opArgs.Add(_expressionResult);
                        break;
                    case "Take":
                    case "Skip":
                        node.Arguments[0].Accept(this);   // the count, evaluated where the query is built
                        opArgs.Add(_expressionResult);
                        break;
                    case "Distinct":
                        break;
                }
                _expressionResult = QueryOperator(sequence, linqAccess.MemberName, element, opArgs.ToArray());
                return;
            }

            // ⭐ #188: a delegate-typed FIELD or PROPERTY, invoked — `Callback()`, `Me.Callback()`,
            // `obj.Op(5)`, `Registry.Hook()`, own or inherited. The ANALYZER decided it
            // (IsDelegateMemberInvocation: a method of that name, a local or a parameter is never
            // one), so this is one lowering for every spelling: evaluate the member's value
            // through the ordinary read path — the bare name through Visit(IdentifierExpressionNode),
            // which keeps ADR-0007's accessor rule, a qualified one through
            // Visit(MemberAccessExpressionNode) — and invoke that VALUE, the canonical delegate call
            // (ADR-0010 D8). A Sub-shaped delegate is typed Void there, so the call has no
            // destination. ⛔ Before, the bare name reached each backend as a call BY NAME and the
            // qualified one as a METHOD call — see IsDelegateMemberInvocation for what each did.
            if (_semanticAnalyzer.IsDelegateMemberInvocation(node))
            {
                EmitDelegateValueInvocation(node.Callee, node.Arguments, tempName, returnType,
                    _semanticAnalyzer.GetNodeSymbol(node.Callee));
                return;
            }

            // Nested/chained indexer read: `m(0)(1)` (or `d("a")("b")`). The OUTER callee is an
            // arbitrary expression (here the inner `m(0)` indexer), not an identifier/member — so
            // it never reached the identifier-branch indexer check, and fell through to the
            // delegate-invocation `else` branch, emitting a call on an UNDECLARED temp
            // (`t5(1)`). Detect it here: when the callee's own type is an indexable collection,
            // lower to IRIndexerAccess over the (already-evaluated) inner collection value.
            if (node.Arguments.Count > 0
                && !(node.Callee is IdentifierExpressionNode)
                && !(node.Callee is MemberAccessExpressionNode))
            {
                var chainType = _semanticAnalyzer.GetNodeType(node.Callee);
                if (chainType != null && IsIndexableGenericType(chainType))
                {
                    node.Callee.Accept(this);
                    var innerCollection = _expressionResult;
                    var elementType = returnType ?? new TypeInfo("Object", TypeKind.Class);
                    var chainTemp = _currentFunction.GetNextTempName();
                    var chainAccess = new IRIndexerAccess(chainTemp, innerCollection, elementType);
                    foreach (var index in node.Arguments)
                    {
                        index.Accept(this);
                        chainAccess.Indices.Add(_expressionResult);
                    }
                    EmitInstruction(chainAccess);
                    _expressionResult = chainAccess;
                    return;
                }

                // The same chain when the inner value is an ARRAY: `lst(0)(2)` over a
                // List(Of Integer()), `MakeInts()(1)`, `grid(r)(c)` over an array-typed element.
                // The collection arm above only knows generic collections, so these fell to the
                // delegate-invocation branch and called the array — `t5(2)`: CS0149 on C#, "cannot
                // be used as a function" on C++, "t5 is not a function" on JavaScript. Lowered like
                // every other array read: GEP over the evaluated inner value, then load.
                if (chainType != null
                    && chainType.Kind == TypeKind.Array
                    // §8.5: a handle-represented .NET array owns no native storage to index.
                    && chainType.NetHandleTypeFullName == null)
                {
                    node.Callee.Accept(this);
                    var innerArray = _expressionResult;

                    var elementType = chainType.ElementType ?? returnType ?? new TypeInfo("Object", TypeKind.Class);
                    var chainGep = new IRGetElementPtr(_currentFunction.GetNextTempName(), innerArray, elementType);
                    foreach (var index in node.Arguments)
                    {
                        index.Accept(this);
                        chainGep.Indices.Add(_expressionResult);
                    }
                    EmitInstruction(chainGep);

                    var chainLoad = new IRLoad(_currentFunction.GetNextTempName(), chainGep, elementType);
                    EmitInstruction(chainLoad);
                    _expressionResult = chainLoad;
                    return;
                }
            }

            // Check for different call types
            if (node.Callee is MemberAccessExpressionNode memberExpr)
            {
                // #204: `b.Items(0)`, `Make().Arr(1)`, `Me.Box.Items(i)` — the analyzer typed this
                // call as an ELEMENT of the member's value (IsParenElementRead), so it is lowered as
                // one, exactly as the bare `Items(0)` is: the member read once, then indexed. ⛔
                // Before, only an ARRAY member was indexed — by its own type test, after a receiver
                // visit it then repeated (`Make()` ran twice) and blind to a method returning an
                // array (`b.MakeArr(3)` became `b.MakeArr[3]`) — and every List or Dictionary member
                // became a METHOD call on the receiver: CS1955 on C#, "b.Items is not a function" on
                // JavaScript, MissingMethodException on MSIL, a call of a shared_ptr on C++.
                if (_semanticAnalyzer.IsParenElementRead(node)
                    && TryEmitElementRead(node, _semanticAnalyzer.GetNodeType(memberExpr), returnType))
                {
                    return;
                }

                // #187: `d.Invoke(args)` on a user-delegate value is `d(args)`, as the analyzer
                // types it — lowered to the SAME IR, so no backend has to know a delegate has an
                // Invoke member (a std::function and a JavaScript function have none: measured,
                // "no member named 'Invoke'" from clang and "t.Invoke is not a function" from
                // node). A named receiver takes the exact path `d(args)` takes; any other
                // receiver is invoked as a VALUE, the form `f(a)(b)` already lowers to.
                // #202: the analyzer's own gate (IsModeledDelegate), so a Func/Action value's
                // `.Invoke` is lowered as the call it was typed as — not only a user Delegate's.
                if (string.Equals(memberExpr.MemberName, "Invoke", StringComparison.OrdinalIgnoreCase)
                    && SemanticAnalyzer.IsModeledDelegate(_semanticAnalyzer.GetNodeType(memberExpr.Object)))
                {
                    if (memberExpr.Object is IdentifierExpressionNode invokedName)
                    {
                        EmitProcedureCall(node, _semanticAnalyzer.GetNodeSymbol(invokedName),
                            invokedName.Name, tempName, returnType);
                        return;
                    }

                    EmitDelegateValueInvocation(memberExpr.Object, node.Arguments, tempName, returnType,
                        delegateSymbol: null);
                    return;
                }

                // Check if this is a MyBase call
                if (memberExpr.Object is MyBaseExpressionNode)
                {
                    // Base class method call: MyBase.Method(args). Its arguments are lowered
                    // EXACTLY as an instance call's (#142/#265), against the symbol the analyzer
                    // bound to this same member access — the base class's method, since MyBase is
                    // typed as the base. Before, they were the bare argument values: no ByRef
                    // flags (CS1620 on C#, MissingMethodException on MSIL), no omitted Optional
                    // (too few arguments on C++, `undefined` on JavaScript), no ParamArray packing
                    // and no fit to the declared parameter type (`MyBase.Show(5)` into an Object
                    // named `Show(int32)` on MSIL, #213). A base call has no .NET target by
                    // construction (see IRBaseMethodCall), so a ParamArray tail is always packed.
                    var baseCall = new IRBaseMethodCall(tempName, DeclaredMemberSpelling(memberExpr), returnType);

                    var baseCopyOuts = LowerMethodCallArguments(node.Arguments, _semanticAnalyzer.GetNodeSymbol(memberExpr),
                        baseCall.Arguments, baseCall.ByRefArguments, packParamArray: true);

                    EmitInstruction(baseCall);
                    _expressionResult = CompletePropertyCopyOuts(baseCall, baseCopyOuts);   // #209
                    return;
                }

                // `Helpers.Twice(4)`: the analyzer resolved the callee to a Module's PROCEDURE,
                // so this is a plain call to it — not a method on a receiver. ⛔ Before the
                // receiver visit, which materialized a phantom variable named after the module
                // and lowered an INSTANCE call on it: `t0 = Helpers.Twice(4);` on C++ ("'Helpers'
                // was not declared"), ReferenceError on JavaScript, `callvirt ... System.Object::
                // 'Twice'` (MissingMethodException) on MSIL — and C# ran it only by re-emitting
                // the text. Measured in the single-file AND the multi-file path alike.
                if (_semanticAnalyzer.GetNodeSymbol(memberExpr) is Symbol moduleProcedure
                    && (moduleProcedure.Kind == SymbolKind.Function || moduleProcedure.Kind == SymbolKind.Subroutine)
                    && !string.IsNullOrEmpty(moduleProcedure.OwningModule)
                    // The receiver must be the OWNER name — `MessageBox.Show` or
                    // `Helpers.Twice`. `button.PerformClick` has a Variable symbol and a
                    // lower-case receiver, and must fall through to the instance arm.
                    && memberExpr.Object is IdentifierExpressionNode receiverId
                    // A local `button` and the type `Button` differ only by case in BasicLang
                    // source; only the type spelling is a static call. Module names stay
                    // case-insensitive.
                    && string.Equals(receiverId.Name, moduleProcedure.OwningModule,
                        BasicLang.Forms.PortableLibraryTypes.IsLibraryClass(moduleProcedure.OwningModule)
                        || _semanticAnalyzer.LookupType(moduleProcedure.OwningModule) != null
                            ? StringComparison.Ordinal
                            : StringComparison.OrdinalIgnoreCase))
                {
                    // The sibling-signature path stamps even a library CLASS method with its
                    // class name as OwningModule. Keep that qualifier so the backend resolves
                    // `MessageBox.Show`, instead of emitting the free function `Show`.
                    var callee = BasicLang.Forms.PortableLibraryTypes.IsLibraryClass(moduleProcedure.OwningModule)
                        || _semanticAnalyzer.LookupType(moduleProcedure.OwningModule) != null
                        ? $"{moduleProcedure.OwningModule}.{memberExpr.MemberName}"
                        : memberExpr.MemberName;
                    EmitProcedureCall(node, moduleProcedure, callee, tempName, returnType);
                    return;
                }

                // Check if this is an instance method call vs static method call
                // Instance: obj.Method() where obj is a variable
                // Static: ClassName.Method() where ClassName is a type
                memberExpr.Object.Accept(this);
                var obj = _expressionResult;

                // `.Item(i)` READ on a collection is the explicit VB indexer — lower it to the
                // same IRIndexerAccess as `l(i)` (List -> (*l)[i]; Dictionary -> l->Get(k)).
                // Otherwise it degraded to a bogus `l->Item(i)` member call (no such member).
                var itemReceiverType = _semanticAnalyzer.GetNodeType(memberExpr.Object);
                if (string.Equals(memberExpr.MemberName, "Item", StringComparison.OrdinalIgnoreCase)
                    && node.Arguments.Count > 0
                    && itemReceiverType != null && IsIndexableGenericType(itemReceiverType))
                {
                    var elementType = returnType ?? new TypeInfo("Object", TypeKind.Class);
                    var itemTemp = _currentFunction.GetNextTempName();
                    var itemAccess = new IRIndexerAccess(itemTemp, obj, elementType);
                    foreach (var index in node.Arguments)
                    {
                        index.Accept(this);
                        itemAccess.Indices.Add(_expressionResult);
                    }
                    EmitInstruction(itemAccess);
                    _expressionResult = itemAccess;
                    return;
                }

                // Determine if this is a static call (type reference) or instance call (variable)
                // Check if the object is a reference to a class type (static call) by:
                // 1. It's an IRVariable with the EXACT name of a class (case-sensitive)
                // 2. The identifier doesn't match a local variable in the current function
                // 3. It's a known .NET static type (Console, Math, File, etc.)
                bool isStaticCall = false;
                if (obj is IRVariable objVar)
                {
                    // Case-sensitive check: does the name exactly match a class name in this
                    // unit, or a type the analyzer imported from the portable library?
                    var declaredReceiverType = _semanticAnalyzer.LookupType(objVar.Name);
                    bool exactClassMatch = _module.Classes.Keys.Any(k => k == objVar.Name)
                        || (declaredReceiverType != null
                            && string.Equals(declaredReceiverType.Name, objVar.Name, StringComparison.Ordinal));
                    // Is this a local variable or parameter?
                    bool isLocalOrParam = _currentFunction?.Parameters.Any(p => p.Name == objVar.Name) == true ||
                                          _locals.ContainsKey(objVar.Name);

                    // Check if it's a .NET type (contains dot or is known .NET type name)
                    // A type KEYWORD (`Integer.Parse`, `Char.IsDigit`) is always a static receiver —
                    // a keyword can name no variable. IsKnownNetStaticType knows `String` but not
                    // `Integer`, which sent `Integer.Parse(s)` down the INSTANCE arm as a call on a
                    // variable named Integer.
                    // `Me` is the current instance, never a static type. Without this guard the
                    // PascalCase .NET-name heuristic below routes `Me.VgsElementFor(...)` into the
                    // fused static arm and emits a free call named "Me.VgsElementFor".
                    bool isNetType = !string.Equals(objVar.Name, "Me", StringComparison.OrdinalIgnoreCase)
                        && (objVar.Name.Contains('.') || IsKnownNetStaticType(objVar.Name)
                            || PrimitiveStaticSurface.IsTypeKeyword(objVar.Name));

                    // A declared name is never a type name, so the guard applies to BOTH
                    // sources of type-ness, not just the class-name one. It used to read
                    // `(exactClassMatch && !isLocalOrParam) || isNetType`, which let isNetType
                    // bypass the guard entirely — and IsKnownNetStaticType answers TRUE for ANY
                    // PascalCase identifier once the unit has a .NET `Using` (its
                    // imported-namespace heuristic), so on the real CLI/IDE path — where
                    // ConfigureModuleSystem populates CurrentUnit — `Dim Rx As New Regex("a+")`
                    // followed by `Rx.IsMatch("aaa")` routed the INSTANCE call into the fused
                    // static arm, discarding the receiver expression. Pre-P2a-2 that produced a
                    // bogus `Rx.IsMatch(...)` free-function call; with .NET lowering live it
                    // reached BuildNetProxyCall with an instance descriptor and no receiver.
                    //
                    // ⚠ HOW MUCH THIS LINE ACTUALLY COVERS, measured — do not overestimate it:
                    // `_locals` IS VESTIGIAL. Nothing ever adds an entry for a declared
                    // variable; its only write is ExitProcedureScope's restore, fed by a copy
                    // of the (empty) dictionary. So
                    // `_locals.ContainsKey(...)` is permanently false and isLocalOrParam
                    // reduces to "is a PARAMETER of the current function". A DIM'D LOCAL — the
                    // C1 shape above — is NOT caught here; it is caught by the descriptor
                    // cross-check immediately below, which is the AUTHORITATIVE layer for
                    // locals. Do not "simplify away" that check on the strength of this line.
                    // (Fixing `_locals`, or deleting it, is separate work. The lambda
                    // capture-detection loop it used to feed is gone: a lambda's capture set is
                    // read off its IR — OptimizationPass.LambdaCapturesOf, task #122.)
                    isStaticCall = (exactClassMatch || isNetType) && !isLocalOrParam;
                }

                // P2a-2 Task 7a: the ANALYZER'S DESCRIPTOR IS AUTHORITATIVE about static-ness —
                // it comes from real overload resolution, while the routing above is a
                // name-shape heuristic. An instance member can only be reached through a
                // receiver, so a non-static annotation forces the instance arm regardless of
                // what the identifier looked like. (The converse needs no handling: VB's
                // shared-through-instance leniency lands a STATIC descriptor on the instance
                // arm, and the lowering drops the phantom receiver by reading IsStatic.)
                //
                // ⚠ THIS IS THE LOAD-BEARING LAYER FOR THE C1 SHAPE, not a belt-and-braces
                // second opinion: `_locals` is vestigial (see above), so the name-shape guard
                // catches PARAMETERS only and a `Dim`'d local named like a type reaches here
                // still marked static. Removing this check re-breaks
                // NetBuildPipelineTests.InstanceCallOnAPascalCaseLocal_UnderANetUsing_… —
                // verified by mutation, which reproduced the original C1 failure exactly.
                if (isStaticCall
                    && _semanticAnalyzer.NetMemberAnnotations.TryGetValue(memberExpr, out var netShape)
                    && !netShape.Member.IsStatic
                    && netShape.Member.Kind != BasicLang.Net.NetMemberCategory.Constructor)
                {
                    isStaticCall = false;
                }

                if (isStaticCall && obj is IRVariable staticVar)
                {
                    // Static method call: ClassName.Method()
                    var call = new IRCall(tempName, $"{staticVar.Name}.{DeclaredMemberSpelling(memberExpr)}", returnType);

                    // P2a-1 CARRIAGE (read by nobody until P2a-2). The fused name above is the
                    // ONLY place the receiver type survives as a distinct token — everything
                    // downstream sees the single string "Receiver.Member". Record the receiver's
                    // spec-C1 category here, while we still have it.
                    //
                    // INERT BY CONSTRUCTION: Categorize is a pure static table lookup over a name
                    // — no Roslyn, no assembly references, no IO — and no backend reads
                    // NetCategory.
                    call.NetCategory = BoundaryTypeRegistry.Categorize(staticVar.Name);

                    // P2a-2 Task 2: attach the analyzer's resolution. The analyzer probed this
                    // SAME MemberAccessExpressionNode (both walks share one AST, so reference
                    // identity is the key) and recorded the winning descriptor in its annotation
                    // side table. Absent for every claimed name and for every compilation
                    // without a NetResolverFactory — then ResolvedNetTarget stays null and
                    // nothing downstream changes. Task 7a: the exactness bit rides along —
                    // the lowering trusts ONLY probe-verified signatures (the name-only gate).
                    if (_semanticAnalyzer.NetMemberAnnotations.TryGetValue(memberExpr, out var staticNetTarget))
                    {
                        call.ResolvedNetTarget = staticNetTarget.Member;
                        call.ResolvedNetTargetIsExact = staticNetTarget.Exact;
                    }

                    call.GenericArguments.AddRange(BuildGenericArgTypes(node.GenericArguments));
                    call.TypeArguments = _semanticAnalyzer.TypeArgumentsOf(node);

                    // ⛔ The STATIC member arm needs the coercion too, and it is a third site, not
                    // a duplicate: `Box.Shr(7 / 2)` on a user `Shared` method reaches here, not
                    // the instance arm below nor the plain-identifier arm further down. Measured
                    // without it, MSIL pushed a float64 and called `Box::Shr(int32)` — the
                    // signature correct (it is spelled from the declaration) and the VALUE wrong,
                    // which the CLR rejects as an invalid program. The symbol is the one the
                    // analyzer resolved for this member access, the same one the instance arm
                    // reads ByRef from.
                    var staticCalleeSymbol = _semanticAnalyzer.GetNodeSymbol(memberExpr);
                    var staticReads = new List<OperandRead>(node.Arguments.Count);
                    List<PropertyCopyOut> staticCopyOuts = null;
                    foreach (var arg in node.Arguments)
                    {
                        // #209: whether this argument is a property passed by reference — the same
                        // two sources the ByRef flag below is read from, asked before the visit.
                        var staticIndex = call.Arguments.Count;
                        var staticNetParameters = call.ResolvedNetTarget?.Parameters;
                        var staticByRef = (staticNetParameters != null && staticIndex < staticNetParameters.Count
                                && staticNetParameters[staticIndex].RefKind != BasicLang.Net.NetRefKind.None)
                            || (call.ResolvedNetTarget == null && IsByRefParameter(staticCalleeSymbol, staticIndex));
                        var staticWritable = false;
                        var staticProperty = staticByRef && IsPropertyArgument(arg, out staticWritable);
                        if (staticProperty) PinArgumentsBeforePropertyRead(call.Arguments, call.ByRefArguments, 0);

                        arg.Accept(this);
                        call.Arguments.Add(CoerceToParameterType(
                            _expressionResult, staticCalleeSymbol, call.Arguments.Count));
                        if (staticProperty)
                            call.Arguments[staticIndex] = CopyOutPropertyArgument(arg, call.Arguments[staticIndex],
                                staticWritable, ref staticCopyOuts);

                        // P2a-2 Task 8: ByRefArguments was populated only for resolved USER
                        // functions (funcSymbol.Parameters[i].IsByRef, below). A resolved .NET
                        // target carries the same fact in its DESCRIPTOR, and §8.3's ref/out
                        // row makes it observable — an IRCall that says every argument is
                        // by-value while the callee writes one back is IR that lies about its
                        // own effects, which is exactly what an optimizer is entitled to trust.
                        // Read from the descriptor rather than re-derived: it is the same
                        // signature the lowering marshals against.
                        // P2a-2 Task 9 (7a/8 review I5): the KIND travels alongside, because
                        // `List<bool>` cannot tell ref from out and CSharpBackend emitted
                        // `ref x` for a .NET `out` parameter (CS1620).
                        var parameters = call.ResolvedNetTarget?.Parameters;
                        var refKind = parameters != null && call.Arguments.Count - 1 < parameters.Count
                            ? parameters[call.Arguments.Count - 1].RefKind
                            : BasicLang.Net.NetRefKind.None;

                        // ⛔ A USER `Shared` method's ByRef came from NOWHERE on this arm: only the
                        // .NET descriptor above was consulted, so `Util.Bump(v)` against
                        // `Shared Sub Bump(ByRef n)` was IR claiming a by-value call. The C# backend
                        // dropped the `ref` (CS1620), and — worse — the optimizer trusted the claim
                        // and kept `v + 1` across the call: C++ and MSIL printed b=42 where 43 is
                        // right, measured on BOTH pipelines. Read from the declaration exactly as
                        // the instance arm below does. `NetArgumentRefKinds` stays None for a user
                        // callee: it is the .NET marshalling list, and a VB ByRef records nothing
                        // there (CSharpBackend then spells it `ref`, VB's only form).
                        var userParameters = call.ResolvedNetTarget == null ? staticCalleeSymbol?.Parameters : null;
                        var userByRef = userParameters != null && call.Arguments.Count - 1 < userParameters.Count
                            && userParameters[call.Arguments.Count - 1].IsByRef;

                        call.ByRefArguments.Add(refKind != BasicLang.Net.NetRefKind.None || userByRef);
                        call.NetArgumentRefKinds.Add(refKind);
                        staticReads.Add(ReadOperand(arg, call.Arguments[call.Arguments.Count - 1],
                            call.ByRefArguments[call.ByRefArguments.Count - 1]));
                    }
                    ReadOperandsInOrder(call.Arguments, staticReads);   // #203

                    // ⚠ USER callees only, deliberately. This arm also serves .NET targets the
                    // analyzer resolved, whose arguments are marshalled against the descriptor
                    // recorded in NetArgumentRefKinds — appending behind that list's back would
                    // leave the two out of step. Filling a .NET optional is a separate job from
                    // this one, so the guard makes this do NOTHING there rather than guess. Like
                    // the constructor-ambiguity branch below it is fail-safe by construction: the
                    // arguments keep exactly what they had before this existed.
                    if (call.ResolvedNetTarget == null)
                    {
                        PackParamArrayArguments(call.Arguments, call.ByRefArguments, staticCalleeSymbol, node.Arguments);
                        AppendOmittedOptionalArguments(
                            call.Arguments, call.ByRefArguments, staticCalleeSymbol);
                        CopyInByRefArguments(call.Arguments, call.ByRefArguments, staticCalleeSymbol);
                    }

                    EmitInstruction(call);
                    _expressionResult = CompletePropertyCopyOuts(call, staticCopyOuts);   // #209
                }
                else
                {
                    // Instance method call: obj.Method()
                    var methodCall = new IRInstanceMethodCall(tempName, obj, DeclaredMemberSpelling(memberExpr), returnType);
                    methodCall.GenericArguments.AddRange(BuildGenericArgTypes(node.GenericArguments));
                    methodCall.TypeArguments = _semanticAnalyzer.TypeArgumentsOf(node);

                    // P2a-2 Task 2 (mirror of the fused static arm above): the annotation is
                    // keyed on the callee MemberAccessExpressionNode; the receiver's spec-C1
                    // category rides along so the surface collector can tell a natively-handled
                    // receiver from a shim-routed one. itemReceiverType IS the receiver's static
                    // type (computed above for the .Item check). All fields keep their inert
                    // defaults (null / Unknown / false) for every non-.NET call.
                    if (_semanticAnalyzer.NetMemberAnnotations.TryGetValue(memberExpr, out var instanceNetTarget))
                    {
                        methodCall.ResolvedNetTarget = instanceNetTarget.Member;
                        methodCall.ResolvedNetTargetIsExact = instanceNetTarget.Exact;
                        methodCall.NetCategory = !string.IsNullOrEmpty(itemReceiverType?.Name)
                            ? BoundaryTypeRegistry.Categorize(itemReceiverType.Name)
                            : BoundaryTypeCategory.Unknown;
                    }

                    // #209: the receiver is evaluated before any argument, so a property argument's
                    // Get must not overtake a call that produced it (the C# backend inlines one).
                    var instanceCallee = _semanticAnalyzer.GetNodeSymbol(memberExpr);
                    if (obj is IRCall or IRInstanceMethodCall or IRNewObject or IRBaseMethodCall
                        && HasPropertyByRefArgument(node.Arguments, instanceCallee))
                        methodCall.Object = PinCopyOutOperand(obj);

                    // A .NET method's `params` is csc's to pack; only a user callee is packed here.
                    var instanceCopyOuts = LowerMethodCallArguments(node.Arguments, instanceCallee,
                        methodCall.Arguments, methodCall.ByRefArguments,
                        packParamArray: methodCall.ResolvedNetTarget == null);

                    EmitInstruction(methodCall);
                    _expressionResult = CompletePropertyCopyOuts(methodCall, instanceCopyOuts);   // #209
                }
            }
            else if (node.Callee is IdentifierExpressionNode idExpr)
            {
                // Get symbol to check if this is an array access (VB-style arr(i) syntax)
                var symbol = _semanticAnalyzer.GetNodeSymbol(node.Callee);
                var calleeType = _semanticAnalyzer.GetNodeType(node.Callee);

                // `f(args)` is a CALL, not an index, whenever f is itself callable (a Function
                // or Subroutine). Its calleeType is the RETURN type, so a collection/array-
                // returning function (e.g. `Function MakeList() As List(Of Integer)`) must NOT
                // take the array/indexer branches below — that lowered `MakeList(3)` to the
                // invalid `MakeList[3]`. Only value receivers (variables/parameters) index.
                bool calleeIsCallable = symbol != null &&
                    (symbol.Kind == SymbolKind.Function || symbol.Kind == SymbolKind.Subroutine);

                // In VB, arr(i) can be either a function call or an element read.
                if (!calleeIsCallable && TryEmitElementRead(node, calleeType, returnType))
                {
                    return;
                }

                // A user procedure: same unit, another Module, or another file — one path.
                // (The same-class guard for an imported name lives in ProcedureCallTarget.)
                EmitProcedureCall(node, symbol, idExpr.Name, tempName, returnType);
                return;
            }
            else
            {
                // The callee is an arbitrary expression that yields a delegate,
                // e.g. invoking the delegate returned by another call: f(a)(b).
                // Invoke the callee VALUE rather than treating its temp name as
                // a function name (which dropped the invocation).
                EmitDelegateValueInvocation(node.Callee, node.Arguments, tempName, returnType,
                    delegateSymbol: null);
            }
        }

        /// <summary>
        /// An element READ in VB's paren spelling, whichever way its callee is spelled: bare
        /// (<c>a(i)</c>, <c>l(i)</c>, <c>d(k)</c>) or through a receiver (<c>b.Items(i)</c>,
        /// <c>Make().Arr(i)</c>, <c>Me.Box.Items(i)</c> — #204). The callee is evaluated ONCE, as
        /// the value it names, then indexed: §8.5's .NET indexer for a handle-represented
        /// array/collection (FIRST — it has no native storage, so neither GEP nor a native indexer
        /// is sound), GEP + load for a native array, <see cref="IRIndexerAccess"/> for a
        /// List/Dictionary. Returns false, having emitted nothing, when the callee's type is none of
        /// those. The CALLER has already decided the callee is a value and not a procedure.
        /// </summary>
        private bool TryEmitElementRead(CallExpressionNode node, TypeInfo calleeType, TypeInfo returnType)
        {
            if (node.Arguments.Count == 0) return false;

            if (TryEmitNetIndexerAccess(calleeType, node.Callee, node.Arguments))
                return true;

            if (calleeType != null && calleeType.Kind == TypeKind.Array)
            {
                node.Callee.Accept(this);
                var array = _expressionResult;

                var elementType = calleeType.ElementType ?? new TypeInfo("Object", TypeKind.Class);
                var gep = new IRGetElementPtr(_currentFunction.GetNextTempName(), array, elementType);
                foreach (var index in node.Arguments)
                {
                    index.Accept(this);
                    gep.Indices.Add(_expressionResult);
                }
                EmitInstruction(gep);

                var load = new IRLoad(_currentFunction.GetNextTempName(), gep, elementType);
                EmitInstruction(load);
                _expressionResult = load;
                return true;
            }

            if (calleeType != null && IsIndexableGenericType(calleeType))
            {
                node.Callee.Accept(this);
                var collection = _expressionResult;

                var elementType = returnType ?? new TypeInfo("Object", TypeKind.Class);
                var indexerAccess = new IRIndexerAccess(_currentFunction.GetNextTempName(), collection, elementType);
                foreach (var index in node.Arguments)
                {
                    index.Accept(this);
                    indexerAccess.Indices.Add(_expressionResult);
                }
                EmitInstruction(indexerAccess);
                _expressionResult = indexerAccess;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Invokes the delegate VALUE <paramref name="callee"/> evaluates to: the value first,
        /// then the arguments, then one <see cref="IRCall"/> whose <see cref="IRCall.CalleeValue"/>
        /// is that value — ADR-0010 D8's canonical delegate call, which every backend renders as
        /// <c>(value)(args)</c>. Shared by every site that invokes a value rather than a named
        /// procedure: <c>f(a)(b)</c>, <c>x.Invoke(…)</c> on a non-name receiver (#187), and a
        /// delegate-typed field or property (#188).
        ///
        /// <para><paramref name="delegateSymbol"/> is the member being invoked, when there is
        /// one: a <c>Nothing</c> argument is typed from its delegate's parameters, exactly as
        /// <see cref="EmitProcedureCall"/> types it for a delegate LOCAL (#173). Null for an
        /// arbitrary callee, whose arguments were never coerced.</para>
        /// </summary>
        private void EmitDelegateValueInvocation(ExpressionNode callee, List<ExpressionNode> arguments,
            string tempName, TypeInfo returnType, Symbol delegateSymbol)
        {
            callee.Accept(this);
            var value = _expressionResult;
            var calleeRead = ReadOperand(callee, value);

            var argumentValues = new List<IRValue>(arguments.Count);
            var reads = new List<OperandRead>(arguments.Count);
            foreach (var arg in arguments)
            {
                arg.Accept(this);
                argumentValues.Add(delegateSymbol != null
                    ? CoerceToParameterType(_expressionResult, delegateSymbol, argumentValues.Count)
                    : _expressionResult);
                reads.Add(ReadOperand(arg, argumentValues[argumentValues.Count - 1]));
            }

            // #203: the callee's VALUE is taken before its arguments run (`Handler(Swap(1))`, where
            // Swap reassigns the field), and each argument before the next.
            ReadOperandsInOrder(argumentValues, reads);
            value = ValueBeforeLaterOperands(calleeRead, value);

            var call = new IRCall(tempName, value?.Name ?? "unknown", returnType)
            {
                CalleeValue = value
            };
            call.Arguments.AddRange(argumentValues);

            EmitInstruction(call);
            _expressionResult = call;
        }

        /// <summary>
        /// Emits a call to a user procedure — the arguments coerced to the declared parameter
        /// types, ByRef marked from the declaration, omitted Optionals filled — under the IR name
        /// and owner <see cref="ProcedureCallTarget"/> decides. Shared by the bare-identifier
        /// callee and the <c>Module.Procedure</c> callee, so a qualified call cannot lose what a
        /// bare one has: before this, <c>Helpers.Inc(x)</c> went through the INSTANCE arm and
        /// dropped its ByRef marker on every backend (CS1620 on C#).
        /// </summary>
        private void EmitProcedureCall(CallExpressionNode node, Symbol funcSymbol, string writtenName,
            string tempName, TypeInfo returnType)
        {
            var (functionName, calleeModule) = ProcedureCallTarget(funcSymbol, funcSymbol?.Name ?? writtenName);
            var call = new IRCall(tempName, functionName, returnType)
            {
                CalleeModule = calleeModule,
                TypeArguments = _semanticAnalyzer.TypeArgumentsOf(node),
            };
            call.GenericArguments.AddRange(BuildGenericArgTypes(node.GenericArguments));

            var reads = new List<OperandRead>(node.Arguments.Count);
            List<PropertyCopyOut> copyOuts = null;
            for (int i = 0; i < node.Arguments.Count; i++)
            {
                bool isByRef = false;
                if (funcSymbol?.Parameters != null && i < funcSymbol.Parameters.Count)
                {
                    isByRef = funcSymbol.Parameters[i].IsByRef;
                }
                var writable = false;
                var property = isByRef && IsPropertyArgument(node.Arguments[i], out writable);
                if (property) PinArgumentsBeforePropertyRead(call.Arguments, call.ByRefArguments, 0);   // #209

                node.Arguments[i].Accept(this);
                call.Arguments.Add(CoerceToParameterType(_expressionResult, funcSymbol, i));
                call.ByRefArguments.Add(isByRef);
                if (property)
                    call.Arguments[i] = CopyOutPropertyArgument(node.Arguments[i], call.Arguments[i], writable, ref copyOuts);
                reads.Add(ReadOperand(node.Arguments[i], call.Arguments[i], isByRef));
            }
            ReadOperandsInOrder(call.Arguments, reads);   // #203

            PackParamArrayArguments(call.Arguments, call.ByRefArguments, funcSymbol, node.Arguments);
            AppendOmittedOptionalArguments(call.Arguments, call.ByRefArguments, funcSymbol);
            CopyInByRefArguments(call.Arguments, call.ByRefArguments, funcSymbol);

            EmitInstruction(call);
            _expressionResult = CompletePropertyCopyOuts(call, copyOuts);   // #209
        }

        public void Visit(ArrayAccessExpressionNode node)
        {
            node.Array.Accept(this);
            var array = _expressionResult;

            var elementType = _semanticAnalyzer.GetNodeType(node);

            // `lst[0]` over a List/Dictionary is the collection's INDEXER — the same
            // IRIndexerAccess the paren spelling `lst(0)` lowers to. As a GEP it emitted
            // `lst[0]` on the C++ side, which is operator[] on a std::shared_ptr and does not
            // compile; the two spellings must not diverge.
            var receiverType = _semanticAnalyzer.GetNodeType(node.Array);
            if (receiverType != null && IsIndexableGenericType(receiverType))
            {
                var indexer = new IRIndexerAccess(_currentFunction.GetNextTempName(), array,
                    elementType ?? new TypeInfo("Object", TypeKind.Class));
                foreach (var index in node.Indices)
                {
                    index.Accept(this);
                    indexer.Indices.Add(_expressionResult);
                }
                EmitInstruction(indexer);
                _expressionResult = indexer;
                return;
            }

            var gepTemp = _currentFunction.GetNextTempName();
            var gep = new IRGetElementPtr(gepTemp, array, elementType);

            foreach (var index in node.Indices)
            {
                index.Accept(this);
                gep.Indices.Add(_expressionResult);
            }

            EmitInstruction(gep);

            // Load from array element
            var loadTemp = _currentFunction.GetNextTempName();
            var load = new IRLoad(loadTemp, gep, elementType);
            EmitInstruction(load);

            _expressionResult = load;
        }

        public void Visit(NewExpressionNode node)
        {
            var type = _semanticAnalyzer.GetNodeType(node);
            var tempName = _currentFunction.GetNextTempName();
            var className = node.Type?.Name ?? "Object";

            // ⭐ #124: the class as the ANALYZER resolved it for this node, when the written name
            // differs from its declaration by case alone — `New BOX()` for a class `Box` was an
            // undeclared type on C++ and an undefined class on MSIL. Anything else keeps the written
            // name, so a program that spells its types as declared is emitted as before.
            if (type?.Name != null && !string.Equals(type.Name, className, StringComparison.Ordinal)
                && string.Equals(type.Name, className, StringComparison.OrdinalIgnoreCase))
                className = type.Name;

            // Create new object instruction
            var newObj = new IRNewObject(tempName, className, type);

            // P2a-2 Task 7a: a probed .NET construction carries its resolved CONSTRUCTOR
            // (recorded EXACT by SemanticAnalyzer.ProbeNetConstruction) so the C++ lowering
            // can emit the ctor proxy returning the created object's handle into a NetRef.
            // Inert defaults (null / Unknown / false) for every non-.NET construction.
            if (_semanticAnalyzer.NetMemberAnnotations.TryGetValue(node, out var netCtor))
            {
                newObj.ResolvedNetTarget = netCtor.Member;
                newObj.ResolvedNetTargetIsExact = netCtor.Exact;
                newObj.NetCategory = !string.IsNullOrEmpty(className)
                    ? BoundaryTypeRegistry.Categorize(className)
                    : BoundaryTypeCategory.Unknown;
            }

            // ⛔ A constructor argument needs the same coercion a method argument does —
            // `New Box(7 / 2)` was CS1503 on C#, `MissingMethodException: Box..ctor(Double)` on
            // MSIL and 3.5 on JavaScript — and the parameter types come from the constructor the
            // ANALYZER bound this site to, the same Symbol every call arm reads.
            //
            // ⚠ It used to re-derive them from the IR class (`UnambiguousConstructorParameters`).
            // Reading the analyzer's binding instead means the IR can no longer coerce against a
            // DIFFERENT constructor than the one the analyzer type-checked, and it carries
            // IsOptional/DefaultValueExpression, which an IRVariable list does not.
            //
            // ⚠ Declaration ORDER no longer matters. Pass 1 (`RegisterClassTypes` +
            // `RegisterConstructorSignature`) gives every class its real TypeInfo and its `.ctorN`
            // members before any body is analyzed, so a `New` written above the class binds here
            // too. Before that, the same program emitted `new Box((double)(7) / (double)(2))` —
            // CS1503 — in one declaration order and the cast in the other.
            var ctorSymbol = _semanticAnalyzer.ConstructorBindings.TryGetValue(node, out var bound)
                ? bound
                : null;

            // Evaluate arguments through the method-call arms' own path (#144): fitted to the
            // constructor's parameters, ByRef recorded, a ParamArray packed (not for a .NET
            // constructor — csc's to pack) and omitted Optionals filled. Without the ByRef flags
            // `New Box(p)` into `Sub New(ByRef n)` was passed by value on every backend.
            var ctorCopyOuts = LowerMethodCallArguments(node.Arguments, ctorSymbol, newObj.Arguments,
                newObj.ByRefArguments, packParamArray: newObj.ResolvedNetTarget == null);
            if (newObj.ResolvedNetTarget == null)
                CopyInByRefArguments(newObj.Arguments, newObj.ByRefArguments, ctorSymbol);

            EmitInstruction(newObj);
            _expressionResult = CompletePropertyCopyOuts(newObj, ctorCopyOuts);   // #209
        }

        public void Visit(CastExpressionNode node)
        {
            node.Expression.Accept(this);
            var value = _expressionResult;

            var sourceType = _semanticAnalyzer.GetNodeType(node.Expression) ?? value?.Type;
            var targetType = _semanticAnalyzer.GetNodeType(node);
            // An Optional parameter's default is not always visited by the analyzer (the shipped
            // portable library's `CType(0, MessageBoxButtons)` is the measured case), so neither
            // node has a recorded type. Recover the target from the type NAME the parser kept.
            if (targetType == null && !string.IsNullOrEmpty(node.TargetType?.Name))
                targetType = _semanticAnalyzer.LookupType(node.TargetType.Name);

            // `CType(x, Integer)` IS `CInt(x)` in VB — same rounding (half-to-even), same string
            // parsing, same Boolean rule. Lowered to the builtin so the two spellings cannot
            // disagree: as an IRCast it was a bare C++ static_cast (truncating, and a compile
            // error from a String), CS0030 for `(bool)1` on C#, and no lowering at all on
            // JavaScript. A primitive target only; class/array casts stay IRCast, and so does
            // DirectCast/TryCast — they are type checks that never convert.
            if (!node.IsTryCast && !node.IsDirectCast && ConversionBuiltinFor(targetType) is string builtin)
            {
                var conversion = new IRCall(_currentFunction.GetNextTempName(), builtin, targetType);
                conversion.Arguments.Add(value);
                EmitInstruction(conversion);
                _expressionResult = conversion;
                return;
            }

            var tempName = _currentFunction.GetNextTempName();
            var castKind = DetermineCastKind(sourceType, targetType);

            var cast = new IRCast(tempName, value, sourceType, targetType, castKind);
            cast.IsTryCast = node.IsTryCast;
            cast.IsTypeOfTest = node.IsTypeOfTest;
            EmitInstruction(cast);

            _expressionResult = cast;
        }

        /// <summary>
        /// The IR intrinsic a ReDim's value lowers to: <c>ArrayResizeIntrinsic(array, count,
        /// preserve)</c>, returning the resized array, which the enclosing assignment stores back.
        /// Each backend renders it natively (C# <c>new T[n]</c> / <c>Array.Resize</c>, C++
        /// <c>BasicLang::ReDimArray</c>, JavaScript <c>new Array(n).fill</c> / <c>Array.from</c>).
        /// A call, not a new IR node: optimizer passes already treat a call as opaque and
        /// side-effecting, so nothing folds, hoists or merges it.
        /// </summary>
        public const string ArrayResizeIntrinsic = "__BLReDim";

        /// <summary>
        /// #228: the IR intrinsic a sized array <c>Dim</c> inside a loop body lowers to — no
        /// arguments, typed as the declared array, named after the variable (see
        /// <see cref="AllocatesAtTheStatement"/>). Its value is exactly the storage the backend
        /// gives that declaration at function top (C# and C++ <c>SizedArrayInitializer</c>,
        /// JavaScript <c>ArrayInitializer</c>, MSIL <c>TryArrayAllocation</c>), so a fresh zeroed
        /// array each time the statement runs. A call for the same reason as
        /// <see cref="ArrayResizeIntrinsic"/>: no pass folds, hoists or merges it.
        /// </summary>
        public const string SizedArrayDimIntrinsic = "__BLDimArray";

        public void Visit(ArrayResizeExpressionNode node)
        {
            node.Array.Accept(this);
            var array = _expressionResult;
            node.Size.Accept(this);
            var size = _expressionResult;

            var arrayType = _semanticAnalyzer.GetNodeType(node);
            var call = new IRCall(_currentFunction.GetNextTempName(), ArrayResizeIntrinsic, arrayType);
            call.Arguments.Add(array);
            call.Arguments.Add(size);
            call.Arguments.Add(new IRConstant(node.Preserve, new TypeInfo("Boolean", TypeKind.Primitive)));
            EmitInstruction(call);

            _expressionResult = call;
        }

        // ====================================================================
        // Helper Methods
        // ====================================================================

        private IRConstant CreateDefaultValue(TypeInfo type)
        {
            if (type.Name == "Integer" || type.Name == "Long")
                return new IRConstant(0, type);
            if (type.Name == "Single" || type.Name == "Double")
                return new IRConstant(0.0, type);
            if (type.Name == "Boolean")
                return new IRConstant(false, type);
            if (type.Name == "String")
                return new IRConstant("", type);

            return new IRConstant(null, type);
        }

        /// <summary>
        /// <c>Is</c> / <c>IsNot</c>, in any case (the parser stores the canonical spelling; the
        /// test is case-insensitive anyway, as every word operator here is).
        /// </summary>
        private static bool IsIdentityOperator(string op, out bool negated)
        {
            negated = string.Equals(op, "IsNot", StringComparison.OrdinalIgnoreCase);
            return negated || string.Equals(op, "Is", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsComparisonOperator(string op)
        {
            return op == "<" || op == "<=" || op == ">" || op == ">=" ||
                   op == "=" || op == "<>" || op == "==" || op == "!=" || op == "IsEqual";
        }

        private CompareKind MapComparisonOperator(string op)
        {
            return op switch
            {
                "=" or "==" or "IsEqual" => CompareKind.Eq,
                "<>" or "!=" => CompareKind.Ne,
                "<" => CompareKind.Lt,
                "<=" => CompareKind.Le,
                ">" => CompareKind.Gt,
                ">=" => CompareKind.Ge,
                _ => throw new Exception($"Unknown comparison operator: {op}")
            };
        }

        /// <summary>
        /// Maps an AST operator to its IR kind.
        ///
        /// <para><b>The word operators are matched case-INSENSITIVELY, and that is a fix, not
        /// a nicety.</b> BasicLang keywords are case-insensitive — the lexer's table is
        /// OrdinalIgnoreCase — but the AST stores the RAW SOURCE LEXEME, so a lowercase
        /// <c>and</c> arrived here as "and" and fell through to the throw. `If a and b Then`
        /// failed on EVERY backend with "Unknown binary operator 'and'" while `And` worked.
        /// The same applied to <c>or</c>, <c>mod</c>, <c>xor</c>, <c>shl</c> and <c>shr</c>.</para>
        ///
        /// <para><c>AndAlso</c>/<c>OrElse</c> map onto the same kinds as <c>And</c>/<c>Or</c>.
        /// BasicLang's And/Or are Boolean-only (SemanticAnalyzer rejects integral operands),
        /// and the optimizer already rewrites <c>x And False</c> to <c>False</c> — discarding
        /// the left operand, which is sound only under short-circuit evaluation. So the
        /// language's And is ALREADY the short-circuit one in practice, and the VB spellings
        /// are accepted as explicit synonyms rather than as a second, divergent semantics.</para>
        /// </summary>
        private BinaryOpKind MapBinaryOperator(string op)
        {
            // Symbol operators first: they are case-irrelevant and must not pay for ToLower.
            switch (op)
            {
                case "+": return BinaryOpKind.Add;
                case "-": return BinaryOpKind.Sub;
                case "*": return BinaryOpKind.Mul;
                case "/": return BinaryOpKind.Div;
                case "\\": return BinaryOpKind.IntDiv;
                case "%": return BinaryOpKind.Mod;
                case "&": return BinaryOpKind.Concat;
                // C-style spellings mean what they mean in C: these SHORT-CIRCUIT.
                case "&&": return BinaryOpKind.AndAlso;
                case "||": return BinaryOpKind.OrElse;
                case "^": return BinaryOpKind.Xor;
                case "<<": return BinaryOpKind.Shl;
                case ">>": return BinaryOpKind.Shr;
            }

            return (op ?? string.Empty).ToLowerInvariant() switch
            {
                "mod" => BinaryOpKind.Mod,
                // ⛔ These four are DISTINCT and must stay distinct. Collapsing andalso->And
                // and orelse->Or killed the short-circuit/non-short-circuit distinction at the
                // IR boundary, after the lexer, parser and analyzer had all carried it
                // faithfully — so every backend downstream got one of the two spellings wrong.
                "and" => BinaryOpKind.And,
                "andalso" => BinaryOpKind.AndAlso,
                "or" => BinaryOpKind.Or,
                "orelse" => BinaryOpKind.OrElse,
                "xor" => BinaryOpKind.Xor,
                "shl" => BinaryOpKind.Shl,
                "shr" => BinaryOpKind.Shr,
                _ => throw new Exception($"Unknown binary operator: {op}")
            };
        }

        /// <summary>Word operators are case-insensitive here for the same reason as
        /// <see cref="MapBinaryOperator"/>: lowercase <c>not</c> is legal BasicLang.</summary>
        private UnaryOpKind MapUnaryOperator(string op)
        {
            switch (op)
            {
                case "-": return UnaryOpKind.Neg;
                case "!": return UnaryOpKind.Not;
                case "~": return UnaryOpKind.BitwiseNot;
                case "++": return UnaryOpKind.Inc;
                case "--": return UnaryOpKind.Dec;
            }

            return (op ?? string.Empty).ToLowerInvariant() switch
            {
                "not" => UnaryOpKind.Not,
                "addressof" => UnaryOpKind.AddressOf,
                _ => throw new Exception($"Unknown unary operator: {op}")
            };
        }

        /// <summary>The VB conversion function a <c>CType</c> to <paramref name="target"/> means, or null.</summary>
        private static string ConversionBuiltinFor(TypeInfo target) => target?.Kind == TypeKind.Array ? null : target?.Name switch
        {
            "Integer" => "CInt",
            "Long" => "CLng",
            "Double" => "CDbl",
            "Single" => "CSng",
            "String" => "CStr",
            "Boolean" => "CBool",
            _ => null
        };

        private CastKind DetermineCastKind(TypeInfo source, TypeInfo target)
        {
            if (source == null || target == null)
                return CastKind.Bitcast;
            if (source.IsFloatingPoint() && target.IsIntegral())
                return CastKind.FPToSI;
            if (source.IsIntegral() && target.IsFloatingPoint())
                return CastKind.SIToFP;
            if (source.IsIntegral() && target.IsIntegral())
                return source.Name == "Long" ? CastKind.Trunc : CastKind.SExt;
            if (source.IsFloatingPoint() && target.IsFloatingPoint())
                return source.Name == "Double" ? CastKind.FPTrunc : CastKind.FPExt;

            return CastKind.Bitcast;
        }

        /// <summary>
        /// Known .NET static types/classes that should be treated as static method targets
        /// </summary>
        private static readonly HashSet<string> KnownNetStaticTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // System types
            "Console", "Math", "Environment", "Convert", "BitConverter",
            "String", "Char", "Int32", "Int64", "Double", "Single", "Boolean", "Byte",
            "Int16", "UInt16", "UInt32", "UInt64", "Decimal", "SByte",
            "Object", "DateTime", "DateTimeOffset", "TimeSpan", "Guid", "Random",
            "Activator", "Type", "Enum", "Array", "Buffer",
            "GC", "AppDomain", "Assembly",
            // System enums (for static member access like ConsoleColor.Green)
            "ConsoleColor", "ConsoleKey", "DayOfWeek", "DateTimeKind", "StringComparison",
            "StringSplitOptions", "TypeCode", "MidpointRounding",
            // System.IO
            "File", "Directory", "Path", "FileMode", "FileAccess", "FileShare", "SearchOption",
            // System.Text
            "Encoding", "StringBuilder",
            // System.Threading
            "Task", "Thread", "Monitor", "Interlocked",
            // System.Diagnostics
            "Process", "Stopwatch", "Debug", "Trace"
        };

        /// <summary>
        /// Spec §6.5 row (c)'s FIRST half, exposed so
        /// <see cref="BasicLang.Net.NetClaimPredicate"/> reads the one table rather than copying it.
        ///
        /// <para><b>This is a call-SHAPE classifier, not an inventory of native implementations.</b>
        /// Membership alone claims nothing: 51 of these 58 names have no
        /// <c>EmitStdLibCall</c> arm for any member (<c>File</c>, <c>Activator</c>, <c>Encoding</c>,
        /// <c>Convert</c>, …), and claiming them by membership would strand exactly the .NET surface
        /// P2a exists to deliver. Row (c) is membership AND
        /// <see cref="Compiler.CodeGen.CPlusPlus.CppCodeGenerator.HasStdLibEmission"/>.</para>
        ///
        /// <para>Exposed read-only over the live set — a copy would be a second table to keep in
        /// sync, which is the failure mode this whole seam exists to prevent.</para>
        /// </summary>
        internal static IReadOnlyCollection<string> KnownNetStaticTypeNames => KnownNetStaticTypes;

        /// <summary>
        /// Case-insensitive membership in <see cref="KnownNetStaticTypeNames"/>. NOTE this is the
        /// static table only — the instance method <see cref="IsKnownNetStaticType"/> additionally
        /// applies a PascalCase heuristic keyed on the current unit's imports, which is a
        /// call-routing decision and deliberately not part of the claim predicate.
        /// </summary>
        internal static bool IsKnownNetStaticTypeName(string name) =>
            !string.IsNullOrEmpty(name) && KnownNetStaticTypes.Contains(name);

        private bool IsKnownNetStaticType(string name)
        {
            // Check the hardcoded list first
            if (KnownNetStaticTypes.Contains(name))
                return true;

            // If any .NET namespace is imported and the name looks like a type (PascalCase),
            // treat it as a potential .NET static type
            // This allows System.Windows.Forms, System.Drawing, etc.
            if (!string.IsNullOrEmpty(name) && char.IsUpper(name[0]))
            {
                // Check if the semantic analyzer knows about imported .NET namespaces
                var currentUnit = _semanticAnalyzer?.CurrentUnit;
                if (currentUnit != null && currentUnit.Usings.Any(u => u.IsNetNamespace))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsIndexableGenericType(TypeInfo type)
        {
            if (type == null) return false;

            var name = type.Name;
            // Check for common .NET generic collection types that support indexing
            if (name.StartsWith("List`") || name.StartsWith("List<") ||
                name.StartsWith("Dictionary`") || name.StartsWith("Dictionary<") ||
                name == "List" || name == "Dictionary" ||
                name.Contains("List(Of") || name.Contains("Dictionary(Of"))
            {
                return true;
            }

            // Also check for IList<T>, ICollection<T>, etc.
            if (name.StartsWith("IList`") || name.StartsWith("IList<") ||
                name.StartsWith("IReadOnlyList`") || name.StartsWith("IReadOnlyList<"))
            {
                return true;
            }

            return false;
        }

        private class LoopContext
        {
            public BasicBlock ContinueTarget { get; }
            public BasicBlock BreakTarget { get; }

            /// <summary>ADR-0014: the loop's body entry block, which records its <c>BodyLocals</c>.</summary>
            public BasicBlock Body { get; }

            /// <summary>The function the loop is in. A lambda's body is built while its creator's
            /// loops are still on the stack; a <c>Dim</c> there belongs to the lambda's own loops
            /// only (ADR-0014 D3), so the innermost loop counts only when it is this function's.</summary>
            public IRFunction Function { get; }

            /// <summary><c>For</c> (a For Each too), <c>While</c> or <c>Do</c> — what an <c>Exit</c>
            /// or <c>Continue</c> calls the loop.</summary>
            public string Keyword { get; }

            public LoopContext(string keyword, BasicBlock continueTarget, BasicBlock breakTarget, BasicBlock body, IRFunction function)
            {
                Keyword = keyword;
                ContinueTarget = continueTarget;
                BreakTarget = breakTarget;
                Body = body;
                Function = function;
            }
        }

        // =====================================================================================
        // ⭐ ADR-0014: loop-body locals. Every local `Dim` is recorded against the innermost loop
        // of THIS function whose body it executes in (D3: through If/Select/Try/With/SyncLock, never
        // across a lambda), and Build assigns the recorded ones to BasicBlock.BodyLocals at the end.
        // =====================================================================================

        private readonly List<(IRFunction Function, BasicBlock Body, IRVariable Local)> _bodyLocalSites = new();

        /// <summary>Each lambda, by the function whose body created it.</summary>
        private readonly Dictionary<IRFunction, IRFunction> _lambdaCreator = new(ReferenceEqualityComparer.Instance);

        private void RecordBodyLocal(IRVariable local)
        {
            if (local == null || _currentFunction == null || _loopStack.Count == 0) return;
            var loop = _loopStack.Peek();
            if (!ReferenceEquals(loop.Function, _currentFunction) || loop.Body == null) return;
            _bodyLocalSites.Add((_currentFunction, loop.Body, local));
        }

        /// <summary>
        /// Writes <see cref="BasicBlock.BodyLocals"/> from the sites <see cref="RecordBodyLocal"/> saw.
        ///
        /// <para>⚠ <b>A name with ONE declaration only.</b> The IR is flat and every backend
        /// identifies a local by NAME. ⭐ #229: a second local <c>Dim</c> of a spelling its procedure
        /// already declares — two sibling loops', an If's and its Else's, a lambda's own and its
        /// creator's — gets an IR name of its own (<see cref="EmittedLocalName"/>), so two
        /// <c>Dim</c>s are two names here and each is judged on its own. What can still share a
        /// name is a declaration of another kind: a <c>Dim x</c> and a <c>For x</c> control
        /// variable, a local and a parameter. Declaring that <c>x</c> at the top of one loop's body
        /// would leave every other mention of it naming nothing, and one variable in two loops breaks
        /// ADR-0014's "at most one loop", so such a name keeps the function-level behaviour. A name a
        /// lambda this function creates declares as its own local is excluded the same way (a lambda's
        /// <c>Dim</c> of a creator's spelling is renamed since #229, so this is that other-kind
        /// residue).</para>
        ///
        /// <para>And no mention of the name outside the loop's body (<see cref="IRLoops.VariableMentions"/>),
        /// so ADR-0014 A2's invariant S″ holds for IRBuilder's output by construction and a later
        /// breach is a pass's doing. (A class field read bare is a variable of the same spelling in
        /// the IR.)</para>
        /// </summary>
        private void AssignBodyLocals()
        {
            if (_bodyLocalSites.Count == 0) return;

            var created = new Dictionary<IRFunction, List<IRFunction>>(ReferenceEqualityComparer.Instance);
            foreach (var (lambda, creator) in _lambdaCreator)
            {
                if (!created.TryGetValue(creator, out var list)) created[creator] = list = new List<IRFunction>();
                list.Add(lambda);
            }

            HashSet<string> LambdaLocalNames(IRFunction function)
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var seen = new HashSet<IRFunction>(ReferenceEqualityComparer.Instance);
                var pending = new Stack<IRFunction>();
                pending.Push(function);
                while (pending.Count > 0)
                {
                    var f = pending.Pop();
                    if (!seen.Add(f) || !created.TryGetValue(f, out var lambdas)) continue;
                    foreach (var lambda in lambdas)
                    {
                        foreach (var l in lambda.LocalVariables) if (l?.Name != null) names.Add(l.Name);
                        pending.Push(lambda);
                    }
                }
                return names;
            }

            foreach (var group in _bodyLocalSites.GroupBy(s => s.Function, ReferenceEqualityComparer.Instance))
            {
                var function = (IRFunction)group.Key;
                var declarations = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var l in function.LocalVariables)
                    if (l?.Name != null) declarations[l.Name] = declarations.TryGetValue(l.Name, out var n) ? n + 1 : 1;
                var lambdaLocals = LambdaLocalNames(function);

                // ADR-0014 A2 (S″): every mention of the name lies in the loop's body. A mention outside
                // it is some other storage of the same spelling (a class member read bare, another
                // declaration's leftovers), which a per-iteration declaration would take away from it.
                var loops = IRLoops.Of(function);
                var byJumpTarget = IRLoops.ByJumpTarget(loops);
                var regions = new Dictionary<BasicBlock, HashSet<BasicBlock>>(ReferenceEqualityComparer.Instance);
                HashSet<string> MentionedOutside(BasicBlock body)
                {
                    var loop = loops.FirstOrDefault(l => ReferenceEquals(l.Body, body));
                    if (loop == null) return null;
                    if (!regions.TryGetValue(body, out var region)) regions[body] = region = IRLoops.BodyRegion(loop, byJumpTarget);
                    var outside = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var block in function.Blocks)
                        if (!region.Contains(block))
                            foreach (var inst in block.Instructions)
                                foreach (var name in IRLoops.VariableMentions(inst)) outside.Add(name);
                    return outside;
                }
                var outsideByBody = new Dictionary<BasicBlock, HashSet<string>>(ReferenceEqualityComparer.Instance);

                foreach (var (_, body, local) in group)
                {
                    if (!declarations.TryGetValue(local.Name, out var count) || count != 1) continue;
                    if (lambdaLocals.Contains(local.Name)) continue;
                    if (function.Parameters.Any(p => string.Equals(p?.Name, local.Name, StringComparison.OrdinalIgnoreCase))) continue;
                    if (!function.LocalVariables.Any(l => ReferenceEquals(l, local))) continue;
                    if (!outsideByBody.TryGetValue(body, out var outside)) outsideByBody[body] = outside = MentionedOutside(body);
                    if (outside == null || outside.Contains(local.Name)) continue;
                    if (!body.BodyLocals.Contains(local)) body.BodyLocals.Add(local);
                }
            }
        }
    }
}