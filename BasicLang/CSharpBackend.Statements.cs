using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BasicLang.Net;
using BasicLang.Compiler.AST;
using BasicLang.Compiler.IR;
using BasicLang.Compiler.SemanticAnalysis;
using BasicLang.Compiler.StdLib;
using BasicLang.Compiler.StdLib.CSharp;
using BasicLang.Compiler.StdLib.Framework;

namespace BasicLang.Compiler.CodeGen.CSharp
{
    public partial class ImprovedCSharpCodeGenerator : IIRVisitor
    {


        // ====================================================================
        // IR Visitor Methods
        // ====================================================================

        public void Visit(IRFunction function) { }
        public void Visit(BasicBlock block) { }
        public void Visit(IRConstant constant) { }
        public void Visit(IRVariable variable) { }

        public void Visit(IRBinaryOp binaryOp)
        {
            if (!IsNamedDestination(binaryOp))
                return;

            // Use needsParens=true for sub-expressions to preserve operator precedence
            var left = ConcatOperand(binaryOp, binaryOp.Left, EmitExpression(binaryOp.Left, new HashSet<IRValue>(), needsParens: true));
            var right = EmitDivisor(binaryOp, ConcatOperand(binaryOp, binaryOp.Right, EmitExpression(binaryOp.Right, new HashSet<IRValue>(), needsParens: true)));
            var op = MapBinaryOperator(binaryOp.Operation);

            var target = GetValueName(binaryOp);
            WriteLine($"{target} = {NarrowArithmetic(binaryOp, $"{left} {op} {right}") ?? $"{left} {op} {right}"};");
        }

        public void Visit(IRUnaryOp unaryOp)
        {
            if (!IsNamedDestination(unaryOp))
                return;

            // Use needsParens=true for sub-expressions to preserve operator precedence
            var operand = EmitExpression(unaryOp.Operand, new HashSet<IRValue>(), needsParens: true);
            var op = MapUnaryOperator(unaryOp.Operation);

            var target = GetValueName(unaryOp);
            WriteLine($"{target} = {NarrowUnary(unaryOp, $"{op}{operand}") ?? $"{op}{operand}"};");
        }

        public void Visit(IRCompare compare)
        {
            if (!IsNamedDestination(compare))
                return;

            // Use needsParens=true for sub-expressions to preserve operator precedence
            var target = GetValueName(compare);
            WriteLine($"{target} = {CompareText(compare, v => EmitExpression(v, new HashSet<IRValue>(), needsParens: true))};");
        }

        /// <summary>
        /// <c>left op right</c> for <paramref name="compare"/>, the ONE spelling the statement form
        /// (<see cref="Visit(IRCompare)"/>) and the inlined form share.
        /// <para>#206: a String <c>=</c>/<c>&lt;&gt;</c> is VB's, where Nothing is <c>""</c>
        /// (<see cref="IRCompare.IsStringEquality"/>). C#'s <c>string ==</c> is already ordinal
        /// value equality, so only Nothing needs handling: <c>null == ""</c> is False in C#.</para>
        /// <para>#211: an Object operand makes it VB's late-bound comparison
        /// (<see cref="IsLateBoundComparison"/>), decided here before anything else.</para>
        /// </summary>
        private string CompareText(IRCompare compare, Func<IRValue, string> render)
        {
            if (IsLateBoundComparison(compare.Left, compare.Right))
                return LateBoundCompareText(compare.Comparison, render(compare.Left), render(compare.Right));

            var op = MapCompareOperator(compare.Comparison);
            if (compare.Comparison is not (CompareKind.Eq or CompareKind.Ne))
                return $"{render(compare.Left)} {op} {render(compare.Right)}";

            var left = NothingAsEmpty(compare.Left, compare.Right, render);
            var right = NothingAsEmpty(compare.Right, compare.Left, render);
            return $"{left} {op} {right}";
        }

        // ================================================================================
        // ⭐ LATE-BOUND COMPARISON (#211, ADR-0012). THE ONE PLACE C# decides that an `=` `<>` `<`
        // `>` `<=` `>=` with an Object operand is VB's, for a statement, a When guard and every
        // Select Case label alike. MSILBackend.IsLateBoundComparison is the same rule.
        // ================================================================================

        /// <summary>
        /// ⭐ <b>True when a comparison is VB's LATE-BOUND comparison</b> (ADR-0012): either operand
        /// is statically <c>Object</c>. BasicLang has no <c>Option Strict</c>, so <c>o = 20</c>
        /// with <c>o As Object</c> compares the VALUES, as VB without it does.
        ///
        /// <para>⛔ <b>What was wrong.</b> C#'s own operator was emitted as it stood. On
        /// <c>object</c> and a number it does not compile (CS0019: <c>If o = 20</c>,
        /// <c>o &lt; 10</c>), and a String relational <c>Case Is &lt; "m"</c> was CS8781. Where
        /// it DID compile it answered a different question: <c>object == object</c> and
        /// <c>object == string</c> are C#'s REFERENCE comparison, so two boxed 5s, or an Object
        /// holding a String built at run time and an equal String, compared unequal; <c>o =
        /// Nothing</c> was a null test, False for an Object holding 0 or <c>""</c>; and
        /// <c>Select Case o : Case 1 To 5</c> became a relational pattern that TYPE-tests, so an
        /// Object holding 3.5 answered Case Else. Each printed a wrong answer from a green
        /// build.</para>
        ///
        /// <para>⚠ <b>The <c>Nothing</c> literal does not make a comparison late-bound.</b> It is an
        /// Object-typed null constant in the IR, but in VB it has no type of its own:
        /// <c>i = Nothing</c> on an Integer keeps its Integer comparison. <c>o = Nothing</c> on an
        /// Object is late-bound because of <c>o</c>.</para>
        ///
        /// <para>⛔ <c>Is</c> / <c>IsNot</c> and <c>Case Is Nothing</c> never come here. They are
        /// reference identity (ADR-0011, <see cref="IdentityText"/> and
        /// <see cref="NothingCaseLabel"/>).</para>
        /// </summary>
        private bool IsLateBoundComparison(IRValue left, IRValue right) =>
            IsObjectComparand(left) || IsObjectComparand(right);

        /// <summary>An operand statically typed Object that is not the <c>Nothing</c> literal.</summary>
        private bool IsObjectComparand(IRValue value) =>
            value?.Type != null && MapType(value.Type) == "object" && !(value is IRConstant { Value: null });

        /// <summary>
        /// <c>left kind right</c> as VB's late-bound comparison:
        /// <c>Microsoft.VisualBasic.CompilerServices.Operators.ConditionalCompareObject*(left, right,
        /// TextCompare: false)</c> — the helpers vbc itself calls for an Object comparison in a
        /// condition, with <c>Option Compare Binary</c> (VB's default: two Strings compare
        /// ordinally). Both operands reach it as <c>object</c>, so a value boxes as its own type
        /// (<c>20</c> an Int32, <c>20.0</c> a Double) and the runtime sees what the program wrote:
        /// Integer against Double compares numerically, <c>Nothing</c> is the other operand's
        /// default, and two Objects holding class instances THROW InvalidCastException, as VB does.
        /// The VB runtime is no new dependency here (<see cref="VbConversionText"/>).
        /// </summary>
        private static string LateBoundCompareText(CompareKind kind, string left, string right)
        {
            var helper = kind switch
            {
                CompareKind.Eq => "Equal",
                CompareKind.Ne => "NotEqual",
                CompareKind.Lt => "Less",
                CompareKind.Le => "LessEqual",
                CompareKind.Gt => "Greater",
                CompareKind.Ge => "GreaterEqual",
                _ => throw new InvalidOperationException(
                    $"C#: unknown comparison '{kind}' with an Object operand. A comparison this backend "
                    + "cannot name would otherwise be emitted as text that does not compile, or "
                    + "compares something else, so it is refused here instead."),
            };
            return $"{VbOperators}.ConditionalCompareObject{helper}({left}, {right}, false)";
        }

        /// <summary>VB's late-binding operators, in the VB runtime every generated project targets.</summary>
        private const string VbOperators = "Microsoft.VisualBasic.CompilerServices.Operators";

        /// <summary>
        /// Whether a Select Case label needs VB's late-bound comparison: a value, a range bound, a
        /// <c>Case Is op</c> operand or an Or alternative compared with the subject is one
        /// (<see cref="IsLateBoundComparison"/>), or the label is <c>Case Nothing</c> on an Object
        /// subject — VB's <c>subject = Nothing</c>, which an Object holding 0, <c>""</c> or False
        /// meets. <c>Case Is Nothing</c> is reference identity (ADR-0011) and stays
        /// <c>case null</c>. A type, tuple or binding pattern is no comparison.
        /// </summary>
        private bool IsLateBoundCase(IRPatternCase pattern, IRValue subject) => pattern switch
        {
            IRConstantPatternCase constant => IsLateBoundComparison(subject, constant.Value),
            IRComparisonPatternCase comparison => IsLateBoundComparison(subject, comparison.CompareValue),
            IRRangePatternCase range => IsLateBoundComparison(subject, range.LowerBound)
                || IsLateBoundComparison(subject, range.UpperBound),
            IRNothingPatternCase nothing => !nothing.WrittenWithIs && IsLateBoundComparison(subject, null),
            IROrPatternCase or => or.Alternatives?.Any(alternative => IsLateBoundCase(alternative, subject)) == true,
            _ => false,
        };

        /// <summary>
        /// The boolean C# test that <paramref name="pattern"/> matches <paramref name="bound"/>, the
        /// label's own binding of the subject, for a label <see cref="IsLateBoundCase"/> accepts.
        /// Each comparison in it is decided pair by pair, as <see cref="CompareText"/> decides one:
        /// late-bound when <see cref="IsLateBoundComparison"/> says so, C#'s own operator otherwise.
        /// An Or alternative that is no comparison keeps its pattern, as <c>bound is pattern</c>.
        /// </summary>
        private string LateBoundCaseTest(IRPatternCase pattern, IRValue subject, string bound, IRSwitch switchInst)
        {
            string Compare(CompareKind kind, IRValue value) => IsLateBoundComparison(subject, value)
                ? LateBoundCompareText(kind, bound, EmitExpression(value))
                : $"{bound} {MapCompareOperator(kind)} {EmitExpression(value, new HashSet<IRValue>(), needsParens: true)}";

            switch (pattern)
            {
                case IRConstantPatternCase constant:
                    return Compare(CompareKind.Eq, constant.Value);

                case IRComparisonPatternCase comparison:
                    return Compare(comparison.Operator switch
                    {
                        "=" => CompareKind.Eq,
                        "<>" => CompareKind.Ne,
                        "<" => CompareKind.Lt,
                        "<=" => CompareKind.Le,
                        ">" => CompareKind.Gt,
                        ">=" => CompareKind.Ge,
                        _ => throw new InvalidOperationException(
                            $"C#: unknown Select Case comparison operator '{comparison.Operator}'. The parser "
                            + "emits =, <>, <, <=, > and >=; anything else would be compared as something "
                            + "else, so it is refused here instead."),
                    }, comparison.CompareValue);

                case IRRangePatternCase range:
                    return $"{Compare(CompareKind.Ge, range.LowerBound)} && {Compare(CompareKind.Le, range.UpperBound)}";

                case IRNothingPatternCase:
                    return LateBoundCompareText(CompareKind.Eq, bound, "null");

                case IROrPatternCase or:
                    return "(" + string.Join(" || ", or.Alternatives.Select(alternative =>
                        IsLateBoundCase(alternative, subject)
                            ? LateBoundCaseTest(alternative, subject, bound, switchInst)
                            : $"{bound} is {GetPatternExpression(alternative, switchInst)}")) + ")";

                default:
                    throw new InvalidOperationException(
                        $"C#: the Select Case pattern '{pattern?.GetType().Name}' has no late-bound test. "
                        + "IsLateBoundCase accepts only comparisons, so this is an internal error.");
            }
        }

        /// <summary>
        /// A fresh name for one late-bound Case label's binding of the subject
        /// (<c>case var _case0 when …</c>). Every label gets its own: two labels of one section
        /// that share a pattern variable are CS0128 (measured), and a nested Select Case or a
        /// lambda in a case body declaring the same one is CS0136. A local or parameter of the
        /// body that happens to be spelled the same is skipped.
        /// </summary>
        private string FreshLateBoundCaseName()
        {
            string candidate;
            do candidate = $"_case{_lateBoundCaseCount++}";
            while (_declaredIdentifiers.Contains(candidate));
            return candidate;
        }

        /// <summary>How many late-bound Case labels this file has bound (<see cref="FreshLateBoundCaseName"/>).</summary>
        private int _lateBoundCaseCount;

        /// <summary>
        /// One operand of a String equality, reading Nothing as <c>""</c> when
        /// <see cref="IRCompare.ReadsNothingAsEmpty"/> says it must: the Nothing literal is written
        /// <c>""</c>, any other operand <c>(x ?? "")</c>. Every other operand renders as it is.
        /// </summary>
        private static string NothingAsEmpty(IRValue operand, IRValue other, Func<IRValue, string> render)
        {
            if (!IRCompare.ReadsNothingAsEmpty(operand, other)) return render(operand);
            return IRIdentityCompare.IsNothing(operand) ? "\"\"" : $"({render(operand)} ?? \"\")";
        }

        /// <summary>
        /// A Case label of <paramref name="switchInst"/> on a String subject (#206). Under VB's
        /// String equality <c>""</c> and Nothing are one value, so a label that meets one of them
        /// (<see cref="IRCompare.ReadsNothingAsEmpty"/>) matches the other as well:
        /// <c>case "" or null</c>. Every other label is returned as it is.
        /// <para>⚠ Only when <see cref="WidensEmptyLabels"/>: C# refuses a case an earlier one
        /// already covers (CS8120), and VB does not.</para>
        /// </summary>
        private static string StringCaseLabel(IRSwitch switchInst, IRValue caseValue, string label) =>
            switchInst != null && IRCompare.ReadsNothingAsEmpty(switchInst.Value, caseValue) && WidensEmptyLabels(switchInst)
                ? $"{label} or {(IRIdentityCompare.IsNothing(caseValue) ? "\"\"" : "null")}"
                : label;

        /// <summary>
        /// <c>Case Nothing</c> is the value comparison <c>subject = Nothing</c>, so on a String
        /// subject it is <see cref="StringCaseLabel"/>'s <c>null or ""</c>. <c>Case Is Nothing</c>
        /// is reference identity (ADR-0011) and stays <c>null</c>.
        /// </summary>
        private static string NothingCaseLabel(IRNothingPatternCase pattern, IRSwitch switchInst) =>
            pattern.WrittenWithIs ? "null" : StringCaseLabel(switchInst, new IRConstant(null, null), "null");

        /// <summary>
        /// Whether a String Select Case may widen its <c>""</c> / Nothing labels: at most ONE of its
        /// labels meets <c>""</c> or Nothing. Two such labels (<c>Case ""</c> then
        /// <c>Case Is Nothing</c>) make the later one dead under VB's rule, and C# refuses a dead
        /// case outright (CS8120, measured), so that switch keeps its labels as they were.
        /// The later label then keeps its old answer for a Nothing subject. It does not fail to compile.
        /// </summary>
        private static bool WidensEmptyLabels(IRSwitch switchInst)
        {
            var subject = switchInst.Value;
            int Meets(IRPatternCase pattern) => pattern switch
            {
                IRNothingPatternCase => 1,
                IRConstantPatternCase constant => IRCompare.ReadsNothingAsEmpty(subject, constant.Value) ? 1 : 0,
                IROrPatternCase or => or.Alternatives?.Sum(Meets) ?? 0,
                _ => 0,
            };

            var meeting = (switchInst.Cases?.Count(c => IRCompare.ReadsNothingAsEmpty(subject, c.CaseValue)) ?? 0)
                + (switchInst.PatternCases?.Sum(Meets) ?? 0);
            return meeting <= 1;
        }

        public void Visit(IRIdentityCompare identity)
        {
            if (!IsNamedDestination(identity))
                return;

            var target = GetValueName(identity);
            WriteLine($"{target} = {IdentityText(identity, v => EmitExpression(v, new HashSet<IRValue>(), needsParens: true))};");
        }

        /// <summary>
        /// <c>Is</c> / <c>IsNot</c> as C# (ADR-0011): both operands cast to <c>object</c>, so the
        /// <c>==</c> is C#'s REFERENCE comparison whatever the static types are. A plain
        /// <c>a == b</c> would reach a user <c>Operator =</c> (BasicLang has operator overloading),
        /// <c>Delegate.op_Equality</c> (value equality over the invocation list) or
        /// <c>string ==</c> (value equality) — each a different answer from VB's <c>Is</c>
        /// (D4 (1)). A Nothing test casts its subject alone and compares with <c>null</c>, which
        /// also boxes a nullable to null when it holds no value.
        /// </summary>
        private static string IdentityText(IRIdentityCompare identity, Func<IRValue, string> render)
        {
            var op = identity.Negated ? "!=" : "==";
            if (identity.GetNullTestSubject() is IRValue subject)
                return $"(object)({render(subject)}) {op} null";
            return $"(object)({render(identity.Left)}) {op} (object)({render(identity.Right)})";
        }

        public void Visit(IRAssignment assignment)
        {
            // #144: a copy-in carrier's value is rendered in place at its constructor argument.
            if (TryCopyIn(assignment.Target, out _)) return;

            var value = EmitExpression(assignment.Value);
            // Use EmitExpression for target to handle module qualification for imported globals
            var target = EmitExpression(assignment.Target);
            WriteLine($"{target} = {value};");
        }

        public void Visit(IRLoad load)
        {
            if (!IsNamedDestination(load))
                return;

            var address = EmitExpression(load.Address);
            var target = GetValueName(load);
            WriteLine($"{target} = {address};");
        }

        public void Visit(IRStore store)
        {
            var value = EmitExpression(store.Value);

            // Array element store
            if (store.Address is IRGetElementPtr gep)
            {
                var baseExpr = EmitExpression(gep.BasePointer);
                var indices = string.Join(", ", gep.Indices.Select(EmitExpression));
                WriteLine($"{baseExpr}[{indices}] = {value};");
                return;
            }

            var address = EmitExpression(store.Address);
            WriteLine($"{address} = {value};");
        }

        /// <summary>
        /// ReDim's value (IRBuilder.ArrayResizeIntrinsic: array, count, preserve), for both the
        /// inline and the statement path. Preserve goes through a one-shot lambda so the array
        /// and the count are each evaluated once; Array.Resize on the lambda's own copy returns
        /// a new array (or allocates one for a Nothing array) and leaves the original alone.
        /// <para>#228: also a sized <c>Dim</c>'s storage in a loop body
        /// (IRBuilder.SizedArrayDimIntrinsic) — the declaration's own initializer, re-run.</para>
        /// </summary>
        private bool TryRenderArrayResize(IRCall call, IReadOnlyList<string> argExprs, out string expression)
        {
            expression = null;
            if (call.FunctionName == IR.IRBuilder.SizedArrayDimIntrinsic && call.Arguments.Count == 0)
            {
                expression = SizedArrayInitializer(call.Type) ?? GetDefaultValue(call.Type);
                return true;
            }
            if (call.FunctionName != IR.IRBuilder.ArrayResizeIntrinsic || call.Arguments.Count != 3)
                return false;

            var element = MapType(call.Type?.ElementType);
            expression = call.Arguments[2] is IRConstant { Value: true }
                ? $"((System.Func<{element}[], int, {element}[]>)((__a, __n) => {{ System.Array.Resize(ref __a, __n); return __a; }}))({argExprs[0]}, {argExprs[1]})"
                : $"new {element}[{argExprs[1]}]";
            return true;
        }

        /// <summary>
        /// A user <c>Operator</c> call (#198) as C# infix: C# declares the operator
        /// (<see cref="GenerateOperator"/>) and forbids calling it by its <c>op_*</c> name
        /// (CS0571), so <c>Box.op_Equality(a, b)</c> is written <c>a == b</c>.
        /// </summary>
        private static string UserOperatorText(IRCall call, IReadOnlyList<string> operands)
        {
            var op = call.UserOperatorSymbol switch
            {
                "=" => "==",
                "<>" => "!=",
                "Mod" => "%",
                "And" => "&",
                "Or" => "|",
                "Xor" => "^",
                var s => s
            };
            return $"{operands[0]} {op} {operands[1]}";
        }

        public void Visit(IRCall call)
        {
            var functionName = call.FunctionName;

            if (call.UserOperatorSymbol != null)
            {
                var operatorExpr = UserOperatorText(call,
                    call.Arguments.Select(a => EmitExpression(a, new HashSet<IRValue>(), true)).ToArray());
                if (IsNamedDestination(call))
                    WriteLine($"{GetValueName(call)} = {operatorExpr};");
                else if (GetUseCount(call) == 0)
                    WriteLine($"_ = {operatorExpr};");
                return;
            }

            // A ReDim that assigns straight into its variable (IRBuilder names the call after it).
            if (TryRenderArrayResize(call, call.Arguments.Select(a => EmitExpression(a)).ToList(), out var resizedArray))
            {
                WriteLine($"{GetValueName(call)} = {resizedArray};");
                return;
            }

            // RaiseEvent X(args) arrives as a call named raise_X (IRBuilder's convention).
            // MEASURED before this arm: emitted verbatim, CS0103 — nothing defined raise_X, so
            // no event had ever been raised on this backend. The event IS the delegate here:
            // invoke it if anyone subscribed. Only for an event of the class being generated,
            // so a user function that happens to be called raise_Foo is left alone.
            if (functionName != null && functionName.StartsWith("raise_", StringComparison.Ordinal) &&
                _currentClassEvents.TryGetValue(functionName.Substring("raise_".Length), out var raisedEvent))
            {
                var raiseArgs = string.Join(", ", call.Arguments.Select(a => EmitExpression(a)));
                WriteLine($"{SanitizeName(raisedEvent.Name)}?.Invoke({raiseArgs});");
                return;
            }

            // Handle event subscription: Delegate.Combine -> +=
            if (functionName == "Delegate.Combine" && call.Arguments.Count >= 2)
            {
                var eventExpr = EmitExpression(call.Arguments[0]);
                var handlerExpr = EmitExpression(call.Arguments[1]);
                WriteLine($"{eventExpr} += {handlerExpr};");
                return;
            }

            // Handle event unsubscription: Delegate.Remove -> -=
            if (functionName == "Delegate.Remove" && call.Arguments.Count >= 2)
            {
                var eventExpr = EmitExpression(call.Arguments[0]);
                var handlerExpr = EmitExpression(call.Arguments[1]);
                WriteLine($"{eventExpr} -= {handlerExpr};");
                return;
            }

            // Format arguments, adding the by-reference modifier for ByRef parameters — the one
            // rule, WithRefModifier, that the inlined form in EmitExpression writes too (#232).
            var argExprs = call.Arguments.Select((arg, i) =>
                CallArgument(arg, call.ByRefArguments, i, EmitExpression, call.NetArgumentRefKinds)).ToArray();

            var hasReturn = call.Type != null && !call.Type.Name.Equals("Void", StringComparison.OrdinalIgnoreCase);

            // Invoke a delegate value directly: (calleeExpr)(args), e.g. f(a)(b)
            if (call.CalleeValue != null)
            {
                var calleeExpr = EmitExpression(call.CalleeValue, new HashSet<IRValue>(), true);
                var invocation = $"{calleeExpr}({string.Join(", ", argExprs)})";
                if (hasReturn && IsNamedDestination(call))
                {
                    WriteLine($"{GetValueName(call)} = {invocation};");
                }
                else if (!hasReturn || GetUseCount(call) == 0)
                {
                    WriteLine($"{invocation};");
                }
                return;
            }

            // Check if this is an extern function call
            if (_currentModule != null && _currentModule.IsExtern(functionName))
            {
                var externDecl = _currentModule.GetExtern(functionName);
                if (externDecl != null && externDecl.HasImplementation("CSharp"))
                {
                    var impl = externDecl.GetImplementation("CSharp");
                    var argsStr = string.Join(", ", argExprs);

                    // Format: implementation string may contain {0}, {1} placeholders
                    // Or it may be a direct method call like "System.IO.File.ReadAllText"
                    string externCall;
                    if (impl.Contains("{"))
                    {
                        externCall = string.Format(impl, argExprs);
                    }
                    else
                    {
                        externCall = $"{impl}({argsStr})";
                    }

                    if (hasReturn && IsNamedDestination(call))
                    {
                        var target = GetValueName(call);
                        WriteLine($"{target} = {externCall};");
                        return;
                    }

                    WriteLine($"{externCall};");
                    return;
                }
            }

            // Check if this is a standard library function
            if (StdLibCanHandle(functionName))
            {
                var stdLibCall = VbConversionText(call, argExprs) ?? StdLibEmitCall(functionName, argExprs);

                // Add required imports
                foreach (var import in StdLibGetRequiredImports(functionName))
                {
                    _usings.Add(import);
                }

                if (hasReturn && IsNamedDestination(call))
                {
                    var target = GetValueName(call);
                    WriteLine($"{target} = {stdLibCall};");
                    return;
                }

                // Emit as statement (for void functions like Print)
                WriteLine($"{stdLibCall};");
                return;
            }

            // Regular function call
            var args = string.Join(", ", argExprs);
            // Handle qualified names (e.g., "ClassName.MethodName") by sanitizing each part
            var sanitizedName = UserCallTarget(call);
            sanitizedName += FormatGenericArgs(call.GenericArguments);

            // If this call is explicitly targeted at a declared variable, emit assignment.
            if (hasReturn && IsNamedDestination(call))
            {
                var target = GetValueName(call);
                WriteLine($"{target} = {sanitizedName}({args});");
                return;
            }

            // Otherwise emit as statement when result unused / void
            if (!hasReturn || GetUseCount(call) == 0)
            {
                WriteLine($"{sanitizedName}({args});");
                return;
            }

            // If we got here, this call should have been inlined by EmitExpression.
            // Do nothing to avoid creating temps.
        }

        public void Visit(IRReturn ret)
        {
            // Iterator functions should not have return statements - they use yield break/yield return
            if (_currentFunction?.IsIterator == true)
            {
                // Skip returns in iterator functions - they end naturally or via yield break
                return;
            }

            if (ret.Value != null)
            {
                var value = EmitExpression(ret.Value);
                WriteLine($"return {value};");
            }
            else
            {
                // Skip unnecessary "return;" at end of void methods
                // Check if this is the last instruction in a void function
                bool isVoidFunction = _currentFunction?.ReturnType == null ||
                    _currentFunction.ReturnType.Name.Equals("Void", StringComparison.OrdinalIgnoreCase);

                // ⛔ THIS TEST USED TO BE `ret.ParentBlock?.Successors?.Count == 0`, WHICH IS
                // TRUE OF EVERY RETURN. A return terminates its block, so NO return block has
                // successors — early or not — and the suppression therefore swallowed EVERY
                // void return. `Exit Sub` was a complete no-op: measured, a Sub that prints "5"
                // and exits, then prints "-1", printed BOTH on C# where C++, JavaScript and
                // MSIL all print "5".
                //
                // Suppressing the ONE trailing return of a void method is still worth having,
                // and the question it really asks is "will anything else be emitted after this
                // point?". ⚠ It is NOT "is this the last block in IRFunction.Blocks": creation
                // order is not emission order — an `If` inside a `For Each` body creates
                // `if0.then`/`if0.end` AFTER `foreach0.end`, so the block carrying the trailing
                // return is followed in the list by two blocks emitted long before it. The set
                // of blocks ALREADY EMITTED answers the real question directly.
                //
                // ⚠ INVARIANT RELIED ON: a return is the LAST instruction of its block, so
                // suppressing it cannot strand statements behind it. Measured over 45 programs,
                // optimized AND unoptimized, including `Exit Sub` with a statement written after
                // it (the front end drops the unreachable statement and the block still ends at
                // the return). A guard for it was written and then removed: nothing can reach it,
                // and an unreachable guard is an unkillable mutant, not insurance.
                bool nothingLeftToEmit = isVoidFunction
                    && _currentFunction?.Blocks != null
                    && _currentFunction.Blocks.All(b => _processedBlocks.Contains(b));

                if (nothingLeftToEmit)
                {
                    // Don't emit unnecessary return at end of void method
                    return;
                }

                WriteLine("return;");
            }
        }

        public void Visit(IRThrow throwInst)
        {
            if (throwInst.Exception == null)
            {
                WriteLine("throw;");
                return;
            }

            var exception = EmitExpression(throwInst.Exception);
            WriteLine($"throw {exception};");
        }

        public void Visit(IRBranch branch)
        {
            // Handled structurally in GenerateStructuredBlock - no direct goto emission
        }

        public void Visit(IRConditionalBranch condBranch)
        {
            // Handled structurally in HandleConditionalBranch - no direct goto emission
        }

        public void Visit(IRSwitch switchInst)
        {
            var value = EmitExpression(switchInst.Value);

            WriteLine($"switch ({value})");
            WriteLine("{");
            Indent();

            foreach (var (caseValue, target) in switchInst.Cases)
            {
                // Case labels must be compile-time constants in C#. We still stringify defensively.
                var caseExpr = EmitExpression(caseValue);
                WriteLine($"case {StringCaseLabel(switchInst, caseValue, caseExpr)}: goto {target.Name};");
            }

            WriteLine($"default: goto {switchInst.DefaultTarget.Name};");

            Unindent();
            WriteLine("}");
        }

        public void Visit(IRPhi phi)
        {
            // Phi nodes are SSA merge artifacts; in imperative C# emission they should be lowered earlier.
            WriteLine($"// Phi node: {phi.Name}");
        }

        public void Visit(IRAlloca alloca)
        {
            // No-op for C# (locals are declared from LocalVariables; arrays are references already)
        }

        public void Visit(IRGetElementPtr gep)
        {
            if (!IsNamedDestination(gep))
                return;

            var baseExpr = EmitExpression(gep.BasePointer);
            var indices = string.Join(", ", gep.Indices.Select(EmitExpression));
            var target = GetValueName(gep);

            WriteLine($"{target} = {baseExpr}[{indices}];");
        }

        public void Visit(IRCast cast)
        {
            if (!IsNamedDestination(cast))
                return;

            var value = EmitExpression(cast.Value);
            var target = GetValueName(cast);

            WriteLine($"{target} = {EmitCastText(cast, value)};");
        }

        /// <summary>
        /// Render a cast as C# text. TryCast becomes the 'as' operator; String
        /// conversions to/from other types use Convert.*; everything else is a C# cast.
        /// </summary>
        private string EmitCastText(IRCast cast, string valueExpr)
        {
            var targetType = MapType(cast.Type);

            if (cast.IsTryCast)
                return $"({valueExpr} as {targetType})";

            var sourceName = cast.SourceType?.Name;
            var targetName = cast.Type?.Name;

            // String -> numeric/bool/char: a C# cast is invalid, use Convert.*
            if (sourceName == "String" && targetName != null &&
                ConvertMethodForType(targetName) is string convertMethod)
            {
                return $"Convert.{convertMethod}({valueExpr})";
            }

            // Non-String, non-Object -> String: a C# cast is invalid, use Convert.ToString
            if (targetName == "String" && sourceName != null &&
                sourceName != "String" && sourceName != "Object")
            {
                return $"Convert.ToString({valueExpr})";
            }

            // ⛔ A FLOATING -> INTEGRAL narrowing ROUNDS HALF-TO-EVEN, and a plain C# cast does
            // NOT — it truncates. `Dim i As Integer = 7.5` answered 7 on all four backends while
            // `CInt(7.5)` answers 8, so one language gave two answers depending on which syntax
            // reached the same narrowing. VB rounds both. Convert.ToXxx is exactly
            // Math.Round(x, MidpointRounding.ToEven), which is what CInt already lowers to here.
            if (IsFloatingTypeName(sourceName) && targetName != null
                && IsIntegralTypeName(targetName)
                && ConvertMethodForType(targetName) is string narrowing)
            {
                return $"Convert.{narrowing}({valueExpr})";
            }

            // A REFERENCE cast is parenthesised whole: this text is inlined into larger
            // expressions, and `(Dog)(a).Bark()` binds the call BEFORE the cast — CS1061 "'Animal'
            // does not contain a definition for 'Bark'" for `CType(a, Dog).Bark()`. (A numeric
            // cast is never a member-access receiver, so its long-standing text is left alone.)
            if (cast.Type?.Kind is TypeKind.Class or TypeKind.Interface or TypeKind.Array)
                return $"(({targetType})({valueExpr}))";
            return $"({targetType})({valueExpr})";
        }

        /// <summary>A BasicLang floating type, i.e. one a narrowing has something to round from.</summary>
        private static bool IsFloatingTypeName(string typeName) =>
            typeName == "Double" || typeName == "Single";

        /// <summary>A BasicLang integral type, i.e. a narrowing target that rounds.</summary>
        private static bool IsIntegralTypeName(string typeName) => typeName switch
        {
            "Integer" or "UInteger" or "Long" or "ULong" or "Short" or "UShort"
                or "Byte" or "SByte" or "UByte" => true,
            _ => false,
        };

        /// <summary>Convert.* method name for a BasicLang primitive target type, or null.</summary>
        private static string ConvertMethodForType(string typeName) => typeName switch
        {
            "Integer" => "ToInt32",
            "UInteger" => "ToUInt32",
            "Long" => "ToInt64",
            "ULong" => "ToUInt64",
            "Short" => "ToInt16",
            "UShort" => "ToUInt16",
            "Byte" => "ToByte",
            "SByte" => "ToSByte",
            "UByte" => "ToByte",
            "Single" => "ToSingle",
            "Double" => "ToDouble",
            "Boolean" => "ToBoolean",
            "Char" => "ToChar",
            _ => null
        };

        public void Visit(IRLabel label)
        {
            Unindent();
            WriteLine($"{label.Name}:");
            Indent();
        }

        public void Visit(IRComment comment)
        {
            if (_options.GenerateComments)
                WriteLine($"// {comment.Text}");
        }

        public void Visit(IRInlineCode inlineCode)
        {
            if (inlineCode.Language.ToLower() == "csharp")
            {
                // Emit the C# code directly
                WriteLine("// Inline C# code");
                foreach (var line in inlineCode.Code.Split('\n'))
                {
                    WriteLine(line.TrimEnd());
                }
            }
            else
            {
                // For non-C# inline code, emit a comment indicating it's not supported
                WriteLine($"// WARNING: Inline {inlineCode.Language} code not supported in C# backend");
                WriteLine($"// Original code ({inlineCode.Code.Length} chars) was skipped");
            }
        }

        public void Visit(IRArrayAlloc arrayAlloc)
        {
            var elementType = MapType(arrayAlloc.ElementType);
            WriteLine($"var {arrayAlloc.Name} = new {elementType}[{arrayAlloc.Size}];");
        }

        public void Visit(IRArrayStore arrayStore)
        {
            // ⛔ EmitExpression, never GetValueName (see Visit(IRIndexerStore) below). Task 24a's typed
            // array literal (`New Double() {1, i}`) wraps every NON-literal element in an IRCast
            // (CoerceToDeclaredType re-types a literal in place and builds no cast), and a by-name
            // render emitted `t1[1] = t0;` with t0 declared nowhere — CS0103. Measured through the
            // CLI for both a Sub parameter and a local `i`: a local does not hide it, only a literal.
            var arrayName = EmitExpression(arrayStore.Array);
            var indexVal = arrayStore.Index is IRConstant c ? c.Value.ToString() : EmitExpression(arrayStore.Index);
            var valueVal = arrayStore.Value is IRConstant vc ? EmitConstant(vc) : EmitExpression(arrayStore.Value);
            WriteLine($"{arrayName}[{indexVal}] = {valueVal};");
        }

        public void Visit(IRIndexerStore indexerStore)
        {
            // In C#, both List<T> and Dictionary<K,V> writes are `collection[index] = value`
            // (Dictionary's indexer setter inserts-or-updates), so a single form is faithful.
            //
            // ⛔ EmitExpression, never GetValueName, for every operand here and in the IRArrayStore,
            // IRYield and IRForEach visitors (ADR-0001 E2): GetValueName is valid only for a value
            // already declared as a local, and an inlined temp has no declaration — `l(i) = l(i) * 10`,
            // `For Each n In Make()`, `Yield Tag()` and `{Tag(), 2}` all emitted a bare `tN` (CS0103).
            // Inlining is sound only because GetOperands counts these operands; without its arms the
            // call was ALSO emitted as a statement and ran twice. A value named after a declared
            // variable is re-emitted as its expression, exactly as every other consumer (a call
            // argument, an IRStore) does; honouring the name instead made these four sites read a
            // variable that CSE had merged onto and the program had since REASSIGNED (measured:
            // `a = p + q` / `a = Seed(0)` / `l(0) = p + q` stored 0, not 3 — a CSE defect).
            var collection = EmitExpression(indexerStore.Collection);
            var indices = string.Join(", ", indexerStore.Indices.Select(i =>
                i is IRConstant ic ? EmitConstant(ic) : EmitExpression(i)));
            var value = indexerStore.Value is IRConstant vc ? EmitConstant(vc) : EmitExpression(indexerStore.Value);
            WriteLine($"{collection}[{indices}] = {value};");
        }

        public void Visit(IRAwait awaitInst)
        {
            // Only reached for statement-level awaits - see ShouldEmitInstruction.
            // EmitExpression handles the IRAwait case, emitting "await <expr>" inline.
            if (IsNamedDestination(awaitInst))
            {
                // Await assigned directly to a declared variable (Dim r = Await f())
                WriteLine($"{GetValueName(awaitInst)} = {EmitExpression(awaitInst)};");
            }
            else
            {
                WriteLine($"{EmitExpression(awaitInst)};");
            }
        }

        public void Visit(IRYield yieldInst)
        {
            if (yieldInst.IsBreak)
            {
                WriteLine("yield break;");
            }
            else
            {
                var valueVal = yieldInst.Value is IRConstant c ? EmitConstant(c) : EmitExpression(yieldInst.Value);
                WriteLine($"yield return {valueVal};");
            }
        }

        /// <summary>
        /// A call argument, with <c>ref</c> where the callee takes it ByRef (#144) —
        /// without it csc refuses the call (CS1620) once the declaration says <c>ref</c>. Shared by
        /// every call form: <c>New</c>, <c>: base(...)</c>, and ordinary, instance and base calls,
        /// statement and inlined alike.
        ///
        /// <para>VB's COPY-IN TEMPORARY (<see cref="IRVariable.IsByRefCopyIn"/>, a literal or
        /// expression given to a ByRef parameter) is rendered IN PLACE as a one-element array —
        /// <c>ref (new int[] { Seed(2) })[0]</c> — and its IR assignment is never a statement
        /// (<see cref="Visit(IRAssignment)"/>), nor is it declared (<see cref="DeclareLocals"/>).
        /// ⛔ As a statement it moved the value's evaluation AHEAD of the arguments before it:
        /// this backend inlines a single-use call at its use, so <c>New Pair(Seed(1), Seed(2))</c>
        /// with a ByRef second parameter printed <c>seed2</c> before <c>seed1</c> (measured). In
        /// place it is evaluated where VB evaluates it, and its write-back lands in an array no
        /// one reads, which is VB's semantics; it is also the only form <c>: base(...)</c>, which
        /// runs no statement before the base constructor, can take.</para>
        /// </summary>
        private string CallArgument(IRValue argument, IReadOnlyList<bool> byRefFlags, int index,
                                    Func<IRValue, string> emit,
                                    IReadOnlyList<BasicLang.Net.NetRefKind> netRefKinds = null)
        {
            if (TryCopyIn(argument, out var copied))
                return $"ref (new {MapType(argument.Type)}[] {{ {emit(copied)} }})[0]";
            return WithRefModifier(emit(argument), byRefFlags, index, netRefKinds);
        }

        /// <summary>Every copy-in carrier of the module and the value its one assignment gives it
        /// (see <see cref="ConstructorArgument"/>), built once per module.</summary>
        private Dictionary<IRVariable, IRValue> _copyIns;
        private IRModule _copyInsModule;

        /// <summary>True, with its value, when <paramref name="value"/> is a copy-in carrier
        /// (<see cref="IRVariable.IsByRefCopyIn"/>) this backend renders in place.</summary>
        private bool TryCopyIn(IRValue value, out IRValue copied)
        {
            copied = null;
            if (value is not IRVariable { IsByRefCopyIn: true } carrier) return false;
            if (_copyIns == null || !ReferenceEquals(_copyInsModule, _currentModule))
            {
                _copyIns = new Dictionary<IRVariable, IRValue>(ReferenceEqualityComparer.Instance);
                _copyInsModule = _currentModule;
                foreach (var function in _currentModule?.Functions ?? new List<IRFunction>())
                    foreach (var block in function.Blocks)
                        foreach (var inst in block.Instructions)
                            if (inst is IRAssignment { Target: IRVariable { IsByRefCopyIn: true } target } assignment)
                                _copyIns[target] = assignment.Value;
            }
            return _copyIns.TryGetValue(carrier, out copied);
        }

        public void Visit(IRNewObject newObj)
        {
            var args = string.Join(", ", newObj.Arguments.Select((a, i) =>
                CallArgument(a, newObj.ByRefArguments, i, EmitExpression)));
            var type = MapType(newObj.Type);
            // Use the full type (including generic arguments) for the constructor
            WriteLine($"{type} {newObj.Name} = new {type}({args});");
        }

        /// <summary>
        /// A ByRef parameter needs `ref` at the call site too, not only on the declaration —
        /// without it csc rejects the call outright (CS1620). THE one rule for every call form,
        /// statement and inlined alike: the call (#232 — the inlined form wrote none, so
        /// <c>Console.WriteLine(Bump(n))</c> was CS1620 while the statement <c>Bump(n)</c> built),
        /// the instance call and the base call (#265), which carry the same <c>ByRefArguments</c>
        /// list, and a constructor argument (#144, <see cref="ConstructorArgument"/>).
        ///
        /// <para>P2a-2 Task 9 (Task-8 review I5): a call to a resolved .NET target also passes
        /// <paramref name="netRefKinds"/> (<see cref="IRCall.NetArgumentRefKinds"/>), because
        /// <c>ByRefArguments</c> is a <c>List&lt;bool&gt;</c> and cannot tell <c>ref</c> from
        /// <c>out</c> — <c>ref x</c> for an <c>out</c> parameter is CS1620. A VB ByRef argument
        /// records nothing there (or <c>None</c>) and keeps <c>ref</c>, VB's only form;
        /// <c>in</c> / <c>RefReadOnly</c> need no modifier at a C# call site.</para>
        /// </summary>
        private static string WithRefModifier(string expression, IReadOnlyList<bool> byRefFlags, int index,
                                              IReadOnlyList<BasicLang.Net.NetRefKind> netRefKinds = null)
        {
            if (byRefFlags == null || index >= byRefFlags.Count || !byRefFlags[index]) return expression;

            var refKind = netRefKinds != null && index < netRefKinds.Count
                ? netRefKinds[index]
                : BasicLang.Net.NetRefKind.Ref;
            return refKind switch
            {
                BasicLang.Net.NetRefKind.Out => $"out {expression}",
                BasicLang.Net.NetRefKind.In or BasicLang.Net.NetRefKind.RefReadOnly => expression,
                _ => $"ref {expression}",
            };
        }

        public void Visit(IRInstanceMethodCall methodCall)
        {
            var obj = EmitExpression(methodCall.Object);
            var methodName = SanitizeName(methodCall.MethodName);
            var generics = FormatGenericArgs(methodCall.GenericArguments);
            var args = string.Join(", ", methodCall.Arguments.Select((arg, i) =>
                CallArgument(arg, methodCall.ByRefArguments, i, EmitExpression)));

            // Emit as statement (no assignment) if:
            // - Type is null or Void
            // - Name is null (no temp var was assigned)
            // - Result is unused (GetUseCount == 0)
            // This handles .NET method calls where we don't know the actual return type
            if (methodCall.Type == null || methodCall.Type.Name == "Void" ||
                string.IsNullOrEmpty(methodCall.Name) || GetUseCount(methodCall) == 0)
            {
                WriteLine($"{obj}.{methodName}{generics}({args});");
            }
            else
            {
                var resultType = MapType(methodCall.Type);
                WriteLine($"{resultType} {methodCall.Name} = {obj}.{methodName}{generics}({args});");
            }
        }

        /// <summary>ADR-0016: rendered into the constructor header (<see cref="BaseArguments"/>) and
        /// skipped by the body walk — reaching it here writes nothing.</summary>
        public void Visit(IRBaseConstructorCall baseConstructorCall) { }

        /// <summary>
        /// The statement forms of <c>MyBase.M(args)</c>, as <see cref="Visit(IRCall)"/> writes a
        /// call's: an assignment for a named destination, a bare call when the method is void or
        /// its result is unused (#139). A used result never reaches here
        /// (<see cref="ShouldEmitInstruction"/>); <see cref="EmitExpression(IRValue)"/> inlines it.
        ///
        /// <para>⛔ Not <c>T tN = base.M(...);</c>, which is what this wrote before #139 made it
        /// reachable: a declaration is a redeclaration (CS0128) when the destination is a declared
        /// variable, and an unused temp has no reason to be declared at all.</para>
        /// </summary>
        public void Visit(IRBaseMethodCall baseCall)
        {
            var methodName = SanitizeName(baseCall.MethodName);
            var args = string.Join(", ", baseCall.Arguments.Select((arg, i) =>
                CallArgument(arg, baseCall.ByRefArguments, i, EmitExpression)));
            var invocation = $"base.{methodName}({args})";
            var hasReturn = baseCall.Type != null && !baseCall.Type.Name.Equals("Void", StringComparison.OrdinalIgnoreCase);

            if (hasReturn && IsNamedDestination(baseCall))
                WriteLine($"{GetValueName(baseCall)} = {invocation};");
            else if (!hasReturn || GetUseCount(baseCall) == 0)
                WriteLine($"{invocation};");
        }

        public void Visit(IRFieldAccess fieldAccess)
        {
            var obj = EmitExpression(fieldAccess.Object);
            var fieldName = SanitizeName(fieldAccess.FieldName);
            var type = MapType(fieldAccess.Type);
            var access = RequiresNativeBclIntCast(fieldAccess)
                ? $"(int)({obj}.{fieldName})"
                : $"{obj}.{fieldName}";
            WriteLine($"{type} {fieldAccess.Name} = {access};");
        }

        /// <summary>
        /// True for P1 native-BCL surface members whose v1 BL type diverges
        /// from the real .NET member type (exactly DateTime.DayOfWeek and
        /// DateTime.Kind, flagged RequiresCSharpIntCast in NativeBclSurface):
        /// the analyzer types them Integer, so the raw enum access must be
        /// wrapped in an explicit (int) cast — otherwise csc fails CS0266 on
        /// the typed temp, and an inlined WriteLine would print the enum name
        /// ("Sunday"), a parity diff vs the C++ backend's numeric value.
        /// Keyed by the RECEIVER's type name plus the flag — never by member
        /// name matching — so a user field that happens to be called
        /// DayOfWeek on a non-DateTime receiver is untouched.
        /// </summary>
        private static bool RequiresNativeBclIntCast(IRFieldAccess fieldAccess)
        {
            var receiverTypeName = fieldAccess.Object?.Type?.Name;
            return receiverTypeName != null &&
                   NativeBclSurface.RequiresCSharpIntCast(receiverTypeName, fieldAccess.FieldName);
        }

        public void Visit(IRFieldStore fieldStore)
        {
            var obj = EmitExpression(fieldStore.Object);
            var fieldName = SanitizeName(fieldStore.FieldName);
            var value = EmitExpression(fieldStore.Value);
            WriteLine($"{obj}.{fieldName} = {value};");
        }

        public void Visit(IRTupleElement tupleElement)
        {
            var tuple = EmitExpression(tupleElement.Tuple);
            var varName = SanitizeName(tupleElement.Name);
            var type = MapType(tupleElement.Type);
            // Access tuple element using Item1, Item2, etc. (1-based indexing)
            WriteLine($"{type} {varName} = {tuple}.Item{tupleElement.Index + 1};");
        }

        public void Visit(IRTryCatch tryCatch)
        {
            WriteLine("try");
            WriteLine("{");
            Indent();

            // Generate try block body
            _processedBlocks.Add(tryCatch.TryBlock);
            EmitBlockInstructions(tryCatch.TryBlock);
            EmitTryRegionTerminator(tryCatch.TryBlock, tryCatch.EndBlock);

            Unindent();
            WriteLine("}");

            // Generate catch clauses
            foreach (var catchClause in tryCatch.CatchClauses)
            {
                var exType = catchClause.ExceptionType?.Name ?? "Exception";
                var varName = !string.IsNullOrEmpty(catchClause.VariableName)
                    ? SanitizeName(catchClause.VariableName)
                    : "ex";

                WriteLine($"catch ({exType} {varName})");
                WriteLine("{");
                Indent();

                _processedBlocks.Add(catchClause.Block);
                EmitBlockInstructions(catchClause.Block);
                EmitTryRegionTerminator(catchClause.Block, tryCatch.EndBlock);

                Unindent();
                WriteLine("}");
            }

            // Generate finally block if present
            if (tryCatch.FinallyBlock != null)
            {
                WriteLine("finally");
                WriteLine("{");
                Indent();

                _processedBlocks.Add(tryCatch.FinallyBlock);
                EmitBlockInstructions(tryCatch.FinallyBlock);
                EmitTryRegionTerminator(tryCatch.FinallyBlock, tryCatch.EndBlock, allowLoopExit: false);

                Unindent();
                WriteLine("}");
            }

            // Continue with end block
            if (tryCatch.EndBlock != null && !_processedBlocks.Contains(tryCatch.EndBlock))
            {
                _processedBlocks.Add(tryCatch.EndBlock);
                EmitBlockInstructions(tryCatch.EndBlock);

                EmitContinuationTerminator(tryCatch.EndBlock);
            }
        }

        /// <summary>
        /// The control flow that ENDS a try, catch or finally region's first block, emitted inside
        /// that region's braces.
        ///
        /// <para>⛔ The IRSwitch arm was missing, so a <c>Select Case</c> anywhere in a Try was
        /// DROPPED WITHOUT A TRACE — its switch, every case body, and everything after it up to the
        /// End Try. MEASURED: <c>Try : Select Case n ... : Catch</c> emitted an empty
        /// <c>try { }</c>, and the program printed nothing, with a green build. Loop bodies had
        /// already needed the same arm (see GenerateLoop). A Finally handled no terminator at all,
        /// so the same held there for an If.</para>
        ///
        /// <para>Continuing into the region's successors stops at the Try's end block: its name
        /// ends in ".end", which HandleUnconditionalBranch never follows, and the direct branch is
        /// refused below — so code after End Try is never pulled inside the braces.</para>
        ///
        /// <para>An <c>Exit For</c> as a try or catch body's last statement targets the LOOP's end,
        /// not the Try's, so the end-block guard below would drop it — TryEmitLoopExit emits it
        /// as a <c>break</c>/<c>goto</c> first. Not from a Finally: C# forbids leaving a finally
        /// block that way (CS0157).</para>
        /// </summary>
        private void EmitTryRegionTerminator(BasicBlock regionBlock, BasicBlock tryEndBlock, bool allowLoopExit = true)
        {
            var terminator = regionBlock.Instructions.LastOrDefault();
            if (terminator is IRConditionalBranch cond)
            {
                HandleConditionalBranch(cond);
            }
            else if (terminator is IRSwitch switchInst)
            {
                HandleSwitchStatement(switchInst);
            }
            else if (terminator is IRBranch branch)
            {
                if (allowLoopExit && TryEmitLoopExit(branch)) return;
                if (branch.Target != tryEndBlock && !_processedBlocks.Contains(branch.Target))
                    HandleUnconditionalBranch(branch);
            }
        }

        public void Visit(IRForEach forEach)
        {
            var elemType = MapType(forEach.ElementType);
            var varName = SanitizeName(forEach.VariableName);
            // Evaluated BEFORE the rename below: the collection is read in the enclosing scope,
            // where the name still has its outer meaning.
            var collectionExpr = EmitExpression(forEach.Collection);

            // ⛔ THE LOOP VARIABLE MAY NOT REUSE AN OUTER NAME. A For Each that DECLARES its variable
            // scopes it to the body, where it may shadow a local, a parameter or an enclosing loop's
            // variable; C# refuses that (CS0136). Since task #168 only `For Each x As T` still
            // declares over an existing `x` — a bare `For Each x` naming an existing variable
            // REUSES it, and the IRForEach then iterates a hidden `__foreach_N`, which never
            // collides. And BasicLang is case-INSENSITIVE where C# is not, so a local `N` beside a
            // declaring `For Each n` compiled — and the body read the OUTER `N` through the
            // case-insensitive name map: a silent wrong answer (68 where 43 was right, measured).
            // A colliding variable gets a fresh name for its body only.
            var hadOuterRename = false;
            string outerRename = null;
            var renamed = forEach.VariableName != null && ForEachVariableCollides(forEach.VariableName);
            if (renamed)
            {
                hadOuterRename = _forEachRenames.TryGetValue(forEach.VariableName, out outerRename);
                varName = FreshForEachVariableName(varName);
                _forEachRenames[forEach.VariableName] = varName;
            }
            _openForEachVariables.Add(forEach.VariableName ?? string.Empty);

            WriteLine($"foreach ({elemType} {varName} in {collectionExpr})");
            WriteLine("{");
            Indent();

            // ⛔ REGISTER THE END BLOCK FIRST. Everything emitted between here and the closing
            // brace — the body, an If's arms, a Try, a Select Case — asks TryEmitLoopExit
            // whether a branch is an `Exit For`, and the answer is "only for a block in this
            // set, and only when IRBranch.IsLoopExit". Without the registration `Exit For`
            // emitted NOTHING and the loop ran to completion (measured: 10 for a loop over
            // 1,2,3,4 that must total 3).
            var registeredEnd = forEach.EndBlock != null && _forEachEndBlocks.Add(forEach.EndBlock);
            _loopSwitchDepths.Push(_switchDepth);

            // ADR-0014: this iteration's captured locals, copied forward from their carriers, and the
            // try the rest of the body runs in (A1).
            OpenIteration(forEach.BodyBlock);

            // Generate body block
            _processedBlocks.Add(forEach.BodyBlock);
            EmitBlockInstructions(forEach.BodyBlock);

            // Handle body block's terminator
            var bodyTerminator = forEach.BodyBlock.Instructions.LastOrDefault();
            if (bodyTerminator is IRConditionalBranch bodyCond)
            {
                HandleConditionalBranch(bodyCond);
            }
            else if (bodyTerminator is IRSwitch bodySwitch)
            {
                // ⛔ THIS ARM DID NOT EXIST, and EmitBlockInstructions skips every IRSwitch
                // because control flow is emitted structurally — so a `Select Case` that was
                // the whole body of a For Each was DROPPED. Measured: a loop summing 1,2,3
                // through a Select Case printed 0 from a program that compiled and ran.
                HandleSwitchStatement(bodySwitch);
            }
            else if (bodyTerminator is IRBranch bodyBranch)
            {
                // The exit test owns `Target == forEach.EndBlock`: that is BOTH the end of an
                // ordinary iteration (emit nothing) and a bare `Exit For` written as the body's
                // last statement (emit the jump), told apart only by IRBranch.IsLoopExit.
                if (!TryEmitLoopExit(bodyBranch) && !_processedBlocks.Contains(bodyBranch.Target))
                {
                    HandleUnconditionalBranch(bodyBranch);
                }
            }

            // ADR-0014 A1: the finally that writes the carriers, however the body was left.
            CloseIteration(forEach.BodyBlock);
            EmitLoopContinueLabelIfNeeded(forEach.EndBlock);

            Unindent();
            WriteLine("}");

            // The body is closed: the name resolves back to whatever it meant outside it.
            _openForEachVariables.RemoveAt(_openForEachVariables.Count - 1);
            if (renamed)
            {
                if (hadOuterRename) _forEachRenames[forEach.VariableName] = outerRename;
                else _forEachRenames.Remove(forEach.VariableName);
            }

            _loopSwitchDepths.Pop();
            if (registeredEnd) _forEachEndBlocks.Remove(forEach.EndBlock);
            EmitLoopExitLabelIfNeeded(forEach.EndBlock);

            // Continue with end block
            if (forEach.EndBlock != null && !_processedBlocks.Contains(forEach.EndBlock))
            {
                _processedBlocks.Add(forEach.EndBlock);
                EmitBlockInstructions(forEach.EndBlock);

                EmitContinuationTerminator(forEach.EndBlock);
            }
        }

        /// <summary>
        /// Whether a <c>For Each</c> variable's name is already taken in the C# method body it lands
        /// in: a local or parameter of the function (compared case-insensitively, as BasicLang
        /// does), or the variable of a <c>For Each</c> whose body is still open. A module global or
        /// a class member is NOT a collision — a C# local may shadow a field.
        /// </summary>
        private bool ForEachVariableCollides(string name)
        {
            if (_openForEachVariables.Contains(name, StringComparer.OrdinalIgnoreCase)) return true;
            if (_currentFunction == null) return false;
            return _currentFunction.LocalVariables.Any(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase))
                || _currentFunction.Parameters.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// <c>{name}_{k}</c> for the smallest k not already a name in this body — a local,
        /// parameter, global, class member, open loop variable, or an earlier fresh name —
        /// all compared case-insensitively. A user may spell <c>n_1</c> too; that is why the
        /// candidate is checked rather than assumed free.
        ///
        /// <para>Locals, parameters and globals come from <see cref="_declaredIdentifiers"/>
        /// (case-insensitive, filled from the same function whenever <see cref="_currentFunction"/>
        /// is set). An active rename is always an earlier fresh name of this same body, so
        /// <see cref="_issuedForEachNames"/> covers it.</para>
        /// </summary>
        private string FreshForEachVariableName(string baseName)
        {
            if (!ReferenceEquals(_forEachNamesOwner, _currentFunction))
            {
                _issuedForEachNames.Clear();
                _forEachNamesOwner = _currentFunction;
            }

            bool Taken(string candidate) =>
                _declaredIdentifiers.Contains(candidate)
                || _currentClassMemberNames.Contains(candidate)
                || _issuedForEachNames.Contains(candidate)
                || _openForEachVariables.Contains(candidate, StringComparer.OrdinalIgnoreCase);

            var trimmed = baseName.TrimStart('@');
            for (var k = 1; ; k++)
            {
                var candidate = $"{trimmed}_{k}";
                if (Taken(candidate)) continue;
                _issuedForEachNames.Add(candidate);
                return candidate;
            }
        }

        public void Visit(IRIndexerAccess indexer)
        {
            // This is handled by GetValueName - we don't emit a separate statement
            // The indexer access expression is generated inline where it's used
        }
    }
}
