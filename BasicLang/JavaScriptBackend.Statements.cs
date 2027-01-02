using System;
using System.Globalization;
using System.Text;
using BasicLang.Compiler.IR;
using BasicLang.Compiler.SemanticAnalysis;
using BasicLang.Compiler.StdLib;

namespace BasicLang.Compiler.CodeGen.JavaScript
{
    public partial class JavaScriptCodeGenerator : ICodeGenerator
    {

        public void Visit(IRFunction function)
        {
            var parameters = string.Join(", ", function.Parameters.ConvertAll(p => SanitizeName(p.Name)));


            CollectUsedOperands(function);

            _currentFunction = function;
            _emitted.Clear();
            _selectCount = 0;
            _loopEnds.Clear();
            _pendingMerges.Clear();
            _boundNames.Clear();
            _sequenceValued.Clear();

            // Native async and native generators — the C++ backend emulates async
            // synchronously with no scheduler and hand-builds C++20 coroutines for iterators;
            // here the runtime provides both. A generator keeps iteration LAZY, which a
            // materialise-an-array lowering would silently lose. An Iterator Function is a plain
            // function returning a RE-ITERABLE wrapper around one — see OpenIteratorBody.
            var modifiers = function.IsAsync ? "async " : "";
            var reiterable = IsReiterableIterator(function);
            var star = function.IsIterator && !reiterable ? "*" : "";
            Line($"{modifiers}function{star} {SanitizeName(function.Name)}({parameters}) {{");
            _indentLevel++;
            if (reiterable) OpenIteratorBody(parameters);

            // Declare user locals up front. `let`, not `const`: unlike SSA temps these are
            // reassigned by IRAssignment. Declaring them here rather than at first assignment
            // matches BasicLang scoping — a `Dim` inside an If branch is visible after it,
            // whereas a JS `let` at the assignment site would not be.
            _declaredNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in function.Parameters ?? new List<IRVariable>())
                _declaredNames.Add(p.Name);

            _perIter = PerIterationPlan.Build(_module, function);
            foreach (var local in function.LocalVariables ?? new List<IRVariable>())
            {
                if (!_declaredNames.Add(local.Name)) continue;

                // An array's SIZE is not in the instruction stream — Dim a(4) emits only an
                // IRAlloca with Size == 1. The element count lives on the DECLARATION, so
                // allocation belongs here.
                DeclareLocal(local);
            }

            // Globals live in their own set (see DeclareGlobals): a local that shares a
            // global's name keeps its own `let` and shadows it.
            DeclareGlobals();

            // EntryBlock-rooted, following terminators — never a walk of function.Blocks.
            EmitStructured(function.EntryBlock ?? function.Blocks?.FirstOrDefault());

            if (reiterable) CloseIteratorBody(parameters);
            _indentLevel--;
            Line("}");
            _currentFunction = null;
        }

        /// <summary>
        /// True for an <c>Iterator Function</c> lowered through <see cref="OpenIteratorBody"/>.
        /// An Async one is left exactly as it was (#145 does not decide what it means): it is not
        /// an <c>IEnumerable</c> a <c>For Each</c> can walk.
        /// </summary>
        private static bool IsReiterableIterator(IRFunction function) =>
            function != null && function.IsIterator && !function.IsAsync;

        /// <summary>
        /// Opens an iterator's body: the function RETURNS an iterable whose every
        /// <c>[Symbol.iterator]()</c> starts a FRESH generator over the body.
        ///
        /// <para>⛔ Not a bare <c>function*</c> returning its generator object. That object is
        /// ONE-SHOT, where the <c>IEnumerable</c> an Iterator Function returns is re-enumerable:
        /// each <c>For Each</c> runs the body again from the top. Measured (#145, probe I4): a
        /// result held in a variable and walked twice ran its body once, and the second walk
        /// printed nothing, from a build that reported success.</para>
        ///
        /// <para>The generator takes the parameters as its OWN, bound to the call's values, so
        /// each enumeration starts from the arguments as passed even when the body assigns a
        /// parameter (VB copies them per enumeration). <c>this</c> is bound too, which is what lets
        /// a member iterator read its fields.</para>
        ///
        /// <para>⛔ A <c>function*</c> EXPRESSION has no <c>super</c> (a SyntaxError on load), so a
        /// <c>MyBase.M()</c> inside the body renders through <see cref="_iteratorBaseHome"/>
        /// instead — see <see cref="BaseCall"/>. And a generator METHOD cannot be used in its
        /// place: a method on the class returns the one-shot object again.</para>
        /// </summary>
        private void OpenIteratorBody(string parameters)
        {
            Line($"return {{[Symbol.iterator]: function* ({parameters}) {{");
            _indentLevel++;
        }

        private void CloseIteratorBody(string parameters)
        {
            _indentLevel--;
            Line($"}}.bind({(parameters.Length == 0 ? "this" : "this, " + parameters)})}};");
        }

        /// <summary>
        /// While a MEMBER iterator's body is emitted: the object whose prototype a
        /// <c>MyBase.M()</c> resolves against — <c>Class.prototype</c> for an instance member,
        /// the class itself for a <c>Shared</c> one. <c>super.M(...)</c> is exactly
        /// <c>Object.getPrototypeOf(home).M.call(this, ...)</c>; that spelling is legal inside the
        /// <c>function*</c> expression <see cref="OpenIteratorBody"/> emits, where <c>super</c>
        /// is not. Null everywhere else, which keeps <c>super</c>.
        /// </summary>
        private string _iteratorBaseHome;

        /// <summary>The JavaScript name of the class being emitted (its <c>class X</c> header); null outside one.</summary>
        private string _currentClassName;

        // ------------------------------------------------------------------
        // Structured emission
        //
        // BasicLang IR is a goto-style CFG; JavaScript has no goto. Emission therefore
        // starts at EntryBlock and follows TERMINATORS, re-deriving if/else and loops from
        // the branch graph — it never walks IRFunction.Blocks.
        //
        // ⛔ Walking Blocks linearly is not merely untidy, it is WRONG: that list is in
        // CREATION order, and `if0.end` is created BEFORE `if0.elseif0.then`, so a linear
        // walk emits the merge block before the ElseIf body. Back-edges have no linear
        // rendering at all.
        // ------------------------------------------------------------------

        private readonly HashSet<BasicBlock> _emitted = new HashSet<BasicBlock>();

        /// <summary>
        /// ⭐ ADR-0014: the captured loop-body locals of the function being emitted. Each is declared
        /// with <c>let</c> at the top of its loop's body from a carrier, so every iteration has its own
        /// binding for a lambda to capture, and the rest of the body is a <c>try</c> whose
        /// <c>finally</c> writes the carrier back however the iteration is left (A1).
        /// Empty for every function without one, which then emits exactly what it did before.
        /// </summary>
        private PerIterationPlan _perIter = PerIterationPlan.Empty;

        /// <summary>A local's function-top <c>let</c> — or, for a captured loop-body local, its carrier's.</summary>
        private void DeclareLocal(IRVariable local)
        {
            var perIter = _perIter.For(local);
            Line($"let {SanitizeName(perIter?.Carrier ?? local.Name)} = {LocalInitializer(local.Type)};");
        }

        /// <summary>
        /// ADR-0014 D1/A1, the top of a body with captured locals: <c>let x = __carry_x;</c> for each,
        /// then <c>try {</c>. A wrapped counted For's step block is held back as a pending merge, so a
        /// branch to it from inside the body emits nothing and the step follows the finally.
        /// Nothing for any other body.
        /// </summary>
        private void OpenIteration(BasicBlock body)
        {
            var entries = _perIter.AtBody(body);
            if (entries.Count == 0) return;
            foreach (var entry in entries)
                Line($"let {SanitizeName(entry.Variable.Name)} = {SanitizeName(entry.Carrier)};");
            Line("try {");
            _indentLevel++;
            var step = _perIter.DeferredStep(body);
            if (step != null) _pendingMerges.Push(step);
        }

        /// <summary>
        /// ADR-0014 A1, the end of that body: <c>} finally { __carry_x = x; }</c> — the carrier is
        /// written however the iteration is left (its end, a <c>break</c>, a <c>return</c>, an
        /// exception), after every user <c>finally</c> it crosses — then a counted For's step.
        /// </summary>
        private void CloseIteration(BasicBlock body)
        {
            var entries = _perIter.AtBody(body);
            if (entries.Count == 0) return;
            var step = _perIter.DeferredStep(body);
            if (step != null) _pendingMerges.Pop();
            _indentLevel--;
            Line("} finally {");
            _indentLevel++;
            foreach (var entry in entries)
                Line($"{SanitizeName(entry.Carrier)} = {SanitizeName(entry.Variable.Name)};");
            _indentLevel--;
            Line("}");
            if (step != null) EmitStructured(step);
        }

        /// <summary>Loop exit blocks, innermost last. Membership means `break`.</summary>
        private readonly Stack<BasicBlock> _loopEnds = new Stack<BasicBlock>();

        /// <summary>
        /// <c>For Each</c> exit blocks. Separate from <see cref="_loopEnds"/> because for-of
        /// is the one loop whose body fall-through and whose <c>Exit For</c> emit the SAME
        /// branch to the SAME block — the other loops fall through to a condition block
        /// instead, so their exits are unambiguous.
        /// </summary>
        private readonly Stack<BasicBlock> _forEachEnds = new Stack<BasicBlock>();

        /// <summary>
        /// Merge blocks an ENCLOSING construct will emit once it closes. A branch to one of
        /// these emits nothing rather than inlining the continuation into the branch body.
        /// </summary>
        private readonly Stack<BasicBlock> _pendingMerges = new Stack<BasicBlock>();

        private IRFunction _currentFunction;

        /// <summary>
        /// Opens a labelled block around a loop body when a <c>Continue</c> in it has text left to
        /// run inside the braces: a counted For's step, or a post-test loop's condition. A JS
        /// <c>continue</c> would skip that text (the step: an endless loop), so the Continue is
        /// <c>break label;</c>, which lands right on it. Returns false, and writes nothing, for
        /// every body with no such Continue.
        /// </summary>
        /// <param name="rest">The block holding the text that must still run.</param>
        private bool OpenContinueBlock(BasicBlock rest)
        {
            if (rest == null || _currentFunction?.Blocks == null) return false;
            if (!_currentFunction.Blocks.Any(b => b.GetTerminator() is IRBranch { IsLoopContinue: true } br && br.Target == rest))
                return false;

            Line($"{ContinueLabel(rest)}: {{");
            _indentLevel++;
            return true;
        }

        private void CloseContinueBlock()
        {
            _indentLevel--;
            Line("}");
        }

        /// <summary>Derived from the block name, which IRBuilder makes unique; a JS label is its own namespace.</summary>
        private static string ContinueLabel(BasicBlock rest) =>
            "__next_" + new string(rest.Name.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());

        /// <summary>The name of the loop <paramref name="block"/> belongs to: its blocks share one prefix.</summary>
        private static string LoopLabel(BasicBlock block) =>
            "__loop_" + new string(block.Name.Split('.')[0].Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());

        /// <summary>
        /// <c>label: </c> for a loop some <c>Exit</c> or <c>Continue</c> names from inside another
        /// loop, where a bare <c>break</c> or <c>continue</c> would act on the inner one; nothing
        /// for every other loop.
        /// </summary>
        private string LoopLabelPrefix(BasicBlock block)
        {
            var label = LoopLabel(block);
            var named = _currentFunction?.Blocks?.Any(b =>
                b.GetTerminator() is IRBranch { LeavesInnerLoop: true } br && LoopLabel(br.Target) == label) == true;
            return named ? label + ": " : "";
        }

        /// <summary>
        /// A block is a loop header when it is a loop's condition block. Matched on the
        /// `.cond` SUFFIX — only loops create one.
        ///
        /// <para>⛔ Not <c>StartsWith("for.")</c>: the real names are <c>for0.cond</c>, so that
        /// test is always false. The C# backend carries exactly that dead check.</para>
        /// </summary>
        private static bool IsLoopHeader(BasicBlock block) =>
            block?.Name != null && block.Name.EndsWith(".cond", StringComparison.Ordinal);

        /// <summary>
        /// The merge block an If converges on: <c>if0.then</c> and <c>if0.elseif1.then</c>
        /// both belong to <c>if0.end</c>. Derived from the prefix before the FIRST dot, so
        /// nested ElseIf blocks resolve to the outer If's end.
        /// </summary>
        private BasicBlock FindMergeBlock(BasicBlock branchTarget) => FindSibling(branchTarget, "end");

        /// <summary>
        /// The block <c>{prefix}.{suffix}</c> that shares <paramref name="block"/>'s prefix —
        /// <c>do0.body</c> → <c>do0.cond</c> / <c>do0.end</c>. IRBuilder names every block a
        /// construct creates with one prefix, so this is how a body finds its own header and
        /// its own exit without guessing from position.
        /// </summary>
        private BasicBlock FindSibling(BasicBlock block, string suffix)
        {
            var name = block?.Name;
            if (name == null || _currentFunction?.Blocks == null) return null;

            var dot = name.IndexOf('.');
            if (dot <= 0) return null;

            var wanted = name.Substring(0, dot) + "." + suffix;
            foreach (var b in _currentFunction.Blocks)
                if (b.Name == wanted) return b;
            return null;
        }

        private void EmitStructured(BasicBlock block)
        {
            if (block == null || _emitted.Contains(block)) return;

            // A body reached BEFORE its own header is a post-test loop: `Do … Loop While`
            // branches into the body first and the condition block follows it. Pre-test loops
            // never arrive here this way — their header is emitted (and marked) before it
            // hands the body to EmitLoop — so "header not yet emitted" is the whole test.
            if (IsPostTestLoopBody(block, out var header))
            {
                EmitPostTestLoop(block, header);
                return;
            }

            if (IsLoopHeader(block))
            {
                _emitted.Add(block);
                EmitLoop(block);
                return;
            }

            _emitted.Add(block);

            EmitInstructions(block);

            // Control-flow HEADERS never reach EmitInstructions — If/While/Select are
            // terminators, which that loop skips by design. Without a second record here the
            // map has no entry for any `if (...)` or `while (...)` line, so a breakpoint on
            // an `If` in the .bas has nothing to bind to.
            var terminator = block.GetTerminator();
            if (terminator != null) RecordMapping(terminator.SourceLine);

            switch (terminator)
            {
                case IRConditionalBranch cond:
                    EmitConditional(cond);
                    break;
                case IRBranch br:
                    EmitBranch(br);
                    break;
                case IRReturn:
                    break;   // Visit(IRReturn) already emitted it
                case null:
                    break;
                case IRSwitch sw:
                    EmitSelectCase(sw);
                    break;
            }
        }

        /// <summary>
        /// Emits a block's instructions, skipping terminators — control flow is reconstructed
        /// structurally and must never be emitted as a statement.
        /// </summary>
        private void EmitInstructions(BasicBlock block)
        {
            foreach (var instruction in block.Instructions)
            {
                if (instruction is IRBranch || instruction is IRConditionalBranch || instruction is IRSwitch)
                    continue;

                // ADR-0016: the constructor already wrote this `super(...)` first — no mapping, no line.
                if (instruction is IRBaseConstructorCall && ReferenceEquals(instruction, _superFirst))
                    continue;

                RecordMapping(instruction.SourceLine);
                instruction.Accept(this);
            }
        }

        /// <summary>
        /// Loops emit as <c>while (true) { …condition…; if (!c) break; …body… }</c>.
        ///
        /// <para>The condition's INSTRUCTIONS live in the header block and must be
        /// re-evaluated every iteration. Hoisting them above the loop would run a
        /// side-effecting condition once and spin forever.</para>
        /// </summary>
        private void EmitLoop(BasicBlock header)
        {
            var cond = header.GetTerminator() as IRConditionalBranch;
            if (cond == null) throw NotYet("a loop header with no conditional terminator");

            var (body, end, leaveWhenTrue) = ResolveLoopArms(header, cond);

            // The body of a pre-test loop is only ever reached THROUGH its header. If it is
            // already emitted the CFG is a shape this walk does not know, and `while (true) {}`
            // would be an infinite loop from a build that succeeded. Refuse instead.
            if (_emitted.Contains(body))
                throw NotYet("a loop whose body was emitted before its header");

            Line($"{LoopLabelPrefix(header)}while (true) {{");
            _indentLevel++;

            // Header instructions FIRST, then the test: Expr renders an operand by name only
            // once its instruction has been emitted, and inline otherwise — rendering the
            // condition before its temps exist would re-evaluate the whole operand tree.
            EmitInstructions(header);
            Line(ExitTest(cond, leaveWhenTrue));

            // ADR-0014: this iteration's captured locals, copied forward from their carriers, and the
            // try the rest of the body runs in (A1).
            OpenIteration(body);

            // A counted For's step follows the labelled block; as a pending merge, the body's own
            // branch to it emits nothing.
            var step = FindSibling(header, "inc");
            var labelled = OpenContinueBlock(step);
            if (labelled) _pendingMerges.Push(step);

            _loopEnds.Push(end);
            EmitStructured(body);
            _loopEnds.Pop();

            if (labelled)
            {
                _pendingMerges.Pop();
                CloseContinueBlock();
                // Deferred (ADR-0014 A1): CloseIteration writes it, after the finally.
                if (!_perIter.IsDeferredStep(step)) EmitStructured(step);
            }

            // ADR-0014 A1: the finally that writes the carriers however the body was left, then a
            // counted For's step.
            CloseIteration(body);

            _indentLevel--;
            Line("}");

            EmitStructured(end);
        }

        /// <summary>
        /// Which arm of a loop header's branch is the body and which is the exit, and whether
        /// the loop leaves on a TRUE condition (<c>Until</c>) or a false one (<c>While</c>).
        ///
        /// <para>⛔ <b>Not "TrueTarget is the body".</b> IRBuilder lowers <c>Until</c> by SWAPPING
        /// the targets — <c>condbr c, end, body</c> — so that assumption emitted the loop's
        /// CONTINUATION inside the loop and its real body after it, for a program that compiled
        /// cleanly and printed the wrong thing. The exit is identified by IDENTITY with the
        /// header's own <c>.end</c> sibling; whichever arm is not the exit is the body.</para>
        /// </summary>
        private (BasicBlock Body, BasicBlock End, bool LeaveWhenTrue) ResolveLoopArms(BasicBlock header, IRConditionalBranch cond)
        {
            var end = FindSibling(header, "end");

            if (end != null && cond.FalseTarget == end)
                return (cond.TrueTarget, end, false);     // While: leave when the condition is false

            if (end != null && cond.TrueTarget == end)
                return (cond.FalseTarget, end, true);      // Until: leave when the condition is true

            throw NotYet("a loop header whose branch does not target the loop's own .end block");
        }

        /// <summary>The <c>break</c> guard for a loop header. Call only AFTER the header's instructions are emitted.</summary>
        private string ExitTest(IRConditionalBranch cond, bool leaveWhenTrue) =>
            leaveWhenTrue ? $"if ({Expr(cond.Condition)}) break;" : $"if (!{Expr(cond.Condition)}) break;";

        /// <summary>
        /// A <c>.body</c> block whose <c>.cond</c> sibling has not been emitted yet. Every
        /// pre-test loop marks its header emitted before it reaches the body, so an unemitted
        /// header can only mean the walk entered through the body — the post-test shape. The
        /// header must also branch back to this body, which rules out a stray name match.
        /// </summary>
        private bool IsPostTestLoopBody(BasicBlock block, out BasicBlock header)
        {
            header = null;
            if (block?.Name == null || !block.Name.EndsWith(".body", StringComparison.Ordinal)) return false;

            var cond = FindSibling(block, "cond");
            if (cond == null || _emitted.Contains(cond)) return false;

            var loopsBack = cond.GetTerminator() switch
            {
                IRConditionalBranch cb => cb.TrueTarget == block || cb.FalseTarget == block,
                IRBranch br => br.Target == block,
                _ => false
            };
            if (!loopsBack) return false;

            header = cond;
            return true;
        }

        /// <summary>
        /// <c>Do … Loop While/Until</c> and the condition-less <c>Do … Loop</c>:
        /// <c>while (true) { body; condition-instructions; if (…) break; }</c>.
        ///
        /// <para><b>Why not <c>do { … } while (c)</c>.</b> The condition's instructions live in
        /// the header block — its temps are declared where they are computed — and inside a
        /// <c>do</c> body they would be block-scoped <c>const</c>s the <c>while (c)</c> clause
        /// cannot see. Running them at the END of a <c>while (true)</c> body keeps them in scope
        /// and re-evaluates them after every iteration, which is what post-test means.</para>
        ///
        /// <para>The body's own terminator is the branch to the header; it is pushed as a
        /// pending merge so that branch emits nothing and control simply falls into the
        /// condition. <c>Exit Do</c> branches to the <c>.end</c> block, which is on
        /// <see cref="_loopEnds"/> and so becomes <c>break</c>. A <c>Continue Do</c> also branches
        /// to the header; it leaves a labelled block around the body instead of being a JS
        /// <c>continue</c>, which would skip the condition (<see cref="OpenContinueBlock"/>).</para>
        /// </summary>
        private void EmitPostTestLoop(BasicBlock body, BasicBlock header)
        {
            _emitted.Add(body);
            _emitted.Add(header);

            BasicBlock end;
            IRConditionalBranch exitCond = null;
            var leaveWhenTrue = false;
            switch (header.GetTerminator())
            {
                case IRConditionalBranch cond:
                    (_, end, leaveWhenTrue) = ResolveLoopArms(header, cond);
                    exitCond = cond;
                    break;

                case IRBranch:
                    // `Do … Loop` with no condition: the header is a bare back-edge and the
                    // only way out is Exit Do. Its .end still exists and carries the continuation.
                    end = FindSibling(header, "end");
                    break;

                default:
                    throw NotYet("a post-test loop header with neither a conditional nor an unconditional back-edge");
            }

            Line($"{LoopLabelPrefix(header)}while (true) {{");
            _indentLevel++;

            // ADR-0014: this iteration's captured locals, copied forward from their carriers, and the
            // try the rest of the body runs in (A1).
            OpenIteration(body);

            _loopEnds.Push(end);
            _pendingMerges.Push(header);

            var labelled = OpenContinueBlock(header);

            EmitInstructions(body);
            switch (body.GetTerminator())
            {
                case IRConditionalBranch cond: EmitConditional(cond); break;
                case IRBranch br: EmitBranch(br); break;
                case IRSwitch sw: EmitSelectCase(sw); break;
            }

            if (labelled) CloseContinueBlock();

            _pendingMerges.Pop();

            // ADR-0014 A1: the finally that writes the carriers, before the condition's instructions.
            CloseIteration(body);

            // Header instructions first, THEN the test — see EmitLoop for why the order matters.
            EmitInstructions(header);
            if (exitCond != null)
            {
                RecordMapping(exitCond.SourceLine);
                Line(ExitTest(exitCond, leaveWhenTrue));
            }

            _loopEnds.Pop();

            _indentLevel--;
            Line("}");

            EmitStructured(end);
        }

        private void EmitConditional(IRConditionalBranch cond)
        {
            var merge = FindMergeBlock(cond.TrueTarget);
            // ⛔ An ElseIf's nested conditional resolves to the OUTER If's end (see FindMergeBlock),
            // which that If already owns. Emitting it here put it inside the outer `else`, so the
            // code after an ElseIf chain was lost on the Then path — MEASURED, and a For loop whose
            // body ended with such a chain lost its increment and never terminated.
            if (merge != null && _pendingMerges.Contains(merge)) merge = null;
            if (merge != null) _pendingMerges.Push(merge);

            Line($"if ({Expr(cond.Condition)}) {{");
            _indentLevel++;
            EmitStructured(cond.TrueTarget);
            _indentLevel--;

            // No `else` when the false path IS the merge point — that is a bare `If … End If`.
            if (cond.FalseTarget != null && cond.FalseTarget != merge)
            {
                Line("} else {");
                _indentLevel++;
                EmitStructured(cond.FalseTarget);
                _indentLevel--;
            }

            Line("}");

            if (merge != null)
            {
                _pendingMerges.Pop();
                EmitStructured(merge);
            }
        }

        /// <summary>
        /// <c>Select Case</c> lowers to an if/else-if chain over a subject temp — never a JS
        /// <c>switch</c>. JavaScript's switch has no <c>when</c> guard syntax, and ranges,
        /// comparisons, type/or/tuple patterns have no <c>case</c> form either; only bare
        /// constants could map, so one chain is both simpler and correct for every arm.
        /// </summary>
        private void EmitSelectCase(IRSwitch sw)
        {
            var subject = $"_sel{_selectCount++}";
            Line($"const {subject} = {Expr(sw.Value)};");

            // ⛔ The pattern variables are `const`s ahead of the chain, so they get a block of
            // their own: two clauses binding the same name (`Case k When k > 3` … `Case k When
            // k > 0`), or two sibling Selects that each bind `k`, otherwise declare it twice in
            // one scope and node refuses the whole program. Every binding aliases the subject,
            // so one declaration per name is exact. The code after the Select stays outside.
            Line("{");
            _indentLevel++;
            var boundBefore = _selectBindings;
            _selectBindings = new HashSet<string>(StringComparer.Ordinal);

            // Arms are grouped by TARGET BLOCK IDENTITY: `Case 1, 2, 3` produces three
            // separate Cases entries all pointing at ONE block, and emitting one arm each
            // would duplicate the body three times.
            var arms = new List<(BasicBlock Target, List<string> Tests)>();

            void AddTest(BasicBlock target, string test)
            {
                foreach (var arm in arms)
                {
                    if (arm.Target == target) { arm.Tests.Add(test); return; }
                }
                arms.Add((target, new List<string> { test }));
            }

            foreach (var (caseValue, target) in sw.Cases ?? new List<(IRValue, BasicBlock)>())
                AddTest(target, CaseEqualityTest(subject, sw.Value, caseValue));

            foreach (var pattern in sw.PatternCases ?? new List<IRPatternCase>())
                AddTest(pattern.Target, PatternTest(subject, sw.Value, pattern));

            var first = true;
            foreach (var (target, tests) in arms)
            {
                // "} else if", not "}} else if": this is a nested string INSIDE the
                // interpolation hole, so brace-doubling does not apply and would emit two.
                Line($"{(first ? "if" : "} else if")} ({string.Join(" || ", tests)}) {{");
                first = false;
                _indentLevel++;
                _pendingMerges.Push(sw.EndBlock);
                EmitStructured(target);
                _pendingMerges.Pop();
                _indentLevel--;
            }

            // DefaultTarget is always non-null — IRBuilder creates `switch{N}.default` even
            // with no `Case Else` and branches it straight to `.end`. Emitting it as a real
            // `else` is therefore safe and costs one empty block at worst.
            if (arms.Count > 0)
            {
                Line("} else {");
                _indentLevel++;
                _pendingMerges.Push(sw.EndBlock);
                EmitStructured(sw.DefaultTarget);
                _pendingMerges.Pop();
                _indentLevel--;
                Line("}");
            }
            else
            {
                EmitStructured(sw.DefaultTarget);
            }

            _selectBindings = boundBefore;
            _indentLevel--;
            Line("}");

            EmitStructured(sw.EndBlock);
        }

        /// <summary>The pattern-variable names already declared in the Select being emitted.</summary>
        private HashSet<string> _selectBindings;

        /// <summary>
        /// Numbers the <c>_selN</c> subject temps of the function being emitted: counts every
        /// Select, never goes down, reset per function. ⛔ It was a nesting DEPTH, decremented
        /// before the code after the Select was emitted, so two SIBLING Selects in one function
        /// both declared <c>const _sel0</c> in the same scope — MEASURED: node refused the whole
        /// program ("Identifier '_sel0' has already been declared"), and nothing ran.
        /// </summary>
        private int _selectCount;

        /// <summary>
        /// The JS test for one pattern arm. Every operand goes through
        /// <see cref="ExprInline"/>: a <c>When</c> guard's tree was built with emission
        /// suppressed and exists in no block, so a by-name reference would be undefined.
        /// </summary>
        private string PatternTest(string subject, IRValue subjectValue, IRPatternCase pattern)
        {
            string RangeBound(CompareKind kind, string op, IRValue bound) => IsLateBoundComparison(subjectValue, bound)
                ? LateBoundCompareText(kind, subject, ExprInline(bound))
                : $"{subject} {op} {ExprInline(bound)}";

            string test;
            switch (pattern)
            {
                case IRConstantPatternCase c:
                    test = CaseEqualityTest(subject, subjectValue, c.Value);
                    break;

                // Inclusive at both ends, matching `Case 1 To 10`. Each bound is late-bound on its
                // own when it or the subject is Object (#215), as the C# backend decides it.
                case IRRangePatternCase r:
                    test = $"({RangeBound(CompareKind.Ge, ">=", r.LowerBound)} && {RangeBound(CompareKind.Le, "<=", r.UpperBound)})";
                    break;

                // #215: `Case Is op x` with an Object subject or operand is VB's late-bound comparison.
                case IRComparisonPatternCase cmp when IsLateBoundComparison(subjectValue, cmp.CompareValue):
                    test = LateBoundCompareText(cmp.Operator, subject, ExprInline(cmp.CompareValue));
                    break;

                // Operator is a raw STRING from the parser, not an enum.
                // `Case Is = x` / `Case Is <> x` on a String is VB's String equality (#206).
                case IRComparisonPatternCase cmp when cmp.Operator is "=" or "<>":
                    test = $"{NothingAsEmpty(subjectValue, cmp.CompareValue, subject)} {ComparisonPatternOperator(cmp.Operator)} "
                        + NothingAsEmpty(cmp.CompareValue, subjectValue, ExprInline(cmp.CompareValue));
                    break;

                case IRComparisonPatternCase cmp:
                    test = $"{subject} {ComparisonPatternOperator(cmp.Operator)} {ExprInline(cmp.CompareValue)}";
                    break;

                // `Case Nothing` is VB's `subject = Nothing`, so on a String it is the String
                // equality with Nothing (#206), which "" meets too. `Case Is Nothing` is reference
                // identity (ADR-0011) and stays the null test. On an Object subject it is the
                // late-bound `subject = Nothing` (#215), which an Object holding 0, "" or False meets.
                case IRNothingPatternCase n when !n.WrittenWithIs && IsLateBoundComparison(subjectValue, null):
                    test = LateBoundCompareText(CompareKind.Eq, subject, "null");
                    break;

                case IRNothingPatternCase n when !n.WrittenWithIs
                        && IRCompare.IsStringEquality(subjectValue, new IRConstant(null, null)):
                    test = CaseEqualityTest(subject, subjectValue, new IRConstant(null, null));
                    break;

                case IRNothingPatternCase:
                    test = NullTest(subject);
                    break;

                case IROrPatternCase or:
                    test = "(" + string.Join(" || ",
                        or.Alternatives.ConvertAll(a => PatternTest(subject, subjectValue, a))) + ")";
                    break;

                // A bare binding matches anything and binds the subject to a name.
                case IRBindingPatternCase:
                    test = "true";
                    break;

                default:
                    throw NotYet($"Select Case pattern {pattern.GetType().Name}");
            }

            if (!string.IsNullOrEmpty(pattern.BindingVariable)
                && (_selectBindings == null || _selectBindings.Add(pattern.BindingVariable)))
                Line($"const {SanitizeName(pattern.BindingVariable)} = {subject};");

            // `Case <pattern> When <guard>` — the guard narrows the arm further.
            if (pattern.WhenGuard != null)
                test = $"({test} && {ExprInline(pattern.WhenGuard)})";

            return test;
        }

        /// <summary>
        /// <c>Case value</c>: the subject (bound to <paramref name="subject"/>) <c>===</c> the
        /// value, each side through <see cref="NothingAsEmpty"/> so a String Select Case answers
        /// what a String <c>=</c> answers. With an Object on either side it is VB's late-bound
        /// <c>=</c> instead (#215, <see cref="IsLateBoundComparison"/>), as a statement's is.
        /// </summary>
        private string CaseEqualityTest(string subject, IRValue subjectValue, IRValue caseValue) =>
            IsLateBoundComparison(subjectValue, caseValue)
                ? LateBoundCompareText(CompareKind.Eq, subject, ExprInline(caseValue))
                : $"{NothingAsEmpty(subjectValue, caseValue, subject)} === {NothingAsEmpty(caseValue, subjectValue, ExprInline(caseValue))}";

        private static string ComparisonPatternOperator(string op)
        {
            switch (op)
            {
                case ">": return ">";
                case "<": return "<";
                case ">=": return ">=";
                case "<=": return "<=";
                case "=": return "===";
                case "<>": return "!==";
                default:
                    throw NotYet($"Select Case comparison operator '{op}'");
            }
        }

        /// <summary>
        /// An unconditional branch is one of three things, and only IDENTITY tells them apart:
        /// a loop exit (<c>break</c>), a merge an enclosing construct owns (emit nothing), or
        /// an ordinary fall-through (emit the target here).
        ///
        /// <para>⛔ Never key this on the <c>.end</c> NAME: two sibling loops both produce
        /// `.end` blocks, and a name test would turn a jump out of one into a `break` of the
        /// other.</para>
        /// </summary>
        private void EmitBranch(IRBranch br)
        {
            if (br.Target == null) return;
            var loop = br.LeavesInnerLoop ? " " + LoopLabel(br.Target) : "";

            // Continue. First: every test below reads its target as an ordinary iteration's end.
            if (br.IsLoopContinue)
            {
                // `continue` re-enters a for-of, or a pre-test loop at its condition. A counted
                // For's step and a post-test condition are the last text IN the braces, so those
                // leave the labelled block in front of them instead.
                var rest = _pendingMerges.Contains(br.Target);
                Line(rest ? $"break {ContinueLabel(br.Target)};" : $"continue{loop};");
                return;
            }

            // For Each: fall-through and Exit For are the same branch to the same block.
            // IRBranch.IsLoopExit (chip task_4cc381f1) is the ONLY thing that tells them apart
            // — the end of an iteration emits nothing, a real exit is `break`.
            //
            // ⛔ Not position. This used to guess "inside a conditional arm ⇒ exit", which
            // called a bare `Exit For` as the body's last statement undecidable and lowered it
            // as fall-through — every element printed. The flag is set at the one place the
            // distinction still exists (Visit(ExitStatementNode)), and the optimized-IR tests
            // pin that the shipping passes carry it through.
            if (_forEachEnds.Contains(br.Target))
            {
                if (br.IsLoopExit) Line($"break{loop};");
                return;
            }

            if (_loopEnds.Contains(br.Target))
            {
                Line($"break{loop};");
                return;
            }

            if (_pendingMerges.Contains(br.Target)) return;

            EmitStructured(br.Target);
        }

        /// <summary>
        /// Not the emission driver — <see cref="EmitStructured"/> is. Kept because
        /// <see cref="IIRVisitor"/> requires it.
        /// </summary>
        public void Visit(BasicBlock block) => EmitInstructions(block);

        /// <summary>
        /// A constant reached as an INSTRUCTION — which happens only on optimized IR.
        ///
        /// <para><b>This threw until Phase 5, and it was right to.</b> On IRBuilder output a
        /// constant is operand-only and never an entry in <c>block.Instructions</c>, so
        /// arriving here meant an enclosing node had forgotten to render it. Then
        /// ConstantFoldingPass turned <c>2 + 3 * 4</c> into an <c>IRConstant</c> and PUT IT IN
        /// the instruction list, and every shipping route runs that pass unconditionally.</para>
        ///
        /// <para><b>Emitting nothing is correct here, and this is the one place in this file
        /// where that is true</b> — the surrounding rule against silencing a Visit exists
        /// because a no-op usually hides a dropped side effect. Two facts make this node the
        /// exception, and BOTH matter:</para>
        ///
        /// <para>1. <see cref="Expr"/> renders a constant INLINE unconditionally — its
        /// <c>IRConstant</c> arm returns the literal without ever consulting
        /// <c>_boundNames</c>, unlike every other value-producing node. So no consumer can
        /// ever refer to a constant by name, and a binding would be a declaration nobody
        /// reads.</para>
        ///
        /// <para>2. The name is <c>$"const_{value}"</c> — derived from the VALUE, so it is
        /// neither unique nor stable through <see cref="SanitizeName"/>: three folded
        /// <c>True</c>s all want <c>const_True</c>, and <c>-5</c> and <c>5</c> both sanitize
        /// to <c>const_5</c>. Binding therefore emits duplicate <c>const</c> declarations,
        /// which is a SyntaxError that stops the whole module parsing.</para>
        ///
        /// <para>⚠ This shipped briefly as a binding, and <c>If x &gt; 0 And y &gt; 0</c> was
        /// enough to produce <c>const const_True</c> three times over. Pinned by
        /// JavaScriptOptimizedExecutionTests.</para>
        /// </summary>
        public void Visit(IRConstant constant) { }
        public void Visit(IRVariable variable) => throw NotYet(nameof(IRVariable));
        // Value-producing instructions declare their result, and every later reference is by
        // name (see Expr). `const` because the IR is SSA — each temp is assigned exactly once,
        // so a rebind would be a bug worth having the JS engine catch.
        public void Visit(IRBinaryOp binaryOp) => Bind(binaryOp, BinaryExpr(binaryOp));

        public void Visit(IRUnaryOp unaryOp) => Bind(unaryOp, UnaryExpr(unaryOp));
        // VariableRef, not SanitizeName: an assignment whose target is an unqualified class
        // member must become `this.X = …`, or it writes a fresh global instead.
        public void Visit(IRAssignment assignment) =>
            Line($"{VariableRef(assignment.Target)} = {Expr(assignment.Value)};");
        // A load produces no statement — Expr renders it at the use site.
        public void Visit(IRLoad load) { }

        public void Visit(IRStore store)
        {
            // Task 24a. An array-typed local with an initializer lowers to IRAlloca `a_addr` +
            // IRStore(value, a_addr) (IRBuilder.Visit(VariableDeclarationNode): `needsMemory =
            // varType.Kind == TypeKind.Array` :643, the alloca :647, the store :671). The alloca is
            // a memory-model artefact this backend has no counterpart for (`Visit(IRAlloca)` is
            // already a no-op), and rendering the address threw
            // NotYet("IRAlloca (as an expression)") before any JS existed.
            //
            // ⛔ SKIPPING THE STORE IS SAFE, BUT NOT FOR THE REASON IT IS TEMPTING TO GIVE. It is
            // NOT true that "an IRAssignment always follows because TryRenameToVariable never
            // renames an IRArrayAlloc". The alloca+store pair is emitted for EVERY array-typed
            // local, while the IRAssignment is emitted ONLY when that rename DECLINES (:683-687)
            // — and it ACCEPTS any non-foreign IRCall/IRAwait (:243-250). The node list is not
            // what protects this.
            //
            // What holds today is narrower and more fragile: no array-typed local can currently
            // HAVE an IRCall/IRAwait initializer, because the FRONT END refuses every way of
            // producing one. MEASURED on this compiler, JS target: a user Function cannot declare
            // an array return type in either spelling (`As Integer()` and `As Integer[]` are both
            // parse errors), `Dim a() As Byte = Convert.FromBase64String(...)` is refused with
            // "Cannot assign value of type 'Object'", and `s.Split(",")` is parsed as an ARRAY
            // INDEX ("Array index must be an integer type"). So the rename never fires for this
            // shape — by front-end gap, not by design.
            //
            // ⚠ THEREFORE: if array return types or the `.Split` parse are ever fixed, this skip
            // must be RE-DERIVED, not assumed. The value would then reach `a` through Bind's
            // declared-local arm (:1552) binding the renamed value, with IsUsed true via
            // IROperandWalker's IRStore arm (IROperandWalker.cs:72-75) — that is the path to
            // re-verify. Do not widen this skip on the strength of the node list above.
            //
            // The C# backend renders the alloca as its variable and lives with a duplicate
            // assignment; skipping the store is the choice that does not depend on WHERE this
            // backend declares the local.
            if (store.Address is IRAlloca) return;

            // #207: an array element WRITE is bounds-checked — a plain `a[5] = v` silently GREW the
            // array. Every level but the last is a checked read; the value is rendered after the
            // receiver and index, so it is evaluated before the check throws, as .NET's stelem does.
            if (store.Address is IRGetElementPtr gep && IsArrayElement(gep))
            {
                var receiver = Expr(gep.BasePointer);
                for (var level = 0; level < gep.Indices.Count - 1; level++)
                    receiver = $"{RequireElementHelper(ElementCheck.ArrayGet, ArrayGetHelperName)}({receiver}, {Expr(gep.Indices[level])})";
                var last = Expr(gep.Indices[gep.Indices.Count - 1]);
                Line($"{RequireElementHelper(ElementCheck.ArraySet, ArraySetHelperName)}({receiver}, {last}, {Expr(store.Value)});");
                return;
            }

            // The destination is an L-VALUE expression, not a previously-bound temp.
            var target = Expr(store.Address);
            var value = Expr(store.Value);

            // `Dim a[] As Integer = {1, 2}` stores the literal into the local's `a_addr` slot AND
            // renames the literal to `a` — the store would read `a = a;`. Skip it.
            if (store.Address is IRAlloca && target == value) return;

            Line($"{target} = {value};");
        }

        /// <summary>
        /// ⛔ Indices NEST as <c>[i][j]</c>. Joining them <c>[i, j]</c> — what the C# backend
        /// emits for its own target — is VALID JavaScript: the comma operator discards every
        /// index but the last and evaluates to <c>a[j]</c>. No syntax error, no exception, just
        /// a silently wrong element.
        /// </summary>
        private string ElementAccess(IRGetElementPtr gep)
        {
            var sb = new StringBuilder(Expr(gep.BasePointer));
            foreach (var index in gep.Indices ?? new List<IRValue>())
                sb.Append('[').Append(Expr(index)).Append(']');
            return sb.ToString();
        }
        public void Visit(IRCall call)
        {
            // DEFENCE IN DEPTH — do not delete this now that BL7002 checks declarations.
            // ByRefArguments has a second source the declaration walk cannot see: a resolved
            // .NET target carries ref/out in its descriptor (IRBuilder.cs:3585), so no
            // BasicLang parameter is marked IsByRef and JsCapabilityChecker finds nothing.
            // Until BL7007 rejects .NET types outright, this is the only thing between such
            // a call and a by-value emit that silently discards the write-back.
            if (call.ByRefArguments != null && call.ByRefArguments.Contains(true))
                throw JsCapabilityChecker.ByRefArgumentRejection(call.FunctionName);

            if (TryEventCall(call, out var eventStatement))
            {
                Line(eventStatement);
                return;
            }

            var invocationText = CallExpr(call);
            if (IsUsed(call)) Bind(call, invocationText);
            else Line($"{invocationText};");
        }

        /// <summary>
        /// The three event statements, which IRBuilder lowers to CALLS by convention:
        /// <c>AddHandler e, h</c> → <c>Delegate.Combine(e, h)</c>, <c>RemoveHandler</c> →
        /// <c>Delegate.Remove</c>, <c>RaiseEvent X(args)</c> → <c>raise_X(args)</c>. An event
        /// is a list of handlers on the instance (see EmitClass), so these are a push, a removal
        /// and a loop. MEASURED before: the whole class was refused, and had it
        /// not been, <c>raise_X</c> would have been a call to nothing.
        ///
        /// <para><c>raise_X</c> is honoured only for an event of the class being emitted, so a
        /// user function that happens to be called <c>raise_Foo</c> is left alone.</para>
        /// </summary>
        private bool TryEventCall(IRCall call, out string statement)
        {
            statement = null;
            var name = call.FunctionName ?? string.Empty;
            var args = call.Arguments ?? new List<IRValue>();

            if (name == "Delegate.Combine" && args.Count == 2)
            {
                statement = $"{Expr(args[0])}.push({Expr(args[1])});";
                return true;
            }

            if (name == "Delegate.Remove" && args.Count == 2)
            {
                statement = $"__blRemoveHandler({Expr(args[0])}, {Expr(args[1])});";
                return true;
            }

            const string raisePrefix = "raise_";
            if (name.StartsWith(raisePrefix, StringComparison.Ordinal) &&
                _currentClassEvents.TryGetValue(name.Substring(raisePrefix.Length), out var evt))
            {
                var rendered = string.Join(", ", args.ConvertAll(Expr));
                statement = $"for (const h of [...this.{SanitizeName(evt.Name)}]) h({rendered});";
                return true;
            }

            return false;
        }

        /// <summary>A callee that needs no parentheses in front of an argument list: a name, or a
        /// dotted chain of names (<c>t2</c>, <c>this.Callback</c>, <c>Registry.Hook</c>).</summary>
        private static readonly System.Text.RegularExpressions.Regex SimpleCalleeText =
            new(@"^[A-Za-z_$][A-Za-z0-9_$]*(\.[A-Za-z_$][A-Za-z0-9_$]*)*$",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>Renders a call WITHOUT emitting it, for inline use.</summary>
        private string CallExpr(IRCall call)
        {
            var rendered = call.Arguments.ConvertAll(Expr);

            // ADR-0010 D8: a call through a delegate VALUE invokes that value, rendered like any
            // other operand — as IRCall.CalleeValue documents — and never its FunctionName, which
            // is only the value's IR name. ⛔ A delegate-typed field read bare (#188) is named
            // after the FIELD, and CallTarget spells a bare name unqualified: `Callback()`,
            // "Callback is not defined", where the value is `this.Callback`. Anything that is not
            // a plain name or member chain (an inline arrow function, above all) is parenthesised,
            // or `(x) => {…}(5)` would not even parse.
            if (call.CalleeValue != null)
            {
                var callee = Expr(call.CalleeValue);
                if (!SimpleCalleeText.IsMatch(callee)) callee = $"({callee})";
                return $"{callee}({string.Join(", ", rendered)})";
            }

            // A type keyword's Shared member (`String.Format(...)`, `Integer.Parse(s)`): the prelude
            // helper for its row. A keyword member outside the table is refused, never emitted as a
            // member of JavaScript's own String/Number.
            if (PrimitiveStaticSurface.IsKeywordReceiver(call.FunctionName, out _, out _))
            {
                return JsPrimitiveStatics.TryLowerCall(call.FunctionName, call.Arguments, rendered, out var primitive)
                    ? primitive
                    : throw NoLowering(call.FunctionName);
            }

            // String builtins arrive as a BARE FunctionName, which CallTarget would pass
            // straight through as if it were a user function — emitting `Len(s)`, a call to
            // something that exists nowhere in JavaScript. They also cannot be expressed as a
            // renamed callee, since `Len(s)` becomes the MEMBER expression `s.length`, so they
            // are rendered whole here.
            if (TryTextCall(call, rendered, out var text))
                return text;

            if (TryVbConversion(call, rendered, out var converted))
                return converted;

            // ReDim's value (IRBuilder.ArrayResizeIntrinsic: array, count, preserve). Plain ReDim
            // is a fresh filled array, as a Dim is (see ArrayInitializer on why .fill matters);
            // Preserve copies what still fits, via a one-shot arrow so the array and the count
            // are each evaluated once and a Nothing array reads as empty.
            if (call.FunctionName == IRBuilder.ArrayResizeIntrinsic && rendered.Count == 3)
            {
                var element = TypeMapper.GetDefaultValue(call.Type?.ElementType);
                return call.Arguments[2] is IRConstant { Value: true }
                    ? $"((a, n) => Array.from({{ length: n }}, (_, i) => a != null && i < a.length ? a[i] : {element}))({rendered[0]}, {rendered[1]})"
                    : $"new Array({rendered[1]}).fill({element})";
            }

            // #228: a sized Dim's storage in a loop body (IRBuilder.SizedArrayDimIntrinsic) — the
            // local's own declaration initializer, re-run where the statement runs.
            if (call.FunctionName == IRBuilder.SizedArrayDimIntrinsic && rendered.Count == 0)
                return LocalInitializer(call.Type);

            if (TryStringBuiltin(call.FunctionName, rendered, out var builtin))
                return builtin;

            if (TryStdLib(call.FunctionName, rendered, out var stdlib))
                return stdlib;

            return $"{CallTarget(call.FunctionName)}({string.Join(", ", rendered)})";
        }

        /// <summary>
        /// <c>CStr(x)</c>, <c>Console.WriteLine(x)</c> and <c>Console.Write(x)</c>, through
        /// <see cref="TextOf"/>. <c>Console.Write</c> needs a real string: Node's
        /// <c>process.stdout.write</c> THROWS on a number or a Boolean (ERR_INVALID_ARG_TYPE),
        /// where <c>console.log</c> accepts anything.
        /// </summary>
        private bool TryTextCall(IRCall call, List<string> rendered, out string result)
        {
            result = null;
            var name = call.FunctionName;
            if (!IsTextCall(name, rendered.Count)) return false;

            var arg = call.Arguments[0];
            switch (name)
            {
                case "Console.WriteLine":
                    result = $"console.log({TextOf(arg, rendered[0], mustBeString: false, nothingIsEmpty: true)})";
                    return true;
                case "Console.Write":
                    result = $"process.stdout.write({TextOf(arg, rendered[0], mustBeString: true, nothingIsEmpty: true)})";
                    return true;
                default: // CStr — unless the program declares its own, which must win.
                    if (_userFunctionNames.Contains(name)) return false;
                    result = TextOf(arg, rendered[0], mustBeString: true);
                    return true;
            }
        }

        /// <summary>
        /// The VB conversion rules JavaScript's own coercions get wrong, keyed on the argument's
        /// SOURCE type (<c>CType(x, T)</c> lowers to these same calls — IRBuilder.ConversionBuiltinFor):
        /// <list type="bullet">
        /// <item>A Boolean converts to a number as <b>True = -1</b>, False = 0 (VB's CInt(True) is
        /// -1; <c>__blCInt(true)</c> and <c>Number(true)</c> both answered 1).</item>
        /// <item><c>CBool</c> of a String parses: "True"/"False" in any case, else a number, else it
        /// throws, as VB's InvalidCastException. <c>Boolean("False")</c> is <c>true</c> — any
        /// non-empty string is — so <c>CBool("False")</c> and <c>CBool("0")</c> printed True.</item>
        /// </list>
        /// Rendered inline (an arrow for the String parse) so no prelude scan is needed.
        /// </summary>
        private bool TryVbConversion(IRCall call, List<string> rendered, out string result)
        {
            result = null;
            if (rendered.Count != 1 || _userFunctionNames.Contains(call.FunctionName)) return false;

            var source = call.Arguments[0].Type?.Name;
            var name = call.FunctionName;
            if (string.Equals(source, "Boolean", StringComparison.OrdinalIgnoreCase)
                && (name is "CInt" or "CDbl" or "CSng" or "CShort" or "CSByte"))
            {
                result = $"({rendered[0]} ? -1 : 0)";
                return true;
            }

            // An UNSIGNED target reads True's all-bits-set at its own width (#181): VB's
            // CByte(True) is 255.
            var allBits = string.Equals(source, "Boolean", StringComparison.OrdinalIgnoreCase)
                ? name switch { "CByte" => "255", "CUShort" => "65535", "CUInt" => "4294967295", _ => null }
                : null;
            if (allBits != null)
            {
                result = $"({rendered[0]} ? {allBits} : 0)";
                return true;
            }

            if (string.Equals(source, "String", StringComparison.OrdinalIgnoreCase) && name == "CBool")
            {
                result = "((s) => { const t = String(s).trim(); const l = t.toLowerCase(); "
                         + "if (l === \"true\") return true; if (l === \"false\") return false; "
                         + "const n = Number(t); if (t === \"\" || Number.isNaN(n)) "
                         + "throw new Error(\"InvalidCastException: Conversion from string \\\"\" + s + \"\\\" to type 'Boolean' is not valid.\"); "
                         + $"return n !== 0; }})({rendered[0]})";
                return true;
            }

            return false;
        }

        public void Visit(IRReturn ret) =>
            Line(ret.Value == null ? "return;" : $"return {Expr(ret.Value)};");
        public void Visit(IRBranch branch) => throw NotYet(nameof(IRBranch));
        public void Visit(IRConditionalBranch condBranch) => throw NotYet(nameof(IRConditionalBranch));
        public void Visit(IRPhi phi) => throw NotYet(nameof(IRPhi));
        // The array was already allocated at its DECLARATION, where the size lives; this node
        // carries Size == 1 and nothing useful. The C# backend skips it for the same reason.
        public void Visit(IRAlloca alloca) { }

        // Emits nothing: the access is rendered inline by Expr, as an L-value. See the
        // IRGetElementPtr arm there for why binding it to a temp drops writes.
        public void Visit(IRGetElementPtr gep) { }
        // A numeric WIDENING cast — what IRBuilder inserts so `/` divides in floating point
        // rather than truncating its integral operands first. In JavaScript every number is
        // already an IEEE double, so the widening is a no-op and the destination simply binds
        // the operand.
        //
        // ⛔ ONLY numeric shapes. CType is genuinely unimplemented on this backend, and passing
        // an arbitrary cast through silently would convert an unsupported construct into a
        // miscompile — the exact trade this file's NotYet() exists to refuse.
        public void Visit(IRCast cast)
        {
            if (TryNumericCast(cast, out var rendered) || TryReferenceCast(cast, out rendered))
            {
                Bind(cast.Name, rendered);
                return;
            }

            throw NotYet(nameof(IRCast));
        }

        /// <summary>
        /// A cast between REFERENCES — <c>CType</c>/<c>DirectCast</c>/<c>TryCast</c> to a class, an
        /// interface or an array. There was no lowering at all ("IRCast lowering is not implemented
        /// yet"), so any program with one failed its whole build. (A cast to a primitive never gets
        /// here: IRBuilder lowers it to the matching CInt/CStr/… call.)
        /// <list type="bullet">
        /// <item>A user CLASS target is checked with <c>instanceof</c>: <c>TryCast</c> answers
        /// <c>null</c> for the wrong type, and <c>CType</c>/<c>DirectCast</c> throw VB's
        /// InvalidCastException for a non-null value of the wrong type — never pass it on to fail
        /// later somewhere else.</item>
        /// <item>An interface, an array or an <c>Extern Class</c> target is the value itself: JS has
        /// no interfaces to test, an array is already an array, and an Extern class may not exist
        /// as a constructor to test against.</item>
        /// </list>
        /// </summary>
        private bool TryReferenceCast(IRCast cast, out string rendered)
        {
            rendered = null;
            var target = cast.Type;
            if (target == null) return false;
            var isReferenceTarget = target.Kind is TypeKind.Class or TypeKind.Interface or TypeKind.Array;
            var sourceIsReference = cast.SourceType == null
                || cast.SourceType.Kind is TypeKind.Class or TypeKind.Interface or TypeKind.Array;
            if (!isReferenceTarget || !sourceIsReference) return false;

            var value = Expr(cast.Value);
            if (target.Kind == TypeKind.Class
                && _module?.Classes != null
                && _module.Classes.TryGetValue(target.Name, out var cls) && cls != null && !cls.IsExtern)
            {
                var ctor = SanitizeName(cls.Name);
                rendered = cast.IsTryCast
                    ? $"((v) => v instanceof {ctor} ? v : null)({value})"
                    : $"((v) => {{ if (v != null && !(v instanceof {ctor})) throw new Error(\"InvalidCastException: Unable to cast object to type '{cls.Name}'.\"); return v; }})({value})";
                return true;
            }

            // ⛔ A TypeOf test must TEST. Passing the value through (right for a cast to an
            // interface, which JS cannot check) would make `TypeOf x Is IShape` True for every
            // non-null object — a green build with the wrong branch taken.
            if (cast.IsTypeOfTest)
                throw new ForeignFeatureException(
                    $"BL7013: 'TypeOf … Is {target.Name}' cannot be tested on JavaScript — it has no " +
                    "interfaces (and no class to test for an Extern type), so every object would " +
                    "match. Test for a class instead, or add a method to the interface that answers.");

            rendered = value;
            return true;
        }

        /// <summary>
        /// Renders a numeric <see cref="IRCast"/>, or reports that this is not one.
        ///
        /// <para>⛔ <b>Narrowing is NOT a no-op here, and the note that used to sit above
        /// <see cref="Visit(IRCast)"/> was right to say so.</b> Every JS number is an IEEE double,
        /// so a Double reaching an Integer slot keeps its fraction unless something removes it:
        /// <c>Function Half(v As Integer) As Integer : Return v / 2</c> returned <c>3.5</c> for
        /// <c>Half(7)</c> — a wrong answer from a build that succeeded. It only looked correct
        /// for inputs whose quotient was already whole.</para>
        ///
        /// <para>⚠ It ROUNDS HALF-TO-EVEN, via the same helper <c>CInt</c> lowers to. This note
        /// used to say <c>Math.trunc</c> "matches what the C++ and MSIL backends do ... that
        /// disagrees with VB.NET's banker's rounding, which is a pre-existing decision about the
        /// whole narrowing surface and not this function's to make" — correct at the time, and
        /// that decision has since been made: the whole narrowing surface rounds, so
        /// <c>7 / 2</c> into an Integer is <b>4</b> on all four backends, not 3. VB rounds it.</para>
        ///
        /// <para>⚠ A floating→<c>Long</c> cast DOES reach this backend, although no declared
        /// position may be Long: IRBuilder inserts one on each floating operand of <c>\</c>
        /// (ADR-0005 D1). It takes the floating arm above like any other narrowing — the helper
        /// rounds without an int32 wrap, and the value never leaves an expression.</para>
        ///
        /// <para>⛔ Integral→integral is NOT handled, and a <c>| 0</c> arm for it was written here
        /// and then removed as unreachable speculation. Measured: <c>Long</c> never reaches this
        /// backend in a DECLARED position (<c>JsCapabilityChecker</c> rejects it with BL7003 — a
        /// JS number is exact only to 2^53), and <c>Function … As Short</c> returning an Integer produces NO
        /// cast, because the analyzer already types the expression <c>Short</c>. With no shape
        /// that reaches it, the arm could not be tested, so it keeps throwing — this file's
        /// <c>NotYet()</c> exists to refuse exactly that trade. (A Short return not being wrapped
        /// to 16 bits is a real defect, but it is the analyzer's, and it is not this seam's.)
        /// ⚠ That premise has one known exception, measured 2026-09-24 and refused identically
        /// before and after ADR-0005 D1: the analyzer types <c>x \ y</c> with a floating operand
        /// Long, so <c>Dim i As Integer = 7.5 \ 2</c> (or returning it As Integer) narrows
        /// Long→Integer here and is refused. Deciding that arm is its own change.</para>
        /// </summary>
        private bool TryNumericCast(IRCast cast, out string rendered)
        {
            rendered = null;
            var source = cast.SourceType;
            var target = cast.Type;
            if (target == null) return false;

            // An Optional parameter's default can be built from an UNANALYZED expression (the
            // shipped portable library's `CType(0, MessageBoxButtons)` is the measured case), so
            // the literal arrives with no type at all. A constant integral value cast to an enum
            // is still just that number on JavaScript; anything else keeps the refusal below.
            if (source == null)
            {
                if (target.Kind == TypeKind.Enum && cast.Value is IRConstant
                    { Value: int or long or short or byte or sbyte or ushort or uint or ulong })
                {
                    rendered = Expr(cast.Value);
                    return true;
                }
                return false;
            }

            // Widening to floating point, and Single↔Double: the double already holds it.
            if (target.IsFloatingPoint() && (source.IsIntegral() || source.IsFloatingPoint()))
            {
                rendered = Expr(cast.Value);
                return true;
            }

            // Enums are their underlying numeric value on JS. CType(Integer, SomeEnum) and
            // CType(SomeEnum, Integer) are therefore the value itself.
            if (target.Kind == TypeKind.Enum && (source.IsIntegral() || source.Kind == TypeKind.Enum))
            {
                rendered = Expr(cast.Value);
                return true;
            }

            if (source.Kind == TypeKind.Enum && target.IsIntegral())
            {
                rendered = Expr(cast.Value);
                return true;
            }

            if (!target.IsIntegral()) return false;

            if (source.IsFloatingPoint())
            {
                rendered = $"{CIntHelperName}({Expr(cast.Value)})";
                return true;
            }

            return false;
        }
        public void Visit(IRCompare compare) => Bind(compare, CompareExpr(compare));
        public void Visit(IRIdentityCompare identityCompare) => Bind(identityCompare, IdentityText(identityCompare, Expr));
        public void Visit(IRSwitch switchInst) => throw NotYet(nameof(IRSwitch));
        public void Visit(IRLabel label) => throw NotYet(nameof(IRLabel));
        public void Visit(IRComment comment) => throw NotYet(nameof(IRComment));
        // Task 24a. An array literal is an allocation of N slots followed by N index stores; both
        // arms are required (the renderer rebuilds operand trees). ⛔ The expression arm returns the
        // BOUND name when the alloc already appeared in block.Instructions — the M4 shape passes the
        // temp as a call argument AFTER its stores, and re-rendering it inline would allocate a
        // second, empty array.
        public void Visit(IRArrayAlloc arrayAlloc) => Bind(arrayAlloc, ArrayAlloc(arrayAlloc));

        public void Visit(IRArrayStore arrayStore) =>
            Line($"{Expr(arrayStore.Array)}[{Expr(arrayStore.Index)}] = {Expr(arrayStore.Value)};");

        private static string ArrayAlloc(IRArrayAlloc a) => $"new Array({a.Size})";
        // `await` binds tighter than most operators but not all, so the operand is
        // parenthesised — `await a + b` would await only `a`.
        private string AwaitExpr(IRAwait a) => $"await {Receiver(Expr(a.Expression))}";

        public void Visit(IRAwait awaitInst) => EmitValueOrStatement(awaitInst, AwaitExpr(awaitInst));
        public void Visit(IRYield yieldInst) =>
            Line(yieldInst.Value == null ? "yield;" : $"yield {Expr(yieldInst.Value)};");
        // Each of these is emitted into block.Instructions AND handed back as the expression
        // result, so the statement and expression arms must agree: bind when something reads
        // the value, otherwise emit it as a bare statement so side effects still happen.
        public void Visit(IRNewObject newObj) => EmitValueOrStatement(newObj, NewObject(newObj));
        public void Visit(IRInstanceMethodCall methodCall) => EmitValueOrStatement(methodCall, InstanceCall(methodCall));
        public void Visit(IRBaseMethodCall baseCall) => EmitValueOrStatement(baseCall, BaseCall(baseCall));

        private string NewObject(IRNewObject n)
        {
            // ByRef re-checked from the construction's own flags (#144), as InstanceCall does —
            // defence in depth behind JsCapabilityChecker's constructor-call walk. A copy-in
            // temporary (IRVariable.IsByRefCopyIn) is passed by value, which is VB's meaning for it.
            if (JsCapabilityChecker.PassesStorageByRef(n.Arguments, n.ByRefArguments))
                throw JsCapabilityChecker.ByRefArgumentRejection("New " + n.ClassName);

            // ⛔ THE FOURTH `::` SITE, and the one it is easiest to forget. ForeignFeatureChecker's
            // IRNewObject arm used to refuse every `::` class name; it now steps aside for this
            // backend, so this is what stops `New std::mutex()` emitting `new stdmutex()` — a
            // ReferenceError in the browser from a build that reported success. It also makes
            // `New ::Chart(ctx)` work, which is the same passthrough the call sites give.
            // Checked BEFORE the collection mapping: a `::` name is raw JS and is never a
            // BasicLang List/Dictionary/HashSet.
            if (ForeignName(n.ClassName, out var foreignClass))
                return $"new {foreignClass}({string.Join(", ", n.Arguments.ConvertAll(Expr))})";

            // Collections lower to NATIVE JS types. `new List()` would be a ReferenceError —
            // there is no List in JavaScript. Array and Map are reference types, which is what
            // gives these the .NET reference semantics the spec requires, for free.
            var kind = CollectionKindOf(n.ClassName);
            if (kind != CollectionKind.None)
            {
                // ⛔ Arguments must NOT be forwarded, and must NOT be dropped either.
                // `New List(Of Integer)(64)` is a CAPACITY — `new Array(64)` would create 64
                // holes, and ignoring it silently yields an empty list. The copy form
                // `New List(Of T)(other)` is worse: `new Array(other)` is a ONE-element array.
                // Neither has a safe silent lowering, so refuse the argument forms.
                if (n.Arguments != null && n.Arguments.Count > 0)
                    throw NotYet($"New {n.ClassName}(…) with constructor arguments");

                switch (kind)
                {
                    case CollectionKind.List: return "[]";
                    case CollectionKind.Dictionary: return "new Map()";
                    case CollectionKind.Set: return "new Set()";
                }
            }

            return $"new {ClassReference(n.ClassName)}({string.Join(", ", n.Arguments.ConvertAll(Expr))})";
        }

        /// <summary>
        /// A class name as JavaScript will resolve it — in the DECLARATION's casing.
        /// BasicLang is case-insensitive and JavaScript is not, so <c>New myerror()</c> against
        /// <c>Class MyError</c> must emit <c>new MyError()</c>; the IR carries the use-site
        /// spelling. A provided exception type maps to its canonical .NET spelling, and a
        /// <c>…Exception</c> that is neither declared nor provided is refused (BL7012) rather
        /// than emitted as a name nothing defines.
        /// </summary>
        private string ClassReference(string name)
        {
            if (_module?.Classes != null && _module.Classes.TryGetValue(name, out var declared))
                return SanitizeName(declared.Name);

            // A qualified winforms/library spelling (`System.Windows.Forms.Timer`) names the
            // class the module declares under its simple name; emit THAT name, not the
            // dot-stripped SystemWindowsFormsTimer which nothing defines.
            var simple = name?.Substring(name.LastIndexOf('.') + 1);
            if (_module?.Classes != null && !string.IsNullOrEmpty(simple)
                && _module.Classes.TryGetValue(simple, out declared))
                return SanitizeName(declared.Name);

            var canonical = JsExceptionTypes.Canonical(name);
            if (canonical != null) return canonical;

            if (JsExceptionTypes.LooksLikeException(name))
                throw JsCapabilityChecker.UnknownExceptionRejection(name);

            return SanitizeName(name);
        }

        private enum CollectionKind { None, List, Dictionary, Set }

        /// <summary>
        /// Which native JS type a BasicLang collection maps to, by NAME. A generic type
        /// arrives as its base name (`List`), the arguments having erased.
        /// </summary>
        private static CollectionKind CollectionKindOf(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return CollectionKind.None;

            var bare = typeName;
            var tick = bare.IndexOf('`');
            if (tick > 0) bare = bare.Substring(0, tick);
            var paren = bare.IndexOf('(');
            if (paren > 0) bare = bare.Substring(0, paren);

            if (bare.Equals("List", StringComparison.OrdinalIgnoreCase) ||
                bare.Equals("IEnumerable", StringComparison.OrdinalIgnoreCase))
                return CollectionKind.List;
            if (bare.Equals("Dictionary", StringComparison.OrdinalIgnoreCase))
                return CollectionKind.Dictionary;
            if (bare.Equals("HashSet", StringComparison.OrdinalIgnoreCase))
                return CollectionKind.Set;

            return CollectionKind.None;
        }

        private static CollectionKind CollectionKindOf(TypeInfo type) =>
            CollectionKindOf(type?.Name);

        /// <summary>
        /// ByRef is re-checked here as in <see cref="InstanceCall"/>: IRBaseMethodCall carries its
        /// own ByRefArguments list (#265). A BasicLang ByRef declaration is refused first by
        /// BL7002's declaration walk, so this is defence in depth, never the first line.
        /// </summary>
        private string BaseCall(IRBaseMethodCall b)
        {
            if (b.ByRefArguments != null && b.ByRefArguments.Contains(true))
                throw JsCapabilityChecker.ByRefArgumentRejection("MyBase." + b.MethodName);

            var args = string.Join(", ", b.Arguments.ConvertAll(Expr));
            if (_iteratorBaseHome == null)
                return $"super.{SanitizeName(b.MethodName)}({args})";

            // Inside an iterator body (see _iteratorBaseHome): `super` is a SyntaxError there.
            return $"Object.getPrototypeOf({_iteratorBaseHome}).{SanitizeName(b.MethodName)}" +
                   $".call(this{(args.Length == 0 ? "" : ", " + args)})";
        }

        private void EmitValueOrStatement(IRValue value, string expression)
        {
            if (IsUsed(value)) Bind(value, expression);
            else Line($"{expression};");
        }
        /// <summary>
        /// Renders a variable reference, resolving an unqualified CLASS MEMBER to
        /// <c>this.X</c>.
        ///
        /// <para><b>Why this is mandatory.</b> Inside a method, <c>Count = Count + 1</c> does
        /// not produce an IRFieldAccess — IRBuilder's identifier resolution has no arm for
        /// class fields, so it yields a bare IRVariable that is neither a parameter nor a
        /// local. C# and C++ survive on implicit <c>this.</c> resolution; JavaScript does not,
        /// and an ES module is always strict, so the bare name is a ReferenceError at runtime
        /// from a build that reported success.</para>
        ///
        /// <para>Parameters and locals SHADOW members, so they are checked first — rewriting a
        /// shadowed name would silently read the wrong value.</para>
        /// </summary>
        private IRModule _module;

        private bool IsLambdaRef(IRVariable v, out IRFunction fn)
        {
            fn = null;
            if (v?.Name == null || !v.Name.StartsWith("__lambda_", StringComparison.Ordinal)) return false;
            if (_module?.Functions == null) return false;

            foreach (var f in _module.Functions)
                if (f.IsLambda && f.Name == v.Name) { fn = f; return true; }
            return false;
        }

        /// <summary>
        /// Renders a lambda INLINE as an arrow function.
        ///
        /// <para><b>Why inline is the only workable route.</b> The alternative — hoist
        /// <c>__lambda_N</c> to a top-level function and pass its captures as parameters —
        /// would need a declared free-variable list, and <c>IRFunction.CapturedVariables</c> is
        /// not one. It was ALWAYS EMPTY when this was measured (populated from a list IRBuilder
        /// never filled): a hoisted body referenced every captured variable as a FREE
        /// identifier — a ReferenceError at runtime from a build that reported success, with
        /// the non-capturing lambda tests passing while all three capture tests failed. Since
        /// task #122 it holds the lambda's capture SET, which is a name-based OVER-approximation
        /// built for the optimizer's kill rule (it includes the lambda's own locals, temps,
        /// members and globals, and some entries carry no type) — still not something a hoisted
        /// function could take as its parameter list.</para>
        ///
        /// <para>Emitted where the value is used, so JavaScript's lexical scope does the
        /// capture — and captures by REFERENCE, matching BasicLang. Passing captures as
        /// parameters would copy them, which is wrong for a lambda that writes one.</para>
        /// </summary>
        private string RenderLambda(IRFunction fn)
        {
            // Render into the main buffer, then lift the text back out. Emission is
            // line-oriented, so there is no separate "render to string" path to reuse.
            var start = _output.Length;

            var savedIndent = _indentLevel;
            var savedFunction = _currentFunction;
            var savedDeclared = _declaredNames;
            var savedPerIter = _perIter;
            var savedUsed = _usedOperandNames;
            var savedEmitted = new HashSet<BasicBlock>(_emitted);
            var savedMembers = _memberNames;
            var savedBound = new HashSet<string>(_boundNames, StringComparer.Ordinal);
            var savedSequences = new HashSet<string>(_sequenceValued, StringComparer.Ordinal);

            // ⛔ SOURCE MAP: this method renders into the shared buffer and then REWINDS it,
            // handing the text back to be re-emitted somewhere else at a different position
            // and a different indent. Any mapping recorded in between describes output lines
            // that are about to stop existing, so they are DISCARDED at the end rather than
            // re-based — re-basing would need to know where the enclosing expression finally
            // lands, which the caller decides after this returns.
            //
            // The cost is honest: no stepping INSIDE a lambda body, with the enclosing
            // statement still mapped. A wrong mapping would send the debugger to an unrelated
            // line, which is worse than an absent one.
            var savedMappings = SourceMap.Count;
            var savedGeneratedLine = _generatedLine;

            CollectUsedOperands(fn);
            _currentFunction = fn;
            _emitted.Clear();
            _boundNames.Clear();
            _sequenceValued.Clear();

            // ⛔ The ENCLOSING scope's names stay declared inside the lambda. An arrow function
            // captures by lexical scope, so an assignment to a captured local must be an
            // assignment — MEASURED with a fresh set: `Sub(x) total = total + x` emitted
            // `const total = ((total + x) | 0)` inside the arrow (IRBuilder names the result
            // after the variable), a TDZ ReferenceError, and the accumulator never changed.
            // The lambda's OWN parameters and locals still shadow: they are tracked separately
            // so a `Dim y` inside the lambda gets its own `let` even when a `y` exists outside.
            _declaredNames = new HashSet<string>(savedDeclared ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            DeclareGlobals();
            var own = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in fn.Parameters ?? new List<IRVariable>())
            {
                _declaredNames.Add(p.Name);
                own.Add(p.Name);
            }

            _indentLevel = savedIndent + 1;
            _perIter = PerIterationPlan.Build(_module, fn);
            foreach (var local in fn.LocalVariables ?? new List<IRVariable>())
            {
                if (!own.Add(local.Name)) continue;
                _declaredNames.Add(local.Name);
                DeclareLocal(local);
            }

            EmitStructured(fn.EntryBlock ?? fn.Blocks?.FirstOrDefault());

            var body = _output.ToString(start, _output.Length - start);
            _output.Length = start;

            _indentLevel = savedIndent;
            _currentFunction = savedFunction;
            _declaredNames = savedDeclared;
            _perIter = savedPerIter;
            _usedOperandNames = savedUsed;
            _memberNames = savedMembers;
            _emitted.Clear();
            foreach (var b in savedEmitted) _emitted.Add(b);
            _boundNames.Clear();
            foreach (var n in savedBound) _boundNames.Add(n);
            _sequenceValued.Clear();
            foreach (var n in savedSequences) _sequenceValued.Add(n);

            // The buffer was rewound above; drop the mappings that described it and restore
            // the line counter to match, or every subsequent mapping is shifted by the height
            // of every lambda emitted before it.
            SourceMap.TruncateTo(savedMappings);
            _generatedLine = savedGeneratedLine;

            var parameters = string.Join(", ",
                (fn.Parameters ?? new List<IRVariable>()).ConvertAll(p => SanitizeName(p.Name)));
            var closingIndent = new string(' ', savedIndent * _options.IndentSize);

            return $"({parameters}) => {{\n{body}{closingIndent}}}";
        }

        private string VariableRef(IRVariable v)
        {
            // A `::` name is raw JavaScript, emitted verbatim and never treated as a BasicLang
            // identifier. Returns BEFORE the member-name logic below on purpose: `::console` is a
            // global, and prefixing `this.` to it would be nonsense.
            //
            // ⚠ This is the site that carries `::console.log(x)` — the dotted form's `::` lives on
            // the RECEIVER, not on the method name, so CallTarget never sees it.
            if (ForeignName(v.Name, out var foreign)) return foreign;

            var name = SanitizeName(v.Name);

            if (_memberNames.Count == 0) return name;
            if (v.IsGlobal || v.IsParameter) return name;
            if (_declaredNames.Contains(v.Name)) return name;   // parameter or local shadows
            if (!_memberNames.Contains(v.Name)) return name;

            return MemberReference(v.Name, name);
        }

        /// <summary>
        /// ByRef is re-checked here because IRInstanceMethodCall carries its OWN
        /// ByRefArguments list — a separate channel from IRCall's, which the declaration walk
        /// cannot see for a resolved .NET target.
        /// </summary>
        private string InstanceCall(IRInstanceMethodCall mc)
        {
            if (mc.ByRefArguments != null && mc.ByRefArguments.Contains(true))
                throw JsCapabilityChecker.ByRefArgumentRejection(mc.MethodName);

            var args = mc.Arguments.ConvertAll(Expr);
            var receiver = Expr(mc.Object);

            // ⚠ THE FOREIGN ARM RUNS FIRST, matching the ordering rule CallTarget states: a `::`
            // name is raw JavaScript and must not be INTERPRETED by any arm below it. It used to
            // sit last, which was harmless only because a foreign receiver types
            // CollectionKind.None so both rewrites decline — a property of the TYPE TABLE, not of
            // this method, and nothing pinned it. Running the guard first makes the invariant
            // local to the code that depends on it.
            //
            // Two spellings, one arm. Usually the `::` rides on the RECEIVER (`::console` in
            // `::console.log`), already emitted verbatim by VariableRef, leaving `log` as an
            // ordinary segment; the rarer spelling puts a `::` on the method name itself. Either
            // way the member segment is the user's raw JS and skips SanitizeName, which would map
            // a method named `Me` to `this`.
            var methodIsForeign = ForeignName(mc.MethodName, out var foreignMethod);
            if (methodIsForeign || IsForeignValue(mc.Object))
            {
                var raw = methodIsForeign ? foreignMethod : mc.MethodName;
                return $"{receiver}.{raw}({string.Join(", ", args)})";
            }

            // `x.ToString()` on a primitive emitted `x.ToString()`, and a JS boolean, number or
            // string has no such method: a TypeError at run time. (A class's own ToString is
            // untouched: its receiver is not one of these types.)
            if (args.Count == 0 && string.Equals(mc.MethodName, "ToString", StringComparison.OrdinalIgnoreCase)
                && IsPrimitiveTextType(mc.Object))
                return TextOf(mc.Object, receiver, mustBeString: true);

            var kind = ReceiverKind(mc.Object);

            // Sort needs the ELEMENT TYPE, which the static rename table cannot see.
            if (kind == CollectionKind.List && string.Equals(mc.MethodName, "Sort", StringComparison.OrdinalIgnoreCase))
                return ListSort(mc, receiver, args);

            if (TryCollectionMethod(kind, mc.MethodName, receiver, args, out var collection))
                return collection;

            // The portable library uses .NET String methods (`name.ToLowerInvariant()` in
            // Color.FromName); JavaScript spells those camelCase on the string value.
            if (string.Equals(mc.Object?.Type?.Name, "String", StringComparison.OrdinalIgnoreCase))
            {
                switch (mc.MethodName.ToLowerInvariant())
                {
                    case "tolower" or "tolowerinvariant" when args.Count == 0:
                        return $"{receiver}.toLowerCase()";
                    case "toupper" or "toupperinvariant" when args.Count == 0:
                        return $"{receiver}.toUpperCase()";
                }
            }

            // #224: an ARRAY is a LINQ source too (`From x In arr`, `arr.Where(f)`), and already a JS
            // Array — but CollectionKindOf keys on the List/IEnumerable names and answers None for
            // `Integer[]`, so `arr.Where(f)` was emitted verbatim: a TypeError at run time.
            var linqSource = kind == CollectionKind.List || mc.Object?.Type?.Kind == TypeKind.Array;
            if (linqSource &&
                TryLinqMethod(mc.MethodName, receiver, args, out var linq, out var yieldsSequence))
            {
                // Record the RESULT as a sequence so the next link in the chain resolves.
                if (yieldsSequence && !string.IsNullOrEmpty(mc.Name)) _sequenceValued.Add(mc.Name);
                return linq;
            }

            // ⛔ `obj.SharedMethod()` — legal BasicLang, and it emitted `obj.Read()`, which is a
            // TypeError because a JS static does not live on the instance. It compiled clean and
            // died at run time. The call goes to the DECLARING class instead.
            //
            // ⚠ The RECEIVER IS STILL EVALUATED, because it may have side effects and VB
            // evaluates it — `Make().Shared()` must still run Make(). A bare identifier cannot
            // have any, so the common case stays clean; anything else rides a comma expression,
            // which keeps both the effect and its order. MSIL does the same thing by evaluating
            // and then popping.
            if (DeclaringClassOfStaticMethod(mc.Object?.Type?.Name, mc.MethodName) is string staticOwner)
            {
                var call = $"{SanitizeName(staticOwner)}.{SanitizeName(mc.MethodName)}({string.Join(", ", args)})";
                return Receiver(receiver) == receiver ? call : $"({receiver}, {call})";
            }

            return $"{receiver}.{SanitizeName(mc.MethodName)}({string.Join(", ", args)})";
        }

        /// <summary>
        /// The collection kind of a call receiver — by declared type, else by the side table of
        /// LINQ results. See <see cref="_sequenceValued"/> for why the type alone is not enough.
        /// </summary>
        private CollectionKind ReceiverKind(IRValue receiver)
        {
            var kind = CollectionKindOf(receiver?.Type);
            if (kind != CollectionKind.None) return kind;

            return !string.IsNullOrEmpty(receiver?.Name) && _sequenceValued.Contains(receiver.Name)
                ? CollectionKind.List
                : CollectionKind.None;
        }

        /// <summary>
        /// Lowers a LINQ operator onto a native Array method.
        ///
        /// <para><b>Deferred execution does NOT survive this.</b> .NET's <c>Where</c> returns a
        /// lazy sequence re-evaluated on each enumeration; <c>.filter</c> returns a materialised
        /// Array. So mutating the source after the call is invisible to the result here, where
        /// on .NET it would show up. This is the plan's chosen lowering and it is pinned by a
        /// test rather than left to be discovered — the alternative (generator-based lazy
        /// helpers) would break <c>.Count</c> and indexing on the result.</para>
        ///
        /// <para><paramref name="yieldsSequence"/> reports whether the RESULT is itself an
        /// Array, which is what lets <c>a.Where(f).Select(g)</c> chain.</para>
        /// </summary>
        private static bool TryLinqMethod(string method, string receiver, List<string> args,
            out string result, out bool yieldsSequence)
        {
            result = null;
            yieldsSequence = false;
            if (string.IsNullOrEmpty(method)) return false;

            switch (method.ToLowerInvariant())
            {
                case "where" when args.Count == 1:
                    yieldsSequence = true; result = $"{receiver}.filter({args[0]})"; return true;
                case "select" when args.Count == 1:
                    yieldsSequence = true; result = $"{receiver}.map({args[0]})"; return true;
                case "skip" when args.Count == 1:
                    yieldsSequence = true; result = $"{receiver}.slice({args[0]})"; return true;
                case "take" when args.Count == 1:
                    yieldsSequence = true; result = $"{receiver}.slice(0, {args[0]})"; return true;
                case "concat" when args.Count == 1:
                    yieldsSequence = true; result = $"{receiver}.concat({args[0]})"; return true;
                case "distinct" when args.Count == 0:
                    yieldsSequence = true; result = $"[...new Set({receiver})]"; return true;

                // ⚠ `.reverse()` and `.sort()` mutate IN PLACE and return the same Array.
                // `OrderBy` does not touch its source, so both copy first — without the
                // `.slice()` a sort would silently reorder the caller's list.
                case "reverse" when args.Count == 0:
                    yieldsSequence = true; result = $"{receiver}.slice().reverse()"; return true;
                case "orderby" when args.Count == 1:
                    yieldsSequence = true; result = OrderBy(receiver, args[0], descending: false); return true;
                case "orderbydescending" when args.Count == 1:
                    yieldsSequence = true; result = OrderBy(receiver, args[0], descending: true); return true;

                // Materialisers. A copy, not the same Array: `ToList` in .NET produces an
                // independent list, and handing back the receiver would alias it.
                case "tolist" when args.Count == 0:
                case "toarray" when args.Count == 0:
                    yieldsSequence = true; result = $"{receiver}.slice()"; return true;

                case "any" when args.Count == 0: result = $"({receiver}.length > 0)"; return true;
                case "any" when args.Count == 1: result = $"{receiver}.some({args[0]})"; return true;
                case "all" when args.Count == 1: result = $"{receiver}.every({args[0]})"; return true;
                case "count" when args.Count == 0: result = $"{receiver}.length"; return true;
                case "count" when args.Count == 1: result = $"{receiver}.filter({args[0]}).length"; return true;

                // Empty sums to 0 on .NET too, so the seed makes this exact rather than close.
                case "sum" when args.Count == 0:
                    result = $"{receiver}.reduce((a, b) => a + b, 0)"; return true;
                case "sum" when args.Count == 1:
                    result = $"{receiver}.map({args[0]}).reduce((a, b) => a + b, 0)"; return true;
            }

            // Everything else that LOOKS like LINQ is refused rather than approximated —
            // see LinqRejection for why these have no honest one-line lowering.
            if (JsCapabilityChecker.IsUnlowerableLinqOperator(method))
                throw JsCapabilityChecker.LinqRejection(method);

            return false;
        }

        /// <summary>
        /// A key-comparator sort. <c>.sort()</c> with no argument compares elements as STRINGS,
        /// so <c>[10, 9, 1]</c> sorts to <c>[1, 10, 9]</c> — wrong, and silently so. The
        /// relational form below orders numbers and strings alike without assuming either.
        /// </summary>
        private static string OrderBy(string receiver, string keySelector, bool descending)
        {
            var order = descending ? "kb < ka ? -1 : kb > ka ? 1 : 0" : "ka < kb ? -1 : ka > kb ? 1 : 0";
            return $"{receiver}.slice().sort((a, b) => {{ const ka = ({keySelector})(a), " +
                   $"kb = ({keySelector})(b); return {order}; }})";
        }

        /// <summary>
        /// <c>List.Sort</c>. With a comparer it is <c>Array.prototype.sort</c>'s contract exactly
        /// — negative / zero / positive — so <c>l.Sort(AddressOf Desc)</c> is <c>l.sort(Desc)</c>.
        ///
        /// <para>⛔ Without one, JavaScript's default sort is LEXICOGRAPHIC even for numbers:
        /// <c>[10, 9, 1].sort()</c> is <c>[1, 10, 9]</c>, from a build that succeeded. So a
        /// numeric element type gets a numeric comparator, <c>String</c> keeps the default, and
        /// any other element type is refused rather than silently misordered.</para>
        /// </summary>
        private string ListSort(IRInstanceMethodCall mc, string receiver, List<string> args)
        {
            if (args.Count == 1) return $"{receiver}.sort({args[0]})";
            if (args.Count != 0) throw NotYet("List.Sort with more than one argument");

            var element = mc.Object?.Type?.GenericArguments?.FirstOrDefault();
            // ⛔ `a - b` is NaN for any pair with a NaN, which Array.prototype.sort treats as
            // "equal" — an inconsistent comparator, and the NaN stayed wherever it was. MEASURED:
            // [2.5, NaN, -1, 0.5] sorted to 2.5, NaN, -1, 0.5. .NET sorts NaN FIRST.
            if (element != null && element.IsFloatingPoint())
                return $"{receiver}.sort((a, b) => a !== a ? (b !== b ? 0 : -1) : b !== b ? 1 : a - b)";
            if (element != null && element.IsNumeric()) return $"{receiver}.sort((a, b) => a - b)";
            if (element != null && element.Name.Equals("String", StringComparison.OrdinalIgnoreCase))
                return $"{receiver}.sort()";

            throw NotYet($"List.Sort() on elements of type '{element?.Name ?? "unknown"}' (no default ordering)");
        }

        /// <summary>
        /// Renames a collection method onto its native JS equivalent. Emitting the BasicLang
        /// name verbatim would call a member that does not exist — an Array has
        /// <c>push</c>, not <c>Add</c>.
        /// </summary>
        private static bool TryCollectionMethod(CollectionKind kind, string method, string receiver,
            List<string> args, out string result)
        {
            result = null;
            if (kind == CollectionKind.None || string.IsNullOrEmpty(method)) return false;

            var name = method.ToLowerInvariant();

            if (kind == CollectionKind.List)
            {
                switch (name)
                {
                    case "add" when args.Count == 1: result = $"{receiver}.push({args[0]})"; return true;
                    case "contains" when args.Count == 1: result = $"{receiver}.includes({args[0]})"; return true;
                    case "indexof" when args.Count == 1: result = $"{receiver}.indexOf({args[0]})"; return true;
                    case "removeat" when args.Count == 1: result = $"{receiver}.splice({args[0]}, 1)"; return true;
                    case "insert" when args.Count == 2: result = $"{receiver}.splice({args[0]}, 0, {args[1]})"; return true;
                    // List.ForEach(Sub(x) …) is the everyday shape a Sub lambda appears in.
                    // MEASURED before this arm: emitted verbatim, "items.ForEach is not a function".
                    case "foreach" when args.Count == 1: result = $"{receiver}.forEach({args[0]})"; return true;
                    // Array has no Clear; length = 0 empties it IN PLACE, which preserves the
                    // reference every alias holds. Assigning a fresh [] would not.
                    case "clear" when args.Count == 0: result = $"({receiver}.length = 0)"; return true;
                }
                return false;
            }

            if (kind == CollectionKind.Dictionary)
            {
                switch (name)
                {
                    case "add" when args.Count == 2: result = $"{receiver}.set({args[0]}, {args[1]})"; return true;
                    case "containskey" when args.Count == 1: result = $"{receiver}.has({args[0]})"; return true;
                    case "remove" when args.Count == 1: result = $"{receiver}.delete({args[0]})"; return true;
                    case "clear" when args.Count == 0: result = $"{receiver}.clear()"; return true;
                }
                return false;
            }

            switch (name)
            {
                case "add" when args.Count == 1: result = $"{receiver}.add({args[0]})"; return true;
                case "contains" when args.Count == 1: result = $"{receiver}.has({args[0]})"; return true;
                case "remove" when args.Count == 1: result = $"{receiver}.delete({args[0]})"; return true;
                case "clear" when args.Count == 0: result = $"{receiver}.clear()"; return true;
            }
            return false;
        }

        /// <summary>
        /// `.Length` on a BasicLang array or String, which must be renamed to JavaScript's
        /// `.length`.
        ///
        /// <para>⛔ NOT on a FOREIGN receiver. `::s.Length` is a member of a raw JavaScript
        /// object, and the hatch's whole promise is that such a name reaches the output exactly
        /// as written. MEASURED before the gate existed: <c>Console.WriteLine(::s.Length)</c>
        /// emitted <c>console.log(s.length)</c> — right by accident for a DOM string, and a
        /// silent miscompile for any foreign object with a capital-`Length` property, from a
        /// build that reported success.</para>
        ///
        /// <para>The match stays case-INSENSITIVE for ordinary receivers (as the C++ backend
        /// does): BasicLang identifiers are case-insensitive, so `x.length` on a real array is
        /// the same member as `x.Length` and must lower the same way.</para>
        /// </summary>
        private static bool IsLengthAccess(IRFieldAccess fa) =>
            string.Equals(fa?.FieldName, "Length", StringComparison.OrdinalIgnoreCase)
            && !IsForeignValue(fa.Object);

        public void Visit(IRFieldAccess fieldAccess)
        {
            // `.Length` is pure and renders inline via Expr — no statement needed.
            if (IsLengthAccess(fieldAccess)) return;

            // ⛔ FieldAccess(...), never Expr(...): once the node is used, Expr returns its
            // NAME, so binding through Expr emits `const t2 = t2;` — a self-reference and a
            // TDZ error. The renderer and the name lookup must stay separate.
            if (IsUsed(fieldAccess)) Bind(fieldAccess.Name, FieldAccess(fieldAccess));
        }

        private string FieldAccess(IRFieldAccess fa)
        {
            // `MyBase.P` on a property: the BASE's getter. `this.P` called the override itself —
            // the portable MenuStrip/StatusStrip Items getters recursed until the stack died.
            if (fa.ThroughBase)
                return $"super.{SanitizeName(fa.FieldName)}";

            // A type keyword's Shared property (`Integer.MaxValue`, `String.Empty`). ⛔ Never the bare
            // member: `String.Empty` read a property of JavaScript's String constructor, which has none,
            // and `String.Empty & "x"` printed "undefinedx" from a clean build.
            if (fa.Object is IRVariable keywordRecv && PrimitiveStaticSurface.IsTypeKeyword(keywordRecv.Name))
            {
                return PrimitiveStaticSurface.TryGet(keywordRecv.Name, fa.FieldName, out var row)
                       && JsPrimitiveStatics.TryLowerProperty(row, out var constant)
                    ? constant
                    : throw NoLowering($"{keywordRecv.Name}.{fa.FieldName}");
            }

            var receiver = Expr(fa.Object);

            // ⚠ FIRST, ahead of every rewrite below. A member of a FOREIGN object is raw
            // JavaScript and its spelling is the user's, not ours: `::el.Length` stays `.Length`
            // and `::el.Count` stays `.Count`. SanitizeName is not merely unnecessary here, it is
            // WRONG — it maps `Me` to `this`, so `::obj.Me` MEASURED as `obj.this`, a read of an
            // entirely different property from a green build.
            //
            // ForeignName still runs on the segment so an interior `::` is refused rather than
            // emitted; on an ordinary member it declines and the name goes out verbatim.
            if (IsForeignValue(fa.Object))
                return $"{receiver}.{(ForeignName(fa.FieldName, out var f) ? f : fa.FieldName)}";

            // `.Count` is spelled differently per native type, and getting it wrong is silent:
            // a Map's `.length` is `undefined`, which then propagates as NaN through
            // arithmetic rather than raising.
            if (string.Equals(fa.FieldName, "Count", StringComparison.OrdinalIgnoreCase))
            {
                switch (CollectionKindOf(fa.Object?.Type))
                {
                    case CollectionKind.List: return $"{receiver}.length";
                    case CollectionKind.Dictionary:
                    case CollectionKind.Set: return $"{receiver}.size";
                }
            }

            return $"{receiver}.{SanitizeName(fa.FieldName)}";
        }
        /// <summary>
        /// The slot a WRITE to an Overridable ReadOnly auto-property lands in, else null. VB's one
        /// such write — bare or <c>Me.</c>, in a constructor of the DECLARING class, the front
        /// end's carve-out — stores the backing field, never a setter: the property has none, and
        /// a derived class's get-only override makes <c>this.P = v</c> a TypeError in a class body
        /// (strict mode). Matched against the class being emitted only, which is where the front
        /// end admits the write.
        /// </summary>
        private string ReadOnlyAutoPropertySlot(IRFieldStore store)
        {
            if (_emittingClass == null
                || store.Object is not IRVariable { Name: var self }
                || !(string.Equals(self, "Me", StringComparison.OrdinalIgnoreCase) || self == "this"))
                return null;

            var prop = (_emittingClass.Properties ?? new List<IRProperty>())
                .FirstOrDefault(p => string.Equals(p?.Name, store.FieldName, StringComparison.OrdinalIgnoreCase));
            return prop != null && prop.IsReadOnly ? AutoPropertySlot(_emittingClass, prop) : null;
        }

        // Statement-only: it has no Name and can never be an operand.
        //
        // A member of a FOREIGN object is raw JavaScript, spelled by the user — the same rule
        // FieldAccess applies on reads (SanitizeName would turn `::obj.Me = 1` into `obj.this`).
        // Reachable since plan 2 Task 7 let a `::` member be assigned at all.
        public void Visit(IRFieldStore fieldStore)
        {
            // `MyBase.P = v` on a property: the BASE's setter, not the override.
            var receiver = fieldStore.ThroughBase ? "super" : Expr(fieldStore.Object);

            if (ReadOnlyAutoPropertySlot(fieldStore) is string slot)
            {
                Line($"{receiver}.{slot} = {Expr(fieldStore.Value)};");
                return;
            }

            var member = IsForeignValue(fieldStore.Object)
                ? (ForeignName(fieldStore.FieldName, out var foreign) ? foreign : fieldStore.FieldName)
                : SanitizeName(fieldStore.FieldName);
            Line($"{receiver}.{member} = {Expr(fieldStore.Value)};");
        }
        public void Visit(IRTupleElement tupleElement) => throw NotYet(nameof(IRTupleElement));
        /// <summary>
        /// Try / Catch / Finally, all three native in JavaScript.
        ///
        /// <para>Like IRForEach this is an INSTRUCTION carrying its own blocks, not a
        /// terminator — so the continuation lives in EndBlock and is emitted here.</para>
        ///
        /// <para>A <c>Return</c> inside the try is emitted as a plain <c>return</c>: the
        /// language guarantees the <c>finally</c> still runs, which is exactly the guarantee
        /// the C++ backend fails to provide.</para>
        /// </summary>
        public void Visit(IRTryCatch tryCatch)
        {
            Line("try {");
            _indentLevel++;
            EmitNestedBlock(tryCatch.TryBlock, tryCatch.EndBlock);
            _indentLevel--;

            var clauses = tryCatch.CatchClauses ?? new List<IRCatchClause>();
            if (clauses.Count > 0)
            {
                EmitCatchLadder(clauses, tryCatch.EndBlock);
            }
            else if (tryCatch.FinallyBlock == null)
            {
                // try with neither catch nor finally is not valid JS.
                Line("} catch (_ex) {");
                Line("    throw _ex;");
            }

            if (tryCatch.FinallyBlock != null)
            {
                Line("} finally {");
                _indentLevel++;
                EmitNestedBlock(tryCatch.FinallyBlock, tryCatch.EndBlock);
                _indentLevel--;
            }

            Line("}");

            EmitStructured(tryCatch.EndBlock);
        }

        /// <summary>
        /// The <c>Catch</c> clauses as one JS <c>catch (_ex)</c> holding an <c>instanceof</c>
        /// ladder — JavaScript has a single catch binding, and typed selection is done by hand:
        /// <code>
        ///   } catch (_ex) {
        ///       if (_ex instanceof InvalidOperationException) { const e = _ex; … }
        ///       else if (_ex instanceof ArgumentException)    { const a = _ex; … }
        ///       else { throw _ex; }
        ///   }
        /// </code>
        ///
        /// <para>⛔ <b>The binding is ALWAYS <c>_ex</c>, and the user's variable is a
        /// <c>const</c> inside its arm.</b> Two things depend on that. A bare <c>Throw</c> lowers
        /// to <c>throw _ex;</c> (Visit(IRThrow)), so the name must exist whatever the clause
        /// called its variable — before this, <c>Catch e As Exception … Throw</c> was a
        /// ReferenceError. And the typed test must run on the RAW object: a clause's variable is
        /// bound only once its arm is chosen.</para>
        ///
        /// <para><b>A single typed clause gets the same guard.</b> MEASURED: <c>Catch e As
        /// FormatException</c> around a thrown <c>ArgumentException</c> printed the clause's body
        /// and stole the exception from the correct outer handler — the over-catch that shipped.
        /// A non-matching exception is rethrown, never swallowed.</para>
        ///
        /// <para><b><c>Catch e As Exception</c> (and an untyped <c>Catch</c>) is the catch-all</b>,
        /// as <c>catch (Exception)</c> is in .NET, so it takes a native JS error too; its variable
        /// is bound through <c>Exception.Wrap</c> so <c>e.Message</c> answers for a TypeError as
        /// well. A catch-all CLOSES the ladder: clauses after it can never be selected, exactly
        /// as in .NET (where they are a compile error), so they are not emitted.</para>
        /// </summary>
        private void EmitCatchLadder(List<IRCatchClause> clauses, BasicBlock endBlock)
        {
            Line("} catch (_ex) {");
            _indentLevel++;

            var closed = false;
            for (var i = 0; i < clauses.Count; i++)
            {
                var test = CatchTest(clauses[i]);

                if (test == null)
                {
                    // The catch-all. As the FIRST clause there is no ladder at all.
                    if (i == 0)
                    {
                        EmitCatchArm(clauses[i], endBlock, catchAll: true);
                    }
                    else
                    {
                        Line("} else {");
                        _indentLevel++;
                        EmitCatchArm(clauses[i], endBlock, catchAll: true);
                        _indentLevel--;
                        Line("}");
                    }
                    closed = true;
                    break;
                }

                Line(i == 0 ? $"if ({test}) {{" : $"}} else if ({test}) {{");
                _indentLevel++;
                EmitCatchArm(clauses[i], endBlock, catchAll: false);
                _indentLevel--;
            }

            if (!closed)
            {
                Line("} else {");
                _indentLevel++;
                Line("throw _ex;");
                _indentLevel--;
                Line("}");
            }

            _indentLevel--;
        }

        private void EmitCatchArm(IRCatchClause clause, BasicBlock endBlock, bool catchAll)
        {
            if (!string.IsNullOrEmpty(clause.VariableName))
                Line($"const {SanitizeName(clause.VariableName)} = {(catchAll ? "Exception.Wrap(_ex)" : "_ex")};");

            EmitNestedBlock(clause.Block, endBlock);
        }

        /// <summary>
        /// The <c>instanceof</c> test for a clause, or null for the catch-all (untyped, or
        /// typed <c>Exception</c> — the root of every exception this backend can see).
        /// </summary>
        private string CatchTest(IRCatchClause clause)
        {
            var name = clause.ExceptionType?.Name;
            if (string.IsNullOrEmpty(name)) return null;

            var reference = ClassReference(name);
            return reference == "Exception" ? null : $"_ex instanceof {reference}";
        }

        /// <summary>
        /// Emits one arm of a try/catch/finally. The arm's blocks are also in
        /// <c>function.Blocks</c>, so they are marked emitted to stop the structured walk
        /// reaching them again, and a branch to the construct's EndBlock emits nothing —
        /// the continuation belongs to the enclosing statement, not to the arm.
        /// </summary>
        private void EmitNestedBlock(BasicBlock block, BasicBlock endBlock)
        {
            if (block == null) return;

            _emitted.Add(block);
            _pendingMerges.Push(endBlock);
            EmitInstructions(block);

            switch (block.GetTerminator())
            {
                case IRConditionalBranch cond: EmitConditional(cond); break;
                case IRBranch br: EmitBranch(br); break;
                case IRSwitch sw: EmitSelectCase(sw); break;
            }

            _pendingMerges.Pop();
        }

        public void Visit(IRThrow throwInst) =>
            Line(throwInst.Exception == null ? "throw _ex;" : $"throw {Expr(throwInst.Exception)};");
        /// <summary>
        /// <c>javascript{ … }</c> → the block's text, verbatim.
        ///
        /// <para><b>The universal escape hatch.</b> <c>::</c> is call-only — a member assignment
        /// through it dies in the SemanticAnalyzer and a <c>::</c> value cannot be stored in a
        /// local — so anything stateful (the DOM idioms above all) has to come through here.
        /// There is no type checking and no BL70xx protection inside a block; that is the
        /// deliberate bargain (spec D4), not a gap.</para>
        ///
        /// <para><b>Line by line through <see cref="Line"/>, never one Append.</b> Line() is what
        /// maintains <c>_generatedLine</c>, which every subsequent <c>RecordMapping</c> reads —
        /// bypassing it would shift the whole source map below this block by the number of lines
        /// in it, so a devtools breakpoint on any later statement would bind to the wrong
        /// <c>.bas</c> line. The block's OWN mapping is already recorded by EmitInstructions
        /// before this runs, which is what makes a breakpoint on the <c>javascript{</c> line land.</para>
        ///
        /// <para>A block tagged for another language cannot normally arrive — ForeignFeatureChecker
        /// refuses anything but <c>ownInlineLanguage</c> before generation starts — but this
        /// re-checks rather than trusting that. The generator is reachable directly (every test in
        /// this repo constructs it and calls Generate), and emitting the body of a <c>cpp{ }</c>
        /// block as JavaScript would be a silent miscompile of exactly the kind this backend
        /// refuses elsewhere.</para>
        /// </summary>
        public void Visit(IRInlineCode inlineCode)
        {
            if (!string.Equals(inlineCode.Language, "javascript", StringComparison.OrdinalIgnoreCase))
                throw new ForeignFeatureException(
                    $"The JavaScript backend does not support inline '{inlineCode.Language}' code " +
                    $"(a '{inlineCode.Language}{{ }}' passthrough block); use javascript{{ }} instead.");

            foreach (var line in (inlineCode.Code ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
                Line(line.TrimEnd());
        }
        /// <summary>
        /// <c>For Each</c> → <c>for (const v of collection)</c>.
        ///
        /// <para>Unlike every other loop this is a single INSTRUCTION, not a terminator: it
        /// carries BodyBlock and EndBlock itself, with no condition block, no increment block
        /// and no back-edge. The enclosing block continues past it, so the continuation is
        /// emitted here and EndBlock is marked emitted.</para>
        ///
        /// <para><b>Fall-through and <c>Exit For</c> are the same branch.</b> Both emit
        /// <c>IRBranch(EndBlock)</c>; <c>IRBranch.IsLoopExit</c> is what separates them, and
        /// <see cref="EmitBranch"/> reads it. (Position used to be the guess, which made a
        /// bare <c>Exit For</c> as the body's last statement undecidable — it is not any more.)</para>
        /// </summary>
        public void Visit(IRForEach forEach)
        {
            var variable = SanitizeName(forEach.VariableName);
            Line($"{LoopLabelPrefix(forEach.EndBlock)}for (const {variable} of {Expr(forEach.Collection)}) {{");
            _indentLevel++;

            var body = forEach.BodyBlock;
            if (body != null)
            {
                _emitted.Add(body);
                _forEachEnds.Push(forEach.EndBlock);

                // ADR-0014: this iteration's captured locals, copied forward from their carriers, and
                // the try the rest of the body runs in (A1).
                OpenIteration(body);

                EmitInstructions(body);
                switch (body.GetTerminator())
                {
                    case IRConditionalBranch cond: EmitConditional(cond); break;
                    case IRBranch br: EmitBranch(br); break;
                    case IRSwitch sw: EmitSelectCase(sw); break;
                }

                _forEachEnds.Pop();

                // ADR-0014 A1: the finally that writes the carriers, however the body was left.
                CloseIteration(body);
            }

            _indentLevel--;
            Line("}");

            EmitStructured(forEach.EndBlock);
        }
        // A List index is a plain subscript; a Dictionary lookup is Map.get — `d["k"]` on a
        // Map is NOT an error, it silently returns undefined, which is exactly the kind of
        // wrong-but-running output this backend refuses.
        //
        // #207: and so are `l[3]` past the end and `m.get(k)` for a missing key — both answered
        // undefined where .NET throws. A one-index List or Dictionary read goes through its checked
        // helper (see EmitElementCheckPrelude); any other shape keeps the plain spelling below.
        private string IndexerAccess(IRIndexerAccess ix)
        {
            var receiver = Expr(ix.Collection);
            var indices = (ix.Indices ?? new List<IRValue>()).ConvertAll(Expr);

            switch (CheckOf(ix))
            {
                case ElementCheck.ListGet:
                    return $"{RequireElementHelper(ElementCheck.ListGet, ListGetHelperName)}({receiver}, {indices[0]})";
                case ElementCheck.DictionaryGet:
                    return $"{RequireElementHelper(ElementCheck.DictionaryGet, DictionaryGetHelperName)}({receiver}, {indices[0]})";
            }

            if (CollectionKindOf(ix.Collection?.Type) == CollectionKind.Dictionary)
                return $"{receiver}.get({string.Join(", ", indices)})";

            var sb = new StringBuilder(receiver);
            foreach (var i in indices) sb.Append('[').Append(i).Append(']');
            return sb.ToString();
        }

        public void Visit(IRIndexerAccess indexer)
        {
            // Pure: only needs binding when something reads it.
            if (IsUsed(indexer)) Bind(indexer.Name, IndexerAccess(indexer));
        }
        public void Visit(IRIndexerStore indexerStore)
        {
            var receiver = Expr(indexerStore.Collection);
            var indices = (indexerStore.Indices ?? new List<IRValue>()).ConvertAll(Expr);
            var value = Expr(indexerStore.Value);

            if (CollectionKindOf(indexerStore.Collection?.Type) == CollectionKind.Dictionary)
            {
                Line($"{receiver}.set({string.Join(", ", indices)}, {value});");
                return;
            }

            // #207: a plain `l[5] = v` past the end silently GREW the List (holes and all).
            if (CheckOf(indexerStore) == ElementCheck.ListSet)
            {
                Line($"{RequireElementHelper(ElementCheck.ListSet, ListSetHelperName)}({receiver}, {indices[0]}, {value});");
                return;
            }

            var sb = new StringBuilder(receiver);
            foreach (var i in indices) sb.Append('[').Append(i).Append(']');
            Line($"{sb} = {value};");
        }
    }
}
