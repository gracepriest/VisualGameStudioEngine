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
    public partial class CppCodeGenerator : CodeGeneratorBase
    {

        #region Visitor Methods
        
        public override void Visit(IRFunction function) { }
        public override void Visit(BasicBlock block) { }
        public override void Visit(IRConstant constant) { }
        public override void Visit(IRVariable variable) { }
        
        /// <summary>
        /// Render <paramref name="value"/> as a C++ expression of type <c>std::string</c> — THE
        /// one place a non-String value becomes text on this backend. Returns null when there is
        /// no rendering that is exactly right, in which case the caller must keep failing rather
        /// than guess.
        ///
        /// <para><b>Why this exists.</b> Four sites used to answer "how does a value become text"
        /// differently, in ADJACENT LINES of one emitted function: the <c>cstr</c> arm said
        /// <c>to_string(flag)</c> (which resolves to the INT overload → "1"), the ToString shim
        /// said <c>flag ? "True" : "False"</c>, Concat said <c>"v=" + flag</c> — POINTER
        /// ARITHMETIC — and the print arm was correct. Two right, two wrong, same file.</para>
        ///
        /// <para>⛔ EVERY ARM RETURNS A <c>std::string</c>, never a bare <c>const char*</c>
        /// ternary. The two sites that were already correct are only correct because
        /// <c>cout &lt;&lt;</c> accepts <c>const char*</c>; copying that spelling into a VALUE
        /// position yields <c>const char* + const char[6]</c>, a hard compile error, as soon as
        /// the operand lands on the left of a concat.</para>
        ///
        /// <para>⛔ <c>Char</c> MUST be <c>std::string(1, c)</c>. <c>std::string(c)</c> is
        /// ill-formed — a helper written with one uniform <c>std::string(...)</c> wrap compiles
        /// for every type except the one that most needs it.</para>
        ///
        /// <para><c>Single</c>/<c>Double</c> go through <c>BasicLang::FormatSingle</c> /
        /// <c>FormatDouble</c> (CppBclRuntime): the shortest round-trip digits with .NET's
        /// E-notation thresholds, "NaN" and "Infinity". ⛔ NEVER <c>std::to_string</c>, which
        /// is <c>%f</c> — 2.5 became "2.500000", 1.0/3 "0.333333", 5E-07 "0.000000". Until the
        /// formatter existed these types were left out on purpose, so floating concat and
        /// <c>CType(x, String)</c> failed to compile rather than print a wrong string — but
        /// <c>CStr</c> fell back to <c>to_string</c> and printed the wrong string anyway.</para>
        /// </summary>
        private static string StringifyForText(IRValue value, string rendered)
        {
            var name = value?.Type?.Name;
            if (string.IsNullOrEmpty(name)) return null;

            // A String operand still needs the wrap: a literal renders as const char*, so
            // `"a" & "b"` is `const char* + const char*` — a hard error today, and NOT
            // constant-folded away by the optimizer.
            if (string.Equals(name, "String", StringComparison.OrdinalIgnoreCase))
                return $"std::string({rendered})";

            if (string.Equals(name, "Boolean", StringComparison.OrdinalIgnoreCase))
                return $"std::string({rendered} ? \"True\" : \"False\")";

            if (string.Equals(name, "Char", StringComparison.OrdinalIgnoreCase))
                return $"std::string(1, {rendered})";

            // Decimal and the P1 native BCL types carry their own .NET-faithful ToString().
            if (IsNativeOwnedBclType(name))
                return $"({rendered}).ToString()";

            return name.ToLowerInvariant() switch
            {
                "byte" or "sbyte" or "ubyte" or "short" or "ushort"
                    or "integer" or "uinteger" or "long" or "ulong"
                    => $"std::to_string({rendered})",
                "single" => $"BasicLang::FormatSingle({rendered})",
                "double" => $"BasicLang::FormatDouble({rendered})",
                _ => null,
            };
        }

        public override void Visit(IRBinaryOp binaryOp)
        {
            var result = GetValueName(binaryOp);
            WriteLine($"{result} = {BinaryOpExpression(binaryOp)};");
        }

        /// <summary>
        /// The C++ EXPRESSION for a binary operator, shared by the statement form
        /// (<see cref="Visit(IRBinaryOp)"/>) and the inline <c>When</c>-guard form
        /// (<see cref="RenderInline"/>). ⛔ The guard used to spell the operator itself, bare, so
        /// <c>When "k" &amp; n = "k7"</c> emitted <c>"k" + n</c> — the pointer arithmetic the
        /// comment below describes — and silently took Case Else.
        /// </summary>
        private string BinaryOpExpression(IRBinaryOp binaryOp)
        {
            var left = GetValueName(binaryOp.Left);
            var right = GetValueName(binaryOp.Right);
            var op = MapBinaryOperator(binaryOp.Operation);

            // §VB `&` is CONCATENATION, and it was lowering to a bare `+`. With a const char*
            // on the left that is POINTER ARITHMETIC: `"val=" & True` advanced the literal by 1
            // and printed "al=", and `"int=" & 6` advanced it by 6 — OUT OF BOUNDS, past the
            // literal into adjacent .rdata. Measured: one probe printed a fragment of
            // libstdc++'s own error text. Exit 0, no warning, no diagnostic.
            //
            // MapBinaryOperator cannot fix this — it returns operator TEXT and cannot see
            // operand types — so the coercion belongs here, at the only site that has both.
            if (binaryOp.Operation == BinaryOpKind.Concat)
            {
                var leftText = StringifyForText(binaryOp.Left, left);
                var rightText = StringifyForText(binaryOp.Right, right);
                if (leftText != null && rightText != null)
                {
                    return $"{leftText} + {rightText}";
                }

                // ONE side is enough, and requiring BOTH was a hole. A FOREIGN `::` call has no
                // BasicLang type, so StringifyForText refuses it — and the all-or-nothing pair
                // then stripped the wrap off the side that WAS known, emitting
                // `"text " + demo::GetName()`: a bare const char* on the left, which is the very
                // pointer arithmetic this block exists to stop. Unlike the Single/Double case it
                // does not fail to build; it compiles (at most a -Wstring-plus-int warning) and
                // walks off the literal.
                //
                // Wrapping only the known side hands the decision to C++ overload resolution,
                // which is exactly right here because the foreign return type is knowable there
                // and not here:
                //     const char* / std::string -> correct concatenation
                //     integer                   -> no operator+(std::string, int): a BUILD BREAK
                // and a build break is the outcome this module already prefers to a plausible
                // wrong string.
                if (leftText != null || rightText != null)
                {
                    return $"{leftText ?? left} + {rightText ?? right}";
                }

                // Neither side stringifies. Unreachable for Concat today — the analyzer refuses
                // `&` unless at least one operand is a string ("Operator '&' requires at least
                // one string operand"), which is what makes foreign & foreign a diagnostic
                // rather than a silent pointer walk. Left as a fall-through rather than a throw
                // so a future analyzer relaxation degrades to a C++ compile error.
            }

            if (DivisionHelper(binaryOp) is { } helper)
            {
                return $"{helper}({left}, {right})";
            }

            return $"{left} {op} {right}";
        }

        /// <summary>
        /// The function a <c>\</c> or <c>Mod</c> lowers to instead of the bare operator, or null.
        ///
        /// <para>Integral: the checked runtime helpers (<see cref="CppIntegerDivisionRuntime"/>).
        /// ⛔ Never the bare operator: C++ integer division by zero is undefined behaviour — on
        /// x86 a SIGFPE that no <c>Catch</c> can see — where .NET throws
        /// <c>DivideByZeroException</c>. <c>\</c> is always integral here (IRBuilder converts a
        /// floating operand, ADR-0005 D1).</para>
        ///
        /// <para>Floating <c>Mod</c>: <c>std::fmod</c>. C++ has no <c>%</c> for floating operands,
        /// so the bare operator was a C++ compile error — MEASURED: <c>D(7.5) Mod D(2.0)</c> failed
        /// with "invalid operands of types 'double' and 'double' to binary 'operator%'". .NET's
        /// floating <c>%</c> IS fmod: truncated toward zero, the sign of the dividend, NaN for a
        /// zero divisor or an infinite dividend, exact (no rounding). Mixed with an integral
        /// operand it promotes like the arithmetic operators; <c>float, float</c> stays float, as
        /// .NET's Single <c>%</c> does.</para>
        /// </summary>
        private static string DivisionHelper(IRBinaryOp op) => op.Operation switch
        {
            // ⛔ A Short/SByte `\` promotes to int, where MinValue \ -1 is +32768 / +128 and no
            // longer traps — it silently wrapped back to the minimum on narrowing. MEASURED on
            // master 7a62bdea: `-32768 \ -1` printed -32768 where .NET throws OverflowException.
            // IntDivNarrow checks the promoted quotient against the NARROW type's range.
            BinaryOpKind.IntDiv when op.Type?.Name == "Short" => "BasicLang::IntDivNarrow<int16_t>",
            BinaryOpKind.IntDiv when op.Type?.Name == "SByte" => "BasicLang::IntDivNarrow<int8_t>",
            BinaryOpKind.IntDiv => "BasicLang::IntDiv",
            BinaryOpKind.Mod when op.Left?.Type?.IsIntegral() == true && op.Right?.Type?.IsIntegral() == true
                => "BasicLang::IntMod",
            BinaryOpKind.Mod when op.Left?.Type?.IsFloatingPoint() == true || op.Right?.Type?.IsFloatingPoint() == true
                => "std::fmod",
            _ => null,
        };

        public override void Visit(IRUnaryOp unaryOp)
        {
            // #201: a by-copy root's AddressOf of a target the resolver names (CppCodeGenerator.Closures.cs).
            if (unaryOp.Operation == UnaryOpKind.AddressOf && _fallbackAddressOf.TryGetValue(unaryOp, out var resolved))
            {
                VisitFallbackAddressOf(unaryOp, resolved);
                return;
            }

            var operand = GetValueName(unaryOp.Operand);
            var op = MapUnaryOperator(unaryOp.Operation);
            var result = GetValueName(unaryOp);
            
            if (unaryOp.Operation == UnaryOpKind.Inc || unaryOp.Operation == UnaryOpKind.Dec)
            {
                WriteLine($"{result}{op};");
            }
            else if (unaryOp.Operation == UnaryOpKind.AddressOf
                     && _allTemporaries.Contains(unaryOp))
            {
                // P2a-2 Task 11, decision D-P12: DECLARE at the assignment and let C++ deduce
                // the type. The standalone declaration is suppressed for this temp in the
                // temporaries pass — the same arrangement type-inferred foreign locals use, and
                // for the same reason: there is no valid type to write.
                //
                // The analyzer types `AddressOf F` as a POINTER TO F'S RETURN TYPE (a Sub gives
                // `Pointer To Void`), discarding the parameter list entirely, so no spelling
                // derived from the IR could name the real function type. `auto` sidesteps that
                // and handles Function and Sub identically.
                //
                // ⛔ Gated on the result actually BEING a temporary. When the value flows
                // straight into a named local (`Dim f = AddressOf Fn`), GetValueName returns the
                // LOCAL's name, and emitting `auto` there would redeclare a variable the locals
                // pass has already declared. That case is a known gap — the local is declared
                // `Pointer To Integer f` and does not compile — tracked separately; it is a
                // BasicLang-delegate shape, not the §8.4 delegate-ARGUMENT shape D6 scopes P2a to.
                WriteLine($"auto {result} = {operand};");
            }
            else
            {
                WriteLine($"{result} = {op}{operand};");
            }
        }
        
        public override void Visit(IRCompare compare)
        {
            var left = CompareOperandText(compare, compare.Left, compare.Right, GetValueName);
            var right = CompareOperandText(compare, compare.Right, compare.Left, GetValueName);
            var op = MapCompareOperator(compare.Comparison);
            var result = GetValueName(compare);
            
            WriteLine($"{result} = {left} {op} {right};");
        }

        /// <summary>
        /// One operand of <paramref name="compare"/>. #206: in a String <c>=</c>/<c>&lt;&gt;</c>
        /// (<see cref="IRCompare.IsStringEquality"/>) the Nothing literal is the empty
        /// <c>std::string</c> — VB's String equality reads Nothing as <c>""</c>, and a C++ String
        /// has no null state (#173), so every other operand is already right. <c>nullptr</c>
        /// against a <c>std::string</c> did not compile. Shared by the statement and the inline
        /// (When guard) forms.
        /// </summary>
        private static string CompareOperandText(IRCompare compare, IRValue operand, IRValue other, Func<IRValue, string> render) =>
            compare.Comparison is CompareKind.Eq or CompareKind.Ne
            && IRIdentityCompare.IsNothing(operand) && IRCompare.IsStringEquality(operand, other)
                ? "std::string{}"
                : render(operand);

        public override void Visit(IRIdentityCompare identity)
        {
            var result = GetValueName(identity);
            WriteLine($"{result} = {IdentityText(identity, GetValueName)};");
        }

        /// <summary>
        /// <c>Is</c> / <c>IsNot</c> as C++ (ADR-0011). A Nothing test goes through the ONE null
        /// test, <see cref="EmitNullTest"/>, shared with <c>Case Is Nothing</c>. Two operands
        /// compare as REFERENCES: <c>shared_ptr ==</c> compares the pointers it holds (a class, an
        /// interface, a collection), and <c>BasicLang::Array</c>'s <c>==</c> compares its shared
        /// storage — never an element or a value. <c>Me</c> is the raw <c>this</c> pointer here, so
        /// against <c>Me</c> the other operand is compared by its <c>.get()</c>.
        /// </summary>
        private string IdentityText(IRIdentityCompare identity, Func<IRValue, string> renderValue)
        {
            // ADR-0015 D3: an `Is`/`IsNot` operand is one of the two contexts where `Me` stays the
            // raw `this` (the other operand is compared by its .get()) — never BasicLang::Self.
            string render(IRValue operand) => IsSelfReference(operand) ? "this" : renderValue(operand);

            if (IRIdentityCompare.IsNothing(identity.Left) && IRIdentityCompare.IsNothing(identity.Right))
                return identity.Negated ? "false" : "true";   // Nothing Is Nothing (unfolded: no -O)

            if (identity.GetNullTestSubject() is IRValue subject)
            {
                // A lambda reference renders as the closure expression itself, whose type has no
                // `== nullptr`; as the std::function it is stored as (CTAD), it compares like any
                // delegate value.
                var rendered = render(subject);
                if (subject is IRVariable { Name: { } name } && name.StartsWith("__lambda_", StringComparison.Ordinal))
                    rendered = $"std::function({rendered})";
                var test = EmitNullTest(rendered, subject.Type);
                return identity.Negated ? $"!({test})" : $"({test})";
            }

            var left = render(identity.Left);
            var right = render(identity.Right);
            var leftIsSelf = IsSelfReference(identity.Left);
            var rightIsSelf = IsSelfReference(identity.Right);
            if (leftIsSelf && !rightIsSelf) right = $"({right}).get()";
            else if (rightIsSelf && !leftIsSelf) left = $"({left}).get()";
            return $"({left} {(identity.Negated ? "!=" : "==")} {right})";
        }

        /// <summary>
        /// ADR-0015 D3: the RECEIVER of a member access or call — <c>this-&gt;V</c>,
        /// <c>this-&gt;M()</c> — is the one context besides an <c>Is</c> operand where <c>Me</c> stays
        /// the raw <c>this</c>. Every other use of <c>Me</c> is a value and renders as
        /// <c>BasicLang::Self(this)</c> (<see cref="GetValueNameCore"/>).
        /// </summary>
        private string ReceiverName(IRValue receiver) =>
            IsSelfReference(receiver)
                ? (_emittingClass is { IsStruct: true } ? "(*this)" : "this")   // #230: see GetValueNameCore
                : GetValueName(receiver);

        /// <summary><c>Me</c> (or the <c>MyBase</c> receiver, a base-typed variable of the same name).</summary>
        private static bool IsSelfReference(IRValue value) =>
            value is IRVariable v
            && (string.Equals(v.Name, "Me", StringComparison.OrdinalIgnoreCase) || v.Name == "this");

        /// <summary>
        /// ⭐ THE C++ NULL TEST (ADR-0011 D3): whether <paramref name="expr"/>, of
        /// <paramref name="type"/>, is <c>Nothing</c>. ONE helper, used by BOTH
        /// <c>x Is Nothing</c> (<see cref="IdentityText"/>) and <c>Case Is Nothing</c>
        /// (<see cref="PatternMatchCondition"/>), so the two can never disagree.
        ///
        /// <para>The read side of #173's write side (<see cref="NothingOf"/>), keyed on the SAME
        /// mapped spelling:</para>
        /// <list type="bullet">
        /// <item><c>BasicLang::Array&lt;T&gt;</c> has a REAL null state (#196, ADR-0011 D3(c)):
        /// <c>NothingOf</c> writes the default-constructed handle, which owns no storage, so the
        /// test is <c>is_nothing()</c> and an EMPTY array is not Nothing — as on C#, JavaScript
        /// and MSIL. It tested emptiness until then (see CppArrayRuntime).</item>
        /// <item><c>std::string</c> holds no null state — <c>NothingOf</c> writes Nothing as the
        /// EMPTY value — so the test is EMPTINESS. ⚠ A DIVERGENCE, measured and deliberate:
        /// <c>"" Is Nothing</c> is True here and False on C#, JavaScript and MSIL.</item>
        /// <item><c>BasicLang::NetRef</c>: <c>NothingOf</c> writes the empty handle, which has no
        /// <c>==</c> but an <c>explicit operator bool</c>, so the test is <c>!x</c>.</item>
        /// <item>Everything else — a <c>shared_ptr</c> (class, interface, collection), a
        /// <c>std::function</c> (delegate, where <c>== nullptr</c> means "empty") — compares with
        /// <c>nullptr</c>, as <c>Case Is Nothing</c> always did.</item>
        /// </list>
        /// <para>⚠ A String operand the optimizer propagated to a CONSTANT renders as a C++ string
        /// LITERAL (a <c>const char[]</c>, the only expression that starts with a quote), which has
        /// no <c>.empty()</c>; it is wrapped in a <c>std::string</c> first.</para>
        /// </summary>
        private string EmitNullTest(string expr, TypeInfo type)
        {
            var mapped = type == null ? null : MapType(type);
            if (mapped != null && mapped.StartsWith("BasicLang::Array<", StringComparison.Ordinal))
                return $"({expr}).is_nothing()";
            if (string.Equals(mapped, "std::string", StringComparison.Ordinal))
                return expr.StartsWith("\"", StringComparison.Ordinal)
                    ? $"std::string({expr}).empty()"
                    : $"({expr}).empty()";
            if (string.Equals(mapped, "BasicLang::NetRef", StringComparison.Ordinal))
                return $"!({expr})";
            return $"{expr} == nullptr";
        }
        
        public override void Visit(IRAssignment assignment)
        {
            // §8.6 row 2: a handle array assigned into a DECLARED native array materializes by
            // copy. Every other pairing returns the value name unchanged.
            var value = NetMaterializedValue(assignment.Value, assignment.Target?.Type);
            var target = GetValueName(assignment.Target);

            WriteLine($"{ForeignInitDeclPrefix(assignment.Target?.Name)}{target} = {value};");
        }

        /// <summary>
        /// If <paramref name="name"/> is a foreign local whose declaration was deferred to
        /// its initializer, return its C++ type + space (so the write becomes a combined
        /// `some::type name = expr;`) and consume the pending flag so later writes are plain
        /// assignments. Otherwise return "".
        /// </summary>
        private string ForeignInitDeclPrefix(string name)
        {
            if (name != null && _foreignLocalsInitInline.Remove(name)
                && _foreignLocalTypeByName.TryGetValue(name, out var cppType))
                return cppType + " ";
            return "";
        }
        
        public override void Visit(IRLoad load)
        {
            var result = GetValueName(load);

            // Reading an array element: the address operand is a FOLDED GEP (it emitted
            // nothing), so read the element lvalue directly. Dereferencing here would deref a
            // pointer temp that was never materialized — the second half of the same defect.
            if (load.Address is IRGetElementPtr gep)
            {
                WriteLine($"{result} = {ElementLValue(gep)};");
                return;
            }

            var address = GetValueName(load.Address);
            WriteLine($"{result} = *{address};");
        }
        
        public override void Visit(IRStore store)
        {
            // §8.6 row 2, same seam as Visit(IRAssignment): the DECLARED destination decides
            // whether a handle array materializes. An alloca address is a POINTER to the local's
            // storage, so the destination type is its element.
            var destination = store.Address?.Type;
            if (destination?.Kind == TypeKind.Pointer && destination.ElementType != null)
                destination = destination.ElementType;
            var value = NetMaterializedValue(store.Value, destination);

            // For IRVariable addresses (local variables), emit as simple assignment
            if (store.Address is IRVariable variable)
            {
                var varName = SanitizeName(variable.Name);
                WriteLine($"{ForeignInitDeclPrefix(variable.Name)}{varName} = {value};");
                return;
            }

            // An alloca address (<name>_addr) is the backing memory for a local — write
            // straight to that local (mirrors the C# backend). Emitted for array locals; without
            // this the store targets a fresh unnamed temp and the value never reaches the local.
            if (store.Address is IRAlloca alloca)
            {
                var allocaVar = alloca.Name != null
                    && alloca.Name.EndsWith("_addr", StringComparison.OrdinalIgnoreCase)
                        ? alloca.Name.Substring(0, alloca.Name.Length - "_addr".Length)
                        : alloca.Name;
                WriteLine($"{ForeignInitDeclPrefix(allocaVar)}{SanitizeName(allocaVar)} = {value};");
                return;
            }

            // Array element store — the same folded GEP the read path uses. This previously
            // applied only Indices[0] while the read path applied them all; routing both through
            // ElementLValue makes them agree by construction. NB that asymmetry was LATENT, not
            // a live bug: a multi-index array cannot currently be declared at all (`Dim g(4, 3)`
            // does not parse — Parser.cs:2255 loops on repeated `(`, not on commas), so no
            // program could reach it. It is fixed here so it stays fixed if multi-dim lands.
            if (store.Address is IRGetElementPtr gep)
            {
                // `lst(0)(2) = 9` over a List(Of Integer()): the GEP's base is the List ELEMENT,
                // read into a temp — and a std::vector temp is a COPY, so the write landed in it
                // and the list never changed. Write through the List's operator[] instead, which
                // returns a reference. Store-only on purpose: a read through the copy is already
                // right, and re-deriving it at every load is the aliasing ElementLValueOfArrayRead
                // warns against.
                if (ListElementLValue(gep.BasePointer) is string listElement)
                {
                    WriteLine($"{listElement}{string.Concat(gep.Indices.Select(i => $"[{GetValueName(i)}]"))} = {value};");
                    return;
                }

                WriteLine($"{ElementLValue(gep)} = {value};");
                return;
            }

            var address = GetValueName(store.Address);

            // Check if this is a pointer store or a regular assignment
            if (store.Address.Type?.Kind == TypeKind.Pointer)
            {
                WriteLine($"*{address} = {value};");
            }
            else
            {
                // Regular variable assignment
                WriteLine($"{address} = {value};");
            }
        }
        
        public override void Visit(IRCall call)
        {
            // A ::-qualified foreign C++ free-function call (mathlib::freeAdd(3,4),
            // ::globalFn(x)) is opaque like a foreign instance call: its result type is a
            // synthetic Foreign pseudo-type with no valid C++ temp, so it is rendered inline
            // (verbatim, bypassing SanitizeName) at each use site by GetValueName. When the
            // result is CONSUMED (arg / initializer / condition) it is rendered there, so
            // suppress the duplicate standalone statement; emit `expr;` only when discarded.
            if (call.Type?.Kind == TypeKind.Foreign)
            {
                if (_inlinedForeignCalls.Contains(call))
                    return;
                WriteLine($"{RenderForeignFreeCall(call)};");
                return;
            }

            // P2a-2 Task 7a: a resolved .NET STATIC call (the fused Receiver.Member shape)
            // lowers to its typed g_net proxy, receiver-less.
            if (call.ResolvedNetTarget != null
                && TryLowerNetInvocation(call, call.ResolvedNetTarget,
                        call.ResolvedNetTargetIsExact, call.NetCategory,
                        receiver: null, call.Arguments))
            {
                return;
            }

            if (TryEmitHandlerChange(call)) return;

            var args = call.Arguments.Select(GetValueName).ToList();
            var functionName = call.FunctionName;
            var hasReturn = call.Type != null && !call.Type.Name.Equals("Void", StringComparison.OrdinalIgnoreCase);

            // Invoking a VOID-returning delegate (an Action, or a user delegate / Func whose
            // return type is void) yields nothing — but the semantic analyzer types the
            // invocation result as Object, so hasReturn was wrongly true and we emitted
            // `void* t = adder();` (MSVC C2440: can't assign void to void*, and a redeclared
            // result temp). Treat it as no-return so it emits a bare `adder(args);`. This is a
            // pre-existing bug (reproduces WITHOUT collections) that the lambda+collection test
            // depends on. Foreign ::-qualified calls are handled elsewhere and excluded here.
            if (hasReturn && IsVoidDelegateInvocation(call))
                hasReturn = false;

            // Destination for the call result: a user-declared variable, else the
            // temp that later instructions reference this value by. Every emission
            // path below must honor it — the extern/stdlib paths used to drop temp
            // destinations, so `If IsKeyDown(87) Then` emitted the call as a bare
            // statement and branched on an uninitialized temp.
            string destination = null;
            if (hasReturn)
            {
                if (IsNamedDestination(call))
                    destination = SanitizeName(call.Name);
                else if (!string.IsNullOrEmpty(call.Name))
                    destination = GetValueName(call);
            }

            // An array-element or field argument arrives as a temp holding a COPY; for a ByRef
            // parameter that copy IS the bug. Re-derive the real storage first, then give any
            // remaining non-lvalue ByRef argument a named local to bind to.
            AliasByRefLValueArguments(call.ByRefArguments, call.Arguments, args);
            var byRefTemps = MaterializeByRefArguments(call, args);

            // Emit one call statement, preceded by any ByRef copy-in temps. When temps exist
            // the whole region is BRACED: this backend flattens control flow to labels+goto,
            // and a forward jump that crossed a bare local initialization is a hard C++ error
            // ("jump to label crosses initialization of ..."). Braces confine the declaration
            // to a scope no goto can jump into, the same shape the .NET call region uses.
            void EmitRegion(string statement)
            {
                if (byRefTemps.Count == 0)
                {
                    WriteLine(statement);
                    return;
                }
                WriteLine("{");
                Indent();
                foreach (var decl in byRefTemps) WriteLine(decl);
                WriteLine(statement);
                Unindent();
                WriteLine("}");
            }

            var expression = CallExpression(call, args, out var isVoidStdLib);

            // Statement-like console calls are emitted WITHOUT a destination even when the IR
            // types them (the analyzer gives Console.WriteLine an Object result, but assigning a
            // cout expression to a temp is not valid C++).
            if (isVoidStdLib)
                EmitRegion($"{expression};");
            else
                EmitRegion(destination != null ? $"{destination} = {expression};" : $"{expression};");
        }

        /// <summary>
        /// The C++ EXPRESSION for a (non-foreign, non-.NET) call whose arguments are already
        /// rendered as <paramref name="args"/>. Shared by the statement form
        /// (<see cref="Visit(IRCall)"/>) and the inline <c>When</c>-guard form
        /// (<see cref="InlineCall"/>), so the two cannot lower the same call differently.
        /// <paramref name="isVoidStdLib"/> marks a statement-like stdlib call (Console.WriteLine)
        /// whose expression must never be assigned.
        /// </summary>
        private string CallExpression(IRCall call, List<string> args, out bool isVoidStdLib)
        {
            isVoidStdLib = false;
            var functionName = call.FunctionName;

            // ADR-0010 D8: a call through a delegate VALUE invokes that value, rendered like any
            // other operand — as IRCall.CalleeValue documents. ⛔ Its FunctionName is only the
            // value's IR name, and this backend numbers its own temps: `b.Scale.Invoke(4)` read the
            // field into `t2` and then called `t4(4)`, a name declared as nothing (#187 J1). And a
            // member's value read bare (#188) must not reach the extern/stdlib lookups below by
            // the member's NAME.
            if (call.CalleeValue != null)
                return $"{GetValueName(call.CalleeValue)}({string.Join(", ", args)})";

            // ReDim's value (IRBuilder.ArrayResizeIntrinsic: array, count, preserve) — the runtime's
            // BasicLang::ReDimArray (CppBclRuntime), which returns the resized std::vector.
            if (functionName == IRBuilder.ArrayResizeIntrinsic && args.Count == 3)
            {
                var preserve = call.Arguments[2] is IRConstant { Value: true } ? "true" : "false";
                return $"BasicLang::ReDimArray({args[0]}, {args[1]}, {preserve})";
            }

            // #228: a sized Dim's storage in a loop body (IRBuilder.SizedArrayDimIntrinsic) — the
            // local's own declaration initializer, re-run where the statement runs. Assigning the
            // std::vector builds a NEW Array handle, so an array an earlier iteration handed out
            // keeps its own storage.
            if (functionName == IRBuilder.SizedArrayDimIntrinsic && args.Count == 0)
                return SizedArrayInitializer(call.Type, MapType(call.Type)) ?? GetDefaultValue(call.Type);

            // Check if this is an extern function call
            if (_module != null && _module.IsExtern(functionName))
            {
                var externDecl = _module.GetExtern(functionName);
                if (externDecl != null && externDecl.HasImplementation("Cpp"))
                {
                    var impl = externDecl.GetImplementation("Cpp");
                    return impl.Contains("{")
                        ? string.Format(impl, args.ToArray())
                        : $"{impl}({string.Join(", ", args)})";
                }
            }

            // Standard library calls.
            var stdlibCall = EmitStdLibCall(functionName, args, call);
            if (stdlibCall != null)
            {
                isVoidStdLib = IsVoidStdLibCall(functionName);
                return stdlibCall;
            }

            // Regular function call
            var sanitizedName = StaticCallTarget(functionName)
                                ?? SanitizeName(ResolveFlattenedFunctionName(functionName));
            return $"{sanitizedName}{TemplateArguments(call.TypeArguments)}({string.Join(", ", args)})";
        }

        private string TemplateArguments(IReadOnlyList<TypeInfo> types) =>
            types.Count == 0 ? "" : $"<{string.Join(", ", types.Select(MapType))}>";

        /// <summary>
        /// Rewrite each ByRef argument that reads an ALIASABLE location — an array element or
        /// an object field — from the temp holding its copy to the location itself, so the
        /// callee's write lands in the caller's storage.
        ///
        /// <para>An argument like <c>arr(1)</c> or <c>h.F</c> reaches the call as an
        /// <see cref="IRLoad"/>/<see cref="IRFieldAccess"/> that already materialized a COPY
        /// (<c>t5 = arr[1]; Bump(t5);</c>). Binding the reference to <c>t5</c> compiles and runs
        /// and throws the write away — the C# backend passes <c>ref arr[1]</c> and prints a
        /// different answer. This is the same defect, and the same remedy, as the receiver of a
        /// field store on an array element (see <see cref="Visit(IRFieldStore)"/>).</para>
        ///
        /// <para><b>Opt-in per call site, exactly like that one.</b> Aliasing every element read
        /// would be wrong as soon as an index variable changes between the read and its use;
        /// applied only to ByRef positions, the alias is what VB semantics ask for. A resolved
        /// .NET member is excluded: its "field" read is a property-getter call, not storage.</para>
        /// </summary>
        private void AliasByRefLValueArguments(IReadOnlyList<bool> byRefFlags, IReadOnlyList<IRValue> arguments, List<string> args)
        {
            if (byRefFlags == null || byRefFlags.Count == 0) return;

            for (int i = 0; i < args.Count && i < arguments.Count; i++)
            {
                if (i >= byRefFlags.Count || !byRefFlags[i]) continue;

                var lvalue = ElementLValueOfArrayRead(arguments[i]) ?? FieldLValueOfRead(arguments[i]);
                if (lvalue != null) args[i] = lvalue;
            }
        }

        /// <summary>
        /// The C++ lvalue behind a plain field READ (<c>h-&gt;F</c>, <c>p.X</c>), or <c>null</c>
        /// for anything else. Foreign (::-qualified) and resolved-.NET reads are excluded: the
        /// first is re-rendered inline as an expression, the second is a getter CALL rather than
        /// storage, and neither is assignable.
        /// </summary>
        private string FieldLValueOfRead(IRValue value)
        {
            if (value is not IRFieldAccess field) return null;
            if (field.Type?.Kind == TypeKind.Foreign) return null;
            if (field.ResolvedNetTarget != null) return null;
            if (field.Object == null || string.IsNullOrEmpty(field.FieldName)) return null;
            // A property read is a getter CALL, not storage — there is nothing to bind to.
            if (AccessorPropertyOf(field.Object, field.FieldName) != null) return null;

            // #208: a Shared field of a class with a type initializer binds through the guard.
            if (GuardedStaticLValue(field.Object, field.FieldName) is string guarded) return guarded;

            var obj = ElementLValueOfArrayRead(field.Object) ?? ReceiverName(field.Object);
            return $"{obj}{MemberAccessOp(field.Object)}{SanitizeName(field.FieldName)}";
        }

        /// <summary>
        /// Give every ByRef argument that is NOT already an lvalue a named local to bind to,
        /// rewriting <paramref name="args"/> in place and returning the declarations to emit
        /// ahead of the call. Returns an empty list — and touches nothing — for the ordinary
        /// case where every ByRef argument is already a variable.
        ///
        /// <para>A ByRef parameter lowers to a non-const C++ reference, and C++ will not bind
        /// one to an rvalue. VB is happy to pass a literal (or an expression the optimizer has
        /// since folded to one) to a ByRef parameter: the callee writes into a copy nobody can
        /// observe. Without a named temp that program emits C++ that does not compile.</para>
        ///
        /// <para><b>The conservative direction is to copy NOTHING.</b> Copying a real lvalue —
        /// a variable, a field, an array element, or a declared result temp — would compile
        /// perfectly and silently discard the write-back, reinstating exactly the bug ByRef
        /// support exists to fix. So only shapes that GetValueName renders INLINE as an
        /// expression qualify: constants, opaque foreign (::-qualified) results, and inlined
        /// lambdas. Everything else already names storage.</para>
        /// </summary>
        private List<string> MaterializeByRefArguments(IRCall call, List<string> args) =>
            MaterializeByRefArguments(call.ByRefArguments, call.Arguments, args,
                // Resolved LAZILY — this is a linear scan of the module's functions, and the
                // overwhelming majority of call sites have no ByRef argument needing a temp.
                () => _module?.Functions.FirstOrDefault(f =>
                    string.Equals(f.Name, call.FunctionName, StringComparison.OrdinalIgnoreCase))?.Parameters);

        /// <summary><inheritdoc cref="MaterializeByRefArguments(IRCall, List{string})"/></summary>
        /// <param name="calleeParameters">Resolves the callee's parameters when known — the
        /// reference is declared with the PARAMETER's type, and a widening/narrowing argument
        /// would otherwise fail to bind. Called at most once, and only when a temp is actually
        /// needed; null (or a null result) falls back to each argument's own type.</param>
        private List<string> MaterializeByRefArguments(IReadOnlyList<bool> byRefFlags, IReadOnlyList<IRValue> arguments,
                                                       List<string> args, Func<List<IRVariable>> calleeParameters)
        {
            var decls = new List<string>();
            if (byRefFlags == null || byRefFlags.Count == 0) return decls;

            List<IRVariable> parameters = null;
            bool parametersResolved = false;

            for (int i = 0; i < args.Count && i < arguments.Count; i++)
            {
                if (i >= byRefFlags.Count || !byRefFlags[i]) continue;

                var arg = arguments[i];
                if (!NeedsByRefTemp(arg)) continue;

                if (!parametersResolved)
                {
                    parameters = calleeParameters?.Invoke();
                    parametersResolved = true;
                }

                var paramType = parameters != null && i < parameters.Count
                    ? parameters[i].Type
                    : arg?.Type;

                var tempName = $"__byref{_byRefTempCounter++}";
                decls.Add($"{MapType(paramType)} {tempName} = {args[i]};");
                args[i] = tempName;
            }
            return decls;
        }

        /// <summary>Counter for ByRef copy-in temps; unique per translation unit so two braced
        /// call regions in one function can never collide.</summary>
        private int _byRefTempCounter;

        /// <summary>
        /// Whether <paramref name="value"/> is rendered by <see cref="GetValueName"/> as an
        /// inline EXPRESSION rather than as the name of some storage — i.e. whether it is an
        /// rvalue at the C++ call site. Mirrors GetValueName's inline-rendering arms.
        /// </summary>
        private static bool NeedsByRefTemp(IRValue value)
        {
            if (value == null) return false;
            if (value is IRConstant) return true;
            // Opaque foreign (::-qualified) results have no valid C++ temp and are re-rendered
            // as the call/field expression at every use site.
            if (value.Type?.Kind == TypeKind.Foreign) return true;
            // A lambda is expanded into an inline closure expression.
            if (value is IRVariable v && v.Name != null && v.Name.StartsWith("__lambda_")) return true;
            return false;
        }

        /// <summary>
        /// True when <paramref name="call"/> invokes a VOID-returning delegate value (an
        /// <c>Action</c>, or a user delegate whose declared return type is void) rather than a
        /// named function or a value-returning delegate. Such an invocation yields nothing, but
        /// the semantic analyzer types its result as Object — so without this the backend emits
        /// `void* t = adder();` (invalid: assigning void to void*). Resolves the callee by name
        /// among the current function's locals/parameters and the module globals.
        ///
        /// Only VARIABLE-targeted invocations qualify: a normal call to a named void Sub already
        /// has Type.Name == "Void" and never reaches here. An <c>Action</c> is void by definition;
        /// a <c>Func</c> is value-returning (its last generic arg is the result). A user delegate's
        /// void-ness is read from its <see cref="IRDelegate.ReturnType"/>.
        /// </summary>
        private bool IsVoidDelegateInvocation(IRCall call)
        {
            // A foreign ::-qualified result is handled by the foreign-call path, not here.
            if (call.Type?.Kind == TypeKind.Foreign) return false;

            // Resolve the callee's declared type. For a delegate invocation the FunctionName is
            // the variable's name (locals/params first, then module globals). CalleeValue, when
            // present (e.g. f(a)(b)), carries the type directly.
            TypeInfo calleeType = call.CalleeValue?.Type;
            if (calleeType == null && !string.IsNullOrEmpty(call.FunctionName))
            {
                bool Match(IRVariable v) =>
                    string.Equals(v?.Name, call.FunctionName, StringComparison.OrdinalIgnoreCase);

                calleeType =
                    _currentFunction?.LocalVariables?.FirstOrDefault(Match)?.Type
                    ?? _currentFunction?.Parameters?.FirstOrDefault(Match)?.Type;

                if (calleeType == null && _module != null
                    && _module.GlobalVariables.TryGetValue(call.FunctionName, out var g))
                    calleeType = g.Type;
            }

            if (calleeType == null) return false;

            // Action(...) is void by definition.
            if (string.Equals(calleeType.Name, "Action", StringComparison.OrdinalIgnoreCase))
                return true;

            // A user delegate: read its declared return type from the module.
            if (calleeType.Kind == TypeKind.Delegate && calleeType.Name != null
                && _module != null && _module.Delegates.TryGetValue(calleeType.Name, out var del))
            {
                var rt = del.ReturnType?.Name;
                return rt == null || string.Equals(rt, "Void", StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }

        /// <summary>
        /// <c>Owner::Method</c> for a CLASS-qualified <c>Shared</c> call, else null.
        ///
        /// <para>⛔ Such a call was SWALLOWED by <see cref="ResolveFlattenedFunctionName"/>. Class
        /// member bodies live in <c>_module.Functions</c> under their BARE names, so
        /// <c>Box.Read()</c> found a free function called <c>Read</c>, decided it was the flattened
        /// form of a module procedure, and emitted <c>Read()</c> — "use of undeclared identifier
        /// 'Read'". That helper's premise is a qualifier naming a MODULE, which does not hold here,
        /// so this is checked first.</para>
        ///
        /// <para>⛔ Each SEGMENT is sanitized SEPARATELY and the <c>::</c> is added afterwards.
        /// <see cref="ICodeGenerator.SanitizeName"/> strips every non-alphanumeric character, so
        /// sanitizing <c>"Box::Read"</c> as one string yields <c>BoxRead</c> — a name that exists
        /// nowhere. The same trap the JavaScript backend hit with dotted names.</para>
        /// </summary>
        private string StaticCallTarget(string functionName)
        {
            if (string.IsNullOrEmpty(functionName)) return null;

            var lastDot = functionName.LastIndexOf('.');
            if (lastDot <= 0 || lastDot == functionName.Length - 1) return null;

            var qualifier = functionName.Substring(0, lastDot);
            var method = functionName.Substring(lastDot + 1);

            // A local shadowing the type name means this is an instance call, not a Shared one.
            if (_declaredIdentifiers.Contains(qualifier)) return null;

            var owner = DeclaringClassOfStaticMethod(qualifier, method);
            return owner == null ? null : $"{SanitizeName(owner)}::{SanitizeName(method)}";
        }

        /// <summary>
        /// The C++ backend flattens module procedures to free functions with
        /// UNQUALIFIED names, but cross-module call sites arrive with the
        /// qualified "Module.Function" name (which the C# backend needs for
        /// its static-class emission). Align the call with the flattened
        /// definition — otherwise every multi-file program fails to link
        /// (call `HelpersPrintHeader(...)` vs definition `PrintHeader(...)`).
        /// </summary>
        private string ResolveFlattenedFunctionName(string functionName)
        {
            if (string.IsNullOrEmpty(functionName))
                return functionName;

            var lastDot = functionName.LastIndexOf('.');
            if (lastDot < 0 || lastDot == functionName.Length - 1)
                return functionName;

            if (_module?.Functions == null)
                return functionName;

            // Only rewrite when the flattened name actually exists and the
            // qualified one does not — never break a genuinely qualified match.
            if (_module.Functions.Any(f => f.Name == functionName))
                return functionName;

            var plain = functionName.Substring(lastDot + 1);
            return _module.Functions.Any(f => f.Name == plain) ? plain : functionName;
        }

        private static string GetArg(List<string> args, int index) => index < args.Count ? args[index] : "0";

        /// <summary>
        /// Coerce a console argument so <c>cout</c> renders it the way .NET does.
        ///
        /// <para>Byte/SByte (spec §14.6): <c>cout</c> streams <c>int8_t</c>/<c>uint8_t</c> as a
        /// CHARACTER — <c>Console.WriteLine(b)</c> with b = 65 printed 'A' — while .NET (and
        /// the C# backend) print the NUMBER. Char is deliberately NOT wrapped: .NET prints a
        /// Char as its character too.</para>
        ///
        /// <para>Boolean: <c>cout</c> streams a bool as 1/0, while .NET, VB and the C# backend
        /// all print True/False.</para>
        /// </summary>
        private static string NumericPrintArg(string rendered, IRCall call, int index)
        {
            var argument = call != null && index < call.Arguments.Count
                ? call.Arguments[index]
                : null;
            if (argument == null) return rendered;

            // ⛔ THE OUTER PARENTHESES ARE LOAD-BEARING, NOT STYLE. Every caller splices this
            // into `cout << {arg} << endl`, and `<<` binds TIGHTER than `?:`. Without them,
            // `cout << flag ? "True" : "False"` parses as `(cout << flag) ? ... : ...` — which
            // COMPILES CLEAN, prints 1, and discards both strings. The generated source reads
            // as fixed while nothing changed. Both forms were hand-compiled to confirm it, and
            // CppBooleanPrintingTests.BooleanArgument_IsParenthesized is the only test that
            // fails when they are dropped — the obvious ones stay green.
            //
            // The type name alone is sufficient, including for a literal `Console.WriteLine(True)`
            // and for an optimizer-folded comparison: both arrive as constants that DO carry a
            // Boolean type. An extra `argument is IRConstant { Value: bool }` disjunct was tried
            // and deleted — no mutation could kill it, which is the definition of dead code.
            if (string.Equals(argument.Type?.Name, "Boolean", StringComparison.OrdinalIgnoreCase))
                return $"({rendered} ? \"True\" : \"False\")";

            var typeName = argument.Type?.Name;
            if (typeName == null) return rendered;
            // Single/Double: `cout << d` is %g with six significant digits — 1.0/3 printed
            // 0.333333 and 1E+20 printed 1e+20 where .NET prints 0.3333333333333333 and 1E+20.
            return typeName.ToLowerInvariant() switch
            {
                "byte" or "sbyte" or "ubyte" => $"static_cast<int32_t>({rendered})",
                "single" => $"BasicLang::FormatSingle({rendered})",
                "double" => $"BasicLang::FormatDouble({rendered})",
                _ => rendered,
            };
        }

        /// <summary>
        /// Stdlib mappings that are statements, not value expressions — their
        /// rendered form (cout chains, srand) must never be assigned to the
        /// destination temp even when the IR types the call as value-returning.
        /// </summary>
        private static bool IsVoidStdLibCall(string functionName) =>
            functionName.ToLowerInvariant() is "print" or "printline" or "randomize"
                or "console.writeline" or "console.write";

        /// <summary>
        /// Re-render call arguments for a Framework_* extern "C" export:
        /// std::string values become const char* via .c_str(). String literals
        /// (IRConstant) already render as C string literals and pass through.
        /// </summary>
        private List<string> MarshalFrameworkArgs(List<string> rendered, IRCall call)
        {
            if (call == null) return rendered;

            var marshaled = new List<string>(rendered.Count);
            for (int i = 0; i < rendered.Count; i++)
            {
                var arg = rendered[i];
                if (i < call.Arguments.Count)
                {
                    var irArg = call.Arguments[i];
                    var isStringValue = irArg != null && !(irArg is IRConstant) &&
                        string.Equals(irArg.Type?.Name, "String", StringComparison.OrdinalIgnoreCase);
                    if (isStringValue)
                        arg = $"{arg}.c_str()";
                }
                marshaled.Add(arg);
            }
            return marshaled;
        }

        /// <summary>
        /// Names of Functions/Subs the user's program defines — both the qualified form the
        /// IR carries ("M.Run") and its unqualified last segment ("Run"), because a call site
        /// may use either. Rebuilt whenever <see cref="_module"/> changes rather than at each
        /// entry point, so <c>Generate</c> and <c>GenerateSplit</c> cannot drift apart (the
        /// classic both-modes trap).
        /// </summary>
        private readonly HashSet<string> _userFunctionNames =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private IRModule _userFunctionNamesSource;

        /// <summary>
        /// True when the user's program defines a Function/Sub called <paramref name="functionName"/>.
        /// Such a definition SHADOWS a stdlib builtin of the same name — the rule the C# backend
        /// has always enforced (<c>CSharpBackend.StdLibCanHandle</c>'s <c>_userFunctionNames</c>
        /// guard), which this backend was missing entirely: <c>EmitStdLibCall</c> is consulted
        /// before the user-function path, so a user's <c>Function Year(d As DateTime)</c> was
        /// EMITTED but never CALLED (silently answering with <c>d.Year()</c> instead), and a
        /// user's <c>Function Day(n As Integer)</c> lowered to the uncompilable <c>(21).Day()</c>.
        /// </summary>
        private bool IsUserDefinedFunctionName(string functionName)
        {
            if (string.IsNullOrEmpty(functionName) || _module?.Functions == null) return false;

            if (!ReferenceEquals(_userFunctionNamesSource, _module))
            {
                _userFunctionNamesSource = _module;
                _userFunctionNames.Clear();
                foreach (var f in _module.Functions)
                {
                    if (string.IsNullOrEmpty(f.Name)) continue;
                    _userFunctionNames.Add(f.Name);
                    var dot = f.Name.LastIndexOf('.');
                    if (dot >= 0 && dot < f.Name.Length - 1)
                        _userFunctionNames.Add(f.Name.Substring(dot + 1));
                }
            }

            return _userFunctionNames.Contains(functionName);
        }

        /// <remarks>
        /// <c>internal</c> only so <c>NetClaimPredicateTests</c> can assert the claim predicate
        /// against THIS method rather than against a re-inlined copy of its body. Comparing the
        /// predicate to <see cref="HasStdLibEmission"/> alone is circular — both read the same
        /// three helpers — and would stay green if an arm were added here without going through
        /// <see cref="StdLibArm"/>.
        /// </remarks>
        internal string EmitStdLibCall(string functionName, List<string> args, IRCall call = null)
        {
            // A user definition wins over EVERY builtin below — framework exports, the P1
            // static dispatch, and the plain stdlib arms alike — matching the single guard
            // the C# backend puts in front of both of its providers. Returning null here
            // falls through to the regular user-function call in the caller.
            // NOTE this is deliberately checked against the call name AS WRITTEN: a dotted
            // `DateTime.Parse(s)` never matches a user `Function Parse(...)` (the set holds
            // "M.Parse"/"Parse", not "DateTime.Parse"), so static dispatch is unaffected.
            if (IsUserDefinedFunctionName(functionName)) return null;

            // Check game framework functions first (case-insensitive match).
            // Framework exports are extern "C" — none take std::string — so
            // string-typed args are marshaled to const char* via .c_str()
            // (string literals already render as const char* and stay as-is).
            var frameworkCall = EmitFrameworkCall(functionName, MarshalFrameworkArgs(args, call));
            if (frameworkCall != null) return frameworkCall;

            // P1 static dispatch, call form: a
            // dotted call on a NativeOwned type name (`DateTime.Parse(s)`,
            // `Guid.NewGuid()`, `TimeSpan.FromDays(n)`) lowers to the runtime's static
            // member function `BasicLang::X::Member(args)`. StaticProperty covers the
            // parenthesized access form (`DateTime.Now()`); the paren-less property form
            // arrives as an IRFieldAccess and is handled in Visit(IRFieldAccess).
            if (TryGetNativeBclStaticMember(functionName, out var bclTypeName, out var bclStatic))
            {
                return $"BasicLang::{BclCanonicalName(bclTypeName)}::{bclStatic.CppName ?? bclStatic.MemberName}({string.Join(", ", args)})";
            }

            // A type keyword's Shared member (`String.Format(...)`, `Integer.Parse(s)`) → the
            // BasicLang::Prim runtime function. It used to fall through and emit `StringFormat(...)`,
            // a name that exists nowhere — a g++ error after "Compilation successful".
            if (PrimitiveStaticSurface.TryGetDotted(functionName, out var primitive))
                return $"{PrimitiveRuntimeName(primitive)}({string.Join(", ", args)})";

            return StdLibArm(functionName, args, call);
        }

        /// <summary>
        /// The <c>NativeBclSurface</c> static-dispatch branch of <see cref="EmitStdLibCall"/>
        /// (spec §6.5 row (c), historically inline at lines 2234-2246), lifted out so
        /// <see cref="BasicLang.Net.NetClaimPredicate"/> can ask the SAME question the generator
        /// answers instead of re-deriving it. A dotted call on a NativeOwned type name
        /// (<c>DateTime.Parse(s)</c>, <c>Guid.NewGuid()</c>, <c>TimeSpan.FromDays(n)</c>) lowers to
        /// the runtime's static member function <c>BasicLang::X::Member(args)</c>. StaticProperty
        /// covers the parenthesized access form (<c>DateTime.Now()</c>); the paren-less property
        /// form arrives as an IRFieldAccess and is handled in Visit(IRFieldAccess).
        /// </summary>
        /// <summary>The <c>BasicLang::Prim</c> function implementing a <see cref="PrimitiveStaticSurface"/> row.</summary>
        internal static string PrimitiveRuntimeName(PrimitiveStaticSurface.Row row) =>
            $"BasicLang::Prim::{row.TypeName}_{row.MemberName}";

        internal static bool TryGetNativeBclStaticMember(
            string functionName, out string typeName, out NativeBclMember member)
        {
            typeName = null;
            member = null;
            if (string.IsNullOrEmpty(functionName)) return false;

            var dot = functionName.LastIndexOf('.');
            if (dot <= 0 || dot >= functionName.Length - 1) return false;

            var candidateType = functionName.Substring(0, dot);
            var candidateMember = functionName.Substring(dot + 1);
            if (!IsNativeOwnedBclType(candidateType)
                || !NativeBclSurface.TryGetMember(candidateType, candidateMember, out var found)
                || (found.Kind != NativeBclMemberKind.StaticMethod
                    && found.Kind != NativeBclMemberKind.StaticProperty))
            {
                return false;
            }

            typeName = candidateType;
            member = found;
            return true;
        }

        /// <summary>
        /// The plain stdlib arm table — the <c>functionName.ToLower()</c> switch that used to sit
        /// inline at the end of <see cref="EmitStdLibCall"/> (historically lines 2256-2346).
        ///
        /// <para><b>Extracted so there is exactly ONE arm table, not two.</b> Spec §6.5 row (c)
        /// makes "does an arm exist for this call?" a question the claim predicate must answer
        /// identically to the generator, and a predicate carrying its own parallel switch is how
        /// <c>Console.WriteLine</c> silently stops being claimed and every existing program gets
        /// rewritten through the shim. <see cref="HasStdLibEmission"/> calls this method; so does
        /// <see cref="EmitStdLibCall"/>. Static and free of generator state precisely so the
        /// predicate can reach it. Pinned by
        /// <c>NetClaimPredicateTests.RowCUsesTheGeneratorsOwnArmCheckAndCannotDrift</c>.</para>
        /// </summary>
        /// <summary>
        /// True when a conversion intrinsic's first argument is a floating type, i.e. when there
        /// is something to round. Static, like <see cref="StdLibArm"/> itself, so the claim
        /// predicate can reach it.
        /// </summary>
        private static bool Arg0IsFloating(IRCall call) =>
            call != null && call.Arguments.Count > 0 && call.Arguments[0]?.Type?.Name switch
            {
                "Double" or "Single" => true,
                _ => false,
            };

        /// <summary>The C++ type a narrow VB conversion intrinsic (#181) converts to, or null.</summary>
        private static string NarrowConversionCppType(string functionName) => functionName?.ToLowerInvariant() switch
        {
            "cbyte" => "uint8_t",
            "cshort" => "int16_t",
            "csbyte" => "int8_t",
            "cushort" => "uint16_t",
            "cuint" => "uint32_t",
            "culng" => "uint64_t",
            _ => null,
        };

        /// <summary>
        /// <c>CByte</c>/<c>CShort</c>/<c>CSByte</c>/<c>CUShort</c>/<c>CUInt</c>/<c>CULng</c> (#181),
        /// arm for arm what <c>cint</c> does: a floating (or Decimal, or parsed String) argument
        /// rounds HALF-TO-EVEN through <c>std::nearbyint</c>, an integral one is a plain cast, and
        /// a Boolean is True = all bits set at the target's width (VB's CByte(True) is 255).
        /// Out-of-range values are unchecked, exactly as <c>cint</c>'s are on this backend.
        /// </summary>
        private static string NarrowConversionArm(string cppType, string arg, bool arg0IsDecimal,
            bool arg0IsString, bool arg0IsBoolean, IRCall call)
        {
            if (arg0IsBoolean) return $"(({arg}) ? {cppType}(-1) : {cppType}(0))";
            if (arg0IsString) return $"static_cast<{cppType}>(std::nearbyint(BasicLang::VbParseDouble({arg})))";
            if (arg0IsDecimal) return $"static_cast<{cppType}>(std::nearbyint(({arg}).ToDouble()))";
            return Arg0IsFloating(call)
                ? $"static_cast<{cppType}>(std::nearbyint({arg}))"
                : $"static_cast<{cppType}>({arg})";
        }

        /// <summary>
        /// The code <c>Chr</c>/<c>ChrW</c> narrows to an 8-bit <c>char</c>. A CONSTANT code above
        /// U+007F is refused for the reason <see cref="EmitConstant"/> refuses the same character
        /// as a literal: this backend has no lowering for it, and truncating it to a byte is a
        /// silent wrong character. A run-time code cannot be checked here; it shares the existing
        /// String/Char representation gap (a String is UTF-8 bytes on this backend).
        /// </summary>
        private static string ChrCodeArgument(string rendered, IRCall call)
        {
            if (call != null && call.Arguments.Count > 0 && call.Arguments[0] is IRConstant { Value: not null } constant
                && constant.Value is int or long or short or byte or sbyte or ushort or uint or ulong)
            {
                var code = Convert.ToDecimal(constant.Value);
                if (code < 0 || code > 0x7F)
                {
                    throw new CppCapabilityException(new List<string>
                    {
                        $"{call.FunctionName}({constant.Value}) names a character outside U+0000..U+007F, "
                        + "which has no C++ lowering: this backend represents Char as an 8-bit char, "
                        + "so the character would be silently truncated to a single byte. Use an "
                        + "ASCII code, or a String literal."
                    });
                }
            }

            return rendered;
        }

        internal static string StdLibArm(string functionName, List<string> args, IRCall call)
        {
            if (functionName == null) return null;

            // The C* conversion intrinsics (CInt/CLng/CDbl/CSng/CStr/CBool) take the
            // stdlib route here, NOT Visit(IRCast) — on a Decimal-typed argument a
            // static_cast / std::to_string is invalid C++ (the engine deliberately has no
            // conversion operator), so those arms route through the engine instead.
            var arg0IsDecimal = call != null && call.Arguments.Count > 0
                && IsNativeOwnedBclType(call.Arguments[0]?.Type?.Name)
                && call.Arguments[0].Type.Name.Equals("Decimal", StringComparison.OrdinalIgnoreCase);

            // VB's conversion rules where a static_cast is wrong (CType(x, T) lowers to these same
            // calls — IRBuilder.ConversionBuiltinFor): a Boolean converts to a number as
            // True = -1 (static_cast gives 1), and a String is PARSED (static_cast from a string
            // does not compile) — BasicLang::VbParseDouble / VbParseBool, in the BCL runtime.
            var arg0Type = call != null && call.Arguments.Count > 0 ? call.Arguments[0]?.Type?.Name : null;
            var arg0IsString = string.Equals(arg0Type, "String", StringComparison.OrdinalIgnoreCase);
            var arg0IsBoolean = string.Equals(arg0Type, "Boolean", StringComparison.OrdinalIgnoreCase);
            // Ahead of the count-gated block below, and not gated on the count itself:
            // HasStdLibEmission probes this method with EIGHT arguments, and an arm it cannot see
            // is a call the .NET claim predicate takes away from this backend.
            var narrow = NarrowConversionCppType(functionName);
            if (narrow != null && args.Count > 0)
                return NarrowConversionArm(narrow, args[0], arg0IsDecimal, arg0IsString, arg0IsBoolean, call);
            if (args.Count == 1 && (arg0IsString || arg0IsBoolean))
            {
                var vb = (functionName.ToLowerInvariant(), arg0IsString) switch
                {
                    ("cint", true) => $"static_cast<int32_t>(std::nearbyint(BasicLang::VbParseDouble({args[0]})))",
                    ("clng", true) => $"static_cast<int64_t>(std::nearbyint(BasicLang::VbParseDouble({args[0]})))",
                    ("cdbl", true) => $"BasicLang::VbParseDouble({args[0]})",
                    ("csng", true) => $"static_cast<float>(BasicLang::VbParseDouble({args[0]}))",
                    ("cbool", true) => $"BasicLang::VbParseBool({args[0]})",
                    ("cint", false) => $"(({args[0]}) ? int32_t(-1) : int32_t(0))",
                    ("clng", false) => $"(({args[0]}) ? int64_t(-1) : int64_t(0))",
                    ("cdbl", false) => $"(({args[0]}) ? -1.0 : 0.0)",
                    ("csng", false) => $"(({args[0]}) ? -1.0f : 0.0f)",
                    _ => null
                };
                if (vb != null) return vb;
            }

            return functionName.ToLower() switch
            {
                // EVERY cout surface widens Byte/SByte the same way (see NumericPrintArg,
                // spec §14.6) — a split where PrintLine printed 'A' and Console.WriteLine
                // printed 65 would be a fresh internal inconsistency.
                "print" => $"cout << {NumericPrintArg(args[0], call, 0)}",
                "printline" => $"cout << {NumericPrintArg(args[0], call, 0)} << endl",
                // .NET Console surface (console-app template parity).
                "console.writeline" => args.Count == 0 ? "cout << endl" : $"cout << {NumericPrintArg(args[0], call, 0)} << endl",
                "console.write" => args.Count == 0 ? "cout << \"\"" : $"cout << {NumericPrintArg(args[0], call, 0)}",
                "readline" => "([](){ string s; getline(cin, s); return s; })()",
                "len" => $"static_cast<int32_t>({args[0]}.length())",
                "left" => $"{args[0]}.substr(0, {args[1]})",
                "right" => $"{args[0]}.substr({args[0]}.length() - {args[1]})",
                "mid" => $"{args[0]}.substr({args[1]} - 1, {args[2]})",
                "trim" => $"([](string s){{ auto start = s.find_first_not_of(\" \\t\"); auto end = s.find_last_not_of(\" \\t\"); return start == string::npos ? \"\" : s.substr(start, end - start + 1); }})({args[0]})",
                "ucase" => $"([](string s){{ transform(s.begin(), s.end(), s.begin(), ::toupper); return s; }})({args[0]})",
                "lcase" => $"([](string s){{ transform(s.begin(), s.end(), s.begin(), ::tolower); return s; }})({args[0]})",
                "instr" => $"static_cast<int32_t>({args[0]}.find({args[1]}) + 1)",
                // #181. Char is an 8-bit `char` here (see EmitConstant's refusal of a non-ASCII
                // literal), so a code is read UNSIGNED — a signed char would answer negative.
                "asc" or "ascw" => string.Equals(arg0Type, "Char", StringComparison.OrdinalIgnoreCase)
                    ? $"static_cast<int32_t>(static_cast<unsigned char>({args[0]}))"
                    : $"static_cast<int32_t>(static_cast<unsigned char>(std::string({args[0]}).at(0)))",
                "chr" or "chrw" => $"static_cast<char>({ChrCodeArgument(args[0], call)})",
                "replace" => $"([](string s, const string& from, const string& to){{ size_t pos = 0; while ((pos = s.find(from, pos)) != string::npos) {{ s.replace(pos, from.length(), to); pos += to.length(); }} return s; }})({args[0]}, {args[1]}, {args[2]})",
                "abs" => $"abs({args[0]})",
                "sqrt" => $"sqrt({args[0]})",
                "pow" => $"pow({args[0]}, {args[1]})",
                "sin" => $"sin({args[0]})",
                "cos" => $"cos({args[0]})",
                "tan" => $"tan({args[0]})",
                "log" => $"log({args[0]})",
                "exp" => $"exp({args[0]})",
                "floor" => $"floor({args[0]})",
                "ceiling" => $"ceil({args[0]})",
                "round" => $"round({args[0]})",
                "min" => $"min({args[0]}, {args[1]})",
                "max" => $"max({args[0]}, {args[1]})",
                // Decimal → integral goes through ToDouble() and then the C++ cast, which
                // truncates toward zero — the SAME convention every other C* arm here has
                // always used (this backend's `cint` on a Double truncates too).
                // PRE-EXISTING cross-backend divergence, NOT introduced by P1 and not
                // Decimal-specific: the C# backend emits Convert.ToInt32, which ROUNDS.
                // Use CType(x, Integer) — truncating on both backends — when parity matters.
                // Precision note: ToDouble is exact to 15 significant digits, so a
                // >15-digit Decimal narrows approximately.
                // ⛔ ROUNDS HALF-TO-EVEN via nearbyint, because a bare static_cast TRUNCATES and
                // that is not what CInt means. Measured across the backends on
                // CInt(7.5)/CInt(8.5)/CInt(7.9)/CInt(-7.5): C# emits Convert.ToInt32 and printed
                // 8,8,8,-8 (the VB answer), while MSIL, JavaScript and C++ all printed 7,8,7,-7.
                // std::nearbyint under the default FE_TONEAREST mode matches Convert.ToInt32 on
                // all ten values checked, midpoints included (8.5 -> 8, 2.5 -> 2, -8.5 -> -8),
                // which is what separates it from round() — round() is AwayFromZero and would
                // answer 9 for 8.5.
                //
                // ⚠ Only for a FLOATING argument: `CInt(someInteger)` has nothing to round, and
                // routing a 64-bit integer through a double would lose precision above 2^53.
                "cint" => arg0IsDecimal
                    ? $"static_cast<int32_t>(std::nearbyint(({args[0]}).ToDouble()))"
                    : Arg0IsFloating(call)
                        ? $"static_cast<int32_t>(std::nearbyint({args[0]}))"
                        : $"static_cast<int32_t>({args[0]})",
                "clng" => arg0IsDecimal
                    ? $"static_cast<int64_t>(std::nearbyint(({args[0]}).ToDouble()))"
                    : Arg0IsFloating(call)
                        ? $"static_cast<int64_t>(std::nearbyint({args[0]}))"
                        : $"static_cast<int64_t>({args[0]})",
                "cdbl" => arg0IsDecimal
                    ? $"({args[0]}).ToDouble()"
                    : $"static_cast<double>({args[0]})",
                "csng" => arg0IsDecimal
                    ? $"static_cast<float>(({args[0]}).ToDouble())"
                    : $"static_cast<float>({args[0]})",
                // ⛔ `to_string` was the WRONG default here: std::to_string has no bool overload,
                // so CStr(someBoolean) resolved to the INT overload and the native binary printed
                // "1"/"0" where VB prints "True"/"False" (verified against real vbc, not against
                // the C# backend). Routed through the one shared stringifier so this arm cannot
                // drift from Concat and the ToString shim again.
                //
                // The `call != null` path matters: HasStdLibEmission and NetClaimPredicateTests
                // both invoke this arm with a NULL call to probe arm EXISTENCE, so a null there
                // must fall through to the old text rather than dereference.
                "cstr" => StringifyForText(
                        call != null && call.Arguments.Count > 0 ? call.Arguments[0] : null,
                        args[0])
                    ?? (arg0IsDecimal ? $"({args[0]}).ToString()" : $"to_string({args[0]})"),
                // .NET Convert.ToBoolean(decimal) is `value != 0`; IsZeroMag() is the exact
                // magnitude test (and treats a canonicalized -0 as zero, like .NET).
                "cbool" => arg0IsDecimal
                    ? $"(!({args[0]}).IsZeroMag())"
                    : $"static_cast<bool>({args[0]} != 0)",
                // ---- VB date/time stdlib (spec §7, P1 Task 12). The analyzer
                // registrations (Task 5) copied the repo's C# StdLib function table
                // VERBATIM, and these emissions mirror StdLib/CSharpStdLib.cs's
                // EmitDateTimeCall arm-for-arm so the two backends agree:
                //   DateAdd(date, interval, number) / DateDiff(date1, date2, interval)
                //   — the repo table's argument order, NOT classic VB's.
                //   DateDiff returns Integer (the repo table again), so every branch
                //   narrows exactly where the C# emission's `(int)` does.
                "now" => "BasicLang::DateTime::Now()",
                "today" => "BasicLang::DateTime::Today()",
                "year" => $"({args[0]}).Year()",
                "month" => $"({args[0]}).Month()",
                "day" => $"({args[0]}).Day()",
                "hour" => $"({args[0]}).Hour()",
                "minute" => $"({args[0]}).Minute()",
                "second" => $"({args[0]}).Second()",
                "dateadd" => EmitVbDateAdd(args[0], args[1], args[2]),
                "datediff" => EmitVbDateDiff(args[0], args[1], args[2]),
                "formatdate" => $"({args[0]}).ToString({args[1]})",
                // String return, matching the analyzer registration and the C#
                // backend's `Guid.NewGuid().ToString()`.
                "newguid" => "BasicLang::Guid::NewGuid().ToString()",
                "ubound" => $"(static_cast<int32_t>({args[0]}.size()) - 1)",
                "lbound" => "0",
                "rnd" => "(static_cast<double>(rand()) / RAND_MAX)",
                "randomize" => "srand(time(nullptr))",
                _ => null
            };
        }

        /// <summary>
        /// Lowercase an interval-part string IN PLACE, ASCII-only — the C++ counterpart of
        /// the C# emission's <c>interval.ToLower()</c>. Written as an explicit range-for
        /// rather than <c>std::transform(..., ::tolower)</c> so the emitted lambda depends
        /// on no header the generator does not already emit unconditionally
        /// (<c>&lt;cctype&gt;</c> is not in that set).
        /// </summary>
        private const string LowercaseIntervalStmt =
            "for (char& bl_c : bl_iv) if (bl_c >= 'A' && bl_c <= 'Z') bl_c = static_cast<char>(bl_c - 'A' + 'a'); ";

        /// <summary>
        /// <c>DateAdd(date, interval, number)</c> — spec §7 / §14.3. The accepted
        /// interval-part set is EXACTLY the one <c>CSharpStdLib.EmitDateAdd</c> accepts,
        /// compared case-insensitively as its <c>.ToLower()</c> does:
        /// <c>d</c> days, <c>m</c> months, <c>y</c> years, <c>h</c> hours,
        /// <c>n</c> minutes, <c>s</c> seconds.
        ///
        /// An UNRECOGNIZED interval is deliberately NOT a runtime throw: the C# emission's
        /// switch has a <c>_ =&gt; date</c> default, so the repo's cross-backend contract is
        /// "returns the date unchanged". Mirroring that is the whole point of this arm;
        /// diverging into a <c>std::runtime_error</c> would break the Task 13 parity oracle.
        ///
        /// Emitted as an immediately-invoked NON-capturing lambda, which binds each argument
        /// to a parameter EXACTLY ONCE. The argument that makes this matter is the INTERVAL,
        /// not the date: an inlined if-chain would have to place the interval expression in
        /// up to six conditions and re-run the ASCII-lowercase transform on each, whereas the
        /// taken branch evaluates the date exactly once either way (the same reason the C#
        /// emission gets away with textually repeating <c>{date}</c> across its switch arms).
        /// </summary>
        private static string EmitVbDateAdd(string date, string interval, string number) =>
            "([](const BasicLang::DateTime& bl_d, std::string bl_iv, int32_t bl_n) -> BasicLang::DateTime { "
            + LowercaseIntervalStmt
            + "if (bl_iv == \"d\") return bl_d.AddDays(bl_n); "
            + "if (bl_iv == \"m\") return bl_d.AddMonths(bl_n); "
            + "if (bl_iv == \"y\") return bl_d.AddYears(bl_n); "
            + "if (bl_iv == \"h\") return bl_d.AddHours(bl_n); "
            + "if (bl_iv == \"n\") return bl_d.AddMinutes(bl_n); "
            + "if (bl_iv == \"s\") return bl_d.AddSeconds(bl_n); "
            + "return bl_d; })"
            + $"({date}, {interval}, {number})";

        /// <summary>
        /// <c>DateDiff(date1, date2, interval)</c> — the repo's argument order (date1 is the
        /// EARLIER operand; the result is date2 − date1). Same interval-part set as
        /// <see cref="EmitVbDateAdd"/>, and the same non-throwing default: an unrecognized
        /// interval yields 0, exactly as <c>CSharpStdLib.EmitDateDiff</c>'s <c>_ =&gt; 0</c>.
        /// The month/year arms are calendar differences (not elapsed time), matching the C#
        /// emission's <c>(y2−y1)*12 + m2 − m1</c> and <c>y2 − y1</c>.
        /// </summary>
        private static string EmitVbDateDiff(string date1, string date2, string interval) =>
            "([](const BasicLang::DateTime& bl_d1, const BasicLang::DateTime& bl_d2, std::string bl_iv) -> int32_t { "
            + LowercaseIntervalStmt
            + "if (bl_iv == \"d\") return static_cast<int32_t>((bl_d2 - bl_d1).TotalDays()); "
            + "if (bl_iv == \"m\") return (bl_d2.Year() - bl_d1.Year()) * 12 + bl_d2.Month() - bl_d1.Month(); "
            + "if (bl_iv == \"y\") return bl_d2.Year() - bl_d1.Year(); "
            + "if (bl_iv == \"h\") return static_cast<int32_t>((bl_d2 - bl_d1).TotalHours()); "
            + "if (bl_iv == \"n\") return static_cast<int32_t>((bl_d2 - bl_d1).TotalMinutes()); "
            + "if (bl_iv == \"s\") return static_cast<int32_t>((bl_d2 - bl_d1).TotalSeconds()); "
            + "return 0; })"
            + $"({date1}, {date2}, {interval})";

        /// <summary>
        /// Emit calls to the VisualGameStudioEngine C DLL functions.
        /// These map directly to Framework_* exports from framework.h.
        /// </summary>
        private string EmitFrameworkCall(string functionName, List<string> args)
        {
            var result = FrameworkCallExpression(functionName, args);

            if (result != null)
            {
                _usesFramework = true;
                // Extract the C function name from the result (everything before the first '(')
                var parenIdx = result.IndexOf('(');
                if (parenIdx > 0)
                    _frameworkFunctionsUsed.Add(result.Substring(0, parenIdx));
            }

            return result;
        }

        /// <summary>
        /// The game-framework arm table, split out of <see cref="EmitFrameworkCall"/> so it can be
        /// asked WITHOUT its side effects (<c>_usesFramework</c> and <c>_frameworkFunctionsUsed</c>,
        /// which decide whether the generated translation unit declares the Framework_* externs).
        /// <see cref="HasStdLibEmission"/> — and through it spec §6.5's claim predicate — needs the
        /// answer only; marking the framework as used because a PREDICATE asked would emit extern
        /// declarations into programs that never call the engine.
        ///
        /// <para>Every arm key here is a bare, undotted name, so this can never claim a
        /// <c>Type.Member</c> call. It is still consulted by <see cref="HasStdLibEmission"/> rather
        /// than assumed away, because "no arm has a dot" is a property of this table that a future
        /// edit could change silently.</para>
        /// </summary>
        internal static string FrameworkCallExpression(string functionName, List<string> args)
        {
            var allArgs = string.Join(", ", args);

            return functionName switch
            {
                // Core
                "GameInit" => $"Framework_Initialize({allArgs})",
                "GameShutdown" => "Framework_Shutdown()",
                "GameBeginFrame" => "Framework_BeginDrawing()",
                "GameEndFrame" => "Framework_EndDrawing()",
                "GameShouldClose" => "Framework_ShouldClose()",
                "GameGetDeltaTime" => "Framework_GetDeltaTime()",
                "GameGetFPS" => "Framework_GetFPS()",

                // Input
                "IsKeyPressed" => $"Framework_IsKeyPressed({allArgs})",
                "IsKeyDown" => $"Framework_IsKeyDown({allArgs})",
                "IsKeyReleased" => $"Framework_IsKeyReleased({allArgs})",
                "IsMouseButtonPressed" => $"Framework_IsMouseButtonPressed({allArgs})",
                "IsMouseButtonDown" => $"Framework_IsMouseButtonDown({allArgs})",
                "GetMouseX" => "Framework_GetMouseX()",
                "GetMouseY" => "Framework_GetMouseY()",

                // Drawing
                "ClearBackground" => $"Framework_ClearBackground((uint8_t)({GetArg(args, 0)}), (uint8_t)({GetArg(args, 1)}), (uint8_t)({GetArg(args, 2)}), 255)",
                "DrawRectangle" => $"Framework_DrawRectangle({GetArg(args, 0)}, {GetArg(args, 1)}, {GetArg(args, 2)}, {GetArg(args, 3)}, (uint8_t)({GetArg(args, 4)}), (uint8_t)({GetArg(args, 5)}), (uint8_t)({GetArg(args, 6)}), (uint8_t)({GetArg(args, 7)}))",
                "DrawCircle" => $"Framework_DrawCircle({GetArg(args, 0)}, {GetArg(args, 1)}, {GetArg(args, 2)}, (uint8_t)({GetArg(args, 3)}), (uint8_t)({GetArg(args, 4)}), (uint8_t)({GetArg(args, 5)}), (uint8_t)({GetArg(args, 6)}))",
                "DrawLine" => $"Framework_DrawLine({GetArg(args, 0)}, {GetArg(args, 1)}, {GetArg(args, 2)}, {GetArg(args, 3)}, (uint8_t)({GetArg(args, 4)}), (uint8_t)({GetArg(args, 5)}), (uint8_t)({GetArg(args, 6)}), (uint8_t)({GetArg(args, 7)}))",
                "DrawText" => $"Framework_DrawText({GetArg(args, 0)}, {GetArg(args, 1)}, {GetArg(args, 2)}, {GetArg(args, 3)}, (uint8_t)({GetArg(args, 4)}), (uint8_t)({GetArg(args, 5)}), (uint8_t)({GetArg(args, 6)}), (uint8_t)({GetArg(args, 7)}))",
                "DrawRectangleLines" => $"Framework_DrawRectangleLines({GetArg(args, 0)}, {GetArg(args, 1)}, {GetArg(args, 2)}, {GetArg(args, 3)}, (uint8_t)({GetArg(args, 4)}), (uint8_t)({GetArg(args, 5)}), (uint8_t)({GetArg(args, 6)}), (uint8_t)({GetArg(args, 7)}))",
                "DrawCircleLines" => $"Framework_DrawCircleLines({GetArg(args, 0)}, {GetArg(args, 1)}, {GetArg(args, 2)}, (uint8_t)({GetArg(args, 3)}), (uint8_t)({GetArg(args, 4)}), (uint8_t)({GetArg(args, 5)}), (uint8_t)({GetArg(args, 6)}))",
                "DrawTriangle" => $"Framework_DrawTriangle({allArgs})",
                "DrawTriangleLines" => $"Framework_DrawTriangleLines({allArgs})",
                "DrawFPS" => $"Framework_DrawFPS({allArgs})",

                // Textures
                "LoadTexture" => $"Framework_LoadTexture({allArgs})",
                "UnloadTexture" => $"Framework_UnloadTexture({allArgs})",
                "DrawTexture" => $"Framework_DrawTextureSimple({GetArg(args, 0)}, {GetArg(args, 1)}, {GetArg(args, 2)}, (uint8_t)({GetArg(args, 3)}), (uint8_t)({GetArg(args, 4)}), (uint8_t)({GetArg(args, 5)}), (uint8_t)({GetArg(args, 6)}))",
                "DrawTextureEx" => $"Framework_DrawTextureEx({allArgs})",

                // Entities
                "CreateEntity" => "Framework_Entity_Create()",
                "DestroyEntity" => $"Framework_Entity_Destroy({allArgs})",
                "EntitySetPosition" => $"Framework_Entity_SetPosition({allArgs})",
                "EntityGetX" => $"Framework_Entity_GetPositionX({allArgs})",
                "EntityGetY" => $"Framework_Entity_GetPositionY({allArgs})",
                "EntitySetVelocity" => $"Framework_Entity_SetVelocity({allArgs})",
                "EntitySetSprite" => $"Framework_Entity_SetSprite({allArgs})",
                "EntitySetCollider" => $"Framework_Entity_SetColliderBox({allArgs})",
                "EntityIsActive" => $"Framework_Entity_IsActive({allArgs})",
                "EntitySetActive" => $"Framework_Entity_SetActive({allArgs})",

                // Audio
                "LoadSound" => $"Framework_LoadSound({allArgs})",
                "PlaySound" => $"Framework_PlaySound({allArgs})",
                "StopSound" => $"Framework_StopSound({allArgs})",
                "SetSoundVolume" => $"Framework_SetSoundVolume({allArgs})",
                "LoadMusic" => $"Framework_LoadMusic({allArgs})",
                "PlayMusic" => $"Framework_PlayMusic({allArgs})",
                "StopMusic" => $"Framework_StopMusic({allArgs})",

                // Audio Init
                "InitAudio" => "Framework_InitAudio()",
                "CloseAudio" => "Framework_CloseAudio()",
                "SetMasterVolume" => $"Framework_SetMasterVolume({allArgs})",

                // Time
                "SetTargetFPS" => $"Framework_SetTargetFPS({allArgs})",
                "GetFrameTime" => "Framework_GetFrameTime()",
                "GetTime" => "Framework_GetTime()",
                "SetTimeScale" => $"Framework_SetTimeScale({allArgs})",
                "GetTimeScale" => "Framework_GetTimeScale()",

                // Camera
                "CameraSetPosition" => $"Framework_Camera_SetPosition({allArgs})",
                "CameraSetZoom" => $"Framework_Camera_SetZoom({allArgs})",
                "CameraFollow" => $"Framework_Camera_FollowEntity({allArgs})",
                "CameraBeginMode" => "Framework_Camera_BeginMode()",
                "CameraEndMode" => "Framework_Camera_EndMode()",
                "CameraUpdate" => $"Framework_Camera_Update({allArgs})",
                "CameraReset" => "Framework_Camera_Reset()",
                "CameraSetTarget" => $"Framework_Camera_SetTarget({allArgs})",
                "CameraSetOffset" => $"Framework_Camera_SetOffset({allArgs})",
                "CameraSetRotation" => $"Framework_Camera_SetRotation({allArgs})",
                "CameraGetZoom" => "Framework_Camera_GetZoom()",
                "CameraGetRotation" => "Framework_Camera_GetRotation()",
                "CameraPanTo" => $"Framework_Camera_PanTo({allArgs})",
                "CameraZoomTo" => $"Framework_Camera_ZoomTo({allArgs})",
                "CameraSetBounds" => $"Framework_Camera_SetBounds({allArgs})",
                "CameraSetBoundsEnabled" => $"Framework_Camera_SetBoundsEnabled({allArgs})",
                "CameraSetFollowLerp" => $"Framework_Camera_SetFollowLerp({allArgs})",
                "CameraShake" => $"Framework_Camera_Shake({allArgs})",

                // Cursor
                "ShowCursor" => "Framework_ShowCursor()",
                "HideCursor" => "Framework_HideCursor()",
                "IsCursorHidden" => "Framework_IsCursorHidden()",
                "SetMousePosition" => $"Framework_SetMousePosition({allArgs})",
                "GetMouseWheelMove" => "Framework_GetMouseWheelMove()",

                // Update
                "GameUpdate" => "Framework_Update()",

                _ => null
            };
        }

        /// <summary>
        /// Spec §6.5 row (c)'s second half: does <paramref name="functionName"/> have a native emit
        /// arm at all? True iff <see cref="EmitStdLibCall"/> would return non-null for it through
        /// any of its three providers — <see cref="FrameworkCallExpression"/>,
        /// <see cref="TryGetNativeBclStaticMember"/>, or <see cref="StdLibArm"/>.
        ///
        /// <para><b>This is the anti-drift seam and the reason those three are static.</b> The
        /// claim predicate must not carry its own copy of the arm table: reading "claimed" as
        /// "registry + CppCapabilityChecker" and losing <c>Console.WriteLine</c> would route every
        /// existing program's output through the shim.</para>
        ///
        /// <para><b>The module-shadowing guard is deliberately NOT applied.</b>
        /// <see cref="EmitStdLibCall"/> first checks <see cref="IsUserDefinedFunctionName"/>, which
        /// depends on the module being generated; this asks only whether a BUILTIN arm exists. A
        /// user function shadowing a builtin is dispatched as a user function and never reaches
        /// the shim either, so the narrower question is the safe one — and it keeps the predicate a
        /// pure function of the name, which is what lets the analyzer call it before any module
        /// exists.</para>
        ///
        /// <para>Arguments are placeholders: no arm's EXISTENCE depends on argument values. Eight
        /// is exactly the highest count any arm reads — <see cref="FrameworkCallExpression"/>'s
        /// <c>DrawRectangle</c>/<c>DrawLine</c>/<c>DrawText</c>/<c>DrawRectangleLines</c> read
        /// <c>GetArg(args, 7)</c>, well past <see cref="StdLibArm"/>'s highest direct index
        /// (<c>args[2]</c>, in <c>mid</c>/<c>replace</c>/<c>dateadd</c>/<c>datediff</c>). Do NOT
        /// shrink this array below 8: <see cref="StdLibArm"/> indexes <c>args</c> DIRECTLY and
        /// would throw, and <c>GetArg</c>'s tolerance does not cover it. <c>call</c> is null, which
        /// only makes the Decimal-aware C* arms pick their non-Decimal shape — still non-null.</para>
        /// </summary>
        internal static bool HasStdLibEmission(string functionName)
        {
            if (string.IsNullOrEmpty(functionName)) return false;

            return FrameworkCallExpression(functionName, ArmProbeArgs) != null
                   || TryGetNativeBclStaticMember(functionName, out _, out _)
                   || PrimitiveStaticSurface.TryGetDotted(functionName, out _)
                   || StdLibArm(functionName, ArmProbeArgs, null) != null;
        }

        private static readonly List<string> ArmProbeArgs =
            new List<string> { "a", "a", "a", "a", "a", "a", "a", "a" };

        /// <summary>
        /// Map of Framework_* function name to its C declaration (without __declspec).
        /// These match the signatures in VisualGameStudioEngine/framework.h. Shared by the
        /// legacy used-only extern insert (Generate) and the full-catalog runtime header
        /// (GenerateSplit, D5).
        /// </summary>
        private static readonly Dictionary<string, string> FrameworkSignatures
            = new Dictionary<string, string>
            {
                // Core
                ["Framework_Initialize"] = "bool Framework_Initialize(int width, int height, const char* title)",
                ["Framework_Update"] = "void Framework_Update()",
                ["Framework_ShouldClose"] = "bool Framework_ShouldClose()",
                ["Framework_Shutdown"] = "void Framework_Shutdown()",
                ["Framework_BeginDrawing"] = "void Framework_BeginDrawing()",
                ["Framework_EndDrawing"] = "void Framework_EndDrawing()",
                ["Framework_ClearBackground"] = "void Framework_ClearBackground(unsigned char r, unsigned char g, unsigned char b, unsigned char a)",

                // Timing
                ["Framework_SetTargetFPS"] = "void Framework_SetTargetFPS(int fps)",
                ["Framework_GetFrameTime"] = "float Framework_GetFrameTime()",
                ["Framework_GetDeltaTime"] = "float Framework_GetDeltaTime()",
                ["Framework_GetTime"] = "double Framework_GetTime()",
                ["Framework_GetFPS"] = "int Framework_GetFPS()",

                // Input - Keyboard
                ["Framework_IsKeyPressed"] = "bool Framework_IsKeyPressed(int key)",
                ["Framework_IsKeyDown"] = "bool Framework_IsKeyDown(int key)",
                ["Framework_IsKeyReleased"] = "bool Framework_IsKeyReleased(int key)",

                // Input - Mouse
                ["Framework_IsMouseButtonPressed"] = "bool Framework_IsMouseButtonPressed(int button)",
                ["Framework_IsMouseButtonDown"] = "bool Framework_IsMouseButtonDown(int button)",
                ["Framework_GetMouseX"] = "int Framework_GetMouseX()",
                ["Framework_GetMouseY"] = "int Framework_GetMouseY()",
                ["Framework_GetMouseWheelMove"] = "float Framework_GetMouseWheelMove()",

                // Cursor
                ["Framework_ShowCursor"] = "void Framework_ShowCursor()",
                ["Framework_HideCursor"] = "void Framework_HideCursor()",

                // Drawing - Shapes
                ["Framework_DrawText"] = "void Framework_DrawText(const char* text, int x, int y, int fontSize, unsigned char r, unsigned char g, unsigned char b, unsigned char a)",
                ["Framework_DrawRectangle"] = "void Framework_DrawRectangle(int x, int y, int width, int height, unsigned char r, unsigned char g, unsigned char b, unsigned char a)",
                ["Framework_DrawRectangleLines"] = "void Framework_DrawRectangleLines(int x, int y, int width, int height, unsigned char r, unsigned char g, unsigned char b, unsigned char a)",
                ["Framework_DrawCircle"] = "void Framework_DrawCircle(int centerX, int centerY, float radius, unsigned char r, unsigned char g, unsigned char b, unsigned char a)",
                ["Framework_DrawCircleLines"] = "void Framework_DrawCircleLines(int centerX, int centerY, float radius, unsigned char r, unsigned char g, unsigned char b, unsigned char a)",
                ["Framework_DrawLine"] = "void Framework_DrawLine(int startX, int startY, int endX, int endY, unsigned char r, unsigned char g, unsigned char b, unsigned char a)",
                ["Framework_DrawTriangle"] = "void Framework_DrawTriangle(int x1, int y1, int x2, int y2, int x3, int y3, unsigned char r, unsigned char g, unsigned char b, unsigned char a)",
                ["Framework_DrawTriangleLines"] = "void Framework_DrawTriangleLines(int x1, int y1, int x2, int y2, int x3, int y3, unsigned char r, unsigned char g, unsigned char b, unsigned char a)",
                ["Framework_DrawFPS"] = "void Framework_DrawFPS(int x, int y)",

                // Textures
                ["Framework_LoadTexture"] = "int Framework_LoadTexture(const char* fileName)",
                ["Framework_UnloadTexture"] = "void Framework_UnloadTexture(int texture)",
                ["Framework_DrawTextureSimple"] = "void Framework_DrawTextureSimple(int texture, int posX, int posY, unsigned char r, unsigned char g, unsigned char b, unsigned char a)",
                ["Framework_DrawTextureEx"] = "void Framework_DrawTextureEx(int texture, float posX, float posY, float rotation, float scale, unsigned char r, unsigned char g, unsigned char b, unsigned char a)",

                // Entities
                ["Framework_Entity_Create"] = "int Framework_Entity_Create()",
                ["Framework_Entity_Destroy"] = "void Framework_Entity_Destroy(int id)",
                ["Framework_Entity_SetPosition"] = "void Framework_Entity_SetPosition(int id, float x, float y)",
                ["Framework_Entity_GetPositionX"] = "float Framework_Entity_GetPositionX(int id)",
                ["Framework_Entity_GetPositionY"] = "float Framework_Entity_GetPositionY(int id)",
                ["Framework_Entity_SetVelocity"] = "void Framework_Entity_SetVelocity(int id, float vx, float vy)",
                ["Framework_Entity_SetSprite"] = "void Framework_Entity_SetSprite(int id, int texture)",
                ["Framework_Entity_SetColliderBox"] = "void Framework_Entity_SetColliderBox(int id, float w, float h)",
                ["Framework_Entity_IsActive"] = "bool Framework_Entity_IsActive(int id)",
                ["Framework_Entity_SetActive"] = "void Framework_Entity_SetActive(int id, bool active)",

                // Audio
                ["Framework_InitAudio"] = "bool Framework_InitAudio()",
                ["Framework_LoadSound"] = "int Framework_LoadSound(const char* file)",
                ["Framework_PlaySound"] = "void Framework_PlaySound(int handle)",
                ["Framework_StopSound"] = "void Framework_StopSound(int handle)",
                ["Framework_SetSoundVolume"] = "void Framework_SetSoundVolume(int handle, float volume)",
                ["Framework_LoadMusic"] = "int Framework_LoadMusic(const char* file)",
                ["Framework_PlayMusic"] = "void Framework_PlayMusic(int handle)",
                ["Framework_StopMusic"] = "void Framework_StopMusic(int handle)",

                // Audio extras
                ["Framework_CloseAudio"] = "void Framework_CloseAudio()",
                ["Framework_SetMasterVolume"] = "void Framework_SetMasterVolume(float volume)",

                // Camera
                ["Framework_Camera_SetPosition"] = "void Framework_Camera_SetPosition(float x, float y)",
                ["Framework_Camera_SetTarget"] = "void Framework_Camera_SetTarget(float x, float y)",
                ["Framework_Camera_SetRotation"] = "void Framework_Camera_SetRotation(float rotation)",
                ["Framework_Camera_SetZoom"] = "void Framework_Camera_SetZoom(float zoom)",
                ["Framework_Camera_SetOffset"] = "void Framework_Camera_SetOffset(float x, float y)",
                ["Framework_Camera_GetZoom"] = "float Framework_Camera_GetZoom()",
                ["Framework_Camera_GetRotation"] = "float Framework_Camera_GetRotation()",
                ["Framework_Camera_FollowEntity"] = "void Framework_Camera_FollowEntity(int entity)",
                ["Framework_Camera_BeginMode"] = "void Framework_Camera_BeginMode()",
                ["Framework_Camera_EndMode"] = "void Framework_Camera_EndMode()",
                ["Framework_Camera_Update"] = "void Framework_Camera_Update(float dt)",
                ["Framework_Camera_Reset"] = "void Framework_Camera_Reset()",
                ["Framework_Camera_PanTo"] = "void Framework_Camera_PanTo(float worldX, float worldY, float duration)",
                ["Framework_Camera_ZoomTo"] = "void Framework_Camera_ZoomTo(float targetZoom, float duration)",
                ["Framework_Camera_SetBounds"] = "void Framework_Camera_SetBounds(float minX, float minY, float maxX, float maxY)",
                ["Framework_Camera_SetBoundsEnabled"] = "void Framework_Camera_SetBoundsEnabled(bool enabled)",
                ["Framework_Camera_SetFollowLerp"] = "void Framework_Camera_SetFollowLerp(float lerpSpeed)",
                ["Framework_Camera_Shake"] = "void Framework_Camera_Shake(float intensity, float duration)",

                // Timing extras
                ["Framework_SetTimeScale"] = "void Framework_SetTimeScale(float scale)",
                ["Framework_GetTimeScale"] = "float Framework_GetTimeScale()",

                // Cursor extras
                ["Framework_IsCursorHidden"] = "bool Framework_IsCursorHidden()",
                ["Framework_SetMousePosition"] = "void Framework_SetMousePosition(int x, int y)",
            };

        /// <summary>
        /// Generate extern "C" declarations for Framework_* functions used in the code.
        /// </summary>
        private string GenerateFrameworkExternDeclarations()
        {
            var sb = new StringBuilder();
            sb.AppendLine("// VisualGameStudioEngine framework function declarations");
            sb.AppendLine("// Link with VisualGameStudioEngine.dll");
            sb.AppendLine("#ifdef _WIN32");
            sb.AppendLine("#define FRAMEWORK_API __declspec(dllimport)");
            sb.AppendLine("#else");
            sb.AppendLine("#define FRAMEWORK_API");
            sb.AppendLine("#endif");
            sb.AppendLine();
            sb.AppendLine("extern \"C\" {");

            foreach (var funcName in _frameworkFunctionsUsed.OrderBy(f => f))
            {
                if (FrameworkSignatures.TryGetValue(funcName, out var sig))
                {
                    sb.AppendLine($"    FRAMEWORK_API {sig};");
                }
                else
                {
                    // Unknown function — emit a compiler error so it's caught at build time
                    sb.AppendLine($"    #error \"Unknown framework function: {funcName} — declaration not found, check framework.h\"");
                }
            }

            sb.AppendLine("}");
            return sb.ToString();
        }

        /// <summary>
        /// A <c>Return</c>, running every Finally it leaves first.
        ///
        /// <para>⛔ A C++ <c>return</c> out of a try block runs no handler, and the Finally was only
        /// ever copied onto the normal and the exceptional (<c>catch (...)</c>) exits — so a
        /// <c>Return</c> inside a Try or Catch SKIPPED its Finally. MEASURED on master
        /// <c>c30d52e5</c>: <c>Try : If n = 1 Then Return 10 : Finally : Print "finally"</c>
        /// returned 10 and printed nothing, where .NET runs the Finally. A Return leaves every
        /// open frame, so it carries a copy of each, innermost first (<see cref="EmitFinallyCopies"/>).
        /// The value is taken BEFORE the Finally runs, as in .NET: a Finally that assigns the
        /// returned variable does not change what is returned.</para>
        /// </summary>
        public override void Visit(IRReturn ret)
        {
            if (_finallyFrames.Count == 0)
            {
                EmitReturn(ret.Value == null ? null : GetValueName(ret.Value));
                return;
            }

            WriteLine("{");
            Indent();
            string value = null;
            if (ret.Value != null && _currentFunction?.IsIterator != true)
            {
                value = $"__blReturn{_finallyExitCopies}";
                WriteLine($"auto {value} = {GetValueName(ret.Value)};");
            }
            var leaving = new List<IRTryCatch>();
            for (int k = _finallyFrames.Count - 1; k >= 0; k--)
                leaving.Add(_finallyFrames[k].Try);
            EmitFinallyCopies(leaving);
            EmitReturn(value);
            Unindent();
            WriteLine("}");
        }

        /// <summary>The return statement itself, <paramref name="value"/> already rendered (or null).</summary>
        private void EmitReturn(string value)
        {
            // Coroutines must end with co_return, never a plain return
            if (_currentFunction != null && _currentFunction.IsIterator)
            {
                WriteLine("co_return;");
                return;
            }

            // Async functions wrap the value in the Task<T> emulation struct
            if (_currentFunction != null && _currentFunction.IsAsync)
            {
                if (value != null)
                    WriteLine($"return {MapReturnType(_currentFunction)}{{ {value} }};");
                else
                    WriteLine("return {};");
                return;
            }

            WriteLine(value != null ? $"return {value};" : "return;");
        }
        
        public override void Visit(IRBranch branch)
        {
            // A `Continue For` inside a Try (so not at the top of the loop's own region, where
            // EmitRegionEnd writes it): the For Each's end block is where its LOOP ends, and only
            // C++'s own `continue` starts the next element.
            // Any loop between the two is a While or a Do (a For would take the Continue), and those
            // are gotos here, so the innermost C++ loop is always the For Each it names.
            var nextElement = branch.IsLoopContinue && _forEachEnds.Contains(branch.Target);
            EmitGoto(branch.Target, nextElement ? "continue;" : null);
        }
        
        public override void Visit(IRConditionalBranch condBranch)
        {
            var condition = GetValueName(condBranch.Condition);
            
            WriteLine($"if ({condition}) {{");
            Indent();
            EmitGoto(condBranch.TrueTarget);
            Unindent();
            WriteLine("}");
            WriteLine($"else {{");
            Indent();
            EmitGoto(condBranch.FalseTarget);
            Unindent();
            WriteLine("}");
        }
        
        public override void Visit(IRSwitch switchInst)
        {
            var value = GetValueName(switchInst.Value);

            // C++'s native `switch` only accepts integral compile-time-constant labels, so it
            // cannot express range/comparison/When/Or patterns or even a string constant. The
            // BasicLang parser routes EVERY `Select Case` value into IRSwitch.PatternCases
            // (Cases stays empty), so lower the whole switch to an if/else-if chain of gotos:
            // one boolean test per case, in source order (first match wins), falling through to
            // the default target. Type/tuple/binding patterns have no clean C++ lowering and are
            // rejected up front by CppCapabilityChecker, so only value-comparison patterns reach
            // here. (Legacy integral Cases are handled in the same ordered chain for robustness,
            // though the parser never populates them today.)
            foreach (var (caseValue, target) in switchInst.Cases)
            {
                WriteLine($"if ({value} == {ValueText(caseValue)}) {{ goto {GotoLabel(target)}; }}");
            }

            foreach (var patternCase in switchInst.PatternCases)
            {
                var cond = PatternCaseCondition(value, switchInst.Value?.Type, patternCase);
                WriteLine($"if ({cond}) {{ goto {GotoLabel(patternCase.Target)}; }}");
            }

            WriteLine($"goto {GotoLabel(switchInst.DefaultTarget)};");
        }

        /// <summary>
        /// Full boolean C++ condition that is true when the discriminant <paramref name="value"/>
        /// matches <paramref name="pc"/> — the value/range/comparison test AND its optional When
        /// guard. Type/tuple/binding patterns are rejected by CppCapabilityChecker and never reach
        /// here.
        /// </summary>
        private string PatternCaseCondition(string value, TypeInfo valueType, IRPatternCase pc)
        {
            var match = PatternMatchCondition(value, valueType, pc);
            if (pc.WhenGuard != null)
                return $"({match}) && ({RenderGuard(pc.WhenGuard)})";
            return match;
        }

        /// <summary>
        /// The nodes of the guard tree <see cref="RenderGuard"/> is rendering, or null. Every node
        /// here was built with emission suppressed, so none has a declared temp: while this is set,
        /// <see cref="GetValueName"/> renders a member of it inline instead of by a temp name.
        /// </summary>
        private HashSet<IRValue> _guardNodes;

        /// <summary>
        /// A <c>When</c> guard as one inline C++ expression.
        ///
        /// <para>⛔ The guard's calls, method calls and member reads are rendered by the SAME
        /// expression builders their statement forms use (<see cref="CallExpression"/>,
        /// <see cref="InstanceCallExpression"/>, <see cref="FieldReadExpression"/>), not by a copy:
        /// those carry the stdlib table, the primitive statics, the ToString shims, accessor
        /// properties and <c>Shared</c> qualifiers, and a second list would drift. They render
        /// their operands with <see cref="GetValueName"/>, which is why the guard's node set is
        /// published for the duration — a receiver or argument that is itself an un-emitted call
        /// renders inline too, however deep, rather than as the undeclared temp every guard call
        /// used to produce ("'t10' was not declared in this scope", after "Compilation
        /// successful").</para>
        /// </summary>
        private string RenderGuard(IRValue guard)
        {
            var saved = _guardNodes;
            _guardNodes = new HashSet<IRValue>(ReferenceEqualityComparer.Instance);
            CollectGuardNodes(guard, _guardNodes);
            try
            {
                return RenderInline(guard);
            }
            finally
            {
                _guardNodes = saved;
            }
        }

        private static void CollectGuardNodes(IRValue value, HashSet<IRValue> nodes)
        {
            if (value == null || !nodes.Add(value)) return;
            foreach (var operand in IROperandWalker.EnumerateOperands(value))
                CollectGuardNodes(operand, nodes);
        }

        /// <summary>A guard node this backend cannot express inline — refused, never a dangling temp.</summary>
        private static CppCapabilityException GuardRefusal(string what) =>
            new CppCapabilityException(new List<string>
            {
                $"{what} is not supported inside a 'When' guard on the C++ backend. Compute it into "
                + "a variable before the Select Case and test the variable in the guard."
            });

        /// <summary>The value/range/comparison test for a single pattern case (no When guard).</summary>
        private string PatternMatchCondition(string value, TypeInfo valueType, IRPatternCase pc)
        {
            switch (pc)
            {
                case IRConstantPatternCase c:
                    return $"{value} == {ValueText(c.Value)}";
                case IRRangePatternCase r:
                    return $"({value} >= {ValueText(r.LowerBound)} && {value} <= {ValueText(r.UpperBound)})";
                case IRComparisonPatternCase cmp:
                    return $"{value} {MapCasePatternOperator(cmp.Operator)} {ValueText(cmp.CompareValue)}";
                // ADR-0011 D3 (1): the ONE C++ null test, shared with `x Is Nothing`. On a String it
                // is an emptiness test, on an array `is_nothing()` (#196) — `x == nullptr` did not
                // compile for either (#189).
                case IRNothingPatternCase:
                    return EmitNullTest(value, valueType);
                case IROrPatternCase or:
                    if (or.Alternatives.Count == 0) return "false";
                    return "(" + string.Join(" || ", or.Alternatives.Select(a => PatternMatchCondition(value, valueType, a))) + ")";
                default:
                    // Unreachable: CppCapabilityChecker rejects type/tuple/binding patterns before
                    // emission. Fail loudly rather than silently drop if that guard is ever bypassed.
                    throw new CppCapabilityException(new List<string>
                    {
                        $"Select Case pattern '{pc.GetType().Name}' has no C++ lowering"
                    });
            }
        }

        /// <summary>VB Case comparison operator ('=','&lt;&gt;','&gt;','&lt;','&gt;=','&lt;=') to its C++ form.</summary>
        private static string MapCasePatternOperator(string op) => op switch
        {
            "=" => "==",
            "<>" => "!=",
            _ => op   // >, <, >=, <= are identical in C++
        };

        /// <summary>
        /// Render a pattern VALUE (a constant, a range bound, a comparison operand). These are
        /// evaluated as instructions BEFORE the switch (or are IRConstants), so reference them by
        /// their value name / literal — never re-inline, which could duplicate a side-effecting
        /// bound expression (e.g. `Case Foo() To Bar()`).
        /// </summary>
        private string ValueText(IRValue v) => v is IRConstant c ? EmitConstant(c) : GetValueName(v);

        /// <summary>
        /// Render an un-emitted expression tree (a suppressed When guard) as an inline C++
        /// expression. The guard is built with IRBuilder._suppressEmit set, so its operand
        /// instructions never entered a block; a name would reference an undeclared temp. Each
        /// value-producing node goes through its statement form's own expression builder; leaves
        /// (variables, constants, foreign reads) render by name; anything else is REFUSED by name
        /// (<see cref="GuardRefusal"/>). Called only through <see cref="RenderGuard"/>.
        /// </summary>
        private string RenderInline(IRValue v)
        {
            switch (v)
            {
                case IRConstant c:
                    return EmitConstant(c);
                // Through the statement form's own expression (concatenation, the checked
                // division helpers, fmod); its operands render inline through GetValueName.
                case IRBinaryOp b when _guardNodes != null:
                    return $"({BinaryOpExpression(b)})";
                case IRCompare cmp:
                    return $"({CompareOperandText(cmp, cmp.Left, cmp.Right, RenderInline)} {MapCompareOperator(cmp.Comparison)} "
                        + $"{CompareOperandText(cmp, cmp.Right, cmp.Left, RenderInline)})";
                case IRIdentityCompare identity:
                    return IdentityText(identity, RenderInline);
                case IRUnaryOp u:
                    return $"({MapUnaryOperator(u.Operation)}{RenderInline(u.Operand)})";
                // ⛔ Without this arm a cast in a guard renders by NAME — an undeclared temp. It
                // was once numeric-only (IRBuilder's `\` conversion, ADR-0005 D1); it is now the
                // statement form's whole CastExpression, so CStr/Decimal casts render too.
                case IRCast c when _guardNodes != null:
                    return $"({CastExpression(c)})";
                case IRCall call when _guardNodes != null:
                    return InlineCall(call);
                case IRInstanceMethodCall methodCall when _guardNodes != null:
                    return InlineInstanceCall(methodCall);
                case IRFieldAccess fieldAccess when _guardNodes != null:
                    return InlineFieldRead(fieldAccess);
                // An element read — the same element lvalue Visit(IRLoad) reads from.
                case IRLoad load when _guardNodes != null && load.Address is IRGetElementPtr gep:
                    return ElementLValue(gep);
                // An array literal or a packed ParamArray: the node carries its elements, since
                // its stores never reached a block. Array<T>'s initializer_list constructor.
                // ⚠ Except an EMPTY one (`{}`, a ParamArray given no arguments): empty braces
                // value-initialize, and a value-initialized Array<T> is the NULL handle (#196).
                // An empty array converts in from an empty std::vector, which owns storage.
                case IRArrayAlloc alloc when _guardNodes != null && alloc.InlineElements != null:
                {
                    var arrayType = MapType(alloc.Type);
                    if (alloc.InlineElements.Count == 0 && arrayType.StartsWith("BasicLang::Array<", StringComparison.Ordinal))
                        return $"{arrayType}(std::vector<{MapType(alloc.ElementType)}>())";
                    return $"{arrayType}{{" + string.Join(", ", alloc.InlineElements.Select(GetValueName)) + "}";
                }
                default:
                    // Anything else that is an un-emitted guard node has no declared temp, so a
                    // name would dangle. Refuse it by name instead of handing g++ an undeclared
                    // identifier. Variables, constants and foreign reads render by name as ever.
                    if (_guardNodes != null && _guardNodes.Contains(v)
                        && v is not IRVariable && v is not IRConstant && v.Type?.Kind != TypeKind.Foreign)
                        throw GuardRefusal($"A '{v.GetType().Name}' expression");
                    return GetValueNameCore(v);
            }
        }

        private string InlineCall(IRCall call)
        {
            if (call.Type?.Kind == TypeKind.Foreign) return RenderForeignFreeCall(call);
            if (call.ResolvedNetTarget != null) throw GuardRefusal($"The .NET call '{call.FunctionName}'");

            var args = call.Arguments.Select(GetValueName).ToList();
            AliasByRefLValueArguments(call.ByRefArguments, call.Arguments, args);
            RefuseNonLValueByRef(call.ByRefArguments, call.Arguments, args, call.FunctionName);

            var expression = CallExpression(call, args, out var isVoidStdLib);
            if (isVoidStdLib) throw GuardRefusal($"'{call.FunctionName}', which returns no value,");
            return expression;
        }

        private string InlineInstanceCall(IRInstanceMethodCall methodCall)
        {
            if (methodCall.Type?.Kind == TypeKind.Foreign) return RenderForeignMethodCall(methodCall);
            if (methodCall.ResolvedNetTarget != null) throw GuardRefusal($"The .NET call '{methodCall.MethodName}'");

            // Checked BEFORE the expression is built: its argument text is not needed, only which
            // arguments survive AliasByRefLValueArguments as real storage.
            var args = methodCall.Arguments.Select(GetValueName).ToList();
            AliasByRefLValueArguments(methodCall.ByRefArguments, methodCall.Arguments, args);
            RefuseNonLValueByRef(methodCall.ByRefArguments, methodCall.Arguments, args, methodCall.MethodName);
            return InstanceCallExpression(methodCall, out _, out _);
        }

        /// <summary>
        /// A statement gives a non-lvalue ByRef argument a braced named local
        /// (<see cref="MaterializeByRefArguments(IReadOnlyList{bool}, IReadOnlyList{IRValue}, List{string}, Func{List{IRVariable}})"/>);
        /// an expression has nowhere to put one. <c>NeedsByRefTemp</c> cannot see this case: it
        /// judges an argument by how a STATEMENT names it, and there <c>n + 1</c> is a declared
        /// temp — in a guard it renders as the expression itself, and g++ refuses to bind
        /// <c>int32_t&amp;</c> to it. An argument AliasByRefLValueArguments re-derived as real
        /// storage (an element, a field) is fine.
        /// </summary>
        private void RefuseNonLValueByRef(List<bool> byRefFlags, List<IRValue> arguments, List<string> args, string callee)
        {
            if (byRefFlags == null) return;
            for (int i = 0; i < arguments.Count && i < byRefFlags.Count && i < args.Count; i++)
            {
                if (!byRefFlags[i]) continue;
                var arg = arguments[i];
                var aliased = args[i] != GetValueName(arg);
                var inlineExpression = arg is not IRVariable && _guardNodes.Contains(arg);
                if (!aliased && (NeedsByRefTemp(arg) || inlineExpression))
                    throw GuardRefusal($"Passing a non-variable ByRef argument to '{callee}'");
            }
        }

        private string InlineFieldRead(IRFieldAccess fieldAccess)
        {
            if (fieldAccess.Type?.Kind == TypeKind.Foreign) return RenderForeignFieldAccess(fieldAccess);

            // A catch variable's Message in a guard inside that catch clause. The §11.1 marking
            // (_catchMessageAccesses) scans the clause's BLOCKS, and a guard is in none, so without
            // this `When ex.Message = "…"` rendered `ex->Message` — not a member of the catch
            // binding, a g++ error. The catch variables in scope where the guard is written answer it.
            if (fieldAccess.Object is IRVariable catchVar
                && IsCatchMessageRead(fieldAccess, catchVar.Name)
                && _catchVariablesInScope.Contains(catchVar.Name, StringComparer.OrdinalIgnoreCase))
                return CatchMessageText(catchVar.Name);

            if (!IsCatchMessageRead(fieldAccess) && fieldAccess.ResolvedNetTarget != null)
                throw GuardRefusal($"The .NET member '{fieldAccess.FieldName}'");
            return FieldReadExpression(fieldAccess);
        }
        
        public override void Visit(IRPhi phi)
        {
            WriteLine($"// Phi node: {phi.Name}");
        }
        
        public override void Visit(IRAlloca alloca)
        {
            // Memory allocation handled in declarations
        }
        
        /// <summary>
        /// Renders a GEP as the C++ element LVALUE (<c>base[i]</c>, <c>base[i][j]</c>) rather
        /// than as an address. Shared by the two consumers — <see cref="Visit(IRLoad)"/> and
        /// <see cref="Visit(IRStore)"/> — so a read and a write of the same element can never
        /// disagree about how many indices they apply.
        /// </summary>
        private string ElementLValue(IRGetElementPtr gep) =>
            ArrayBaseLValue(gep.BasePointer)
            + string.Concat(gep.Indices.Select(i => $"[{GetValueName(i)}]"));

        /// <summary>
        /// The C++ LVALUE for the ARRAY a GEP indexes. Normally that is just the value's name, but
        /// an array FIELD arrives as an <see cref="IRFieldAccess"/> that was materialized into a
        /// temp — and a <c>std::vector</c> temp is a COPY, so `b.Cells(0) = 5` wrote
        /// <c>t1[0] = 5</c> and left the object untouched. Re-deriving <c>b-&gt;Cells</c> here
        /// puts the write back on the field.
        ///
        /// <para>This is the field counterpart of <see cref="ElementLValueOfArrayRead"/>, and it
        /// sits inside <see cref="ElementLValue"/> on purpose so the READ and the WRITE of the
        /// same element cannot disagree about what they are indexing. Collections are unaffected
        /// either way — a <c>shared_ptr</c> copy still aliases one object, which is why
        /// <c>List</c> fields never showed this.</para>
        /// </summary>
        private string ArrayBaseLValue(IRValue basePointer) =>
            basePointer is IRFieldAccess fieldAccess
            && fieldAccess.Type?.Kind == TypeKind.Array
            && fieldAccess.Type.NetHandleTypeFullName == null
                ? GuardedStaticLValue(fieldAccess.Object, fieldAccess.FieldName)   // #208
                  ?? $"{ReceiverName(fieldAccess.Object)}{MemberAccessOp(fieldAccess.Object)}"
                  + SanitizeName(fieldAccess.FieldName)
                : GetValueName(basePointer);

        /// <summary>
        /// The element LVALUE behind an array-element READ (an <see cref="IRLoad"/> over a folded
        /// GEP), or <c>null</c> for anything else. Lets a caller that needs to WRITE THROUGH the
        /// read — a field store on a struct element — reach the array instead of the copy the
        /// load materialized. See <see cref="Visit(IRFieldStore)"/> for why this is opt-in per
        /// call site rather than applied to every load.
        /// </summary>
        private string ListElementLValue(IRValue value) =>
            value is IRIndexerAccess indexer
            && indexer.ResolvedNetTarget == null
            && string.Equals(indexer.Collection?.Type?.Name, "List", StringComparison.OrdinalIgnoreCase)
                ? $"(*{GetValueName(indexer.Collection)})[{string.Join("][", indexer.Indices.Select(i => GetValueName(i)))}]"
                : null;

        private string ElementLValueOfArrayRead(IRValue value) =>
            value is IRLoad load && load.Address is IRGetElementPtr gep
                ? ElementLValue(gep)
                : null;

        /// <summary>
        /// ⭐ #230: the C++ LVALUE of the Structure STORAGE <paramref name="place"/> was read from —
        /// an array element (<see cref="ElementLValueOfArrayRead"/>) or a FIELD, of an object or of
        /// another Structure place, recursively (<c>o-&gt;S</c>, <c>o.I</c>, <c>P::K</c>) — or null
        /// for anything else. The IR reads such a place into a temp, and a Structure temp is a
        /// COPY: a method called on it (<c>o.S.Bump()</c>, <c>a(0).Bump()</c>), a field written
        /// through it (<c>o.S.V = 5</c>) or a property set on it would change the copy and
        /// silently drop the change. VB acts on the storage itself, as C# and MSIL already do.
        ///
        /// <para>⚠ Only a declared FIELD is a place. A property — accessor-backed or a plain
        /// auto-property, which keeps a data member of its own name here — is a VALUE in VB: its
        /// Get returns a copy, and a method called on that copy is lost exactly as VB loses it. A
        /// call result and every other value are not places either, so their temp stands.</para>
        /// </summary>
        private string StructPlaceLValue(IRValue place)
        {
            if (!IsUserStructType(place?.Type)) return null;

            if (ElementLValueOfArrayRead(place) is { } element) return element;

            if (place is not IRFieldAccess { Object: { } owner } access
                || !DeclaresField(owner, access.FieldName))
                return null;

            var fieldName = SanitizeName(access.FieldName);
            if (StaticMemberQualifier(owner, access.FieldName) is string qualifier)
                return GuardedStaticLValue(owner, access.FieldName) ?? $"{qualifier}{fieldName}";

            return $"{StructPlaceLValue(owner) ?? ReceiverName(owner)}{MemberAccessOp(owner)}{fieldName}";
        }

        /// <summary>#230: whether <paramref name="type"/> is a Structure this module declares.</summary>
        private bool IsUserStructType(TypeInfo type) =>
            type?.Name != null && type.Kind != TypeKind.Array && _module?.Classes != null
            && _module.Classes.TryGetValue(type.Name, out var cls) && cls is { IsStruct: true };

        /// <summary>
        /// #230: whether <c>receiver.member</c> names a declared FIELD (Shared or not) of a class or
        /// Structure this module declares, walking bases — never a property. A type-name receiver
        /// (<c>P.K</c>) is resolved by name, as <see cref="StaticMemberQualifier"/> resolves it;
        /// <c>Me</c> against the class being emitted, as <see cref="AccessorPropertyOf"/> does.
        /// </summary>
        private bool DeclaresField(IRValue receiver, string member)
        {
            if (string.IsNullOrEmpty(member) || _module?.Classes == null) return false;

            var typeName = IsSelfReference(receiver) && _emittingClass != null
                ? _emittingClass.Name
                : StaticMemberQualifier(receiver, member) != null ? ((IRVariable)receiver).Name : receiver?.Type?.Name;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (!string.IsNullOrEmpty(typeName) && seen.Add(typeName)
                   && _module.Classes.TryGetValue(typeName, out var cls) && cls != null)
            {
                if ((cls.Properties ?? new List<IRProperty>()).Any(p =>
                        string.Equals(p?.Name, member, StringComparison.OrdinalIgnoreCase)))
                    return false;
                if ((cls.Fields ?? new List<IRField>()).Any(f =>
                        string.Equals(f?.Name, member, StringComparison.OrdinalIgnoreCase)))
                    return true;
                typeName = cls.BaseClass;
            }
            return false;
        }

        public override void Visit(IRGetElementPtr gep)
        {
            // A GEP is an ADDRESS COMPUTATION, not a value, and this backend has nowhere to
            // put one: IRBuilder constructs it with the ELEMENT type (both at
            // Visit(ArrayAccessExpressionNode) and at the array-store site), so the temp is
            // declared `int32_t` while `&base[i]` is an `int32_t*`. Materializing it emitted
            // `t = &a[0];` — C++ that has never compiled ("invalid conversion from 'int*' to
            // 'int32_t'"), on EVERY indexed read and write.
            //
            // Nothing actually wants the address. Both consumers want the element itself, so
            // the GEP is folded at its use site via ElementLValue and emits nothing here.
            // Its temp is likewise not declared (see DeclareLocalsAndTemporaries).
        }
        
        public override void Visit(IRCast cast)
        {
            var result = GetValueName(cast);
            WriteLine($"{result} = {CastExpression(cast)};");
        }

        /// <summary>
        /// The C++ EXPRESSION for a conversion, shared by the statement form
        /// (<see cref="Visit(IRCast)"/>) and the inline <c>When</c>-guard form
        /// (<see cref="RenderInline"/>), so a cast in a guard means what it means anywhere else.
        /// </summary>
        private string CastExpression(IRCast cast)
        {
            var value = GetValueName(cast.Value);

            // P1 Decimal conversions: a raw static_cast to/from the BasicLang::Decimal
            // struct is invalid C++ (the engine deliberately defines no conversion
            // operator), so EVERY CType direction routes through the engine (spec §6.2).
            // Anything not lowered here is rejected by CppCapabilityChecker.CheckNativeBclCast
            // with a clean diagnostic — never as a raw C++ error.
            var castTargetIsDecimal = IsNativeOwnedBclType(cast.Type?.Name)
                && cast.Type.Name.Equals("Decimal", StringComparison.OrdinalIgnoreCase);
            var castSourceIsDecimal = IsNativeOwnedBclType(cast.Value?.Type?.Name)
                && cast.Value.Type.Name.Equals("Decimal", StringComparison.OrdinalIgnoreCase);
            if (castTargetIsDecimal)
            {
                // Decimal → Decimal is the identity (never a lossy double round-trip).
                // Integral sources are EXACT via the int64/uint64 ctors (spec §10; the C#
                // backend's (decimal)x is exact — routing a Long ≥ ~1e15 through the double
                // ctor's 15-significant-digit rule would silently lose digits). Only
                // Single/Double sources take the converting double ctor's .NET 15-digit rule.
                if (castSourceIsDecimal)
                    return value;
                else if (IsIntegralTypeName(cast.Value?.Type?.Name))
                    return string.Equals(cast.Value.Type.Name, "ULong", StringComparison.OrdinalIgnoreCase)
                        ? $"BasicLang::Decimal(static_cast<uint64_t>({value}))"
                        : $"BasicLang::Decimal(static_cast<int64_t>({value}))";
                return $"BasicLang::Decimal(static_cast<double>({value}))";
            }
            if (castSourceIsDecimal)
            {
                var castTargetName = cast.Type?.Name;
                if (string.Equals(castTargetName, "Double", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(castTargetName, "Single", StringComparison.OrdinalIgnoreCase))
                {
                    // .NET's explicit operator double (VarR8FromDec); Single narrows on assignment.
                    return $"({value}).ToDouble()";
                }
                if (IsIntegralTypeName(castTargetName))
                {
                    // .NET's explicit operator int/long/… TRUNCATES TOWARD ZERO (it does not
                    // round): (int)2.9m == 2, (int)(-2.9m) == -2. A C++ floating→integral
                    // static_cast has exactly that rule, so ToDouble() + the cast matches.
                    // Precision caveat: ToDouble is the .NET VarR8FromDec formula, exact to
                    // 15 significant digits — a Decimal with more digits narrows approximately.
                    return $"static_cast<{MapType(cast.Type)}>(({value}).ToDouble())";
                }
                if (string.Equals(castTargetName, "String", StringComparison.OrdinalIgnoreCase))
                {
                    // std::to_string has no Decimal overload; the engine's scale-preserving
                    // ToString() is the .NET-faithful rendering (invariant, trailing zeros kept).
                    return $"({value}).ToString()";
                }
                if (string.Equals(castTargetName, "Boolean", StringComparison.OrdinalIgnoreCase))
                {
                    // .NET has no (bool)decimal operator at all — Convert.ToBoolean(decimal)
                    // is `value != 0`, and that is the only sane reading of CType(d, Boolean).
                    // (The C# backend emits `(bool)(d)` here, which csc rejects — a
                    // pre-existing C#-backend gap, tracked outside P1.)
                    return $"!({value}).IsZeroMag()";
                }
            }

            // ⛔ A String TARGET must never reach the static_cast fallback below.
            // `static_cast<std::string>(x)` has no constructor for ANY primitive — measured as
            // four separate hard g++ errors for bool, int32_t, char and double, all emitted
            // after BasicLang.exe reported "Compilation successful!" (CppCapabilityChecker's
            // CheckNativeConversion early-returns when neither side is a native BCL type, so
            // nothing refuses it first). Routed through the one shared stringifier, which also
            // makes CType(b, String) agree with CStr(b) and with `&` by construction.
            //
            // Single/Double now render through BasicLang::FormatSingle/FormatDouble — see
            // StringifyForText. Anything it still declines falls through to the error below.
            if (string.Equals(cast.Type?.Name, "String", StringComparison.OrdinalIgnoreCase))
            {
                var asText = StringifyForText(cast.Value, value);
                if (asText != null)
                {
                    return $"{asText}";
                }
            }

            return StaticCastText(cast, value);
        }

        /// <summary>
        /// The C++ expression text of the plain <c>static_cast</c> tail of
        /// <see cref="Visit(IRCast)"/> — every cast its Decimal and String arms did not claim —
        /// with <paramref name="value"/> as the operand text. Shared with
        /// <see cref="RenderInline"/> so a cast in a <c>When</c> guard means what the same cast
        /// means in a statement.
        /// </summary>
        private string StaticCastText(IRCast cast, string value)
        {
            var targetType = MapType(cast.Type);

            // ⛔ A FLOATING -> INTEGRAL narrowing ROUNDS HALF-TO-EVEN, because a bare static_cast
            // TRUNCATES. `Dim i As Integer = 7.5` answered 7 on all four backends while
            // `CInt(7.5)` answers 8 — one language, two answers depending on which syntax reached
            // the same narrowing. VB rounds both. std::nearbyint under the default FE_TONEAREST
            // mode is ToEven and matches Convert.ToInt32; std::round would NOT, it is
            // AwayFromZero and answers 9 for 8.5.
            if (IsFloatingTypeName(cast.Value?.Type?.Name) && IsIntegralTypeName(cast.Type?.Name))
                return $"static_cast<{targetType}>(std::nearbyint({value}))";

            // A cast between CLASS references (CType / DirectCast / TryCast to a class or an
            // interface): a static_cast between shared_ptrs of different types does not compile
            // for a downcast ("no matching function for call to shared_ptr<Dog>(shared_ptr<Animal>&)").
            // dynamic_pointer_cast answers null for the wrong type — TryCast's whole meaning — and
            // CType/DirectCast throw VB's InvalidCastException on a non-null value that is not the
            // target type, rather than hand back a null that crashes later.
            const string sharedPrefix = "std::shared_ptr<";
            if ((cast.Type?.Kind == TypeKind.Class || cast.Type?.Kind == TypeKind.Interface)
                && targetType.StartsWith(sharedPrefix, StringComparison.Ordinal)
                && MapType(cast.Value?.Type).StartsWith(sharedPrefix, StringComparison.Ordinal))
            {
                var pointee = targetType.Substring(sharedPrefix.Length, targetType.Length - sharedPrefix.Length - 1);
                if (cast.IsTryCast)
                    return $"std::dynamic_pointer_cast<{pointee}>({value})";
                return $"([&]() {{ auto blSrc = {value}; auto blCast = std::dynamic_pointer_cast<{pointee}>(blSrc); "
                       + $"if (blSrc && !blCast) throw std::runtime_error(\"InvalidCastException: Unable to cast to type '{cast.Type.Name}'.\"); "
                       + "return blCast; }())";
            }

            return $"static_cast<{targetType}>({value})";
        }

        /// <summary>A floating source, i.e. one a narrowing has something to round from.</summary>
        private static bool IsFloatingTypeName(string typeName) =>
            string.Equals(typeName, "Double", StringComparison.OrdinalIgnoreCase)
            || string.Equals(typeName, "Single", StringComparison.OrdinalIgnoreCase);

        public override void Visit(IRLabel label)
        {
            Unindent();
            WriteLine($"{LabelName(label.Name)}: ;");
            Indent();
        }
        
        public override void Visit(IRComment comment)
        {
            if (_options.GenerateComments)
            {
                WriteLine($"// {comment.Text}");
            }
        }

        /// <summary>
        /// ADR-0016 D1 on C++: the base call is emitted IN PLACE inside <c>ctor_</c> — the pending
        /// prologue <see cref="GenerateCtorPhase"/> registered for exactly this instruction (base
        /// <c>ctor_</c>, then this class's field initializers). ADR-0015's order is unchanged: the
        /// argument temporaries precede it because the IR puts them there.
        /// </summary>
        public override void Visit(IRBaseConstructorCall baseConstructorCall)
        {
            if (_ctorPrologue == null || !ReferenceEquals(baseConstructorCall, _ctorPrologueAnchor))
                throw new InvalidOperationException(
                    "C++ backend: an IRBaseConstructorCall outside the ctor_ it belongs to, or a second one "
                    + "in it (ADR-0016 D5(b): one per constructor).");
            var prologue = _ctorPrologue;
            _ctorPrologue = null;
            _ctorPrologueAnchor = null;
            prologue();
        }

        public override void Visit(IRArrayAlloc arrayAlloc)
        {
            // The temp is already declared as std::vector<T> by DeclareLocalsAndTemporaries,
            // so SIZE it here rather than redeclaring it (a C array `T name[N]` both double-
            // declares and is not assignable). Name it via GetValueName — not .Name — so this
            // allocation, the element stores, and the assignment into the target local all
            // reference the same identifier (.Name and GetValueName can diverge for temps).
            var elementType = MapType(arrayAlloc.ElementType);
            var arrayName = GetValueName(arrayAlloc);
            WriteLine($"{arrayName} = std::vector<{elementType}>({arrayAlloc.Size});");
        }

        public override void Visit(IRArrayStore arrayStore)
        {
            var arrayName = GetValueName(arrayStore.Array);
            var indexVal = arrayStore.Index is IRConstant c ? c.Value.ToString() : GetValueName(arrayStore.Index);
            var valueVal = arrayStore.Value is IRConstant vc ? EmitConstant(vc) : GetValueName(arrayStore.Value);
            WriteLine($"{arrayName}[{indexVal}] = {valueVal};");
        }

        public override void Visit(IRAwait awaitInst)
        {
            // Synchronous Task<T> emulation: awaiting just unwraps the value.
            // Await over a direct call embeds the IRCall in the IRAwait without emitting
            // it as a block instruction (IRBuilder.Visit(AwaitExpressionNode)) - render
            // the call inline here.
            string task;
            if (awaitInst.Expression is IRCall embeddedCall)
            {
                var args = string.Join(", ", embeddedCall.Arguments.Select(GetValueName));
                task = $"{SanitizeName(embeddedCall.FunctionName)}({args})";
            }
            else
            {
                task = GetValueName(awaitInst.Expression);
            }
            WriteLine($"{GetValueName(awaitInst)} = {task}.get();");
        }

        public override void Visit(IRYield yieldInst)
        {
            // C++20 coroutine (BasicLang::Generator<T> in the runtime preamble)
            if (yieldInst.IsBreak)
                WriteLine("co_return;");
            else
                WriteLine($"co_yield {GetValueName(yieldInst.Value)};");
        }

        public override void Visit(IRNewObject newObj)
        {
            // Exception objects are consumed at the throw site (std::runtime_error);
            // there is no C++ class to construct here.
            if (CppExceptionTypes.IsNetException(newObj.ClassName)) return;

            // P2a-2 Task 7a: `New` on a resolved .NET type lowers to the constructor proxy,
            // whose §8.2 export returns the created object's handle into the declared NetRef.
            if (newObj.ResolvedNetTarget != null
                && TryLowerNetInvocation(newObj, newObj.ResolvedNetTarget,
                        newObj.ResolvedNetTargetIsExact, newObj.NetCategory,
                        receiver: null, newObj.Arguments))
            {
                return;
            }

            // .NET-surface shim: `New String("="c, n)` is (char, count) but
            // std::string's fill constructor is (count, char) — swap. Emitting
            // `String(...)` verbatim references a nonexistent C++ type.
            if (string.Equals(newObj.ClassName, "String", StringComparison.OrdinalIgnoreCase))
            {
                var target = GetValueName(newObj);
                var ctorArgs = newObj.Arguments.Select(a => GetValueName(a)).ToList();
                var expr = ctorArgs.Count switch
                {
                    2 => $"std::string({ctorArgs[1]}, {ctorArgs[0]})",
                    1 => $"std::string({ctorArgs[0]})",
                    _ => "std::string()"
                };
                WriteLine($"{target} = {expr};");
                return;
            }

            // ::-qualified foreign C++ passthrough type (e.g. New std::string("hi"),
            // New std::vector(Of Integer)(), New my::ns::Foo(1, 2)). Foreign types are VALUES
            // (NOT std::shared_ptr / make_shared like collections and user classes). The type
            // name is emitted VERBATIM (keeping '::' — SanitizeName would strip it to
            // "stdstring") with generic args mapped ((Of Integer) -> <int32_t>) via MapType.
            //
            // The result temp cannot be pre-declared: a foreign type may be non-default-
            // constructible / non-assignable, and DeclareLocalsAndTemporaries deliberately
            // skips Foreign temps. So fold declaration + construction into one `auto` binding
            // (the temp is single-assignment and always initialized before any use).
            if (newObj.Type?.Kind == TypeKind.Foreign
                || (newObj.ClassName != null && newObj.ClassName.Contains("::")))
            {
                var foreignType = newObj.Type?.Kind == TypeKind.Foreign
                    ? MapType(newObj.Type)
                    : newObj.ClassName;
                var ctorArgs = string.Join(", ", newObj.Arguments.Select(a => GetValueName(a)));
                WriteLine($"auto {GetValueName(newObj)} = {foreignType}({ctorArgs});");
                return;
            }

            // Everyday collections are .NET REFERENCE types: construct via std::make_shared so
            // the resulting std::shared_ptr aliases when copied/passed/stored (matching .NET and
            // the C# backend). make_shared needs the BARE pointee type (BasicLang::List<int32_t>),
            // NOT MapType's shared_ptr-wrapped form — hence BareCollectionType.
            {
                var bareColl = BareCollectionType(newObj.Type);
                if (bareColl != null)
                {
                    var ctorArgs = string.Join(", ", newObj.Arguments.Select(a => GetValueName(a)));
                    WriteLine($"{GetValueName(newObj)} = std::make_shared<{bareColl}>({ctorArgs});");
                    return;
                }
            }

            // P1 native BCL types. The five value structs construct by value;
            // StringBuilder MUST go through make_shared — its
            // Append chain returns shared_from_this(), which throws std::bad_weak_ptr
            // (since C++17) when the object is not owned by a shared_ptr.
            if (IsNativeOwnedBclType(newObj.ClassName))
            {
                var bclArgs = string.Join(", ", newObj.Arguments.Select(a => GetValueName(a)));
                var bclResult = GetValueName(newObj);
                if (newObj.ClassName.Equals("StringBuilder", StringComparison.OrdinalIgnoreCase))
                    WriteLine($"{bclResult} = std::make_shared<BasicLang::StringBuilder>({bclArgs});");
                else
                    WriteLine($"{bclResult} = BasicLang::{BclCanonicalName(newObj.ClassName)}({bclArgs});");
                return;
            }

            // Result temps are pre-declared by DeclareLocalsAndTemporaries: assign, don't redeclare.
            // Generic instantiations need template arguments on the constructor: Pair<int32_t>(...)
            string bareName;
            if (newObj.Type?.GenericArguments != null && newObj.Type.GenericArguments.Count > 0)
            {
                var typeArgs = string.Join(", ", newObj.Type.GenericArguments.Select(MapType));
                bareName = $"{SanitizeName(newObj.ClassName)}<{typeArgs}>";
            }
            else
            {
                bareName = IsEnvironmentClassName(newObj.ClassName)
                    ? EnvironmentTypeName(newObj.ClassName)
                    : SanitizeName(newObj.ClassName);
            }

            // #144: the instance call's two ByRef adjustments, from the construction's own flags —
            // bind a ByRef constructor parameter to the caller's real storage for an aliasable
            // argument (an element, a field), and give a non-lvalue one a named local braced around
            // the statement. BasicLang::New forwards an lvalue as an lvalue, so `int32_t& n` in
            // ctor_ binds the caller's variable itself.
            var argList = newObj.Arguments.Select(a => GetValueName(a)).ToList();
            AliasByRefLValueArguments(newObj.ByRefArguments, newObj.Arguments, argList);
            var byRefTemps = MaterializeByRefArguments(newObj.ByRefArguments, newObj.Arguments, argList,
                calleeParameters: () => ConstructorParameters(newObj.ClassName, newObj.Arguments.Count));
            var args = string.Join(", ", argList);
            var result = GetValueName(newObj);
            var isReferenceType = newObj.Type == null
                || newObj.Type.Kind == TypeKind.Class
                || newObj.Type.Kind == TypeKind.Interface;

            // ADR-0015 D2: a BasicLang class is created ONLY through BasicLang::New — the tag
            // constructor inside make_shared, then ctor_ once the instance owns itself. Anything
            // else that reaches here (a name that is not a class of this module) keeps make_shared.
            string statement;
            if (isReferenceType && CppObjectModel.IsUserClass(_module, newObj.ClassName))
                statement = $"{result} = BasicLang::New<{bareName}>({args});";
            else if (isReferenceType)
                statement = $"{result} = std::make_shared<{bareName}>({args});";
            else
                statement = $"{result} = {bareName}({args});";

            WriteBracedWithByRefTemps(statement, byRefTemps);
        }

        /// <summary>
        /// Writes <paramref name="statement"/>, preceded by the copy-in declarations a non-lvalue
        /// ByRef argument needs (<see cref="MaterializeByRefArguments(IReadOnlyList{bool}, IReadOnlyList{IRValue}, List{string}, Func{List{IRVariable}})"/>)
        /// and braced with them, so goto-lowered control flow cannot jump across an initialization.
        /// With none it is the bare statement, exactly as before.
        /// </summary>
        private void WriteBracedWithByRefTemps(string statement, List<string> byRefTemps)
        {
            if (byRefTemps.Count == 0)
            {
                WriteLine(statement);
                return;
            }
            WriteLine("{");
            Indent();
            foreach (var decl in byRefTemps) WriteLine(decl);
            WriteLine(statement);
            Unindent();
            WriteLine("}");
        }

        /// <summary>The parameters of <paramref name="className"/>'s constructor taking
        /// <paramref name="argCount"/> arguments, or null — the type a ByRef copy-in temp is
        /// declared with (MSIL's <c>DeclaredCtorParams</c> rule: arity picks the overload).</summary>
        private List<IRVariable> ConstructorParameters(string className, int argCount)
        {
            if (className == null || _module?.Classes == null
                || !_module.Classes.TryGetValue(className, out var cls)) return null;
            return cls?.Constructors?.FirstOrDefault(c => c?.Implementation?.Parameters != null
                && c.Implementation.Parameters.Count == argCount)?.Implementation.Parameters;
        }

        public override void Visit(IRInstanceMethodCall methodCall)
        {
            // A foreign ::-qualified member call is opaque: the compiler can't know whether
            // it returns void or a value (its result type is a synthetic "T::member" Foreign
            // type, not a real C++ type). It is rendered inline by RenderForeignMethodCall.
            if (methodCall.Type?.Kind == TypeKind.Foreign)
            {
                // When this call's result is CONSUMED anywhere (an outer member access
                // like m.foo().bar(), a call argument like WriteLine(m.try_lock()), a
                // store, a condition, ...) it is rendered inline at that use site — so
                // don't ALSO emit it as a standalone statement, or the opaque call would
                // run twice. Emit the standalone `expr;` only when the result is discarded.
                if (_inlinedForeignCalls.Contains(methodCall))
                    return;
                WriteLine($"{RenderForeignMethodCall(methodCall)};");
                return;
            }

            // P2a-2 Task 7a: a resolved .NET INSTANCE call lowers to its typed g_net proxy,
            // receiver NetRef first (§9.2). A STATIC winner reached through an instance
            // receiver (VB's leniency) or through a type-name receiver outside
            // KnownNetStaticTypes drops the phantom receiver — TryLowerNetInvocation keys
            // on the descriptor's IsStatic, not on this node's shape. Property-through-call-
            // syntax (`st.Length()`) carries the PROPERTY descriptor and lowers as its
            // getter-shaped slot through the same path.
            if (methodCall.ResolvedNetTarget != null
                && TryLowerNetInvocation(methodCall, methodCall.ResolvedNetTarget,
                        methodCall.ResolvedNetTargetIsExact, methodCall.NetCategory,
                        methodCall.Object, methodCall.Arguments))
            {
                return;
            }

            var expression = InstanceCallExpression(methodCall, out var isShim, out var byRefTemps);

            // A ToString shim always has a value; otherwise a Void method is a bare statement.
            var statement = !isShim && (methodCall.Type == null || methodCall.Type.Name == "Void")
                ? $"{expression};"
                : $"{GetValueName(methodCall)} = {expression};";

            if (byRefTemps.Count == 0)
            {
                WriteLine(statement);
                return;
            }
            WriteLine("{");
            Indent();
            foreach (var decl in byRefTemps) WriteLine(decl);
            WriteLine(statement);
            Unindent();
            WriteLine("}");
        }

        /// <summary>
        /// The C++ EXPRESSION for a (non-foreign, non-.NET) instance method call, shared by the
        /// statement form (<see cref="Visit(IRInstanceMethodCall)"/>) and the inline <c>When</c>-guard
        /// form (<see cref="InlineInstanceCall"/>). <paramref name="byRefTemps"/> are the copy-in
        /// declarations a non-lvalue ByRef argument needs ahead of the call — a statement braces
        /// them around itself; an expression has nowhere to put them.
        /// </summary>
        private string InstanceCallExpression(IRInstanceMethodCall methodCall, out bool isShim, out List<string> byRefTemps)
        {
            // #230: a Structure method runs on the storage it was called through, never a copy.
            var obj = StructPlaceLValue(methodCall.Object) ?? ReceiverName(methodCall.Object);

            // .NET-surface shim: ToString has no C++ counterpart — lower it by
            // receiver type (DateTime → runtime formatter, numbers → to_string).
            if (string.Equals(methodCall.MethodName, "ToString", StringComparison.OrdinalIgnoreCase)
                && EmitToStringShim(methodCall, obj) is { } shim)
            {
                isShim = true;
                byRefTemps = new List<string>();
                return shim;
            }

            isShim = false;
            var op = MemberAccessOp(methodCall.Object);
            var methodName = SanitizeName(methodCall.MethodName);
            var argList = methodCall.Arguments.Select(a => GetValueName(a)).ToList();

            // Same two ByRef adjustments the free-function path makes: bind to the caller's
            // real storage for an aliasable argument, and give a non-lvalue one a named local
            // (braced, so goto-lowered control flow cannot jump across its initialization).
            AliasByRefLValueArguments(methodCall.ByRefArguments, methodCall.Arguments, argList);
            byRefTemps = MaterializeByRefArguments(methodCall.ByRefArguments, methodCall.Arguments,
                                                   argList, calleeParameters: null);

            // `template`: on a receiver whose type depends on a T, `<` would be less-than.
            var template = methodCall.TypeArguments.Count > 0 ? "template " : "";
            return $"{obj}{op}{template}{methodName}{TemplateArguments(methodCall.TypeArguments)}({string.Join(", ", argList)})";
        }

        /// <summary>
        /// Render a foreign ::-qualified instance method call as an inline C++ expression
        /// (obj.method(args)). Chained calls collapse recursively: the receiver of an
        /// inlined inner foreign call is itself rendered inline, so m.foo().bar() emits
        /// as a single opaque expression rather than being split across temp statements.
        /// </summary>
        private string RenderForeignMethodCall(IRInstanceMethodCall methodCall)
        {
            var obj = methodCall.Object is IRInstanceMethodCall innerForeign
                      && innerForeign.Type?.Kind == TypeKind.Foreign
                ? RenderForeignMethodCall(innerForeign)
                : ReceiverName(methodCall.Object);
            var op = MemberAccessOp(methodCall.Object);
            var methodName = SanitizeName(methodCall.MethodName);
            var args = string.Join(", ", methodCall.Arguments.Select(a => GetValueName(a)));
            return $"{obj}{op}{methodName}({args})";
        }

        /// <summary>
        /// Render a foreign ::-qualified data-member read as an inline C++ expression
        /// (obj.field). The receiver is rendered inline too, so a member read off a
        /// foreign call (m.foo().field) collapses into one opaque expression. Data-member
        /// reads are idempotent and side-effect-free, so inlining at each use site is safe
        /// even when the value is consumed more than once.
        /// </summary>
        private string RenderForeignFieldAccess(IRFieldAccess fieldAccess)
        {
            var obj = ReceiverName(fieldAccess.Object);
            var op = MemberAccessOp(fieldAccess.Object);
            var field = SanitizeName(fieldAccess.FieldName);
            return $"{obj}{op}{field}";
        }

        /// <summary>
        /// Render a foreign ::-qualified free-function call as an inline C++ expression
        /// (ns::func(args)). The verbatim '::'-qualified FunctionName is emitted as-is —
        /// SanitizeName would strip the '::' to "nsfunc". Arguments render normally, so a
        /// nested foreign call/read argument collapses inline too. Like foreign instance calls,
        /// this is rendered at each use site rather than stored to an (undeclarable) foreign temp.
        /// </summary>
        private string RenderForeignFreeCall(IRCall call)
        {
            var args = string.Join(", ", call.Arguments.Select(GetValueName));
            return $"{call.FunctionName}({args})";
        }

        /// <summary>
        /// Lower `x.ToString(...)` by the receiver's static type. Returns null
        /// when the receiver isn't a known .NET-surface type (user classes may
        /// legitimately define their own ToString).
        /// </summary>
        private string EmitToStringShim(IRInstanceMethodCall methodCall, string obj)
        {
            // P1 native BCL receivers: the native types implement ToString(...) themselves —
            // emit a direct member call (`d.ToString(fmt)`, `sb->ToString()`). This replaced
            // the std::time_t `BasicLangRt::FormatTime` shim at the Task 10 flip.
            if (IsNativeOwnedBclType(methodCall.Object?.Type?.Name))
            {
                var bclOp = MemberAccessOp(methodCall.Object);
                return methodCall.Arguments.Count > 0
                    ? $"{obj}{bclOp}ToString({GetValueName(methodCall.Arguments[0])})"
                    : $"{obj}{bclOp}ToString()";
            }

            var receiverTypeName = methodCall.Object?.Type?.Name?.ToLowerInvariant();

            switch (receiverTypeName)
            {
                // Through the shared stringifier, so `x.ToString()` agrees with CStr(x) and `&`.
                // (It used to say std::to_string for Single/Double too: "2.500000".)
                case "integer":
                case "long":
                case "short":
                case "byte":
                case "single":
                case "double":
                case "boolean":
                    return StringifyForText(methodCall.Object, obj);
                case "string":
                    return obj;
                default:
                    return null;
            }
        }

        public override void Visit(IRBaseMethodCall baseCall)
        {
            var methodName = SanitizeName(baseCall.MethodName);
            var argList = baseCall.Arguments.Select(a => GetValueName(a)).ToList();

            // The instance call's two ByRef adjustments (InstanceCallExpression), from the same
            // flags (#265): bind to the caller's real storage for an aliasable argument, and give
            // a non-lvalue one a named local, braced around the statement below.
            AliasByRefLValueArguments(baseCall.ByRefArguments, baseCall.Arguments, argList);
            var byRefTemps = MaterializeByRefArguments(baseCall.ByRefArguments, baseCall.Arguments,
                                                       argList, calleeParameters: null);
            var args = string.Join(", ", argList);

            // Find the current class from the module to get base class name
            string baseClassName = "Base";
            if (_module != null && _currentFunction != null)
            {
                foreach (var irClass in _module.Classes.Values)
                {
                    if (irClass.Methods.Any(m => m.Implementation == _currentFunction) ||
                        irClass.Constructors.Any(c => c.Implementation == _currentFunction) ||
                        irClass.TypeInitializer == _currentFunction ||
                        irClass.Properties.Any(p => p.Getter == _currentFunction || p.Setter == _currentFunction))
                    {
                        if (!string.IsNullOrEmpty(irClass.BaseClass))
                            baseClassName = BaseClassCppName(irClass);
                        break;
                    }
                }
            }

            // Generate base class method call
            var statement = baseCall.Type == null || baseCall.Type.Name == "Void"
                ? $"{baseClassName}::{methodName}({args});"
                : $"{GetValueName(baseCall)} = {baseClassName}::{methodName}({args});";

            if (byRefTemps.Count == 0)
            {
                WriteLine(statement);
                return;
            }
            WriteLine("{");
            Indent();
            foreach (var decl in byRefTemps) WriteLine(decl);
            WriteLine(statement);
            Unindent();
            WriteLine("}");
        }

        public override void Visit(IRFieldAccess fieldAccess)
        {
            // A foreign ::-qualified data-member read has a synthetic pseudo-type that is
            // not a real C++ type, so its result temp is never pre-declared
            // (DeclareLocalsAndTemporaries skips foreign temps). Like a foreign method call,
            // it is rendered inline at each use site (GetValueName -> RenderForeignFieldAccess);
            // emitting a standalone `t = c.field;` here would assign an undeclared temp. A
            // discarded read is a side-effect-free no-op, so suppressing the statement is safe.
            if (fieldAccess.Type?.Kind == TypeKind.Foreign)
                return;

            // #201: the method "read" of a by-copy `AddressOf obj.M` is not a read (CollectFallbackAddressOf).
            if (_fallbackMethodReads.Contains(fieldAccess))
                return;

            if (IsEventRead(fieldAccess))
                return;

            // Result temps are pre-declared by DeclareLocalsAndTemporaries: assign, don't redeclare.
            var result = GetValueName(fieldAccess);

            // #140: the Message of a captured Catch variable — the what() of its exception_ptr.
            if (IsCapturedExceptionMessage(fieldAccess))
            {
                WriteLine($"{result} = {CapturedExceptionMessage(GetValueName(fieldAccess.Object))};");
                return;
            }

            // P2a-2 Task 7a: a resolved .NET property/field READ lowers to the getter-shaped
            // property slot (§9.2); a STATIC one drops the phantom type-name receiver. A catch
            // variable's Message is tested FIRST (see FieldReadExpression).
            if (!IsCatchMessageRead(fieldAccess)
                && fieldAccess.ResolvedNetTarget != null
                && TryLowerNetInvocation(fieldAccess, fieldAccess.ResolvedNetTarget,
                        fieldAccess.ResolvedNetTargetIsExact, fieldAccess.NetCategory,
                        fieldAccess.Object, Array.Empty<IRValue>()))
            {
                return;
            }

            WriteLine($"{result} = {FieldReadExpression(fieldAccess)};");
        }

        /// <summary>
        /// §11.1 <c>&lt;catchVar&gt;.Message</c> (collected in InitializeFunctionContext, strictly
        /// scoped to catch variables inside their own clause regions).
        /// </summary>
        private bool IsCatchMessageRead(IRFieldAccess fieldAccess) =>
            _catchMessageAccesses.Contains(fieldAccess) && fieldAccess.Object is IRVariable;

        /// <summary>
        /// The C++ EXPRESSION for a (non-foreign) member read that is not a resolved .NET member,
        /// shared by the statement form (<see cref="Visit(IRFieldAccess)"/>) and the inline
        /// <c>When</c>-guard form (<see cref="InlineFieldRead"/>). The arms are in their original
        /// order; the .NET arm, which writes statements of its own, stays with the caller.
        /// </summary>
        private string FieldReadExpression(IRFieldAccess fieldAccess)
        {
            // NetException's message IS its what(), and the per-clause std::exception /
            // std::runtime_error bindings carry the message the same way — one lowering serves
            // both copies of the (twice-emitted) catch body.
            if (IsCatchMessageRead(fieldAccess))
                return CatchMessageText(((IRVariable)fieldAccess.Object).Name);

            // `Shade.Dark`: a member of an `enum class`, named through the type.
            if (fieldAccess.Type is { Kind: TypeKind.Enum } enumType && fieldAccess.Object is IRVariable enumName
                && string.Equals(enumName.Name, enumType.Name, StringComparison.OrdinalIgnoreCase)
                && _module?.Enums.Values.FirstOrDefault(e => string.Equals(e.Name, enumType.Name, StringComparison.OrdinalIgnoreCase))
                    is { } declaredEnum
                && declaredEnum.Members.FirstOrDefault(m => string.Equals(m.Name, fieldAccess.FieldName, StringComparison.OrdinalIgnoreCase))
                    is { } enumMember)
                return $"{SanitizeName(declaredEnum.Name)}::{SanitizeName(enumMember.Name)}";

            // P1 static dispatch: a NativeOwned TYPE-NAME receiver (`DateTime.Now`,
            // `DateTime.MinValue`, `Decimal.One`, `TimeSpan.Zero`) with a surface
            // StaticProperty/StaticMethod lowers to the runtime's static member FUNCTION:
            // `BasicLang::X::Member()`. This is what `DateTime.Now` flows through since
            // the Task 10 flip removed the one-off IsDateTimeNowAccess/BasicLangRt::Now
            // shim. A declared local shadowing the type name wins.
            if (fieldAccess.Object is IRVariable staticRecv
                && IsNativeOwnedBclType(staticRecv.Name)
                && !_declaredIdentifiers.Contains(staticRecv.Name)
                && NativeBclSurface.TryGetMember(staticRecv.Name, fieldAccess.FieldName, out var staticMember)
                && (staticMember.Kind == NativeBclMemberKind.StaticProperty
                    || staticMember.Kind == NativeBclMemberKind.StaticMethod))
            {
                return $"BasicLang::{BclCanonicalName(staticRecv.Name)}::{staticMember.CppName ?? staticMember.MemberName}()";
            }

            // A type keyword's Shared PROPERTY (`Integer.MaxValue`, `String.Empty`, `Double.NaN`):
            // the BasicLang::Prim function of the same row. A keyword can never name a local.
            if (fieldAccess.Object is IRVariable keywordRecv
                && PrimitiveStaticSurface.TryGet(keywordRecv.Name, fieldAccess.FieldName, out var primitiveProp))
            {
                return $"{PrimitiveRuntimeName(primitiveProp)}()";
            }

            // §8.5's category marker, tested BEFORE every name/Kind-keyed arm below — the same
            // marker-first rule MapType/BareCollectionType/IsCollectionType follow, and for the
            // same reason (P2a-2 Task-9 review item 1). A handle-represented System.String[] is
            // TypeInfo(Name: "String", Kind: Array), so BOTH branches of the `.Length` arm below
            // claimed it and emitted `.length()` / `.size()` on a BasicLang::NetRef.
            //
            // `arr.Length` itself never reaches here — IRBuilder stamps §8.5's synthesized
            // get_Length accessor onto the node (SemanticAnalyzer.NetArrayLengthFor) and the
            // .NET arm above lowers it. What reaches here is every OTHER member on a handle
            // receiver, and a handle supports no operation the surface collector emitted an
            // export for. Refusing is the whole point: the alternative is C++ that either does
            // not compile or, worse, reinterprets a 64-bit GCHandle as an object pointer.
            if (fieldAccess.Object?.Type?.NetHandleTypeFullName is { } handleReceiver)
            {
                throw NetLoweringRefusal("BL6019",
                    $"'{fieldAccess.FieldName}' cannot be read from '{handleReceiver}' at the "
                    + "native boundary: the value is an opaque .NET handle, and a handle supports "
                    + "only the operations §8.5 emits an export for (indexing, iteration, and an "
                    + "array's Length). Assign it to a variable of a type the native side owns, "
                    + "or call a member that returns a §8.3 value.");
            }

            // .NET-surface shim — the raw emission below would produce an
            // uncompilable `.Length` member access on std::string / std::vector.
            if (string.Equals(fieldAccess.FieldName, "Length", StringComparison.OrdinalIgnoreCase) &&
                fieldAccess.Object != null)
            {
                var receiverType = fieldAccess.Object.Type;
                // `<catchVar>.Message` results are std::string regardless of the
                // analyzer's inferred type (see _catchMessageAccesses), so
                // `ex.Message.Length` takes the String path too.
                if (string.Equals(receiverType?.Name, "String", StringComparison.OrdinalIgnoreCase)
                    || _catchMessageAccesses.Contains(fieldAccess.Object)
                    || IsInheritedExceptionMessage(fieldAccess.Object))
                {
                    return $"static_cast<int32_t>({GetValueName(fieldAccess.Object)}.length())";
                }
                if (receiverType?.Kind == TypeKind.Array)
                {
                    return $"static_cast<int32_t>({GetValueName(fieldAccess.Object)}.size())";
                }
            }

            // Collection property bridge: `.Count`/`.Keys`/`.Values` on a List/Dictionary/HashSet
            // arrive as an IRFieldAccess (no call syntax in the source), but the C++ wrappers
            // expose these as METHODS. Rewrite to a zero-arg call. The receiver is a shared_ptr
            // (reference semantics), so use the member-access op for it: `recv->Count()`.
            if (IsCollectionType(fieldAccess.Object?.Type)
                && (fieldAccess.FieldName is "Count" or "Keys" or "Values"))
            {
                var recv = GetValueName(fieldAccess.Object);
                var accessOp = MemberAccessOp(fieldAccess.Object);
                return $"{recv}{accessOp}{SanitizeName(fieldAccess.FieldName)}()";
            }

            // P1 property bridge: a property access
            // on a NativeOwned receiver (`d.Year`, `sb.Length`) arrives as an IRFieldAccess,
            // but the native runtime exposes these as METHODS — rewrite to a zero-arg call
            // via the surface table (`.Year()`; `sb->Length()`). CppName carries the two
            // pinned renames: DateTimeOffset's BL `DateTime` → ClockDateTime(), `Ticks` →
            // TicksValue() (a C++ member can't share its enclosing type's name).
            if (IsNativeOwnedBclType(fieldAccess.Object?.Type?.Name)
                && NativeBclSurface.TryGetMember(fieldAccess.Object.Type.Name, fieldAccess.FieldName, out var bclProp)
                && bclProp.Kind == NativeBclMemberKind.Property)
            {
                var recv = GetValueName(fieldAccess.Object);
                var accessOp = MemberAccessOp(fieldAccess.Object);
                return $"{recv}{accessOp}{bclProp.CppName ?? bclProp.MemberName}()";
            }

            // A property with a Get body (or Overridable, or read through an interface) has no
            // data member to read — call its getter. See AccessorPropertyOf.
            if (AccessorPropertyOf(fieldAccess.Object, fieldAccess.FieldName) is { } getter)
            {
                return $"{getter.Accessor}get_{getter.Name}()";
            }

            var fieldName = SanitizeName(fieldAccess.FieldName);

            // A `Shared` READ through the class name: `Box.K` is `Box::K`, not `Box->K`.
            if (StaticMemberQualifier(fieldAccess.Object, fieldAccess.FieldName) is string readQualifier)
            {
                return TypeInitGuarded(fieldAccess.Object, fieldAccess.FieldName, $"{readQualifier}{fieldName}");
            }

            var obj = ReceiverName(fieldAccess.Object);
            var op = MemberAccessOp(fieldAccess.Object);
            return $"{obj}{op}{fieldName}";
        }

        public override void Visit(IRFieldStore fieldStore)
        {
            // P2a-2 Task 7a: a resolved .NET property/field WRITE lowers through the
            // synthesized set_X accessor slot (stamped by IRBuilder).
            if (TryLowerNetFieldStore(fieldStore)) return;

            // `pts(0).X = 5` on an array of STRUCTS. The receiver arrives as an IRLoad over a
            // folded GEP, and that load materializes a COPY (`t1 = pts[0];`) — writing the field
            // of the copy leaves the array untouched, so the program silently prints the old
            // value where the C# backend prints the new one. Re-derive the element LVALUE so the
            // write lands in the array, which is exactly what the C# backend does by inlining an
            // IRLoad to its address expression (CSharpBackend.cs:2771-2779) instead of copying.
            // Scoped to the RECEIVER of a field store on purpose: aliasing every element read
            // would be wrong the moment an index variable changes between the read and its use.
            // Classes are unaffected either way — a shared_ptr copy still aliases one object.
            var fieldName = SanitizeName(fieldStore.FieldName);
            // #140: a handler copying its caught exception into the closure environment keeps the
            // exception itself (its dynamic type included), not a copy sliced to a base class.
            var value = IsCapturedExceptionStore(fieldStore) ? "std::current_exception()" : GetValueName(fieldStore.Value);

            // The write half of AccessorPropertyOf: a property with a Set body has no member to
            // assign — call its setter.
            //
            // ⭐ #150: except an Overridable ReadOnly AUTO-property, which has no setter to call
            // (GenerateProperty emits none) — "no member named 'set_P'". VB's one write to it, in
            // a constructor of the declaring class, stores the backing field; here that is the
            // data member every auto-property keeps, written by the member store below.
            if (AccessorPropertyOf(fieldStore.Object, fieldStore.FieldName) is { } setter
                && !IsReadOnlyAutoPropertyOfEmittingClass(fieldStore.Object, fieldStore.FieldName))
            {
                WriteLine($"{setter.Accessor}set_{setter.Name}({value});");
                return;
            }

            // A `Shared` WRITE through the class name — the same qualifier the read takes, so the
            // two cannot disagree about where the member lives.
            if (StaticMemberQualifier(fieldStore.Object, fieldStore.FieldName) is string writeQualifier)
            {
                WriteLine($"{TypeInitGuarded(fieldStore.Object, fieldStore.FieldName, $"{writeQualifier}{fieldName}")} = {value};");
                return;
            }

            // #230: a Structure FIELD read into a temp is a copy too (`o.S.V = 5`): write the field.
            var obj = ElementLValueOfArrayRead(fieldStore.Object)
                      ?? StructPlaceLValue(fieldStore.Object)
                      ?? ReceiverName(fieldStore.Object);
            var op = MemberAccessOp(fieldStore.Object);
            WriteLine($"{obj}{op}{fieldName} = {value};");
        }

        public override void Visit(IRTupleElement tupleElement)
        {
            var tuple = GetValueName(tupleElement.Tuple);
            var type = MapType(tupleElement.Type);
            // C++ uses std::get<index>(tuple)
            WriteLine($"{type} {SanitizeName(tupleElement.Name)} = std::get<{tupleElement.Index}>({tuple});");
        }

        /// <summary>
        /// A catch clause's body, with its variable in scope (<see cref="_catchVariablesInScope"/>)
        /// for any lambda written inside it (#189). Each copy of the body — the §11.1 ladder arm
        /// and the per-clause handler — goes through here.
        /// </summary>
        private void EmitCatchBody(IRCatchClause catchClause, IRTryCatch tryCatch, string afterCatchLabel)
        {
            // #151: a user exception's variable is an ordinary shared_ptr value — a lambda captures
            // it like any other, never through the what()-copy a std::exception binding needs.
            var named = !string.IsNullOrEmpty(catchClause.VariableName) && !IsUserExceptionType(catchClause.ExceptionType);
            if (named) _catchVariablesInScope.Add(catchClause.VariableName);
            try
            {
                EmitInlineRegion(catchClause.Block, tryCatch.EndBlock, RegionEnd.GotoEnd, afterCatchLabel);
            }
            finally
            {
                if (named) _catchVariablesInScope.RemoveAt(_catchVariablesInScope.Count - 1);
            }
        }

        public override void Visit(IRTryCatch tryCatch)
        {
            // C++ exception handling with try-catch. The try/catch/finally BODIES are emitted as
            // full inline regions (not just their single entry block) so control flow inside a
            // body — a conditional Throw, a nested If/loop — actually branches inside the braces.
            // A body's normal exit branches to EndBlock; here that is a legal forward `goto
            // try_end;` (a jump out of the try to the function-scope continuation label), so no
            // loopEnd remap is needed (loopEnd: null).
            // ⛔ WITH A FINALLY, THE NORMAL EXIT MUST REACH THE FINALLY COPY — BY RETARGETING
            // THE JUMP, NOT BY DROPPING IT. The normal-path finally copy is emitted at the END
            // of this method, i.e. BETWEEN the last catch and the (unsuffixed) end label. A
            // `goto try0_end;` from inside the try jumps clean over it — measured: a Try/Finally
            // that should print 11 printed 1, and a caught one that should print 12 printed 2,
            // on BOTH paths, exit 0, no warning.
            //
            // ⛔⛔ THE FIRST FIX FOR THAT USED RegionEnd.FallThrough, AND THAT WAS WRONG. The
            // region's branch to its EndBlock is NOT necessarily its last emitted instruction —
            // blocks emit in CREATION order, and an If's merge block (which carries that branch)
            // is created before the elseif/else arms. So for any body containing an If the exit
            // landed mid-region, FallThrough emitted nothing there, and control fell into the
            // next block's label: MEASURED as an infinite loop that compiled cleanly. Every body
            // here therefore stays on RegionEnd.GotoEnd and passes the finally-entry label as
            // the jump TARGET. See EmitRegionEnd.
            //
            // ✅ That also closes what this comment used to record as an unfixable residual: a
            // CONDITIONAL branch to the end block goes through the same retargeting (see
            // EmitBranchArm), so an early conditional exit from a Try now runs its Finally too.

            // ⛔ THE §11.1 LADDER CANNOT USE FallThrough. Its arms live INSIDE a
            // `catch (const NetException&)` whose last statement is a bare `throw;` (reached
            // when no arm matched), so an arm that fell out would RETHROW instead of
            // continuing. It needs an explicit jump — but jumping to the end label skips the
            // normal-path finally copy, which is exactly the bug the per-clause handlers had.
            //
            // So a Finally gets its own entry label, emitted immediately before that copy, and
            // the ladder arms jump THERE. MEASURED regression this repairs: once BL throws
            // began carrying a chain they started entering the ladder rather than the
            // per-clause handlers, and a caught exception stopped running its Finally —
            // `Catch` + `Finally` yielded 2 where VB requires 12. The fast subset could not see
            // it: these are Integration tests.
            // ⛔ LabelName, NOT EndLabelName + "_fin". EndLabelName is DELIBERATELY unsuffixed:
            // the end block is written once, at function scope, so a goto leaving a suffixed
            // region must target that one name. This label is the opposite kind — an INTERIOR
            // label of the try construct, emitted inline right here — so it is re-emitted once
            // per enclosing finally copy and must carry _regionLabelSuffix like every other
            // interior label.
            //
            // MEASURED: appending "_fin" to the unsuffixed name defined `try1_end_fin:` TWICE
            // for a Try/Finally nested inside another Finally — C2045 / clang "redefinition of
            // label" — while the sibling labels in the same emission correctly read
            // if0_end_fex_fex, _fex_fnorm, _fnorm_fex, _fnorm_fnorm. Caught by
            // Cpp_FinallyInsideFinally_ControlFlow_NoDuplicateLabels.
            //
            // Captured HERE, before the method starts mutating _regionLabelSuffix (+"_nex" for
            // the ladder, +"_fex"/"_fnorm" for the two finally copies). At this point the
            // suffix is the ENCLOSING region's, which is exactly what both the ladder's goto
            // and the label definition below need: they must agree with each other, and differ
            // between the enclosing copies.
            var afterCatchLabel = tryCatch.FinallyBlock != null
                ? LabelName(tryCatch.EndBlock.Name + ".fin")
                : EndLabelName(tryCatch.EndBlock);

            // Exits from the try and catch bodies must run this Try's Finally (EmitGoto). Popped
            // before the Finally copies below are emitted, which are not inside it.
            var pushedFinallyFrame = tryCatch.FinallyBlock != null;
            if (pushedFinallyFrame)
            {
                var owned = new HashSet<BasicBlock>(ComputeInlineRegion(tryCatch.TryBlock, tryCatch.EndBlock));
                foreach (var cc in tryCatch.CatchClauses)
                    owned.UnionWith(ComputeInlineRegion(cc.Block, tryCatch.EndBlock));
                _finallyFrames.Add((tryCatch, owned));
            }

            WriteLine("try");
            WriteLine("{");
            Indent();
            // The try body's normal exit JUMPS to the finally-entry label (or, with no Finally,
            // to the end label — byte-identical to before). It does not fall out of the try
            // scope: a mid-region exit has nothing to fall out of, and is simply lost. See
            // EmitRegionEnd — MEASURED as an infinite loop for a Try/Finally whose body holds an
            // If/ElseIf, which is a29d65b's shape, not this change's.
            EmitInlineRegion(tryCatch.TryBlock, tryCatch.EndBlock, RegionEnd.GotoEnd, afterCatchLabel);
            Unindent();
            WriteLine("}");

            // §11.1: a Try with at least one .NET-typed clause gets ONE leading
            // catch (const BasicLang::NetException&) holding an if/else-if ladder over
            // ALL clauses in source order (chain element matching), ending in a bare
            // throw; reached only when no clause matched. ORDER IS LOAD-BEARING: it
            // must precede the MapCatchType handlers AND the catch(...) finally pair —
            // NetException IS a std::runtime_error, so any later position would be
            // swallowed. A BL-thrown Throw New ArgumentException(...) is a plain
            // std::runtime_error: it skips this handler and lands in the per-clause
            // handlers below (the dual-shape behavior). Each clause body is emitted
            // TWICE (ladder arm + per-clause handler) and C++ labels are
            // function-scoped, so the ladder's copies carry the _nex label suffix —
            // the same trick the finally duplication plays with _fex/_fnorm.
            // Trigger (P2a-2 Task 4 completed it per §11.1): a clause type in the 12-name set
            // OR one the analyzer RESOLVED as a .NET exception (IRCatchClause carries the
            // resolver-supplied FQ name) arms the ladder — without the second half a
            // `Catch e As FileNotFoundException` silently bound to a later Exception clause.
            // #151: a Catch of a user exception class arms it too — its object only ever arrives
            // as a BasicLang::ThrownException, which IS a NetException.
            if (tryCatch.CatchClauses.Any(cc => CppExceptionTypes.IsNetException(cc.ExceptionType?.Name)
                                                || !string.IsNullOrEmpty(cc.NetExceptionFullName)
                                                || IsUserExceptionType(cc.ExceptionType)))
            {
                WriteLine("catch (const BasicLang::NetException& __nex)");
                WriteLine("{");
                Indent();
                // Save/restore + COMPOSE rather than literal-assign/reset (P2a-2 Task 4): a
                // literal reset re-manufactured the nested-copy label-collision class — a Try
                // ladder inside a duplicated finally body would emit both copies under the same
                // "_nex" labels. Composing onto the saved suffix keeps every nesting level's
                // copies distinct; for the non-nested case the emitted text is unchanged.
                var savedSuffix = _regionLabelSuffix;
                _regionLabelSuffix = savedSuffix + "_nex";
                var firstArm = true;
                foreach (var catchClause in tryCatch.CatchClauses)
                {
                    string fqName;
                    var clauseTypeName = catchClause.ExceptionType?.Name;
                    if (IsUserExceptionType(catchClause.ExceptionType))
                    {
                        // #151: the class's own chain element (its declared name — the clause may
                        // spell it in any case), and the variable is the THROWN OBJECT, cast back
                        // to the clause's type, so its own members read back.
                        var userClass = _module.Classes[clauseTypeName];
                        WriteLine($"{(firstArm ? "if" : "else if")} (__nex.Matches(\"{userClass.Name}\"))");
                        firstArm = false;
                        WriteLine("{");
                        Indent();
                        if (!string.IsNullOrEmpty(catchClause.VariableName))
                            WriteLine($"{MapType(catchClause.ExceptionType)} {SanitizeName(catchClause.VariableName)} = "
                                      + $"BasicLang::Caught<{SanitizeName(userClass.Name)}>(__nex);");
                        EmitCatchBody(catchClause, tryCatch, afterCatchLabel);
                        Unindent();
                        WriteLine("}");
                        continue;
                    }
                    else if (clauseTypeName == null)
                    {
                        // An untyped Catch catches everything; every managed chain
                        // ends "System.Exception".
                        fqName = "System.Exception";
                    }
                    else if (!string.IsNullOrEmpty(catchClause.NetExceptionFullName))
                    {
                        // Resolved outside the 12-name set — the analyzer supplied the
                        // fully-qualified chain-element spelling (§11.1's "resolves as a
                        // .NET exception type" trigger half).
                        fqName = catchClause.NetExceptionFullName;
                    }
                    else if (!CppExceptionTypes.TryGetNetFullName(clauseTypeName, out fqName))
                    {
                        // A user-defined BL exception type can never arrive as a
                        // managed NetException — skipping its arm preserves the
                        // first-matching-clause-in-source-order semantics.
                        continue;
                    }
                    WriteLine($"{(firstArm ? "if" : "else if")} (__nex.Matches(\"{fqName}\"))");
                    firstArm = false;
                    WriteLine("{");
                    Indent();
                    // An unnamed clause has no referenceable exception variable — a
                    // binding would be dead and could shadow a user local in the arm.
                    if (!string.IsNullOrEmpty(catchClause.VariableName))
                        WriteLine($"const BasicLang::NetException& {SanitizeName(catchClause.VariableName)} = __nex;");
                    // ⛔ GotoEnd RETARGETED, never FallThrough-plus-a-trailing-goto. The two are
                    // NOT equivalent: GotoEnd emits the jump at the branch instruction's own
                    // position, which is mid-region whenever the arm body contains an If (the
                    // merge block carrying that branch is created before the elseif/else blocks
                    // and regions emit in creation order). A trailing goto lands after the whole
                    // region, so the mid-region exit silently vanishes and control falls into the
                    // next block's label — MEASURED as an infinite loop, compiling cleanly. See
                    // EmitRegionEnd. With no Finally, endLabel IS the end label, so the emission
                    // is byte-identical to before the finally-entry label existed.
                    EmitCatchBody(catchClause, tryCatch, afterCatchLabel);
                    Unindent();
                    WriteLine("}");
                }
                _regionLabelSuffix = savedSuffix;

                // ⛔ A THIRD FINALLY COPY, ON THE UNMATCHED PATH. The bare `throw;` below is
                // reached when no arm matched, and it is INSIDE a handler of this same try
                // block — so C++ [except.handle]/3 says this block's other handlers are not
                // considered for it. The Finally's exception copy lives in the sibling
                // `catch (...)` and therefore CANNOT see this rethrow: the body was emitted and
                // simply never reached. MEASURED: `fin` missing entirely while the exception
                // still propagated to the caller. The Finally has to run HERE, before the throw.
                //
                // Retargeted GotoEnd, not FallThrough — a Finally body containing an If puts its
                // exit in the merge block, which is created before the ElseIf arms and so is not
                // emitted last; FallThrough would drop that exit and fall into the next arm. See
                // EmitRegionEnd. The label is captured at the ENCLOSING suffix so it is unique
                // per enclosing copy while the region's own gotos, emitted under "_fnex", still
                // target this one captured name.
                if (tryCatch.FinallyBlock != null)
                {
                    var propagationLabel = LabelName(tryCatch.EndBlock.Name + ".fnex");
                    WriteLine("{");
                    Indent();
                    _regionLabelSuffix = savedSuffix + "_fnex";
                    // This copy IS the Finally running: an exit inside it must not run it again.
                    var suspendedFrame = _finallyFrames.FindLastIndex(f => ReferenceEquals(f.Try, tryCatch));
                    var suspended = suspendedFrame >= 0 ? _finallyFrames[suspendedFrame] : default;
                    if (suspendedFrame >= 0) _finallyFrames.RemoveAt(suspendedFrame);
                    EmitInlineRegion(tryCatch.FinallyBlock, tryCatch.EndBlock, RegionEnd.GotoEnd, propagationLabel);
                    if (suspendedFrame >= 0) _finallyFrames.Insert(suspendedFrame, suspended);
                    _regionLabelSuffix = savedSuffix;
                    Unindent();
                    WriteLine($"{propagationLabel}: ;");
                    WriteLine("}");
                }

                WriteLine("throw;");
                Unindent();
                WriteLine("}");
            }

            foreach (var catchClause in tryCatch.CatchClauses)
            {
                // #151: a user exception arrives only as a ThrownException, which the ladder above
                // has already offered to this clause — a std::exception handler here could never
                // hold one, and its body (reading the class's own members) would not compile.
                if (IsUserExceptionType(catchClause.ExceptionType)) continue;
                var exType = MapCatchType(catchClause.ExceptionType?.Name);
                var varName = !string.IsNullOrEmpty(catchClause.VariableName)
                    ? SanitizeName(catchClause.VariableName)
                    : "ex";
                WriteLine($"catch (const {exType}& {varName})");
                WriteLine("{");
                Indent();
                // Same reason as the try body: with a Finally present, a caught exception's
                // handler must reach the normal-path finally copy rather than goto past it.
                // Measured before this: the caught case printed 2 instead of 12. It gets there
                // by JUMPING to the finally-entry label, not by falling out — see EmitRegionEnd
                // for why falling out loses a mid-region exit.
                EmitCatchBody(catchClause, tryCatch, afterCatchLabel);
                Unindent();
                WriteLine("}");
            }

            if (pushedFinallyFrame)
                _finallyFrames.RemoveAt(_finallyFrames.FindLastIndex(f => ReferenceEquals(f.Try, tryCatch)));

            if (tryCatch.FinallyBlock != null)
            {
                // The finally body is emitted TWICE (exceptional + normal path). When it contains
                // control flow its region has interior labels; a distinct label suffix per copy
                // keeps the two emissions from redefining the same C++ label (C2045). The suffix
                // COMPOSES onto the saved outer suffix (P2a-2 Task 4) so a finally nested inside
                // another duplicated finally body gets four distinct suffixes instead of the
                // pre-existing _fex/_fex collision; non-nested emission is byte-identical.
                // Known limitation: Return inside Try bypasses the finally body.
                var savedFinallySuffix = _regionLabelSuffix;

                // ⛔ BOTH COPIES BELOW jump to an exit label placed right after their region, the
                // way the `_fnex` copy above already does — they used RegionEnd.FallThrough, whose
                // failure mode is documented at the top of this method and on EmitRegionEnd: a
                // region's exit is NOT necessarily its last emitted block (blocks emit in creation
                // order, and a Select's switch.end — like an If's merge — is created before its
                // arms). MEASURED: `Finally : Select Case n : Case 7 ...` compiled, then printed
                // "finally seven" forever — the end block emitted nothing and fell into the case
                // arm, which jumped back to the end block. Labels are captured at the ENCLOSING
                // suffix so each copy's region gotos (emitted under _fex/_fnorm) share one name.
                var finallyExceptionExit = LabelName(tryCatch.EndBlock.Name + ".fexit");
                var finallyNormalExit = LabelName(tryCatch.EndBlock.Name + ".fnexit");

                WriteLine("catch (...)");
                WriteLine("{");
                Indent();
                WriteLine("{");
                Indent();
                _regionLabelSuffix = savedFinallySuffix + "_fex";
                EmitInlineRegion(tryCatch.FinallyBlock, tryCatch.EndBlock, RegionEnd.GotoEnd, finallyExceptionExit);
                _regionLabelSuffix = savedFinallySuffix;
                Unindent();
                WriteLine($"{finallyExceptionExit}: ;");
                WriteLine("}");
                WriteLine("throw;");
                Unindent();
                WriteLine("}");

                // The finally-entry label: where the §11.1 ladder's arms jump so a caught
                // exception still runs its Finally. The try body and the per-clause handlers
                // reach this copy by falling out of their scopes and do not need the label —
                // it is emitted unconditionally because a label with no jump to it is
                // harmless, while a jump with no label is a compile error.
                Unindent();
                WriteLine($"{afterCatchLabel}: ;");
                Indent();

                // Normal path; braces scope the duplicated body against redeclarations.
                WriteLine("{");
                Indent();
                _regionLabelSuffix = savedFinallySuffix + "_fnorm";
                EmitInlineRegion(tryCatch.FinallyBlock, tryCatch.EndBlock, RegionEnd.GotoEnd, finallyNormalExit);
                _regionLabelSuffix = savedFinallySuffix;
                Unindent();
                WriteLine($"{finallyNormalExit}: ;");
                WriteLine("}");
            }
        }

        private void EmitBlockInstructions(BasicBlock block)
        {
            if (block == null) return;
            foreach (var inst in block.Instructions)
            {
                // Directive ABOVE the branch skip: terminator lines (If/While conditions)
                // would otherwise lose their mapping.
                if (inst.SourceLine > 0) EmitLineDirective(inst.SourceLine, _currentFunction?.SourceFilePath);
                else EmitLineReset();
                if (inst is IRBranch or IRConditionalBranch) continue;
                inst.Accept(this);
            }
        }

        /// <summary>How a branch to the region's boundary (EndBlock) is emitted inside the
        /// enclosing native construct.</summary>
        private enum RegionEnd
        {
            /// A For Each range-for: end-of-iteration -&gt; <c>continue;</c> (the range-for owns
            /// iteration; a literal <c>goto end;</c> would break out of the whole loop).
            LoopContinue,
            /// A Try/Catch body: a normal forward <c>goto try_end;</c> out of the try to the
            /// function-scope continuation label (legal C++, and where control should land).
            GotoEnd,
            /// A Finally body: emit nothing — control falls out of the <c>{ }</c> scope, so the
            /// exceptional-path copy proceeds to its <c>throw;</c> and the normal-path copy falls
            /// through to the continuation. (A <c>goto</c> here would skip the rethrow.)
            FallThrough,
        }

        /// <summary>
        /// Emit a structured construct's inline body region (see <see cref="ComputeInlineRegion"/>)
        /// inside the native C++ construct's braces. Unlike <see cref="EmitBlockInstructions"/>
        /// (single block, terminators dropped), this emits EVERY block of the region — including
        /// the If/loop split blocks a nested control-flow statement produces — each with its label
        /// and its branch terminator, so inner control flow actually branches inside the braces
        /// instead of being stranded at function scope after the return.
        ///
        /// <paramref name="endMode"/> selects how a branch to <paramref name="endBlock"/> (the
        /// construct's EndBlock) is lowered for the enclosing native construct.
        /// </summary>
        /// <param name="endLabel">
        /// Overrides the label a <see cref="RegionEnd.GotoEnd"/> jump targets. Null means the
        /// function-scope end label. ⛔ This exists because a region's branch to its EndBlock is
        /// NOT necessarily its last emitted instruction — see <see cref="EmitRegionEnd"/>.
        /// </param>
        private void EmitInlineRegion(BasicBlock entry, BasicBlock endBlock, RegionEnd endMode, string endLabel = null)
        {
            var region = ComputeInlineRegion(entry, endBlock);
            var savedRegionBlocks = _currentRegionBlocks;
            _currentRegionBlocks = new HashSet<BasicBlock>(region);
            _openRegions.Add((_currentRegionBlocks, _regionLabelSuffix));
            try
            {
                EmitInlineRegionBlocks(entry, endBlock, endMode, endLabel, region);
            }
            finally
            {
                _openRegions.RemoveAt(_openRegions.Count - 1);
                _currentRegionBlocks = savedRegionBlocks;
            }
        }

        private void EmitInlineRegionBlocks(BasicBlock entry, BasicBlock endBlock, RegionEnd endMode, string endLabel,
            IReadOnlyList<BasicBlock> region)
        {
            // Blocks a NESTED structured construct owns are emitted by that construct's own Visit
            // (inline, inside ITS braces); skip them here so they are not emitted twice.
            var nestedConsumed = new HashSet<BasicBlock>();
            foreach (var b in region)
                foreach (var inst in b.Instructions)
                {
                    if (inst is IRForEach fe)
                        AddRegion(nestedConsumed, ComputeInlineRegion(fe.BodyBlock, fe.EndBlock));
                    else if (inst is IRTryCatch tc)
                    {
                        AddRegion(nestedConsumed, ComputeInlineRegion(tc.TryBlock, tc.EndBlock));
                        foreach (var cc in tc.CatchClauses)
                            AddRegion(nestedConsumed, ComputeInlineRegion(cc.Block, tc.EndBlock));
                        AddRegion(nestedConsumed, ComputeInlineRegion(tc.FinallyBlock, tc.EndBlock));
                    }
                }

            foreach (var block in region)
            {
                if (block != entry && nestedConsumed.Contains(block)) continue;

                // Label every block except the region entry (nothing branches to the entry — it is
                // the first statement of the body). Interior blocks are goto targets and need one.
                if (block != entry)
                {
                    Unindent();
                    WriteLine($"{LabelName(block.Name)}: ;");
                    Indent();
                }

                EmitRegionInstructions(block, endBlock, endMode, endLabel);
            }
        }

        /// <summary>
        /// Emit one region block's instructions, lowering a branch to <paramref name="endBlock"/>
        /// per <paramref name="endMode"/>. Interior branches (to other region blocks) fall through
        /// to the normal goto/if-goto emitted by <see cref="Visit(IRBranch)"/>/
        /// <see cref="Visit(IRConditionalBranch)"/>.
        /// </summary>
        private void EmitRegionInstructions(BasicBlock block, BasicBlock endBlock, RegionEnd endMode, string endLabel = null)
        {
            foreach (var inst in block.Instructions)
            {
                // Directive ABOVE the branch/end-mode switch, so terminator lines stay mapped.
                if (inst.SourceLine > 0) EmitLineDirective(inst.SourceLine, _currentFunction?.SourceFilePath);
                else EmitLineReset();
                switch (inst)
                {
                    case IRBranch br when br.Target == endBlock:
                        EmitRegionEnd(endBlock, endMode, br.IsLoopExit, endLabel);
                        break;
                    case IRConditionalBranch cb when cb.TrueTarget == endBlock || cb.FalseTarget == endBlock:
                        EmitConditionalBranchToEnd(cb, endBlock, endMode, endLabel);
                        break;
                    default:
                        inst.Accept(this);
                        break;
                }
            }
        }

        /// <summary>
        /// Lower a whole-block branch to the region's EndBlock per the enclosing construct.
        ///
        /// <para>⛔ <b>FallThrough IS NOT "GotoEnd MINUS THE JUMP".</b> The jump is emitted HERE,
        /// at the branch instruction's own position, which is only the end of the emitted region
        /// when the block carrying that branch happens to be emitted LAST. Region blocks are
        /// emitted in CREATION order (<see cref="ComputeInlineRegion"/>), and IRBuilder creates an
        /// If's merge block — the one that ends up carrying the branch to the EndBlock — BEFORE
        /// the blocks of its elseif/else arms. So the moment a region contains an If, the branch
        /// lands MID-region and "fall out of the { } scope" is false: the next region block's
        /// label is emitted immediately after, and control falls into it.</para>
        ///
        /// <para>MEASURED: emitting the region under FallThrough and appending one goto after it
        /// turned <c>Catch ex As Exception / If a Then … ElseIf b Then …</c> into an infinite
        /// loop — control fell from <c>if0_end_nex</c> into the ElseIf arm, printed its body, and
        /// jumped back. It compiled cleanly. Use <paramref name="endLabel"/> to retarget the jump
        /// instead of switching to FallThrough.</para>
        ///
        /// <para><paramref name="isLoopExit"/> separates the two branches that are otherwise
        /// IDENTICAL in the IR: an explicit <c>Exit For</c> versus the branch that ends an
        /// ordinary iteration. Both target the loop's EndBlock. Emitting <c>continue;</c> for
        /// both — which this did — makes <c>Exit For</c> behave as <c>Continue For</c>, a silent
        /// miscompile from a build that reported success (task_4cc381f1). ⛔ It cannot be
        /// recovered positionally: an <c>If</c> in the body yields a merge block that also
        /// branches here and must stay <c>continue</c>, so the flag comes from the front end.</para>
        ///
        /// <para>⚠ The two parameters are INDEPENDENT and address different arms —
        /// <paramref name="endLabel"/> retargets <c>GotoEnd</c>, <paramref name="isLoopExit"/>
        /// splits <c>LoopContinue</c>. They arrived as separate fixes and a merge that kept only
        /// one would silently reinstate the other's bug.</para>
        /// </summary>
        private void EmitRegionEnd(BasicBlock endBlock, RegionEnd endMode,
            bool isLoopExit = false, string endLabel = null)
        {
            switch (endMode)
            {
                case RegionEnd.LoopContinue:
                    WriteLine(isLoopExit ? "break;" : "continue;");
                    break;
                case RegionEnd.GotoEnd: WriteLine($"goto {endLabel ?? EndLabelName(endBlock)};"); break;
                case RegionEnd.FallThrough: /* emit nothing — fall out of the { } scope */ break;
            }
        }

        /// <summary>
        /// The label of the construct's EndBlock as emitted at FUNCTION scope — always WITHOUT the
        /// finally-copy suffix, since the end block is written once, unsuffixed, by the top-level
        /// block walker. A goto out of a suffixed region must still target that single label.
        /// </summary>
        private static string EndLabelName(BasicBlock endBlock) => endBlock.Name.Replace('.', '_');

        /// <summary>
        /// A conditional branch where one arm is the region's EndBlock and the other an interior
        /// label. The end arm is lowered per <paramref name="endMode"/>; the interior arm is a goto.
        /// </summary>
        private void EmitConditionalBranchToEnd(IRConditionalBranch cb, BasicBlock endBlock, RegionEnd endMode, string endLabel = null)
        {
            var condition = GetValueName(cb.Condition);
            WriteLine($"if ({condition}) {{");
            Indent();
            EmitBranchArm(cb.TrueTarget, endBlock, endMode, endLabel);
            Unindent();
            WriteLine("}");
            WriteLine("else {");
            Indent();
            EmitBranchArm(cb.FalseTarget, endBlock, endMode, endLabel);
            Unindent();
            WriteLine("}");
        }

        private void EmitBranchArm(BasicBlock target, BasicBlock endBlock, RegionEnd endMode, string endLabel = null)
        {
            if (target == endBlock)
            {
                switch (endMode)
                {
                    case RegionEnd.LoopContinue: WriteLine("continue;"); break;
                    // Both GotoEnd and FallThrough branch an if/else arm to the function-scope end
                    // label. FallThrough has no single-statement fall-out form for one arm, so a
                    // goto to the (unsuffixed) end label is the correct exit. This one-arm end only
                    // arises for a Finally whose body itself has a conditional exit — a shape the
                    // finally-duplication design does not fully support; the goto keeps it valid.
                    case RegionEnd.GotoEnd:
                    case RegionEnd.FallThrough:
                        WriteLine($"goto {endLabel ?? EndLabelName(endBlock)};");
                        break;
                }
            }
            else
            {
                EmitGoto(target);
            }
        }

        /// <summary>Base Exception catches everything (std::exception); specific .NET
        /// exception types map to std::runtime_error (what our throws produce).</summary>
        private string MapCatchType(string netExceptionName)
        {
            if (netExceptionName == null || netExceptionName.Equals("Exception", StringComparison.OrdinalIgnoreCase))
                return "std::exception";
            return "std::runtime_error";
        }

        public override void Visit(IRThrow throwInst)
        {
            if (throwInst.Exception == null)
            {
                WriteLine("throw;");
                return;
            }

            // #140: Throw of a captured Catch variable rethrows the very exception that was caught.
            if (IsCapturedExceptionValue(throwInst.Exception))
            {
                WriteLine($"std::rethrow_exception({GetValueName(throwInst.Exception)});");
                return;
            }

            // Throw New Exception("msg"): unwrap the message, throw std::runtime_error
            if (throwInst.Exception is IRNewObject newEx && CppExceptionTypes.IsNetException(newEx.ClassName))
            {
                var msg = newEx.Arguments.Count > 0 ? GetValueName(newEx.Arguments[0]) : "\"exception\"";

                // ⛔ THE THROWN TYPE MUST SURVIVE THE THROW. This used to emit a bare
                // `throw std::runtime_error(msg)`, so the declared type existed only in the
                // source: every typed Catch then emitted a BYTE-IDENTICAL
                // `catch (const std::runtime_error&)` handler and C++ dispatched to the FIRST
                // one. Measured — a thrown ArgumentException ran the
                // `Catch e As InvalidOperationException` body, and swapping the clause order
                // swapped the answer, proving POSITION rather than TYPE was deciding. Worse, a
                // clause that could never match still swallowed the exception and stole it
                // from the correct OUTER handler.
                //
                // Carrying the chain routes it into the §11.1 NetException ladder the
                // generator ALREADY emits above — which does real ';'-delimited element
                // matching and was correct all along, just never entered. NetException derives
                // from std::runtime_error, so an outer generic handler still catches it and no
                // existing catch-all behaviour changes.
                if (CppExceptionTypes.TryGetInheritanceChain(newEx.ClassName, out var chain))
                {
                    WriteLine($"throw BasicLang::NetException(\"{chain}\", {msg});");
                    return;
                }

                // A user-defined BL exception type has no .NET chain; the ladder deliberately
                // skips its arm, so it keeps the plain lowering and the per-clause handlers.
                WriteLine($"throw std::runtime_error({msg});");
                return;
            }

            // #151: an object of a class built on Exception — `Throw New MyErr(…)`, `Throw e` —
            // throws the OBJECT, wrapped in the NetException-derived carrier with its dynamic
            // type chain, so the typed-Catch ladder decides by type and a Catch of the user type
            // binds this same object back (BasicLang::Caught).
            if (IsUserExceptionType(throwInst.Exception.Type))
            {
                WriteLine($"BasicLang::ThrowObject({GetValueName(throwInst.Exception)});");
                return;
            }

            WriteLine($"throw std::runtime_error({GetValueName(throwInst.Exception)});");
        }

        public override void Visit(IRInlineCode inlineCode)
        {
            if (inlineCode.Language.ToLower() == "cpp")
            {
                // Emit the C++ code directly
                WriteLine("// Inline C++ code");
                foreach (var line in inlineCode.Code.Split('\n'))
                {
                    WriteLine(line.TrimEnd());
                }
            }
            else
            {
                // Unreachable through Generate/GenerateSplit — CppCapabilityChecker refuses a
                // foreign-tagged block before either emits anything. Kept as a THROW rather than
                // the warning comment it used to be: this generator is constructible directly,
                // and skipping a block the author wrote is a do-nothing program from a build
                // that reported success. A refusal beats a half implementation.
                throw new CppCapabilityException(new List<string>
                {
                    $"inline '{inlineCode.Language}' code (a '{inlineCode.Language}{{ }}' passthrough " +
                    "block) is not supported on the C++ backend; inline code written for another " +
                    "backend cannot be lowered here"
                });
            }
        }

        /// <summary>The end block of every For Each whose body is being emitted.</summary>
        private readonly HashSet<BasicBlock> _forEachEnds = new();

        public override void Visit(IRForEach forEach)
        {
            var added = _forEachEnds.Add(forEach.EndBlock);
            try { EmitForEach(forEach); }
            finally { if (added) _forEachEnds.Remove(forEach.EndBlock); }
        }

        private void EmitForEach(IRForEach forEach)
        {
            // §8.5's handle-represented collection: driven through IEnumerable<T>/IEnumerator<T>.
            if (TryLowerNetForEach(forEach))
                return;

            // C++ range-based for loop
            var elemType = MapType(forEach.ElementType);
            var varName = SanitizeName(forEach.VariableName);
            var collection = GetValueName(forEach.Collection);

            // A BasicLang collection (List/Dictionary/HashSet, incl. a Keys()/Values() result
            // which is a List) is a std::shared_ptr — deref it so the range-for iterates the
            // pointee's begin()/end(). A plain array is iterated directly (not a shared_ptr).
            if (IsCollectionType(forEach.Collection?.Type))
                collection = $"(*{collection})";

            // Task #171: a String is iterated as a std::string it OWNS — a copy. A literal
            // collection renders as a raw "abc", a `const char[4]`, and the range-for walked its
            // terminator too: `For Each ch In "abc"` printed a fourth, NUL, character. The copy
            // also gives .NET's snapshot semantics: a String is immutable, so a body that
            // reassigns the variable it iterates keeps enumerating the ORIGINAL characters,
            // where a range-for bound to the variable itself would iterate a string being
            // reallocated under it.
            var collectionType = forEach.Collection?.Type;
            if (collectionType != null && collectionType.Kind != TypeKind.Array
                && collectionType.NetHandleTypeFullName == null
                && string.Equals(collectionType.Name, "String", StringComparison.OrdinalIgnoreCase))
                collection = $"std::string({collection})";

            WriteLine($"for ({elemType} {varName} : {collection})");
            WriteLine("{");
            Indent();

            // Emit the ENTIRE body region inside the loop braces, not just BodyBlock. Any control
            // flow the body contains (an If, a nested loop, a Try) is split by the CFG into extra
            // blocks (if0.then/if0.end/...); those must be emitted here so their labels and gotos
            // live inside the loop. An end-of-iteration branch to EndBlock becomes `continue;`
            // (the range-for owns iteration), never a `goto` that would break the whole loop.
            EmitInlineRegion(forEach.BodyBlock, forEach.EndBlock, RegionEnd.LoopContinue);

            Unindent();
            WriteLine("}");
        }

        public override void Visit(IRIndexerAccess indexer)
        {
            // §8.5: a handle-represented collection lowers to the synthetic array getter or the
            // real get_Item indexer, never to native pointer indexing. IsCollectionType /
            // MapType already refuse to declare such a value as a native collection (the
            // marker-first rule), so this arm cannot be reached with a native receiver.
            if (TryLowerNetInvocation(
                    indexer, indexer.ResolvedNetTarget, indexer.ResolvedNetTargetIsExact,
                    indexer.NetCategory, indexer.Collection, indexer.Indices))
            {
                return;
            }

            var collection = GetValueName(indexer.Collection);
            var indices = string.Join("][", indexer.Indices.Select(i => GetValueName(i)));
            var result = GetValueName(indexer);
            var collType = indexer.Collection?.Type;

            // Dictionary read -> ->Get(k) (shared_ptr; throws on a missing key, .NET-faithful:
            //   `dict[missing]` throws KeyNotFoundException).
            // List read -> (*collection)[i] (deref the shared_ptr, then operator[]).
            // Array/other read -> collection[i] (plain array, not a shared_ptr — unchanged).
            if (collType?.Name is not null
                && string.Equals(collType.Name, "Dictionary", StringComparison.OrdinalIgnoreCase))
                WriteLine($"{result} = {collection}->Get({indices});");
            else if (collType?.Name is not null
                && string.Equals(collType.Name, "List", StringComparison.OrdinalIgnoreCase))
                WriteLine($"{result} = (*{collection})[{indices}];");
            else
                WriteLine($"{result} = {collection}[{indices}];");
        }

        public override void Visit(IRIndexerStore indexerStore)
        {
            // §8.5's WRITE half: the synthesized set_Item(index…, value) accessor. The value is
            // the LAST argument — the order NetAccessorSynthesis builds and the shim's
            // `target[i] = v` spelling depends on.
            if (TryLowerNetIndexerStore(indexerStore))
                return;

            var collection = GetValueName(indexerStore.Collection);
            var indices = string.Join("][", indexerStore.Indices.Select(i => GetValueName(i)));
            var value = GetValueName(indexerStore.Value);
            var collType = indexerStore.Collection?.Type;

            // Dictionary write -> ->Set(k, v) (shared_ptr; insert-or-update, matching .NET
            //   `dict[k] = v`).
            // List write -> (*collection)[i] = v (deref the shared_ptr, operator[] returns a
            //   mutable reference).
            // Array/other write -> collection[i] = v (plain array — unchanged).
            if (collType?.Name is not null
                && string.Equals(collType.Name, "Dictionary", StringComparison.OrdinalIgnoreCase))
                WriteLine($"{collection}->Set({indices}, {value});");
            else if (collType?.Name is not null
                && string.Equals(collType.Name, "List", StringComparison.OrdinalIgnoreCase))
                WriteLine($"(*{collection})[{indices}] = {value};");
            else
                WriteLine($"{collection}[{indices}] = {value};");
        }

        #endregion
    }
}
