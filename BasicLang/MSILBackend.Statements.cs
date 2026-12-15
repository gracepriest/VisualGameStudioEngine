using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BasicLang.Compiler.IR;
using BasicLang.Compiler.SemanticAnalysis;
using BasicLang.Compiler.CodeGen.CPlusPlus;

namespace BasicLang.Compiler.CodeGen.MSIL
{
    public partial class MSILCodeGenerator : CodeGeneratorBase
    {

        #region Visitor Methods

        public override void Visit(IRFunction function) { }
        public override void Visit(BasicBlock block) { }
        public override void Visit(IRConstant constant) { }
        public override void Visit(IRVariable variable) { }

        public override void Visit(IRBinaryOp binaryOp)
        {
            // Handle string concatenation specially
            if (binaryOp.Operation == BinaryOpKind.Concat)
            {
                EmitLoadValue(binaryOp.Left);
                EmitConcatOperandAsString(binaryOp.Left);
                EmitLoadValue(binaryOp.Right);
                EmitConcatOperandAsString(binaryOp.Right);
                WriteLine("    call string [mscorlib]System.String::Concat(string, string)");
                _currentStack--; // Two pops, one push = net -1

                // Store result
                EmitStoreResult(binaryOp, binaryOp.Type);
                return;
            }

            // Load operands onto stack, each converted to the type the operation computes in.
            var operandKind = BinaryOperandKind(binaryOp);
            EmitLoadValue(binaryOp.Left);
            EmitNumericCoercion(binaryOp.Left, operandKind);
            EmitLoadValue(binaryOp.Right);
            EmitNumericCoercion(binaryOp.Right, operandKind);

            // Emit operation — an opcode, or a Decimal operator call (task #129)
            EmitBinaryOperator(binaryOp.Operation, operandKind);
            _currentStack--; // Two pops, one push = net -1

            // Store result
            EmitStoreResult(binaryOp, binaryOp.Type);
        }

        public override void Visit(IRUnaryOp unaryOp)
        {
            EmitLoadValue(unaryOp.Operand);

            EmitUnaryOperator(unaryOp);

            // Store result
            EmitStoreResult(unaryOp, unaryOp.Type);
        }

        public override void Visit(IRCompare compare)
        {
            EmitComparison(compare.Left, compare.Right, compare.Comparison, EmitLoadValue);

            _currentStack--; // Net effect

            // Store result
            EmitStoreResult(compare, compare.Type);
        }

        public override void Visit(IRIdentityCompare identity)
        {
            EmitIdentityCompare(identity, EmitLoadValue);
            EmitStoreResult(identity, identity.Type);
        }

        /// <summary>
        /// <c>Is</c> / <c>IsNot</c> (ADR-0011): both operands loaded as they are — object
        /// references, <c>ldnull</c> for Nothing — and compared with <c>ceq</c>, IL's REFERENCE
        /// comparison on two O values. No <c>op_Equality</c> is ever called, so neither a user
        /// <c>Operator =</c> nor <c>Delegate.op_Equality</c> nor String value equality can answer
        /// (D4 (1)). <c>IsNot</c> negates with <c>ldc.i4.0; ceq</c>, as <c>&lt;&gt;</c> does.
        /// Leaves one int32 (0/1) on the stack. <paramref name="load"/> is the ordinary loader
        /// for a statement and the in-place rebuilder for a <c>When</c> guard.
        /// </summary>
        private void EmitIdentityCompare(IRIdentityCompare identity, Action<IRValue> load)
        {
            load(identity.Left);
            load(identity.Right);
            EmitCompareOpcodes(identity.Negated ? CompareKind.Ne : CompareKind.Eq);
            _currentStack--; // two in, one out
        }

        public override void Visit(IRAssignment assignment)
        {
            EmitLoadValue(assignment.Value);
            EmitStoreLocal(assignment.Target.Name, assignment.Value?.Type);
        }

        public override void Visit(IRLoad load)
        {
            if (load.Address is IRVariable variable)
            {
                EmitLoadLocal(variable.Name);
            }
            else
            {
                EmitLoadValue(load.Address);
                var elemType = MapType(load.Type);
                WriteLine($"    {IndirectLoad(load.Type)}");
            }

            // Store to temp if needed
            if (_tempIndices.ContainsKey(load))
            {
                var tempIdx = GetTempIndex(load);
                EmitStloc(tempIdx);
            }
        }

        /// <summary>
        /// The instruction that reads a value of <paramref name="type"/> through a managed pointer
        /// already on the stack — a ByRef parameter, an array element's address.
        ///
        /// <para>⛔ A <c>valuetype</c> spec (System.Decimal, task #129) has no <c>ldind</c> form:
        /// <see cref="GetIndirectSuffix"/> answers <c>ref</c> for it, and <c>ldind.ref</c> reads the
        /// first eight bytes of a 16-byte value as an object reference. It is <c>ldobj</c> with the
        /// type's token. Every other type keeps its <c>ldind</c> exactly as before. Keyed on the
        /// SPEC rather than on Decimal, so it is the shape of the type that decides — Decimal,
        /// DateTime, and since #192 a Structure or an Enum (<see cref="IsValueTypeSpec"/>).</para>
        /// </summary>
        private string IndirectLoad(TypeInfo type) =>
            IsValueTypeSpec(type) ? $"ldobj {IlTypeToken(type)}" : $"ldind.{GetIndirectSuffix(type)}";

        /// <summary>The write half of <see cref="IndirectLoad"/>: <c>stobj</c> for a <c>valuetype</c> spec.</summary>
        private string IndirectStore(TypeInfo type) =>
            IsValueTypeSpec(type) ? $"stobj {IlTypeToken(type)}" : $"stind.{GetIndirectSuffix(type)}";

        /// <summary>True when <paramref name="type"/> is spelled as a <c>valuetype</c> spec — a BCL
        /// value type (Decimal, DateTime) or, since #192, a Structure or an Enum this program
        /// declares. Read through the string <see cref="IlTypeSpec(string)"/>, which never throws;
        /// an ARRAY of them is a reference.</summary>
        private bool IsValueTypeSpec(TypeInfo type)
        {
            if (type?.Name == null || type.Kind == TypeKind.Array) return false;
            var spec = IlTypeSpec(MapType(type));
            return spec.StartsWith("valuetype ", StringComparison.Ordinal) && !spec.EndsWith("]", StringComparison.Ordinal);
        }

        private string GetIndirectSuffix(TypeInfo type)
        {
            if (type == null) return "ref";
            var name = type.Name?.ToLower() ?? "";
            return name switch
            {
                "integer" or "int" => "i4",
                "long" => "i8",
                "single" or "float" => "r4",
                "double" => "r8",
                "boolean" or "bool" => "i1",
                "byte" => "u1",
                "short" => "i2",
                "char" => "u2",
                _ => "ref"
            };
        }

        public override void Visit(IRStore store)
        {
            if (store.Address is IRVariable variable)
            {
                EmitLoadValue(store.Value);
                EmitStoreLocal(variable.Name, store.Value?.Type);
            }
            else if (store.Address is IRAlloca alloca)
            {
                // ⛔ An alloca is a LOCAL SLOT on this backend, not a pointer — Visit(IRAlloca)
                // emits nothing precisely because `.locals init` already reserved it. Falling
                // through to the indirect path below emitted `ldloc N; ldloc M; stind.ref`, which
                // stores THROUGH the slot's contents; the slot is null, so `Dim a() As Integer =
                // {10, 20, 30}` died with NullReferenceException after building the array
                // correctly. Store to the slot instead.
                EmitLoadValue(store.Value);
                var allocaIdx = GetTempIndex(alloca);
                EmitCoerceToSlot(store.Value?.Type, LocalSlotSpec(allocaIdx));
                EmitStloc(allocaIdx);
            }
            else
            {
                // Indirect store
                EmitLoadValue(store.Address);
                EmitLoadValue(store.Value);

                // ⛔ An array ELEMENT is a slot like any other (task #177): `arr(0) = 5` into an
                // `Object()` took the address with `ldelema object` and then wrote the raw int32
                // through it with `stind.i4` — InvalidProgramException. The element type is the one
                // Visit(IRGetElementPtr) took the address with; once the value is boxed the store is
                // a reference store, so the suffix follows the ELEMENT, not the value.
                var pointee = store.Address is IRGetElementPtr elementPtr ? elementPtr.BasePointer?.Type?.ElementType : null;
                var boxed = pointee != null && EmitCoerceToSlot(store.Value?.Type, MapType(pointee));
                WriteLine($"    {IndirectStore(boxed ? pointee : store.Value.Type)}");
                _currentStack -= 2;
            }
        }

        public override void Visit(IRCall call)
        {
            // ⭐ ADR-0010 D8: a call whose callee is a delegate VALUE is `callvirt Invoke` on that
            // value — never a call by name. ClosureLowering canonicalises a call named after a
            // delegate-typed variable into this form, so no delegate call reaches the name path.
            if (call.CalleeValue != null)
            {
                EmitDelegateInvoke(call);
                return;
            }

            // #228: a sized Dim's storage in a loop body (IRBuilder.SizedArrayDimIntrinsic) — the
            // `newarr` EmitArrayLocalAllocations gives the declaration at method entry, re-run
            // where the statement runs. Anything that is not a sized array starts null, as its
            // `.locals init` slot does.
            if (call.FunctionName == IRBuilder.SizedArrayDimIntrinsic && call.Arguments.Count == 0)
            {
                if (TryArrayAllocation(call.Type, out var elementToken, out var length))
                {
                    EmitLdcI4(length);
                    _currentStack++;
                    WriteLine($"    newarr {elementToken}");
                }
                else
                {
                    WriteLine("    ldnull");
                    _currentStack++;
                }
                EmitStoreResult(call, call.Type);
                return;
            }

            var funcName = call.FunctionName;
            var hasReturn = call.Type != null && !call.Type.Name.Equals("Void", StringComparison.OrdinalIgnoreCase);

            // Check if this is an extern function call
            if (_module != null && _module.IsExtern(funcName))
            {
                var externDecl = _module.GetExtern(funcName);
                if (externDecl != null && externDecl.HasImplementation("MSIL"))
                {
                    var impl = externDecl.GetImplementation("MSIL");

                    // Load arguments
                    foreach (var arg in call.Arguments)
                    {
                        EmitLoadValue(arg);
                    }

                    // Emit the IL call (implementation should be fully qualified IL call)
                    WriteLine($"    {impl}");
                    _currentStack -= call.Arguments.Count;
                    if (hasReturn) _currentStack++;

                    // Store result if needed
                    if (hasReturn && !string.IsNullOrEmpty(call.Name))
                    {
                        EmitStoreResult(call, call.Type);
                    }
                    else if (hasReturn)
                    {
                        WriteLine("    pop");
                        _currentStack--;
                    }
                    return;
                }
            }

            // Handle standard library calls
            if (TryEmitStdLibCall(funcName, call.Arguments.ToList(), hasReturn))
            {
                // Store result if needed — unless the arm emitted a statement, which leaves
                // nothing on the stack for a stloc to take.
                if (hasReturn && !string.IsNullOrEmpty(call.Name)
                    && !IsVoidStdLibArm(ResolveStdLibArm(funcName)))
                {
                    // The arm and the IR can disagree about what is on the stack — see
                    // _stdLibResultSpec. Box across the gap before the store, exactly as the
                    // .NET-static arm below does, so the slot holds what its declared type says.
                    if (_stdLibResultSpec != null) EmitCoerceSpecToSlot(_stdLibResultSpec, IlTypeSpec(call.Type));

                    EmitStoreResult(call, call.Type);
                }
                return;
            }

            // A .NET static member with a recorded signature — `Math.Sqrt(x)` — emitted as a
            // direct call. Ahead of the fallback below, which sanitises the dot out of the name
            // and produces `call object Combined::MathSqrt(float64)`: a call on THIS module's
            // class, to a method nothing defines.
            if (TryResolveNetStaticCall(funcName, call.Arguments.ToList(), out var netToken, out var netOverload))
            {
                var conversions = _netStaticConversions;
                for (var i = 0; i < call.Arguments.Count; i++)
                {
                    EmitLoadValue(call.Arguments[i]);
                    if (i < conversions.Length && conversions[i] != null)
                    {
                        WriteLine($"    {conversions[i]}");
                    }
                }

                var netParams = string.Join(", ", netOverload.ParameterSpecs);
                WriteLine($"    call {netOverload.ReturnSpec} {netToken}::{SanitizeName(funcName.Substring(funcName.IndexOf('.') + 1))}({netParams})");
                _currentStack -= call.Arguments.Count;

                if (netOverload.ReturnSpec != "void")
                {
                    _currentStack++;

                    // ⛔ IRBuilder cannot know the .NET signature, so it types the call as
                    // returning Object and the slot is declared `object`. The call really returns
                    // a value type, and storing a raw float64 into an object slot is a type
                    // mismatch the CLR follows into a NullReferenceException at the first use.
                    // Box across that gap — the slot's declared type is what the rest of the
                    // method reads it back as.
                    EmitCoerceSpecToSlot(netOverload.ReturnSpec, IlTypeSpec(call.Type));

                    if (!string.IsNullOrEmpty(call.Name))
                    {
                        EmitStoreResult(call, call.Type);
                    }
                }
                return;
            }

            // A `Shared` member of a user class, reached as `MathUtil.Twice(21)` or unqualified
            // from a sibling member. Must come before the fallback for the same reason the .NET
            // arm does: SanitizeName strips the dot, so `MathUtil.Twice` became a call to
            // `Combined::MathUtilTwice` — a method nothing defines, on the module's own class.
            if (TryResolveUserStaticCall(funcName, out var userClassToken, out var userMethod))
            {
                EmitUserStaticCall(call, call.Arguments, userClassToken, userMethod, hasReturn);
                return;
            }

            // ⛔ A SIBLING call inside an instance method — `Return Inner() + 1` — needs the
            // receiver pushed first and a `callvirt instance`. It used to fall through to the
            // module-class arm below and emit `call int32 Program::Inner()`: a static call, on a
            // class that does not exist, to a method that is not static. `_moduleName` is null
            // while a class body is being emitted, which is where the phantom `Program` came from.
            // ⛔ The walk, not just the class's own methods: a bare call to an INHERITED method
            // fell through to the module-class arm and emitted `call {ret} Program::Helper()` —
            // MissingMethodException from a build that reported success, measured. The receiver
            // token has to name the class that DECLARES the method, as the static sibling
            // TryFindStaticMethod already does.
            var selfCallOwner = _currentMethodIsInstance && _currentClassToken != null
                ? DeclaringClassOfInstanceMethod(_currentClass, funcName)
                : null;
            var isSelfCall = selfCallOwner != null;

            // ⛔ ADR-0010 D8: NEITHER a delegate value NOR a declared procedure — the "call a static
            // method nothing defines" path dies here. It used to emit `call … 'Combined'::'bump'()`
            // for `bump()` on a local delegate, which ilasm accepts (it does not resolve member
            // references) and the CLR rejects at run time with MissingMethodException.
            if (!isSelfCall && !IsDeclaredModuleProcedure(funcName))
            {
                throw new ForeignFeatureException(
                    $"MSIL: '{funcName}' is called, but it is neither a procedure this program declares nor "
                    + "a delegate value. Emitting 'call' on it would name a static method nothing defines, "
                    + "which assembles and then fails with MissingMethodException at run time (ADR-0010 D8).");
            }

            if (isSelfCall) EmitLdarg(0);

            var declaredParams =
                isSelfCall ? DeclaredMethodParams(selfCallOwner, funcName) : DeclaredFunctionParams(funcName);

            // Load arguments — an ADDRESS for each one the DECLARATION takes ByRef.
            EmitCallArguments(call.Arguments, declaredParams, funcName);

            // Generate call
            // Type SPECS: the declaration these resolve to spells its parameters the same way,
            // and a call whose signature disagrees with the declaration binds to nothing.
            var returnType = IlTypeSpec(call.Type);
            var paramTypes = DeclaredParamList(declaredParams, call.Arguments);
            var sanitizedName = SanitizeName(funcName);

            if (isSelfCall)
            {
                // #230: a Structure's member is called, never callvirt'd — `this` is a pointer to
                // the value, and a value type's method is not virtual.
                var selfCall = selfCallOwner.IsStruct ? "call" : "callvirt";
                WriteLine($"    {selfCall} instance {returnType} {SanitizeName(selfCallOwner.Name)}::{sanitizedName}({paramTypes})");
                _currentStack--;   // the receiver
            }
            else
            {
                // Use module name for class reference
                var className = _moduleName ?? "Program";
                WriteLine($"    call {returnType} {className}::{sanitizedName}({paramTypes})");
            }

            _currentStack -= call.Arguments.Count;
            if (hasReturn) _currentStack++;

            // Store result if needed. The signature above spells its return from call.Type, so
            // that is what was pushed.
            if (hasReturn && !string.IsNullOrEmpty(call.Name))
            {
                EmitStoreResult(call, call.Type);
            }
            else if (hasReturn)
            {
                // Discard result if not used
                WriteLine("    pop");
                _currentStack--;
            }
        }

        /// <summary>
        /// Whether <paramref name="name"/> is a procedure this module declares at module level —
        /// what the fallback <c>call 'Module'::'name'</c> can bind to. A class member is not one
        /// (it is not on the module class), nor an external or a lambda.
        /// </summary>
        private bool IsDeclaredModuleProcedure(string name)
        {
            if (string.IsNullOrEmpty(name) || _module?.Functions == null) return false;
            return _module.Functions.Any(f => f?.Name != null && !f.IsExternal && !f.IsLambda
                                             && string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)
                                             && !IsClassMember(f, _module));
        }

        /// <summary>
        /// ⭐ ADR-0010 D8: a call through a delegate VALUE — the value, the arguments, then
        /// <c>callvirt instance … Invoke</c> spelled from the delegate's DEFINITION
        /// (<c>class [mscorlib]System.Func`2&lt;int32, int32&gt;::Invoke(!0)</c> returns
        /// <c>!1</c>). The declaration decides what is left on the stack, not the IR's type for the
        /// call: the front end types a <c>Sub</c> delegate's call <c>Object</c>, and storing a value
        /// that <c>Invoke</c> never pushed would underflow the stack — the same disagreement the
        /// interface-method arm resolves the same way.
        /// </summary>
        private void EmitDelegateInvoke(IRCall call)
        {
            var delegateType = call.CalleeValue.Type;
            if (!TryInvokeShape(delegateType, out var receiver, out var returnSpec, out var parameterSpecs, out var closedReturn))
            {
                throw new ForeignFeatureException(
                    $"MSIL: a call through a value of type '{delegateType?.Name ?? "unknown"}', which is not a "
                    + "delegate type this backend can name (an Action, a Func, or a Delegate this program "
                    + "declares). Its Invoke has no signature to call.");
            }

            if (parameterSpecs.Count != call.Arguments.Count)
            {
                throw new ForeignFeatureException(
                    $"MSIL: a call through a '{delegateType.Name}' passes {call.Arguments.Count} argument(s) to an "
                    + $"Invoke that takes {parameterSpecs.Count}.");
            }

            EmitLoadValue(call.CalleeValue);

            // Each argument fitted to the Invoke parameter it fills (task #177) — CLOSED, so a
            // `Func(Of Object, Integer)` given an Integer boxes it into `!0`, which is `object`.
            EmitArgumentsIntoSlots(call.Arguments, ClosedInvokeParams(delegateType, parameterSpecs));

            WriteLine($"    callvirt instance {returnSpec} {receiver}::Invoke({string.Join(", ", parameterSpecs)})");
            _currentStack -= 1 + call.Arguments.Count;

            // A Sub pushed nothing, whatever the IR typed the call.
            if (closedReturn == "void") return;

            _currentStack++;
            if (string.IsNullOrEmpty(call.Name))
            {
                WriteLine("    pop");
                _currentStack--;
                return;
            }

            // A value type into a slot the IR declared as a reference: box across the gap, exactly
            // as the .NET-static arm does.
            EmitCoerceSpecToSlot(closedReturn, IlTypeSpec(call.Type));

            EmitStoreResult(call, call.Type);
        }

        /// <summary>
        /// ⭐ ADR-0010 D8: a delegate VALUE — the one node a lambda (as ClosureLowering leaves it) and
        /// <c>AddressOf</c> both become. <c>ldnull</c> or the target, <c>ldftn</c> (or
        /// <c>dup; ldvirtftn</c> to bind through the target's vtable), then the delegate's
        /// <c>.ctor(object, native int)</c>.
        ///
        /// <para>⛔ The method reference is spelled from the method's DECLARATION — the same
        /// <see cref="IlTypeSpec(TypeInfo)"/> and <see cref="ParamSpec"/> the declaration is written
        /// with — because ilasm does not resolve member references: a <c>ldftn</c> whose signature
        /// disagrees with the declaration assembles and then fails with MissingMethodException.</para>
        /// </summary>
        public override void Visit(IRDelegateCreate create)
        {
            var method = create.Method
                ?? throw new ForeignFeatureException("MSIL: a delegate value with no method to bind.");

            string owner, name;
            bool isStatic;
            TypeInfo returnType;
            var declaringClass = _module.Classes.Values.FirstOrDefault(
                c => c?.Methods != null && c.Methods.Any(m => ReferenceEquals(m?.Implementation, method)));
            if (declaringClass != null)
            {
                var declared = declaringClass.Methods.First(m => ReferenceEquals(m?.Implementation, method));
                owner = SanitizeName(declaringClass.Name);
                name = SanitizeName(declared.Name);
                isStatic = declared.IsStatic;
                returnType = declared.ReturnType;
            }
            else if (_module.Functions.Contains(method) && !IsClassMember(method, _module))
            {
                owner = _moduleName;
                name = SanitizeName(method.Name);
                isStatic = true;
                returnType = method.ReturnType;
            }
            else
            {
                throw new ForeignFeatureException(
                    $"MSIL: a delegate bound to '{method.Name}', which is neither a module procedure nor a "
                    + "method of a class this program declares, has no method to name.");
            }

            if (!TryInvokeShape(create.DelegateType, out var receiver, out _, out _, out _))
            {
                throw new ForeignFeatureException(
                    $"MSIL: a delegate value of type '{create.DelegateType?.Name ?? "unknown"}', which is not a "
                    + "delegate type this backend can name.");
            }

            if (create.Target == null && !isStatic)
            {
                throw new ForeignFeatureException(
                    $"MSIL: a delegate bound to the instance method '{method.Name}' with no object to bind it to.");
            }

            var methodRef = $"{(isStatic ? "" : "instance ")}{IlTypeSpec(returnType)} {owner}::{name}"
                            + $"({string.Join(", ", method.Parameters.Select(ParamSpec))})";

            if (create.Target == null)
            {
                WriteLine("    ldnull");
                _currentStack++;
            }
            else
            {
                EmitLoadValue(create.Target);
            }

            if (create.IsVirtual)
            {
                WriteLine("    dup");
                _currentStack++;
                WriteLine($"    ldvirtftn {methodRef}");
            }
            else
            {
                WriteLine($"    ldftn {methodRef}");
                _currentStack++;
            }

            WriteLine($"    newobj instance void {receiver}::.ctor(object, native int)");
            _currentStack--;

            if (string.IsNullOrEmpty(create.Name))
            {
                WriteLine("    pop");
                _currentStack--;
            }
            else if (_declaredIdentifiers.Contains(create.Name))
            {
                EmitStoreLocal(create.Name, create.Type);
            }
            else
            {
                EmitStloc(GetTempIndex(create));
            }
        }

        /// <summary>
        /// The .NET <c>Console</c> spellings, mapped onto the stdlib arm that already emits
        /// them. <c>IRBuilder</c> names a static member call <c>Type.Member</c> — with the dot —
        /// so <c>Console.WriteLine("x")</c> arrives here as <c>"Console.WriteLine"</c>, matches
        /// no arm, and used to fall through to the emit-a-call-on-the-current-class default:
        /// <c>call object Combined::ConsoleWriteLine(string)</c>, a method nothing defines.
        /// ilasm accepts that (a MemberRef needs no definition) and it dies at RUN time with
        /// MissingMethodException — the phantom self-call.
        ///
        /// <para><b>An explicit table, not qualifier-stripping.</b> Dropping the <c>Type.</c>
        /// prefix and re-matching would route <c>Decimal.Round</c> onto the <c>Math.Round</c>
        /// arm, which is a silent mis-emission rather than a missing one. Only the spellings
        /// written here are aliased.</para>
        ///
        /// <para>The targets are deliberate and mirror <c>CppCodeGenerator.StdLibArm</c>, which
        /// carries the same two dotted arms: on that backend <c>PrintLine</c> and
        /// <c>Console.WriteLine</c> emit identical code on purpose, because "a split where
        /// PrintLine printed 'A' and Console.WriteLine printed 65 would be a fresh internal
        /// inconsistency". The <c>printline</c>/<c>print</c> arms already handle the ZERO-ARG
        /// case (<c>Console.WriteLine()</c> is a bare newline), so that behaviour comes along
        /// for free rather than needing a second implementation.</para>
        /// </summary>
        /// <summary>
        /// The stdlib ARM a call name resolves to, after dotted aliasing. Used by both the
        /// emitter and <see cref="IsVoidStdLibArm"/> so the two cannot disagree about which arm
        /// ran — a disagreement there is exactly the stack underflow described above.
        /// </summary>
        /// <summary>
        /// The IL evaluation-stack numeric kind of a BasicLang type — <c>i4</c>, <c>i8</c>,
        /// <c>dec</c>, <c>r4</c>, <c>r8</c> — or null for anything this coercion does not handle
        /// (unsigned, Char, String, Boolean, Object, a user type). Byte and Short live as int32 on
        /// the stack. <c>dec</c> (<see cref="DecimalKind"/>, task #129) is a System.Decimal VALUE:
        /// no IL opcode computes on one, so an operation in that kind is a call
        /// (<see cref="EmitBinaryOperator"/>, <see cref="EmitCompareOperator"/>) and a conversion
        /// into or out of it is a call too (<see cref="EmitDecimalConversion"/>).
        /// </summary>
        private static string NumericKind(TypeInfo type) => type?.Name switch
        {
            "Byte" or "Short" or "Integer" => "i4",
            "Long" => "i8",
            "Decimal" => DecimalKind,
            "Single" => "r4",
            "Double" => "r8",
            _ => null,
        };

        /// <summary>The <see cref="NumericKind"/> of a System.Decimal value.</summary>
        private const string DecimalKind = "dec";

        /// <summary>
        /// VB's widening order: Integer &lt; Long &lt; Decimal &lt; Single &lt; Double. ⚠ Decimal sits
        /// BELOW the floating kinds, as in VB, where Decimal with Double computes in Double. (The
        /// analyzer refuses that mix today — spec 6.1 — so it is the integral half that is reached:
        /// Decimal with Integer or Long computes in Decimal.)
        /// </summary>
        private static int NumericRank(string kind) => kind switch
        {
            "i4" => 0,
            "i8" => 1,
            DecimalKind => 2,
            "r4" => 3,
            "r8" => 4,
            _ => -1,
        };

        /// <summary>The IL spec of a value of numeric kind <paramref name="kind"/> on the stack.</summary>
        private static string NumericKindSpec(string kind) => kind switch
        {
            "i4" => "int32",
            "i8" => "int64",
            DecimalKind => DecimalSpec,
            "r4" => "float32",
            "r8" => "float64",
            _ => null,
        };

        // ================================================================================
        // ⭐ DECIMAL (task #129). System.Decimal is a 16-byte VALUE type with no IL opcodes: every
        // operation on one is a call to its operator methods, and every conversion into or out
        // of it is a call too — never `add`, `ceq` or `conv.*`, which on a Decimal operate on
        // nothing meaningful. The C# backend's `a + b` compiles to exactly these calls (csc's
        // op_Addition, op_LessThan, op_Implicit), so the two .NET backends run the same methods.
        // ================================================================================

        /// <summary>The <c>System.Decimal</c> operator method for each arithmetic operation.</summary>
        private static readonly Dictionary<BinaryOpKind, string> DecimalArithmetic = new()
        {
            [BinaryOpKind.Add] = "op_Addition",
            [BinaryOpKind.Sub] = "op_Subtraction",
            [BinaryOpKind.Mul] = "op_Multiply",
            [BinaryOpKind.Div] = "op_Division",
            [BinaryOpKind.Mod] = "op_Modulus",
        };

        /// <summary>
        /// The <c>System.Decimal</c> operator method for each comparison. Each returns a
        /// <c>bool</c>, so a Decimal comparison leaves exactly what <see cref="EmitCompareOpcodes"/>
        /// leaves: one int32 0/1.
        /// <para>⛔ Never <c>ceq</c>/<c>clt</c>/<c>cgt</c>: on two Decimal values those compare
        /// nothing the CLR defines. And equality is by VALUE across scales — <c>1.5 = 1.50</c> is
        /// True — which is <c>op_Equality</c>'s answer and VB's.</para>
        /// </summary>
        private static readonly Dictionary<CompareKind, string> DecimalComparisons = new()
        {
            [CompareKind.Eq] = "op_Equality",
            [CompareKind.Ne] = "op_Inequality",
            [CompareKind.Lt] = "op_LessThan",
            [CompareKind.Le] = "op_LessThanOrEqual",
            [CompareKind.Gt] = "op_GreaterThan",
            [CompareKind.Ge] = "op_GreaterThanOrEqual",
        };

        /// <summary>
        /// ⭐ <b>The ONE table of Decimal conversions</b>, both directions, keyed on the IL spec of
        /// the other side. Every route that converts a number — an operand brought to the kind an
        /// operation computes in (<see cref="EmitNumericCoercion(IRValue, string)"/>), an
        /// <see cref="IRCast"/> (<see cref="EmitCastConversion"/>), and the <c>CInt</c>/<c>CLng</c>/
        /// <c>CDbl</c>/<c>CSng</c> intrinsics — reads its Decimal rows from here, so no two of them
        /// can disagree about what converting a Decimal means.
        ///
        /// <para><b>INTO Decimal</b>: an integer widens exactly (<c>op_Implicit</c>, as csc writes
        /// it); Single and Double take <c>op_Explicit</c>, which is <c>new Decimal(Double)</c> —
        /// what VB's <c>CDec(Double)</c> calls.</para>
        ///
        /// <para><b>OUT OF Decimal</b>: <c>System.Convert.ToXxx(Decimal)</c>, the calls vbc itself
        /// emits for <c>CInt</c>, <c>CLng</c>, <c>CShort</c>, <c>CByte</c>, <c>CDbl</c>, <c>CSng</c>
        /// and <c>CBool</c> of a Decimal (measured, compiling the same program with vbc).
        /// ⛔ To an integer it ROUNDS HALF-TO-EVEN — <c>CInt(2.5)</c> is 2, <c>CInt(3.5)</c> is 4,
        /// <c>CInt(-2.5)</c> is -2 — which is VB's rule; C#'s <c>(int)d</c> cast truncates, and so
        /// does the <c>op_Explicit</c> it compiles to. It throws OverflowException out of range,
        /// as VB does.</para>
        /// </summary>
        private static readonly Dictionary<string, string> DecimalConversionsIn = new(StringComparer.Ordinal)
        {
            ["int8"] = $"call {DecimalSpec} {DecimalToken}::op_Implicit(int8)",
            ["uint8"] = $"call {DecimalSpec} {DecimalToken}::op_Implicit(uint8)",
            ["int16"] = $"call {DecimalSpec} {DecimalToken}::op_Implicit(int16)",
            ["uint16"] = $"call {DecimalSpec} {DecimalToken}::op_Implicit(uint16)",
            ["int32"] = $"call {DecimalSpec} {DecimalToken}::op_Implicit(int32)",
            ["uint32"] = $"call {DecimalSpec} {DecimalToken}::op_Implicit(uint32)",
            ["int64"] = $"call {DecimalSpec} {DecimalToken}::op_Implicit(int64)",
            ["uint64"] = $"call {DecimalSpec} {DecimalToken}::op_Implicit(uint64)",
            ["float32"] = $"call {DecimalSpec} {DecimalToken}::op_Explicit(float32)",
            ["float64"] = $"call {DecimalSpec} {DecimalToken}::op_Explicit(float64)",
        };

        /// <inheritdoc cref="DecimalConversionsIn"/>
        private static readonly Dictionary<string, string> DecimalConversionsOut = new(StringComparer.Ordinal)
        {
            ["int8"] = $"call int8 [mscorlib]System.Convert::ToSByte({DecimalSpec})",
            ["uint8"] = $"call uint8 [mscorlib]System.Convert::ToByte({DecimalSpec})",
            ["int16"] = $"call int16 [mscorlib]System.Convert::ToInt16({DecimalSpec})",
            ["uint16"] = $"call uint16 [mscorlib]System.Convert::ToUInt16({DecimalSpec})",
            ["int32"] = $"call int32 [mscorlib]System.Convert::ToInt32({DecimalSpec})",
            ["uint32"] = $"call uint32 [mscorlib]System.Convert::ToUInt32({DecimalSpec})",
            ["int64"] = $"call int64 [mscorlib]System.Convert::ToInt64({DecimalSpec})",
            ["uint64"] = $"call uint64 [mscorlib]System.Convert::ToUInt64({DecimalSpec})",
            ["float32"] = $"call float32 [mscorlib]System.Convert::ToSingle({DecimalSpec})",
            ["float64"] = $"call float64 [mscorlib]System.Convert::ToDouble({DecimalSpec})",
            ["bool"] = $"call bool [mscorlib]System.Convert::ToBoolean({DecimalSpec})",
        };

        /// <summary>
        /// Converts the value on top of the stack from IL spec <paramref name="fromSpec"/> to
        /// <paramref name="toSpec"/>, where one side is <see cref="DecimalSpec"/> — through
        /// <see cref="DecimalConversionsIn"/>/<see cref="DecimalConversionsOut"/>. Nothing when the
        /// two already agree. Net stack effect zero.
        ///
        /// <para>⛔ A pair with no row is REFUSED, never passed through: a Decimal left where an
        /// int32 belongs (or the reverse) assembles and reads garbage. <c>Char</c> is absent on
        /// purpose — VB refuses <c>CChar</c> of a Decimal and <c>CDec</c> of a Char — and so is
        /// <c>Boolean</c> → Decimal, where VB's True is -1 and <c>Convert.ToDecimal(True)</c> is 1.</para>
        /// </summary>
        private void EmitDecimalConversion(string fromSpec, string toSpec)
        {
            if (fromSpec == toSpec) return;

            var call = toSpec == DecimalSpec && fromSpec != null && DecimalConversionsIn.TryGetValue(fromSpec, out var into)
                ? into
                : fromSpec == DecimalSpec && toSpec != null && DecimalConversionsOut.TryGetValue(toSpec, out var outOf)
                    ? outOf
                    : null;

            if (call == null)
            {
                throw new ForeignFeatureException(
                    $"MSIL: no Decimal conversion from '{fromSpec ?? "an untyped value"}' to "
                    + $"'{toSpec ?? "an untyped value"}'. System.Decimal is a value type with no IL "
                    + "opcodes, so every conversion into or out of it is a call, and this pair has "
                    + "none recorded. Emitting nothing would leave a value of the wrong type on the "
                    + "stack, which assembles and reads garbage, so it is refused here instead.");
            }

            WriteLine($"    {call}");
        }

        /// <summary>
        /// The operator of <paramref name="operation"/> on two operands already on the stack and
        /// already brought to <paramref name="operandKind"/>: the IL opcode, or for a Decimal the
        /// <see cref="DecimalArithmetic"/> call. Shared by <see cref="Visit(IRBinaryOp)"/> and the
        /// <c>When</c>-guard rebuild so a statement and a guard cannot compute differently. Stack
        /// accounting is the caller's.
        /// </summary>
        private void EmitBinaryOperator(BinaryOpKind operation, string operandKind)
        {
            if (operandKind != DecimalKind)
            {
                WriteLine($"    {_typeMapper.MapBinaryOperator(operation)}");
                return;
            }

            if (!DecimalArithmetic.TryGetValue(operation, out var method))
            {
                throw new ForeignFeatureException(
                    $"MSIL: the operator '{operation}' has no Decimal lowering. System.Decimal is a "
                    + "value type with no IL opcodes: +, -, *, / and Mod are calls to its operator "
                    + "methods, and \\ converts each operand to Long first, as VB does. An IL opcode "
                    + "applied to two Decimal values computes nothing meaningful, so this is refused "
                    + "here instead.");
            }

            WriteLine($"    call {DecimalSpec} {DecimalToken}::{method}({DecimalSpec}, {DecimalSpec})");
        }

        /// <summary>
        /// The comparison <paramref name="kind"/> on two operands already on the stack and already
        /// brought to <paramref name="operandKind"/>, leaving one int32 0/1: the IL compare opcodes
        /// (<see cref="EmitCompareOpcodes"/>), or for a Decimal the <see cref="DecimalComparisons"/>
        /// call.
        /// </summary>
        private void EmitCompareOperator(CompareKind kind, string operandKind)
        {
            if (operandKind != DecimalKind)
            {
                EmitCompareOpcodes(kind);
                return;
            }

            WriteLine($"    call bool {DecimalToken}::{DecimalComparisons[kind]}({DecimalSpec}, {DecimalSpec})");
        }

        /// <summary>
        /// The unary operator of <paramref name="unaryOp"/> on its operand, already on the stack.
        /// A Decimal negation is <c>op_UnaryNegation</c>; <c>neg</c> on a Decimal value is not
        /// defined. Shared by <see cref="Visit(IRUnaryOp)"/> and the <c>When</c>-guard rebuild.
        /// </summary>
        private void EmitUnaryOperator(IRUnaryOp unaryOp)
        {
            if (NumericKind(unaryOp.Operand?.Type) != DecimalKind)
            {
                WriteLine($"    {_typeMapper.MapUnaryOperator(unaryOp.Operation)}");
                return;
            }

            if (unaryOp.Operation != UnaryOpKind.Neg)
            {
                throw new ForeignFeatureException(
                    $"MSIL: the unary operator '{unaryOp.Operation}' has no Decimal lowering. A "
                    + "Decimal negation is a call to op_UnaryNegation; 'not' applied to a Decimal "
                    + "value computes nothing meaningful, so this is refused here instead.");
            }

            WriteLine($"    call {DecimalSpec} {DecimalToken}::op_UnaryNegation({DecimalSpec})");
        }

        /// <summary>The wider of two operands' numeric kinds, or null unless BOTH are numeric.</summary>
        private static string WiderNumericKind(IRValue left, IRValue right)
        {
            var l = NumericKind(left?.Type);
            var r = NumericKind(right?.Type);
            if (l == null || r == null) return null;
            return NumericRank(l) >= NumericRank(r) ? l : r;
        }

        /// <summary>
        /// The numeric kind a binary operation COMPUTES in, which both operands must be converted
        /// to before the opcode (ADR-0004 D4).
        ///
        /// <para>⛔ WITHOUT THIS, IL arithmetic ran on whatever the operands happened to be.
        /// <c>add</c>/<c>mul</c>/<c>rem</c> over an int32 and a float64 is not a conversion in IL —
        /// it is undefined, and .NET Core does not verify: <c>2 * &lt;Double call&gt;</c> printed
        /// <c>1E-323</c>, Integer + Double printed 4.4E-323, Single + Integer 32775, and several
        /// mixes were InvalidProgramException. The IR only inserts casts for <c>/</c>; every other
        /// mix reached this backend raw. The arithmetic ops convert to the IR's RESULT type — so
        /// <c>\</c>, whose result is integral, converts floating operands DOWN (rounding half to
        /// even, as the IRCast narrowing does) before an integer <c>div</c>. ⚠ Since ADR-0005 D1
        /// IRBuilder does that conversion itself, as an IRCast to Long on each floating operand of
        /// <c>\</c>, so for IRBuilder output this arm is a Long→Long no-op (verified in the emitted
        /// IL) — it only ever widens the other, Integer operand. A comparison, whose
        /// result is Boolean, converts to the wider operand. Shifts are excluded (the count stays
        /// int32 whatever the shifted type is), and so are the logical ops and concatenation.</para>
        /// </summary>
        private static string BinaryOperandKind(IRBinaryOp binaryOp)
        {
            switch (binaryOp.Operation)
            {
                case BinaryOpKind.Add:
                case BinaryOpKind.Sub:
                case BinaryOpKind.Mul:
                case BinaryOpKind.Div:
                case BinaryOpKind.Mod:
                case BinaryOpKind.IntDiv:
                case BinaryOpKind.BitwiseAnd:
                case BinaryOpKind.BitwiseOr:
                case BinaryOpKind.Xor:
                    return NumericKind(binaryOp.Type);
                case BinaryOpKind.Eq:
                case BinaryOpKind.Ne:
                case BinaryOpKind.Lt:
                case BinaryOpKind.Le:
                case BinaryOpKind.Gt:
                case BinaryOpKind.Ge:
                    return WiderNumericKind(binaryOp.Left, binaryOp.Right);
                default:
                    return null;
            }
        }

        /// <summary>
        /// Converts the value on top of the stack — <paramref name="operand"/>, just loaded — to
        /// <paramref name="targetKind"/>. Nothing when either side is not a handled numeric or the
        /// kinds already agree, so an operand the IR already cast (e.g. the Double casts it puts
        /// around <c>/</c>) is never converted twice. Floating → integral rounds half to even
        /// first, exactly as <see cref="Visit(IRCast)"/> does, because <c>conv.i*</c> truncates.
        /// </summary>
        private void EmitNumericCoercion(IRValue operand, string targetKind)
        {
            var sourceKind = NumericKind(operand?.Type);
            if (targetKind == null || sourceKind == null || sourceKind == targetKind) return;

            // Into or out of Decimal: a call, from the one Decimal conversion table. This is how
            // `d + i` widens its Integer and how `d \ e` takes each Decimal to Long — VB's rule,
            // rounding half-to-even before the integer `div`, exactly as vbc emits it.
            if (sourceKind == DecimalKind || targetKind == DecimalKind)
            {
                EmitDecimalConversion(NumericKindSpec(sourceKind), NumericKindSpec(targetKind));
                return;
            }

            var sourceIsFloating = sourceKind is "r4" or "r8";
            switch (targetKind)
            {
                case "r8":
                    WriteLine("    conv.r8");
                    break;
                case "r4":
                    WriteLine("    conv.r4");
                    break;
                case "i8":
                case "i4":
                    if (sourceIsFloating)
                    {
                        WriteLine("    conv.r8");
                        WriteLine("    call float64 [mscorlib]System.Math::Round(float64)");
                    }
                    WriteLine(targetKind == "i8" ? "    conv.i8" : "    conv.i4");
                    break;
            }
        }

        /// <summary>A floating source, i.e. one a narrowing has something to round from.</summary>
        private static bool IsFloatingType(TypeInfo type) => type?.Name switch
        {
            "Double" or "Single" => true,
            _ => false,
        };

        /// <summary>
        /// A narrowing target that rounds. Single/Double are absent because widening to them is
        /// not a narrowing, and Boolean because it is a zero test rather than a numeric conversion.
        /// </summary>
        private static bool IsRoundingTarget(string loweredTargetName) => loweredTargetName switch
        {
            "integer" or "long" or "byte" or "short" or "char" => true,
            _ => false,
        };

        /// <summary>
        /// True when a conversion intrinsic's argument is a floating type, i.e. when there is
        /// something to round. Single is widened to float64 by the caller before the call, because
        /// <c>Convert::ToInt32</c> is overloaded per CLR type and IL names one exact overload.
        /// </summary>
        private static bool IsFloatingArgument(IRValue value) => value?.Type?.Name switch
        {
            "Double" or "Single" => true,
            _ => false,
        };

        private static string ResolveStdLibArm(string funcName)
        {
            var lower = funcName?.ToLower() ?? "";
            return DottedStdLibAliases.TryGetValue(lower, out var aliased) ? aliased : lower;
        }

        private static readonly Dictionary<string, string> DottedStdLibAliases =
            new(StringComparer.Ordinal)
            {
                ["console.writeline"] = "printline",
                ["console.write"] = "print",
                ["console.readline"] = "readline",
            };

        /// <summary>One recorded overload: the IL parameter specs it takes and the spec it returns.</summary>
        private sealed record NetStaticOverload(string ReturnSpec, string[] ParameterSpecs);

        /// <summary>
        /// The IL primitives that are VALUE types, so a reference-typed slot needs them boxed.
        /// <c>string</c> and <c>object</c> are deliberately absent — they are IL keywords but
        /// reference types already, and boxing one is not a no-op to reason about. Decimal is a
        /// value too (task #129): it boxes to <see cref="DecimalToken"/>.
        /// </summary>
        private static readonly HashSet<string> BoxableSpecs = new(StringComparer.Ordinal)
        {
            "int8", "uint8", "int16", "uint16", "int32", "uint32", "int64", "uint64",
            "float32", "float64", "bool", "char", DecimalSpec, DateTimeSpec,
        };

        /// <summary>
        /// Per-argument conversion opcodes for the overload the last resolve selected; an entry is
        /// null where the argument already matched. Set by <see cref="TryResolveNetStaticCall"/>
        /// and consumed immediately by its caller.
        /// </summary>
        private string[] _netStaticConversions = System.Array.Empty<string>();

        /// <summary>
        /// The integer widenings that cannot lose a value, and the opcode each needs.
        ///
        /// <para>⛔ <c>int64</c> and <c>uint64</c> are deliberately absent. They widen to
        /// <c>float64</c> in IL, but above 2^53 the conversion ROUNDS — silently returning a
        /// different number than the caller passed. Everything here fits in a double exactly.</para>
        /// </summary>
        private static readonly Dictionary<(string From, string To), string> LosslessWidenings =
            new()
            {
                [("int8", "float64")] = "conv.r8",
                [("uint8", "float64")] = "conv.r8",
                [("int16", "float64")] = "conv.r8",
                [("uint16", "float64")] = "conv.r8",
                [("int32", "float64")] = "conv.r8",
                [("uint32", "float64")] = "conv.r8",
                [("int8", "int32")] = "conv.i4",
                [("uint8", "int32")] = "conv.i4",
                [("int16", "int32")] = "conv.i4",
                [("uint16", "int32")] = "conv.i4",
                [("int32", "int64")] = "conv.i8",
                [("uint32", "int64")] = "conv.i8",
            };

        private static bool TryLosslessWidening(string from, string to, out string opcode) =>
            LosslessWidenings.TryGetValue((from, to), out opcode);

        /// <summary>
        /// The .NET STATIC members this backend can emit, and the exact IL signature of each.
        ///
        /// <para><b>MSIL emits these DIRECTLY</b> — <c>call float64 [mscorlib]System.Math::Sqrt(float64)</c>
        /// — rather than through the blnet .NET proxy that the C++ backend uses. That is not a
        /// preference between two workable routes. The proxy is a NATIVE C ABI bridge:
        /// <c>[UnmanagedCallersOnly]</c> exports on a Native AOT shim reached through a
        /// function-pointer table, which exists because native code has no other way into .NET.
        /// Managed code cannot call an <c>UnmanagedCallersOnly</c> method at all, so an MSIL
        /// program could only reach the proxy by P/Invoking the native export so it could call
        /// back into the CLR — for members the CLR already offers — and every emitted binary would
        /// then depend on the shim being built and deployed. (<c>ResolvedNetTarget</c>, the
        /// descriptor that drives proxy lowering, is also null on this path: the resolver is not
        /// engaged for a plain compilation.)</para>
        ///
        /// <para>⛔ <b>Keyed on the FULL dotted name, and that is load-bearing.</b> The obvious
        /// shortcut — strip the <c>Type.</c> prefix and match the member alone — routes
        /// <c>Decimal.Round</c> onto <c>Math.Round</c>: a silent mis-emission rather than a missing
        /// one. Here <c>Decimal.Round</c> is simply absent and is refused.</para>
        ///
        /// <para><b>Overloads are matched on argument IL specs, never on count alone.</b>
        /// <c>Math.Abs</c> has int32, int64 and float64 forms that differ only in signature;
        /// picking by arity would emit a call that binds to the wrong one or to nothing.</para>
        ///
        /// <para>Deliberately narrow, on the same principle as <c>CollectionMembers</c> and
        /// <c>ExceptionMembers</c>: a guessed signature assembles cleanly — ilasm does not resolve
        /// member references — and fails at run time with MissingMethodException.</para>
        /// </summary>
        private static readonly Dictionary<string, (string Token, NetStaticOverload[] Overloads)> NetStaticMembers =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["Math.Sqrt"] = ("[mscorlib]System.Math", new[] { new NetStaticOverload("float64", new[] { "float64" }) }),
                ["Math.Floor"] = ("[mscorlib]System.Math", new[] { new NetStaticOverload("float64", new[] { "float64" }) }),
                ["Math.Ceiling"] = ("[mscorlib]System.Math", new[] { new NetStaticOverload("float64", new[] { "float64" }) }),
                ["Math.Pow"] = ("[mscorlib]System.Math", new[] { new NetStaticOverload("float64", new[] { "float64", "float64" }) }),
                ["Math.Abs"] = ("[mscorlib]System.Math", new[]
                {
                    new NetStaticOverload("int32", new[] { "int32" }),
                    new NetStaticOverload("int64", new[] { "int64" }),
                    new NetStaticOverload("float64", new[] { "float64" }),
                    new NetStaticOverload(DecimalSpec, new[] { DecimalSpec }),
                }),
                ["Math.Min"] = ("[mscorlib]System.Math", new[]
                {
                    new NetStaticOverload("int32", new[] { "int32", "int32" }),
                    new NetStaticOverload("int64", new[] { "int64", "int64" }),
                    new NetStaticOverload("float64", new[] { "float64", "float64" }),
                }),
                ["Math.Max"] = ("[mscorlib]System.Math", new[]
                {
                    new NetStaticOverload("int32", new[] { "int32", "int32" }),
                    new NetStaticOverload("int64", new[] { "int64", "int64" }),
                    new NetStaticOverload("float64", new[] { "float64", "float64" }),
                }),
                // ⚠ The Decimal rows (task #129) come AFTER float64, and no widening reaches them —
                // an Integer argument still binds Round(float64) exactly as before. Round(Decimal) is
                // banker's rounding, like Round(Double): Math.Round(2.5D) is 2, Math.Round(2.345D, 2)
                // is 2.34.
                ["Math.Round"] = ("[mscorlib]System.Math", new[]
                {
                    new NetStaticOverload("float64", new[] { "float64" }),
                    new NetStaticOverload(DecimalSpec, new[] { DecimalSpec }),
                    new NetStaticOverload(DecimalSpec, new[] { DecimalSpec, "int32" }),
                }),

                ["Decimal.Parse"] = (DecimalToken, new[] { new NetStaticOverload(DecimalSpec, new[] { "string" }) }),

                ["Convert.ToInt32"] = ("[mscorlib]System.Convert", new[]
                {
                    new NetStaticOverload("int32", new[] { "string" }),
                    new NetStaticOverload("int32", new[] { "float64" }),
                }),
                ["Convert.ToDouble"] = ("[mscorlib]System.Convert", new[]
                {
                    new NetStaticOverload("float64", new[] { "string" }),
                    new NetStaticOverload("float64", new[] { "int32" }),
                }),

                // ⛔ No String.* rows: `String` is a reserved type keyword and the parser rejects
                // it at the start of an expression, so `String.IsNullOrEmpty(s)` never reaches
                // this backend on ANY target. A row here would be untestable by the round-trip
                // contract the refusal message promises.
            };

        private static readonly Dictionary<string, (string Token, string ReturnSpec)> NetStaticProperties =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["DateTime.Now"] = ("[mscorlib]System.DateTime", "valuetype [mscorlib]System.DateTime"),
                ["DateTime.Today"] = ("[mscorlib]System.DateTime", "valuetype [mscorlib]System.DateTime"),
                ["DateTime.UtcNow"] = ("[mscorlib]System.DateTime", "valuetype [mscorlib]System.DateTime"),
            };

        /// <summary>
        /// The .NET STATIC FIELDS this backend can read, keyed on the full dotted name as
        /// <see cref="NetStaticMembers"/> is, with the field's IL spec, its owner's token and the
        /// member's own spelling (VB is case-insensitive; IL is not).
        ///
        /// <para>Deliberately narrow, on the same principle as <see cref="NetStaticMembers"/>: a
        /// guessed field reference assembles cleanly and fails at run time with
        /// MissingFieldException. <c>Decimal.MaxValue</c>/<c>MinValue</c> (task #129) are
        /// <c>static initonly</c> fields in the BCL (a Decimal constant is not a metadata literal),
        /// so <c>ldsfld</c> reads them.</para>
        /// </summary>
        private static readonly Dictionary<string, (string Spec, string Owner, string Member, TypeInfo Type)> NetStaticFields =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["Decimal.MaxValue"] = (DecimalSpec, DecimalToken, "MaxValue", new TypeInfo("Decimal", TypeKind.Primitive)),
                ["Decimal.MinValue"] = (DecimalSpec, DecimalToken, "MinValue", new TypeInfo("Decimal", TypeKind.Primitive)),
            };

        /// <summary>
        /// Resolves a dotted static call to its recorded IL signature, matching the overload on
        /// argument specs. Returns false when the receiver is not a .NET static type at all — that
        /// call belongs to some other arm — and throws when the type IS one but the member or the
        /// argument shape has no recorded signature.
        /// </summary>
        private bool TryResolveNetStaticCall(
            string funcName, List<IRValue> args, out string token, out NetStaticOverload overload)
        {
            token = null;
            overload = null;

            var dot = funcName?.IndexOf('.') ?? -1;
            if (dot <= 0) return false;

            var typeName = funcName.Substring(0, dot);
            if (!IRBuilder.IsKnownNetStaticTypeName(typeName)) return false;

            // A recognized .NET static type whose member routes elsewhere (the Console aliases)
            // is not this arm's business.
            if (DottedStdLibAliases.ContainsKey(funcName.ToLowerInvariant())) return false;

            if (!NetStaticMembers.TryGetValue(funcName, out var entry))
            {
                throw new ForeignFeatureException(
                    $"MSIL: '{funcName}' is outside the supported .NET static surface. The members "
                    + "whose IL signatures are recorded are emitted as direct calls; anything else "
                    + "would need a guessed signature, which assembles and then fails with "
                    + "MissingMethodException at run time. ⛔ Matching on the member name alone "
                    + "instead would be worse: it routes Decimal.Round onto Math.Round, a silent "
                    + "wrong answer. Add a row to MSILCodeGenerator.NetStaticMembers plus a "
                    + "round-trip test to widen the set.");
            }

            var argumentSpecs = args.Select(a => IlTypeSpec(a.Type)).ToArray();

            // Exact match first, so a widening is never preferred over a signature that already
            // fits — `Math.Abs(-7)` must pick the int32 form, not widen to the float64 one.
            overload = entry.Overloads.FirstOrDefault(
                o => o.ParameterSpecs.Length == argumentSpecs.Length
                     && o.ParameterSpecs.Zip(argumentSpecs, (p, a) => p == a).All(match => match));

            if (overload != null)
            {
                _netStaticConversions = new string[argumentSpecs.Length];
                token = entry.Token;
                return true;
            }

            // Then a match reachable by LOSSLESS widening. `Math.Sqrt(16)` is natural to write and
            // the C# backend accepts it (C# widens implicitly), so refusing it would be a
            // divergence between two backends over an integer literal. Only widenings that cannot
            // lose a value are allowed — int64/uint64 to float64 is NOT one of them above 2^53,
            // and silently rounding a caller's value is the class of defect this file is full of.
            foreach (var candidate in entry.Overloads)
            {
                if (candidate.ParameterSpecs.Length != argumentSpecs.Length) continue;

                var conversions = new string[argumentSpecs.Length];
                var usable = true;
                for (var i = 0; i < argumentSpecs.Length; i++)
                {
                    if (candidate.ParameterSpecs[i] == argumentSpecs[i]) continue;
                    if (TryLosslessWidening(argumentSpecs[i], candidate.ParameterSpecs[i], out conversions[i])) continue;
                    usable = false;
                    break;
                }

                if (!usable) continue;

                _netStaticConversions = conversions;
                overload = candidate;
                token = entry.Token;
                return true;
            }

            if (overload == null)
            {
                var got = argumentSpecs.Length == 0 ? "no arguments" : string.Join(", ", argumentSpecs);
                var offered = string.Join(" | ", entry.Overloads.Select(o => string.Join(", ", o.ParameterSpecs)));
                throw new ForeignFeatureException(
                    $"MSIL: '{funcName}' has no recorded overload taking ({got}). Recorded: "
                    + $"({offered}). Overloads are matched on argument types, never on count — "
                    + "Math.Abs has int32, int64 and float64 forms that differ only in signature, "
                    + "so picking by arity emits a call that binds to the wrong one or to nothing.");
            }

            token = entry.Token;
            return true;
        }

        /// <summary>
        /// Stdlib arms that emit a STATEMENT, not a value — their IL pushes nothing, so the
        /// caller must not store a result even when the IR types the call as value-returning.
        ///
        /// <para>⛔ This is the second half of the Console fix and is not optional. <c>IRBuilder</c>
        /// types <c>Console.WriteLine(x)</c> as returning <c>Object</c>, so routing it to the
        /// <c>printline</c> arm — which correctly emits <c>call void …Console::WriteLine(string)</c>
        /// — left the caller emitting a <c>stloc</c> for a value nothing pushed. That is a stack
        /// underflow: ilasm accepts it and the CLR rejects the method with
        /// InvalidProgramException. Fixing only the call name turned a MissingMethodException
        /// into an InvalidProgramException.</para>
        ///
        /// <para><c>CppCodeGenerator.IsVoidStdLibCall</c> is the same predicate for the same
        /// reason, and carries the same names. The two lists are separate because the backends
        /// share no emission code, so a name added to one arm set needs adding to both.</para>
        /// </summary>
        private static bool IsVoidStdLibArm(string loweredName) =>
            loweredName is "print" or "printline" or "randomize";

        /// <summary>
        /// The IL spec an arm of <see cref="TryEmitStdLibCall"/> really left on the stack, for the
        /// arms where the IR's type for the call does not say. Null means "the IR type is right",
        /// which today is every arm. Set by the arm, consumed immediately by its caller.
        ///
        /// <para>Its one user was <c>Asc</c>, while the front end typed that call <c>Object</c> and
        /// the int32 it yields had to be boxed into an object slot. #181 registered <c>Asc</c>,
        /// <c>AscW</c>, <c>Chr</c> and <c>ChrW</c> in <c>SemanticAnalyzer.RegisterStdLibFunctions</c>
        /// (Integer and Char), so the IR type is right for them too; the bridge stays for the
        /// next arm whose IR type cannot say.</para>
        /// </summary>
        private string _stdLibResultSpec;

        /// <summary>
        /// The IL specs <c>conv.u2</c> can narrow to a <c>char</c>: the numeric ones. <c>bool</c>
        /// is absent deliberately — <c>conv.u2</c> would happily turn True into U+0001, and the C#
        /// backend refuses the same program (<c>((char)True)</c> is CS0030). <c>string</c> and
        /// <c>object</c> are absent because they are references, and narrowing a reference is the
        /// silent-wrong-answer case <see cref="RequireChrArgument"/> exists to stop.
        /// </summary>
        private static readonly HashSet<string> ChrArgumentSpecs = new(StringComparer.Ordinal)
        {
            "int8", "uint8", "int16", "uint16", "int32", "uint32", "int64", "uint64",
            "float32", "float64", "char",
        };

        /// <summary>
        /// ⛔ <c>Chr</c> and <c>Asc</c> take an <c>Object</c> parameter in
        /// <c>SemanticAnalyzer.RegisterStdLibFunctions</c> (as CInt does), so — unlike Mid, Left,
        /// Right, UCase, LCase, Trim, Replace, InStr and Len — <b>the front end type-checks nothing
        /// about their arguments</b>. Every other arm can trust that arg 0 is a String because
        /// semantic analysis already said so; these two cannot. (Until #181 they were not
        /// registered at all, and their RESULT typed Object too.)
        ///
        /// <para>Measured on the CLI, compiled, assembled and run, with the guards removed:</para>
        /// <list type="bullet">
        /// <item><c>Chr("x")</c> emitted <c>ldstr "x"; conv.u2; call Char::ToString(char)</c>,
        /// ran clean, and printed <b>Ԙ</b> — narrowing a string REFERENCE to a character. The C#
        /// backend refuses the same program.</item>
        /// <item><c>Chr(Asc("A"))</c> printed <b>鍀</b>: Asc's result is typed Object, so it
        /// arrives boxed and <c>conv.u2</c> narrows the box pointer.</item>
        /// <item><c>Asc(5)</c> emitted <c>ldc.i4.5; ldc.i4.0; callvirt String::get_Chars</c> and
        /// died with NullReferenceException — an integer used as a string reference.</item>
        /// </list>
        ///
        /// <para>⛔ <b>A clean run with a wrong answer is worse than the gap these arms close</b>,
        /// so a mistyped argument is refused here. Before these arms existed the same programs
        /// failed loudly with MissingMethodException; turning that into garbage output would be a
        /// regression dressed as a feature.</para>
        /// </summary>
        private void RequireChrArgument(IRValue argument)
        {
            var spec = IlTypeSpec(argument?.Type);
            if (ChrArgumentSpecs.Contains(spec)) return;

            throw new ForeignFeatureException(
                $"MSIL: 'Chr' needs a numeric argument; this one is '{spec}'. Chr takes an Object "
                + "parameter in SemanticAnalyzer.RegisterStdLibFunctions, so the front end does not "
                + "check its argument and nothing upstream rejects Chr(\"x\"). Emitting it anyway "
                + "means conv.u2 narrowing a REFERENCE to a character: measured, Chr(\"x\") ran "
                + "clean and printed a Cyrillic glyph. The C# backend refuses the same program "
                + "(CS0030).");
        }

        /// <summary>
        /// The companion guard for <c>Asc</c>/<c>AscW</c>. <c>string</c> and <c>char</c> are the
        /// intended arguments (a char is its own code, #181); <c>object</c> is allowed because it is
        /// how the IR types any unregistered intrinsic's result and the <c>callvirt</c> dispatches
        /// correctly when the object really is a string. Any other VALUE-typed argument can never be
        /// a string, so it is refused rather than emitted as the NullReferenceException it would
        /// become.
        /// </summary>
        private void RequireAscArgument(IRValue argument)
        {
            var spec = IlTypeSpec(argument?.Type);
            if (spec == "string" || spec == "object" || spec == "char") return;

            throw new ForeignFeatureException(
                $"MSIL: 'Asc' needs a String or Char argument; this one is '{spec}'. Asc takes an "
                + "Object parameter in SemanticAnalyzer.RegisterStdLibFunctions, so the front end "
                + "does not check its argument and nothing upstream rejects Asc(5). Emitting it "
                + "anyway calls String::get_Chars on a value type: measured, Asc(5) assembled and "
                + "died with NullReferenceException.");
        }

        /// <summary>The IL spec, Convert method and integral conv opcode of each narrow
        /// conversion intrinsic (#181).</summary>
        private static readonly Dictionary<string, (string Spec, string Convert, string Conv)> NarrowConversions =
            new(StringComparer.Ordinal)
            {
                ["cbyte"] = ("uint8", "ToByte", "conv.u1"),
                ["cshort"] = ("int16", "ToInt16", "conv.i2"),
                ["csbyte"] = ("int8", "ToSByte", "conv.i1"),
                ["cushort"] = ("uint16", "ToUInt16", "conv.u2"),
                ["cuint"] = ("uint32", "ToUInt32", "conv.u4"),
                ["culng"] = ("uint64", "ToUInt64", "conv.u8"),
            };

        /// <summary>
        /// One narrow conversion intrinsic over <paramref name="argument"/>. An Object or Decimal
        /// argument goes through the same helpers as <c>cint</c>'s; a String through
        /// <c>Convert.ToX(string)</c> (a conv opcode on a string REFERENCE would narrow the
        /// pointer); a Boolean is True = all bits set, as VB's CByte(True) is 255 — negated to
        /// -1 and SIGN-extended for the 64-bit target, since conv.u8 would zero-extend it.
        /// </summary>
        private void EmitNarrowConversion(string arm, IRValue argument)
        {
            var (spec, convert, conv) = NarrowConversions[arm];
            EmitLoadValue(argument);
            if (EmitConvertFromObject(argument, convert, spec)) return;
            if (EmitConvertFromDecimal(argument, spec)) return;

            var source = IlTypeSpec(argument?.Type);
            if (IsFloatingArgument(argument))
            {
                WriteLine("    conv.r8");
                WriteLine($"    call {spec} [mscorlib]System.Convert::{convert}(float64)");
            }
            else if (source == "string")
            {
                WriteLine($"    call {spec} [mscorlib]System.Convert::{convert}(string)");
            }
            else if (source == "bool")
            {
                WriteLine("    neg");
                WriteLine(spec == "uint64" ? "    conv.i8" : $"    {conv}");
            }
            else
            {
                WriteLine($"    {conv}");
            }
        }

        private bool TryEmitStdLibCall(string funcName, List<IRValue> args, bool hasReturn)
        {
            var lower = ResolveStdLibArm(funcName);
            _stdLibResultSpec = null;

            switch (lower)
            {
                case "printline":
                    if (args.Count > 0)
                    {
                        EmitLoadValue(args[0]);

                        // A string or any VALUE: its own overload, or boxed to its OWN type
                        // (task #171 for Char, #183 for the rest — Short, Byte, SByte, UShort,
                        // UInteger and ULong had no arm and fell to the `box object` below, a
                        // no-op on a value and an InvalidProgramException; Single was widened to
                        // WriteLine(float64) and printed 0.1F as 0.10000000149011612).
                        if (!TryEmitConsoleValueWrite("WriteLine", args[0]))
                        {
                            // A REFERENCE only (object, a class, an array). `box object` on a
                            // reference returns it unchanged (ECMA-335 III.4.1) — a no-op kept so
                            // this arm's output is byte-identical for the programs it already ran.
                            // ⛔ A value never reaches here: it would be the #183 crash again.
                            WriteLine("    box object");
                            WriteLine("    call void [mscorlib]System.Console::WriteLine(object)");
                        }
                        _currentStack--;
                    }
                    else
                    {
                        WriteLine("    call void [mscorlib]System.Console::WriteLine()");
                    }
                    return true;

                case "print":
                    if (args.Count > 0)
                    {
                        EmitLoadValue(args[0]);

                        // The SAME overload choice as WriteLine (task #183): the raw spelling
                        // below named `Write(int16)`, which does not exist — MissingMethodException
                        // for every Short, Byte, SByte and UShort.
                        if (!TryEmitConsoleValueWrite("Write", args[0]))
                        {
                            // A REFERENCE only: Write(object) for a class, an interface, a delegate
                            // or an array, Write(char[]) for a Char array (task #191 — this used
                            // to name a `Write(Foo)` that does not exist).
                            var argType = ConsoleReferenceOverload(args[0].Type);
                            WriteLine($"    call void [mscorlib]System.Console::Write({argType})");
                        }
                        _currentStack--;
                    }
                    return true;

                case "readline":
                    WriteLine("    call string [mscorlib]System.Console::ReadLine()");
                    _currentStack++;
                    return true;

                case "sqrt":
                    EmitLoadValue(args[0]);
                    WriteLine("    call float64 [mscorlib]System.Math::Sqrt(float64)");
                    return true;

                case "pow":
                    EmitLoadValue(args[0]);
                    EmitLoadValue(args[1]);
                    WriteLine("    call float64 [mscorlib]System.Math::Pow(float64, float64)");
                    _currentStack--;
                    return true;

                case "sin":
                    EmitLoadValue(args[0]);
                    WriteLine("    call float64 [mscorlib]System.Math::Sin(float64)");
                    return true;

                case "cos":
                    EmitLoadValue(args[0]);
                    WriteLine("    call float64 [mscorlib]System.Math::Cos(float64)");
                    return true;

                case "tan":
                    EmitLoadValue(args[0]);
                    WriteLine("    call float64 [mscorlib]System.Math::Tan(float64)");
                    return true;

                case "log":
                    EmitLoadValue(args[0]);
                    WriteLine("    call float64 [mscorlib]System.Math::Log(float64)");
                    return true;

                case "exp":
                    EmitLoadValue(args[0]);
                    WriteLine("    call float64 [mscorlib]System.Math::Exp(float64)");
                    return true;

                case "floor":
                    EmitLoadValue(args[0]);
                    WriteLine("    call float64 [mscorlib]System.Math::Floor(float64)");
                    return true;

                case "ceiling":
                    EmitLoadValue(args[0]);
                    WriteLine("    call float64 [mscorlib]System.Math::Ceiling(float64)");
                    return true;

                case "abs":
                    EmitLoadValue(args[0]);
                    WriteLine("    call float64 [mscorlib]System.Math::Abs(float64)");
                    return true;

                case "round":
                    EmitLoadValue(args[0]);
                    WriteLine("    call float64 [mscorlib]System.Math::Round(float64)");
                    return true;

                case "min":
                    EmitLoadValue(args[0]);
                    EmitLoadValue(args[1]);
                    WriteLine("    call float64 [mscorlib]System.Math::Min(float64, float64)");
                    _currentStack--;
                    return true;

                case "max":
                    EmitLoadValue(args[0]);
                    EmitLoadValue(args[1]);
                    WriteLine("    call float64 [mscorlib]System.Math::Max(float64, float64)");
                    _currentStack--;
                    return true;

                case "len":
                    EmitLoadValue(args[0]);
                    WriteLine("    callvirt instance int32 [mscorlib]System.String::get_Length()");
                    return true;

                // ============================================================================
                // The VB string intrinsics. ⛔ EVERY ONE OF THESE EMITS THE IL THAT THE C#
                // BACKEND'S OUTPUT COMPILES TO, INSTRUCTION FOR INSTRUCTION — see
                // CSharpStdLibProvider.EmitMid/EmitLeft/… — AND THAT IS THE WHOLE CONTRACT.
                //
                // ⚠ It is NOT the same thing as "VB semantics", and the difference is not
                // theoretical. Measured on this front end, all four backends, compiled and run:
                //
                //   Mid("abcdef", 5, 10)  C#: ArgumentOutOfRangeException   JS: "ef"
                //   Mid("abc", 0, 2)      C#: ArgumentOutOfRangeException   JS: "c"
                //   Left("abcdef", 10)    C#: ArgumentOutOfRangeException   JS: "abcdef"
                //   Right("abcdef", 10)   C#: ArgumentOutOfRangeException   JS: "abcdef"
                //   Asc("")               C#: IndexOutOfRangeException      JS: NaN
                //
                // Real VB clamps and returns the short string; BasicLang's C# backend does not,
                // and `BasicLang.Runtime.BasicLangRuntime.Mid` — which DOES clamp — is dead code
                // that no backend calls. So there is no single existing answer to copy. MSIL is
                // the OTHER .NET backend, and the precedent this file already set for a .NET/.NET
                // split is the `cint` arm below: when the two disagreed, MSIL was changed to match
                // C#. Matching it here keeps the two .NET targets byte-identical on every input,
                // including the throwing ones, and leaves the clamping question — which belongs to
                // all five backends at once — to be settled in one place rather than invented here.
                //
                // ⛔ Do NOT "fix" one of these into clamping on its own. A clamp on MSIL alone
                // turns an exception both .NET backends agree on into a silent different answer
                // on one of them, which is strictly worse than the gap.

                // C#: str.Substring(start - 1, length). `Mid` is 1-BASED and the `- 1` is the
                // whole reason this cannot be a bare Substring; dropping it is an off-by-one that
                // assembles, runs, and returns the wrong characters.
                // ⚠ Only the 3-argument form exists: SemanticAnalyzer registers Mid with exactly
                // three parameters, so `Mid(s, 3)` is rejected by the front end on every backend
                // ("Function 'Mid' expects 3 argument(s), got 2") and never reaches any emitter.
                case "mid":
                    EmitLoadValue(args[0]);
                    EmitLoadValue(args[1]);
                    WriteLine("    ldc.i4.1");
                    WriteLine("    sub");
                    EmitLoadValue(args[2]);
                    WriteLine("    callvirt instance string [mscorlib]System.String::Substring(int32, int32)");
                    _currentStack -= 2;
                    return true;

                // C#: str.Substring(0, length).
                case "left":
                    EmitLoadValue(args[0]);
                    WriteLine("    ldc.i4.0");
                    EmitLoadValue(args[1]);
                    WriteLine("    callvirt instance string [mscorlib]System.String::Substring(int32, int32)");
                    _currentStack -= 2;
                    return true;

                // C#: str.Substring(str.Length - length) — which needs the receiver TWICE.
                //
                // ⛔ `dup`, not a second EmitLoadValue, and this is a deliberate divergence from
                // the C# backend rather than an oversight. `EmitRight` interpolates `{str}` twice,
                // so the receiver EXPRESSION is evaluated twice: measured on
                // `Right(Tag(), 2)` where Tag prints, C# printed "tag" TWICE while JavaScript and
                // C++ printed it once. Two of the three agree, a side effect happening twice is a
                // defect by any reading, and `dup` is also the only spelling here that cannot
                // duplicate work. The C# backend's double evaluation is recorded as its own bug.
                case "right":
                    EmitLoadValue(args[0]);
                    WriteLine("    dup");
                    WriteLine("    callvirt instance int32 [mscorlib]System.String::get_Length()");
                    EmitLoadValue(args[1]);
                    WriteLine("    sub");
                    WriteLine("    callvirt instance string [mscorlib]System.String::Substring(int32)");
                    _currentStack--;
                    return true;

                case "ucase":
                    EmitLoadValue(args[0]);
                    WriteLine("    callvirt instance string [mscorlib]System.String::ToUpper()");
                    return true;

                case "lcase":
                    EmitLoadValue(args[0]);
                    WriteLine("    callvirt instance string [mscorlib]System.String::ToLower()");
                    return true;

                case "trim":
                    EmitLoadValue(args[0]);
                    WriteLine("    callvirt instance string [mscorlib]System.String::Trim()");
                    return true;

                // C#: str.Replace(find, replaceWith) — which replaces EVERY occurrence, the
                // answer JavaScript and C++ also give ("banana"/"a"/"o" → "bonono" on all three).
                case "replace":
                    EmitLoadValue(args[0]);
                    EmitLoadValue(args[1]);
                    EmitLoadValue(args[2]);
                    WriteLine("    callvirt instance string [mscorlib]System.String::Replace(string, string)");
                    _currentStack -= 2;
                    return true;

                // C#: (str.IndexOf(search) + 1). ⛔ The `+ 1` is what makes InStr 1-BASED and what
                // makes NOT FOUND come out as 0 rather than .NET's -1 — one addition carrying two
                // separate parts of the contract. Measured 3 / 1 / 0 on found-middle / found-first
                // / absent, identically on C# and JavaScript.
                case "instr":
                    EmitLoadValue(args[0]);
                    EmitLoadValue(args[1]);
                    WriteLine("    callvirt instance int32 [mscorlib]System.String::IndexOf(string)");
                    WriteLine("    ldc.i4.1");
                    WriteLine("    add");
                    _currentStack--;
                    return true;

                // C#: (char)(code) — a Char, as the front end types Chr/ChrW (#181). `conv.u2`
                // performs the (char) cast: without it a non-int32 argument (a Double, a Long) does
                // not match the char the slot holds.
                case "chr":
                case "chrw":
                    if (IsDeclaredModuleProcedure(funcName)) return false;
                    RequireChrArgument(args[0]);
                    EmitLoadValue(args[0]);
                    WriteLine("    conv.u2");
                    return true;

                // C#: (int)str[0], i.e. the Chars indexer at 0 — or, for a Char argument, the
                // character itself: a char on the evaluation stack IS an int32, so neither form
                // needs a conversion opcode, and the IR types the call Integer (#181).
                case "asc":
                case "ascw":
                    if (IsDeclaredModuleProcedure(funcName)) return false;
                    RequireAscArgument(args[0]);
                    EmitLoadValue(args[0]);
                    if (IlTypeSpec(args[0]?.Type) == "char") return true;
                    WriteLine("    ldc.i4.0");
                    WriteLine("    callvirt instance char [mscorlib]System.String::get_Chars(int32)");
                    return true;

                // #181: CByte/CShort/CSByte/CUShort/CUInt/CULng, arm for arm what `cint` does — a
                // floating argument rounds HALF-TO-EVEN through Convert (2.5 -> 2, 3.5 -> 4), an
                // integral one is the unchecked conv, exactly as cint's conv.i4 is unchecked.
                // ⚠ These six, Asc/AscW and Chr/ChrW yield to a procedure the program declares
                // under the same name: before #181 none of them was typed, and a user's own
                // `Function AscW` was the only one there was. (The older arms here do not ask.)
                case "cbyte":
                case "cshort":
                case "csbyte":
                case "cushort":
                case "cuint":
                case "culng":
                    if (IsDeclaredModuleProcedure(funcName)) return false;
                    EmitNarrowConversion(lower, args[0]);
                    return true;

                // ⛔ ROUNDS HALF-TO-EVEN, and `conv.i4` alone does NOT — it truncates, which is
                // not what CInt means. Measured across the backends on
                // CInt(7.5)/CInt(8.5)/CInt(7.9)/CInt(-7.5): C# emits Convert.ToInt32 and printed
                // 8,8,8,-8 (the VB answer), while MSIL, JavaScript and C++ all printed 7,8,7,-7.
                // One language, two answers. Convert.ToInt32 is exactly
                // Math.Round(x, MidpointRounding.ToEven) — verified on ten values including the
                // midpoints 8.5 -> 8 and 2.5 -> 2 that separate it from AwayFromZero.
                //
                // ⚠ Only for a FLOATING argument, and the reason differs per arm — measured,
                // because the tempting reason is wrong. Routing an integral through the float64
                // overload DOES verify (a `conv.r8` in front makes it legal IL), and for CInt it
                // is even equivalent: a 32-bit Integer is exact in a double, so a mutation that
                // rounds the integral case too passes every test. The guard stays on `cint` as an
                // early-out, not a correctness claim.
                //
                // ⛔ On `clng` it IS correctness. A Long above 2^53 does not survive a double
                // round trip: measured, CLng(9007199254740993) answers itself today and would
                // answer 9007199254740992 through float64.
                case "cint":
                    EmitLoadValue(args[0]);
                    if (EmitConvertFromObject(args[0], "ToInt32", "int32")) return true;
                    if (EmitConvertFromDecimal(args[0], "int32")) return true;
                    if (IsFloatingArgument(args[0]))
                    {
                        WriteLine("    conv.r8");
                        WriteLine("    call int32 [mscorlib]System.Convert::ToInt32(float64)");
                    }
                    else
                    {
                        WriteLine("    conv.i4");
                    }
                    return true;

                case "clng":
                    EmitLoadValue(args[0]);
                    if (EmitConvertFromObject(args[0], "ToInt64", "int64")) return true;
                    if (EmitConvertFromDecimal(args[0], "int64")) return true;
                    if (IsFloatingArgument(args[0]))
                    {
                        WriteLine("    conv.r8");
                        WriteLine("    call int64 [mscorlib]System.Convert::ToInt64(float64)");
                    }
                    else
                    {
                        WriteLine("    conv.i8");
                    }
                    return true;

                case "cdbl":
                    EmitLoadValue(args[0]);
                    if (EmitConvertFromObject(args[0], "ToDouble", "float64")) return true;
                    if (EmitConvertFromDecimal(args[0], "float64")) return true;
                    WriteLine("    conv.r8");
                    return true;

                case "csng":
                    EmitLoadValue(args[0]);
                    if (EmitConvertFromObject(args[0], "ToSingle", "float32")) return true;
                    if (EmitConvertFromDecimal(args[0], "float32")) return true;
                    WriteLine("    conv.r4");
                    return true;

                // ⚠ An Object argument ONLY. CBool had no arm on this backend at all, so every other
                // argument still falls through to the refusal it always reached ("neither a
                // procedure this program declares nor a delegate value") — widening CBool to the
                // value types is its own job (VB's nonzero rule, and C#'s VB parser for a String).
                // Returning false here emits nothing, so that fall-through is unchanged.
                case "cbool":
                    if (args.Count != 1 || !IsObjectOperand(args[0]?.Type)) return false;
                    EmitLoadValue(args[0]);
                    EmitConvertFromObject(args[0], "ToBoolean", "bool");
                    return true;

                case "cstr":
                    EmitLoadValue(args[0]);
                    if (EmitConvertFromObject(args[0], "ToString", "string")) return true;
                    var srcType = MapType(args[0].Type);
                    if (srcType != "string")
                    {
                        // box takes a TYPE TOKEN. `box [int32]` named an assembly, not a type.
                        WriteLine($"    box {IlTypeToken(args[0].Type)}");
                        WriteLine("    callvirt instance string [mscorlib]System.Object::ToString()");
                    }
                    return true;

                case "rnd":
                    // Use System.Random - simplified version
                    WriteLine("    newobj instance void [mscorlib]System.Random::.ctor()");
                    WriteLine("    callvirt instance float64 [mscorlib]System.Random::NextDouble()");
                    _currentStack++;
                    return true;

                default:
                    return false;
            }
        }

        public override void Visit(IRReturn ret)
        {
            // ⛔ The method's return is a slot like any other (task #177): `Return s.Area` or
            // `Return 42` from `Function … As Object` left a raw int32 where the signature says
            // `object` — InvalidProgramException. Fitted to what the method DECLARES it returns.
            var returnSpec = _currentFunction?.ReturnType != null ? MapType(_currentFunction.ReturnType) : null;

            if (_regionBlocks == null)
            {
                if (ret.Value != null)
                {
                    EmitLoadValue(ret.Value);
                    EmitCoerceToSlot(ret.Value.Type, returnSpec);
                }
                WriteLine("    ret");
                return;
            }

            // `ret` is ILLEGAL inside a protected region — the CLR rejects the whole method, which
            // is what `Return` inside a Try used to produce. Lower it the way a real compiler does:
            // park the value in a slot and `leave` to the one exit that owns the `ret`. Going out
            // through `leave` is also what runs an enclosing `finally`, so this is not merely legal
            // but the only spelling with the right semantics.
            if (_regionIsFinally)
            {
                throw new ForeignFeatureException(
                    "MSIL: 'Return' inside a Finally block has no IL lowering. A finally handler "
                    + "may only be left by endfinally — it cannot return, and it cannot swallow the "
                    + "exception in flight by returning a value. Move the Return after the End Try.");
            }

            if (ret.Value != null)
            {
                if (_methodExitResultLocal < 0)
                {
                    throw new ForeignFeatureException(
                        "MSIL: a value-returning 'Return' inside a Try appeared in a method with no "
                        + "result slot reserved. This is an emitter invariant failure, not a source "
                        + "problem — AllocateExceptionHandlingLocals reserves the slot for every "
                        + "non-void function containing a Try.");
                }
                EmitLoadValue(ret.Value);
                EmitCoerceToSlot(ret.Value.Type, LocalSlotSpec(_methodExitResultLocal));
                EmitStloc(_methodExitResultLocal);
            }

            _methodExitUsed = true;
            WriteLine($"    leave {_methodExitLabel}");
        }

        public override void Visit(IRBranch branch)
        {
            // ⛔ <c>Exit For</c> and the end of an ordinary iteration are the SAME branch to the
            // SAME block in the IR — <c>IRBuilder</c> gives a loop's break and continue targets
            // one block — and <c>IRBranch.IsLoopExit</c> is the only thing that tells them apart.
            // C++ and JavaScript have both read it since task_4cc381f1; MSIL never did, so
            // <c>Exit For</c> inside a <c>For Each</c> ran as <c>Continue For</c>: measured, a loop
            // over 1,2,3,4 exiting at 3 totalled 7 instead of 3, from a program that ran clean.
            // ⛔ It cannot be recovered positionally — an <c>If</c> in the body produces a merge
            // block that branches to the same place and MUST stay an iteration.
            EmitRegionAwareBranch(branch.Target, branch.IsLoopExit);
        }

        public override void Visit(IRConditionalBranch condBranch)
        {
            EmitLoadValue(condBranch.Condition);
            _currentStack--;

            var trueTarget = condBranch.TrueTarget;
            var falseTarget = condBranch.FalseTarget;

            // An edge to a For Each's continuation, taken from inside its body, is the next
            // ITERATION — and the loop head is always inside whatever region encloses it, so the
            // region test below must not see this target at all. Without this arm an `If` inside
            // a loop body branches out of the loop on its first true test.
            if (IsIterationBranch(trueTarget, out var trueIterationHead) && !IterationHeadIsOutsideRegion(trueTarget))
            {
                WriteLine($"    brtrue {trueIterationHead}");
                EmitRegionAwareBranch(falseTarget);
                return;
            }

            if (!LeavesRegion(trueTarget))
            {
                WriteLine($"    brtrue {SanitizeLabel(trueTarget.Name)}");
                EmitRegionAwareBranch(falseTarget);
                return;
            }

            // `brtrue` cannot cross a protected region's edge — only `leave`/`endfinally` may. Bounce
            // the taken edge through a trampoline INSIDE the region, which then leaves properly.
            var trampoline = $"eh_edge_{_labelCounter++}";
            WriteLine($"    brtrue {trampoline}");
            EmitRegionAwareBranch(falseTarget);
            WriteLine($"  {trampoline}:");
            EmitRegionAwareBranch(trueTarget);
        }

        /// <summary>
        /// True when branching to <paramref name="target"/> would cross out of the region being
        /// emitted. False everywhere outside a region, which is why ordinary code is unaffected.
        /// </summary>
        private bool LeavesRegion(BasicBlock target) =>
            _regionBlocks != null && target != null && !_regionBlocks.Contains(target);

        /// <summary>
        /// True when a branch to <paramref name="target"/> is the end of a <c>For Each</c>
        /// ITERATION rather than the end of the loop, giving the loop head to branch to.
        ///
        /// <para>Only ever true while that loop's body is being emitted — the entry is pushed and
        /// popped around the body — so the identical branch AFTER the loop still goes to the
        /// continuation.</para>
        /// </summary>
        private bool IsIterationBranch(BasicBlock target, out string loopHead)
        {
            loopHead = null;
            return target != null && _foreachContinueLabels.TryGetValue(target, out loopHead);
        }

        /// <summary>
        /// Whether the loop head of the iteration ending at <paramref name="target"/> is OUTSIDE the
        /// region being emitted: a <c>Continue For</c> in a Try inside the loop. Such an edge must
        /// <c>leave</c>; every other iteration branch is inside the same region as its head.
        /// </summary>
        private bool IterationHeadIsOutsideRegion(BasicBlock target) =>
            _regionBlocks != null && !ReferenceEquals(_regionBlocks, _foreachRegions.GetValueOrDefault(target));

        /// <summary>
        /// An unconditional transfer to <paramref name="target"/>, spelled the way the CURRENT
        /// region allows: <c>br</c> within the region (or outside any), <c>leave</c> out of a
        /// try/catch, and <c>endfinally</c> out of a finally — where the target is implicit,
        /// because a finally resumes whatever unwinding or <c>leave</c> entered it and cannot
        /// choose its own destination.
        /// </summary>
        /// <param name="isLoopExit">
        /// True for the branch an <c>Exit For</c> emits, which targets the loop's continuation
        /// exactly as the end of an iteration does and must NOT be redirected back to the head.
        /// </param>
        private void EmitRegionAwareBranch(BasicBlock target, bool isLoopExit = false)
        {
            // Checked FIRST, and before the region test: the loop head is inside the region, so
            // classifying this edge as one that leaves would emit `leave` out of a Try for what
            // is only the next iteration of a loop inside it.
            if (!isLoopExit && IsIterationBranch(target, out var iterationHead))
            {
                if (!IterationHeadIsOutsideRegion(target)) WriteLine($"    br {iterationHead}");
                else WriteLine(_regionIsFinally ? "    endfinally" : $"    leave {iterationHead}");
                return;
            }

            if (!LeavesRegion(target))
            {
                WriteLine($"    br {SanitizeLabel(target.Name)}");
                return;
            }

            WriteLine(_regionIsFinally ? "    endfinally" : $"    leave {SanitizeLabel(target.Name)}");
        }

        /// <summary>
        /// Lowers a <c>Select Case</c> to an ordered chain of comparisons — one test per case in
        /// source order, first match wins, falling through to the Else/default target.
        ///
        /// <para>⛔ <b>Do not "restore" the IL <c>switch</c> instruction here.</b> It was what
        /// this method emitted, and it was wrong twice over. First, IL <c>switch</c> is
        /// <b>index</b>-based: it pops an unsigned int32 <i>i</i> and jumps to the <i>i</i>-th
        /// label, so even a fully populated table sends <c>Case 1, 2, 3</c> to the wrong arms and
        /// cannot express a string, a range, a comparison or a <c>When</c> guard at all. Second,
        /// the table it built came from <see cref="IRSwitch.Cases"/>, and the parser routes EVERY
        /// case value into <see cref="IRSwitch.PatternCases"/> — <c>Cases</c> stays empty (the
        /// same fact <c>ControlFlowGraph</c> and <c>CppCodeGenerator</c> both record). So the
        /// emitted table was <c>switch ()</c>, empty, followed by an UNCONDITIONAL branch to the
        /// default: every input took <c>Case Else</c>, in code that assembled and ran clean. The
        /// legacy <c>Cases</c> list is still walked below, ahead of the patterns, so a future
        /// front end that does populate it keeps working.</para>
        ///
        /// <para>This mirrors <c>CppCodeGenerator.Visit(IRSwitch)</c>, which lowers the same IR to
        /// an if/else-if chain of gotos for the same reason. The pattern VALUES (range bounds,
        /// comparison operands) were already emitted into this block by <c>IRBuilder</c> before
        /// the switch instruction, so re-loading them here cannot re-run a side effect.</para>
        /// </summary>
        public override void Visit(IRSwitch switchInst)
        {
            var subject = switchInst.Value;

            foreach (var (caseValue, target) in switchInst.Cases)
            {
                var noMatch = NextCaseLabel();
                EmitCaseEqualityTest(subject, caseValue, noMatch);
                WriteLine($"    br {SanitizeLabel(target.Name)}");
                WriteLine($"  {noMatch}:");
            }

            foreach (var patternCase in switchInst.PatternCases)
            {
                var noMatch = NextCaseLabel();
                EmitPatternTest(subject, patternCase, noMatch);
                WriteLine($"    br {SanitizeLabel(patternCase.Target.Name)}");
                WriteLine($"  {noMatch}:");
            }

            WriteLine($"    br {SanitizeLabel(switchInst.DefaultTarget.Name)}");
        }

        /// <summary>A fresh IL label for one link of a Select Case comparison chain.</summary>
        private string NextCaseLabel() => $"case_test_{_labelCounter++}";

        /// <summary>
        /// Emits the full test for one pattern case: the value test AND its optional <c>When</c>
        /// guard. Falls through when the case matches; branches to <paramref name="noMatch"/>
        /// when it does not. Leaves the evaluation stack balanced on both paths.
        /// </summary>
        private void EmitPatternTest(IRValue subject, IRPatternCase patternCase, string noMatch)
        {
            EmitPatternValueTest(subject, patternCase, noMatch);

            if (patternCase.WhenGuard != null)
            {
                EmitInlineValue(patternCase.WhenGuard);
                WriteLine($"    brfalse {noMatch}");
                _currentStack--;
            }
        }

        /// <summary>
        /// The value/range/comparison half of a pattern test, without the <c>When</c> guard.
        /// Recursion target for <c>Or</c> alternatives — which is why it is split out, and why
        /// an alternative's own guard is not evaluated here (<c>CppCodeGenerator</c> makes the
        /// same split for the same reason; the parser attaches <c>When</c> to the case, not to
        /// an alternative).
        /// </summary>
        private void EmitPatternValueTest(IRValue subject, IRPatternCase patternCase, string noMatch)
        {
            switch (patternCase)
            {
                case IRConstantPatternCase constantCase:
                    EmitCaseEqualityTest(subject, constantCase.Value, noMatch);
                    break;

                case IRRangePatternCase rangeCase:
                    EmitCaseRelationalTest(subject, rangeCase.LowerBound, ">=", noMatch);
                    EmitCaseRelationalTest(subject, rangeCase.UpperBound, "<=", noMatch);
                    break;

                case IRComparisonPatternCase comparisonCase:
                    EmitCaseRelationalTest(subject, comparisonCase.CompareValue, comparisonCase.Operator, noMatch);
                    break;

                case IRNothingPatternCase nothingCase:
                    EmitNothingTest(subject, nothingCase, noMatch);
                    break;

                case IROrPatternCase orCase:
                    if (orCase.Alternatives.Count == 0)
                    {
                        WriteLine($"    br {noMatch}");
                        break;
                    }

                    var matched = NextCaseLabel();
                    foreach (var alternative in orCase.Alternatives)
                    {
                        var nextAlternative = NextCaseLabel();
                        EmitPatternValueTest(subject, alternative, nextAlternative);
                        WriteLine($"    br {matched}");
                        WriteLine($"  {nextAlternative}:");
                    }
                    WriteLine($"    br {noMatch}");
                    WriteLine($"  {matched}:");
                    break;

                default:
                    throw new ForeignFeatureException(
                        $"MSIL: the Select Case pattern '{patternCase.GetType().Name}' has no IL "
                        + "lowering. MSIL carries constant, range, comparison, Nothing and Or "
                        + "patterns plus When guards; a type/tuple/binding pattern needs "
                        + "isinst/deconstruction support this backend does not have. Emitting "
                        + "nothing for it would silently route the case to Case Else, so it is "
                        + "refused here instead.");
            }
        }

        /// <summary>
        /// Compares <paramref name="subject"/> with <paramref name="value"/> and branches to
        /// <paramref name="branchTo"/>. By default that is the NO-MATCH edge of a <c>Case x</c>,
        /// so the branch is taken when the two are UNEQUAL; <paramref name="branchWhenEqual"/>
        /// flips it for <c>Case Is &lt;&gt; x</c>, whose no-match edge is equality.
        ///
        /// <para>A string operand goes through <c>String::Equals</c>, not <c>beq</c>/<c>bne.un</c>:
        /// those compare the REFERENCE, so <c>Select Case s</c> over string cases would match only
        /// when the two strings happened to be the same interned object — true for literals the
        /// runtime interned together, false for a string that was built or read at run time. That
        /// is a wrong answer that passes every test written with literals. Numeric and reference
        /// cases use <c>beq</c>/<c>bne.un</c>, bit-exact for integers and NaN-correct for floats.
        /// An Object operand takes neither path. It gets VB's late-bound comparison
        /// (<see cref="EmitLateBoundCaseTest"/>).</para>
        /// </summary>
        private void EmitCaseEqualityTest(IRValue subject, IRValue value, string branchTo, bool branchWhenEqual = false)
        {
            if (IsLateBoundComparison(subject, value))
            {
                EmitLateBoundCaseTest(subject, value, CompareKind.Eq, branchTo, branchWhenTrue: branchWhenEqual);
                return;
            }

            if (IsDecimalCaseTest(subject, value))
            {
                EmitDecimalCaseTest(subject, value, CompareKind.Eq, branchTo, branchWhenTrue: branchWhenEqual);
                return;
            }

            // #206: a String case is VB's String equality, so Nothing meets "" (one rule with `=`).
            if (IRCompare.IsStringEquality(subject, value))
            {
                EmitStringEquality(subject, value, EmitLoadValue);
                WriteLine($"    {(branchWhenEqual ? "brtrue" : "brfalse")} {branchTo}");
                _currentStack--;
                return;
            }

            EmitLoadValue(subject);
            EmitLoadValue(value);

            if (IsStringOperand(subject) || IsStringOperand(value))
            {
                WriteLine("    call bool [mscorlib]System.String::Equals(string, string)");
                _currentStack--;
                WriteLine($"    {(branchWhenEqual ? "brtrue" : "brfalse")} {branchTo}");
                _currentStack--;
                return;
            }

            WriteLine($"    {(branchWhenEqual ? "beq" : "bne.un")} {branchTo}");
            _currentStack -= 2;
        }

        /// <summary>
        /// <c>subject op value</c> for a <c>Case Is &gt; x</c> / range bound, branching to
        /// <paramref name="noMatch"/> when the relation is false.
        ///
        /// <para>Built from <c>clt</c>/<c>cgt</c>/<c>ceq</c> + a <c>brtrue</c>/<c>brfalse</c>
        /// rather than the <c>blt</c>/<c>bgt</c> branch forms, because the NEGATION of an
        /// ordered comparison is not one opcode: <c>!(a &gt; b)</c> is <c>ble</c> for signed
        /// integers but <c>ble.un</c> for floats (NaN must fail the test), and picking one
        /// spelling silently mis-handles the other type. Computing the POSITIVE relation with
        /// <c>clt</c>/<c>cgt</c> — signed for integers, ordered for floats — and then branching
        /// on the boolean is correct for both without inspecting the operand type. The one case
        /// it does not cover is an unsigned 32/64-bit subject, which needs the <c>.un</c>
        /// compare forms; that is selected explicitly.</para>
        /// </summary>
        private void EmitCaseRelationalTest(IRValue subject, IRValue value, string op, string noMatch)
        {
            // '=' and '<>' are equality, not ordering — route them through the equality path so a
            // string `Case Is = "x"` still gets String::Equals rather than a reference compare.
            if (op == "=")
            {
                EmitCaseEqualityTest(subject, value, noMatch);
                return;
            }

            if (op == "<>")
            {
                EmitCaseEqualityTest(subject, value, noMatch, branchWhenEqual: true);
                return;
            }

            // An Object operand is compared by VB's runtime, whatever the other operand is. A
            // String is included: the refusal below is about IL's ordering opcodes, which this
            // path does not use.
            if (IsLateBoundComparison(subject, value))
            {
                var kind = op switch
                {
                    ">" => CompareKind.Gt,
                    "<" => CompareKind.Lt,
                    ">=" => CompareKind.Ge,
                    "<=" => CompareKind.Le,
                    _ => throw new ForeignFeatureException(
                        $"MSIL: unknown Select Case comparison operator '{op}'. The parser emits "
                        + "=, <>, >, <, >= and <=; anything else would fall through untested and "
                        + "silently match, so it is refused here instead."),
                };
                EmitLateBoundCaseTest(subject, value, kind, noMatch, branchWhenTrue: false);
                return;
            }

            // A Decimal operand (task #129): its operator method, never clt/cgt on the value.
            if (IsDecimalCaseTest(subject, value))
            {
                var decimalKind = op switch
                {
                    ">" => CompareKind.Gt,
                    "<" => CompareKind.Lt,
                    ">=" => CompareKind.Ge,
                    "<=" => CompareKind.Le,
                    _ => throw new ForeignFeatureException(
                        $"MSIL: unknown Select Case comparison operator '{op}'. The parser emits "
                        + "=, <>, >, <, >= and <=; anything else would fall through untested and "
                        + "silently match, so it is refused here instead."),
                };
                EmitDecimalCaseTest(subject, value, decimalKind, noMatch, branchWhenTrue: false);
                return;
            }

            if (IsStringOperand(subject) || IsStringOperand(value))
            {
                throw new ForeignFeatureException(
                    $"MSIL: 'Case Is {op}' on a String has no IL lowering. IL's ordering opcodes "
                    + "(clt/cgt) are defined for numeric and native-int operands only — applied "
                    + "to two object references they produce an unverifiable method that throws "
                    + "InvalidProgramException at run time, so this is refused here instead. "
                    + "String equality (Case \"x\", Case Is = \"x\", Case Is <> \"x\") is "
                    + "supported and routes through String::Equals.");
            }

            var unsigned = IsUnsignedOperand(subject);

            EmitLoadValue(subject);
            EmitLoadValue(value);

            switch (op)
            {
                case ">":
                    WriteLine(unsigned ? "    cgt.un" : "    cgt");
                    WriteLine($"    brfalse {noMatch}");
                    break;
                case "<":
                    WriteLine(unsigned ? "    clt.un" : "    clt");
                    WriteLine($"    brfalse {noMatch}");
                    break;
                case ">=":
                    WriteLine(unsigned ? "    clt.un" : "    clt");
                    WriteLine($"    brtrue {noMatch}");
                    break;
                case "<=":
                    WriteLine(unsigned ? "    cgt.un" : "    cgt");
                    WriteLine($"    brtrue {noMatch}");
                    break;
                default:
                    throw new ForeignFeatureException(
                        $"MSIL: unknown Select Case comparison operator '{op}'. The parser emits "
                        + "=, <>, >, <, >= and <=; anything else would fall through untested and "
                        + "silently match, so it is refused here instead.");
            }

            _currentStack -= 2;
        }

        /// <summary>
        /// <c>Case Nothing</c> and <c>Case Is Nothing</c>. <c>brtrue</c> is right for both shapes VB
        /// gives this: a null reference and a zero integer both fall through to the match, anything
        /// else branches away. Floating-point subjects are refused — <c>brtrue</c> is not defined for
        /// an F operand and produces an unverifiable method. An Object subject under
        /// <c>Case Nothing</c> is the exception: it gets the late-bound comparison (below).
        /// </summary>
        private void EmitNothingTest(IRValue subject, IRNothingPatternCase pattern, string noMatch)
        {
            // An Object subject: `Case Nothing` is VB's `subject = Nothing`, late-bound, so an
            // Object holding 0, "" or False matches as well as one holding Nothing. `brtrue` below
            // tests the REFERENCE. It matched a boxed 0 only while the slot held a raw int32, and
            // once the slot holds a box it answers Case Else.
            //
            // ⛔ Not `Case Is Nothing`. That is the reference-IDENTITY test (ADR-0011 D2 (2)), the
            // same question as `subject Is Nothing`, and `brtrue` on the reference is exactly that:
            // an Object holding 0 is not Nothing. The two spellings reach here as the same node
            // and differ only by WrittenWithIs.
            if (!pattern.WrittenWithIs && IsLateBoundComparison(subject, null))
            {
                EmitLateBoundCaseTest(subject, new IRConstant(null, subject.Type), CompareKind.Eq,
                    noMatch, branchWhenTrue: false);
                return;
            }

            // A String subject (#206): `Case Nothing` is VB's `subject = Nothing`, the String
            // equality, which "" meets too. `brtrue` below tests the reference, so "" answered
            // Case Else. `Case Is Nothing` stays that reference test (ADR-0011).
            var nothing = new IRConstant(null, null);
            if (!pattern.WrittenWithIs && IRCompare.IsStringEquality(subject, nothing))
            {
                EmitCaseEqualityTest(subject, nothing, noMatch);
                return;
            }

            // A Decimal subject (task #129): `Case Nothing` is VB's `subject = Nothing`, and Nothing
            // converts to Decimal's default, 0 — so it is the Decimal comparison with 0 (vbc prints
            // "nothing" for a subject of 0). `brtrue` below would test a 16-byte value as if it were
            // a reference. `Case Is Nothing` is reference identity, which a Decimal has none of: it
            // falls through to the refusal below.
            if (!pattern.WrittenWithIs && NumericKind(subject?.Type) == DecimalKind)
            {
                EmitDecimalCaseTest(subject, new IRConstant(0m, subject.Type), CompareKind.Eq, noMatch, branchWhenTrue: false);
                return;
            }

            var spec = subject?.Type != null ? IlTypeSpec(subject.Type) : "object";
            if (spec == "float32" || spec == "float64" || spec == DecimalSpec)
            {
                throw new ForeignFeatureException(
                    "MSIL: 'Case Nothing' on a floating-point value, or 'Case Is Nothing' on a Decimal, "
                    + "has no IL lowering — brtrue is undefined for an F operand or a Decimal value and "
                    + "yields an unverifiable method, so it is refused here rather than emitted. Compare "
                    + "against 0 explicitly (Case 0 / Case Is = 0).");
            }

            EmitLoadValue(subject);
            WriteLine($"    brtrue {noMatch}");
            _currentStack--;
        }

        /// <summary>
        /// True when one link of a Select Case chain compares a DECIMAL (task #129). The
        /// <c>beq</c>/<c>bne.un</c>/<c>clt</c>/<c>cgt</c> forms in the callers compare what is on the
        /// stack, and two Decimal values on the stack are not something those opcodes define.
        /// </summary>
        private static bool IsDecimalCaseTest(IRValue subject, IRValue value) =>
            NumericKind(subject?.Type) == DecimalKind || NumericKind(value?.Type) == DecimalKind;

        /// <summary>
        /// One link of a Select Case chain over a Decimal: <c>subject kind value</c> through
        /// <see cref="EmitComparison"/> — the comparison an <c>If</c> gets, so the operator method
        /// and the operand widening are the same ones — then a branch to <paramref name="branchTo"/>
        /// when the result is <paramref name="branchWhenTrue"/>.
        ///
        /// <para>⚠ A Case value arrives as a constant with NO type (the analyzer never visits
        /// <c>Case</c> patterns — see <see cref="EmitCoerceToSlot(IRValue, string)"/>), holding the
        /// CLR value the literal was lexed as: a Double for <c>Case 1.5</c>, an Int32 for
        /// <c>Case Is &gt; 2</c>. With a Decimal subject that constant is CONVERTED TO DECIMAL here,
        /// at compile time — which is what vbc does (measured: it emits <c>1.5m</c> and
        /// <c>Decimal.Compare</c> for <c>Case 1.5</c>). Untyped, it would have no numeric kind and
        /// reach the operator method as a raw float64.</para>
        /// </summary>
        private void EmitDecimalCaseTest(IRValue subject, IRValue value, CompareKind kind, string branchTo, bool branchWhenTrue)
        {
            if (NumericKind(subject?.Type) == DecimalKind
                && value is IRConstant { Type: null, Value: int or long or double or float or decimal } untyped)
            {
                value = new IRConstant(Convert.ToDecimal(untyped.Value, System.Globalization.CultureInfo.InvariantCulture), subject.Type);
            }

            EmitComparison(subject, value, kind, EmitLoadValue);
            _currentStack--;
            WriteLine($"    {(branchWhenTrue ? "brtrue" : "brfalse")} {branchTo}");
            _currentStack--;
        }

        /// <summary>
        /// One link of a Select Case chain with an Object operand: <c>subject kind value</c> through
        /// <see cref="EmitComparison"/>, the same late-bound comparison an <c>If</c> gets (see
        /// <see cref="IsLateBoundComparison"/>). Then it branches to <paramref name="branchTo"/>
        /// when the result is <paramref name="branchWhenTrue"/>. <c>Case x</c>, <c>Case Is op x</c>,
        /// each bound of <c>Case a To b</c> and <c>Case Nothing</c> all come here once an operand is
        /// Object. The <c>beq</c>/<c>clt</c>/<c>brtrue</c> forms in the callers compare what is on
        /// the stack, which for an Object is the reference.
        /// </summary>
        private void EmitLateBoundCaseTest(IRValue subject, IRValue value, CompareKind kind, string branchTo, bool branchWhenTrue)
        {
            EmitComparison(subject, value, kind, EmitLoadValue);
            _currentStack--;
            WriteLine($"    {(branchWhenTrue ? "brtrue" : "brfalse")} {branchTo}");
            _currentStack--;
        }

        /// <summary>True when the value is typed as an IL <c>string</c>.</summary>
        private bool IsStringOperand(IRValue value) =>
            value?.Type != null && IlTypeSpec(value.Type) == "string";

        /// <summary>
        /// Turns a VALUE-typed operand of <c>&amp;</c>, already on the stack, into the
        /// <c>string</c> that <c>String::Concat(string, string)</c> takes — the value type's own
        /// <c>ToString()</c>, which is what C#'s <c>"n=" + 5</c> calls. A string, an object and a
        /// class reference are left as they are.
        ///
        /// <para>⛔ Without it the raw value reached Concat where a string REFERENCE belongs:
        /// InvalidProgramException for every <c>"n=" &amp; 5</c>, <c>i &amp; "!"</c>,
        /// <c>"x=" &amp; d</c> and <c>acc &amp; k</c> (task #183, measured on Integer, Long, Short,
        /// Byte, Double, Single, Boolean, UInteger, ULong, SByte and UShort, at the CLI, the
        /// CLI with <c>--optimize</c> and a Release <c>.blproj</c>). Task #171 had closed the same
        /// hole for Char alone.</para>
        ///
        /// <para>Char keeps #171's <c>Char::ToString(char)</c> — the same text, no box. Everything
        /// else boxes to its OWN type (<see cref="ValueTypeBoxToken"/>) and calls
        /// <c>Object::ToString()</c> virtually, so Boolean prints <c>True</c>, Double <c>2.5</c> and
        /// an enum its member name, exactly as C# prints them on the same machine. Net stack
        /// effect zero: <c>box</c> and the <c>callvirt</c> each pop one and push one.</para>
        /// </summary>
        private void EmitConcatOperandAsString(IRValue operand)
        {
            if (operand?.Type == null) return;

            // ⛔ An OBJECT operand (task #177) now holds a BOX, and handing a boxed Int32 to
            // Concat(string, string) as if it were a string reads the box as string storage —
            // garbage or a crash. C# writes `"a" + o`, i.e. Concat(object, object), which is
            // `o?.ToString() ?? ""`; Convert.ToString(object) is the same text, Nothing included,
            // and is the conversion CStr(o) takes here too.
            if (EmitConvertFromObject(operand, "ToString", "string")) return;

            // ⛔ A class, interface, delegate or array REFERENCE (task #191) reached
            // Concat(string, string) raw, as if it were a string: `"k=" & obj` printed `k=` and
            // whatever the object header read as string storage. It is an object already, so it
            // takes the Object operand's own conversion: Convert.ToString(object) is
            // `o?.ToString() ?? ""`, which is C#'s `"k=" + obj` — the class's own
            // `Overrides ToString`, else its type name, and Nothing as "".
            if (IsNonStringReference(operand.Type))
            {
                WriteLine("    call string [mscorlib]System.Convert::ToString(object)");
                return;
            }

            if (IlTypeSpec(operand.Type) == "char")
            {
                WriteLine("    call string [mscorlib]System.Char::ToString(char)");
                return;
            }

            var boxToken = ValueTypeBoxToken(operand.Type);
            if (boxToken == null) return;

            WriteLine($"    box {boxToken}");
            WriteLine("    callvirt instance string [mscorlib]System.Object::ToString()");
        }

        /// <summary>
        /// The token a VALUE of <paramref name="type"/> boxes to — its OWN type — or null when the
        /// value is a reference already (a string, an object, a class, an array), which is left
        /// alone. Shared by <c>&amp;</c> (<see cref="EmitConcatOperandAsString"/>) and the
        /// Console.Write/WriteLine fallback (<see cref="TryEmitConsoleValueWrite"/>), so the two
        /// cannot disagree about what is a value.
        ///
        /// <para>⛔ Never <c>box object</c> for a value: <c>object</c> is a reference type, so that
        /// box is a no-op and leaves the raw value where a reference belongs —
        /// InvalidProgramException, measured on <c>Console.WriteLine(sh)</c> for a Short.</para>
        ///
        /// <para>The IL primitives come from <see cref="PrimitiveTokens"/>; an enum or a Structure
        /// by its kind, through <see cref="IlTypeToken(TypeInfo)"/>. Decimal reaches here as a value
        /// since task #129 and boxes to <see cref="DecimalToken"/> through the same table (its spec
        /// is a row of <see cref="BoxableSpecs"/> and <see cref="PrimitiveTokens"/>), and so does
        /// DateTime since #192.</para>
        ///
        /// <para>The primitive test reads <c>MapType</c>, which names every primitive exactly as
        /// <see cref="IlTypeSpec(TypeInfo)"/> does but never throws — IlTypeSpec refuses a delegate
        /// type whose arguments were lost, and <c>Console.WriteLine(f)</c> did not ask it
        /// before.</para>
        /// </summary>
        private string ValueTypeBoxToken(TypeInfo type)
        {
            if (type == null) return null;

            var spec = MapType(type);
            if (BoxableSpecs.Contains(spec) && PrimitiveTokens.TryGetValue(spec, out var token)) return token;

            if (type.Kind == TypeKind.Enum || type.Kind == TypeKind.Structure
                || (type.Kind != TypeKind.Array && IsUserValueType(type.Name))) return IlTypeToken(type);

            // .NET value types (DateTime, Decimal, TimeSpan, Guid, ...) arrive as TypeKind.Class
            // from the semantic analyzer, but they are structs in the CLR and must be boxed to their
            // OWN type for Console.WriteLine / concat / store-into-Object.
            if (spec.StartsWith("valuetype ", StringComparison.Ordinal))
                return spec.Substring("valuetype ".Length);

            return null;
        }

        // ================================================================================
        // ⭐ VALUE → SLOT (task #177). THE ONE PLACE a value already on the stack is fitted to the
        // storage it is about to land in.
        // ================================================================================

        /// <summary>
        /// ⭐ <b>The one coercion (task #177).</b> The value on top of the stack, whose IR type is
        /// <paramref name="valueType"/>, is about to be stored into — or passed as, or returned as —
        /// a slot whose IL spec is <paramref name="slotSpec"/>. When the value is a VALUE type and
        /// the slot is <c>object</c>, this emits <c>box</c> to the value's OWN type
        /// (<see cref="ValueTypeBoxToken"/>, the one answer to "what does this box to"). Anything
        /// else is left exactly as it was. Returns true when it boxed, so a caller whose opcode
        /// depends on what is on the stack (<c>stind.ref</c> rather than <c>stind.i4</c>) can say so.
        ///
        /// <para>⛔ <b>What was wrong.</b> IL does NOT box on a store. <c>IRBuilder</c> leaves a value
        /// flowing into an <c>Object</c> slot with its OWN type — there is no conversion to lower,
        /// C# boxes implicitly — and this backend emitted it raw: <c>ldloc d; stloc o</c> for
        /// <c>Dim o As Object = d</c> put a float64's bits where a reference belongs. ilasm accepts
        /// that and the CLR follows it into a NullReferenceException at the first use, or rejects
        /// the method outright (InvalidProgramException) where the verifier-lite in the JIT sees an
        /// int32 meet an O. Measured on every probe of task #177 at the CLI, the CLI with
        /// <c>--optimize</c> and a Release <c>.blproj</c>: a Dim initializer, an assignment to a
        /// local, a field, a class property, an array element and a <c>List(Of Object)</c>, an
        /// argument to an Object parameter, and a <c>Return</c> from <c>As Object</c> — every one
        /// failed, and C# and JavaScript printed the value.</para>
        ///
        /// <para>⛔ <b>ONE decision, every site.</b> A named store (<see cref="EmitStoreLocal"/>), an
        /// indirect store, <c>stelem</c>, <c>stfld</c>/<c>stsfld</c>, a property or indexer setter, a
        /// call argument, a constructor argument, a <c>Return</c> and a field initializer all ask
        /// here, and so do the five places that bridged a declaration's value type into an IR slot
        /// the front end had typed Object before this (a .NET static result, an intrinsic's result,
        /// a delegate's result, an interface method's result, and #175's interface property read
        /// and write). They used to carry two rules of their own — <c>NeedsBoxingInto</c> over IL
        /// specs, and an <c>IsIlValueType</c> test inline in the interface-method arm — both gone:
        /// a site that boxes by a rule of its own is how five sites drift into five answers.</para>
        ///
        /// <para>⚠ <b>Only an <c>object</c> slot receives a box.</b> That is every slot the front
        /// end lets a value flow into unconverted: it refuses a value into a String or a class
        /// ("Cannot assign value of type…") and converts a numeric into a numeric itself. The
        /// earlier rule boxed into ANY non-primitive slot, a String or a class included, which put a
        /// boxed Int32 where a String reference belongs — no program reaches that shape, so the
        /// narrower rule changes no emitted IL (measured by byte-compare over every corpus program),
        /// and it cannot box a Structure into a slot of its own type, which the wider rule would
        /// have done the day a Structure became a real value type here (#192).</para>
        ///
        /// <para>⭐ <b>And an integer into a Decimal slot WIDENS (task #129)</b> — the same gap one
        /// step over. <c>IRBuilder</c>'s numeric coercion (<c>CoerceToDeclaredType</c>) covers
        /// Integer, Long, Single and Double only, so <c>Dim d As Decimal = i</c>, <c>Show(i)</c> into
        /// a Decimal parameter, <c>Return i</c> from <c>As Decimal</c> and an Integer Optional
        /// default all reach this backend raw — C# widens them implicitly. Measured before: an
        /// int32 stored into a 16-byte slot, InvalidProgramException. See
        /// <see cref="EmitWidenIntoDecimalSlot"/>. Returns true then too: the stack now holds the
        /// SLOT's type, which is what an indirect store's opcode must follow.</para>
        /// </summary>
        private bool EmitCoerceToSlot(TypeInfo valueType, string slotSpec) =>
            EmitWidenIntoDecimalSlot(valueType?.Name != null ? MapType(valueType) : null, slotSpec)
            || EmitBoxIntoSlot(ValueTypeBoxToken(valueType), slotSpec);

        /// <summary>
        /// <see cref="EmitCoerceToSlot(TypeInfo, string)"/> for an operand whose IR node is in
        /// hand. It makes the same decision, except for a CONSTANT that has no value type of its
        /// own (untyped, or typed Object). Such a constant is judged by the CLR value
        /// <see cref="EmitLoadConstant"/> actually pushes: <c>ldc.i4</c> for an int, <c>ldc.r8</c>
        /// for a double.
        ///
        /// <para>⛔ Measured: every <c>Select Case</c> value reaches the IR as a constant with
        /// NO type. The analyzer's <c>Visit(CaseClauseNode)</c> walks <c>Values</c>, and the parser
        /// puts every case value in <c>Patterns</c>, so no literal there is ever typed. Judged by
        /// type alone, <c>Case 1</c> under an Object subject passed a raw int32 where the late-bound
        /// comparison takes an object.</para>
        /// </summary>
        private bool EmitCoerceToSlot(IRValue value, string slotSpec) =>
            (value?.Type == null || IsObjectOperand(value.Type)) && value is IRConstant { Value: { } clr }
                ? EmitCoerceSpecToSlot(ClrConstantSpec(clr), slotSpec)
                : EmitCoerceToSlot(value?.Type, slotSpec);

        /// <summary>
        /// The IL spec <see cref="EmitLoadConstant"/> pushes for a constant's CLR value, or null
        /// for one it pushes as a reference (a string) or cannot push.
        /// </summary>
        private static string ClrConstantSpec(object value) => value switch
        {
            int => "int32",
            long => "int64",
            float => "float32",
            double => "float64",
            bool => "bool",
            char => "char",
            decimal => DecimalSpec,
            _ => null,
        };

        /// <summary>
        /// <see cref="EmitCoerceToSlot"/> for a value known only by the IL spec that was pushed —
        /// the return spec of a declaration, where the IR's type for the node says something else.
        /// Same decision, same token table: an IL primitive boxes to its BCL type, and a spec that
        /// is not a value (<c>string</c>, <c>object</c>, a class) never boxes.
        /// </summary>
        private bool EmitCoerceSpecToSlot(string valueSpec, string slotSpec) =>
            EmitWidenIntoDecimalSlot(valueSpec, slotSpec)
            || EmitBoxIntoSlot(
                valueSpec != null && BoxableSpecs.Contains(valueSpec) && PrimitiveTokens.TryGetValue(valueSpec, out var token)
                    ? token : null,
                slotSpec);

        /// <summary>The IL specs of the integers, every one of which widens to Decimal exactly.</summary>
        private static readonly HashSet<string> IntegralSpecs = new(StringComparer.Ordinal)
        {
            "int8", "uint8", "int16", "uint16", "int32", "uint32", "int64", "uint64",
        };

        /// <summary>
        /// The Decimal half of the one coercion (task #129): a value of IL spec
        /// <paramref name="valueSpec"/> about to land in a <see cref="DecimalSpec"/> slot. An
        /// INTEGER widens through the one Decimal conversion table (<c>op_Implicit</c>), as VB and C#
        /// both widen it implicitly, and this returns true. Anything already a Decimal, anything
        /// that is not a number, and any slot that is not Decimal is left alone (false).
        ///
        /// <para>⛔ A FLOATING value into a Decimal slot is REFUSED, not converted. VB does not widen
        /// Double to Decimal (it is a narrowing, and the analyzer refuses it — spec 6.1), so no
        /// correct program puts one there; the shape that does is <c>d /= i</c>, which IRBuilder types
        /// Double (the C# backend's output fails csc with CS0019 for the same reason). Converting
        /// would print a value computed in Double where VB computes in Decimal — right by luck for
        /// 3 / 4, wrong for 1 / 3 — and storing it raw was an AccessViolationException.</para>
        /// </summary>
        private bool EmitWidenIntoDecimalSlot(string valueSpec, string slotSpec)
        {
            if (slotSpec != DecimalSpec || valueSpec == null || valueSpec == DecimalSpec) return false;

            if (valueSpec is "float32" or "float64")
            {
                throw new ForeignFeatureException(
                    $"MSIL: a {valueSpec} value reaches a Decimal slot. VB does not widen a floating "
                    + "value to Decimal and the analyzer refuses the assignment, so this comes from an "
                    + "expression the IR typed floating — `d /= i` is one (the C# backend's output for "
                    + "it fails csc with CS0019). Converting through Double would lose the precision "
                    + "Decimal division keeps, and storing the float64 raw corrupts the 16-byte slot, "
                    + "so it is refused here instead. Write `d = d / i`.");
            }

            if (!IntegralSpecs.Contains(valueSpec)) return false;

            EmitDecimalConversion(valueSpec, DecimalSpec);
            return true;
        }

        /// <summary>
        /// The decision itself, shared by both entry points above. <paramref name="boxToken"/> is
        /// null for a reference value, which is left alone.
        ///
        /// <para>⛔ Never <c>box object</c>: see <see cref="ValueTypeBoxToken"/>. The token is the
        /// VALUE's own type, which is what a later <c>unbox.any</c>, <c>Convert.ToXxx(object)</c>,
        /// <c>Object::ToString()</c> and <c>Console.WriteLine(object)</c> all dispatch on — a
        /// Double boxed as Double prints 12, not a bit pattern.</para>
        /// </summary>
        private bool EmitBoxIntoSlot(string boxToken, string slotSpec)
        {
            if (boxToken == null || !ReceivesBox(slotSpec)) return false;

            WriteLine($"    box {boxToken}");
            return true;
        }

        /// <summary>
        /// True for a REFERENCE this backend knows is one (task #191): an array, or a class,
        /// interface or delegate the program itself declares — a value whose text is its own
        /// <c>ToString()</c> and which Console takes as <c>object</c>. An <c>Object</c> is not
        /// claimed: it has its own conversion (<see cref="EmitConvertFromObject"/>). Shared by
        /// <c>&amp;</c> (<see cref="EmitConcatOperandAsString"/>) and <c>Console.Write</c>
        /// (<see cref="ConsoleReferenceOverload"/>), so the two cannot disagree about what is a
        /// reference.
        ///
        /// <para>⛔ Never <c>TypeKind.Class</c> alone: a .NET type the program names is
        /// <c>Class</c> whatever it really is, so Decimal and DateTime — VALUE types — read as
        /// references and reached <c>Convert.ToString(object)</c> unboxed (measured: the byte
        /// compare's Decimal <c>&amp;</c>). A Structure is in <see cref="IRModule.Classes"/> too,
        /// marked <see cref="IRClass.IsStruct"/>; it boxes (<see cref="ValueTypeBoxToken"/>).</para>
        /// </summary>
        private bool IsNonStringReference(TypeInfo type)
        {
            if (type?.Name == null) return false;
            if (type.Kind == TypeKind.Array) return true;
            if (_module == null) return false;
            return (_module.Classes.TryGetValue(type.Name, out var cls) && !cls.IsStruct)
                   || _module.Interfaces.ContainsKey(type.Name)
                   || _module.Delegates.ContainsKey(type.Name);
        }

        /// <summary>
        /// The <c>Console.Write</c> overload a REFERENCE argument binds (task #191): a Char array
        /// has one of its own, <c>(char[])</c>, which prints its characters as VB and C# do;
        /// every other class, interface, delegate or array binds <c>(object)</c>; anything else
        /// keeps the spelling it always had.
        ///
        /// <para>⛔ The raw spelling named <c>Write(Foo)</c> — and <c>Write(Char[])</c>,
        /// <c>Write(Integer[])</c> — none of which ilasm can even read: every
        /// <c>Console.Write</c> of a user class failed to assemble. ⚠ A one-dimensional Char
        /// array must NOT go to <c>(object)</c>: that would turn ilasm's refusal into a silent
        /// <c>System.Char[]</c>. (It is read off the element type, not the array's spec, which
        /// spells a Char array <c>class 'Char'[]</c> today — a declaration gap of its own that
        /// keeps any Char array local from assembling at all.)</para>
        /// </summary>
        private string ConsoleReferenceOverload(TypeInfo type)
        {
            if (!IsNonStringReference(type)) return MapType(type);
            var isCharVector = type.Kind == TypeKind.Array && type.ArrayRank <= 1
                               && type.ElementType != null && MapType(type.ElementType) == "char";
            return isCharVector ? "char[]" : "object";
        }

        /// <summary>True for a slot that holds a value only BOXED: an <c>object</c>.</summary>
        private static bool ReceivesBox(string slotSpec) => slotSpec == "object";

        /// <summary>
        /// True when a value of <paramref name="type"/> is an <c>Object</c> REFERENCE — what a box
        /// arrives as, and so what a conversion to a value type must look inside rather than
        /// reinterpret. Null is not Object: an untyped value is not claimed.
        /// </summary>
        private bool IsObjectOperand(TypeInfo type) => type != null && MapType(type) == "object";

        /// <summary>
        /// ⭐ <b>OBJECT → VALUE (task #177), the other direction of the one coercion.</b> When
        /// <paramref name="argument"/> — already on the stack — is an <c>Object</c>, converts the
        /// OBJECT with <c>System.Convert.<paramref name="convertMethod"/>(object)</c>, leaving a
        /// <paramref name="resultSpec"/>, and returns true; otherwise emits nothing and returns
        /// false, and the caller's own lowering for a value argument runs as it always did.
        ///
        /// <para>⛔ <b>What was wrong.</b> Every conversion intrinsic lowered as if its argument
        /// were already a number: <c>CDbl(d)</c> with <c>d As Object = 1.5</c> was <c>ldloc d;
        /// conv.r8</c>, which converts the REFERENCE — the box's address read as an integer —
        /// and printed <b>9.218868437227405E+18</b> for <c>CDbl(d) * 2</c>. A silent wrong answer.
        /// <c>CInt(o)</c> answered right only by accident: the store before it had not boxed, so
        /// the slot held the raw int32 and <c>conv.i4</c> read it back. Boxing the store turned
        /// that accident into the same wrong answer, which is why the two directions ship
        /// together.</para>
        ///
        /// <para>⚠ The call is VB's own <c>Conversions.ToXxx(object)</c> (#212,
        /// <see cref="VbObjectConversions"/>), which the C# backend also calls
        /// (<c>CSharpBackend.VbConversionText</c>, and <c>CType(o, T)</c> to the same six types
        /// lowers to the same intrinsics), so MSIL answers what C# and vbc answer: a boxed Double
        /// through CInt ROUNDS half-to-even, a boxed True is -1, a boxed String PARSES by VB's
        /// parser — and a value that cannot convert THROWS InvalidCastException, never reads bits.
        /// To String it is still <c>Convert.ToString(object)</c>, so <c>CStr(Nothing)</c> is "".
        /// <c>CType(o, Short)</c> and <c>DirectCast</c> are not conversions but unboxings — see
        /// <see cref="EmitCastConversion"/>.</para>
        /// </summary>
        private bool EmitConvertFromObject(IRValue argument, string convertMethod, string resultSpec)
        {
            if (!IsObjectOperand(argument?.Type)) return false;

            // ⛔ #212: to a NUMBER or a BOOLEAN it is VB's runtime, not System.Convert — what vbc
            // calls for CInt(o). Convert answered with .NET's rules: a boxed True through CInt was
            // 1 (VB: -1), CBool of a boxed "0" threw FormatException (VB: False), and a boxed " 3.5 "
            // through CInt threw (VB parses it: 4). The C# backend calls the same methods
            // (CSharpBackend.VbConversionText). ToString stays on Convert — see VbObjectConversions.
            if (VbObjectConversions.TryGetValue(convertMethod, out var vbMethod))
            {
                _usesVbRuntime = true;
                WriteLine($"    call {resultSpec} {VbConversionsToken}::{vbMethod}(object)");
                return true;
            }

            WriteLine($"    call {resultSpec} [mscorlib]System.Convert::{convertMethod}(object)");
            return true;
        }

        /// <summary>The type token of VB's conversion helpers, in the VB runtime assembly.</summary>
        private const string VbConversionsToken =
            "[Microsoft.VisualBasic.Core]Microsoft.VisualBasic.CompilerServices.Conversions";

        /// <summary>
        /// #212: each <c>System.Convert</c> method <see cref="EmitConvertFromObject"/> is asked for,
        /// as the <c>Conversions</c> method VB itself calls for the same intrinsic over an Object.
        /// <para>⚠ <c>ToString</c> is deliberately absent and stays <c>Convert.ToString(object)</c>:
        /// VB's CStr of Nothing is Nothing where Convert gives "", and CStr is also how
        /// <c>&amp;</c> converts an Object operand, so adopting it reaches far past the
        /// conversions; the C# backend keeps Convert.ToString for CStr too.</para>
        /// </summary>
        private static readonly Dictionary<string, string> VbObjectConversions = new(StringComparer.Ordinal)
        {
            ["ToInt32"] = "ToInteger",
            ["ToInt64"] = "ToLong",
            ["ToDouble"] = "ToDouble",
            ["ToSingle"] = "ToSingle",
            ["ToBoolean"] = "ToBoolean",
            ["ToByte"] = "ToByte",
            ["ToInt16"] = "ToShort",
            ["ToSByte"] = "ToSByte",
            ["ToUInt16"] = "ToUShort",
            ["ToUInt32"] = "ToUInteger",
            ["ToUInt64"] = "ToULong",
        };

        /// <summary>
        /// <see cref="EmitConvertFromObject"/>'s sibling for a DECIMAL argument (task #129), already
        /// on the stack: converts it to <paramref name="resultSpec"/> through the one Decimal table
        /// (<see cref="EmitDecimalConversion"/>) and returns true; otherwise emits nothing and
        /// returns false.
        ///
        /// <para>⛔ Without it <c>CInt(d)</c> fell to the integral arm's <c>conv.i4</c>, which
        /// reinterprets the 16-byte value. Through the table it is <c>Convert.ToInt32(Decimal)</c>
        /// — what vbc emits and what the C# backend's <c>Convert.ToInt32(d)</c> calls: 2.5 → 2,
        /// 3.5 → 4, -2.5 → -2.</para>
        /// </summary>
        private bool EmitConvertFromDecimal(IRValue argument, string resultSpec)
        {
            if (MapType(argument?.Type) != DecimalSpec) return false;

            EmitDecimalConversion(DecimalSpec, resultSpec);
            return true;
        }

        /// <summary>
        /// The IL spec of LOCAL slot <paramref name="index"/> as <c>.locals init</c> declared it,
        /// or null for a slot this method never declared. Filled by
        /// <see cref="GenerateLocalsDeclaration"/>, the one place that writes the declaration, so a
        /// store is coerced to exactly the type its <c>stloc</c> lands in — a declared local, a
        /// temporary, or a synthetic slot (a catch variable, a For Each variable rebound by name,
        /// a field-store scratch slot) alike.
        /// </summary>
        private string LocalSlotSpec(int index) =>
            _localSlotSpecs.TryGetValue(index, out var spec) ? spec : null;

        /// <summary>
        /// The declared IL spec of every local slot of the method being emitted, by index. See
        /// <see cref="LocalSlotSpec"/>.
        /// </summary>
        private readonly Dictionary<int, string> _localSlotSpecs = new();

        /// <summary>
        /// The per-position slot specs of a collection member's parameters, CLOSED over the
        /// receiver's own type arguments: <c>!0</c> of a <c>List(Of Object)</c> is <c>object</c>,
        /// which is what decides whether <c>l.Add(7)</c> boxes. The signature itself keeps the
        /// generic definition's spelling (<see cref="CollectionMembers"/>); this is only what each
        /// argument is fitted to.
        /// </summary>
        private List<string> ClosedCollectionParams(TypeInfo receiver, CollectionMember signature) =>
            string.IsNullOrEmpty(signature?.Params)
                ? new List<string>()
                : signature.Params.Split(',').Select(raw => CloseGenericSpec(receiver, raw.Trim())).ToList();

        /// <summary>
        /// The same closing for a delegate's <c>Invoke</c> (<see cref="TryInvokeShape"/>): a BCL
        /// <c>Func</c>/<c>Action</c> spells its parameters <c>!0</c>, <c>!1</c>…, a user
        /// <c>Delegate</c> spells its declared types, which pass through unchanged.
        /// </summary>
        private List<string> ClosedInvokeParams(TypeInfo delegateType, List<string> parameterSpecs) =>
            parameterSpecs?.Select(spec => CloseGenericSpec(delegateType, spec)).ToList();

        /// <summary>
        /// A generic-definition position <c>!n</c> as the spec of <paramref name="instantiation"/>'s
        /// n-th type argument; any other spec unchanged.
        /// </summary>
        private string CloseGenericSpec(TypeInfo instantiation, string spec)
        {
            if (spec != null
                && spec.StartsWith("!", StringComparison.Ordinal)
                && int.TryParse(spec.Substring(1), out var position)
                && instantiation?.GenericArguments != null
                && position >= 0 && position < instantiation.GenericArguments.Count)
            {
                return IlTypeSpec(instantiation.GenericArguments[position]);
            }
            return spec;
        }

        /// <summary>
        /// Loads each argument by VALUE and fits it to the slot at its position
        /// (<see cref="EmitCoerceToSlot"/>). A position with no slot spec — a call spelled from its
        /// arguments rather than a declaration — is loaded as it is, because then the signature
        /// names the argument's own type and there is nothing to fit.
        /// </summary>
        private void EmitArgumentsIntoSlots(IReadOnlyList<IRValue> arguments, IReadOnlyList<string> slotSpecs)
        {
            for (var i = 0; i < arguments.Count; i++)
            {
                EmitLoadValue(arguments[i]);
                if (slotSpecs != null && i < slotSpecs.Count) EmitCoerceToSlot(arguments[i]?.Type, slotSpecs[i]);
            }
        }

        /// <summary>
        /// The <c>Console.Write</c>/<c>WriteLine</c> overload a value of IL type
        /// <paramref name="spec"/> is passed to, or null when there is none and the value must be
        /// boxed to its own type for the <c>(object)</c> overload instead.
        ///
        /// <para>⛔ Short, SByte, Byte and UShort have NO overload — <c>Write(int16)</c> assembled
        /// and died with MissingMethodException (task #183). They go to <c>(int32)</c> with no
        /// conversion instruction: a load of a small integer already sign- or zero-extends it to
        /// int32 on the evaluation stack (ECMA-335 III.1.1.1), so the value arrives right.</para>
        ///
        /// <para>⛔ Single is <c>(float32)</c>, never <c>(float64)</c>: widening first printed
        /// <c>0.1F</c> as <c>0.10000000149011612</c> where C# prints <c>0.1</c>.</para>
        /// </summary>
        private static string ConsoleWriteOverload(string spec) => spec switch
        {
            "string" or "bool" or "char" or "int32" or "uint32" or "int64" or "uint64"
                or "float32" or "float64" or DecimalSpec => spec,
            "int8" or "int16" or "uint8" or "uint16" => "int32",
            _ => null,
        };

        /// <summary>
        /// <c>Console.<paramref name="method"/>(arg)</c> for a string or a VALUE argument already
        /// on the stack: its own overload when one exists (<see cref="ConsoleWriteOverload"/>),
        /// otherwise boxed to its OWN type (<see cref="ValueTypeBoxToken"/>) for the
        /// <c>(object)</c> overload — an enum, a Structure. Returns false, having emitted nothing,
        /// for a reference argument, which each caller handles as it always has. Pops nothing
        /// from <c>_currentStack</c>: the caller accounts for the call.
        /// </summary>
        private bool TryEmitConsoleValueWrite(string method, IRValue argument)
        {
            var overload = ConsoleWriteOverload(MapType(argument?.Type));
            if (overload != null)
            {
                WriteLine($"    call void [mscorlib]System.Console::{method}({overload})");
                return true;
            }

            var boxToken = ValueTypeBoxToken(argument?.Type);
            if (boxToken == null) return false;

            WriteLine($"    box {boxToken}");
            WriteLine($"    call void [mscorlib]System.Console::{method}(object)");
            return true;
        }

        /// <summary>
        /// True for the IL primitives whose ordering needs the <c>.un</c> compare forms.
        /// <c>uint8</c>/<c>uint16</c>/<c>char</c> are deliberately absent: they are zero-extended
        /// to int32 on the evaluation stack, so the SIGNED compare already gives the right answer
        /// for them, and <c>.un</c> would be a no-op at best.
        /// </summary>
        private bool IsUnsignedOperand(IRValue value)
        {
            if (value?.Type == null) return false;
            var spec = IlTypeSpec(value.Type);
            return spec == "uint32" || spec == "uint64";
        }

        /// <summary>
        /// Emits an un-emitted expression tree — a suppressed <c>When</c> guard — leaving its
        /// value on the stack.
        ///
        /// <para><c>IRBuilder</c> builds a guard with <c>_suppressEmit</c> set so optimization
        /// passes cannot rewrite it, which means the guard's operand instructions never entered a
        /// block and were never given a local slot. <see cref="EmitLoadValue"/> alone would find
        /// no slot for them, write a <c>// WARNING</c> comment, and push NOTHING — unbalancing
        /// the stack and turning a wrong answer into an InvalidProgramException. So recurse over
        /// the guard's shape instead, and refuse loudly at any node this cannot rebuild rather
        /// than emitting a comment where a value belongs. (<c>CppCodeGenerator.RenderInline</c>
        /// is the same function for the same reason, over C++ expression text.)</para>
        /// </summary>
        private void EmitInlineValue(IRValue value)
        {
            switch (value)
            {
                case IRConstant constant:
                    EmitLoadConstant(constant);
                    return;

                case IRVariable variable:
                    EmitLoadLocal(variable.Name);
                    return;

                // ⛔ A guard's AndAlso/OrElse arrives as ONE binary node (IRBuilder keeps a guard an
                // inline tree), so it must short-circuit HERE: the generic arm below would load
                // both operands and `and` them, running the right side — `When d <> 0 AndAlso
                // 10 \ d > 1` would divide by zero. Both paths join with one bool on the stack.
                case IRBinaryOp shortCircuit
                    when shortCircuit.Operation is BinaryOpKind.AndAlso or BinaryOpKind.OrElse:
                {
                    var decided = NextCaseLabel();
                    var done = NextCaseLabel();
                    var isAnd = shortCircuit.Operation == BinaryOpKind.AndAlso;
                    EmitInlineValue(shortCircuit.Left);
                    WriteLine($"    {(isAnd ? "brfalse" : "brtrue")} {decided}");
                    _currentStack--;
                    EmitInlineValue(shortCircuit.Right);
                    WriteLine($"    br {done}");
                    WriteLine($"  {decided}:");
                    // The decided path's value; the right operand's push already counted this slot.
                    WriteLine($"    {(isAnd ? "ldc.i4.0" : "ldc.i4.1")}");
                    WriteLine($"  {done}:");
                    return;
                }

                case IRBinaryOp binaryOp:
                {
                    var operandKind = BinaryOperandKind(binaryOp);
                    EmitInlineValue(binaryOp.Left);
                    EmitNumericCoercion(binaryOp.Left, operandKind);
                    EmitInlineValue(binaryOp.Right);
                    EmitNumericCoercion(binaryOp.Right, operandKind);
                    EmitBinaryOperator(binaryOp.Operation, operandKind);
                    _currentStack--;
                    return;
                }

                case IRCompare compare:
                    EmitComparison(compare.Left, compare.Right, compare.Comparison, EmitInlineValue);
                    _currentStack--;
                    return;

                case IRIdentityCompare identity:
                    EmitIdentityCompare(identity, EmitInlineValue);
                    return;

                case IRUnaryOp unaryOp:
                    EmitInlineValue(unaryOp.Operand);
                    EmitUnaryOperator(unaryOp);
                    return;

                // A numeric cast rebuilt in place: the operand, then the same conversion
                // Visit(IRCast) emits. Nothing put a cast in a guard until IRBuilder began
                // converting a floating operand of `\` (ADR-0005 D1) — `When y \ 2 = 4` on a
                // Double `y` was refused below. Only numeric kinds this backend's coercion knows
                // (i4/i8/r4/r8 on both sides); any other cast is still refused, not guessed at.
                case IRCast cast when NumericKind(cast.Value?.Type) != null && NumericKind(cast.Type) != null:
                    EmitInlineValue(cast.Value);
                    EmitCastConversion(cast);
                    return;
            }

            // A leaf that IS already in a slot (a value computed before the Select Case and
            // merely referenced by the guard) is loadable the ordinary way.
            if (value != null
                && (_tempIndices.ContainsKey(value)
                    || (!string.IsNullOrEmpty(value.Name)
                        && (_declaredIdentifiers.Contains(value.Name) || _tempNameIndices.ContainsKey(value.Name)))))
            {
                EmitLoadValue(value);
                return;
            }

            throw new ForeignFeatureException(
                $"MSIL: the 'When' guard node '{value?.GetType().Name ?? "null"}' has no IL "
                + "lowering. A guard is built with instruction emission suppressed, so only "
                + "shapes this backend can rebuild in place are supported: constants, variables, "
                + "binary/compare/unary operators over them, and values already computed before "
                + "the Select Case. Anything else would push no value and corrupt the evaluation "
                + "stack, so it is refused here instead.");
        }

        /// <summary>
        /// The IL opcode(s) that turn two loaded operands into the boolean for
        /// <paramref name="comparison"/>. Shared by <see cref="Visit(IRCompare)"/> and the
        /// <c>When</c>-guard renderer so an ordinary comparison and a guard comparison cannot
        /// disagree. IL has only <c>ceq</c>/<c>clt</c>/<c>cgt</c>, so the other three are built
        /// by negating with <c>ldc.i4.0; ceq</c>.
        /// </summary>
        private void EmitCompareOpcodes(CompareKind comparison)
        {
            switch (comparison)
            {
                case CompareKind.Eq:
                    WriteLine("    ceq");
                    break;
                case CompareKind.Ne:
                    WriteLine("    ceq");
                    WriteLine("    ldc.i4.0");
                    WriteLine("    ceq"); // Not equal = !(a == b)
                    break;
                case CompareKind.Lt:
                    WriteLine("    clt");
                    break;
                case CompareKind.Le:
                    WriteLine("    cgt");
                    WriteLine("    ldc.i4.0");
                    WriteLine("    ceq"); // <= is !(a > b)
                    break;
                case CompareKind.Gt:
                    WriteLine("    cgt");
                    break;
                case CompareKind.Ge:
                    WriteLine("    clt");
                    WriteLine("    ldc.i4.0");
                    WriteLine("    ceq"); // >= is !(a < b)
                    break;
            }
        }

        // ================================================================================
        // ⭐ LATE-BOUND COMPARISON (task #177). THE ONE PLACE an `=` `<>` `<` `>` `<=` `>=` with an
        // Object operand is decided.
        // ================================================================================

        /// <summary>
        /// Loads <paramref name="left"/> and <paramref name="right"/> with <paramref name="load"/>
        /// and leaves the int32 (0/1) of <c>left <paramref name="kind"/> right</c> on the stack. The
        /// ordinary comparison (<see cref="Visit(IRCompare)"/>) and the <c>When</c>-guard rebuild
        /// (<see cref="EmitInlineValue"/>) both come through here, so a statement and a guard
        /// cannot disagree about which comparison an operand pair gets.
        ///
        /// <para>With no Object operand this is exactly the text those two sites emitted
        /// before: both operands brought to the wider numeric kind, then
        /// <see cref="EmitCompareOpcodes"/> — or, when that kind is Decimal (task #129), its
        /// operator method (<see cref="EmitCompareOperator"/>).</para>
        /// </summary>
        private void EmitComparison(IRValue left, IRValue right, CompareKind kind, Action<IRValue> load)
        {
            if (IsLateBoundComparison(left, right))
            {
                EmitLateBoundOperand(left, load);
                EmitLateBoundOperand(right, load);
                EmitLateBoundCompareOpcodes(kind);
                return;
            }

            if (kind is CompareKind.Eq or CompareKind.Ne && IRCompare.IsStringEquality(left, right))
            {
                EmitStringEquality(left, right, load);
                if (kind == CompareKind.Ne)
                {
                    WriteLine("    ldc.i4.0");
                    WriteLine("    ceq");
                }
                return;
            }

            var operandKind = WiderNumericKind(left, right);
            load(left);
            EmitNumericCoercion(left, operandKind);
            load(right);
            EmitNumericCoercion(right, operandKind);
            EmitCompareOperator(kind, operandKind);
        }

        /// <summary>
        /// ⭐ <b>VB's String equality (#206, #205)</b>: loads <paramref name="left"/> and
        /// <paramref name="right"/> with <paramref name="load"/> and leaves the int32 (0/1) of
        /// <c>left = right</c>, where both are Strings or one is the Nothing literal
        /// (<see cref="IRCompare.IsStringEquality"/>). That is
        /// <c>Operators.CompareString(left, right, TextCompare:=False) = 0</c>: ordinal, with Nothing
        /// read as <c>""</c> (<see cref="EmitStringEqualityOperand"/>), then
        /// <c>String::Equals(string, string)</c>, which compares the characters.
        ///
        /// <para>⛔ Never <c>ceq</c>. On two strings it compares the REFERENCES, so two equal
        /// strings built separately compared unequal (#205), and Nothing never equalled
        /// <c>""</c> (#206). Every String equality comes through here: <c>=</c>, <c>&lt;&gt;</c>,
        /// a <c>When</c> guard, and Select Case (<see cref="EmitCaseEqualityTest"/>).</para>
        /// </summary>
        private void EmitStringEquality(IRValue left, IRValue right, Action<IRValue> load)
        {
            EmitStringEqualityOperand(left, right, load);
            EmitStringEqualityOperand(right, left, load);
            WriteLine("    call bool [mscorlib]System.String::Equals(string, string)");
            _currentStack--; // two in, one out
        }

        /// <summary>
        /// One operand of <see cref="EmitStringEquality"/>, reading Nothing as <c>""</c> when
        /// <see cref="IRCompare.ReadsNothingAsEmpty"/> says it must: the Nothing literal is
        /// <c>ldstr ""</c>, and any other operand is replaced by <c>""</c> when it is null
        /// (<c>dup; brtrue</c> past <c>pop; ldstr ""</c>). Net stack effect +1 on both paths.
        /// </summary>
        private void EmitStringEqualityOperand(IRValue operand, IRValue other, Action<IRValue> load)
        {
            if (!IRCompare.ReadsNothingAsEmpty(operand, other))
            {
                load(operand);
                return;
            }

            if (IRIdentityCompare.IsNothing(operand))
            {
                WriteLine("    ldstr \"\"");
                _currentStack++;
                return;
            }

            var notNothing = $"str_set_{_labelCounter++}";
            load(operand);
            WriteLine("    dup");
            WriteLine($"    brtrue {notNothing}");
            WriteLine("    pop");
            WriteLine("    ldstr \"\"");
            WriteLine($"  {notNothing}:");
        }

        /// <summary>
        /// ⭐ <b>True when a comparison is VB's LATE-BOUND comparison</b>: when either operand is
        /// statically <c>Object</c>. BasicLang has no <c>Option Strict</c> and follows VB without it,
        /// so <c>o = 20</c> with <c>o As Object</c> compares the VALUES. It does not compare the
        /// reference against an int32.
        ///
        /// <para>⛔ <b>What was wrong.</b> IL's <c>ceq</c>/<c>clt</c>/<c>cgt</c> compare what is on
        /// the stack. Once the Object slot holds a BOX (the store half of task #177),
        /// <c>ldloc o; ldc.i4.s 20; ceq</c> compares a reference with 20. That silently answered
        /// <c>ne</c> and <c>other</c> for <c>If o = 20</c> and <c>Select Case o : Case 20</c> where
        /// JavaScript and VB answer <c>eq</c> and <c>twenty</c>. Before boxing, the slot held the raw
        /// int32 and <c>ceq</c> was right only by accident. An Object holding a Double (<c>d = 2.5</c>)
        /// answered False even then, and <c>Case Is &gt; 100</c> matched every Object.</para>
        ///
        /// <para>⚠ <b>The <c>Nothing</c> literal does not make a comparison late-bound.</b> The IR
        /// types it Object (an Object-typed null <c>IRConstant</c>), but in VB it has no type of its
        /// own: <c>i = Nothing</c> on an Integer is an Integer comparison, and it keeps the
        /// comparison it had. <c>o = Nothing</c> on an Object is late-bound because of <c>o</c>, as
        /// VB makes it (an Object holding 0 equals Nothing).</para>
        ///
        /// <para>⛔ <c>Is</c> / <c>IsNot</c> never come here. They are
        /// <see cref="IRIdentityCompare"/>, reference identity (ADR-0011), and
        /// <see cref="EmitIdentityCompare"/> keeps them on <c>ceq</c>.</para>
        /// </summary>
        private bool IsLateBoundComparison(IRValue left, IRValue right) =>
            IsObjectComparand(left) || IsObjectComparand(right);

        /// <summary>An operand statically typed Object that is not the <c>Nothing</c> literal.</summary>
        private bool IsObjectComparand(IRValue value) =>
            IsObjectOperand(value?.Type) && !(value is IRConstant { Value: null });

        /// <summary>
        /// One operand of a late-bound comparison: loaded, then brought to <c>object</c> by
        /// <see cref="EmitCoerceToSlot"/>. That is the same decision a store into an Object slot
        /// makes, so a value boxes to its own type (<c>20</c> as Int32, <c>20.0</c> as Double) and
        /// VB's runtime sees what the program wrote.
        /// </summary>
        private void EmitLateBoundOperand(IRValue operand, Action<IRValue> load)
        {
            load(operand);
            EmitCoerceToSlot(operand, "object");
        }

        /// <summary>
        /// The drop-in for <see cref="EmitCompareOpcodes"/> when the two operands on the stack are
        /// <c>object</c>s. It has the same stack contract (two operands in, one int32 0/1 out). It
        /// pushes <c>TextCompare = False</c> (<c>Option Compare Binary</c>, VB's default, so two
        /// Strings compare ordinally) and calls
        /// <c>Microsoft.VisualBasic.CompilerServices.Operators::ConditionalCompareObject*</c>, the
        /// helpers the VB compiler itself calls for a late-bound comparison in a condition. They
        /// return bool.
        ///
        /// <para>That is VB's answer, not C#'s. C# refuses <c>o == 20</c> outright (CS0019), so it
        /// cannot be the oracle here. JavaScript gives the VB answer for every mix measured, and
        /// the runtime itself defines the rest: Integer vs Double compares numerically
        /// (<c>o = 20.0</c> is True when <c>o</c> holds 20), and a String in an Object compares
        /// ordinally. <c>Nothing</c> converts to the other operand's default (<c>Nothing = 0</c>,
        /// <c>Nothing = ""</c> and <c>Nothing = False</c> are all True). Two Objects compare their
        /// VALUES, not their references.</para>
        ///
        /// <para>⚠ It sets <see cref="_usesVbRuntime"/>, which adds the
        /// <c>.assembly extern Microsoft.VisualBasic.Core</c> declaration to the file. A program
        /// with no late-bound comparison gets no such reference, and its IL is unchanged.</para>
        /// </summary>
        private void EmitLateBoundCompareOpcodes(CompareKind kind)
        {
            var helper = kind switch
            {
                CompareKind.Eq => "Equal",
                CompareKind.Ne => "NotEqual",
                CompareKind.Lt => "Less",
                CompareKind.Le => "LessEqual",
                CompareKind.Gt => "Greater",
                CompareKind.Ge => "GreaterEqual",
                _ => throw new ForeignFeatureException(
                    $"MSIL: unknown comparison '{kind}' with an Object operand. A comparison this "
                    + "backend cannot name would otherwise be emitted as nothing and unbalance the "
                    + "stack, so it is refused here instead."),
            };

            _usesVbRuntime = true;
            WriteLine("    ldc.i4.0"); // TextCompare = False: Option Compare Binary
            WriteLine($"    call bool {VbOperatorsToken}::ConditionalCompareObject{helper}(object, object, bool)");
        }

        /// <summary>The type token of VB's late-binding operators, in the VB runtime assembly.</summary>
        private const string VbOperatorsToken =
            "[Microsoft.VisualBasic.Core]Microsoft.VisualBasic.CompilerServices.Operators";

        /// <summary>
        /// True once this module has emitted a call into the VB runtime
        /// (<see cref="EmitLateBoundCompareOpcodes"/>, and since #212 <see cref="EmitConvertFromObject"/>).
        /// <see cref="Generate"/> then declares the
        /// assembly at <see cref="_vbRuntimeExternAt"/>. It is reset for every module.
        /// </summary>
        private bool _usesVbRuntime;

        /// <summary>
        /// Where in <see cref="_output"/> the header ends, just after the <c>mscorlib</c> extern.
        /// That is where the <c>Microsoft.VisualBasic.Core</c> extern is inserted when the module
        /// turned out to need it. That is only known after every method has been emitted, and the
        /// header is written first.
        /// </summary>
        private int _vbRuntimeExternAt = -1;

        /// <summary>
        /// The <c>.assembly extern</c> for <see cref="VbOperatorsToken"/>, declared the way the
        /// <c>mscorlib</c> one is, with the key token of Microsoft.VisualBasic.Core (read from the
        /// .NET 8 shared framework's copy: <c>b03f5f7f11d50a3a</c>).
        ///
        /// <para>⚠ <c>.ver 10:0:0:0</c> is deliberately low, as <c>mscorlib 4:0:0:0</c> is. .NET Core
        /// binds a reference to a framework assembly of that version or higher, and .NET 8 carries
        /// 13.0.0.0. That is measured: the call resolves at run time through the CLI, the CLI with
        /// <c>--optimize</c> and a Release <c>.blproj</c>. This is a .NET Core assembly. A .NET
        /// Framework host has none, and this backend's output already assumes a .NET Core host
        /// (<c>[System.Runtime]</c> for Decimal, and the test harness's <c>Microsoft.NETCore.App</c>
        /// runtimeconfig).</para>
        ///
        /// <para>⚠ Also measured: CoreCLR's ilasm on Linux assembles and runs the call WITHOUT
        /// this declaration, inferring the reference itself. So no run-time test can hold it, only
        /// a test that reads the emitted text. It is written anyway so that the reference carries
        /// the key and version rather than whatever an assembler infers. The .NET Framework ilasm
        /// the Windows harness uses has not been measured without it.</para>
        /// </summary>
        private static string VbRuntimeExtern() =>
            ".assembly extern Microsoft.VisualBasic.Core" + Environment.NewLine
            + "{" + Environment.NewLine
            + "  .publickeytoken = (B0 3F 5F 7F 11 D5 0A 3A)" + Environment.NewLine
            + "  .ver 10:0:0:0" + Environment.NewLine
            + "}" + Environment.NewLine
            + Environment.NewLine;

        public override void Visit(IRPhi phi)
        {
            // Phi nodes are handled during SSA deconstruction
            // For now, emit a comment
            WriteLine($"    // phi: {phi.Name}");
        }

        public override void Visit(IRAlloca alloca)
        {
            // In MSIL, locals are already allocated via .locals init
            // Nothing to emit here
        }

        public override void Visit(IRGetElementPtr gep)
        {
            // Array element access
            EmitLoadValue(gep.BasePointer);

            if (gep.Indices.Count > 0)
            {
                EmitLoadValue(gep.Indices[0]);

                // ⛔ #225: the element's TYPE TOKEN, from the one speller, as `newarr` and `stelem` take it.
                // This read MapType, which knows neither a generic argument nor a BCL delegate, so an
                // array of `Func(Of Integer)` took `ldelema Func` and one of `Action` `ldelema Action`:
                // "Reference to undefined class", the moment the `newarr` above it assembled.
                var elemType = gep.BasePointer.Type?.ElementType;
                WriteLine($"    ldelema {IlTypeToken(elemType)}");
                _currentStack--; // array + index -> address
            }

            // Store to temp
            if (_tempIndices.ContainsKey(gep))
            {
                var tempIdx = GetTempIndex(gep);
                EmitStloc(tempIdx);
            }
        }

        public override void Visit(IRCast cast)
        {
            EmitLoadValue(cast.Value);
            EmitCastConversion(cast);

            // Store to temp
            if (!string.IsNullOrEmpty(cast.Name) && _declaredIdentifiers.Contains(cast.Name))
            {
                EmitStoreLocal(cast.Name, cast.Type);
            }
            else if (_tempIndices.ContainsKey(cast))
            {
                var tempIdx = GetTempIndex(cast);
                EmitStloc(tempIdx);
            }
        }

        /// <summary>#192: the conversion INTO each Enum underlying type (<see cref="EnumUnderlyingSpec"/>).</summary>
        private static readonly Dictionary<string, string> EnumConv = new(StringComparer.Ordinal)
        {
            ["int8"] = "conv.i1", ["uint8"] = "conv.u1", ["int16"] = "conv.i2", ["uint16"] = "conv.u2",
            ["int32"] = "conv.i4", ["uint32"] = "conv.u4", ["int64"] = "conv.i8", ["uint64"] = "conv.u8",
        };

        /// <summary>
        /// The conversion opcodes of <paramref name="cast"/>, applied to the value already on top
        /// of the stack. Shared by <see cref="Visit(IRCast)"/> and <see cref="EmitInlineValue"/>
        /// so a cast in a <c>When</c> guard converts exactly as the same cast in a statement.
        /// </summary>
        private void EmitCastConversion(IRCast cast)
        {
            var targetType = cast.Type?.Name?.ToLower() ?? "";

            // ⭐ Across the Object boundary (task #177) — the two directions a numeric conv
            // cannot express. What is on the stack is the operand's own type.
            var operandType = cast.Value?.Type ?? cast.SourceType;

            // An Object → a VALUE type: `CType(o, Short)`, `DirectCast(o, Integer)`. The conv below
            // would narrow the REFERENCE — the box's address read as a number, a silent wrong
            // answer. `unbox.any` takes the value out of the box and THROWS InvalidCastException
            // when the box holds another type, which is exactly C#'s `(short)(o)`, the text the C#
            // backend emits for this cast. (CInt/CLng/CDbl/CSng/CBool/CStr, and CType to those six
            // types, are calls to the intrinsics, which CONVERT: see EmitConvertFromObject.)
            if (IsObjectOperand(operandType) && ValueTypeBoxToken(cast.Type) is string unboxToken)
            {
                WriteLine($"    unbox.any {unboxToken}");
                return;
            }

            // A VALUE → Object: `CType(n, Object)`. No conv exists for it; it is a box, and the
            // same one every other value-into-Object slot takes. A reference operand falls through
            // to the switch exactly as it always did.
            if (MapType(cast.Type) == "object" && EmitCoerceToSlot(operandType, "object")) return;

            // Into or out of Decimal (task #129): a call from the one Decimal conversion table —
            // `CType(d, Integer)` rounds half-to-even like CInt, `CType(n, Decimal)` widens. The
            // conv opcodes below would reinterpret the 16-byte value. MapType, not IlTypeSpec: it
            // names every numeric exactly as IlTypeSpec does and never throws.
            var castSourceSpec = MapType(operandType);
            var castTargetSpec = MapType(cast.Type);
            if (castSourceSpec == DecimalSpec || castTargetSpec == DecimalSpec)
            {
                EmitDecimalConversion(castSourceSpec, castTargetSpec);
                return;
            }

            // #192: an integer INTO an Enum, `CType(5, Shade)`. On the stack an Enum IS its
            // underlying integer, so this is at most a width conversion — the `WARNING: Unknown cast`
            // comment it used to emit converted nothing, and was right only by luck for an int32.
            // An Enum already is one; an Object source was unboxed above.
            if (TryFindEnum(cast.Type?.Name, out var targetEnum))
            {
                var underlying = EnumUnderlyingSpec(targetEnum);
                if (!TryFindEnum(operandType?.Name, out _) && castSourceSpec != underlying
                    && EnumConv.TryGetValue(underlying, out var enumConv))
                    WriteLine($"    {enumConv}");
                return;
            }

            // ⛔ A FLOATING -> INTEGRAL narrowing ROUNDS HALF-TO-EVEN before the conv, because
            // `conv.i4` alone TRUNCATES. `Dim i As Integer = 7.5` answered 7 on all four backends
            // while `CInt(7.5)` answers 8 — one language, two answers depending on which syntax
            // reached the same narrowing. VB rounds both. Math::Round(float64) is ToEven by
            // default, and the conv that follows then has nothing left to truncate.
            if (IsFloatingType(cast.SourceType) && IsRoundingTarget(targetType))
            {
                WriteLine("    conv.r8");
                WriteLine("    call float64 [mscorlib]System.Math::Round(float64)");
            }

            switch (targetType)
            {
                case "integer":
                    WriteLine("    conv.i4");
                    break;
                case "long":
                    WriteLine("    conv.i8");
                    break;
                case "single":
                    WriteLine("    conv.r4");
                    break;
                case "double":
                    WriteLine("    conv.r8");
                    break;
                case "byte":
                    WriteLine("    conv.u1");
                    break;
                case "short":
                    WriteLine("    conv.i2");
                    break;
                case "char":
                    WriteLine("    conv.u2");
                    break;
                case "boolean":
                    // Convert to bool (0 or 1)
                    WriteLine("    ldc.i4.0");
                    WriteLine("    cgt.un");
                    break;
                default:
                    WriteLine($"    // WARNING: Unknown cast to {targetType}");
                    break;
            }
        }

        public override void Visit(IRLabel label)
        {
            WriteLine($"  {SanitizeLabel(label.Name)}:");
        }

        public override void Visit(IRComment comment)
        {
            if (_options.GenerateComments)
            {
                WriteLine($"    // {comment.Text}");
            }
        }

        /// <summary>
        /// The array behind an array LITERAL (<c>Dim a() As Integer = {10, 20, 30}</c>).
        ///
        /// <para>⛔ This emitted <c>stloc {arrayAlloc.Name}</c> — the IR value's NAME where IL
        /// wants a slot index, so the file carried <c>stloc t0</c> and ilasm refused it with
        /// "Undeclared identifier t0". <c>newarr</c> also took <c>MapType</c>, the IL keyword
        /// form; an operand position needs the type TOKEN.</para>
        /// </summary>
        public override void Visit(IRArrayAlloc arrayAlloc)
        {
            EmitLdcI4(arrayAlloc.Size);
            _currentStack++;
            WriteLine($"    newarr {IlTypeToken(arrayAlloc.ElementType)}");
            EmitStloc(GetTempIndex(arrayAlloc));
        }

        /// <inheritdoc cref="Visit(IRArrayAlloc)"/>
        public override void Visit(IRArrayStore arrayStore)
        {
            var elementType = arrayStore.Array.Type?.ElementType ?? new TypeInfo("Object", TypeKind.Class);

            EmitLoadValue(arrayStore.Array);
            EmitLoadValue(arrayStore.Index);
            EmitLoadValue(arrayStore.Value);
            EmitCoerceToSlot(arrayStore.Value?.Type, MapType(elementType));
            WriteLine($"    stelem {IlTypeToken(elementType)}");
            _currentStack -= 3;
        }

        public override void Visit(IRAwait awaitInst)
        {
            // MSIL async/await requires complex state machine generation
            WriteLine($"    // WARNING: await not fully implemented in MSIL backend - expression will be evaluated synchronously");
        }

        public override void Visit(IRYield yieldInst)
        {
            // MSIL yield requires iterator state machine generation
            if (yieldInst.IsBreak)
                WriteLine("    // WARNING: yield break not fully implemented in MSIL backend - iterator will not function correctly");
            else
                WriteLine($"    // WARNING: yield return not fully implemented in MSIL backend - iterator will not function correctly");
        }

        /// <summary>
        /// ⛔ <b><c>Throw</c> used to emit NOTHING on this backend.</b>
        /// <see cref="ICodeGenerator"/> declares <c>Visit(IRThrow)</c> as an empty virtual so a
        /// backend can ignore nodes it does not handle, and MSIL never overrode it. The exception
        /// object was therefore constructed, stored, and dropped, and execution continued straight
        /// past the <c>Throw</c> into the statements below it. Every <c>Try</c>/<c>Catch</c> on
        /// MSIL was consequently untestable: nothing could ever reach a handler.
        /// </summary>
        public override void Visit(IRThrow throwInst)
        {
            if (throwInst.Exception == null)
            {
                // A bare `Throw` re-raises the exception the handler is running for, preserving
                // its original stack trace. `rethrow` is only defined inside a catch handler.
                if (!_regionIsCatch)
                {
                    throw new ForeignFeatureException(
                        "MSIL: a bare 'Throw' (rethrow) outside a Catch block has no IL lowering — "
                        + "the rethrow opcode is only valid inside a catch handler, and emitting it "
                        + "elsewhere produces a method the CLR rejects. Throw a specific exception "
                        + "instead.");
                }

                WriteLine("    rethrow");
                return;
            }

            EmitLoadValue(throwInst.Exception);
            WriteLine("    throw");
            _currentStack--;
        }

        public override void Visit(IRNewObject newObj)
        {
            // Generate newobj instruction. A collection construction needs its BCL generic
            // token — `newobj instance void List::.ctor()` names nothing. Everything else goes
            // through IlTypeToken rather than SanitizeName so a BCL type keeps its assembly:
            // `Throw New Exception(m)` emitted `newobj instance void Exception::.ctor(string)`,
            // and ilasm refused the file with "Reference to undefined class 'Exception'". A user
            // class still resolves to its bare sanitized name, as before.
            var className = TryCollectionToken(newObj.Type, out var collectionToken)
                ? "class " + collectionToken
                : IlTypeToken(newObj.ClassName);

            // Load arguments first, each fitted to the constructor parameter it fills (task #177)
            // where the DECLARATION spells the signature — and an ADDRESS for each one the
            // declaration takes ByRef (#144), through the one loader every call site shares, so the
            // `&` in the signature below and the address on the stack come from the same list.
            var ctorParams = DeclaredCtorParams(newObj.ClassName, newObj.Arguments.Count);
            EmitCallArguments(newObj.Arguments, ctorParams, newObj.ClassName + ".New");

            // Build constructor signature with parameter types
            var paramTypes = DeclaredParamList(ctorParams, newObj.Arguments);

            // Emit newobj with proper constructor signature
            WriteLine($"    newobj instance void {className}::.ctor({paramTypes})");
            _currentStack -= newObj.Arguments.Count; // Arguments consumed
            _currentStack++; // Object reference pushed

            // Store result if needed
            if (!string.IsNullOrEmpty(newObj.Name))
            {
                EmitStoreResult(newObj, newObj.Type);
            }
        }

        public override void Visit(IRInstanceMethodCall methodCall)
        {
            // #224: a query expression's operators (and the method syntax's). On a List the collection
            // table below refused them by member name; on an array or an IEnumerable nothing did, and a
            // query over an array emitted `callvirt 'Integer'::'Where'` — IL naming a method that exists
            // nowhere. MSIL has no System.Linq surface, so every receiver is refused here, by one rule.
            if (ForeignFeatureChecker.IsQueryOperatorOnSequence(methodCall))
                throw new ForeignFeatureException(
                    "MSIL: " + ForeignFeatureChecker.QueryOperatorRejection("MSIL", methodCall.MethodName));

            var hasReturn = methodCall.Type != null && !methodCall.Type.Name.Equals("Void", StringComparison.OrdinalIgnoreCase);

            // ⛔ BasicLang lets a `Shared` member be reached through an INSTANCE — `b.Tag()` where
            // Tag is Shared. IL does not: the method has no `this` parameter, so the `callvirt
            // instance` below named `Box::Tag()` with a receiver and the CLR could not find it
            // (MissingMethodException). The receiver expression is still evaluated and then
            // discarded, because it may have side effects — `MakeBox().Tag()` must still run
            // MakeBox.
            if (TryFindClass(methodCall.Object?.Type?.Name, out var staticOwner)
                && TryFindStaticMethod(staticOwner, methodCall.MethodName, out var staticDeclaring, out var staticMethod))
            {
                EmitLoadValue(methodCall.Object);
                WriteLine("    pop");
                _currentStack--;

                EmitUserStaticCall(
                    methodCall, methodCall.Arguments,
                    SanitizeName(staticDeclaring.Name), staticMethod, hasReturn);
                return;
            }

            if (TryEmitDateTimeMethodCall(methodCall, hasReturn)) return;

            // Load 'this' reference (the object on which the method is called). #230: a method a
            // Structure declares runs on the storage it is called through — its address.
            var structMemberCall = DeclaresInstanceMethod(methodCall.Object?.Type, methodCall.MethodName);
            if (structMemberCall)
                EmitStructMemberReceiver(methodCall.Object);
            else
                EmitLoadValue(methodCall.Object);

            // ⛔ A `valuetype` receiver (System.Decimal, task #129) is not a reference: `this` for
            // a method of a value type is a MANAGED POINTER to the value. `callvirt` on the raw
            // 16-byte value — what `d.ToString()` emitted — crashed the process (SIGSEGV, measured).
            // Box it and `unbox` back to a pointer into the box, then `call` (below) the method the
            // value type declares. Keyed on the spec shape, as IndirectLoad is: only Decimal spells
            // `valuetype` today, so every other receiver is emitted exactly as before. (An Integer
            // or Double receiver has the same gap and is NOT changed here — its IL would move for
            // programs that have nothing to do with Decimal.)
            var valueTypeReceiver = IsValueTypeSpec(methodCall.Object?.Type);
            if (valueTypeReceiver && !structMemberCall)
            {
                var receiverToken = IlTypeToken(methodCall.Object.Type);
                WriteLine($"    box {receiverToken}");
                WriteLine($"    unbox {receiverToken}");
            }

            // The declaration that decides the signature, looked up BEFORE the arguments are
            // loaded, because it is also what each argument is fitted to (task #177): `l.Add(7)` on
            // a `List(Of Object)` passes into `!0`, which is `object` — the raw int32 it pushed was
            // an InvalidProgramException. Neither lookup emits anything.
            var isCollectionMember = TryCollectionMember(
                methodCall.Object?.Type, methodCall.MethodName, out var collToken, out var collSig);
            var ifaceMethod = isCollectionMember
                ? null
                : DeclaredInterfaceMethod(methodCall.Object?.Type?.Name, methodCall.MethodName);

            // Load arguments — an ADDRESS for each one the DECLARATION takes ByRef. An interface
            // receiver has no IRVariable parameter list to read IsByRef from, so a ByRef through
            // an interface stays by-value here and is caught by the signature check below.
            if (isCollectionMember)
            {
                EmitArgumentsIntoSlots(methodCall.Arguments, ClosedCollectionParams(methodCall.Object?.Type, collSig));
            }
            else if (ifaceMethod != null)
            {
                EmitArgumentsIntoSlots(methodCall.Arguments,
                    (ifaceMethod.Parameters ?? new List<IRParameter>()).Select(pp => IlTypeSpec(pp.Type)).ToList());
            }
            else
            {
                EmitCallArguments(
                    methodCall.Arguments,
                    DeclaredMethodParams(
                        TryFindClass(methodCall.Object?.Type?.Name, out var declaringForArgs) ? declaringForArgs : null,
                        methodCall.MethodName),
                    methodCall.MethodName);
            }

            // Build method signature
            string returnType, paramTypes, className, methodName;
            if (isCollectionMember)
            {
                // Generic definition signature, per the table — not the substituted types.
                className = "class " + collToken;
                methodName = collSig.Il;
                returnType = collSig.Ret;
                paramTypes = collSig.Params;
            }
            else
            {
                // The DECLARATION decides the signature — an interface first, because an
                // interface receiver is not a class and every class-side lookup misses it.
                if (ifaceMethod != null)
                {
                    returnType = IlTypeSpec(ifaceMethod.ReturnType);
                    paramTypes = string.Join(", ",
                        (ifaceMethod.Parameters ?? new List<IRParameter>()).Select(pp => IlTypeSpec(pp.Type)));

                    // ⛔ THE IR AND THE IL NOW DISAGREE, AND THE STACK FOLLOWS THE IL. The front end
                    // types an interface-method call Object, so its destination temp is an object
                    // slot; taking the return type from the interface declaration (as we must) means
                    // a Function returning Integer really does leave an int32 on the stack. Storing
                    // that into an object local UNBOXED hands the runtime a raw integer as a
                    // reference — measured: NullReferenceException inside Console.WriteLine, with a
                    // stack trace pointing at the print rather than at the call. Box to put the
                    // stack back in step with what the IR believes it is holding — the box every
                    // other slot takes (EmitCoerceToSlot, task #177), emitted after the call below.

                    // ⛔ THE SAME DISAGREEMENT IN THE OTHER DIRECTION — a Sub. The front end types
                    // an interface call Object whatever the member returns, so hasReturn came out
                    // TRUE and a store was emitted; but the declaration says void, so the call
                    // pushes NOTHING and that store underflows the stack. Measured on
                    // `Interface ISpeaker : Sub Speak()`: `callvirt instance void
                    // 'ISpeaker'::'Speak'()` followed by `stloc.2` — InvalidProgramException, and
                    // the CLR names no line. The declaration decides this too. Leaving the store
                    // out leaves the IR's destination local at the null `.locals init` already
                    // gave it, which is the same value the store would have written.
                    if (returnType == "void") hasReturn = false;
                }
                else
                {
                    returnType = IlTypeSpec(methodCall.Type);
                    paramTypes = DeclaredParamList(
                        DeclaredMethodParams(TryFindClass(methodCall.Object?.Type?.Name, out var declaringForCall)
                            ? declaringForCall : null, methodCall.MethodName), methodCall.Arguments);
                }
                className = IlReceiverToken(methodCall.Object?.Type);
                methodName = SanitizeName(methodCall.MethodName);
            }
            // Use callvirt for virtual dispatch (polymorphic behavior)
            // For non-virtual calls, the backend should use 'call instance' instead, but callvirt is safer as default
            var callInstruction = valueTypeReceiver ? "call" : methodCall.IsVirtual || !methodCall.IsVirtual ? "callvirt" : "call";
            WriteLine($"    {callInstruction} instance {returnType} {className}::{methodName}({paramTypes})");
            if (ifaceMethod != null && returnType != "void") EmitCoerceToSlot(ifaceMethod.ReturnType, MapType(methodCall.Type));

            // Update stack: pop 'this' + args, push return value if any
            _currentStack -= (1 + methodCall.Arguments.Count);
            if (hasReturn) _currentStack++;

            // Store result if needed
            if (hasReturn && !string.IsNullOrEmpty(methodCall.Name))
            {
                EmitStoreResult(methodCall, methodCall.Type);
            }
            else if (hasReturn)
            {
                // Discard unused return value
                WriteLine("    pop");
                _currentStack--;
            }
        }

        public override void Visit(IRBaseMethodCall baseCall)
        {
            var hasReturn = baseCall.Type != null && !baseCall.Type.Name.Equals("Void", StringComparison.OrdinalIgnoreCase);

            // Load 'this' (ldarg.0 for instance methods)
            WriteLine("    ldarg.0");
            _currentStack++;

            // The DECLARATION decides the signature and each argument's slot, exactly as for an
            // instance call (#142/#265/#213): looked up from the base class, up its chain. It used
            // to be spelled from the ARGUMENTS — `MyBase.SetIt(p)` named `SetIt(int32)` for a
            // ByRef `int32&`, and `MyBase.Show(5)` named `Show(int32)` for `Show(object)`: both
            // MissingMethodException at run time.
            var declared = _currentClass != null && TryFindClass(_currentClass.BaseClass, out var baseOwner)
                ? DeclaredMethodParams(baseOwner, baseCall.MethodName)
                : null;

            // Load arguments — an ADDRESS for each one the declaration takes ByRef.
            EmitCallArguments(baseCall.Arguments, declared, baseCall.MethodName);

            // Build method signature
            var returnType = IlTypeSpec(baseCall.Type);
            var paramTypes = DeclaredParamList(declared, baseCall.Arguments);
            var methodName = SanitizeName(baseCall.MethodName);

            // For base calls, we need to know the base class name from the current class context
            // Use 'call instance' instead of 'callvirt' to call base class method non-virtually
            var baseClassName = _currentClass != null && !string.IsNullOrEmpty(_currentClass.BaseClass)
                ? SanitizeName(_currentClass.BaseClass)
                : "[mscorlib]System.Object";
            WriteLine($"    call instance {returnType} {baseClassName}::{methodName}({paramTypes})");

            // Update stack: pop 'this' + args, push return value if any
            _currentStack -= (1 + baseCall.Arguments.Count);
            if (hasReturn) _currentStack++;

            // Store result if needed
            if (hasReturn && !string.IsNullOrEmpty(baseCall.Name))
            {
                EmitStoreResult(baseCall, baseCall.Type);
            }
            else if (hasReturn)
            {
                // Discard unused return value
                WriteLine("    pop");
                _currentStack--;
            }
        }

        public override void Visit(IRFieldAccess fieldAccess)
        {
            var staticTypeName = fieldAccess?.Object?.Name;
            if (!string.IsNullOrEmpty(staticTypeName)
                && !ResolvesAsValue(staticTypeName)
                && IRBuilder.IsKnownNetStaticTypeName(staticTypeName))
            {
                var dotted = staticTypeName + "." + fieldAccess.FieldName;
                if (NetStaticProperties.TryGetValue(dotted, out var prop))
                {
                    WriteLine($"    call {prop.ReturnSpec} {prop.Token}::get_{fieldAccess.FieldName}()");
                    _currentStack++;
                    EmitFieldAccessResult(fieldAccess, fieldAccess.Type);
                    return;
                }
            }
            // ⭐ #192: an Enum MEMBER reached by its type name, `Color.Green`. The receiver is a TYPE,
            // and the member is a `literal` field with no storage: it is the number. This emitted
            // `// WARNING: Unknown local 'Color'` and `ldfld object 'Color'::'Green'` off an empty
            // stack. What is pushed is a value OF THE ENUM, so a store into an Object slot boxes it
            // to the Enum (EmitFieldAccessResult) and it prints its name, as on C#.
            if (fieldAccess.Object is IRVariable { Name: { } enumTypeName } && !ResolvesAsValue(enumTypeName)
                && TryFindEnum(enumTypeName, out var accessedEnum))
            {
                var enumMember = accessedEnum.Members.FirstOrDefault(m =>
                    string.Equals(m.Name, fieldAccess.FieldName, StringComparison.OrdinalIgnoreCase));
                if (enumMember != null)
                {
                    EmitEnumLiteral(accessedEnum, Convert.ToInt64(enumMember.Value ?? 0L));
                    EmitFieldAccessResult(fieldAccess, new TypeInfo(accessedEnum.Name, TypeKind.Enum));
                    return;
                }
            }

            // ⛔ A `Shared` field reached as `Counter.Total`. The receiver is a TYPE NAME, not a
            // value: loading it emitted `// WARNING: Unknown local 'Counter'` and pushed nothing,
            // and the `ldfld` that followed read a field off an empty stack — InvalidProgramException.
            // `ldsfld` takes no receiver at all. Reached through an INSTANCE (`b.Total`, which
            // BasicLang allows) the receiver IS a value, so it is evaluated and discarded.
            if (TryResolveStaticField(fieldAccess.Object, fieldAccess.FieldName, out var readOwner,
                    out var readField, out var readViaInstance))
            {
                if (readViaInstance)
                {
                    EmitLoadValue(fieldAccess.Object);
                    WriteLine("    pop");
                    _currentStack--;
                }

                WriteLine($"    ldsfld {IlTypeSpec(readField.Type)} {SanitizeName(readOwner.Name)}::{SanitizeName(readField.Name)}");
                _currentStack++;
                EmitFieldAccessResult(fieldAccess, readField.Type);
                return;
            }

            // A .NET type's STATIC FIELD reached by its type name: `Decimal.MaxValue` (task #129).
            // The receiver is a TYPE, so nothing is loaded for it — loading it emitted
            // `// WARNING: Unknown local 'Decimal'` and the `ldfld` that followed read a field off an
            // empty stack (InvalidProgramException). See NetStaticFields.
            if (fieldAccess.Object is IRVariable { Name: { } netTypeName } && !ResolvesAsValue(netTypeName)
                && NetStaticFields.TryGetValue(netTypeName + "." + fieldAccess.FieldName, out var netField))
            {
                WriteLine($"    ldsfld {netField.Spec} {netField.Owner}::{netField.Member}");
                _currentStack++;
                EmitFieldAccessResult(fieldAccess, netField.Type);
                return;
            }

            // ⛔ A user class's PROPERTY reached as `c.Alpha`. Checked BEFORE the receiver is
            // pushed, because a Shared property reached by TYPE NAME (`Box.Total`) has no
            // receiver to push at all — the same split TryResolveStaticField makes.
            if (TryResolveProperty(fieldAccess.Object, fieldAccess.FieldName,
                    out var readPropOwner, out var readProp, out var readPropViaInstance))
            {
                if (readProp.IsStatic)
                {
                    if (readPropViaInstance)
                    {
                        EmitLoadValue(fieldAccess.Object);
                        WriteLine("    pop");
                        _currentStack--;
                    }
                }
                else if (readPropOwner.IsStruct)
                {
                    EmitStructMemberReceiver(fieldAccess.Object);   // #230
                }
                else
                {
                    EmitLoadValue(fieldAccess.Object);
                }

                EmitPropertyGet(readPropOwner, readProp);
                EmitFieldAccessResult(fieldAccess, readProp.Type);
                return;
            }

            // ⛔ The same property reached through an INTERFACE-typed receiver (`s.Area`, `s As
            // IShape`) — see TryResolveInterfaceProperty. An interface property is never Shared,
            // so the receiver is always a value and is always loaded.
            if (TryResolveInterfaceProperty(fieldAccess.Object, fieldAccess.FieldName,
                    out var readIface, out var readIfaceProp))
            {
                EmitLoadValue(fieldAccess.Object);
                EmitInterfacePropertyGet(readIface, readIfaceProp, IlTypeSpec(fieldAccess.Type));
                EmitFieldAccessResult(fieldAccess);
                return;
            }

            // Load object reference
            EmitLoadValue(fieldAccess.Object);

            // ⛔ A collection's Count reaches here as a FIELD access, and it is not a field —
            // `ldfld int32 List::Count` names a bare class and a member that does not exist.
            // It is a property, so it has to become its accessor call.
            if (TryCollectionMember(
                    fieldAccess.Object?.Type, fieldAccess.FieldName, out var collToken, out var collSig))
            {
                WriteLine($"    callvirt instance {collSig.Ret} class {collToken}::{collSig.Il}({collSig.Params})");
                _currentStack--;
                _currentStack++;
                EmitFieldAccessResult(fieldAccess);
                return;
            }

            // ⛔ An ARRAY's Length is neither a field nor a property — IL has a dedicated opcode
            // for it. `a.Length` emitted `ldfld int32 Integer[]::Length`, which names a class that
            // does not exist and fails to assemble. `For i = 0 To a.Length - 1` is the ordinary
            // way to walk an array, so this is needed for the allocation fix to be usable.
            if (fieldAccess.Object?.Type?.Kind == TypeKind.Array
                && string.Equals(fieldAccess.FieldName, "Length", StringComparison.OrdinalIgnoreCase))
            {
                WriteLine("    ldlen");
                WriteLine("    conv.i4");   // ldlen yields a native uint; BasicLang's Length is Integer
                EmitFieldAccessResult(fieldAccess);
                return;
            }

            // ⛔ THE SAME SHAPE ONCE MORE, on the type it matters most for. `s.Length` emitted
            // `ldfld int32 [mscorlib]System.String::'Length'`, which ASSEMBLES — ilasm does not
            // resolve member references — and dies at run time with
            // `MissingFieldException: Field not found: 'System.String.Length'`. Length is a
            // PROPERTY, so it has to become its accessor call.
            //
            // ⚠ This is the PROPERTY half only, and that is what made it hard to see: the METHOD
            // half beside it already worked. `s.ToUpper()` and `s.Substring(1, 3)` both run today,
            // because Visit(IRInstanceMethodCall) renders the receiver through IlReceiverToken and
            // emits a real `callvirt`. Only a member reaching Visit(IRFieldAccess) was broken, and
            // String's only property is the one everybody uses.
            //
            // ⛔ An unrecorded String member is REFUSED, not passed to the ldfld below, and unlike
            // the collection and exception tables that is not merely a convention here:
            // System.String has NO public instance fields at all, so a field load on a string
            // receiver cannot be right whatever it names. Falling through would re-create exactly
            // the run-time failure this arm exists to remove.
            if (TryStringMember(fieldAccess.Object?.Type, fieldAccess.FieldName, out var strAccessor))
            {
                WriteLine($"    callvirt instance {strAccessor.Ret} [mscorlib]System.String::{strAccessor.Il}()");
                _currentStack--;
                _currentStack++;
                EmitFieldAccessResult(fieldAccess);
                return;
            }

            // ⛔ Same shape as the collection arm above: an EXCEPTION's members reach here as field
            // accesses and none of them are fields. `ex.Message` emitted
            // `ldfld string [mscorlib]System.Exception::Message`, which assembles — ilasm does not
            // resolve member references — and dies at run time with MissingFieldException. Reading
            // the exception is the main thing a Catch block does, so the accessor call is required
            // for Try/Catch to be usable at all.
            if (TryExceptionMember(fieldAccess.Object?.Type, fieldAccess.FieldName, out var exToken, out var exAccessor))
            {
                WriteLine($"    callvirt instance string {exToken}::{exAccessor}()");
                _currentStack--;
                _currentStack++;
                EmitFieldAccessResult(fieldAccess);
                return;
            }

            // #192: a DateTime's members are PROPERTIES — see TryDateTimeMember. `this` of a value
            // type's method is a managed pointer, so the value is boxed and unboxed to one, the way
            // Visit(IRInstanceMethodCall) calls a Decimal's method.
            if (TryDateTimeMember(fieldAccess.Object?.Type, fieldAccess.FieldName, out var dateAccessor))
            {
                WriteLine($"    box {DateTimeToken}");
                WriteLine($"    unbox {DateTimeToken}");
                WriteLine($"    call instance {dateAccessor.Ret} {DateTimeToken}::{dateAccessor.Il}()");
                EmitFieldAccessResult(fieldAccess, new TypeInfo("Integer", TypeKind.Primitive));
                return;
            }

            // Load field value from object
            var fieldType = IlTypeSpec(fieldAccess.Type);
            var className = DeclaringFieldToken(fieldAccess.Object?.Type, fieldAccess.FieldName);
            var fieldName = SanitizeName(fieldAccess.FieldName);

            WriteLine($"    ldfld {fieldType} {className}::{fieldName}");
            _currentStack--; // Pop object reference
            _currentStack++; // Push field value

            EmitFieldAccessResult(fieldAccess);
        }

        /// <summary>
        /// Parks the value a field access (or the property call that stands in for one) left on
        /// the stack. Shared so the collection-property arm cannot drift from the field arm —
        /// both push exactly one value and both have to store it the same way.
        /// </summary>
        private void EmitFieldAccessResult(IRFieldAccess fieldAccess, TypeInfo stackType = null)
        {
            if (string.IsNullOrEmpty(fieldAccess.Name)) return;

            // What was pushed: the DECLARED type where an arm read it from a declaration (a Shared
            // field, a class property), else the access's own type.
            EmitStoreResult(fieldAccess, stackType ?? fieldAccess.Type);
        }

        public override void Visit(IRFieldStore fieldStore)
        {
            // The write half of the `Shared` field case — see Visit(IRFieldAccess). `stsfld` takes
            // the value alone, with no object reference under it, so unlike the instance `stfld`
            // path this needs no scratch slot to get the operands in the right order.
            if (TryResolveStaticField(fieldStore.Object, fieldStore.FieldName, out var storeOwner,
                    out var storeField, out var storeViaInstance))
            {
                if (storeViaInstance)
                {
                    EmitLoadValue(fieldStore.Object);
                    WriteLine("    pop");
                    _currentStack--;
                }

                EmitLoadValue(fieldStore.Value);
                EmitCoerceToSlot(fieldStore.Value?.Type, IlTypeSpec(storeField.Type));
                WriteLine($"    stsfld {IlTypeSpec(storeField.Type)} {SanitizeName(storeOwner.Name)}::{SanitizeName(storeField.Name)}");
                _currentStack--;
                return;
            }

            // The write half of the property case — see Visit(IRFieldAccess).
            if (TryResolveProperty(fieldStore.Object, fieldStore.FieldName,
                    out var storePropOwner, out var storeProp, out var storePropViaInstance))
            {
                if (storeProp.IsStatic)
                {
                    if (storePropViaInstance)
                    {
                        EmitLoadValue(fieldStore.Object);
                        WriteLine("    pop");
                        _currentStack--;
                    }
                }
                else if (storePropOwner.IsStruct)
                {
                    EmitStructMemberReceiver(fieldStore.Object);   // #230
                }
                else
                {
                    EmitLoadValue(fieldStore.Object);
                }

                EmitLoadValue(fieldStore.Value);

                // ⛔ `b.Tag = 5` into a class's Object property (task #177): the setter takes
                // `object`, and the raw int32 was an InvalidProgramException. #175's interface arm
                // below already boxed; both now ask the same helper.
                EmitCoerceToSlot(fieldStore.Value?.Type, IlTypeSpec(storeProp.Type));
                EmitPropertySet(storePropOwner, storeProp);
                return;
            }

            // The write half of the interface property case.
            if (TryResolveInterfaceProperty(fieldStore.Object, fieldStore.FieldName,
                    out var storeIface, out var storeIfaceProp))
            {
                EmitLoadValue(fieldStore.Object);
                EmitLoadValue(fieldStore.Value);
                EmitInterfacePropertySet(storeIface, storeIfaceProp, fieldStore.Value?.Type);
                return;
            }

            // Load object reference — or, for a Structure, the ADDRESS of the variable (#192).
            EmitFieldStoreReceiver(fieldStore.Object);

            // Load value to store
            EmitLoadValue(fieldStore.Value);

            // Store value to field — fitted to the field's DECLARED type (task #177): `b.O = 3.5`
            // into `Public O As Object` wrote a raw float64 with `stfld object`.
            var fieldType = IlTypeSpec(
                DeclaredFieldType(fieldStore.Object?.Type, fieldStore.FieldName) ?? fieldStore.Value?.Type);
            EmitCoerceToSlot(fieldStore.Value?.Type, fieldType);
            var className = fieldStore.Object?.Type?.Name != null
                ? DeclaringFieldToken(fieldStore.Object.Type, fieldStore.FieldName)
                : "object";
            var fieldName = SanitizeName(fieldStore.FieldName);

            WriteLine($"    stfld {fieldType} {className}::{fieldName}");

            // Update stack: pop object + value
            _currentStack -= 2;
        }

        /// <summary>
        /// ⭐ #192: the receiver of an instance-field WRITE. A class receiver is its reference, as
        /// always. A Structure receiver must be the ADDRESS of the storage the write lands in:
        /// <c>stfld</c> takes an object reference or a managed pointer, never a value, and VB writes
        /// <c>p.X = 3</c> into <c>p</c> itself. Walked the way the IR spells such a place:
        /// <list type="bullet">
        /// <item>a named variable — the ByRef ladder (<see cref="TryResolveByRefTarget"/>): a local
        /// (<c>ldloca</c>), a parameter (<c>ldarga</c>, or the pointer a ByRef one already holds), a
        /// field of <c>Me</c> (<c>ldflda</c>), a Shared field or module global (<c>ldsflda</c>);</item>
        /// <item><c>h.P.X = 3</c> — a field ACCESS of Structure type: the address of that field
        /// (<c>ldflda</c>) on its own receiver, recursively;</item>
        /// <item><c>a(1).X = 5</c> — a load through an element address: that address.</item>
        /// </list>
        /// <para>⛔ Anything else is REFUSED. The alternative — writing into a copy — assembles, runs
        /// and drops the write, which is the silent wrong answer this backend refuses elsewhere (VB
        /// refuses a write to a value, BC30068).</para>
        /// </summary>
        private void EmitFieldStoreReceiver(IRValue receiver)
        {
            if (receiver?.Type?.Name == null || !IsUserValueType(receiver.Type.Name) || receiver.Type.Kind == TypeKind.Array)
            {
                EmitLoadValue(receiver);
                return;
            }

            if (!TryEmitStructAddress(receiver))
                throw new ForeignFeatureException(
                    $"MSIL: a field of Structure '{receiver.Type.Name}' is written through a value that is "
                    + "not a variable, a field or an array element, so there is no storage to write it into. "
                    + "Writing into a copy would assemble, run and drop the write.");
        }

        /// <summary>Pushes the address of the Structure storage <paramref name="place"/> names, or
        /// returns false, having emitted nothing. See <see cref="EmitFieldStoreReceiver"/>.</summary>
        private bool TryEmitStructAddress(IRValue place)
        {
            // #230: `Me` inside a Structure's own member — its slot already holds the pointer.
            if (place is IRVariable { Name: { } self } && IsSelfReference(self)
                && _currentMethodIsInstance && _currentClassOwner is { IsStruct: true })
            {
                EmitLdarg(0);
                _currentStack++;
                return true;
            }

            if (place is IRVariable { Name: { } name } && TryResolveByRefTarget(name, out var target))
            {
                EmitByRefTarget(target);
                return true;
            }

            if (place is IRLoad { Address: IRGetElementPtr elementAddress })
            {
                EmitLoadValue(elementAddress);
                return true;
            }

            if (place is IRFieldAccess { Object: { } owner } access
                && DeclaredFieldType(owner.Type, access.FieldName) is { } declared
                && IsUserValueType(declared.Name))
            {
                if (owner.Type?.Name != null && IsUserValueType(owner.Type.Name))
                {
                    if (!TryEmitStructAddress(owner)) return false;
                }
                else
                {
                    EmitLoadValue(owner);
                }

                WriteLine($"    ldflda {IlTypeSpec(declared)} {DeclaringFieldToken(owner.Type, access.FieldName)}::{SanitizeName(access.FieldName)}");
                return true;
            }

            return false;
        }

        /// <summary>
        /// ⭐ #230: the receiver of a Structure's OWN member — a method it declares, or a property
        /// accessor. <c>this</c> of a value type's instance member is a MANAGED POINTER, and VB runs
        /// the member on the storage it is reached through: <c>s.Bump()</c> changes <c>s</c>,
        /// <c>o.S.Bump()</c> the field, <c>a(0).Bump()</c> the element, <c>Me</c> stays Me. So the
        /// receiver is that storage's ADDRESS (<see cref="TryEmitStructAddress"/>). A receiver that
        /// is not storage (<c>Make().Bump()</c>, a property's value) is boxed and unboxed into a
        /// pointer to a COPY — VB's own temporary for it, whose change nobody can see.
        ///
        /// <para>⛔ The box/unbox pair alone — what every value-type receiver got before — made
        /// every Structure method act on a copy: <c>s.Bump()</c> left <c>s</c> unchanged.</para>
        /// </summary>
        private void EmitStructMemberReceiver(IRValue receiver)
        {
            if (TryEmitStructAddress(receiver)) return;

            EmitLoadValue(receiver);
            var token = IlTypeToken(receiver.Type);
            WriteLine($"    box {token}");
            WriteLine($"    unbox {token}");
        }

        /// <summary>#230: whether <paramref name="receiverType"/> is a Structure this module declares
        /// with an INSTANCE method named <paramref name="methodName"/> — a call
        /// <see cref="EmitStructMemberReceiver"/> takes the receiver of. Anything a Structure only
        /// inherits (<c>ToString</c>, <c>Equals</c>) keeps the path it always had.</summary>
        private bool DeclaresInstanceMethod(TypeInfo receiverType, string methodName) =>
            receiverType?.Name != null && receiverType.Kind != TypeKind.Array
            && TryFindClass(receiverType.Name, out var cls) && cls.IsStruct
            && (cls.Methods ?? new List<IRMethod>()).Any(m => m != null && !m.IsStatic
                && string.Equals(m.Name, methodName, StringComparison.OrdinalIgnoreCase));

        public override void Visit(IRTupleElement tupleElement)
        {
            // Load tuple value onto stack
            EmitLoadValue(tupleElement.Tuple);

            // Call the Item property getter (Item1, Item2, etc.)
            var tupleType = MapType(tupleElement.Tuple?.Type) ?? "object";
            var elemType = MapType(tupleElement.Type);
            var itemIndex = tupleElement.Index + 1; // 1-based

            WriteLine($"    ldfld {elemType} {tupleType}::Item{itemIndex}");

            // Store to local variable
            var varName = SanitizeName(tupleElement.Name);
            if (!_localIndices.ContainsKey(varName))
            {
                var localIndex = _localCounter++;
                _localIndices[varName] = localIndex;
            }
            WriteLine($"    stloc {_localIndices[varName]}");
        }

        /// <summary>
        /// Emits a <c>Try</c> as real IL exception-handling regions.
        ///
        /// <para>⛔ <b>The previous emitter looked right and protected nothing.</b> It inlined the
        /// try block's non-branch instructions into <c>.try { }</c> and hard-coded
        /// <c>leave EndTry</c>. But a Try body is a graph of BLOCKS, not one block's instruction
        /// list, so only the first block's straight-line instructions ever landed inside the
        /// region — and those same blocks were then emitted AGAIN by
        /// <see cref="GenerateBasicBlock"/> as ordinary labelled blocks, because nothing marked
        /// them handled. The real work therefore ran OUTSIDE the protected region, after a
        /// truncated copy of it had already run inside. A Try around an If printed the right
        /// answer while protecting nothing, which is why it looked like it worked.</para>
        ///
        /// <para>Three further faults are fixed here rather than separately, because they are the
        /// same mistake at different points: <c>FinallyBlock</c> was ignored entirely (leaving
        /// <c>.try { }</c> with NO handler, which ilasm rejects outright); the <c>EndTry</c> label
        /// was a fixed string, so two Try statements in one method emitted it twice; and a catch
        /// type was spelled <c>[mscorlib]System.</c> + the clause's name, which turns a
        /// user-defined exception class into a reference to a BCL type that does not exist.</para>
        ///
        /// <para><b>Shape.</b> IL does not allow <c>catch</c> and <c>finally</c> on one region, so
        /// a Try with both nests: the inner region carries the catches, the outer carries the
        /// finally. That is also what gives the right semantics — a <c>leave</c> out of the inner
        /// region runs the outer finally on its way past.</para>
        /// </summary>
        public override void Visit(IRTryCatch tryCatch)
        {
            if (tryCatch.TryBlock == null || tryCatch.EndBlock == null)
            {
                throw new ForeignFeatureException(
                    "MSIL: a Try with no body block or no continuation block cannot be lowered. "
                    + "IRBuilder always creates both, so this is an emitter invariant failure.");
            }

            var endLabel = SanitizeLabel(tryCatch.EndBlock.Name);

            // A region stops at the blocks that belong to the OTHER arms of the same Try. Without
            // these bounds the walk from the try body would wander into the catch and finally
            // blocks and emit them inside the protected region.
            var boundaries = new HashSet<BasicBlock> { tryCatch.EndBlock };
            foreach (var clause in tryCatch.CatchClauses)
            {
                if (clause.Block != null) boundaries.Add(clause.Block);
            }
            if (tryCatch.FinallyBlock != null) boundaries.Add(tryCatch.FinallyBlock);

            var hasCatch = tryCatch.CatchClauses.Count > 0;
            var hasFinally = tryCatch.FinallyBlock != null;

            if (!hasCatch && !hasFinally)
            {
                // A Try with neither arm protects nothing; emit the body as ordinary blocks rather
                // than an empty region, which would not assemble.
                EmitRegionBody(tryCatch.TryBlock, boundaries, endLabel, inRegion: false, isFinally: false);
                return;
            }

            if (hasFinally && hasCatch)
            {
                WriteLine("    .try");
                WriteLine("    {");
                EmitTryAndCatches(tryCatch, boundaries, endLabel);
                // Unreachable in practice — every arm above ends in `leave` — but a protected
                // block may not fall out of its own end, so give it an explicit exit.
                WriteLine($"    leave {endLabel}");
                WriteLine("    }");
                EmitFinallyHandler(tryCatch, boundaries, endLabel);
                return;
            }

            if (hasFinally)
            {
                WriteLine("    .try");
                WriteLine("    {");
                EmitRegionBody(tryCatch.TryBlock, boundaries, endLabel, inRegion: true, isFinally: false);
                WriteLine("    }");
                EmitFinallyHandler(tryCatch, boundaries, endLabel);
                return;
            }

            EmitTryAndCatches(tryCatch, boundaries, endLabel);
        }

        /// <summary>The <c>.try { } catch { }</c> pair, used alone or nested inside a finally's try.</summary>
        private void EmitTryAndCatches(IRTryCatch tryCatch, HashSet<BasicBlock> boundaries, string endLabel)
        {
            WriteLine("    .try");
            WriteLine("    {");
            EmitRegionBody(tryCatch.TryBlock, boundaries, endLabel, inRegion: true, isFinally: false);
            WriteLine("    }");

            foreach (var clause in tryCatch.CatchClauses)
            {
                WriteLine($"    catch {CatchTypeToken(clause)}");
                WriteLine("    {");
                EmitCatchBinding(clause);
                EmitRegionBody(clause.Block, boundaries, endLabel, inRegion: true, isFinally: false, isCatch: true);
                WriteLine("    }");
            }
        }

        private void EmitFinallyHandler(IRTryCatch tryCatch, HashSet<BasicBlock> boundaries, string endLabel)
        {
            WriteLine("    finally");
            WriteLine("    {");
            EmitRegionBody(tryCatch.FinallyBlock, boundaries, endLabel, inRegion: true, isFinally: true);
            WriteLine("    }");
        }

        /// <summary>
        /// A catch handler is entered with the exception already on the stack. Bind it to the
        /// clause's variable, or drop it — leaving it would unbalance every instruction after.
        /// </summary>
        private void EmitCatchBinding(IRCatchClause clause)
        {
            if (string.IsNullOrEmpty(clause.VariableName))
            {
                WriteLine("    pop");
                return;
            }

            // ⚠ The RAW name, matching the key AllocateExceptionHandlingLocals reserves under.
            // `_localIndices` is a lookup table for the IR's names; the quoted form is only ever
            // printed.
            var name = clause.VariableName;
            if (!_localIndices.TryGetValue(name, out var index))
            {
                throw new ForeignFeatureException(
                    $"MSIL: the catch variable '{clause.VariableName}' has no local slot. "
                    + "AllocateExceptionHandlingLocals reserves one for every catch clause before "
                    + ".locals init is written; emitting a store to an unreserved slot is what "
                    + "produced InvalidProgramException here before.");
            }

            _currentStack++;   // the runtime pushed the exception
            EmitStloc(index);
        }

        /// <summary>
        /// Emits every block of one region, in walk order, marking them handled so
        /// <see cref="GenerateBasicBlock"/> does not write them a second time.
        ///
        /// <para>The region's own branches are rewritten by the control-flow visitors, which read
        /// the state set here — see <see cref="EmitRegionAwareBranch"/>. State is saved and
        /// restored rather than assigned, so a Try nested inside a Try classifies its edges
        /// against the INNER region while it is being emitted and the outer one afterwards.</para>
        /// </summary>
        private void EmitRegionBody(
            BasicBlock entry, HashSet<BasicBlock> boundaries, string leaveTarget, bool inRegion,
            bool isFinally, bool isCatch = false)
        {
            var blocks = CollectRegionBlocks(entry, boundaries, stopAtOuterLoopExits: true);

            var previousBlocks = _regionBlocks;
            var previousIsFinally = _regionIsFinally;
            var previousIsCatch = _regionIsCatch;
            var previousLeaveTarget = _regionLeaveTarget;

            _regionBlocks = inRegion ? new HashSet<BasicBlock>(blocks) : null;
            _regionIsFinally = isFinally;
            _regionIsCatch = isCatch;
            _regionLeaveTarget = leaveTarget;

            foreach (var block in blocks)
            {
                // A For Each inside this region writes its own body blocks when its instruction
                // is visited. They are collected here as ordinary CFG successors, so without this
                // they would be written a second time — "Duplicate label", the same failure a
                // nested Try's arms produce. Marked as each block is taken, and the walk order is
                // depth-first from the entry, so the loop's own block is always seen first.
                if (!_consumedBlocks.Add(block)) continue;
                _visitedBlocks?.Add(block);
                WriteLine($"  {SanitizeLabel(block.Name)}:");

                foreach (var instruction in block.Instructions)
                {
                    instruction.Accept(this);
                }

                // An IR block with no terminator falls through to the next block in source order.
                // Inside a region that is not expressible, so make the exit explicit.
                if (!block.IsTerminated())
                {
                    if (isFinally) WriteLine("    endfinally");
                    else if (inRegion) WriteLine($"    leave {leaveTarget}");
                    else WriteLine($"    br {leaveTarget}");
                }
            }

            _regionBlocks = previousBlocks;
            _regionIsFinally = previousIsFinally;
            _regionIsCatch = previousIsCatch;
            _regionLeaveTarget = previousLeaveTarget;
        }

        /// <summary>
        /// The blocks reachable from <paramref name="entry"/> without passing through a boundary —
        /// that is, one arm of a Try. Depth-first from the entry so the emitted order matches the
        /// order <see cref="GenerateBasicBlock"/> would have used.
        /// </summary>
        /// <param name="stopAtOuterLoopExits">
        /// ⛔ For a Try arm (#226, ADR-0014 A1): an <c>Exit For/Do/While</c> inside the arm leaves the
        /// Try when the loop it exits ENCLOSES the Try, and the walk must not follow it — or the loop's
        /// end block, and everything after the loop, is collected INTO the protected region and
        /// written inside <c>.try { }</c>: measured, <c>For … Try … If i = 2 Then Exit For … Finally …</c>
        /// died with InvalidProgramException. Not followed, the exit is a branch out of the region,
        /// which <see cref="EmitRegionAwareBranch"/> spells <c>leave</c>. An exit is inside the body
        /// of the loop it leaves, so for a loop nested INSIDE the arm its body block has already been
        /// walked, and its exit is followed as before (ADR-0014's <see cref="IRLoops.BodyRegion"/>
        /// uses the same rule). A For Each body's own walk stops at them too.
        /// </param>
        /// <param name="excludedExits">Collects the exits <paramref name="stopAtOuterLoopExits"/>
        /// left unfollowed (see <see cref="ExcludedExits"/>).</param>
        private List<BasicBlock> CollectRegionBlocks(BasicBlock entry, HashSet<BasicBlock> boundaries,
            bool stopAtOuterLoopExits = false, List<BasicBlock> excludedExits = null)
        {
            var ordered = new List<BasicBlock>();
            var seen = new HashSet<BasicBlock>();
            Dictionary<BasicBlock, IRLoop> loopByEnd = null, loopByContinue = null;
            if (stopAtOuterLoopExits && entry?.ParentFunction != null)
            {
                var loops = IRLoops.Of(entry.ParentFunction);
                loopByEnd = IRLoops.ByEnd(loops);
                loopByContinue = IRLoops.ByContinue(loops);
            }

            // An Exit or a Continue of a loop whose body this walk has not reached leaves the region.
            // ⛔ A Continue followed instead goes round the loop and back to the Try being collected:
            // ExcludedExits then recurses on itself until the compiler overflows its stack.
            bool LeavesThisArm(BasicBlock target) =>
                loopByEnd != null
                && ((loopByEnd.TryGetValue(target, out var exited) && !seen.Contains(exited.Body))
                    || (loopByContinue.TryGetValue(target, out var continued) && !seen.Contains(continued.Body)));

            // The ENTRY is exempt from the boundary test. Every arm's own entry block is in the
            // boundary set — that is what stops the try body walking into the catch — so testing
            // it would make each handler collect zero blocks and emit an empty region, leaving its
            // real body to be written outside the handler by GenerateBasicBlock.
            void Walk(BasicBlock block, bool isEntry)
            {
                if (block == null) return;
                if (!isEntry && boundaries.Contains(block)) return;
                if (!seen.Add(block)) return;
                ordered.Add(block);

                // A NESTED Try owns its own arms: its Visit(IRTryCatch) emits them inside its own
                // region when this block's instructions are walked. They are reachable from here
                // as ordinary CFG successors, so without this they would also be collected into
                // the enclosing region and written a second time — ilasm rejects the file with
                // "Duplicate label". Its continuation block is NOT skipped: that is where the
                // enclosing region resumes.
                var nestedArms = new HashSet<BasicBlock>();
                foreach (var nested in block.Instructions.OfType<IRTryCatch>())
                {
                    if (nested.TryBlock != null) nestedArms.Add(nested.TryBlock);
                    foreach (var clause in nested.CatchClauses)
                    {
                        if (clause.Block != null) nestedArms.Add(clause.Block);
                    }
                    if (nested.FinallyBlock != null) nestedArms.Add(nested.FinallyBlock);
                }

                var exit = block.GetTerminator() as IRBranch;
                foreach (var successor in block.Successors)
                {
                    if (nestedArms.Contains(successor)) continue;
                    if (exit != null && (exit.IsLoopExit || exit.IsLoopContinue)
                        && ReferenceEquals(exit.Target, successor) && LeavesThisArm(successor))
                    {
                        excludedExits?.Add(successor);
                        continue;
                    }
                    Walk(successor, isEntry: false);
                }

                // A nested Try's arms are its own, but where an Exit inside them LEAVES them it lands
                // out here — and nothing else may reach that block (the end of a condition-less
                // `Do … Loop` is reached only by its exits). Walked from here, unless it leaves this
                // arm too, in which case it is this arm's exit to report.
                foreach (var nested in block.Instructions.OfType<IRTryCatch>())
                    foreach (var escaped in ExcludedExits(nested))
                    {
                        if (boundaries.Contains(escaped)) continue;
                        if (LeavesThisArm(escaped))
                        {
                            excludedExits?.Add(escaped);
                            continue;
                        }
                        Walk(escaped, isEntry: false);
                    }
            }

            Walk(entry, isEntry: true);
            return ordered;
        }

        /// <summary>
        /// #226 / ADR-0014 A1: the blocks an <c>Exit</c> inside <paramref name="tryCatch"/>'s arms
        /// reaches OUTSIDE it — the end of a loop that encloses the Try. The arms' own walk leaves
        /// them out (they are a <c>leave</c>), so the walk that emits the block holding the Try has to
        /// reach them instead: <see cref="GenerateBasicBlock"/> and <see cref="CollectRegionBlocks"/>
        /// both do. Empty for a Try with no such exit, which is every Try before #172 could compile.
        /// </summary>
        private List<BasicBlock> ExcludedExits(IRTryCatch tryCatch)
        {
            var excluded = new List<BasicBlock>();
            if (tryCatch?.TryBlock == null) return excluded;
            var boundaries = new HashSet<BasicBlock>();
            if (tryCatch.EndBlock != null) boundaries.Add(tryCatch.EndBlock);
            foreach (var clause in tryCatch.CatchClauses) if (clause.Block != null) boundaries.Add(clause.Block);
            if (tryCatch.FinallyBlock != null) boundaries.Add(tryCatch.FinallyBlock);

            CollectRegionBlocks(tryCatch.TryBlock, boundaries, stopAtOuterLoopExits: true, excludedExits: excluded);
            foreach (var clause in tryCatch.CatchClauses)
                if (clause.Block != null)
                    CollectRegionBlocks(clause.Block, boundaries, stopAtOuterLoopExits: true, excludedExits: excluded);
            if (tryCatch.FinallyBlock != null)
                CollectRegionBlocks(tryCatch.FinallyBlock, boundaries, stopAtOuterLoopExits: true, excludedExits: excluded);
            return excluded.Distinct().Where(b => !boundaries.Contains(b)).ToList();
        }

        /// <summary>The same for a For Each: where an <c>Exit</c> or <c>Continue</c> in its body goes
        /// when it names a loop that encloses this one.</summary>
        private List<BasicBlock> ExcludedExits(IRForEach forEach)
        {
            var excluded = new List<BasicBlock>();
            if (forEach?.BodyBlock != null)
                CollectRegionBlocks(forEach.BodyBlock, new HashSet<BasicBlock> { forEach.EndBlock },
                    stopAtOuterLoopExits: true, excludedExits: excluded);
            return excluded;
        }

        /// <summary>
        /// The IL type token naming what a <c>Catch</c> clause catches.
        ///
        /// <para>⛔ Not <c>"[mscorlib]System." + name</c>, which is what this used to be. That is
        /// right only by coincidence for the BCL names and turns <c>Catch e As MyError</c> into a
        /// reference to <c>[mscorlib]System.MyError</c> — a type that does not exist, so the
        /// assembly fails to build or fails at load. The recognized .NET names come from
        /// <see cref="CppExceptionTypes"/>, the single place this repo records them, so MSIL and
        /// C++ cannot disagree about which names are .NET exceptions.</para>
        /// </summary>
        private string CatchTypeToken(IRCatchClause clause)
        {
            var name = clause.ExceptionType?.Name;
            if (string.IsNullOrEmpty(name)) return "[mscorlib]System.Exception";

            // The analyzer resolved a .NET exception outside the known set (e.g. System.IO.*).
            if (!string.IsNullOrEmpty(clause.NetExceptionFullName))
                return "[mscorlib]" + clause.NetExceptionFullName;

            if (CppExceptionTypes.TryGetNetFullName(name, out var fullName))
                return "[mscorlib]" + fullName;

            // A user-defined exception class compiled into this same assembly.
            if (_module?.Classes != null && _module.Classes.ContainsKey(name))
                return SanitizeName(name);

            throw new ForeignFeatureException(
                $"MSIL: the Catch type '{name}' is neither one of the recognized .NET exception "
                + "names nor a class defined in this compilation, so there is no type token to "
                + "emit for it. Emitting a guessed '[mscorlib]System." + name + "' produces a "
                + "reference to a type that does not exist, which fails at assembly or load time "
                + "rather than saying so here.");
        }

        public override void Visit(IRInlineCode inlineCode)
        {
            if (inlineCode.Language.ToLower() == "msil")
            {
                // Emit the MSIL code directly
                WriteLine("        // Inline MSIL code");
                foreach (var line in inlineCode.Code.Split('\n'))
                {
                    WriteLine($"        {line.TrimEnd()}");
                }
            }
            else
            {
                // For non-MSIL inline code, emit a comment indicating it's not supported
                WriteLine($"        // WARNING: Inline {inlineCode.Language} code not supported in MSIL backend");
                WriteLine($"        // Original code ({inlineCode.Code.Length} chars) was skipped");
            }
        }

        /// <summary>
        /// A <c>For Each</c> in IL: an enumerator parked in a slot, <c>MoveNext</c> at the head,
        /// <c>get_Current</c> into the loop variable's slot, and the body emitted ONCE with its
        /// end-of-iteration branch pointed back at the head.
        ///
        /// <para>⛔ <b>Measured before, on <c>For Each n In l</c> over a
        /// <c>List(Of Integer)</c></b> — InvalidProgramException, from THREE defects at once:
        /// the enumerator's <c>stloc.s 0</c> overwrote the list's own local; the loop variable had
        /// no slot anywhere, so <c>total = total + n</c> emitted <c>ldloc.1</c>,
        /// <c>// WARNING: Unknown local 'n'</c>, <c>add</c> — an <c>add</c> with ONE operand; and
        /// the whole body was then emitted a SECOND time as the labelled block
        /// <c>foreach0body:</c>, because <c>ControlFlowGraph.Build</c> wires the body in as a CFG
        /// successor and <see cref="GenerateBasicBlock"/> walks successors.</para>
        ///
        /// <para><b>The non-generic enumerator, deliberately.</b>
        /// <c>IEnumerable::GetEnumerator</c> / <c>IEnumerator::MoveNext</c> /
        /// <c>IEnumerator::get_Current</c> is the ONE spelling that serves every receiver this
        /// backend can name — <c>List`1</c>, <c>Dictionary`2</c>, a vector array and
        /// <c>String</c> all implement it — where <c>IEnumerable`1&lt;T&gt;</c> would need the
        /// element type to be recoverable from the receiver, which it is not for an array or a
        /// string. The cost is one <c>unbox.any</c> per iteration, which is also what makes the
        /// element type explicit in the IL instead of inferred.</para>
        ///
        /// <para>⚠ <b>The enumerator is NOT disposed.</b> A C# <c>foreach</c> wraps the loop in
        /// <c>try/finally</c> and calls <c>IDisposable::Dispose</c>; this does not. No collection
        /// this backend can name has a disposal-sensitive enumerator, and adding a protected
        /// region around every loop would put every <c>Return</c> inside one — the lowering
        /// <c>Visit(IRReturn)</c> documents as the expensive path. Revisit when an iterator
        /// method (<c>Yield</c>) becomes reachable here, where it would matter.</para>
        ///
        /// <para>⚠ <b><c>Exit For</c> and <c>Continue For</c> are indistinguishable in the IR</b>
        /// and both arrive as a branch to the continuation block, so both lower to "next
        /// iteration". That is an IRBuilder fact, not an MSIL one — <c>LoopContext(endBlock,
        /// endBlock)</c> gives break and continue the same target — and the other backends divide
        /// the same way: C++ and JavaScript also run <c>Exit For</c> as a continue, and C# runs it
        /// as nothing at all. Fixing it means giving the node a break target, which every backend
        /// reads.</para>
        /// </summary>
        public override void Visit(IRForEach forEach)
        {
            if (forEach.BodyBlock == null || forEach.EndBlock == null)
            {
                throw new ForeignFeatureException(
                    "MSIL: a For Each with no body block or no continuation block cannot be "
                    + "lowered. IRBuilder always creates both, so this is an emitter invariant "
                    + "failure.");
            }

            if (!_foreachSlots.TryGetValue(forEach, out var slots))
            {
                throw new ForeignFeatureException(
                    "MSIL: this For Each has no reserved local slots. AllocateForEachLocals "
                    + "reserves the loop variable and the enumerator for every loop in the "
                    + "function before .locals init is written; taking a slot during emission is "
                    + "what made the enumerator overwrite the collection's own local here before.");
            }

            var loopHead = $"foreach_next_{_labelCounter}";
            var loopExit = $"foreach_done_{_labelCounter}";
            _labelCounter++;

            WriteLine($"    // ForEach loop: {SanitizeName(forEach.VariableName)} in {GetValueName(forEach.Collection)}");

            EmitLoadValue(forEach.Collection);
            WriteLine("    callvirt instance class [mscorlib]System.Collections.IEnumerator "
                      + "[mscorlib]System.Collections.IEnumerable::GetEnumerator()");
            EmitStloc(slots.EnumIndex);
            _currentStack--;

            WriteLine($"  {loopHead}:");
            EmitLdloc(slots.EnumIndex);
            _currentStack++;
            WriteLine("    callvirt instance bool [mscorlib]System.Collections.IEnumerator::MoveNext()");
            WriteLine($"    brfalse {loopExit}");
            _currentStack--;

            EmitLdloc(slots.EnumIndex);
            _currentStack++;
            WriteLine("    callvirt instance object [mscorlib]System.Collections.IEnumerator::get_Current()");

            // ⛔ IlTypeToken, not MapType: `unbox.any` takes a TOKEN, so `[mscorlib]System.Int32`
            // and never `class`-prefixed — except a generic instantiation, which a token can only
            // name as `class …Func`1<int32>` (#225). One instruction covers both halves — ECMA-335 III.4.33
            // makes `unbox.any` on a reference type behave exactly as `castclass` — so the
            // element type does not have to be classified here to be handled correctly.
            var elementToken = IlTypeToken(forEach.ElementType);
            if (elementToken != "[mscorlib]System.Object")
            {
                WriteLine($"    unbox.any {elementToken}");
            }

            EmitStloc(slots.VarIndex);
            _currentStack--;

            // ⚠ No `br {loopHead}` here. EmitForEachBody gives EVERY block it writes a transfer —
            // its own terminator, or an explicit branch to the head when it has none — so a
            // branch appended after the body is unreachable in every shape. The first version
            // emitted one and the generated IL showed it: `br foreach_next_1` twice in a row.
            EmitForEachBody(forEach, slots.VarIndex, loopHead);

            WriteLine($"  {loopExit}:");

            // The continuation, spelled the way the enclosing region allows. EmitForEachBody has
            // already dropped this loop's redirect, so this is the real exit rather than another
            // iteration — which is exactly why the branch is emitted here and not inside it.
            EmitRegionAwareBranch(forEach.EndBlock);
        }

        /// <summary>
        /// Emits every block of one <c>For Each</c> body, ONCE, with the loop variable's name
        /// bound to its slot and the end-of-iteration edge redirected to the loop head.
        ///
        /// <para>Both bindings are saved and restored rather than assigned, which is what makes
        /// nesting work: the inner loop's variable and its continuation are in scope only while
        /// the inner body is being written, and the outer loop's come back afterwards. It is also
        /// what SCOPES the loop variable — after <c>Next</c> the name resolves to whatever it
        /// meant before, as it does in every other backend's emitted loop header.</para>
        ///
        /// <para>The body region stops at the continuation block, and a nested loop's body blocks
        /// are reached as ordinary CFG successors from here — they are collected into this list
        /// and then skipped, because the nested <c>Visit(IRForEach)</c> has already written them
        /// by the time the list reaches them.</para>
        /// </summary>
        private void EmitForEachBody(IRForEach forEach, int varIndex, string loopHead)
        {
            // An Exit or Continue of a loop that encloses this one is not followed: its target is
            // that loop's text (ExcludedExits).
            var blocks = CollectRegionBlocks(
                forEach.BodyBlock, new HashSet<BasicBlock> { forEach.EndBlock }, stopAtOuterLoopExits: true);

            var hadName = _localIndices.TryGetValue(forEach.VariableName, out var previousIndex);
            _localIndices[forEach.VariableName] = varIndex;

            var hadRedirect = _foreachContinueLabels.TryGetValue(forEach.EndBlock, out var previousHead);
            _foreachContinueLabels[forEach.EndBlock] = loopHead;
            _foreachRegions[forEach.EndBlock] = _regionBlocks;

            foreach (var block in blocks)
            {
                if (!_consumedBlocks.Add(block)) continue;
                _visitedBlocks?.Add(block);
                WriteLine($"  {SanitizeLabel(block.Name)}:");

                foreach (var instruction in block.Instructions)
                {
                    instruction.Accept(this);
                }

                // An IR block with no terminator falls through to the next block in source order.
                // Inside a loop that is not expressible — the block emitted after it in this list
                // is not necessarily its successor — so make the exit explicit.
                //
                // ⚠ MEASURED DEAD TODAY, AND KEPT ANYWAY. `IsTerminated` is false only for a block
                // whose last instruction is a STRUCTURED one (a nested For Each, or a Try), because
                // IRBuilder terminates every other block it makes. In both of those cases the
                // structured visitor has already emitted an unconditional transfer, so what this
                // writes is unreachable — visible in the generated IL as
                // `br foreach1end` / `br foreach_next_1` back to back for a nested loop, and as a
                // `br` sitting between a closing `catch { }` and the continuation's label for a Try.
                // The mutant that deletes this line therefore SURVIVES.
                //
                // ⛔ It is kept because the deadness is a property of the OTHER visitors, not of
                // this one: nothing here can check that the last instruction emitted a transfer.
                // If that ever stops holding, control falls into this loop's own `loopExit:` label
                // and the loop ends after one iteration — a clean run with a wrong answer, which is
                // the failure class this whole family exists to close. An unreachable `br` costs two
                // bytes; the alternative costs correctness silently.
                if (!block.IsTerminated())
                {
                    WriteLine($"    br {loopHead}");
                }
            }

            if (hadRedirect) _foreachContinueLabels[forEach.EndBlock] = previousHead;
            else _foreachContinueLabels.Remove(forEach.EndBlock);

            if (hadName) _localIndices[forEach.VariableName] = previousIndex;
            else _localIndices.Remove(forEach.VariableName);
        }

        public override void Visit(IRIndexerAccess indexer)
        {
            // MSIL indexer access - load collection, index, then call get_Item
            var resultType = MapType(indexer.Type);

            // Load collection
            EmitLoadValue(indexer.Collection);

            // Load indices — each fitted to the key slot it fills (task #177), which needs the
            // receiver's signature first; the lookup emits nothing.
            var isCollection = TryCollectionMember(indexer.Collection?.Type, "get_Item", out var collToken, out var collSig);
            EmitArgumentsIntoSlots(indexer.Indices,
                isCollection ? ClosedCollectionParams(indexer.Collection?.Type, collSig) : null);

            // Call the indexer on the RECEIVER's own type. This used to be hard-coded to
            // IList`1<resultType>, which is wrong for a Dictionary in both positions: it named
            // the VALUE type as the list's element and passed the KEY as an integer index.
            if (isCollection)
            {
                WriteLine($"    callvirt instance {collSig.Ret} class {collToken}::get_Item({collSig.Params})");
            }
            else
            {
                var indexTypes = string.Join(", ", indexer.Indices.Select(i => IlTypeSpec(i.Type)));
                WriteLine($"    callvirt instance {resultType} class [mscorlib]System.Collections.Generic.IList`1<{resultType}>::get_Item({indexTypes})");
            }

            // Update stack
            _currentStack -= indexer.Indices.Count; // Pop indices
            // Collection was already on stack, now replaced with result

            // ⛔ Store the result the way EVERY other visit does. This used to hand itself a
            // fresh slot with `_localCounter++` and register it in _localIndices — allocating a
            // local that GenerateLocalsDeclaration had already handed to something else. The
            // result was a silent miscompile: `PrintLine(l(1))` stored the element over the
            // LIST's own slot and then printed a different, uninitialized local, so the program
            // ran, printed garbage, and corrupted the collection for every later use.
            if (!string.IsNullOrEmpty(indexer.Name))
            {
                EmitStoreResult(indexer, indexer.Type);
                _currentStack--;
            }
        }

        /// <summary>
        /// The WRITE half of <see cref="Visit(IRIndexerAccess)"/> — <c>l(i) = v</c>,
        /// <c>d(k) = v</c>, and the explicit <c>l.Item(i) = v</c> spelling that lowers to the
        /// same node.
        ///
        /// <para>⛔ <b>THIS OVERRIDE DID NOT EXIST.</b>
        /// <see cref="CodeGeneratorBase.Visit(IRIndexerStore)"/> is a <c>virtual { }</c>, so
        /// every indexed write on a collection emitted NOTHING AT ALL — not the call, not the
        /// indices, not even the evaluation of the value — and the program RAN CLEAN and
        /// printed the OLD element. Measured: <c>l(0) = 42</c> on a <c>List(Of Integer)</c>
        /// produced IL containing no <c>set_Item</c> and no <c>ldc.i4 42</c>, and printed
        /// <c>1</c>. On a <c>Dictionary</c> the dropped write turned into a
        /// <c>KeyNotFoundException</c> at the next read of that key.</para>
        ///
        /// <para>⚠ This is the THIRD time a base no-op has silently eaten an instruction on this
        /// backend — <c>IRThrow</c> was the same shape, and
        /// <c>JavaScriptCodeGenerator</c>'s class comment names the hazard by name. The two are
        /// the ONLY <c>virtual</c> visitors on <see cref="CodeGeneratorBase"/>; every other
        /// <c>Visit</c> is <c>abstract</c>, so no third instruction can be lost this way without
        /// someone first adding another <c>virtual { }</c>. An array element write was never
        /// affected: <c>a(i) = v</c> is <c>IRArrayStore</c>, which IS abstract.</para>
        ///
        /// <para><b>Operand order is the whole of the lowering.</b> <c>set_Item</c> is an
        /// ordinary instance call, so IL wants the receiver, then every index, then the value,
        /// and the signature comes from the RECEIVER's own type — exactly as on the read side
        /// and through the same table. <c>List`1&lt;T&gt;::set_Item(int32, !0)</c> indexes by an
        /// integer and takes a generic element; <c>Dictionary`2&lt;K,V&gt;::set_Item(!0, !1)</c>
        /// takes both from the instantiation. Spelling either as the other is a call that
        /// assembles and then dies at run time, which is why neither is inferred here.</para>
        ///
        /// <para><b>Insert-or-update falls out, it is not special-cased.</b>
        /// <c>Dictionary::set_Item</c> ADDS a key that is not present — that is what .NET means
        /// by <c>d(k) = v</c> and what C#, C++ and JavaScript all do — whereas <c>Add</c> would
        /// throw. Calling the accessor the receiver actually declares gets this right with no
        /// per-collection arm.</para>
        ///
        /// <para>A collection whose <c>set_Item</c> is outside the table — a <c>HashSet</c>, a
        /// <c>Queue</c>, a <c>Stack</c> — is REFUSED by <see cref="TryCollectionMember"/> with
        /// the ordinary BasicLang diagnostic rather than guessed at, per
        /// <see cref="CollectionMembers"/>.</para>
        /// </summary>
        public override void Visit(IRIndexerStore indexerStore)
        {
            // Receiver, then indices, then value — the argument order of the accessor.
            EmitLoadValue(indexerStore.Collection);

            // Every index and the value are arguments of set_Item, each fitted to the slot it
            // fills (task #177): `d("k") = 5` into a `Dictionary(Of String, Object)` passes the 5
            // as `!1`, which is `object`. The lookup emits nothing, so it can come first.
            var isCollection = TryCollectionMember(indexerStore.Collection?.Type, "set_Item", out var collToken, out var collSig);
            var setterArguments = new List<IRValue>(indexerStore.Indices) { indexerStore.Value };
            EmitArgumentsIntoSlots(setterArguments,
                isCollection ? ClosedCollectionParams(indexerStore.Collection?.Type, collSig) : null);

            if (isCollection)
            {
                // ⚠ The IL NAME comes from the table too, not from the string that was looked
                // up. Re-spelling it here made `CollectionMember.Il` dead on this path: a
                // mutation that changed Dictionary's row to call `Add` — which throws on an
                // existing key instead of updating it — SURVIVED the whole fixture, because
                // nothing read the field. The row is the single authority for all three parts
                // of the signature or for none of them. (The read path above still spells
                // `get_Item` literally; both rows happen to agree, so it emits the same text,
                // but it carries the same latent hazard.)
                WriteLine($"    callvirt instance {collSig.Ret} class {collToken}::{collSig.Il}({collSig.Params})");
            }
            else
            {
                // The receiver is not one of the collections this backend can NAME. The read
                // side has always fallen back to IList`1 here; the write mirrors it rather than
                // inventing a second guess, so the two halves of one indexer cannot disagree
                // about the type they are calling on.
                var elementSpec = IlTypeSpec(indexerStore.Value?.Type);
                var indexTypes = string.Join(", ", indexerStore.Indices.Select(i => IlTypeSpec(i.Type)));
                WriteLine($"    callvirt instance void class [mscorlib]System.Collections.Generic.IList`1<{elementSpec}>::set_Item({indexTypes}, {elementSpec})");
            }

            // Receiver + every index + the value all consumed; set_Item returns void.
            _currentStack -= 2 + indexerStore.Indices.Count;
        }

        #endregion
    }
}
