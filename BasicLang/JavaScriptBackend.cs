using System;
using System.Globalization;
using System.Text;
using BasicLang.Compiler.IR;
using BasicLang.Compiler.SemanticAnalysis;
using BasicLang.Compiler.StdLib;

namespace BasicLang.Compiler.CodeGen.JavaScript
{
    /// <summary>
    /// Emits ES-module JavaScript from BasicLang IR.
    ///
    /// <para><b>Design principle (spec): "lowers cleanly to JS, or is rejected."</b> Only
    /// features with a 1:1 native JS construct are emitted; the emulation tail (ByRef,
    /// method overloading, Long, Char, value Structure, operator overloading, .NET BCL
    /// types) is refused at build time by <c>JsCapabilityChecker</c> with BL70xx codes.
    /// Every open C++ backend bug is a feature that LOOKED supported and was silently
    /// wrong at runtime; a build-time refusal is strictly better than a half
    /// implementation.</para>
    ///
    /// <para><b>Why this implements <see cref="IIRVisitor"/> directly instead of extending
    /// <see cref="CodeGeneratorBase"/>.</b> Two reasons, both load-bearing:</para>
    /// <list type="number">
    /// <item><description>The base class names every SSA temp (<c>t0</c>, <c>t1</c>, ...),
    /// which produces output nobody can read in devtools. Readable output is a
    /// requirement here, not a nicety — it is half of what source maps are for.
    /// <c>ImprovedCSharpCodeGenerator</c> made the same call for the same reason.</description></item>
    /// <item><description>The base class declares <c>Visit(IRThrow)</c> and
    /// <c>Visit(IRIndexerStore)</c> as <c>virtual {}</c> — silent no-ops. That is exactly
    /// how LLVM and MSIL came to silently drop collection indexed writes (see the TODO at
    /// ICodeGenerator.cs). Here every unimplemented visitor THROWS.</description></item>
    /// </list>
    /// </summary>
    public partial class JavaScriptCodeGenerator : ICodeGenerator
    {
        private readonly StringBuilder _output = new StringBuilder();
        private readonly CodeGenOptions _options;

        public string BackendName => "JavaScript";
        public TargetPlatform Target => TargetPlatform.JavaScript;
        public ITypeMapper TypeMapper { get; }

        /// <summary>Generated JavaScript from the last <see cref="Generate"/> call.</summary>
        public string GeneratedCode => _output.ToString();

        public JavaScriptCodeGenerator(CodeGenOptions options = null)
        {
            _options = options ?? new CodeGenOptions();
            TypeMapper = new JavaScriptTypeMapper();
        }

        // ------------------------------------------------------------------
        // Emission state
        // ------------------------------------------------------------------

        private int _indentLevel;

        /// <summary>
        /// How many newlines <see cref="_output"/> currently holds — i.e. the 0-based index of
        /// the line about to be written.
        ///
        /// <para><b>Why a counter rather than counting Line() calls.</b> Line() is NOT 1:1
        /// with output lines: RenderLambda returns a multi-line arrow body which is then
        /// passed through Line() as part of a larger expression. Incrementing by one per call
        /// drifts the moment a program contains a lambda — and every LINQ chain contains
        /// lambdas, so the drift would be normal rather than exotic.</para>
        /// </summary>
        private int _generatedLine;

        private void Line(string text = "")
        {
            if (text.Length == 0) { _output.Append('\n'); _generatedLine++; return; }
            _output.Append(new string(' ', _indentLevel * _options.IndentSize)).Append(text).Append('\n');

            _generatedLine++;
            for (var i = 0; i < text.Length; i++)
                if (text[i] == '\n') _generatedLine++;
        }

        /// <summary>The Source Map v3 document accumulated by the last <see cref="Generate"/> call.</summary>
        public JavaScriptSourceMap SourceMap { get; private set; } = new JavaScriptSourceMap();

        /// <summary>
        /// Per-source-file line offsets introduced by the <c>.mod</c>/<c>.cls</c> implicit
        /// wrappers. See <see cref="RecordMapping"/> for why ignoring these is a bug that
        /// only shows up in the files nobody tests with.
        /// </summary>
        private IReadOnlyDictionary<string, int> _sourceLineOffsets;

        /// <summary>
        /// Maps the statement about to be emitted back to its BasicLang line.
        ///
        /// <para><b>SourceLine == 0 is DROPPED, not mapped to line 0.</b> IROptimizer preserves
        /// SourceLine at exactly one site (its strength-reduction block); every other rewrite
        /// that allocates a fresh node leaves it unset, and nothing back-fills it. A segment
        /// pointing at line 0 sends the debugger to the top of the file, which reads as a
        /// wrong answer rather than as no answer.</para>
        ///
        /// <para><b>The <c>.mod</c>/<c>.cls</c> offset is why this is not a one-liner.</b> Those
        /// files are wrapped in an implicit <c>Module</c>/<c>Class</c> block before parsing,
        /// which shifts every line down by one, and the correction has always lived on
        /// CompilationUnit where no backend can see it. Mapping the raw SourceLine is correct
        /// for <c>.bas</c> and off by exactly one line for every <c>.mod</c> and <c>.cls</c> —
        /// the worst shape of bug, because the obvious test passes.</para>
        /// </summary>
        private void RecordMapping(int sourceLine)
        {
            if (sourceLine <= 0) return;

            var path = _currentFunction?.SourceFilePath;
            if (string.IsNullOrEmpty(path)) return;

            if (_sourceLineOffsets != null && _sourceLineOffsets.TryGetValue(path, out var offset))
                sourceLine -= offset;

            SourceMap.Add(_generatedLine, _indentLevel * _options.IndentSize, path, sourceLine);
        }

        public string Generate(IRModule module)
        {
            if (module == null) throw new ArgumentNullException(nameof(module));

            // Refuse before emitting anything. rejectCollections: false because
            // List/Dictionary DO lower here (Array/Map) — the LLVM/MSIL posture of
            // rejecting them outright would be wrong. ownInlineLanguage "javascript" lets
            // a js{} block through while a cpp{} block is still an error: an inline block
            // this backend cannot emit must fail loudly, not be dropped into a
            // do-nothing program.
            //
            // allowForeignIdentifiers: true is the ONE thing that separates this backend's row in
            // the honesty matrix from C#/LLVM/MSIL. A `::`-qualified name in EXPRESSION position
            // is not a C++ construct here — it is a raw JavaScript identifier, the interop escape
            // hatch (`::console.log(x)`). Turning the flag on hands this backend the obligation
            // the checker gave up: see ForeignName, through which EVERY name-rendering site
            // routes. A `::` TYPE is still refused by the checker, which is why the flag is
            // narrow enough to be safe.
            //
            // allowJsImports: true for the same structural reason and only here — #JsImport is
            // this backend's own directive, and every OTHER backend must refuse it rather than
            // silently drop it. See the mirror-row note on the checker's honesty matrix.
            // allowExternClasses: true because a JS runtime is exactly what an Extern Class
            // declares a type IN. Every other backend must refuse it — see the checker's arm.
            ForeignFeatureChecker.Check(module, "JavaScript", rejectCollections: false,
                ownInlineLanguage: "javascript", allowForeignIdentifiers: true,
                allowJsImports: true, allowExternClasses: true);
            JsCapabilityChecker.Check(module);

            _module = module;
            _output.Clear();
            _indentLevel = 0;
            _generatedLine = 0;
            SourceMap = new JavaScriptSourceMap();
            _sourceLineOffsets = module.SourceLineOffsets;

            // #JsImport specifiers, ahead of everything including the banner: ESM hoists imports
            // anyway, so this is for a human reading the output in devtools.
            //
            // De-duplicated because two files in one project accumulate into ONE combined module,
            // and both may import the same library. ⛔ Keyed on the CLAUSE AND the specifier, not
            // the specifier alone: `{ a } From "./m.js"` and `{ b } From "./m.js"` are two
            // different imports of one module, and collapsing them would silently drop `b`.
            //
            // ⛔ Emitted through Line(), never by appending to _output — Line() is what maintains
            // _generatedLine, and RecordMapping reads it. A direct Append here would silently
            // shift every source-map segment by the number of imports, sending the debugger to
            // the wrong .bas line in exactly the files that use interop.
            var seenImports = new HashSet<string>(StringComparer.Ordinal);
            foreach (var import in module.JsImports ?? new List<JsImportDirective>())
            {
                if (!seenImports.Add(import.DedupeKey)) continue;
                Line(import.ToImportStatement(EscapeJsString));
            }
            if (seenImports.Count > 0) Line();

            // ES module: strict mode is implicit, so no "use strict" prologue.
            if (_options.GenerateComments)
            {
                Line($"// Generated from BasicLang module '{module.Name}' by the JavaScript backend.");
                Line();
            }

            // The exception hierarchy this program needs, BEFORE any user class: a user
            // `class MyError extends Exception` hits the temporal dead zone otherwise.
            EmitExceptionPrelude(module);
            if (UsesDecimal(module)) EmitDecimalPrelude();
            EmitConversionPrelude(module);
            EmitObjectComparisonPrelude(module);
            EmitRemoveHandlerPrelude(module);
            EmitIntegerDivisionPrelude(module);
            EmitElementCheckPrelude(module);
            EmitPrimitiveStaticsPrelude(module);

            // Module-level Dims, also before classes — a static field initialiser may read one.
            EmitGlobals(module);

            // Class and interface member bodies also live in module.Functions, under their
            // UNQUALIFIED name — `Class A.Handle` and `Class B.Handle` are both "Handle".
            // Emitting them here would produce two top-level `function Handle()` declarations
            // and the second would silently win. Class emission is plan task 17; until then
            // they are skipped rather than emitted under a colliding name.
            var memberBodies = module.CollectMemberImplementations();

            // Collected before any emission: a user's own Function Len(...) shadows the
            // builtin, and the decision has to be available at every call site.
            _userFunctionNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in module.Functions)
                if (!string.IsNullOrEmpty(f.Name)) _userFunctionNames.Add(f.Name);

            // Enums are frozen objects of their numeric members. A user enum member access is
            // lowered to a constant where the analyzer knew it; this declaration covers every
            // remaining reference and keeps the emitted name defined.
            var emittedEnums = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var enumDecl in module.Enums.Values)
            {
                var enumName = SanitizeName(enumDecl.Name);
                if (!emittedEnums.Add(enumName)) continue;
                Line($"const {enumName} = Object.freeze({{");
                _indentLevel++;
                foreach (var member in enumDecl.Members)
                    Line($"{SanitizeName(member.Name)}: {member.Value?.ToString() ?? "0"},");
                _indentLevel--;
                Line("});");
                Line();
            }

            // Classes BEFORE free functions: JS class declarations are not hoisted the way
            // function declarations are, so a `new Person()` reached from the entry point
            // would hit the temporal dead zone. Base before derived for the same reason:
            // `class Sq extends Base` ahead of `class Base` is a ReferenceError on load.
            foreach (var irClass in module.ClassesBaseFirst())
            {
                // ⛔ An EXTERN type already exists in the runtime — emit nothing for it.
                //
                // MEASURED before this guard, from a build that reported success:
                //     class Element {
                //         textContent = "";
                //         querySelector(sel) { return null; }
                //     }
                // Two failures in one. The declaration SHADOWS the real DOM Element, and every
                // member gets a SYNTHESIZED stub — so `el.querySelector("p")` answered null
                // instead of reaching the runtime. Member ACCESSES still emit normally; it is
                // only the declaration that must not exist.
                if (irClass.IsExtern) continue;

                EmitClass(irClass, module);
                Line();
            }

            foreach (var function in module.Functions)
            {
                if (function.IsExternal) continue;
                if (memberBodies.Contains(function)) continue;

                // ⛔ Lambdas are NOT hoisted. They are rendered inline as arrow functions at
                // their use site, so JavaScript's own lexical scope supplies the capture —
                // see RenderLambda for why the hoisting alternative cannot work.
                if (function.IsLambda) continue;

                function.Accept(this);
                Line();
            }

            EmitEntryPoint(module);
            return _output.ToString();
        }

        /// <summary>
        /// The .NET exception classes this program mentions (transitive closure, base first)
        /// as real JS classes rooted at <c>Exception extends Error</c>. Nothing is emitted for
        /// a program that mentions none. See <see cref="JsExceptionTypes"/> for the why.
        ///
        /// <para>The root sets <c>name</c> from <c>new.target</c> so a subclass reports its own
        /// name, exposes <c>Message</c> for the BasicLang surface, and carries <c>Wrap</c>,
        /// which the catch-all arm uses so a NATIVE JS error (a TypeError from a null
        /// dereference) bound to <c>Catch e As Exception</c> still answers <c>e.Message</c>.</para>
        /// </summary>
        /// <summary>
        /// True when the module needs the rounding helper: it calls <c>CInt</c>, or it narrows a
        /// floating value to an integral one anywhere. BOTH lower to the helper, so missing either
        /// would emit call sites with no definition.
        /// </summary>
        private static bool UsesRoundingHelper(IRModule module)
        {
            foreach (var function in module?.Functions ?? Enumerable.Empty<IRFunction>())
                foreach (var block in function.Blocks ?? Enumerable.Empty<BasicBlock>())
                    foreach (var instruction in block.Instructions ?? Enumerable.Empty<IRInstruction>())
                        switch (instruction)
                        {
                            case IRCall call when IsCIntCall(call):
                                return true;
                            case IRCast cast when IsRoundingCast(cast):
                                return true;
                            case IRSwitch sw when sw.PatternCases?.Any(GuardUsesRoundingHelper) == true:
                                return true;
                        }

            return false;
        }

        /// <summary>A call <see cref="CallTarget"/> lowers to the rounding helper: CInt, and the
        /// narrow integral conversions that round the same way (#181).</summary>
        private static bool IsCIntCall(IRCall call) =>
            call.FunctionName?.ToLowerInvariant() is "cint" or "cbyte" or "cshort" or "csbyte" or "cushort" or "cuint";

        private static bool IsRoundingCast(IRCast cast) =>
            cast.SourceType?.IsFloatingPoint() == true && cast.Type?.IsIntegral() == true;

        /// <summary>
        /// A <c>When</c> guard is built with emission SUPPRESSED, so its nodes are in no block and
        /// the block walk above cannot see a rounding cast inside one — yet
        /// <see cref="ExprInline"/> renders that cast as a call to the helper. Missed, the build
        /// succeeded and Node died with "__blCInt is not defined". Reachable since IRBuilder
        /// converts a floating operand of <c>\</c> (ADR-0005 D1): <c>When y \ 2 = 4</c>.
        /// </summary>
        private static bool GuardUsesRoundingHelper(IRPatternCase pattern) =>
            pattern != null
            && (TreeUsesRoundingHelper(pattern.WhenGuard)
                || pattern switch
                {
                    IROrPatternCase or => or.Alternatives?.Any(GuardUsesRoundingHelper) == true,
                    IRTuplePatternCase tuple => tuple.Elements?.Any(GuardUsesRoundingHelper) == true,
                    _ => false,
                });

        /// <summary>The node kinds <see cref="ExprInline"/> rebuilds in place, walked for a rounding cast.</summary>
        private static bool TreeUsesRoundingHelper(IRValue value) => value switch
        {
            IRCast cast => IsRoundingCast(cast) || TreeUsesRoundingHelper(cast.Value),
            IRCall call => IsCIntCall(call) || call.Arguments.Any(TreeUsesRoundingHelper),
            IRBinaryOp binary => TreeUsesRoundingHelper(binary.Left) || TreeUsesRoundingHelper(binary.Right),
            IRCompare compare => TreeUsesRoundingHelper(compare.Left) || TreeUsesRoundingHelper(compare.Right),
            IRIdentityCompare identity => TreeUsesRoundingHelper(identity.Left) || TreeUsesRoundingHelper(identity.Right),
            IRUnaryOp unary => TreeUsesRoundingHelper(unary.Operand),
            _ => false,
        };

        /// <summary>The emitted name of the half-to-even rounding helper CInt lowers to.</summary>
        private const string CIntHelperName = "__blCInt";

        /// <summary>The emitted name of the runtime value-to-text helper (see <see cref="TextOf"/>).</summary>
        private const string TextHelperName = "__blStr";

        private bool _textHelperEmitted;

        /// <summary>
        /// Exact <c>System.Decimal</c> for the JavaScript backend: a mantissa/scale value, so
        /// <c>1.10D</c> stays 1.10 rather than collapsing to the JS number 1.1. Only emitted when
        /// the module mentions Decimal (see <see cref="UsesDecimal"/>), keeping ordinary output
        /// byte-for-byte unchanged.
        /// </summary>
        private const string DecimalPrelude = """
            // VgsDecimal --- exact System.Decimal semantics for BasicLang's JavaScript backend.
            // Portions derived from dotnet/runtime (System.Decimal.DecCalc: VarR8FromDec, VarDecFromR8 and its
            // power-of-ten table) --- (c) .NET Foundation and Contributors, MIT License.
            class VgsDecimal {
              static MAX = (1n << 96n) - 1n;
              static ZERO = new VgsDecimal(false, 0n, 0);
              // .NET's double powers of ten, as double LITERALS (from 1e23 on a literal is not exact --- the table must
              // be literals, never a computed power). A static FIELD: built once, not per call.
              static DOUBLE_POWERS_10 = [1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14,
                                         1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22, 1e23, 1e24, 1e25, 1e26, 1e27, 1e28,
                                         1e29, 1e30, 1e31, 1e32, 1e33, 1e34, 1e35, 1e36, 1e37, 1e38, 1e39, 1e40, 1e41, 1e42, 1e43,
                                         1e44, 1e45, 1e46, 1e47, 1e48, 1e49, 1e50, 1e51, 1e52, 1e53, 1e54, 1e55, 1e56, 1e57, 1e58,
                                         1e59, 1e60, 1e61, 1e62, 1e63, 1e64, 1e65, 1e66, 1e67, 1e68, 1e69, 1e70, 1e71, 1e72, 1e73,
                                         1e74, 1e75, 1e76, 1e77, 1e78, 1e79, 1e80];
              // The bit view VarDecFromR8 needs for GetExponent: one buffer, two typed views.
              static BUF = new ArrayBuffer(8);
              static F64 = new Float64Array(VgsDecimal.BUF);
              static U64 = new BigUint64Array(VgsDecimal.BUF);
              constructor(neg, mant, scale) { this.neg = neg && mant !== 0n; this.mant = mant; this.scale = scale; }
              static pow10(n) { return 10n ** BigInt(n); }
              signed() { return this.neg ? -this.mant : this.mant; }
              // .NET's rule: at most 28 fractional digits and a 96-bit magnitude; drop digits with ONE banker's
              // rounding over everything dropped (never digit by digit --- that double-rounds).
              static reduce(neg, mant, scale) {
                const MAX = VgsDecimal.MAX;
                let k = Math.max(0, scale - 28);
                while (k < scale && mant / VgsDecimal.pow10(k) > MAX) k++;
                if (k > 0) {
                  const p = VgsDecimal.pow10(k), q = mant / p, r = mant % p, half = p / 2n;
                  mant = (r > half || (r === half && (q & 1n) === 1n)) ? q + 1n : q;
                  scale -= k;
                  if (mant > MAX && scale > 0) return VgsDecimal.reduce(neg, mant, scale);
                }
                if (mant > MAX) throw new OverflowException("Value was either too large or too small for a Decimal.");
                return new VgsDecimal(neg, mant, scale);
              }
              static fromSigned(v, scale) { return VgsDecimal.reduce(v < 0n, v < 0n ? -v : v, scale); }
              static align(a, b) {
                const s = Math.max(a.scale, b.scale);
                return [a.signed() * VgsDecimal.pow10(s - a.scale), b.signed() * VgsDecimal.pow10(s - b.scale), s];
              }
              static fromInt(n) { const v = BigInt(Math.trunc(n)); return new VgsDecimal(v < 0n, v < 0n ? -v : v, 0); }
              // --- (decimal)double is .NET's DecCalc.VarDecFromR8 --- PORT IT, line for line (Task 22), from
              // dotnet/runtime src/libraries/System.Private.CoreLib/src/System/Decimal.DecCalc.cs (MIT; add the
              // attribution is the notice at the top of this prelude + THIRD-PARTY-NOTICES.md). It scales the DOUBLE by a double power of ten chosen from the
              // binary exponent, rounds the scaled double half-to-even to an integer of ~15 significant digits, and
              // strips trailing zeros --- arithmetic in IEEE doubles, which JavaScript reproduces exactly when the same
              // operations and the same power-of-ten table are used. A decimal-string approach (toExponential/
              // toPrecision) rounds the EXACT binary value instead and differs from .NET on edge cases.
              static fromNumber(d) { return VgsDecimal.varDecFromR8(d); }
              static varDecFromR8(input) {
                // .NET 8 Decimal.DecCalc.VarDecFromR8, statement for statement. Doubles stay JS numbers (IEEE
                // arithmetic is identical); the 64/96-bit steps are BigInt; the power table is DOUBLE_POWERS_10.
                const DBLBIAS = 1022, DEC_SCALE_MAX = 28;
                VgsDecimal.F64[0] = input;
                const exp = Number((VgsDecimal.U64[0] >> 52n) & 0x7FFn) - DBLBIAS;
                if (exp < -94) return new VgsDecimal(false, 0n, 0); // underflow -> canonical zero
                if (exp > 96) throw new OverflowException("Value was either too large or too small for a Decimal.");

                let neg = false;
                if (input < 0) { input = -input; neg = true; }

                // Round the input to a 15-digit integer. power is between -14 and 43.
                let dbl = input;
                let power = 14 - ((exp * 19728) >> 16);
                if (power >= 0) {
                  if (power > DEC_SCALE_MAX) power = DEC_SCALE_MAX;
                  dbl *= VgsDecimal.DOUBLE_POWERS_10[power];
                } else {
                  if (power !== -1 || dbl >= 1E15) dbl /= VgsDecimal.DOUBLE_POWERS_10[-power];
                  else power = 0; // didn't scale it
                }
                if (dbl < 1E14 && power < DEC_SCALE_MAX) { dbl *= 10; power++; }

                // Math.Round(dbl) is half-to-even, then (ulong)(long) truncates the integral double.
                let mant = VgsDecimal.roundHalfEven(dbl);
                if (mant === 0n) return new VgsDecimal(false, 0n, 0);

                let scale = 0;
                if (power < 0) {
                  // Add -power factors of 10; UInt64x64To128 throws past 96 bits.
                  power = -power;
                  mant *= 10n ** BigInt(power);
                  if ((mant >> 96n) !== 0n) throw new OverflowException("Value was either too large or too small for a Decimal.");
                } else {
                  // Factor out powers of 10 to reduce the scale, if possible (max 14: a 15-digit mantissa).
                  let lmax = power > 14 ? 14 : power;
                  if ((mant & 255n) === 0n && lmax >= 8) {
                    const div = mant / 100000000n;
                    if (mant === div * 100000000n) { mant = div; power -= 8; lmax -= 8; }
                  }
                  if ((mant & 15n) === 0n && lmax >= 4) {
                    const div = mant / 10000n;
                    if (mant === div * 10000n) { mant = div; power -= 4; lmax -= 4; }
                  }
                  if ((mant & 3n) === 0n && lmax >= 2) {
                    const div = mant / 100n;
                    if (mant === div * 100n) { mant = div; power -= 2; lmax -= 2; }
                  }
                  if ((mant & 1n) === 0n && lmax >= 1) {
                    const div = mant / 10n;
                    if (mant === div * 10n) { mant = div; power--; }
                  }
                  scale = power;
                }
                return new VgsDecimal(neg, mant, scale);
              }
              static roundHalfEven(x) {
                const f = Math.floor(x), diff = x - f;
                return (diff > 0.5 || (diff === 0.5 && (f % 2) !== 0)) ? BigInt(f + 1) : BigInt(f);
              }
              // NumberStyles.Number, invariant: white space, a leading or trailing sign, group separators, one point.
              static parse(text) {
                const m = String(text).trim().match(/^([+-])?([\d,]*)(?:\.(\d*))?([+-])?$/);
                if (!m || (m[1] && m[4])) throw new FormatException("The input string '" + text + "' was not in a correct format.");
                const whole = m[2].replace(/,/g, ""), frac = m[3] ?? "";
                if (whole === "" && frac === "") throw new FormatException("The input string '" + text + "' was not in a correct format.");
                return VgsDecimal.reduce((m[1] ?? m[4]) === "-", BigInt((whole || "0") + frac), frac.length);
              }
              // VB's Conversions.ToDecimal on a BOXED value: an Object holding a Decimal, Integer,
              // Double or String converts; anything else throws InvalidCastException. `CType(o,
              // Decimal)` lowers to a CDec CALL (IRBuilder.ConversionBuiltinFor), not an IRCast,
              // so this is the Object -> Decimal arm the backend actually reaches.
              static fromObject(o) {
                if (o == null) return VgsDecimal.ZERO;
                if (o instanceof VgsDecimal) return o;
                if (typeof o === "number") return Number.isInteger(o) ? VgsDecimal.fromInt(o) : VgsDecimal.fromNumber(o);
                if (typeof o === "string") return VgsDecimal.parse(o);
                throw new InvalidCastException("Conversion from type '" + o.constructor.name + "' to type 'Decimal' is not valid.");
              }
              add(b) { const [x, y, s] = VgsDecimal.align(this, b); return VgsDecimal.fromSigned(x + y, s); }
              sub(b) { const [x, y, s] = VgsDecimal.align(this, b); return VgsDecimal.fromSigned(x - y, s); }
              mul(b) {
                const neg = this.neg !== b.neg;
                // .NET's VarDecMul keeps the summed scale only while BOTH mantissas fit
                // in 32 bits; past that, a zero product comes back from the 192-bit path
                // as default(decimal) - 0 at scale 0, positive, sign discarded.
                if (this.mant < 4294967296n && b.mant < 4294967296n)
                {
                  const scale = this.scale + b.scale;
                  // DEC_SCALE_MAX + MaxInt64Scale: past scale 47 even a 64-bit product
                  // underflows to default(decimal) - 0 at scale 0, sign discarded.
                  if (scale > 47) return new VgsDecimal(false, 0n, 0);
                  return VgsDecimal.reduce(neg, this.mant * b.mant, scale);
                }
                if (this.mant === 0n || b.mant === 0n) return new VgsDecimal(false, 0n, 0);
                return VgsDecimal.reduce(neg, this.mant * b.mant, this.scale + b.scale);
              }
              div(b) {
                if (b.mant === 0n) throw new DivideByZeroException("Attempted to divide by zero.");
                let scale = this.scale - b.scale, num = this.mant;
                const den = b.mant, MAX = VgsDecimal.MAX;
                while (scale < 0) { num *= 10n; scale++; }
                let q = num / den, r = num % den;
                while (r !== 0n && scale < 28) {
                  const next = q * 10n + (r * 10n) / den;
                  if (next > MAX) break;
                  r = (r * 10n) % den; q = next; scale++;
                }
                if (r !== 0n) {
                  const twice = r * 2n; if (twice > den || (twice === den && (q & 1n) === 1n)) q++;
                  // .NET drops the trailing zeros that the 28-digit cut left on the end of a
                  // non-terminating quotient: 1.10 / 2.205 is 0.498-356, not 0.498-3560.
                  while (scale > 0 && q % 10n === 0n) { q /= 10n; scale--; }
                }
                return VgsDecimal.reduce(this.neg !== b.neg, q, scale);
              }
              mod(b) {
                if (b.mant === 0n) throw new DivideByZeroException("Attempted to divide by zero.");
                const [x, y, s] = VgsDecimal.align(this, b);
                // .NET returns the dividend unchanged (scale and all) when |a| < |b|: 1.10 Mod
                // 123456789.123456789 is 1.10 at scale 2, not 1.100000000.
                if ((x < 0n ? -x : x) < (y < 0n ? -y : y)) return new VgsDecimal(this.neg, this.mant, this.scale);
                const r = x % y;
                // The sign of a remainder follows the dividend, and that includes -0.0.
                return VgsDecimal.reduce(this.neg, r < 0n ? -r : r, s);
              }
              negate() { return new VgsDecimal(!this.neg, this.mant, this.scale); }
              cmp(b) { const [x, y] = VgsDecimal.align(this, b); return x < y ? -1 : (x > y ? 1 : 0); }
              equals(b) { return b instanceof VgsDecimal && this.cmp(b) === 0; }
              // mode: "even" (Math.Round / CInt), "floor", "ceiling", "trunc".
              roundTo(n, mode) {
                if (this.scale <= n) return this;
                const p = VgsDecimal.pow10(this.scale - n), r = this.mant % p;
                let q = this.mant / p;
                if (r !== 0n) {
                  if (mode === "even") { const half = p / 2n; if (r > half || (r === half && (q & 1n) === 1n)) q++; }
                  else if (mode === "floor" && this.neg) q++;
                  else if (mode === "ceiling" && !this.neg) q++;
                }
                return new VgsDecimal(this.neg, q, n);
              }
              abs() { return new VgsDecimal(false, this.mant, this.scale); }
              // VB's Decimal --- integral (CInt/CShort/CByte and CType/implicit narrowing --- exception row E1/E4): round
              // half-to-even, then OverflowException outside the target's range (never a wrap).
              toIntegral(min, max, typeName) {
                const v = this.roundTo(0, "even").signed();
                if (v < min || v > max) throw new OverflowException("Value was either too large or too small for " + typeName + ".");
                return Number(v);
              }
              toInt32() { return this.toIntegral(-2147483648n, 2147483647n, "an Int32"); }
              toInt16() { return this.toIntegral(-32768n, 32767n, "an Int16"); }
              toByte() { return this.toIntegral(0n, 255n, "an unsigned byte"); }
              // (double)decimal is .NET's DecCalc.VarR8FromDec: ((double)lo64 + (double)hi32 * 2^64) / 10^scale --- the
              // ulong---double conversion, the sum and the division each round in IEEE doubles, and JS rounds the same
              // operations identically; 10^scale is DOUBLE_POWERS_10 (the same literals .NET uses).
              toNumber() {
                const lo = this.mant & ((1n << 64n) - 1n), hi = this.mant >> 64n;
                const d = (Number(lo) + Number(hi) * 18446744073709551616) / VgsDecimal.DOUBLE_POWERS_10[this.scale];
                return this.neg ? -d : d;
              }
              toString() {
                let digits = this.mant.toString();
                if (this.scale > 0) {
                  digits = digits.padStart(this.scale + 1, "0");
                  digits = digits.slice(0, digits.length - this.scale) + "." + digits.slice(digits.length - this.scale);
                }
                return (this.neg ? "-" : "") + digits;
              }
              ToString() { return this.toString(); }
              // VB's late-bound Object equality (spec D19): when either side is a Decimal, compare
              // by VALUE. A JS number on the other side is a boxed Integer/Single/Double; exact
              // integral values go through fromInt, the rest through fromNumber (Task 22).
              static objEquals(a, b) {
                const aDecimal = a instanceof VgsDecimal, bDecimal = b instanceof VgsDecimal;
                if (aDecimal && bDecimal) return a.cmp(b) === 0;
                const toDecimal = (n) => Number.isInteger(n) ? VgsDecimal.fromInt(n) : VgsDecimal.fromNumber(n);
                if (aDecimal && typeof b === "number") return a.cmp(toDecimal(b)) === 0;
                if (bDecimal && typeof a === "number") return b.cmp(toDecimal(a)) === 0;
                return a === b;
              }
            }
            """;

        private static bool IsDecimalTypeName(TypeInfo t) =>
            t != null && string.Equals(t.Name, "Decimal", StringComparison.OrdinalIgnoreCase);

        private static bool UsesDecimal(IRModule module)
        {
            if (module == null) return false;

            foreach (var type in ModuleTypeWalker.AllTypes(module))
                if (IsDecimalTypeName(type)) return true;

            if (module.GlobalVariables != null)
                foreach (var gv in module.GlobalVariables.Values)
                    if (IsDecimalTypeName(gv?.Type)) return true;

            foreach (var function in module.Functions ?? Enumerable.Empty<IRFunction>())
                foreach (var block in function.Blocks ?? Enumerable.Empty<BasicBlock>())
                    foreach (var instruction in block.Instructions ?? Enumerable.Empty<IRInstruction>())
                        if (ValueUsesDecimal(instruction, new HashSet<object>())) return true;

            return false;
        }

        /// <summary>
        /// Walks an IR node's public fields/properties looking for a Decimal type or value. The
        /// DECLARED-type walk above misses a bare <c>1.10D</c> whose only occurrence is an
        /// operand, so this is the belt to that braces.
        /// </summary>
        private static bool ValueUsesDecimal(object val, HashSet<object> visited)
        {
            if (val == null) return false;
            if (val is TypeInfo ti) return IsDecimalTypeName(ti);
            if (val is IRConstant c) return c.Value is decimal || IsDecimalTypeName(c.Type);
            if (val is decimal) return true;
            if (val is string) return false;
            if (val.GetType().IsPrimitive || val.GetType().IsEnum) return false;
            if (!visited.Add(val)) return false;
            if (val is System.Collections.IEnumerable enumerable)
            {
                foreach (var item in enumerable)
                    if (ValueUsesDecimal(item, visited)) return true;
                return false;
            }
            var type = val.GetType();
            foreach (var prop in type.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                object v;
                try { v = prop.GetValue(val); } catch { continue; }
                if (ValueUsesDecimal(v, visited)) return true;
            }
            foreach (var field in type.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                object v;
                try { v = field.GetValue(val); } catch { continue; }
                if (ValueUsesDecimal(v, visited)) return true;
            }
            return false;
        }

        private void EmitDecimalPrelude()
        {
            Line("/* VgsDecimal prelude */");
            foreach (var line in DecimalPrelude.Split('\n'))
                Line(line.TrimEnd('\r'));
            Line();
        }

        /// <summary>
        /// THE one place a value becomes text on this backend, mirroring the C++ backend's
        /// <c>StringifyForText</c>: <c>&amp;</c>, interpolation (which lowers to the same Concat),
        /// <c>CStr</c>, <c>Console.Write</c>/<c>WriteLine</c> and a primitive's <c>.ToString()</c>.
        ///
        /// <para>⛔ A Boolean is <c>True</c>/<c>False</c>, as .NET and the C# and C++ backends print
        /// it. JavaScript's own conversion gives lowercase <c>true</c>, and every one of those
        /// sites used it: <c>"b=" &amp; flag</c> printed <c>b=true</c>.</para>
        ///
        /// <para>A value typed Object may hold a Boolean that nothing here can see, so it goes
        /// through <see cref="TextHelperName"/>, a runtime check emitted in the prelude. Everything
        /// else keeps the conversion it had: <paramref name="mustBeString"/> false leaves it to
        /// JS's <c>+</c> / <c>console.log</c>, true wraps it in <c>String(...)</c>.</para>
        ///
        /// <para>⛔ <paramref name="nothingIsEmpty"/>: at <c>&amp;</c> and <c>Console.Write</c>/<c>WriteLine</c>
        /// a <c>Nothing</c> String is <c>""</c>, as VB and C# have it. JavaScript's own conversion
        /// spells it <c>null</c>: <c>"[" &amp; s &amp; "]"</c> printed <c>[null]</c>, a bare
        /// <c>WriteLine(s)</c> printed <c>null</c>, and — silently worse — <c>acc = acc &amp; i</c>
        /// from a Nothing <c>acc</c> was <c>null + 1</c>, NUMERIC addition, so the loop summed
        /// 1+2+3 and printed <c>6</c> where VB prints <c>123</c>. Only a value that CAN hold Nothing
        /// is wrapped (<see cref="MayHoldNothing"/>); a literal, another <c>&amp;</c> and a number are
        /// emitted exactly as before. <c>CStr</c> and <c>.ToString()</c> keep their old spelling.</para>
        /// </summary>
        private string TextOf(IRValue value, string rendered, bool mustBeString, bool nothingIsEmpty = false)
        {
            // The optimizer propagates a Nothing constant straight into the operand (J1's
            // `"[" + null`), whatever the constant's own static type.
            if (nothingIsEmpty && value is IRConstant { Value: null })
                return "\"\"";

            if (IsBooleanValue(value))
            {
                if (value is IRConstant { Value: bool constant })
                    return constant ? "\"True\"" : "\"False\"";
                return $"({rendered} ? \"True\" : \"False\")";
            }

            // VgsDecimal's toString keeps the scale; String(...) also carries a boxed Decimal
            // through CStr, `&`, Console.Write and Decimal.ToString().
            if (IsDecimalValue(value))
                return $"String({rendered})";

            if (NeedsRuntimeTextCheck(value))
            {
                // Scanned into the prelude by UsesTextHelper with this same predicate; a miss
                // would be "__blStr is not defined" at run time, so refuse it here instead.
                if (!_textHelperEmitted)
                    throw new InvalidOperationException(
                        $"JavaScript backend: {TextHelperName} is needed but UsesTextHelper did not see it.");
                return $"{TextHelperName}({rendered})";
            }

            if (nothingIsEmpty && IsStringValue(value) && MayHoldNothing(value))
                return $"({rendered} ?? \"\")";

            return mustBeString ? $"String({rendered})" : rendered;
        }

        /// <summary>
        /// VB's <c>&amp;</c>: each operand as its text (<see cref="TextOf"/>, Nothing as <c>""</c>),
        /// joined by JS <c>+</c>.
        ///
        /// <para>⛔ JS <c>+</c> concatenates only when a side IS a string at run time — <c>null + 1</c>
        /// is <c>1</c>. TextOf now spells every String, Object, Boolean and Nothing operand as a
        /// real string, and the front end refuses an <c>&amp;</c> with no String operand, so one
        /// side always qualifies; should neither (an operand whose static type was lost), the left
        /// is forced through <c>String(...)</c> rather than trusted.</para>
        /// </summary>
        private string ConcatText(IRBinaryOp op, string l, string r)
        {
            var left = TextOf(op.Left, l, mustBeString: false, nothingIsEmpty: true);
            var right = TextOf(op.Right, r, mustBeString: false, nothingIsEmpty: true);
            if (!ConcatSpellsString(op.Left) && !ConcatSpellsString(op.Right))
                left = $"String({left})";
            return $"({left} + {right})";
        }

        /// <summary>Whether <see cref="ConcatText"/>'s spelling of an operand is certainly a JS string.</summary>
        private static bool ConcatSpellsString(IRValue value) =>
            value is IRConstant { Value: null or string }
            || IsBooleanValue(value) || NeedsRuntimeTextCheck(value) || IsStringValue(value)
            || string.Equals(value?.Type?.Name, "Char", StringComparison.OrdinalIgnoreCase);

        private static bool IsStringValue(IRValue value) =>
            string.Equals(value?.Type?.Name, "String", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Whether a String-typed value can be <c>Nothing</c> at run time. A string literal cannot,
        /// and neither can the result of another <c>&amp;</c> (TextOf makes every one a real
        /// string) or of <c>CStr</c> (<c>String(...)</c> / the text helper). Everything else — a
        /// variable, a parameter, a field, a call's result — can.
        /// </summary>
        private bool MayHoldNothing(IRValue value) => value switch
        {
            IRConstant { Value: string } => false,
            IRBinaryOp { Operation: BinaryOpKind.Concat } => false,
            IRCall call when call.CalleeValue == null
                && string.Equals(call.FunctionName, "CStr", StringComparison.OrdinalIgnoreCase)
                && !_userFunctionNames.Contains(call.FunctionName) => false,
            _ => true,
        };

        private static bool IsBooleanValue(IRValue value) =>
            string.Equals(value?.Type?.Name, "Boolean", StringComparison.OrdinalIgnoreCase);

        private static bool IsDecimalValue(IRValue value) =>
            string.Equals(value?.Type?.Name, "Decimal", StringComparison.OrdinalIgnoreCase);

        private static bool IsPrimitiveTextType(IRValue value) =>
            (value?.Type?.Name?.ToLowerInvariant()) switch
            {
                "boolean" or "string" or "byte" or "sbyte" or "short" or "ushort"
                    or "integer" or "uinteger" or "single" or "double" or "decimal" => true,
                _ => false,
            };

        private static bool NeedsRuntimeTextCheck(IRValue value) =>
            string.Equals(value?.Type?.Name, "Object", StringComparison.OrdinalIgnoreCase);

        /// <summary>The single-argument calls TextOf lowers (see TryTextCall).</summary>
        private static bool IsTextCall(string name, int argCount) =>
            argCount == 1 && (string.Equals(name, "CStr", StringComparison.OrdinalIgnoreCase) ||
                              name == "Console.WriteLine" || name == "Console.Write");

        /// <summary>
        /// Whether any TextOf site will need <see cref="TextHelperName"/>. ⛔ SCANNED for the same
        /// reason as <see cref="UsesRoundingHelper"/>: the prelude is written before any body.
        /// </summary>
        private static bool UsesTextHelper(IRModule module)
        {
            foreach (var function in module?.Functions ?? Enumerable.Empty<IRFunction>())
                foreach (var block in function.Blocks ?? Enumerable.Empty<BasicBlock>())
                    foreach (var instruction in block.Instructions ?? Enumerable.Empty<IRInstruction>())
                        switch (instruction)
                        {
                            case IRBinaryOp { Operation: BinaryOpKind.Concat } op
                                when NeedsRuntimeTextCheck(op.Left) || NeedsRuntimeTextCheck(op.Right):
                                return true;
                            case IRCall call when IsTextCall(call.FunctionName, call.Arguments?.Count ?? 0)
                                && NeedsRuntimeTextCheck(call.Arguments[0]):
                                return true;
                        }

            return false;
        }


        /// <summary>
        /// The half-to-even rounding CInt means, which JavaScript has no built-in for.
        ///
        /// <para>⚠ Written out longhand rather than as <c>Math.round</c> plus a correction:
        /// <c>Math.round</c> is half-up TOWARD +INFINITY, so it answers -7 for -7.5 where CInt
        /// answers -8, and the sign correction needed to patch that is easier to get wrong than
        /// the floor-and-compare below. Checked against <c>Convert.ToInt32</c> on the same ten
        /// values as the other backends, midpoints included.</para>
        /// </summary>
        /// <param name="module">
        /// ⛔ SCANNED, not a flag set during lowering. The prelude is emitted BEFORE any function
        /// body, so a flag would still be false here and the helper would never appear —
        /// measured: the call sites emitted and the program died in Node with
        /// "__blCInt is not defined". Same shape as <c>JsExceptionTypes.CollectRequired</c>.
        /// </param>
        private void EmitConversionPrelude(IRModule module)
        {
            _textHelperEmitted = UsesTextHelper(module);
            if (_textHelperEmitted)
            {
                // Only for a value typed Object, whose runtime type is unknown here: see TextOf.
                // `x == null` is Nothing (null or undefined), which VB and C# print as "".
                Line($"function {TextHelperName}(x) {{");
                _indentLevel++;
                Line("return x == null ? \"\" : typeof x === \"boolean\" ? (x ? \"True\" : \"False\") : String(x);");
                _indentLevel--;
                Line("}");
                Line();
            }

            if (!UsesRoundingHelper(module)) return;

            Line($"function {CIntHelperName}(x) {{");
            _indentLevel++;
            Line("const n = Number(x);");
            Line("if (!Number.isFinite(n)) return n;");
            Line("const f = Math.floor(n);");
            Line("const d = n - f;");
            Line("if (d > 0.5) return f + 1;");
            Line("if (d < 0.5) return f;");
            Line("return (f % 2 === 0) ? f : f + 1;");
            _indentLevel--;
            Line("}");
            Line();
        }

        // ================================================================================
        // ⭐ LATE-BOUND COMPARISON (#215, ADR-0012). THE ONE PLACE this backend decides that an
        // `=` `<>` `<` `>` `<=` `>=` with an Object operand is VB's, for a statement, a When guard
        // and every Select Case label alike. CSharpBackend.IsLateBoundComparison and
        // MSILBackend.IsLateBoundComparison are the same rule.
        // ================================================================================

        /// <summary>The emitted name of VB's late-bound comparison (<see cref="CompareObjectHelperSource"/>).</summary>
        private const string CompareObjectHelperName = "__blCompareObject";

        private bool _compareObjectHelperEmitted;

        /// <summary>
        /// ⭐ <b>True when a comparison is VB's LATE-BOUND comparison</b> (ADR-0012): either operand
        /// is statically <c>Object</c>. BasicLang has no <c>Option Strict</c>, so <c>o = 20</c>
        /// with <c>o As Object</c> compares the VALUES, as VB without it does.
        ///
        /// <para>⛔ <b>What was wrong.</b> JavaScript's own <c>===</c> / <c>&lt;</c> was emitted as it
        /// stood. <c>===</c> is true only for one JS type on both sides, so an Object holding 0,
        /// <c>""</c> or False was not <c>= Nothing</c>, <c>Case Nothing</c> did not match it, and an
        /// Object holding "20" was not <c>= 20</c>; a String that is no number compared False instead
        /// of throwing InvalidCastException; and <c>&lt;</c> answered by JS's coercions, so True was 1
        /// rather than -1. Each printed a wrong answer from a green build.</para>
        ///
        /// <para>⚠ <b>The <c>Nothing</c> literal does not make a comparison late-bound.</b> In VB it
        /// has no type of its own: <c>i = Nothing</c> on an Integer keeps its Integer comparison.
        /// <c>o = Nothing</c> on an Object is late-bound because of <c>o</c>.</para>
        ///
        /// <para>⛔ <c>Is</c> / <c>IsNot</c> and <c>Case Is Nothing</c> never come here. They are
        /// reference identity (ADR-0011, <see cref="IdentityText"/> and <see cref="NullTest"/>).</para>
        /// </summary>
        private static bool IsLateBoundComparison(IRValue left, IRValue right) =>
            IsObjectComparand(left) || IsObjectComparand(right);

        /// <summary>An operand statically typed Object that is not the <c>Nothing</c> literal.</summary>
        private static bool IsObjectComparand(IRValue value) =>
            string.Equals(value?.Type?.Name, "Object", StringComparison.OrdinalIgnoreCase)
            && value is not IRConstant { Value: null };

        /// <summary>
        /// Whether a Select Case label needs the late-bound comparison: a value, a range bound, a
        /// <c>Case Is op</c> operand or an Or alternative compared with the subject is one
        /// (<see cref="IsLateBoundComparison"/>), or the label is <c>Case Nothing</c> on an Object
        /// subject — VB's <c>subject = Nothing</c>, which an Object holding 0, <c>""</c> or False
        /// meets. <c>Case Is Nothing</c> is reference identity (ADR-0011) and stays the null test.
        /// The C# backend's <c>IsLateBoundCase</c> is the same rule.
        /// </summary>
        private static bool IsLateBoundCase(IRPatternCase pattern, IRValue subject) => pattern switch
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
        /// Whether any comparison the module lowers is late-bound: a block's <see cref="IRCompare"/>,
        /// a Select Case label, or a comparison inside a <c>When</c> guard (built with emission
        /// suppressed, so in no block — the blind spot <see cref="GuardUsesRoundingHelper"/> covers).
        /// ⛔ SCANNED up front for the reason <see cref="EmitConversionPrelude"/> gives: the prelude
        /// precedes every body. A miss is refused at the use site
        /// (<see cref="LateBoundCompareText(string, string, string)"/>), never a ReferenceError.
        /// <see cref="JsExceptionTypes.CollectRequired"/> reads it too: the helper throws
        /// InvalidCastException, which must exist whether or not the program names it.
        /// </summary>
        internal static bool UsesObjectComparison(IRModule module)
        {
            foreach (var function in module?.Functions ?? Enumerable.Empty<IRFunction>())
                foreach (var block in function.Blocks ?? Enumerable.Empty<BasicBlock>())
                    foreach (var instruction in block.Instructions ?? Enumerable.Empty<IRInstruction>())
                        switch (instruction)
                        {
                            case IRCompare compare when IsLateBoundComparison(compare.Left, compare.Right):
                                return true;
                            case IRSwitch sw when sw.Cases?.Any(c => IsLateBoundComparison(sw.Value, c.Item1)) == true
                                || sw.PatternCases?.Any(p => PatternUsesObjectComparison(p, sw.Value)) == true:
                                return true;
                        }

            return false;
        }

        private static bool PatternUsesObjectComparison(IRPatternCase pattern, IRValue subject) =>
            pattern != null
            && (IsLateBoundCase(pattern, subject)
                || TreeUsesObjectComparison(pattern.WhenGuard)
                || pattern switch
                {
                    IROrPatternCase or => or.Alternatives?.Any(a => PatternUsesObjectComparison(a, subject)) == true,
                    IRTuplePatternCase tuple => tuple.Elements?.Any(e => PatternUsesObjectComparison(e, subject)) == true,
                    _ => false,
                });

        /// <summary>The node kinds <see cref="ExprInline"/> rebuilds in place, walked for a late-bound comparison.</summary>
        private static bool TreeUsesObjectComparison(IRValue value) => value switch
        {
            IRCompare compare => IsLateBoundComparison(compare.Left, compare.Right)
                || TreeUsesObjectComparison(compare.Left) || TreeUsesObjectComparison(compare.Right),
            IRBinaryOp binary => TreeUsesObjectComparison(binary.Left) || TreeUsesObjectComparison(binary.Right),
            IRCast cast => TreeUsesObjectComparison(cast.Value),
            IRCall call => call.Arguments.Any(TreeUsesObjectComparison),
            IRIdentityCompare identity => TreeUsesObjectComparison(identity.Left) || TreeUsesObjectComparison(identity.Right),
            IRUnaryOp unary => TreeUsesObjectComparison(unary.Operand),
            _ => false,
        };

        /// <summary>
        /// <c>left kind right</c> as VB's late-bound comparison: a call of
        /// <see cref="CompareObjectHelperName"/> with the operator VB names it by.
        /// </summary>
        private string LateBoundCompareText(CompareKind kind, string left, string right) =>
            LateBoundCompareText(kind switch
            {
                CompareKind.Eq => "=",
                CompareKind.Ne => "<>",
                CompareKind.Lt => "<",
                CompareKind.Le => "<=",
                CompareKind.Gt => ">",
                CompareKind.Ge => ">=",
                _ => throw NotYet($"CompareKind.{kind} with an Object operand"),
            }, left, right);

        /// <summary>
        /// The same, for the raw VB operator a <c>Case Is op</c> label carries. An operator the
        /// helper does not know is refused here: it would otherwise be answered as <c>&gt;=</c>.
        /// </summary>
        private string LateBoundCompareText(string vbOperator, string left, string right)
        {
            if (vbOperator is not ("=" or "<>" or "<" or "<=" or ">" or ">="))
                throw NotYet($"Select Case comparison operator '{vbOperator}' with an Object operand");

            // Scanned into the prelude by UsesObjectComparison with this same predicate; a miss
            // would be "__blCompareObject is not defined" at run time, so refuse it here instead.
            if (!_compareObjectHelperEmitted)
                throw new InvalidOperationException(
                    $"JavaScript backend: {CompareObjectHelperName} is needed but UsesObjectComparison did not see it.");

            return $"{CompareObjectHelperName}({left}, {right}, \"{vbOperator}\")";
        }

        /// <summary>
        /// What RemoveHandler needs, emitted only when the module has one: a handler list's removal (the
        /// LAST match, as .NET), and a bind that gives the SAME function for the same method of the same
        /// object — two plain <c>o.M.bind(o)</c> are two functions, so the handler was never found.
        /// </summary>
        private void EmitRemoveHandlerPrelude(IRModule module)
        {
            _removesHandlers = module.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
                .Any(i => i is IRCall { FunctionName: "Delegate.Remove" });
            if (!_removesHandlers) return;
            Line("const __blBound = new WeakMap();");
            Line("function __blBind(target, method) {");
            Line("    if (!__blBound.has(target)) __blBound.set(target, new Map());");
            Line("    const bound = __blBound.get(target);");
            Line("    if (!bound.has(method)) bound.set(method, method.bind(target));");
            Line("    return bound.get(method);");
            Line("}");
            Line("function __blRemoveHandler(handlers, handler) {");
            Line("    const i = handlers.lastIndexOf(handler);");
            Line("    if (i >= 0) handlers.splice(i, 1);");
            Line("}");
            Line();
        }

        private bool _removesHandlers;

        /// <summary>A method bound to its object.</summary>
        private string BoundMethod(string receiver, string method) =>
            _removesHandlers ? $"__blBind({receiver}, {method})" : $"{method}.bind({receiver})";

        /// <summary>
        /// VB's late-bound comparison, emitted only when the module makes one
        /// (<see cref="UsesObjectComparison"/>), so a program without one — and the web-form
        /// output, which shares this prelude — is unchanged.
        /// </summary>
        private void EmitObjectComparisonPrelude(IRModule module)
        {
            _compareObjectHelperEmitted = UsesObjectComparison(module);
            if (!_compareObjectHelperEmitted) return;
            foreach (var line in CompareObjectHelperSource.Replace("\r\n", "\n").TrimEnd('\n').Split('\n'))
                Line(line);
            Line();
        }

        /// <summary>
        /// <c>Microsoft.VisualBasic.CompilerServices.Operators.ConditionalCompareObject*(a, b,
        /// TextCompare:=False)</c> — what vbc, the C# backend and MSIL call — for the runtime types
        /// this backend produces, with the VB operator as <c>op</c>:
        /// <list type="bullet">
        /// <item><c>Nothing</c> (<c>null</c> or <c>undefined</c>) is the other operand's default:
        /// False, 0 or <c>""</c>; two Nothings are equal.</item>
        /// <item>Two Strings compare ORDINALLY (<c>Option Compare Binary</c>, VB's default); JS's
        /// <c>&lt;</c> on strings is already UTF-16 code-unit order.</item>
        /// <item>A String against a number converts by VB's <c>Conversions.ToDouble</c>: surrounding
        /// white space, a leading or trailing sign or parentheses, thousands commas, an exponent,
        /// <c>&amp;H</c>/<c>&amp;O</c>, Infinity and NaN; anything else throws InvalidCastException
        /// with VB's own message. Against a Boolean it converts by <c>Conversions.ToBoolean</c>:
        /// "True"/"False" in any case, else that number's non-zero-ness.</item>
        /// <item>A Boolean is a number, True as -1, so True &lt; False, as VB has it.</item>
        /// <item>Numbers compare numerically; a NaN is unordered — False for every operator but
        /// <c>&lt;&gt;</c>, as VB's helpers answer.</item>
        /// <item>Anything else (a class instance, an array, a List, a delegate) throws
        /// InvalidCastException, as VB does for a type with no operator.</item>
        /// </list>
        /// <para>⚠ Stated gaps, all in what is thrown or parsed, never in a value that compares:
        /// the operator message names a number Integer or Double by whether it is whole (JS has one
        /// number type) where VB's wording also varies by operand; a currency symbol is not
        /// parsed; an <c>&amp;H</c>/<c>&amp;O</c> value past 64 bits is InvalidCastException where VB
        /// throws OverflowException. Char never reaches here: the capability checker refuses it
        /// (BL7004).</para>
        /// </summary>
        private const string CompareObjectHelperSource = @"function __blCompareObject(a, b, op) {
    const kind = (x) => x === null || x === undefined ? ""Nothing"" : typeof x === ""boolean"" ? ""Boolean""
        : typeof x === ""number"" ? ""Number"" : typeof x === ""string"" ? ""String"" : ""Object"";
    let ka = kind(a), kb = kind(b);
    if (ka === ""Object"" || kb === ""Object"") {
        const name = (x, k) => k === ""Number"" ? (Number.isInteger(x) ? ""Integer"" : ""Double"")
            : k === ""Object"" ? (x.constructor && x.constructor.name) || ""Object"" : k;
        throw new InvalidCastException(""Operator '"" + op + ""' is not defined for type '"" + name(a, ka) + ""' and type '"" + name(b, kb) + ""'."");
    }
    if (ka === ""Nothing"") { a = kb === ""Boolean"" ? false : kb === ""String"" ? """" : 0; ka = kb === ""Nothing"" ? ""Number"" : kb; }
    if (kb === ""Nothing"") { b = ka === ""Boolean"" ? false : ka === ""String"" ? """" : 0; kb = ka; }
    const fail = (s, type) => new InvalidCastException(""Conversion from string \"""" + s.substring(0, 32) + ""\"" to type '"" + type + ""' is not valid."");
    const toDouble = (s, type) => {
        let m = /^[ \u3000]*&([HhOo])(.+)$/.exec(s);
        if (m) {
            const hex = m[1] === ""H"" || m[1] === ""h"";
            if (!(hex ? /^[0-9A-Fa-f]+$/ : /^[0-7]+$/).test(m[2])) throw fail(s, type);
            const v = BigInt((hex ? ""0x"" : ""0o"") + m[2]);
            if (v >> 64n) throw fail(s, type);
            return Number(BigInt.asIntN(64, v));
        }
        const t = s.replace(/^[\t-\r ]+|[\t-\r ]+$/g, """");
        if (/^[+-]?infinity$/i.test(t)) return t[0] === ""-"" ? -Infinity : Infinity;
        if (/^[+-]?nan$/i.test(t)) return NaN;
        m = /^(?:([+-]?)((?:\d[\d,]*(?:\.\d*)?|\.\d+)(?:[Ee][+-]?\d+)?)|((?:\d[\d,]*(?:\.\d*)?|\.\d+)(?:[Ee][+-]?\d+)?)([+-])|\(((?:\d[\d,]*(?:\.\d*)?|\.\d+)(?:[Ee][+-]?\d+)?)\))$/.exec(t);
        if (!m) throw fail(s, type);
        const n = Number((m[2] ?? m[3] ?? m[5]).replace(/,/g, """"));
        return m[1] === ""-"" || m[4] === ""-"" || m[5] !== undefined ? -n : n;
    };
    const toBoolean = (s) => {
        const l = s.toLowerCase();
        return l === ""true"" ? true : l === ""false"" ? false : toDouble(s, ""Boolean"") !== 0;
    };
    let c;
    if (ka === ""String"" && kb === ""String"") {
        c = a < b ? -1 : a > b ? 1 : 0;
    } else {
        if (ka === ""String"") a = kb === ""Boolean"" ? toBoolean(a) : toDouble(a, ""Double"");
        if (kb === ""String"") b = ka === ""Boolean"" ? toBoolean(b) : toDouble(b, ""Double"");
        if (typeof a === ""boolean"") a = a ? -1 : 0;
        if (typeof b === ""boolean"") b = b ? -1 : 0;
        c = a < b ? -1 : a > b ? 1 : a === b ? 0 : NaN;
    }
    switch (op) {
        case ""="": return c === 0;
        case ""<>"": return c !== 0;
        case ""<"": return c < 0;
        case ""<="": return c <= 0;
        case "">"": return c > 0;
        default: return c >= 0;
    }
}";

        private const string IntDivHelperName = "__blIntDiv";
        private const string ModHelperName = "__blMod";
        private const string NarrowDivHelperName = "__blNarrowDiv";

        private static bool IsCheckedMod(IRBinaryOp op) =>
            op.Left?.Type?.IsIntegral() == true && op.Right?.Type?.IsIntegral() == true;

        private static bool IsCheckedDivision(IRBinaryOp op) =>
            op.Operation == BinaryOpKind.IntDiv || (op.Operation == BinaryOpKind.Mod && IsCheckedMod(op));

        /// <summary>
        /// True when the module lowers an integral <c>\</c> or <c>Mod</c> anywhere — a block
        /// instruction or a <c>When</c> guard (built with emission suppressed, so in no block; the
        /// same blind spot <see cref="GuardUsesRoundingHelper"/> covers). ⛔ Scanned up front for
        /// the reason <see cref="EmitConversionPrelude"/> gives: the prelude precedes every body.
        /// </summary>
        internal static bool UsesIntegerDivisionHelper(IRModule module)
        {
            foreach (var function in module?.Functions ?? Enumerable.Empty<IRFunction>())
                foreach (var block in function.Blocks ?? Enumerable.Empty<BasicBlock>())
                    foreach (var instruction in block.Instructions ?? Enumerable.Empty<IRInstruction>())
                        switch (instruction)
                        {
                            case IRBinaryOp binary when IsCheckedDivision(binary):
                                return true;
                            case IRSwitch sw when sw.PatternCases?.Any(GuardUsesIntegerDivision) == true:
                                return true;
                        }

            return false;
        }

        private static bool GuardUsesIntegerDivision(IRPatternCase pattern) =>
            pattern != null
            && (TreeUsesIntegerDivision(pattern.WhenGuard)
                || pattern switch
                {
                    IROrPatternCase or => or.Alternatives?.Any(GuardUsesIntegerDivision) == true,
                    IRTuplePatternCase tuple => tuple.Elements?.Any(GuardUsesIntegerDivision) == true,
                    _ => false,
                });

        private static bool TreeUsesIntegerDivision(IRValue value) => value switch
        {
            IRBinaryOp binary => IsCheckedDivision(binary)
                || TreeUsesIntegerDivision(binary.Left) || TreeUsesIntegerDivision(binary.Right),
            IRCast cast => TreeUsesIntegerDivision(cast.Value),
            IRCall call => call.Arguments.Any(TreeUsesIntegerDivision),
            IRCompare compare => TreeUsesIntegerDivision(compare.Left) || TreeUsesIntegerDivision(compare.Right),
            IRIdentityCompare identity => TreeUsesIntegerDivision(identity.Left) || TreeUsesIntegerDivision(identity.Right),
            IRUnaryOp unary => TreeUsesIntegerDivision(unary.Operand),
            _ => false,
        };

        /// <summary>
        /// Integral <c>\</c> and <c>Mod</c> with .NET's checks. JavaScript numbers are doubles, so
        /// a zero divisor gave <c>Infinity</c> / <c>NaN</c> and the program carried on printing
        /// them — MEASURED: <c>Try : Console.WriteLine(7 \ z) : Catch e As DivideByZeroException</c>
        /// printed "Infinity" and never entered the handler. <c>-2147483648 \ -1</c> is 2147483648,
        /// outside Integer, where .NET throws <c>OverflowException</c> (for <c>Mod</c> as well).
        /// Only 32-bit and narrower types reach this backend (Long is refused, BL7003), so that
        /// is the only overflowing pair: no other allowed type holds -2147483648.
        ///
        /// <para>The <c>+ 0</c> turns a NEGATIVE ZERO into 0: <c>Math.trunc(-1 / 5)</c> and
        /// <c>-7 % -1</c> are -0, which an integer cannot be, and <c>console.log</c> printed it
        /// as "-0".</para>
        /// </summary>
        private void EmitIntegerDivisionPrelude(IRModule module)
        {
            if (!UsesIntegerDivisionHelper(module)) return;

            foreach (var (name, result) in new[] { (IntDivHelperName, "Math.trunc(a / b) + 0"), (ModHelperName, "a % b + 0") })
            {
                Line($"function {name}(a, b) {{");
                _indentLevel++;
                Line("if (b === 0) throw new DivideByZeroException(\"Attempted to divide by zero.\");");
                Line("if (b === -1 && a === -2147483648) throw new OverflowException(\"Arithmetic operation resulted in an overflow.\");");
                Line($"return {result};");
                _indentLevel--;
                Line("}");
            }

            // ⛔ A Short/SByte `\`: its quotient only fails to fit for MinValue \ -1 (+32768 /
            // +128), which .NET reports as OverflowException. MEASURED on master 7a62bdea:
            // `-32768 \ -1` printed 32768, a value no Short can hold.
            Line($"function {NarrowDivHelperName}(a, b, max) {{");
            _indentLevel++;
            Line($"const q = {IntDivHelperName}(a, b);");
            Line("if (q > max) throw new OverflowException(\"Arithmetic operation resulted in an overflow.\");");
            Line("return q;");
            _indentLevel--;
            Line("}");
            Line();
        }

        // ------------------------------------------------------------------
        // Checked element access (#207)
        // ------------------------------------------------------------------

        /// <summary>
        /// The checked element accesses a module lowers, one flag per runtime helper. A List and an
        /// array are plain JS arrays and a Dictionary is a <c>Map</c>, and none of the three checks
        /// anything on its own: MEASURED, <c>l(3)</c> on a three-element List and <c>a(3)</c> on
        /// <c>Dim a(2)</c> both answered <c>undefined</c>, <c>l(5) = 1</c> and <c>a(5) = 9</c> silently
        /// GREW the array to six, and <c>d("missing")</c> answered <c>undefined</c> — where .NET
        /// throws, so a <c>Try</c> never entered its <c>Catch</c> and the program ran on with a
        /// garbage value.
        /// </summary>
        [Flags]
        private enum ElementCheck
        {
            None = 0,
            ListGet = 1,
            ListSet = 2,
            ArrayGet = 4,
            ArraySet = 8,
            DictionaryGet = 16,
        }

        private const string ListGetHelperName = "__blListGet";
        private const string ListSetHelperName = "__blListSet";
        private const string ArrayGetHelperName = "__blArrayGet";
        private const string ArraySetHelperName = "__blArraySet";
        private const string DictionaryGetHelperName = "__blDictGet";

        /// <summary>The .NET text of each check's exception (a fixed string for all but the Dictionary's).</summary>
        private const string ListIndexMessage =
            "Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index')";
        private const string ArrayIndexMessage = "Index was outside the bounds of the array.";

        private ElementCheck _elementChecksEmitted;

        /// <summary>
        /// The check a read needs. ONE index only: a List and a Dictionary have a one-argument
        /// indexer, so any other count is not a shape this lowers, and it keeps its old spelling.
        /// An IList / IReadOnlyList receiver (<see cref="CollectionKind.None"/>) is not checked
        /// either — what it holds at run time is not known here.
        /// </summary>
        private static ElementCheck CheckOf(IRIndexerAccess ix) =>
            ix.Indices?.Count != 1
                ? ElementCheck.None
                : CollectionKindOf(ix.Collection?.Type) switch
                {
                    CollectionKind.List => ElementCheck.ListGet,
                    CollectionKind.Dictionary => ElementCheck.DictionaryGet,
                    _ => ElementCheck.None,
                };

        /// <summary>
        /// A Dictionary write is insert-or-update in .NET, exactly what <c>Map.set</c> does, so only
        /// a List write is checked.
        /// </summary>
        private static ElementCheck CheckOf(IRIndexerStore store) =>
            store.Indices?.Count == 1 && CollectionKindOf(store.Collection?.Type) == CollectionKind.List
                ? ElementCheck.ListSet
                : ElementCheck.None;

        /// <summary>
        /// An element of a real ARRAY. A gep is also built over a receiver that is not an array (the
        /// IRBuilder's "not a known indexable target" store fallback); what that holds at run time
        /// is not known here, so it keeps its old spelling.
        /// </summary>
        private static bool IsArrayElement(IRGetElementPtr gep) =>
            gep.BasePointer?.Type?.Kind == TypeKind.Array && gep.Indices?.Count > 0;

        /// <summary>A store through an array gep with N indices reads N-1 levels and writes the last.</summary>
        private static ElementCheck CheckOfArrayStore(IRGetElementPtr gep) =>
            ElementCheck.ArraySet | (gep.Indices.Count > 1 ? ElementCheck.ArrayGet : ElementCheck.None);

        /// <summary>
        /// Every checked access the module lowers: block instructions, plus <c>When</c> guards, which
        /// are built with emission suppressed and so sit in no block — the blind spot
        /// <see cref="GuardUsesIntegerDivision"/> covers for <c>\</c>. ⛔ SCANNED up front for the
        /// reason <see cref="EmitConversionPrelude"/> gives: the prelude precedes every body. A miss
        /// is refused at the use site (<see cref="RequireElementHelper"/>), never a ReferenceError.
        /// </summary>
        private static ElementCheck ElementChecksUsed(IRModule module)
        {
            var used = ElementCheck.None;
            foreach (var function in module?.Functions ?? Enumerable.Empty<IRFunction>())
                foreach (var block in function.Blocks ?? Enumerable.Empty<BasicBlock>())
                    foreach (var instruction in block.Instructions ?? Enumerable.Empty<IRInstruction>())
                        used |= instruction switch
                        {
                            IRIndexerAccess ix => CheckOf(ix),
                            IRIndexerStore store => CheckOf(store),
                            IRLoad { Address: IRGetElementPtr gep } when IsArrayElement(gep) => ElementCheck.ArrayGet,
                            IRStore { Address: IRGetElementPtr gep } when IsArrayElement(gep) => CheckOfArrayStore(gep),
                            IRSwitch sw => GuardElementChecks(sw.PatternCases),
                            _ => ElementCheck.None,
                        };
            return used;
        }

        private static ElementCheck GuardElementChecks(IEnumerable<IRPatternCase> patterns)
        {
            var used = ElementCheck.None;
            foreach (var pattern in patterns ?? Enumerable.Empty<IRPatternCase>())
            {
                if (pattern == null) continue;
                used |= TreeElementChecks(pattern.WhenGuard);
                used |= pattern switch
                {
                    IROrPatternCase or => GuardElementChecks(or.Alternatives),
                    IRTuplePatternCase tuple => GuardElementChecks(tuple.Elements),
                    _ => ElementCheck.None,
                };
            }
            return used;
        }

        /// <summary>The node kinds a guard's operator tree is rebuilt from, walked for a checked access.</summary>
        private static ElementCheck TreeElementChecks(IRValue value) => value switch
        {
            IRIndexerAccess ix => CheckOf(ix) | TreeElementChecks(ix.Collection) | TreeElementChecks(ix.Indices),
            IRLoad load => (load.Address is IRGetElementPtr gep && IsArrayElement(gep) ? ElementCheck.ArrayGet : ElementCheck.None)
                | TreeElementChecks(load.Address),
            IRGetElementPtr gep => TreeElementChecks(gep.BasePointer) | TreeElementChecks(gep.Indices),
            IRBinaryOp binary => TreeElementChecks(binary.Left) | TreeElementChecks(binary.Right),
            IRCast cast => TreeElementChecks(cast.Value),
            IRCall call => TreeElementChecks(call.Arguments),
            IRInstanceMethodCall call => TreeElementChecks(call.Object) | TreeElementChecks(call.Arguments),
            IRCompare compare => TreeElementChecks(compare.Left) | TreeElementChecks(compare.Right),
            IRIdentityCompare identity => TreeElementChecks(identity.Left) | TreeElementChecks(identity.Right),
            IRUnaryOp unary => TreeElementChecks(unary.Operand),
            _ => ElementCheck.None,
        };

        private static ElementCheck TreeElementChecks(IEnumerable<IRValue> values)
        {
            var used = ElementCheck.None;
            foreach (var v in values ?? Enumerable.Empty<IRValue>()) used |= TreeElementChecks(v);
            return used;
        }

        /// <summary>
        /// The provided exception classes the checked accesses throw, for
        /// <see cref="JsExceptionTypes.CollectRequired"/>: an uncaught throw must still find its class.
        /// </summary>
        internal static IEnumerable<string> ElementCheckExceptions(IRModule module)
        {
            var used = ElementChecksUsed(module);
            if ((used & (ElementCheck.ListGet | ElementCheck.ListSet)) != 0) yield return "ArgumentOutOfRangeException";
            if ((used & (ElementCheck.ArrayGet | ElementCheck.ArraySet)) != 0) yield return "IndexOutOfRangeException";
            if ((used & ElementCheck.DictionaryGet) != 0) yield return "KeyNotFoundException";
        }

        /// <summary>
        /// One helper per check, emitted only when used. In range, each is one comparison and the
        /// plain access; out of range, it throws the provided .NET class (<see cref="JsExceptionTypes"/>),
        /// so <c>Catch ex As ArgumentOutOfRangeException</c> catches it by <c>instanceof</c> and a
        /// catch-all's <c>Exception.Wrap</c> passes it through unchanged. The message is .NET's.
        ///
        /// <para>A List out of range is <c>ArgumentOutOfRangeException</c> and an array
        /// <c>IndexOutOfRangeException</c>, read and write alike — .NET's own split. A negative index
        /// fails the same test (<c>-1 &gt;= 0</c> is false), as does a NaN.</para>
        ///
        /// <para>A Dictionary read of a missing key is <c>KeyNotFoundException</c>, with the key in
        /// the message as .NET puts it (a Boolean key as <c>True</c>/<c>False</c>, as .NET prints it).</para>
        /// </summary>
        private void EmitElementCheckPrelude(IRModule module)
        {
            _elementChecksEmitted = ElementChecksUsed(module);
            if (_elementChecksEmitted == ElementCheck.None) return;

            var listThrow = $"throw new ArgumentOutOfRangeException(\"{ListIndexMessage}\");";
            var arrayThrow = $"throw new IndexOutOfRangeException(\"{ArrayIndexMessage}\");";

            void Helper(ElementCheck check, string signature, string inRange, string outOfRange)
            {
                if ((_elementChecksEmitted & check) == 0) return;
                Line($"function {signature} {{");
                _indentLevel++;
                Line(inRange);
                Line(outOfRange);
                _indentLevel--;
                Line("}");
            }

            Helper(ElementCheck.ListGet, $"{ListGetHelperName}(l, i)", "if (i >= 0 && i < l.length) return l[i];", listThrow);
            Helper(ElementCheck.ListSet, $"{ListSetHelperName}(l, i, v)", "if (i >= 0 && i < l.length) { l[i] = v; return; }", listThrow);
            Helper(ElementCheck.ArrayGet, $"{ArrayGetHelperName}(a, i)", "if (i >= 0 && i < a.length) return a[i];", arrayThrow);
            Helper(ElementCheck.ArraySet, $"{ArraySetHelperName}(a, i, v)", "if (i >= 0 && i < a.length) { a[i] = v; return; }", arrayThrow);
            Helper(ElementCheck.DictionaryGet, $"{DictionaryGetHelperName}(d, k)", "if (d.has(k)) return d.get(k);",
                "throw new KeyNotFoundException(\"The given key '\" + (typeof k === \"boolean\" ? (k ? \"True\" : \"False\") : String(k)) + \"' was not present in the dictionary.\");");
            Line();
        }

        /// <summary>
        /// The helper's name, after checking that <see cref="ElementChecksUsed"/> emitted it. A miss
        /// would be "__blListGet is not defined" at run time, so it is refused at build time instead
        /// (the <see cref="TextOf"/> rule).
        /// </summary>
        private string RequireElementHelper(ElementCheck check, string name)
        {
            if ((_elementChecksEmitted & check) == 0)
                throw new InvalidOperationException(
                    $"JavaScript backend: {name} is needed but ElementChecksUsed did not see it.");
            return name;
        }

        /// <summary>An array element READ: one checked level per index, <c>m(i, j)</c> → <c>get(get(m, i), j)</c>.</summary>
        private string ArrayElementRead(IRGetElementPtr gep)
        {
            var rendered = Expr(gep.BasePointer);
            foreach (var index in gep.Indices)
                rendered = $"{RequireElementHelper(ElementCheck.ArrayGet, ArrayGetHelperName)}({rendered}, {Expr(index)})";
            return rendered;
        }

        /// <summary>The <see cref="JsPrimitiveStatics"/> helpers, when any row is used (scanned, as above).</summary>
        private void EmitPrimitiveStaticsPrelude(IRModule module)
        {
            if (!JsPrimitiveStatics.IsUsed(module)) return;
            foreach (var line in JsPrimitiveStatics.Prelude.Replace("\r\n", "\n").TrimEnd('\n').Split('\n'))
                Line(line);
            Line();
        }

        private void EmitExceptionPrelude(IRModule module)
        {
            var required = JsExceptionTypes.CollectRequired(module);
            if (required.Count == 0) return;

            foreach (var name in required)
            {
                var baseName = JsExceptionTypes.BaseOf(name);
                if (baseName != null)
                {
                    Line($"class {name} extends {baseName} {{}}");
                    continue;
                }

                Line($"class {name} extends Error {{");
                _indentLevel++;
                Line("constructor(message) {");
                _indentLevel++;
                Line("super(message === undefined || message === null ? \"\" : String(message));");
                Line("this.name = new.target.name;");
                _indentLevel--;
                Line("}");
                Line("get Message() { return this.message; }");
                Line("ToString() { return this.name + \": \" + this.message; }");
                Line("static Wrap(e) {");
                _indentLevel++;
                Line($"if (e instanceof {name}) return e;");
                Line($"const wrapped = new {name}(e instanceof Error ? e.message : String(e));");
                Line("wrapped.InnerNative = e;");
                Line("return wrapped;");
                _indentLevel--;
                Line("}");
                _indentLevel--;
                Line("}");
            }

            Line();
        }

        /// <summary>
        /// Module-level <c>Dim</c>s as top-level <c>let</c>s.
        ///
        /// <para>MEASURED before this: <c>module.GlobalVariables</c> was never emitted, and a
        /// function's <c>n = n + 1</c> came out as <c>const n = ((n + 1) | 0)</c> — IRBuilder
        /// renames the result to the variable it assigns, and <see cref="Bind"/> knew only
        /// locals and members — so Node died with "Cannot access 'n' before initialization"
        /// from a build that reported success. <see cref="DeclareGlobals"/> is the other half:
        /// inside every body the globals count as declared, so that rename is an assignment.</para>
        ///
        /// <para>Only a CONSTANT initializer is lowered. IRBuilder evaluates a module-level
        /// initializer with no current function, so anything else has already lost its
        /// instructions (EmitInstruction drops them when there is no block) — a call or a
        /// <c>New</c> here would be a silently defaulted global. Refuse instead.</para>
        /// </summary>
        private void EmitGlobals(IRModule module)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var any = false;

            foreach (var g in module.GlobalVariables?.Values ?? Enumerable.Empty<IRVariable>())
            {
                if (g?.Name == null) continue;

                // JavaScript has ONE top-level scope; two modules' same-named globals would be
                // a duplicate `let` — a SyntaxError — or, mangled apart, a silent split.
                if (!seen.Add(g.Name))
                    throw NotYet($"two module-level variables named '{g.Name}' in one program");

                string init;
                switch (g.InitialValue)
                {
                    case null:
                        init = ArrayInitializer(g.Type) ?? TypeMapper.GetDefaultValue(g.Type);
                        break;
                    case IRConstant constant:
                        init = Expr(constant);
                        break;
                    default:
                        throw NotYet($"a module-level initializer for '{g.Name}' that is not a constant");
                }

                Line($"let {SanitizeName(g.Name)} = {init};");
                any = true;
            }

            if (any) Line();
        }

        /// <summary>
        /// A local's declaration initializer: a sized array's allocation, else the type's
        /// DEFAULT value. ⛔ Never a bare <c>let x;</c> — a BasicLang local is default-initialised
        /// (<c>Dim n As Integer</c> is 0), and a bare <c>let</c> is <c>undefined</c>, which
        /// propagates as NaN through arithmetic rather than raising. Fields and globals already
        /// defaulted; locals did not, and a read-before-write printed "undefined".
        /// </summary>
        private string LocalInitializer(TypeInfo type) =>
            ArrayInitializer(type) ?? TypeMapper.GetDefaultValue(type);

        /// <summary>
        /// Module-level Dims, in their OWN set — not in <see cref="_declaredNames"/>, which is
        /// the function's parameters and locals. The three are consulted in scope order by
        /// <see cref="Bind"/> and <see cref="VariableRef"/>: locals/parameters, then class
        /// members, then globals. Found by review: with the globals mixed into the declared
        /// set, a local sharing a global's name lost its <c>let</c>, and a field sharing a
        /// global's name was written as the global.
        /// </summary>
        private readonly HashSet<string> _globalNames = new HashSet<string>(StringComparer.Ordinal);

        private void DeclareGlobals()
        {
            _globalNames.Clear();
            foreach (var g in _module?.GlobalVariables?.Values ?? Enumerable.Empty<IRVariable>())
                if (g?.Name != null) _globalNames.Add(g.Name);
        }

        /// <summary>
        /// Names that resolve to <c>this.X</c> inside the method currently being emitted:
        /// the class's fields and properties, plus its bases'.
        /// </summary>
        private HashSet<string> _memberNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The events of the class being emitted, by name — what a <c>raise_X</c> call resolves against.</summary>
        private Dictionary<string, IREvent> _currentClassEvents = new Dictionary<string, IREvent>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// STATIC members in scope for the class being emitted, mapped to their DECLARING class's
        /// name. Per-class state like <see cref="_currentClassEvents"/>; see
        /// <see cref="StaticMemberOwners"/> for what it fixes.
        /// </summary>
        private Dictionary<string, string> _staticMemberOwners =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The class whose body is being emitted, else null — see <see cref="ReadOnlyAutoPropertySlot"/>.</summary>
        private IRClass _emittingClass;

        /// <summary>
        /// ⭐ #208: <c>C.$typeInit();</c> while emitting a class that has a <c>Shared Sub New</c>,
        /// else null — the statement every entry into the class's code begins with.
        ///
        /// <para>VB runs a type initializer LAZILY: once, at the first Shared member access or
        /// instance creation — not at program start. A JS <c>static { }</c> block would run it at
        /// class DEFINITION, before <c>Main</c>'s first statement, and (measured) that is not only
        /// a timing difference: a program that today prints <c>start | init | end</c> through a
        /// <c>New</c> would print <c>init | start | end</c>, and one whose initializer reads state
        /// <c>Main</c> sets first would read it too early (P16/P17 of #208). A static block can
        /// also hit the temporal dead zone of a class declared after it.</para>
        ///
        /// <para>So the class GUARDS ITSELF, and no access site changes: every Shared field,
        /// auto-property and event of the class becomes a static accessor pair over a <c>$</c>
        /// slot (<see cref="EmitGuardedStatic"/>), and every constructor, Shared method and Shared
        /// accessor body starts with the guard. Instance members need none — they are reachable
        /// only through an instance, whose constructor ran it. ⚠ A <c>$</c> cannot occur in a
        /// BasicLang identifier, so neither the slots nor <c>$typeInit</c> can collide with a
        /// user member. ⚠ One guard per JS class: a GENERIC class's initializer runs once, where
        /// .NET runs it once per closed type — JS erases the type arguments.</para>
        /// </summary>
        private string _typeInitGuard;

        /// <summary>#208: a Shared member of a class with a type initializer — storage in a
        /// <c>$Class$Name</c> slot, reached only through accessors that run the guard first (see
        /// <see cref="_typeInitGuard"/>). The slot's own initializer is a constant (IRBuilder
        /// refuses any other), so its running at definition rather than in the type initializer is
        /// unobservable.</summary>
        private void EmitGuardedStatic(string jsName, string init)
        {
            var slot = $"${_currentClassName}${jsName}";
            Line($"static {slot} = {init};");
            Line($"static get {jsName}() {{ {_typeInitGuard} return {_currentClassName}.{slot}; }}");
            Line($"static set {jsName}(value) {{ {_typeInitGuard} {_currentClassName}.{slot} = value; }}");
        }

        /// <summary>
        /// #208: the type initializer as <c>static $typeInit()</c>, run once through its own flag.
        /// The flag is set BEFORE the body, as the CLR marks a type initialized before running it:
        /// the body's own Shared accesses go through the guarded accessors and must not re-enter.
        /// A class with no declared constructor gets one here, because JS's implicit constructor
        /// would run no guard and <c>New C()</c> would not trigger the initializer.
        /// </summary>
        private void EmitTypeInitializer(IRClass irClass, HashSet<string> members)
        {
            Line($"static $typeInitRan = false;");
            EmitMemberBody("static $typeInit()", irClass.TypeInitializer, members,
                new List<string> { $"if ({_currentClassName}.$typeInitRan) return;", $"{_currentClassName}.$typeInitRan = true;" },
                isStatic: true, guard: null);

            if ((irClass.Constructors?.Count ?? 0) == 0)
            {
                Line("constructor() {");
                _indentLevel++;
                Line(_typeInitGuard);
                if (!string.IsNullOrEmpty(irClass.BaseClass)) Line("super();");
                _indentLevel--;
                Line("}");
            }
        }

        private void EmitClass(IRClass irClass, IRModule module)
        {
            _emittingClass = irClass;
            _currentClassEvents = new Dictionary<string, IREvent>(StringComparer.OrdinalIgnoreCase);
            foreach (var evt in irClass.Events ?? new List<IREvent>())
                if (evt?.Name != null) _currentClassEvents[evt.Name] = evt;

            _currentClassMethods = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            _staticMethodOwners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var current = irClass;
                while (current != null && seen.Add(current.Name))
                {
                    foreach (var m in current.Methods ?? new List<IRMethod>())
                    {
                        if (m?.Name == null) continue;

                        // ⛔ The STATIC half of this walk used to be simply dropped, and an
                        // unqualified sibling call fell through to a BARE name: `Helper()`
                        // inside the class, which is a ReferenceError because a member body is
                        // not a top-level function. It compiled clean and died at run time.
                        // Statics are keyed to their DECLARING class, instance methods to
                        // `this` — see MethodReference.
                        if (m.IsStatic)
                        {
                            if (!_staticMethodOwners.ContainsKey(m.Name))
                                _staticMethodOwners[m.Name] = current.Name;
                        }
                        else if (!_currentClassMethods.ContainsKey(m.Name))
                        {
                            _currentClassMethods[m.Name] = m.Name;
                        }
                    }
                    if (string.IsNullOrEmpty(current.BaseClass)) break;
                    module.Classes.TryGetValue(current.BaseClass, out current);
                }
            }

            _currentClassName = SanitizeName(irClass.Name);
            var header = $"class {_currentClassName}";
            if (!string.IsNullOrEmpty(irClass.BaseClass))
                header += $" extends {ClassReference(irClass.BaseClass)}";

            // Interfaces and generic parameters ERASE — JS has neither.
            Line(header + " {");
            _indentLevel++;

            var members = MemberNames(irClass, module);
            _staticMemberOwners = StaticMemberOwners(irClass, module);
            _typeInitGuard = irClass.TypeInitializer != null ? $"{_currentClassName}.$typeInit();" : null;

            foreach (var field in irClass.Fields ?? new List<IRField>())
            {
                // IRField.Initializer is a constant or null — IRBuilder drops every
                // non-constant initializer, so `Private items As New List(...)` arrives null
                // with nothing constructing it anywhere.
                var init = field.Initializer != null
                    ? Expr(field.Initializer)
                    : ArrayInitializer(field.Type) ?? TypeMapper.GetDefaultValue(field.Type);
                if (field.IsStatic && _typeInitGuard != null)
                    EmitGuardedStatic(SanitizeName(field.Name), init);
                else
                    Line($"{(field.IsStatic ? "static " : "")}{SanitizeName(field.Name)} = {init};");
            }

            // An event is a list of handlers on the INSTANCE: AddHandler pushes, RemoveHandler takes the
            // last match out, RaiseEvent iterates a copy (see TryEventCall). Per instance, so two objects
            // of the class have separate subscribers, and a list so a handler added twice fires twice.
            foreach (var evt in irClass.Events ?? new List<IREvent>())
            {
                if (evt.IsStatic && _typeInitGuard != null)
                    EmitGuardedStatic(SanitizeName(evt.Name), "[]");
                else
                    Line($"{(evt.IsStatic ? "static " : "")}{SanitizeName(evt.Name)} = [];");
            }

            foreach (var prop in irClass.Properties ?? new List<IRProperty>())
                EmitProperty(irClass, prop, members);

            foreach (var ctor in irClass.Constructors ?? new List<IRConstructor>())
                EmitConstructor(irClass, ctor, members);

            if (irClass.TypeInitializer != null)
                EmitTypeInitializer(irClass, members);

            foreach (var method in irClass.Methods ?? new List<IRMethod>())
                EmitMethod(irClass, method, members);

            _typeInitGuard = null;

            _indentLevel--;
            Line("}");

            _currentClassName = null;
            _currentClassEvents = new Dictionary<string, IREvent>(StringComparer.OrdinalIgnoreCase);
            _currentClassMethods = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            _staticMemberOwners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            _staticMethodOwners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            _emittingClass = null;
        }

        /// <summary>
        /// Fields, properties and events of a class AND of its bases — the set an unqualified
        /// reference inside a method must resolve to <c>this.</c>.
        ///
        /// <para>⛔ #151: a chain that ends in a PROVIDED exception class
        /// (<see cref="JsExceptionTypes"/>) also inherits that class's <c>Message</c> getter. The walk
        /// used to stop at the first base that is not a user class, so a bare <c>Message</c> inside
        /// <c>Class MyErr : Inherits Exception</c> emitted the bare name — a ReferenceError from a
        /// green build. <c>Message</c> is the one member the runtime class defines
        /// (<see cref="EmitExceptionPrelude"/>); nothing else is claimed.</para>
        /// </summary>
        private static HashSet<string> MemberNames(IRClass irClass, IRModule module)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var current = irClass;
            while (current != null && seen.Add(current.Name))
            {
                foreach (var f in current.Fields ?? new List<IRField>())
                    if (f?.Name != null) names.Add(f.Name);
                foreach (var p in current.Properties ?? new List<IRProperty>())
                    if (p?.Name != null) names.Add(p.Name);
                foreach (var e in current.Events ?? new List<IREvent>())
                    if (e?.Name != null) names.Add(e.Name);

                if (string.IsNullOrEmpty(current.BaseClass)) break;
                var baseName = current.BaseClass;
                if (!module.Classes.TryGetValue(baseName, out current) && JsExceptionTypes.IsProvided(baseName))
                    names.Add("Message");
            }

            return names;
        }

        /// <summary>
        /// Every STATIC member name in scope for <paramref name="irClass"/>, mapped to the JS name
        /// of the class that DECLARES it.
        ///
        /// <para>⛔ Without this a Shared member was read and written through <c>this</c>. The class
        /// emitted <c>static K = 9;</c> and its methods emitted <c>this.K</c> — which is undefined
        /// for a JS static, so a read answered <b>undefined</b> and a write silently created an
        /// INSTANCE property shadowing nothing. Measured: <c>a.Bump()</c> then <c>b.Read()</c> on
        /// two instances printed <b>undefined</b> on JavaScript where C++ printed <b>7</b>, so
        /// Shared did not mean shared. A single-instance probe hides it — the write's own instance
        /// property reads back fine, which is why this needs two objects to show.</para>
        ///
        /// <para>⚠ The DECLARING class, not the current one, because a write must land where the
        /// field lives: JS resolves a static READ up the prototype chain, but
        /// <c>Derived.K = 7</c> creates a NEW static on Derived and leaves Base's untouched. First
        /// writer wins while walking up, so a nearer class shadows a farther one — the same
        /// precedence <see cref="MemberNames"/> gives instance members.</para>
        /// </summary>
        private static Dictionary<string, string> StaticMemberOwners(IRClass irClass, IRModule module)
        {
            var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var current = irClass;
            while (current != null && seen.Add(current.Name))
            {
                foreach (var f in current.Fields ?? new List<IRField>())
                    if (f?.Name != null && f.IsStatic && !owners.ContainsKey(f.Name))
                        owners[f.Name] = current.Name;
                foreach (var p in current.Properties ?? new List<IRProperty>())
                    if (p?.Name != null && p.IsStatic && !owners.ContainsKey(p.Name))
                        owners[p.Name] = current.Name;
                foreach (var e in current.Events ?? new List<IREvent>())
                    if (e?.Name != null && e.IsStatic && !owners.ContainsKey(e.Name))
                        owners[e.Name] = current.Name;

                if (string.IsNullOrEmpty(current.BaseClass)) break;
                module.Classes.TryGetValue(current.BaseClass, out current);
            }

            return owners;
        }

        /// <summary>
        /// The reference a member name lowers to inside a class body: <c>Owner.X</c> for a STATIC
        /// member, <c>this.X</c> otherwise. One place, so a read and a write cannot disagree.
        /// </summary>
        private string MemberReference(string rawName, string jsName) =>
            _staticMemberOwners.TryGetValue(rawName, out var owner)
                ? $"{SanitizeName(owner)}.{jsName}"
                : $"this.{jsName}";

        /// <summary>
        /// ⭐ #150: the storage slot behind an Overridable / Overrides AUTO-property, or null for
        /// any other property. Such a property is ACCESSOR-BACKED (a derived class's accessor may
        /// run in its place), so it cannot be a plain class field: a field is an OWN data property
        /// of the instance, and an own property shadows every accessor on the prototype chain.
        /// Measured: `V = 10` inside the base, or `x.V = 5` through a base-typed variable, wrote
        /// the base's field and never ran the derived Set — every other backend runs it.
        ///
        /// <para>The slot is named by its DECLARING class, so a derived auto-override keeps its
        /// own storage apart from the base's, as .NET's two backing fields are. ⚠ A `$` cannot
        /// occur in a BasicLang identifier (the lexer has no such character), so the name cannot
        /// collide with a user member.</para>
        /// </summary>
        private static string AutoPropertySlot(IRClass owner, IRProperty prop) =>
            owner != null && prop != null && prop.Getter == null && prop.Setter == null
            && !prop.IsStatic && (prop.IsVirtual || prop.IsOverride)
                ? $"${SanitizeName(owner.Name)}${SanitizeName(prop.Name)}"
                : null;

        private void EmitProperty(IRClass owner, IRProperty prop, HashSet<string> members)
        {
            // Both accessors null is an AUTO-PROPERTY: a plain class field, which makes the
            // same `obj.X` spelling work for reads and writes.
            if (prop.Getter == null && prop.Setter == null)
            {
                // An Overridable one is a get/set pair over its slot instead (AutoPropertySlot):
                // prototype accessors, which a derived class's accessors override.
                if (AutoPropertySlot(owner, prop) is string slot)
                {
                    var name = SanitizeName(prop.Name);
                    var init = TypeMapper.GetDefaultValue(prop.Type);

                    // ⚠ A DERIVED class's fields are installed only after `super()` returns, and
                    // the base's constructor may already have written this slot through the
                    // dispatching setter (`V = 4` in Sub New, overridden here). .NET's backing
                    // field exists from allocation and keeps that write, so the initializer keeps
                    // it too rather than resetting it. A `#private` slot is not an option for the
                    // same reason: writing one before it is installed is a TypeError.
                    Line(string.IsNullOrEmpty(owner.BaseClass)
                        ? $"{slot} = {init};"
                        : $"{slot} = \"{slot}\" in this ? this.{slot} : {init};");
                    if (!prop.IsWriteOnly)
                        Line($"get {name}() {{ return this.{slot}; }}");
                    if (!prop.IsReadOnly)
                        Line($"set {name}(value) {{ this.{slot} = value; }}");
                    return;
                }

                // #210: a SHARED initializer, spelled and placed as a Shared field's is (Expr) — in
                // the guarded `$C$P` slot when the class has a type initializer (#208), so it is set
                // before the `Shared Sub New` body runs. Null for an instance property, whose
                // initializer is a store in its constructor.
                var initial = prop.Initializer != null ? Expr(prop.Initializer) : TypeMapper.GetDefaultValue(prop.Type);
                if (prop.IsStatic && _typeInitGuard != null)
                    EmitGuardedStatic(SanitizeName(prop.Name), initial);
                else
                    Line($"{(prop.IsStatic ? "static " : "")}{SanitizeName(prop.Name)} = {initial};");
                return;
            }

            // ⛔ `static` WAS MISSING HERE, though the auto-property arm above has always had it.
            // A `Shared` property emitted INSTANCE accessors, so nothing reached them: reading
            // `Box.P` answered `undefined` (the getter lives on the prototype, not the class), and
            // `Box.P = 7` did not call the setter at all — it quietly created a plain own-property
            // on the class. The backing field was never touched.
            //
            // ⛔ A READ-WRITE Shared property therefore LOOKED CORRECT while doing nothing: the
            // write created `Box.P` and the read handed the same value back. Measured with a setter
            // that doubles — `Box.P = 7` then reading both the property and the backing field gave
            // `7|0` where every other backend gives `14|14`. Only a setter with an observable
            // effect can tell the two apart, which is why the tests use one.
            var modifier = prop.IsStatic ? "static " : "";
            var guard = prop.IsStatic ? _typeInitGuard : null;   // #208

            if (prop.Getter != null && !prop.IsWriteOnly)
                EmitMemberBody($"{modifier}get {SanitizeName(prop.Name)}()", prop.Getter, members,
                    isStatic: prop.IsStatic, guard: guard);

            // The setter's implementation already has a parameter named `value`, so the JS
            // accessor's parameter name matches for free.
            if (prop.Setter != null && !prop.IsReadOnly)
                EmitMemberBody($"{modifier}set {SanitizeName(prop.Name)}(value)", prop.Setter, members,
                    isStatic: prop.IsStatic, guard: guard);
        }

        private void EmitConstructor(IRClass irClass, IRConstructor ctor, HashSet<string> members)
        {
            var impl = ctor.Implementation;
            if (impl == null) return;

            // ⛔ ctor.Parameters is ALWAYS EMPTY — reading it yields a zero-arg constructor
            // that ignores every argument. Parameters live on the implementation.
            var parameters = string.Join(", ", impl.Parameters.ConvertAll(p => SanitizeName(p.Name)));

            // ⭐ ADR-0016 D1: `super(...)` is where the IR puts the base call. JavaScript may run
            // statements before super() as long as they never touch `this`, and D4 (BC31095/6)
            // guarantees no MyBase.New argument does — so a computed or lambda argument's
            // PROLOGUE is emitted as ordinary statements (declarations, temporaries, an
            // AndAlso's branches) and `super(...)` follows it in place. A base call with nothing
            // before it keeps the old spelling: `super(...)` first, then the declarations —
            // byte-identical for every constructor whose arguments are parameters and literals.
            var prologue = new List<string>();
            IRBaseConstructorCall superFirst = null;
            if (!string.IsNullOrEmpty(irClass.BaseClass))
            {
                var baseCall = ctor.BaseCall;
                if (baseCall == null)
                    prologue.Add("super();");
                else if (ReferenceEquals(FirstInstruction(impl), baseCall))
                    superFirst = baseCall;
            }

            // #208: the guard runs FIRST, before super() — VB runs a derived class's type
            // initializer before the base constructor triggers the base's (P15). Legal before
            // super(): it never touches `this`.
            EmitMemberBody($"constructor({parameters})", impl, members, prologue, superFirst: superFirst,
                guard: _typeInitGuard);
        }

        /// <summary>The first instruction of <paramref name="impl"/>'s entry block, or null.</summary>
        private static IRInstruction FirstInstruction(IRFunction impl) =>
            (impl.EntryBlock ?? impl.Blocks?.FirstOrDefault())?.Instructions.FirstOrDefault(i => i != null);

        /// <summary>The <c>super(...)</c> statement for <paramref name="baseCall"/>. Rendered inside the
        /// constructor's own context (<see cref="EmitMemberBody"/>), so a lambda argument that assigns
        /// a parameter assigns it — rendered before that context existed, the arrow function saw no
        /// declared <c>p</c> and emitted <c>const p = …</c>, a TDZ ReferenceError (#170, B1).</summary>
        private string SuperCall(IRBaseConstructorCall baseCall)
        {
            // ByRef re-checked from the call's own flags (#144), as InstanceCall does — defence in
            // depth behind JsCapabilityChecker's constructor-call walk. A copy-in temporary
            // (IRVariable.IsByRefCopyIn) is passed by value: VB discards its write-back anyway.
            if (JsCapabilityChecker.PassesStorageByRef(baseCall.Args, baseCall.ByRefArguments))
                throw JsCapabilityChecker.ByRefArgumentRejection("MyBase.New");
            return $"super({string.Join(", ", baseCall.Args.Select(Expr))});";
        }

        /// <summary>The base call a constructor emits FIRST (nothing precedes it in the IR); skipped
        /// by the walk, which would otherwise write it twice.</summary>
        private IRBaseConstructorCall _superFirst;

        /// <summary>
        /// ADR-0016 D1: a base call with a PROLOGUE before it — the statements evaluating its
        /// arguments — is emitted in place, after them.
        /// </summary>
        public void Visit(IRBaseConstructorCall baseConstructorCall)
        {
            if (ReferenceEquals(baseConstructorCall, _superFirst)) return;
            Line(SuperCall(baseConstructorCall));
        }

        private void EmitMethod(IRClass irClass, IRMethod method, HashSet<string> members)
        {
            var impl = method.Implementation;

            // An abstract method has no body. Emitting an EMPTY one would silently override
            // the base's real implementation, so omit the member entirely.
            if (impl == null || method.IsAbstract) return;

            // ⛔ Implementation is bound with Functions.LastOrDefault(), so a method whose
            // body declares a lambda gets the LAMBDA's function instead — a pre-existing
            // compiler defect that would emit a scrambled class. Refuse rather than emit it.
            if (impl.IsLambda)
                throw NotYet($"a lambda inside method '{irClass.Name}.{method.Name}' (IRMethod.Implementation binds to the lambda)");

            var parameters = string.Join(", ", impl.Parameters.ConvertAll(p => SanitizeName(p.Name)));
            EmitMemberBody($"{(method.IsStatic ? "static " : "")}{SanitizeName(method.Name)}({parameters})",
                impl, members, isStatic: method.IsStatic, guard: method.IsStatic ? _typeInitGuard : null);
        }

        /// <summary>
        /// Emits a class member's body, with member names resolving to this.X.
        ///
        /// <para><paramref name="isStatic"/> is what stops an unqualified call to an INSTANCE
        /// sibling from being rewritten to <c>this.X()</c> inside a <c>Shared</c> member, where
        /// <c>this</c> is the CLASS and the call would be a TypeError. That shape is invalid VB
        /// the front end currently accepts (see MethodReference); emitting a plausible-looking
        /// <c>this.</c> call for it would hide the gap rather than leave it visible.</para>
        /// </summary>
        private void EmitMemberBody(string signature, IRFunction impl, HashSet<string> members,
            List<string> prologue = null, bool isStatic = false, IRBaseConstructorCall superFirst = null,
            string guard = null)
        {
            var savedMembers = _memberNames;
            _memberNames = members;
            var savedStatic = _inStaticMember;
            _inStaticMember = isStatic;

            CollectUsedOperands(impl);
            _currentFunction = impl;
            _emitted.Clear();
            _selectCount = 0;
            _loopEnds.Clear();
            _pendingMerges.Clear();
            _forEachEnds.Clear();
            _boundNames.Clear();
            _sequenceValued.Clear();

            Line(signature + " {");
            _indentLevel++;

            // #208: the type-initializer guard, first — before an iterator's wrapper (calling a
            // Shared iterator triggers the initializer, not its first MoveNext) and before super().
            if (guard != null) Line(guard);

            // An Iterator member returns a re-iterable wrapper around its body, as a free Iterator
            // Function does (see OpenIteratorBody) — before this it emitted a plain method holding
            // `yield`, a SyntaxError that stopped the whole file loading (#145).
            var reiterable = IsReiterableIterator(impl);
            var iterParameters = string.Join(", ", (impl.Parameters ?? new List<IRVariable>()).ConvertAll(p => SanitizeName(p.Name)));
            var savedBaseHome = _iteratorBaseHome;
            if (reiterable)
            {
                OpenIteratorBody(iterParameters);
                _iteratorBaseHome = _currentClassName == null ? null
                    : isStatic ? _currentClassName : _currentClassName + ".prototype";
            }

            // The parameters are declared BEFORE the prologue is written, so a `super(...)` argument
            // renders in this member's own scope (see SuperCall).
            _declaredNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in impl.Parameters ?? new List<IRVariable>())
                _declaredNames.Add(p.Name);

            foreach (var line in prologue ?? new List<string>()) Line(line);
            _superFirst = superFirst;
            if (superFirst != null) Line(SuperCall(superFirst));

            _perIter = PerIterationPlan.Build(_module, impl);
            foreach (var local in impl.LocalVariables ?? new List<IRVariable>())
            {
                if (!_declaredNames.Add(local.Name)) continue;
                DeclareLocal(local);
            }

            // Globals after the locals — see Visit(IRFunction) for why the order matters.
            DeclareGlobals();

            EmitStructured(impl.EntryBlock ?? impl.Blocks?.FirstOrDefault());
            _superFirst = null;

            if (reiterable) CloseIteratorBody(iterParameters);
            _iteratorBaseHome = savedBaseHome;

            _indentLevel--;
            Line("}");

            _currentFunction = null;
            _memberNames = savedMembers;
            _inStaticMember = savedStatic;
        }

        /// <summary>
        /// A module that defines Main runs it. Unlike C#, JS has no implicit entry point —
        /// without this the emitted file declares functions and does nothing.
        ///
        /// <para>⛔⛔ Then the page's FORM starts (owner decision 2026-09-28: Sub Main in a web
        /// project with forms is STARTUP, like WinForms — Main first, so what it adds to the page
        /// is there, then the form, as <c>Application.Run(New Form1)</c>). The rule is
        /// <see cref="global::BasicLang.Forms.FormAssetEmitter.IsStartupDispatch"/>; the generated dispatch exists
        /// only in a build with forms. With no Main the form starts on load. Before this, nothing
        /// called the dispatch unless Main did, the build said so only as warning BL8018, and the
        /// owner's page loaded blank.</para>
        ///
        /// <para>⛔ ONLY when no user code calls the dispatch itself (<see cref="UserCodeCallsDispatch"/>):
        /// such a user chose when the form starts. The dispatch also runs once per page, so two
        /// user calls never build two forms.</para>
        ///
        /// <para>⚠ After Main RETURNS: an <c>Async Sub Main</c> with no dispatch call of its own
        /// returns at its first Await and the form starts there. ⚠ A Main that THROWS stops the
        /// script, so the form never starts — as a WinForms Main that throws before
        /// <c>Application.Run</c> never shows its form.</para>
        /// </summary>
        private void EmitEntryPoint(IRModule module)
        {
            if (!_options.GenerateMainMethod) return;

            var main = module.Functions.FirstOrDefault(
                f => string.Equals(f.Name, "Main", StringComparison.OrdinalIgnoreCase));
            if (main != null)
            {
                Line($"{SanitizeName(main.Name)}();");
            }

            foreach (var irClass in module.Classes.Values)
            {
                if (irClass.IsExtern) continue;

                var dispatch = irClass.Methods.FirstOrDefault(
                    m => global::BasicLang.Forms.FormAssetEmitter.IsStartupDispatch(irClass.Name, m.Name, m.IsStatic));
                if (dispatch == null) continue;

                // ⛔⛔ Only when NO user code calls it (review of 27af2e46). A user who calls the
                // dispatch chose WHEN the form starts — after an Await in an Async Main, from a
                // button, from a timer — and BL8018 told every user to write that call, so such
                // projects exist. Starting it here anyway pre-empted them: an Async Main returns at
                // its first Await, the form started there, and the user's own later call was a
                // no-op under the once-per-page guard. Asked of the IR, so a mention in a comment
                // or a string is not a call. (The old BL8018 text match asked the same question.)
                if (UserCodeCallsDispatch(module, irClass, dispatch.Name)) return;

                Line($"{SanitizeName(irClass.Name)}.{SanitizeName(dispatch.Name)}();");
                return;
            }
        }

        /// <summary>
        /// True when any function OUTSIDE <paramref name="dispatchClass"/> — Main, a module Sub, a
        /// class method, a handler, a lambda — calls <paramref name="methodName"/>. The generated
        /// class's own bodies are excluded: the dispatch does not call itself, and a future helper
        /// on that class calling it is not the USER choosing when the form starts.
        /// </summary>
        private static bool UserCodeCallsDispatch(IRModule module, IRClass dispatchClass, string methodName)
        {
            var own = new HashSet<IRFunction>(dispatchClass.Methods
                .Select(m => m.Implementation)
                .Where(f => f != null));

            bool Names(string? name) =>
                name != null &&
                (string.Equals(name, methodName, StringComparison.OrdinalIgnoreCase) ||
                 name.EndsWith("." + methodName, StringComparison.OrdinalIgnoreCase));

            // ⛔ A REFERENCE counts as a call (re-review of 4d064773): `AddressOf VgsForms.VgsDispatchForm`
            // handed to a button or stored in an Action is the user deciding when, exactly as a call is —
            // but it lowers to an AddressOf unary over the method's name, not a call node. Missed, the form
            // auto-started on load and the user's click was a no-op under the once-per-page guard.
            bool Calls(IRValue? value) => value switch
            {
                IRCall call => Names(call.FunctionName) || (call.Arguments?.Any(Calls) ?? false),
                IRInstanceMethodCall call => Names(call.MethodName) || (call.Arguments?.Any(Calls) ?? false),
                IRUnaryOp { Operation: UnaryOpKind.AddressOf } reference => reference.Operand switch
                {
                    IRVariable v => Names(v.Name),
                    IRFieldAccess f => Names(f.FieldName),
                    _ => false,
                },
                _ => false,
            };

            foreach (var function in module.Functions)
            {
                if (own.Contains(function)) continue;

                foreach (var block in function.Blocks ?? Enumerable.Empty<BasicBlock>())
                    foreach (var instruction in block.Instructions ?? Enumerable.Empty<IRInstruction>())
                    {
                        var found = instruction switch
                        {
                            IRValue value => Calls(value),
                            IRAssignment assignment => Calls(assignment.Value),
                            IRStore store => Calls(store.Value),
                            _ => false,
                        };

                        if (found) return true;
                    }
            }

            return false;
        }

        // ------------------------------------------------------------------
        // Expression rendering
        //
        // Separate from the visitors on purpose: IIRVisitor returns void, so it can emit
        // STATEMENTS but cannot produce the string an enclosing expression needs. Same
        // split ImprovedCSharpCodeGenerator uses.
        // ------------------------------------------------------------------

        private string Expr(IRValue value)
        {
            switch (value)
            {
                case null:
                    return "null";
                case IRConstant c:
                    return Constant(c);
                // A lambda reaches its use site as a VARIABLE naming the synthesized function.
                case IRVariable lam when IsLambdaRef(lam, out var lambdaFn):
                    return RenderLambda(lambdaFn);

                case IRVariable v:
                    return VariableRef(v);

                // These are IRValues that ALSO appear as entries in block.Instructions, so
                // their visitor has already emitted `const <name> = ...`. Referencing them by
                // name keeps evaluation order intact; re-rendering the operand tree inline
                // would evaluate side effects twice and, worse, silently drop an optimizer
                // rewrite that re-pointed the node.
                case IRBinaryOp b:
                    return Bound(b) ? BoundRef(b) : BinaryExprInline(b);
                case IRCompare c2:
                    return Bound(c2) ? BoundRef(c2) : CompareExprInline(c2);
                case IRIdentityCompare identity:
                    return Bound(identity) ? BoundRef(identity) : IdentityText(identity, ExprInline);
                case IRUnaryOp u:
                    return Bound(u) ? BoundRef(u) : UnaryText(u, ExprInline(u.Operand));
                case IRCall call:
                    return Bound(call) ? BoundRef(call) : CallExpr(call);

                // ⛔ A gep is a POINTER, and it is rendered INLINE as an L-value rather than
                // bound to a temp. Materialising it as a value (`const t1 = a[0];`) makes a
                // following IRStore write to the TEMP and silently drops the array write —
                // this repo has already measured that exact bug, where C++ printed 0 where C#
                // printed 5. Safe to inline because a gep's operands are a base and indices,
                // with no side effects; do not extend inlining to nodes that have any.
                case IRGetElementPtr gep:
                    return ElementAccess(gep);
                // #207: an array element READ is bounds-checked; the gep itself stays the plain
                // L-value above (a store goes through Visit(IRStore), which checks its own way).
                case IRLoad { Address: IRGetElementPtr elementGep } when IsArrayElement(elementGep):
                    return ArrayElementRead(elementGep);
                case IRLoad load:
                    return Expr(load.Address);

                // IRBuilder gives an array local a memory slot named `<name>_addr` (only arrays:
                // see Visit(VariableDeclarationNode)). In JavaScript the slot IS the local, as the
                // C# backend also renders it. ⛔ Unhandled, an initialised array local —
                // `Dim a[] As Integer = {1, 2}` — failed the build ("IRAlloca (as an expression)").
                case IRAlloca alloca:
                    return SanitizeName(alloca.Name != null && alloca.Name.EndsWith("_addr", StringComparison.Ordinal)
                        ? alloca.Name.Substring(0, alloca.Name.Length - "_addr".Length)
                        : alloca.Name);

                // `.Length` on an array OR a string. The rename to lowercase is MANDATORY:
                // JavaScript has no `.Length`, and reading it yields `undefined` with no
                // error, which then propagates as NaN through arithmetic. Matched
                // case-insensitively, as the C++ backend does.
                case IRFieldAccess fa when IsLengthAccess(fa):
                    return $"{Expr(fa.Object)}.length";

                // ⛔ These are IRValues that ALSO appear in block.Instructions, so their
                // visitor has already bound them. Referring to the NAME is not a nicety: a
                // `new` or a call RE-RENDERED here would run a SECOND time — measured, a
                // constructor printed twice. Only render inline when nothing bound it.
                //
                // Fields and properties share one node (there is no IRPropertyAccess), which
                // is exactly right for JS: a get/set accessor makes both spellings work.
                case IRFieldAccess fa:
                    return Bound(fa) ? SanitizeName(fa.Name) : FieldAccess(fa);

                case IRNewObject n:
                    return Bound(n) ? BoundRef(n) : NewObject(n);

                case IRInstanceMethodCall mc:
                    return Bound(mc) ? BoundRef(mc) : InstanceCall(mc);

                case IRIndexerAccess ix:
                    return Bound(ix) ? SanitizeName(ix.Name) : IndexerAccess(ix);

                case IRAwait aw:
                    return Bound(aw) ? BoundRef(aw) : AwaitExpr(aw);

                // The ONLY non-virtual dispatch in the language. Everything else is
                // prototype dispatch, which is virtual by default and already matches
                // VB's Overridable/Overrides.
                case IRBaseMethodCall bc:
                    return Bound(bc) ? BoundRef(bc) : BaseCall(bc);

                // The inline-renderer twin of Visit(IRCast) — see TryNumericCast for what each
                // numeric shape renders as and why narrowing is not a no-op here.
                //
                // ⛔ BOTH ARMS ARE REQUIRED. The renderer rebuilds operand trees rather than
                // looking names up, so patching only the statement form left `a / b` throwing
                // from RenderBinary the moment the division sat inside a larger expression.
                // Any cast that is NOT numeric still throws, on both paths.
                case IRCast c when TryNumericCast(c, out var castRendered) || TryReferenceCast(c, out castRendered):
                    return Bound(c) ? SanitizeName(c.Name) : castRendered;

                // Task 24a. See Visit(IRArrayAlloc). BOUND is the ordinary path — the M4 shape
                // passes the temp as a call argument AFTER its stores, so the name is declared.
                //
                // ⛔ UNBOUND WITH ELEMENTS IS NOT A RENDERING CHOICE, IT IS A DROPPED PROGRAM.
                // The whole compiler builds an IRArrayAlloc in exactly one place —
                // Visit(CollectionInitializerNode), IRBuilder.cs:1926 — which emits the alloc and
                // then exactly Size IRArrayStores through the SAME EmitInstruction. So when
                // `_suppressEmit` swallows the alloc (a `When` guard: IRBuilder.cs:349, set at
                // :2883-2885) it swallowed every element store with it, and `new Array(Size)`
                // renders a SPARSE array of holes wearing the right length. MEASURED through the
                // real CLI: `Case Is > 0 When Total(New Integer() {1, 2}) = 3` built clean, emitted
                // `Total(new Array(2))`, and node printed the ELSE arm — iterating two holes sums
                // to 0, not 3. The C# backend is LOUD on that same source (`Total(t0)` with t0
                // declared nowhere, CS0103), and the doctrine at :823-825 is that an unrenderable
                // shape THROWS rather than falling back to something plausible.
                //
                // ⚠ Size == 0 is deliberately NOT refused. `New Integer() {}` has no element
                // stores to lose, so `new Array(0)` IS the whole value; MEASURED, that program
                // builds and prints the correct arm today, and throwing would regress a working
                // shape to buy nothing. Size > 0 is therefore the exact condition for "stores
                // were suppressed", not an approximation of it.
                case IRArrayAlloc alloc:
                    if (Bound(alloc)) return BoundRef(alloc);
                    if (alloc.Size == 0) return ArrayAlloc(alloc);
                    // A guard's allocation carries its elements (IRArrayAlloc.InlineElements): a
                    // JS array literal is exactly the value. An allocation without them still
                    // lost its stores and is refused below.
                    if (alloc.InlineElements != null)
                        return "[" + string.Join(", ", alloc.InlineElements.Select(Expr)) + "]";
                    throw NotYet(
                        "IRArrayAlloc with unemitted element stores (an array literal inside a "
                        + "`When` guard — IRBuilder suppresses the allocation and its element "
                        + "stores together, so rendering it here would silently produce an array "
                        + "of holes)");

                default:
                    throw NotYet(value.GetType().Name + " (as an expression)");
            }
        }

        /// <summary>
        /// Renders a value INLINE, rebuilding its operand tree instead of referring to a name.
        ///
        /// <para>Needed for <c>Select Case</c> pattern operands and <c>When</c> guards. IRBuilder
        /// builds a guard's expression with emission SUPPRESSED, so its nodes never appear in
        /// any block and no <c>const</c> was ever emitted for them — the ordinary by-name path
        /// would render an identifier that exists nowhere, giving a ReferenceError from a build
        /// that succeeded. Range bounds and case constants are NOT suppressed, but rendering
        /// them inline too costs nothing and keeps one path for all pattern operands.</para>
        ///
        /// <para>⛔ Pattern operands carry a NULL Type — the analyzer never visits case
        /// patterns — so nothing here may consult <c>value.Type</c>.</para>
        /// </summary>
        private string ExprInline(IRValue value)
        {
            switch (value)
            {
                case null: return "null";
                case IRConstant c: return Constant(c);
                // ⛔ A FIFTH `::` site, and the only one that is not a "name rendering" method by
                // name. `Case mathlib::kAnswer` / `Case Is > 0 When ::isValid(y)` reach the output
                // ONLY through here — pattern operands never appear in any block, so no other
                // renderer sees them. ForeignFeatureChecker used to catch these via the operand
                // scan; that scan is now skipped for this backend, so without this line a foreign
                // case constant would emit as `mathlibkAnswer`.
                //
                // ForeignName reads only the NAME, never .Type — which is what makes it usable
                // here: pattern operands carry a NULL Type (the analyzer never visits them).
                case IRVariable v when ForeignName(v.Name, out var foreign): return foreign;
                case IRVariable v: return SanitizeName(v.Name);
                case IRBinaryOp b: return BinaryExprInline(b);
                case IRCompare cm: return CompareExprInline(cm);
                case IRIdentityCompare identity: return IdentityText(identity, ExprInline);
                case IRUnaryOp u: return UnaryText(u, ExprInline(u.Operand));
                default:
                    // A call inside a guard WAS emitted (only the guard's own operator tree is
                    // suppressed), so the by-name path is right for it.
                    return Expr(value);
            }
        }

        /// <summary>
        /// Renders a binary operation. Every arm is deliberate — an unmapped kind THROWS
        /// rather than falling back to a plausible operator, because the failure mode of a
        /// wrong arm here is a program that runs and computes the wrong number.
        /// </summary>
        private string BinaryExpr(IRBinaryOp op) => RenderBinary(op, Expr);
        private string BinaryExprInline(IRBinaryOp op) => RenderBinary(op, ExprInline);

        /// <summary>
        /// True for the BasicLang types that are 32-bit-or-narrower signed integers, whose
        /// arithmetic must wrap to int32 to match every other backend and the IR optimizer.
        ///
        /// <para>Deliberately NOT true for Double/Single/Decimal (they are genuinely
        /// floating-point and coercing them would truncate every fraction), nor for Long —
        /// which BL7003 refuses outright, because a 64-bit integer has no exact JavaScript
        /// representation at all.</para>
        /// </summary>
        private static bool IsInt32(TypeInfo type) => type?.Name switch
        {
            "Integer" or "Short" or "Byte" or "SByte" or "UShort" => true,
            _ => false
        };

        /// <summary>
        /// <paramref name="int32"/> (an expression already wrapped to int32) wrapped again to
        /// the NARROW integral <paramref name="type"/>: sign-extended for Short / SByte, masked
        /// for UShort / Byte; unchanged for Integer.
        ///
        /// <para>⛔ The int32 wrap alone let a Short leave its range. MEASURED on master
        /// <c>e69ec64e</c>: <c>32767 + 1</c> as Short printed 32768 (C# and C++: -32768),
        /// <c>32767 * 2</c> printed 65534 (-2), and SByte <c>127 + 1</c> printed 128 (-128).</para>
        /// </summary>
        private static string NarrowWrap(TypeInfo type, string int32) => type?.Name switch
        {
            "Short" => $"(({int32} << 16) >> 16)",
            "SByte" => $"(({int32} << 24) >> 24)",
            "UShort" => $"({int32} & 0xFFFF)",
            "Byte" => $"({int32} & 0xFF)",
            _ => int32,
        };

        private string RenderBinary(IRBinaryOp op, Func<IRValue, string> render)
        {
            var l = render(op.Left);
            var r = render(op.Right);

            // ⚠ 32-BIT WRAPPING FOR `Integer`, and it is a bug fix rather than a nicety.
            //
            // `Integer` is 32-bit everywhere else in this compiler ("integer" => "int",
            // CSharpBackend.cs), and ConstantFoldingPass folds in int32 and WRAPS. JavaScript
            // numbers are doubles and do not wrap — so the same program produced two different
            // answers depending only on whether the optimizer could see the operands:
            //
            //     Dim x As Integer = 1000000000
            //     Console.WriteLine(x * 4)          -> -294967296  (folded)
            //     Console.WriteLine(x * Scale())    ->  4000000000 (not folded)
            //
            // Every shipping route optimizes unconditionally, so users met both. Coercing here
            // makes the backend agree with itself, with the optimizer, and with the C# and C++
            // backends. (⚠ It does NOT match VB.NET, where Integer overflow raises
            // OverflowException — matching THAT is a separate language decision, and neither
            // behaviour was reachable before this.)
            var wrap = IsInt32(op.Type);

            // Decimal is a VgsDecimal object: its own methods keep value+scale exact, and
            // fromObject fits an Integer/Double/String operand into the same representation.
            if (IsDecimalValue(op.Left) || IsDecimalValue(op.Right))
            {
                var dl = $"VgsDecimal.fromObject({l})";
                var dr = $"VgsDecimal.fromObject({r})";
                switch (op.Operation)
                {
                    case BinaryOpKind.Add: return $"{dl}.add({dr})";
                    case BinaryOpKind.Sub: return $"{dl}.sub({dr})";
                    case BinaryOpKind.Mul: return $"{dl}.mul({dr})";
                    case BinaryOpKind.Div: return $"{dl}.div({dr})";
                    case BinaryOpKind.Mod: return $"{dl}.mod({dr})";
                    case BinaryOpKind.Eq: return $"({dl}.cmp({dr}) === 0)";
                    case BinaryOpKind.Ne: return $"({dl}.cmp({dr}) !== 0)";
                    case BinaryOpKind.Lt: return $"({dl}.cmp({dr}) < 0)";
                    case BinaryOpKind.Le: return $"({dl}.cmp({dr}) <= 0)";
                    case BinaryOpKind.Gt: return $"({dl}.cmp({dr}) > 0)";
                    case BinaryOpKind.Ge: return $"({dl}.cmp({dr}) >= 0)";
                }
            }

            switch (op.Operation)
            {
                case BinaryOpKind.Add: return wrap ? NarrowWrap(op.Type, $"(({l} + {r}) | 0)") : $"({l} + {r})";
                case BinaryOpKind.Sub: return wrap ? NarrowWrap(op.Type, $"(({l} - {r}) | 0)") : $"({l} - {r})";

                // ⛔ Math.imul, NOT `(a * b) | 0`. A double multiply loses precision above 2^53
                // BEFORE the coercion can wrap it, so `| 0` gives the wrong int32 for large
                // operands. Math.imul is an exact 32-bit multiply and is what every JS
                // transpiler uses for this.
                case BinaryOpKind.Mul: return wrap ? NarrowWrap(op.Type, $"Math.imul({l}, {r})") : $"({l} * {r})";

                case BinaryOpKind.Div: return $"({l} / {r})";

                // BasicLang `\`. JS has NO integer-division operator — `/` is always floating
                // point — and .NET truncates TOWARD ZERO. Math.floor is the tempting wrong
                // answer: it agrees for positives and gives -4 where .NET gives -3.
                //
                // ⚠ Both operands are INTEGRAL here: IRBuilder converts a floating operand to
                // Long, half to even, before the divide (ADR-0005 D1). Before that, this trunc
                // was applied to the float QUOTIENT and 7.5 \ 2 printed 3, not VB's 4. It is not
                // dead now — it is the integer division itself: without it 7 \ 2 is 3.5.
                //
                // ⛔ Through the checked helper, not a bare Math.trunc: `7 \ 0` was Infinity and
                // `7 Mod 0` NaN, printed as numbers where .NET throws DivideByZeroException (see
                // EmitIntegerDivisionPrelude).
                case BinaryOpKind.IntDiv when op.Type?.Name == "Short": return $"{NarrowDivHelperName}({l}, {r}, 32767)";
                case BinaryOpKind.IntDiv when op.Type?.Name == "SByte": return $"{NarrowDivHelperName}({l}, {r}, 127)";
                case BinaryOpKind.IntDiv: return $"{IntDivHelperName}({l}, {r})";

                // .NET's Mod takes the sign of the DIVIDEND, and so does JS's %. They agree
                // exactly — except by zero, hence the helper for an integral Mod. A floating Mod
                // by zero is NaN in .NET too, so it keeps the bare operator.
                case BinaryOpKind.Mod when IsCheckedMod(op): return $"{ModHelperName}({l}, {r})";
                case BinaryOpKind.Mod: return $"({l} % {r})";

                // String concatenation is its own kind; ConcatText makes sure the `+` it emits
                // is never numeric addition in disguise.
                case BinaryOpKind.Concat: return ConcatText(op, l, r);

                case BinaryOpKind.Eq: return $"({l} === {r})";
                case BinaryOpKind.Ne: return $"({l} !== {r})";
                case BinaryOpKind.Lt: return $"({l} < {r})";
                case BinaryOpKind.Le: return $"({l} <= {r})";
                case BinaryOpKind.Gt: return $"({l} > {r})";
                case BinaryOpKind.Ge: return $"({l} >= {r})";

                case BinaryOpKind.BitwiseAnd: return $"({l} & {r})";
                case BinaryOpKind.BitwiseOr: return $"({l} | {r})";
                case BinaryOpKind.Xor: return $"({l} ^ {r})";
                case BinaryOpKind.Shl: return NarrowWrap(op.Type, $"({l} << {r})");
                case BinaryOpKind.Shr: return $"({l} >> {r})";

                // And/Or were left unmapped until the semantics were MEASURED rather than
                // assumed, and the measurement settled it: BasicLang's And/Or are
                // BOOLEAN-ONLY. SemanticAnalyzer rejects integral operands, `&` is string
                // concatenation, and BitwiseAnd/BitwiseOr have no producer anywhere in the
                // compiler — so the bitwise half of VB's overload is simply not in this
                // language, and every And reaching here provably has Boolean operands.
                //
                // That makes `&&` correct rather than a guess, and `&` actively WRONG:
                // JavaScript's `&` coerces to int32, so `true & false` is 0 and a
                // Boolean-typed expression would print 0/1 instead of false/true.
                //
                // Short-circuiting is not a divergence either — the IR optimizer already
                // rewrites `x And False` to `False`, discarding the left operand, which is
                // sound only under short-circuit evaluation. The C# backend and both
                // interpreters emit `&&` too.
                // See JavaScriptTypeMapper: `&`/`|` would return a number in JS, so both pairs
                // render as `&&`/`||` and the And/Or side-effect gap closes with control-flow
                // lowering rather than with different operator text.
                case BinaryOpKind.And: return $"({l} && {r})";
                case BinaryOpKind.Or: return $"({l} || {r})";
                case BinaryOpKind.AndAlso: return $"({l} && {r})";
                case BinaryOpKind.OrElse: return $"({l} || {r})";

                default:
                    throw NotYet($"BinaryOpKind.{op.Operation}");
            }
        }

        private string UnaryExpr(IRUnaryOp op) => UnaryText(op, Expr(op.Operand));

        /// <summary>
        /// A unary operation as text. <c>AddressOf</c> is the one operator with no JavaScript
        /// token — a function is already a value — so it renders as the bare operand rather
        /// than a parenthesised no-op (<c>f = (Greet)</c>).
        ///
        /// <para>⛔ An INSTANCE METHOD of the class being emitted must be BOUND. Member bodies
        /// are not top-level functions, so the bare name is a ReferenceError; and the event
        /// lowering invokes handlers as <c>h(args)</c>, so an unbound <c>this.M</c> loses
        /// <c>this</c> at the first field access. Found by review: <c>AddHandler Clicked,
        /// AddressOf OnClicked</c> inside the class was a ReferenceError from a green build.</para>
        /// </summary>
        private string UnaryText(IRUnaryOp op, string operand)
        {
            // An integral negation or bitwise Not wraps like the binary operators do:
            // `-(-32768)` as Short is -32768 on .NET, and 32768 here before (and Integer
            // `-(-2147483648)` was 2147483648); `Not 5` as Byte is 250, not -6.
            if (op.Operation is UnaryOpKind.Neg or UnaryOpKind.BitwiseNot && IsInt32(op.Type))
                return NarrowWrap(op.Type, $"(({UnaryOpToken(op.Operation)}{operand}) | 0)");

            if (op.Operation != UnaryOpKind.AddressOf)
                return $"({UnaryOpToken(op.Operation)}{operand})";

            if (op.Operand is IRVariable v && v.Name != null &&
                _currentClassMethods.TryGetValue(v.Name, out var declared))
                return BoundMethod("this", "this." + SanitizeName(declared));

            // `AddressOf obj.Method` (obj may be Me) is an IRFieldAccess whose field is a METHOD
            // of the receiver's class. A .NET delegate to an instance method captures the
            // instance, so the reference is bound to the RECEIVER: `recv.Method.bind(recv)`.
            // Checked structurally — the receiver is usually bound to a temp first, so its
            // rendered text is `t0`, never `this`.
            if (op.Operand is IRFieldAccess fa && fa.FieldName != null &&
                DeclaredInstanceMethod(fa.Object?.Type?.Name, fa.FieldName) is string viaReceiver)
            {
                var receiver = Expr(fa.Object);
                return BoundMethod(receiver, $"{receiver}.{SanitizeName(viaReceiver)}");
            }

            if (operand.StartsWith("this.", StringComparison.Ordinal))
                return BoundMethod("this", operand);

            return operand;
        }

        /// <summary>The methods of the class being emitted (and its bases), use-site name → declared name.</summary>
        private Dictionary<string, string> _currentClassMethods = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// STATIC methods in scope for the class being emitted, mapped to their DECLARING class's
        /// name — the method-side twin of <see cref="_staticMemberOwners"/>.
        /// </summary>
        private Dictionary<string, string> _staticMethodOwners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>True while emitting a <c>Shared</c> member's body, where <c>this</c> is the class.</summary>
        private bool _inStaticMember;

        /// <summary>
        /// The call target an UNQUALIFIED name lowers to inside a class body, or null when the
        /// name is not a sibling method and the caller should fall through.
        ///
        /// <para>⛔ Without this, an unqualified sibling call emitted the BARE name — `Helper()`
        /// — which is a ReferenceError at run time, because a class member body is not a
        /// top-level function. It affected STATIC and INSTANCE siblings alike (both measured),
        /// and it compiled clean every time: nothing failed until the program ran.</para>
        ///
        /// <para>⚠ A static is called on its DECLARING class and an instance method through
        /// <c>this</c>, the same split <see cref="MemberReference"/> makes for fields. Statics
        /// are checked FIRST so a Shared method shadowing a base's instance method of the same
        /// name resolves the way the nearest declaration says.</para>
        ///
        /// <para>⛔ An unqualified INSTANCE call from inside a <c>Shared</c> member is deliberately
        /// NOT rewritten. `this` is the class there, so `this.Inst()` would be a TypeError — and
        /// the shape is invalid VB (BC30469, "Reference to a non-shared member requires an object
        /// reference") that this front end WRONGLY ACCEPTS. Measured: MSIL compiles it and dies
        /// with MissingMethodException. It is left alone rather than given a plausible-looking
        /// lowering, so the front-end gap stays visible instead of being papered over here.</para>
        /// </summary>
        private string MethodReference(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            if (_staticMethodOwners.TryGetValue(name, out var owner))
                return $"{SanitizeName(owner)}.{SanitizeName(name)}";

            if (!_inStaticMember && _currentClassMethods.TryGetValue(name, out var declared))
                return $"this.{SanitizeName(declared)}";

            return null;
        }

        /// <summary>
        /// The name of the class that DECLARES a STATIC method <paramref name="member"/> reachable
        /// from <paramref name="typeName"/> (walking bases), else null. The static twin of
        /// <see cref="DeclaredInstanceMethod"/>.
        /// </summary>
        private string DeclaringClassOfStaticMethod(string typeName, string member)
        {
            if (string.IsNullOrEmpty(typeName) || string.IsNullOrEmpty(member) || _module?.Classes == null) return null;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (!string.IsNullOrEmpty(typeName) && seen.Add(typeName) &&
                   _module.Classes.TryGetValue(typeName, out var cls) && cls != null)
            {
                foreach (var m in cls.Methods ?? new List<IRMethod>())
                    if (m?.Name != null && m.IsStatic && string.Equals(m.Name, member, StringComparison.OrdinalIgnoreCase))
                        return cls.Name;
                typeName = cls.BaseClass;
            }
            return null;
        }

        /// <summary>The declared name of an INSTANCE method <paramref name="member"/> on the class <paramref name="typeName"/> (or a base), else null.</summary>
        private string DeclaredInstanceMethod(string typeName, string member)
        {
            if (string.IsNullOrEmpty(typeName) || string.IsNullOrEmpty(member) || _module?.Classes == null) return null;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (!string.IsNullOrEmpty(typeName) && seen.Add(typeName) &&
                   _module.Classes.TryGetValue(typeName, out var cls) && cls != null)
            {
                foreach (var m in cls.Methods ?? new List<IRMethod>())
                    if (m?.Name != null && !m.IsStatic && string.Equals(m.Name, member, StringComparison.OrdinalIgnoreCase))
                        return m.Name;
                typeName = cls.BaseClass;
            }
            return null;
        }

        private static string UnaryOpToken(UnaryOpKind kind)
        {
            switch (kind)
            {
                case UnaryOpKind.Neg: return "-";
                case UnaryOpKind.Not: return "!";
                case UnaryOpKind.BitwiseNot: return "~";
                // A function is already a first-class value in JavaScript: `AddressOf Greet`
                // is the reference `Greet`, exactly as the C# backend renders a method group.
                // (UnaryText renders it bare; this arm only keeps the token table total.)
                case UnaryOpKind.AddressOf: return "";
                default:
                    throw NotYet($"UnaryOpKind.{kind}");
            }
        }

        private string CompareExpr(IRCompare op) => RenderCompare(op, Expr);
        private string CompareExprInline(IRCompare op) => RenderCompare(op, ExprInline);

        /// <summary>
        /// <c>Is</c> / <c>IsNot</c> (ADR-0011). Two operands compare with <c>===</c> — reference
        /// identity for an object, which is every operand the analyzer admits here (a String or a
        /// delegate is refused against anything but Nothing, D4). A Nothing test is the SAME test
        /// <c>Case Is Nothing</c> makes (<see cref="NullTest"/>), so the two can never disagree
        /// about <c>undefined</c>.
        /// </summary>
        private static string IdentityText(IRIdentityCompare identity, Func<IRValue, string> render)
        {
            if (identity.GetNullTestSubject() is IRValue subject)
            {
                // A lambda reference renders as the arrow function itself, and `() => {…} === null`
                // is a SyntaxError: an arrow body swallows what follows it. Parenthesised, it is a
                // value like any other.
                var rendered = render(subject);
                if (subject is IRVariable { Name: { } name } && name.StartsWith("__lambda_", StringComparison.Ordinal))
                    rendered = $"({rendered})";
                var test = NullTest(rendered);
                return identity.Negated ? $"(!{test})" : test;
            }
            var l = render(identity.Left);
            var r = render(identity.Right);
            return identity.Negated ? $"({l} !== {r})" : $"({l} === {r})";
        }

        /// <summary>
        /// THE JavaScript null test, shared by <c>Case Is Nothing</c> (<see cref="PatternTest"/>)
        /// and <c>x Is Nothing</c> (<see cref="IdentityText"/>): a BasicLang Nothing reaches
        /// JavaScript as <c>null</c>, and an unassigned slot as <c>undefined</c>.
        /// </summary>
        private static string NullTest(string subject) => $"({subject} === null || {subject} === undefined)";

        private string RenderCompare(IRCompare op, Func<IRValue, string> render)
        {
            // #215: an Object operand makes it VB's late-bound comparison, decided before anything else.
            if (IsLateBoundComparison(op.Left, op.Right))
                return LateBoundCompareText(op.Comparison, render(op.Left), render(op.Right));

            // Decimal is a VgsDecimal object here, so === would compare references rather than
            // values. 1.250 must equal 1.25 while still printing with its own scale.
            if (IsDecimalValue(op.Left) || IsDecimalValue(op.Right))
            {
                var dl = $"VgsDecimal.fromObject({render(op.Left)})";
                var dr = $"VgsDecimal.fromObject({render(op.Right)})";
                return op.Comparison switch
                {
                    CompareKind.Eq => $"({dl}.cmp({dr}) === 0)",
                    CompareKind.Ne => $"({dl}.cmp({dr}) !== 0)",
                    CompareKind.Lt => $"({dl}.cmp({dr}) < 0)",
                    CompareKind.Le => $"({dl}.cmp({dr}) <= 0)",
                    CompareKind.Gt => $"({dl}.cmp({dr}) > 0)",
                    CompareKind.Ge => $"({dl}.cmp({dr}) >= 0)",
                    _ => throw NotYet($"CompareKind.{op.Comparison}"),
                };
            }

            var isEquality = op.Comparison is CompareKind.Eq or CompareKind.Ne;
            var l = isEquality ? NothingAsEmpty(op.Left, op.Right, render(op.Left)) : render(op.Left);
            var r = isEquality ? NothingAsEmpty(op.Right, op.Left, render(op.Right)) : render(op.Right);
            switch (op.Comparison)
            {
                // === and !==, never == : JS's loose equality would make 0 == "" true, which
                // no BasicLang comparison ever means.
                case CompareKind.Eq: return $"({l} === {r})";
                case CompareKind.Ne: return $"({l} !== {r})";
                case CompareKind.Lt: return $"({l} < {r})";
                case CompareKind.Le: return $"({l} <= {r})";
                case CompareKind.Gt: return $"({l} > {r})";
                case CompareKind.Ge: return $"({l} >= {r})";
                default:
                    throw NotYet($"CompareKind.{op.Comparison}");
            }
        }

        /// <summary>
        /// One operand of a String <c>=</c>/<c>&lt;&gt;</c> (#206), already rendered as
        /// <paramref name="rendered"/>. VB's String equality reads Nothing as <c>""</c>
        /// (<see cref="IRCompare.ReadsNothingAsEmpty"/>): the Nothing literal is written <c>""</c>
        /// and any other operand <c>(x ?? "")</c>, which also covers <c>undefined</c>. JavaScript's
        /// <c>===</c> on two strings is already ordinal. Every other operand is returned as it is.
        /// Shared by comparisons and Select Case, so the two cannot disagree.
        /// </summary>
        private static string NothingAsEmpty(IRValue operand, IRValue other, string rendered)
        {
            if (!IRCompare.ReadsNothingAsEmpty(operand, other)) return rendered;
            return IRIdentityCompare.IsNothing(operand) ? "\"\"" : $"({rendered} ?? \"\")";
        }

        private static string Constant(IRConstant constant)
        {
            var v = constant.Value;
            switch (v)
            {
                case null: return "null";
                case bool b: return b ? "true" : "false";
                case string s: return "\"" + EscapeJsString(s) + "\"";
                // InvariantCulture is load-bearing: a comma decimal separator from the host
                // locale would emit `3,14`, which inside a call becomes a SECOND ARGUMENT
                // rather than a syntax error. Pinned by Emits_DoubleConstant_InvariantCulture.
                case double d: return d.ToString("R", CultureInfo.InvariantCulture);
                case float f: return f.ToString("R", CultureInfo.InvariantCulture);
                // Preserve Decimal SCALE: 1.10D must stay 1.10, not become the JS number 1.1.
                case decimal m: return $"VgsDecimal.parse(\"{m.ToString(CultureInfo.InvariantCulture)}\")";

                // A Char or a 64-bit integer can reach the output as a BARE LITERAL with no
                // declared position anywhere, so JsCapabilityChecker's declaration walk is
                // structurally blind to it — on IRBuilder output a constant is only ever an
                // operand. (⚠ On OPTIMIZED IR that is no longer true: ConstantFoldingPass puts
                // IRConstant nodes into block.Instructions, which is why Visit(IRConstant) now
                // binds instead of throwing. The guard still holds either way because it lives
                // in the RENDERER, which both paths go through.) This is the only guard on
                // that channel, and it is not theoretical: before it existed,
                // Console.WriteLine("a"c) emitted `console.log(a);` — a bare undeclared
                // identifier, a ReferenceError in the browser from a green build.
                case char c: return "\"" + EscapeJsString(c.ToString()) + "\"";
                case long: throw JsCapabilityChecker.BannedConstantRejection("Long", v);
                case ulong: throw JsCapabilityChecker.BannedConstantRejection("ULong", v);

                default: return Convert.ToString(v, CultureInfo.InvariantCulture);
            }
        }

        private static string EscapeJsString(string s) => s
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\n", "\\n")
            .Replace("\r", "\\r")
            .Replace("\t", "\\t");

        /// <summary>
        /// JS identifiers allow letters, digits, _ and $. BasicLang's `Me` is `this`.
        ///
        /// <para><c>internal</c> so <c>JsCapabilityChecker</c>'s BL7010 collision check can ask
        /// what a declaration will actually be CALLED in the output. Re-implementing the rule
        /// there would put two spellings of "the emitted name" in the compiler, and the check
        /// would quietly stop matching the day this one changed.</para>
        /// </summary>
        internal static string SanitizeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "_unnamed";
            if (name.Equals("Me", StringComparison.OrdinalIgnoreCase)) return "this";

            var sb = new StringBuilder(name.Length);
            foreach (var ch in name)
                if (char.IsLetterOrDigit(ch) || ch == '_' || ch == '$' || Lexer.IsCombiningMark(ch)) sb.Append(ch);

            if (sb.Length == 0) return "_unnamed";
            if (char.IsDigit(sb[0])) sb.Insert(0, '_');
            return sb.ToString();
        }

        /// <summary>
        /// A `::`-qualified name is RAW JAVASCRIPT and must reach the output untouched —
        /// <see cref="SanitizeName"/> would drop the dots and turn `console.log` into `consolelog`.
        ///
        /// <para>⛔ Only a LEADING `::` is a passthrough. An INTERIOR one is a C++ namespace
        /// qualification with no JavaScript meaning; stripping it yields an undefined identifier.
        /// Refuse it.</para>
        ///
        /// <para>Named ForeignName rather than TryForeignName because it THROWS — a `Try*` that
        /// can throw breaks the convention every caller relies on.</para>
        ///
        /// <para><b>THE INVARIANT — stated so that nobody has to keep a COUNT in sync.</b> An
        /// earlier revision of this comment claimed "there are FIVE" sites and was already wrong
        /// when it was written: <see cref="FieldAccess"/> was the sixth, and the miss was not
        /// theoretical (see the <see cref="IsLengthAccess"/> note). A count is the wrong shape for
        /// an exhaustiveness claim, so use the MECHANICAL test instead:
        /// <b>if a method splices a name that can come from user source into the emitted text, it
        /// routes through this helper — or, when the name is a MEMBER of a foreign object rather
        /// than the foreign name itself, through <see cref="IsForeignValue"/> — before anything
        /// else looks at it.</b> Grep <c>SanitizeName(</c> for the candidate list; every other call
        /// on it takes a compiler-generated temp or a DECLARED local, neither of which can carry a
        /// `::`. Miss one and that shape mangles SILENTLY, because ForeignFeatureChecker no longer
        /// refuses `::` values on this backend — these renderers ARE the guard now.</para>
        ///
        /// <para>The `::` does not always land where the syntax suggests, so the sites cannot be
        /// read off the grammar. Measured:
        /// <list type="bullet">
        /// <item><c>::alert("hi")</c> is an IRCall named `::alert` → <see cref="CallTarget"/>.</item>
        /// <item><c>::console.log("hi")</c> is an IRInstanceMethodCall whose METHOD name is the
        /// plain `log`; the `::` rides on the RECEIVER, an IRVariable named `::console` →
        /// <see cref="VariableRef"/>. Measured, and not obvious from the source.
        /// (<see cref="InstanceCall"/> guards the rarer spelling that puts a `::` on the method
        /// name itself, and skips the collection/LINQ rewrites for a foreign receiver.)</item>
        /// <item><c>Console.WriteLine(::a::b)</c> reaches VariableRef too, as a bare operand.</item>
        /// <item><c>New ::Chart(ctx)</c> is an IRNewObject → <see cref="NewObject"/>.</item>
        /// <item><c>Case mathlib::kAnswer</c> is a pattern operand and reaches ONLY
        /// <see cref="ExprInline"/> — it appears in no block, so no other renderer sees it.</item>
        /// <item><c>::s.Length</c> is an IRFieldAccess → <see cref="FieldAccess"/>, whose FIELD
        /// name is an ordinary segment that must still be emitted verbatim. ⚠ And the
        /// <see cref="IsLengthAccess"/> arm in <see cref="Expr"/> SHORT-CIRCUITS ahead of it, so
        /// gating FieldAccess alone is not enough — that arm has its own foreign gate.</item>
        /// </list></para>
        ///
        /// <para>⛔ The FIRST test is "does the name contain `::` at all", NOT "does it START with
        /// `::`". Getting that backwards leaves the commonest interior form — `mathlib::freeAdd`,
        /// with NO leading `::`, which is what every pre-existing foreign-passthrough test in the
        /// repo is written with — falling straight through to SanitizeName as `mathlibfreeAdd`.
        /// That is the precise silent miscompile this whole helper exists to prevent, so the
        /// containment check has to come before the passthrough check.</para>
        /// </summary>
        private static bool ForeignName(string name, out string raw)
        {
            raw = null;
            if (name == null || name.IndexOf("::", StringComparison.Ordinal) < 0) return false;

            // Contains '::' but does not LEAD with it: a C++ namespace qualification.
            if (!name.StartsWith("::", StringComparison.Ordinal))
                throw JsCapabilityChecker.ForeignNamespaceRejection(name);

            raw = name.Substring(2);

            // ⛔ A name of exactly "::" strips to "", which contains no "::" and would therefore be
            // reported as a SUCCESSFUL passthrough that emits NOTHING — the callee silently deleted
            // from the output. Unreachable through the parser today, and guarded anyway: this
            // helper is the boundary that decides what reaches the browser unchecked, and a
            // boundary must not have a success path that returns an empty name.
            if (raw.Length == 0) throw JsCapabilityChecker.EmptyForeignNameRejection();

            if (raw.Contains("::")) throw JsCapabilityChecker.ForeignNamespaceRejection(name);
            return true;
        }

        /// <summary>
        /// True when <paramref name="value"/> denotes a FOREIGN (raw-JavaScript) object.
        ///
        /// <para><see cref="ForeignName"/> answers "is this NAME raw JS"; this answers "is this
        /// VALUE a raw JS object", which is the question every <b>member-rewriting</b> arm has to
        /// ask before it rewrites anything. A foreign object's members are raw JavaScript too:
        /// `.Length` must stay `.Length`, `.Count` must not become `.size`, and `Me` must not
        /// become `this`. BasicLang's member spellings mean nothing to it.</para>
        ///
        /// <para>⛔ TRANSITIVE, and it has to be. The receiver of the `.Length` in `::a.b.Length`
        /// is not an IRVariable named `::a.b` — MEASURED, it is an IRFieldAccess BOUND to a temp
        /// (`const t7 = a.b;`), whose own Name is `t7` and carries no `::` at all. The same holds
        /// for `::makeThing().Length` (IRCall), `::doc.getThing().Length` (IRInstanceMethodCall)
        /// and `::arr(0).Length`. A "does the receiver's Name start with `::`" test answers NO to
        /// every one of those, so it would fix only the single-hop shape.</para>
        ///
        /// <para>Tests CONTAINMENT rather than a leading `::` on purpose: the only job here is
        /// "this is not an ordinary BasicLang value, keep your hands off its members". Whether the
        /// `::` is a legal passthrough or an interior namespace qualification is ForeignName's
        /// call, and it throws when the receiver is finally rendered.</para>
        /// </summary>
        private static bool IsForeignValue(IRValue value) => value switch
        {
            null => false,
            IRFieldAccess fa => IsForeignValue(fa.Object),
            IRInstanceMethodCall mc => IsForeignValue(mc.Object),
            IRIndexerAccess ix => IsForeignValue(ix.Collection),
            IRCall call => HasForeignMarker(call.FunctionName),
            IRNewObject n => HasForeignMarker(n.ClassName),
            // A LOCAL holding a `::` value (`Dim el = ::document.getElementById("x")`) carries
            // no `::` in its name; its inferred TYPE is what says its members are raw JS.
            _ => HasForeignMarker(value.Name) || value.Type?.Kind == TypeKind.Foreign
        };

        private static bool HasForeignMarker(string name) =>
            name != null && name.IndexOf("::", StringComparison.Ordinal) >= 0;

        /// <summary>
        /// Lower a call target to its JS form.
        ///
        /// <para>An UNQUALIFIED name is a user function and emits as itself. A DOTTED name
        /// is a stdlib/framework call needing a deliberate mapping — the full table lands
        /// in <c>JavaScriptStdLib</c> (plan task 24). Until then anything unmapped throws,
        /// so an unimplemented builtin cannot silently emit a call to a function that does
        /// not exist in the browser.</para>
        /// </summary>
        /// <summary>
        /// Functions this program declares. A user's own <c>Function Len(...)</c> must WIN over
        /// the builtin — otherwise declaring it silently rebinds every call to the JS member
        /// form and the user's code never runs.
        /// </summary>
        private HashSet<string> _userFunctionNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Renders a BasicLang string builtin as its JavaScript equivalent, or returns false
        /// when the name is not one (or is shadowed by a user function).
        ///
        /// <para>Matched case-insensitively: IRBuilder only normalises casing when the call
        /// resolved to a symbol, and every stdlib provider in this repo keys its table
        /// case-insensitively for the same reason.</para>
        ///
        /// <para><b>The 1-based conversions are the whole risk here.</b> BasicLang's Mid and
        /// InStr are 1-based, JavaScript's are 0-based, and an off-by-one compiles perfectly
        /// and silently returns the wrong characters.</para>
        /// </summary>
        private bool TryStringBuiltin(string name, List<string> args, out string result)
        {
            result = null;
            if (string.IsNullOrEmpty(name) || _userFunctionNames.Contains(name)) return false;

            string Recv() => Receiver(args[0]);

            switch (name.ToLowerInvariant())
            {
                case "len" when args.Count == 1:
                    result = $"{Recv()}.length"; return true;
                case "ucase" when args.Count == 1:
                    result = $"{Recv()}.toUpperCase()"; return true;
                case "lcase" when args.Count == 1:
                    result = $"{Recv()}.toLowerCase()"; return true;
                case "trim" when args.Count == 1:
                    result = $"{Recv()}.trim()"; return true;

                // START IS 1-BASED. substr (rather than substring/slice) so the start
                // expression is evaluated ONCE — the two-argument alternatives need it twice.
                case "mid" when args.Count == 3:
                    result = $"{Recv()}.substr({args[1]} - 1, {args[2]})"; return true;
                case "mid" when args.Count == 2:
                    result = $"{Recv()}.substr({args[1]} - 1)"; return true;

                case "left" or "strings.left" when args.Count == 2:
                    result = $"{Recv()}.substring(0, {args[1]})"; return true;

                // n == 0 must yield "", which this does; `.slice(-n)` would return the WHOLE
                // string for 0 because -0 === 0.
                case "right" or "strings.right" when args.Count == 2:
                    result = $"{Recv()}.substring({Recv()}.length - ({args[1]}))"; return true;

                // 1-BASED, and 0 (not JS's -1) means "not found".
                case "instr" when args.Count == 2:
                    result = $"({Recv()}.indexOf({args[1]}) + 1)"; return true;

                // split/join replaces EVERY occurrence. `.replace(string, string)` changes
                // only the FIRST — a plausible-looking wrong answer rather than an error.
                case "replace" when args.Count == 3:
                    result = $"{Recv()}.split({args[1]}).join({args[2]})"; return true;

                // A Char is a one-character string on this backend, so the same two forms serve
                // the Char overloads AscW(ch) and ChrW(n) (#181).
                case "chr" or "chrw" when args.Count == 1:
                    result = $"String.fromCharCode({args[0]})"; return true;
                case "asc" or "ascw" when args.Count == 1:
                    result = $"{Recv()}.charCodeAt(0)"; return true;

                // The portable library's one static use: keep the text's scale (1.10 is not 1.1).
                case "decimal.parse" when args.Count == 1:
                    result = $"VgsDecimal.parse({args[0]})"; return true;

                default:
                    return false;
            }
        }

        /// <summary>
        /// Parenthesises a receiver unless it is already a bare identifier, so
        /// <c>Len(a &amp; b)</c> becomes <c>(a + b).length</c> rather than <c>a + b.length</c>.
        /// </summary>
        private static string Receiver(string expression)
        {
            if (string.IsNullOrEmpty(expression)) return expression;

            var simple = true;
            for (var i = 0; i < expression.Length; i++)
            {
                var c = expression[i];
                var ok = char.IsLetterOrDigit(c) || c == '_' || c == '$';
                if (i == 0) ok = char.IsLetter(c) || c == '_' || c == '$';
                if (!ok) { simple = false; break; }
            }

            return simple ? expression : $"({expression})";
        }

        /// <summary>
        /// Renders a standard-library call through <see cref="StdLibRegistry"/>, or returns
        /// false when the name is not one (or is shadowed by a user function).
        ///
        /// <para>Routed through the registry rather than a private table so the JavaScript
        /// provider is a peer of the C#/C++ ones and the roster stays in one place —
        /// CLAUDE.md's "change it once, not per-consumer".</para>
        ///
        /// <para>The shadowing check comes FIRST, matching TryStringBuiltin: a user's own
        /// <c>Function Abs(...)</c> must win, or declaring it silently rebinds every call to
        /// <c>Math.abs</c> and their code never runs.</para>
        /// </summary>
        private static NotSupportedException NoLowering(string functionName) =>
            new NotSupportedException(
                $"JavaScript backend: no lowering for '{functionName}'. It is neither declared " +
                "by this program nor supported by JavaScriptStdLib. Networking, file, process, " +
                "environment and crypto functions are deliberately unavailable on a web target.");

        private bool TryStdLib(string name, List<string> args, out string result)
        {
            result = null;
            if (string.IsNullOrEmpty(name) || _userFunctionNames.Contains(name)) return false;

            if (!StdLibRegistry.CanHandle(TargetPlatform.JavaScript, name)) return false;

            result = StdLibRegistry.EmitCall(TargetPlatform.JavaScript, name, args.ToArray());
            return result != null;
        }

        private string CallTarget(string functionName)
        {
            if (string.IsNullOrEmpty(functionName)) throw NotYet("a call with no target name");

            // ⚠ FIRST, ahead of everything below — not merely in place of the SanitizeName at the
            // end. A `::` name is raw JavaScript and must not be interpreted at all: the dotted
            // arm at the bottom of this method THROWS on any name it has no stdlib mapping for,
            // so `::foo.bar` reaching it would be refused as an unsupported builtin rather than
            // emitted. Ordering is the whole fix here.
            if (ForeignName(functionName, out var foreign)) return foreign;

            // Conversion builtins are bare names, so they must be intercepted BEFORE the
            // user-function passthrough below — otherwise `CInt(x)` emits a call to a
            // function named CInt that exists nowhere.
            switch (functionName)
            {
                // ⛔ Math.trunc WAS WRONG HERE, and the comment that used to sit on this line
                // ("truncates toward zero, matching .NET ... only trunc agrees with CInt") had it
                // backwards — its own example gives the game away, because .NET's CInt(3.7) IS 4.
                // Measured across the backends on CInt(7.5)/CInt(8.5)/CInt(7.9)/CInt(-7.5): C#
                // emits Convert.ToInt32 and printed 8,8,8,-8 (the VB answer), while MSIL,
                // JavaScript and C++ all printed 7,8,7,-7.
                //
                // CInt rounds HALF-TO-EVEN. Convert.ToInt32 is exactly
                // Math.Round(x, MidpointRounding.ToEven) — verified on ten values, and the
                // midpoints are what separate it from both trunc and AwayFromZero (8.5 -> 8, not
                // 9; 2.5 -> 2, not 3). JavaScript has no built-in for it: Math.round is
                // half-up-toward-+Infinity, so it answers -7 for -7.5. Hence the emitted helper.
                case "CInt": return CIntHelperName;

                // #181: the narrow integral conversions round exactly as CInt does. Unchecked,
                // as CInt is here — no wrap to the target's width, no OverflowException.
                // CULng deliberately absent, for CLng's reason: ULong is BL7003's too.
                // ⚠ A program's own Function of the same name wins: before #181 these names were
                // not builtins at all, so a user `Function CByte` was the only one there was.
                case "CByte" or "CShort" or "CSByte" or "CUShort" or "CUInt"
                    when !_userFunctionNames.Contains(functionName):
                    return CIntHelperName;

                // Identity under erasure — Integer/Single/Double are all one JS number.
                // Number() is the identity rename rather than a no-op, so the call shape
                // stays a call and argument evaluation order is unchanged.
                case "CDbl":
                case "CSng": return "Number";

                case "CStr": return "String";
                case "CBool": return "Boolean";

                // CLng deliberately absent: it converts TO Long, which BL7003 bans.
            }

            if (functionName.IndexOf('.') < 0)
            {
                // ⛔ THE HOLE THIS CLOSES: a bare stdlib name used to pass straight through as
                // if it were a user function, so `HttpGet(url)` emitted a call to `HttpGet` —
                // which exists nowhere — and a clean-looking build died in Node with
                // "HttpGet is not defined".
                //
                // The question asked is deliberately NARROW: is this a name some backend's
                // stdlib knows, that THIS backend refuses? Asking the broader "did the program
                // declare it" instead is wrong — a lambda in a local is called through a bare
                // name that is not a module function, and that guard rejected seven passing
                // lambda tests. A name nobody claims still passes through, exactly as before.
                if (!_userFunctionNames.Contains(functionName) &&
                    StdLibRegistry.IsStdLibFunction(functionName))
                    throw NoLowering(functionName);

                // A SIBLING method called unqualified from inside the class. Checked after the
                // stdlib refusal (a builtin's name is not silently captured by a class member)
                // and before the passthrough, which would emit the bare name and ReferenceError.
                if (MethodReference(functionName) is string sibling) return sibling;

                return SanitizeName(functionName);
            }

            switch (functionName)
            {
                case "Console.WriteLine": return "console.log";
                case "Console.Write":     return "process.stdout.write";
            }

            // `Type.Method(...)` where Method is Shared on Type (or on one of its bases).
            //
            // ⛔ Every such call was REFUSED outright — "no lowering for 'Box.Read'" — because
            // this arm knew only the two Console names. That is the whole Shared-method surface:
            // a qualified call, a call qualified by the class's own name from inside it, and an
            // unqualified call from a Shared member (which arrives here already qualified).
            //
            // ⚠ Emitted on the DECLARING class, not the written one. A call would survive the
            // written spelling — JS resolves statics up the prototype chain — but the declaring
            // class is what the method actually belongs to, and it keeps this arm agreeing with
            // MemberReference, where naming the wrong class silently creates a second static.
            var dot = functionName.LastIndexOf('.');
            var typeName = functionName.Substring(0, dot);
            var methodName = functionName.Substring(dot + 1);
            if (DeclaringClassOfStaticMethod(typeName, methodName) is string owner)
                return $"{SanitizeName(owner)}.{SanitizeName(methodName)}";

            throw NoLowering(functionName);
        }

        // ------------------------------------------------------------------
        // IIRVisitor
        //
        // Task 2 implements the Hello-World subset (IRFunction, BasicBlock, IRCall,
        // IRConstant, IRReturn). Everything else throws until its own task lands.
        //
        // NEVER convert one of these to an empty body to make a test pass. A silent
        // no-op here is indistinguishable from correct codegen at build time and shows
        // up as wrong output at runtime — the exact bug class this backend exists to
        // avoid inheriting.
        // ------------------------------------------------------------------

        /// <summary>
        /// Names consumed as operands somewhere in the current function.
        ///
        /// <para>Binding a call's result is keyed on ACTUAL USE, not on its declared type: a
        /// <c>Console.WriteLine</c> IRCall carries a non-Void Type even though nothing reads
        /// it, so a type test emits <c>const t0 = console.log(x);</c> for every print. That is
        /// harmless at runtime but this backend's output is meant to be READ in devtools —
        /// readability is half of what the source maps exist for.</para>
        /// </summary>
        private HashSet<string> _usedOperandNames = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Collects every operand name the function consumes, using the repo's shared
        /// "values an instruction CONSUMES" enumeration rather than a private copy —
        /// CLAUDE.md: change it once, not per-consumer.
        /// </summary>
        private void CollectUsedOperands(IRFunction function)
        {
            _usedOperandNames = new HashSet<string>(StringComparer.Ordinal);

            foreach (var block in function.Blocks ?? new List<BasicBlock>())
            foreach (var instruction in block.Instructions)
            {
                foreach (var operand in IROperandWalker.EnumerateOperands(instruction))
                    if (!string.IsNullOrEmpty(operand?.Name))
                        _usedOperandNames.Add(operand.Name);

                // IROperandWalker is FLAT and does not cover every node this backend emits, so
                // the rest are added explicitly. A miss here is not cosmetic: an operand that
                // is never marked used is never BOUND, and the consumer then references a name
                // that was never declared. Measured — `Await GetValue()` emitted
                // `const t1 = await t0;` with t0 undefined, because IRAwait's operand was not
                // being counted.
                void Use(IRValue v)
                {
                    if (!string.IsNullOrEmpty(v?.Name)) _usedOperandNames.Add(v.Name);
                }

                switch (instruction)
                {
                    case IRConditionalBranch cb: Use(cb.Condition); break;
                    case IRReturn r: Use(r.Value); break;
                    case IRAwait aw: Use(aw.Expression); break;
                    case IRThrow th: Use(th.Exception); break;
                    case IRYield y: Use(y.Value); break;
                    case IRFieldAccess fa: Use(fa.Object); break;
                    case IRFieldStore fs: Use(fs.Object); Use(fs.Value); break;
                    case IRForEach fe: Use(fe.Collection); break;
                    case IRSwitch sw: Use(sw.Value); break;
                    case IRIndexerAccess ia:
                        Use(ia.Collection);
                        foreach (var i in ia.Indices ?? new List<IRValue>()) Use(i);
                        break;
                    case IRIndexerStore ist:
                        Use(ist.Collection); Use(ist.Value);
                        foreach (var i in ist.Indices ?? new List<IRValue>()) Use(i);
                        break;
                    case IRNewObject no:
                        foreach (var a in no.Arguments ?? new List<IRValue>()) Use(a);
                        break;
                    case IRInstanceMethodCall imc:
                        Use(imc.Object);
                        foreach (var a in imc.Arguments ?? new List<IRValue>()) Use(a);
                        break;
                    case IRBaseMethodCall bmc:
                        foreach (var a in bmc.Arguments ?? new List<IRValue>()) Use(a);
                        break;
                }
            }
        }

        /// <summary>
        /// True when the value must be bound: something later in this body reads it, or it is a
        /// STORE — its name is a variable (IRBuilder renames a result to the variable it
        /// initialises), so dropping the binding drops the assignment.
        ///
        /// <para>⛔ "Read later in this body" alone is the wrong test for a store. MEASURED: the
        /// reader need not be in this body at all. <c>Dim n1 = MinusOne()</c> read only inside a
        /// lambda (a separate IRFunction, rendered inline) emitted a bare <c>MinusOne();</c> and
        /// the lambda saw 0; <c>g = MinusOne()</c> in a Sub, for a module-level <c>g</c> read by
        /// another function, likewise left <c>g</c> at 0. Both built clean.</para>
        /// </summary>
        private bool IsUsed(IRValue value) =>
            !string.IsNullOrEmpty(value?.Name)
            && (_usedOperandNames.Contains(value.Name) || IsStore(value));

        /// <summary>The names <see cref="Bind"/> ASSIGNS rather than declaring a fresh const.</summary>
        private bool IsStore(IRValue value) =>
            _declaredNames.Contains(value.Name)
            || (value.NamedAfterVariable && _memberNames.Contains(value.Name))
            || _globalNames.Contains(value.Name);

        /// <summary>Parameters and locals — names that are already declared in scope.</summary>
        private HashSet<string> _declaredNames = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Emits a value-producing instruction's result.
        ///
        /// <para><b>Why this is not always a <c>const</c>.</b> IRBuilder RENAMES an
        /// expression's result to the variable it initialises — <c>i = i + 1</c> produces an
        /// IRBinaryOp whose Name is literally <c>i</c>. Emitting <c>const i = (i + 1)</c>
        /// declares a NEW binding that shadows the loop variable, and reading <c>i</c> in its
        /// own initialiser is a temporal-dead-zone ReferenceError. So a result whose name is
        /// an already-declared local or parameter is an ASSIGNMENT; only genuine SSA temps
        /// get a fresh <c>const</c>.</para>
        /// </summary>
        /// <summary>
        /// Names actually BOUND by an emitted statement in the current body.
        ///
        /// <para>Not the same question as "is it used". Some IRValues are operand-only and
        /// never appear in <c>block.Instructions</c> at all — measured: <c>Await GetValue()</c>
        /// puts the IRCall solely on <c>IRAwait.Expression</c>, so nothing ever emits it.
        /// Returning its NAME from Expr then produced <c>await t0</c> with <c>t0</c> declared
        /// nowhere. Referring to a name is only safe once something has defined it.</para>
        /// </summary>
        private HashSet<string> _boundNames = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>True when this value already has a binding to refer to.</summary>
        private bool Bound(IRValue v) =>
            !string.IsNullOrEmpty(v?.Name) && _boundNames.Contains(v.Name);

        /// <summary>
        /// Names holding a JS Array produced by a LINQ operator.
        ///
        /// <para><b>Why a side table rather than the type.</b> MEASURED: the result of
        /// <c>l.Where(f)</c> is an IRInstanceMethodCall whose <c>Type.Name</c> is
        /// <c>"Object"</c> — IRBuilder's universal fallback — NOT <c>IEnumerable</c>. So in
        /// <c>l.Where(f).Select(g)</c> the receiver of <c>Select</c> is <c>t2:Object</c>, and
        /// asking <c>CollectionKindOf</c> about it answers None. Chaining is the normal way
        /// LINQ is written, so without this every chain past the first operator would emit the
        /// BasicLang name verbatim and die at runtime with "t2.Select is not a function".</para>
        ///
        /// <para>Gating on a KNOWN sequence rather than on the method name alone is what keeps
        /// a user-defined class method called <c>Select</c> from being rewritten into
        /// <c>.map</c>.</para>
        /// </summary>
        private HashSet<string> _sequenceValued = new HashSet<string>(StringComparer.Ordinal);

        private void Bind(string name, string expression) => Bind(name, expression, allowMember: false);

        /// <summary>
        /// Binds a value-producing instruction's result. The member arm is taken only for a
        /// value IRBuilder RENAMED after a variable (<see cref="IRValue.NamedAfterVariable"/>) —
        /// a temp that merely shares a member's name (<c>t0</c>) is still a temp.
        /// </summary>
        private void Bind(IRValue value, string expression) =>
            Bind(value?.Name, expression, allowMember: value?.NamedAfterVariable == true);

        /// <summary>
        /// Whether <see cref="Bind(string, string, bool)"/> writes <paramref name="name"/> to the
        /// CLASS MEMBER (<c>this.K</c> / <c>Owner.K</c>) rather than to a local, a global or a
        /// fresh <c>const</c>. A local or parameter of the same name shadows the member.
        /// </summary>
        private bool BindsToMember(string name, bool allowMember) =>
            allowMember && !_declaredNames.Contains(name) && _memberNames.Contains(name);

        /// <summary>
        /// How a later READ names a value bound through <see cref="Bind(IRValue, string)"/>: the
        /// same target the binding WROTE, so a read and a write cannot disagree.
        ///
        /// <para>⛔ Without this, a value renamed after a FIELD was written as <c>this.K = …</c>
        /// and read back as a bare <c>K</c> — a ReferenceError, because a class member body is not
        /// a scope that holds the field. The read is reachable whenever an optimizer pass forwards
        /// the value instead of re-reading the field: CSE merging the second <c>p + q</c> of
        /// <c>K = p + q</c> / <c>Dim a = (p + q) * 2</c> into the first (#143, probe Q3n). C# and
        /// C++ were right throughout — a bare <c>K</c> IS the field there.</para>
        ///
        /// <para>⚠ Only for the <see cref="Expr"/> arms whose visitor binds through the VALUE
        /// overload. A field access, an indexer and a cast bind through the NAME overload, which
        /// never takes the member arm, so their bare read already agrees with their write.</para>
        /// </summary>
        private string BoundRef(IRValue value)
        {
            var js = SanitizeName(value.Name);
            return BindsToMember(value.Name, value.NamedAfterVariable) ? MemberReference(value.Name, js) : js;
        }

        private void Bind(string name, string expression, bool allowMember)
        {
            if (!string.IsNullOrEmpty(name)) _boundNames.Add(name);
            var js = SanitizeName(name);

            // A parameter or local — assign.
            if (_declaredNames.Contains(name)) { Line($"{js} = {expression};"); return; }

            // A CLASS MEMBER. `Count = Count + 1` produces an IRBinaryOp named `Count`
            // (IRBuilder renames a result to the variable it initialises), so a `const` here
            // would declare a fresh local and the member would never change — the method
            // would silently do nothing. Checked BEFORE the globals: class scope is nearer.
            if (BindsToMember(name, allowMember))
            { Line($"{MemberReference(name, js)} = {expression};"); return; }

            // A module-level Dim — assign.
            if (_globalNames.Contains(name)) { Line($"{js} = {expression};"); return; }

            Line($"const {js} = {expression};");
        }

        /// <summary>
        /// The JS allocation for a sized array declaration, or null when the type is not a
        /// sized array (leave the declaration bare).
        ///
        /// <para><b>One helper, three callers.</b> Locals, module globals and class fields all
        /// declare arrays. The C# backend sized only locals, so a module-level <c>Dim g(4)</c>
        /// and a field <c>Public Cells(9)</c> emitted bare null references; the C++ backend hit
        /// the identical split. Everything routes through here.</para>
        ///
        /// <para><b><c>.fill()</c> is not cosmetic.</b> <c>new Array(4)</c> is a SPARSE array
        /// whose holes read as <c>undefined</c> and which iteration treats differently from
        /// filled slots. BasicLang expects 0 / "" / false per element type.</para>
        ///
        /// <para>⚠ <c>ArrayDimensionSizes</c> entries are ELEMENT COUNTS: do not add one here.
        /// The parser has already turned the paren form's upper bound into a count
        /// (<c>Dim a(4)</c> reaches every backend as 5, <c>Dim a[4]</c> as 4), so every backend
        /// allocates exactly what it is given.</para>
        /// </summary>
        private string ArrayInitializer(TypeInfo type)
        {
            if (type == null || type.Kind != TypeKind.Array) return null;
            if (type.ElementType == null) return null;

            var sizes = type.ArrayDimensionSizes;
            if (sizes == null || sizes.Count == 0) return null;

            // Zero is a legitimate size — `Dim a(0)` is an EMPTY array, and leaving it
            // undefined makes `For Each` throw at runtime rather than iterate zero times.
            // Only a negative size means "not a sized array".
            foreach (var s in sizes) if (s < 0) return null;

            var element = TypeMapper.GetDefaultValue(type.ElementType);
            var init = $"new Array({sizes[sizes.Count - 1]}).fill({element})";

            // Build outward from the innermost dimension. Array.from with a FACTORY, never
            // `new Array(d0).fill(new Array(d1)...)` — fill would share ONE row object across
            // every row, so a write to one row appears in all of them.
            for (var d = sizes.Count - 2; d >= 0; d--)
                init = $"Array.from({{length: {sizes[d]}}}, () => {init})";

            return init;
        }

        private static Exception NotYet(string node) =>
            new NotSupportedException(
                $"JavaScript backend: {node} lowering is not implemented yet. " +
                "If this construct should be REJECTED rather than lowered, add it to " +
                "JsCapabilityChecker with a BL70xx code instead of implementing it here.");

    }
}
