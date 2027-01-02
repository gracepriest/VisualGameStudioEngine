using System;
using System.Collections.Generic;
using System.Linq;
using BasicLang.Compiler.AST;
using BasicLang.Compiler;

namespace BasicLang.Compiler.SemanticAnalysis
{
    /// <summary>
    /// Represents a type in the BasicLang type system
    /// </summary>

public class TypeInfo
    {
        public string Name { get; set; }
        public TypeKind Kind { get; set; }
        private TypeInfo _baseType;
        public TypeInfo BaseType
        {
            get => _baseType ?? GenericDefinition?.BaseType;
            set => _baseType = value;
        }
        public List<TypeInfo> Interfaces { get; set; }

        /// <summary>
        /// For a generic class's own type (<c>Class Box(Of T)</c>): its type parameters' names, in
        /// order. Empty for every other type.
        /// </summary>
        public List<string> TypeParameterNames { get; set; } = new List<string>();

        /// <summary>
        /// For a constructed generic type (<c>Box(Of Integer)</c>): the class it was built from.
        /// The members are SHARED with it, still spelled with the type parameters; a use reads a
        /// member's type through <see cref="TypeArgumentMap"/>.
        /// </summary>
        public TypeInfo GenericDefinition { get; set; }

        /// <summary>
        /// Type parameter name to type argument (<c>T</c> to <c>Integer</c>) for a constructed
        /// generic type; null when this type substitutes nothing.
        /// </summary>
        public Dictionary<string, TypeInfo> TypeArgumentMap()
        {
            var names = GenericDefinition?.TypeParameterNames;
            if (names == null || names.Count == 0 || names.Count != GenericArguments.Count) return null;

            var map = new Dictionary<string, TypeInfo>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < names.Count; i++) map[names[i]] = GenericArguments[i];
            return map;
        }

        /// <summary>
        /// This type with every type parameter in <paramref name="map"/> replaced by its argument:
        /// <c>T</c>, <c>List(Of T)</c>, <c>T()</c>, <c>T?</c>, tuples. The same instance when there
        /// is nothing to replace.
        /// </summary>
        public TypeInfo Substitute(IReadOnlyDictionary<string, TypeInfo> map)
        {
            if (map == null || map.Count == 0) return this;
            if (Kind == TypeKind.TypeParameter)
                return map.TryGetValue(Name, out var argument) && argument != null ? argument : this;

            var element = ElementType?.Substitute(map);
            var underlying = UnderlyingType?.Substitute(map);
            var arguments = GenericArguments.Select(a => a?.Substitute(map)).ToList();
            var tuple = TupleElementTypes.Select(t => t?.Substitute(map)).ToList();
            if (ReferenceEquals(element, ElementType) && ReferenceEquals(underlying, UnderlyingType)
                && arguments.SequenceEqual(GenericArguments, ReferenceEqualityComparer.Instance)
                && tuple.SequenceEqual(TupleElementTypes, ReferenceEqualityComparer.Instance))
                return this;

            var result = (TypeInfo)MemberwiseClone();
            result.ElementType = element;
            result.UnderlyingType = underlying;
            result.GenericArguments = arguments;
            result.TupleElementTypes = tuple;
            // These two spell the inner type in their own name.
            if (Kind == TypeKind.Array && element != null) result.Name = $"{element.Name}[]";
            if (Kind == TypeKind.Nullable && underlying != null) result.Name = $"{underlying.Name}?";
            return result;
        }
        public List<TypeInfo> GenericArguments { get; set; }
        public TypeInfo ElementType { get; set; } // For arrays
        public TypeInfo UnderlyingType { get; set; } // For nullable types
        public List<TypeInfo> TupleElementTypes { get; set; } // For tuples
        public List<string> TupleElementNames { get; set; } // For named tuple elements
        public int ArrayRank { get; set; } // Number of dimensions

        /// <summary>
        /// Element count PER DIMENSION for a fixed-size array, in declaration order; an entry of
        /// 0 means that dimension's size is unknown (it was declared empty, as in
        /// <c>Dim a() As Integer</c>). Empty for anything that is not a sized array declaration.
        ///
        /// <para>This is the single storage for array sizing — <see cref="ArraySize"/> is a view
        /// over its first entry, so the long-standing rank-1 readers (the C# backend's
        /// <c>new int[n]</c> and the C++ backend's <c>SizedArrayInitializer</c>) keep working
        /// unchanged and cannot drift from the per-dimension list.</para>
        /// </summary>
        public List<int> ArrayDimensionSizes { get; } = new List<int>();

        /// <summary>
        /// Size of the FIRST dimension (for fixed-size arrays); 0 when unsized. A view over
        /// <see cref="ArrayDimensionSizes"/> rather than a second field, so a rank-1 array has
        /// exactly one place its size can live.
        /// </summary>
        public int ArraySize
        {
            get => ArrayDimensionSizes.Count > 0 ? ArrayDimensionSizes[0] : 0;
            set
            {
                if (ArrayDimensionSizes.Count == 0) ArrayDimensionSizes.Add(value);
                else ArrayDimensionSizes[0] = value;
            }
        }
        public bool IsPointer { get; set; }
        public bool IsNullable { get; set; }
        public bool IsFixedLengthString { get; set; }
        public int FixedStringLength { get; set; } // For fixed-length strings
        private bool _isAbstract;
        public bool IsAbstract // For abstract classes
        {
            get => _isAbstract || GenericDefinition?.IsAbstract == true;
            set => _isAbstract = value;
        }

        /// <summary>
        /// True for a type declared with <c>Extern Class</c>: it already exists in the target
        /// runtime, so BasicLang emits no declaration and — the reason this lives on TypeInfo
        /// rather than only on the IR — there is no CONSTRUCTOR to call. <c>New</c> on one is
        /// refused for the same reason <see cref="IsAbstract"/> refuses it: nothing to construct.
        /// </summary>
        public bool IsExtern { get; set; }
        // A ::-qualified suffix for a foreign C++ type that follows its generic args,
        // e.g. "::iterator" in std::vector(Of Integer)::iterator -> std::vector<int32_t>::iterator.
        public string ForeignSuffix { get; set; }

        /// <summary>
        /// P2a-2 Task 9 (spec §8.5) — <b>THE CATEGORY MARKER</b>. Non-null means this BasicLang
        /// type is a HANDLE-REPRESENTED .NET value (§8.3's "reference type → <c>uint64_t</c>
        /// handle" row): the string is <c>NetTypeResolver.TypeName</c>'s C# spelling of the .NET
        /// type (<c>System.Collections.Generic.List&lt;System.Int32&gt;</c>,
        /// <c>System.Int32[]</c>), which is the form the resolver both PRODUCES and RESOLVES
        /// (Task 8b's round trip) and the form <c>NetShimGenerator.Qualified</c> can emit.
        ///
        /// <para><b>Why a marker and not a name test — §8.5, verbatim: "Managed vs native
        /// <c>List</c> must not be decided by name."</b> A .NET method returning
        /// <c>List&lt;int&gt;</c> gives a BasicLang type whose <c>Name</c> IS <c>"List"</c> and
        /// whose <c>Kind</c> for <c>int[]</c> IS <see cref="TypeKind.Array"/> — the two spellings
        /// <c>CppCodeGenerator.MapType</c> lowers to <c>std::shared_ptr&lt;BasicLang::List&lt;…&gt;&gt;</c>
        /// and <c>std::vector&lt;…&gt;</c>. Declaring a managed handle as either of those is the
        /// WILD POINTER §8.5 exists to prevent: the 64-bit handle would be reinterpreted as a
        /// native object pointer. <c>MapType</c>, <c>BareCollectionType</c> and
        /// <c>IsCollectionType</c> therefore test THIS FIELD FIRST and answer
        /// <c>BasicLang::NetRef</c>/null/false before either branch can run.</para>
        ///
        /// <para>Distinct from the <c>BoundaryTypeRegistry.ManagedOwned</c> remap in
        /// <c>MapType</c> (the P2a-2 flip's D-P7 arm), which is keyed on the five REGISTRY names
        /// and stays scoped to them per §12.4. This field carries the same answer for the
        /// arbitrary resolved .NET types §11.4 leaves <c>Unknown</c> to the registry by design.</para>
        /// </summary>
        public string NetHandleTypeFullName { get; set; }

        /// <summary>
        /// #194: set on a type the analyzer minted for a .NET NAME (the synthetic fallback of type
        /// resolution) when .NET resolution is armed. It answers, from the resolver and lazily,
        /// whether a value of this type WIDENS to a target: a class to its base classes and the
        /// interfaces it implements (<c>SemanticAnalyzer.NetWidens</c>). Such a type carries no
        /// <see cref="BaseType"/> chain and no <see cref="Interfaces"/>, so without this
        /// <see cref="IsAssignableFrom"/> refused <c>Dim s As Stream = New MemoryStream()</c>, which
        /// VB widens under Option Strict On. Null for every other type, and with no resolver (the
        /// LSP, a WinForms/WPF project): the refusal then stands.
        /// </summary>
        internal Func<TypeInfo, bool> NetWidensTo { get; set; }

        /// <summary>
        /// For a user <c>Delegate Sub</c>/<c>Delegate Function</c> declaration: its signature —
        /// the declaration's symbol, whose <see cref="Symbol.Parameters"/> and
        /// <see cref="Symbol.ReturnType"/> (<c>Void</c> for a <c>Delegate Sub</c>) are what a
        /// lambda, an <c>AddressOf</c> and an invocation are judged against. Null for every other
        /// type, <c>Func</c>/<c>Action</c> included.
        ///
        /// <para>⭐ #187: a user delegate is target-typed EXACTLY as its structural
        /// <c>Action(Of …)</c>/<c>Func(Of …)</c> equivalent, and
        /// <c>SemanticAnalyzer.DelegateShapeOf</c> is the one mapping from this to that shape.
        /// Recorded on the type rather than looked up by name so every consumer holding the
        /// TYPE — a parameter, a field, a <c>List(Of D)</c> element, the IR builder — reaches the
        /// same signature without a scope to resolve it in.</para>
        /// </summary>
        public Symbol DelegateSignature { get; set; }

        /// <summary>
        /// For a BasicLang <c>Class</c> declaration (not an <c>Extern Class</c>): the name of every
        /// member its declaration spells — Private ones, events and nested types included, which
        /// <see cref="Members"/> does not all carry. Null for every other type. With
        /// <see cref="DeclaredBaseName"/> it is what lets a member access say "this class does not
        /// have that" rather than handing the receiver to the permissive .NET-name fallback, which
        /// claims any PascalCase name (<c>SemanticAnalyzer.LacksDeclaredMember</c>). Recorded on the
        /// type so a class that arrives from another unit carries it.
        /// </summary>
        public HashSet<string> DeclaredMemberNames { get; set; }

        /// <summary>The <c>Inherits</c> name of the declaration <see cref="DeclaredMemberNames"/> came from, or null.</summary>
        public string DeclaredBaseName { get; set; }

        public Dictionary<string, Symbol> Members { get; set; }

        public TypeInfo(string name, TypeKind kind)
        {
            Name = name;
            Kind = kind;
            Interfaces = new List<TypeInfo>();
            GenericArguments = new List<TypeInfo>();
            TupleElementTypes = new List<TypeInfo>();
            TupleElementNames = new List<string>();
            // ⛔ Case-INSENSITIVE, like every other name in the language. MEASURED with a
            // case-sensitive table: `Dim n As Integer = b.twice(3)` against `Function Twice`
            // missed the lookup, typed the call Object, and failed with "Cannot assign value
            // of type 'Object' to variable of type 'Integer'" on every backend — while the
            // statement form `c.bump()` (no type needed) sailed through. The key keeps the
            // DECLARED spelling, which is what the backends must emit (task_8f4dcdb2).
            Members = new Dictionary<string, Symbol>(StringComparer.OrdinalIgnoreCase);
        }
        
        public bool IsNumeric()
        {
            return Name == "Integer" || Name == "Long" || Name == "Single" || Name == "Double" ||
                   Name == "Byte" || Name == "SByte" || Name == "Short" || Name == "UByte" ||
                   Name == "UShort" || Name == "UInteger" || Name == "ULong" || Name == "Decimal";
        }

        public bool IsIntegral()
        {
            return Name == "Integer" || Name == "Long" || Name == "Byte" || Name == "SByte" ||
                   Name == "Short" || Name == "UByte" || Name == "UShort" || Name == "UInteger" ||
                   Name == "ULong";
        }

        // Byte is UNSIGNED (.NET semantics — matches the live C# backend's
        // Byte -> byte mapping); SByte is the signed 8-bit type.
        public bool IsUnsigned()
        {
            return Name == "Byte" || Name == "UByte" || Name == "UShort" || Name == "UInteger" ||
                   Name == "ULong";
        }

        public bool IsSigned()
        {
            return Name == "SByte" || Name == "Short" || Name == "Integer" || Name == "Long";
        }
        
        public bool IsFloatingPoint()
        {
            return Name == "Single" || Name == "Double";
        }
        
        public bool IsAssignableFrom(TypeInfo other)
        {
            if (Equals(other))
                return true;

            // Object can accept any type (boxing)
            if (Name == "Object")
                return true;

            // Foreign ::-qualified C++ types are opaque: a Foreign value is assignable to
            // a Foreign variable (e.g. Dim it As std::vector(Of Integer)::iterator = v.begin(),
            // where v.begin() is typed as the synthetic Foreign "…::begin"). The compiler
            // can't see the real C++ types, so it never compares their names here.
            if (Kind == TypeKind.Foreign && other != null && other.Kind == TypeKind.Foreign)
                return true;

            // #184: Char WIDENS to String (VB's rule, legal under Option Strict On) — a one-character
            // string. Scalars only: a Char() is not a String here. The value is converted where it
            // is stored, returned or passed (IRBuilder.WidenCharToString), so every backend sees a
            // String; the reverse, String → Char, stays refused (BC30512).
            if (IsCharToStringWidening(other, this))
                return true;

            // Numeric conversions
            if (IsNumeric() && other.IsNumeric())
            {
                // Allow implicit conversions that don't lose precision
                if (Name == "Double" && (other.Name == "Single" || other.IsIntegral()))
                    return true;
                if (Name == "Single" && other.IsIntegral())
                    return true;
                if (Name == "Long" && other.Name == "Integer")
                    return true;
                // Integrals widen to Decimal implicitly (spec 6.1 assignment
                // rules, matching .NET); Single/Double never do — there is no
                // implicit conversion between Decimal and the binary floating
                // types in either direction.
                if (Name == "Decimal" && other.IsIntegral())
                    return true;

                // NARROWING, permitted deliberately. Now that `/` correctly yields Double,
                // `Dim x As Integer = a / b` would otherwise stop compiling — and BasicLang
                // has NO `Option Strict` directive, so there would be no way for existing
                // source to opt out of the stricter rule. (`Option Public` is the only Option
                // form the language implements; `Option Explicit` does not even parse.)
                //
                // The conversion lowers exactly the way the EXPLICIT CInt() already does —
                // truncation, not VB's banker's rounding — so programs that compile today
                // keep compiling AND keep their current value. Only the value that was never
                // stored into an integer changes, which is precisely the reported bug.
                // ...and integral-to-integral narrowing, for the same reason and by the same
                // rule. `(a / b) \ c` compiles today; once `/` is Double, VB converts the
                // floating operand to Long before `\`, so that expression is now Long and
                // returning it from an Integer function is a NARROWING. Permitting the
                // floating case but not this one would leave the language half-strict and
                // would still regress working source.
                if (IsIntegral() && (other.IsFloatingPoint() || other.IsIntegral()))
                    return true;
            }
            
            // Check inheritance
            var current = other.BaseType;
            while (current != null)
            {
                if (Equals(current))
                    return true;
                current = current.BaseType;
            }
            
            // #194: a .NET-named source widens by the .NET facts — its base classes and the
            // interfaces it implements — which the arms around this one cannot see (NetWidensTo).
            // A narrowing (Stream → MemoryStream, BC30512) and an unrelated pair stay refused.
            if (other.NetWidensTo != null && other.NetWidensTo(this))
                return true;

            // Check interfaces
            if (Kind == TypeKind.Interface)
            {
                return other.Interfaces.Any(i => Equals(i));
            }

            return false;
        }

        /// <summary>
        /// #184: whether storing a <paramref name="source"/> into a <paramref name="target"/> is
        /// VB's Char → String widening — both SCALAR (never an array, a handle <c>String[]</c>
        /// included, nor a pointer). The one test the front end's widening table and the IR's
        /// conversion share, so the two cannot disagree about which stores need a conversion.
        /// </summary>
        public static bool IsCharToStringWidening(TypeInfo source, TypeInfo target) =>
            IsScalarNamed(source, "Char") && IsScalarNamed(target, "String");

        private static bool IsScalarNamed(TypeInfo type, string name) =>
            type != null && type.Kind != TypeKind.Array && type.ArrayRank == 0 && !type.IsPointer
            && string.Equals(type.Name, name, StringComparison.Ordinal);

        /// <summary>
        /// #186: whether <c>Nothing</c> converted to <paramref name="type"/> is that type's DEFAULT
        /// VALUE rather than a null reference. This is VB's rule for a value type:
        /// <c>Dim n As Integer = Nothing</c> is 0, a Structure gets every field at its default, and a
        /// type parameter gets <c>default(T)</c>.
        ///
        /// <para>The ONE list of these types, shared by three layers:</para>
        /// <list type="bullet">
        /// <item>the front end refuses <c>Is</c>/<c>IsNot</c> and <c>Case Is Nothing</c> on them
        /// (BC30020, ADR-0011 D2);</item>
        /// <item>the IR lowers a <c>Nothing</c> converted to one as its default
        /// (<c>IRBuilder.NothingAs</c>);</item>
        /// <item>C# and C++ spell a typed-null IR constant of one as <c>default(T)</c> /
        /// <c>T{}</c>.</item>
        /// </list>
        ///
        /// <para>A NULLABLE (<c>Integer?</c>) is not on the list: it is the one value type that
        /// holds Nothing. A type parameter is on it, because it may be instantiated with a value
        /// type, and <c>default(T)</c> is also right for a reference one. The P1 native structs
        /// (DateTime, TimeSpan, Guid…) are typed as synthetic CLASSES, so no kind test sees them.
        /// StringBuilder is the one NativeOwned reference type, and Decimal is already numeric.
        /// <c>EndsWith</c> is there because Categorize strips a <c>System.</c> path.</para>
        /// </summary>
        public static bool NothingIsDefaultValue(TypeInfo type)
        {
            if (type == null) return false;
            if (type.IsNumeric() || type.Name == "Boolean" || type.Name == "Char") return true;

            switch (type.Kind)
            {
                case TypeKind.Structure:
                case TypeKind.UserDefinedType:   // `Type … End Type` is a value type too
                case TypeKind.Union:
                case TypeKind.Enum:
                case TypeKind.Tuple:
                case TypeKind.TypeParameter:
                    return true;
            }

            return BoundaryTypeRegistry.Categorize(type.Name) == BoundaryTypeCategory.NativeOwned
                && !type.Name.EndsWith("StringBuilder", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The member named <paramref name="name"/> on this type, or — failing that — on the
        /// nearest base class that declares one. <see cref="Members"/> holds a type's OWN members
        /// only, so every lookup that should see an INHERITED member has to walk.
        ///
        /// <para>⛔ Nothing in the front end walked, and the language's most basic inheritance was
        /// unusable because of it: a derived class's method naming an inherited field, Const,
        /// property or Shared field was refused on all four backends, and so was
        /// <c>obj.InheritedMember</c> — measured. Only METHODS appeared to work, and not by
        /// inheritance: pass 1 flattens every procedure signature into the GLOBAL scope by bare
        /// name, so a bare inherited call found it there.</para>
        ///
        /// <para>⚠ A PRIVATE member is skipped at depth &gt; 0 and honoured at depth 0: private is
        /// private to the declaring class. Without that, whether a base's Private field resolved
        /// depended on declaration order (pass 1 filters Private out of <see cref="Members"/>,
        /// pass 2 does not), and admitting one turned a front-end acceptance into a CS0122 or a
        /// clang private-access failure in the emitted code.</para>
        ///
        /// <para>⚠ The depth guard is not decoration: a base is a NAME in the source and nothing
        /// validates that the chain is acyclic, so <c>Class A Inherits B</c> against
        /// <c>Class B Inherits A</c> would spin here forever. Failing to resolve a member is a
        /// diagnostic; hanging the compiler is not.</para>
        ///
        /// <para>⚠ A re-resolution of each base BY NAME (through the analyzer's type table) was
        /// here and is gone: it survived mutation. <see cref="BaseType"/> already holds the
        /// registered type object, so the lookup could only ever return what the walk already
        /// had — and in the one case it was meant for, a synthetic member-less stand-in minted
        /// for an unresolved base, the name is not in the table either. The IR builder's own base
        /// walks DO re-resolve, because they walk a chain of names rather than of types.</para>
        /// </summary>
        public Symbol ResolveMember(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            var guard = 0;
            for (var type = this; type != null && guard++ < 64; )
            {
                if (type.Members != null
                    && type.Members.TryGetValue(name, out var member)
                    && member != null
                    && (ReferenceEquals(type, this) || member.Access != AccessModifier.Private))
                {
                    return member;
                }

                type = type.BaseType;
            }

            return null;
        }
        
        public bool Equals(TypeInfo other)
        {
            if (other == null)
                return false;
                
            if (Name != other.Name)
                return false;
                
            if (IsPointer != other.IsPointer)
                return false;
                
            if (ArrayRank != other.ArrayRank)
                return false;
                
            if (GenericArguments.Count != other.GenericArguments.Count)
                return false;
                
            for (int i = 0; i < GenericArguments.Count; i++)
            {
                if (!GenericArguments[i].Equals(other.GenericArguments[i]))
                    return false;
            }
            
            return true;
        }
        
        public override string ToString()
        {
            var result = Name;

            if (GenericArguments.Count > 0)
            {
                result += $"<{string.Join(", ", GenericArguments.Select(t => t.ToString()))}>";
            }

            if (IsPointer)
            {
                result = $"Pointer To {result}";
            }

            // Only add array brackets if Name doesn't already end with brackets
            if (ArrayRank > 0 && !result.EndsWith("]"))
            {
                result += new string('[', ArrayRank) + new string(']', ArrayRank);
            }

            return result;
        }
    }
    
    public enum TypeKind
    {
        Primitive,      // Integer, String, etc.
        Class,
        Interface,
        Structure,
        Union,          // Union type (like C union)
        Enum,
        UserDefinedType,
        Delegate,
        TypeParameter,  // Generic type parameter
        Array,
        Pointer,
        Nullable,       // Nullable value type
        Tuple,          // Tuple type
        Void,
        Foreign      // ::-qualified opaque C++ passthrough type
    }
    
    /// <summary>
    /// Represents a symbol in the symbol table
    /// </summary>
    public class Symbol
    {
        public string Name { get; set; }
        public SymbolKind Kind { get; set; }
        public TypeInfo Type { get; set; }
        public Scope DeclaringScope { get; set; }
        public bool IsConstant { get; set; }

        /// <summary>
        /// The folded compile-time value of a <see cref="SymbolKind.Constant"/>, when it folded to
        /// one; null otherwise. Recorded so a later declaration can USE it — an array size is the
        /// first consumer (<c>Const N As Integer = 5</c> then <c>Dim a(N) As Integer</c>), and it
        /// has to be known during semantic analysis because the element count is baked into the
        /// declaration each backend emits.
        /// </summary>
        public object ConstantValue { get; set; }

        public bool IsDefined { get; set; }
        public int Line { get; set; }
        public int Column { get; set; }
        
        // For functions/methods
        public List<Symbol> Parameters { get; set; }
        public TypeInfo ReturnType { get; set; }

        // For parameters
        public bool IsOptional { get; set; }
        public bool IsParamArray { get; set; }
        public bool IsByRef { get; set; }

        /// <summary>
        /// What a call written ABOVE the declaration may also pass: the type by bare name, which for
        /// an array or generic parameter is usually Object. Its real type is known too, but the
        /// conversion check lacks conversions the target compiler has (String() to Object(), a lambda
        /// to a Predicate), so a mismatch there is left to that compiler. Null once it is declared.
        /// </summary>
        public TypeInfo AlsoAccepts { get; set; }

        /// <summary>
        /// An <c>Optional</c> parameter's declared default, as the <c>ExpressionNode</c> it was
        /// written as. <c>object</c> rather than <c>ExpressionNode</c> because this file is the
        /// symbol table and does not reference the AST; the one consumer pattern-matches it.
        ///
        /// <para>⛔ Recorded on the SYMBOL because the call site is what needs it, and a call site
        /// has the resolved callee <c>Symbol</c> and nothing else. <c>IRVariable.DefaultValue</c>
        /// already carries the same fact on the parameter DECLARATION, but reaching it from a call
        /// means finding the callee's <c>IRFunction</c> — and measured, that only exists if the
        /// callee was declared BEFORE the caller: <c>IRModule.Functions</c> is appended as each
        /// function is visited, so a call to one defined further down the file finds nothing. A
        /// fix built on that lookup would work for one declaration order and silently not the
        /// other.</para>
        ///
        /// <para>⚠ FOUR analyzer sites set it, and all four were proved load-bearing by ablation —
        /// which of them a call site reads is decided by where the callee is declared:</para>
        /// <list type="bullet">
        /// <item><c>Visit(ParameterNode)</c> — a callee declared BEFORE the caller, and every
        /// class member. Ablated: <c>MissingMethodException: Void Combined.Before(Int32)</c>.</item>
        /// <item><c>RegisterSubSignature</c> — a <c>Sub</c> declared AFTER the caller. The
        /// pre-pass symbol is what the forward reference binds to, and the declaration's own visit
        /// installs a DIFFERENT symbol (measured by identity: the call site holds #47891719 while
        /// <c>Visit(SubDeclarationNode)</c> rebuilt #958745), so the pre-pass list is the one the
        /// call reads. Ablated: <c>MissingMethodException: Void Combined.After(Int32)</c>.</item>
        /// <item><c>RegisterFunctionSignature</c> — the same, for a <c>Function</c>. Ablated:
        /// <c>MissingMethodException: Int32 Combined.FnAfter(Int32)</c>.</item>
        /// <item><c>BuildSiblingSignatureParameters</c> — a callee in ANOTHER FILE of the same
        /// project. Ablated: the emitted C# call goes from <c>Helpers.Greet(1, 5)</c> back to
        /// <c>Helpers.Greet(1)</c>.</item>
        /// </list>
        ///
        /// <para>Left null wherever a parameter symbol is synthesized rather than read from a
        /// <c>ParameterNode</c> (a property setter's <c>value</c>, an <c>Extern</c>/<c>Declare</c>
        /// signature, a lambda parameter), which simply means no default is filled — the behaviour
        /// before this existed.</para>
        /// </summary>
        public object DefaultValueExpression { get; set; }
        
        // For classes
        public List<TypeInfo> GenericParameters { get; set; }
        
        // Access control
        public AccessModifier Access { get; set; }

        /// <summary>
        /// For a <see cref="SymbolKind.Property"/> declared in BasicLang source: reading or
        /// writing it may run user code (<c>PropertyNode.IsAccessorBacked</c> — a Get/Set block,
        /// or Overridable/Overrides). False for every other symbol, a plain auto-property and a
        /// built-in or .NET property included.
        ///
        /// <para>⭐ ADR-0007: <c>IRBuilder</c> lowers a bare name bound to such a property to the
        /// node its qualified form produces (<c>IRFieldStore</c>/<c>IRFieldAccess</c>, both calls
        /// to the kill vocabulary), never to an <c>IRAssignment</c>/<c>IRVariable</c>. Recorded
        /// on the symbol because the analyzer's binding is all the IR builder has at the use,
        /// whatever the declaration order and whichever file declares the class.</para>
        /// </summary>
        public bool IsAccessorBacked { get; set; }

        /// <summary>
        /// For a class <see cref="SymbolKind.Property"/>: declared <c>Shared</c>. False for every
        /// other symbol.
        ///
        /// <para>Read by <c>IRBuilder</c>'s bare-name lowering (ADR-0007): the qualified form's
        /// receiver is <c>Me</c> for an instance property but the DECLARING CLASS for a Shared one
        /// (<c>Box.P</c>) — <c>this.P</c> on a static member is CS0176 on C#, and on JavaScript
        /// reads a property of the INSTANCE where the static lives on the class.</para>
        /// </summary>
        public bool IsShared { get; set; }

        /// <summary>
        /// For a <see cref="SymbolKind.Property"/> declared in BasicLang source — a class's or an
        /// INTERFACE's: declared <c>ReadOnly</c> / <c>WriteOnly</c>; and the built-in
        /// <c>Exception</c>'s hand-built <c>Message</c> / <c>StackTrace</c> / <c>InnerException</c>,
        /// ReadOnly as in .NET (#220). False for every other symbol. A .NET property binds no
        /// symbol at all; its ReadOnly-ness is a fact of the hand-built tables or of metadata,
        /// judged by <c>SemanticAnalyzer.ReadOnlyNetPropertyName</c> (#222; task #178's rule 5,
        /// "left to csc unless it is positively known", now that it is).
        ///
        /// <para>⭐ Read by the analyzer's two access judgments: a write of a ReadOnly property is
        /// VB's BC30526 (<c>SemanticAnalyzer.CheckPropertyWrite</c>) and a read of a WriteOnly one
        /// is BC30524 (<c>SemanticAnalyzer.CheckPropertyRead</c>). Recorded on the SYMBOL, not
        /// looked up from the declaration, because the symbol is what a use binds to — the
        /// receiver's STATIC type picks it, which is VB's rule: a property ReadOnly on an interface
        /// is ReadOnly through that interface even when the implementing class adds a setter.</para>
        ///
        /// <para>⚠ Every site that makes a property symbol from a <c>PropertyNode</c> sets these:
        /// <c>Visit(PropertyNode)</c>, the pass-1/sibling signature
        /// (<c>PopulateClassMemberSignatures</c> — what a use binds to when the class is declared
        /// below it or in another file), the interface member in <c>Visit(InterfaceNode)</c>, and
        /// the LSP's cross-file member tables (<c>LspProjectContext</c>). A site that forgot them
        /// makes the property silently writable from exactly one declaration order.</para>
        /// </summary>
        public bool IsReadOnly { get; set; }

        /// <summary>The WriteOnly half of <see cref="IsReadOnly"/>.</summary>
        public bool IsWriteOnly { get; set; }

        /// <summary>
        /// For a class <see cref="SymbolKind.Property"/>: AUTO-implemented (<c>PropertyNode.IsAuto</c>
        /// — no Get/Set block, so the property IS its storage). False for every other symbol.
        ///
        /// <para>Read by VB's one exception to BC30526: a ReadOnly auto-property may be assigned
        /// in a constructor of its own class, because the assignment stores the backing field
        /// (<c>SemanticAnalyzer.IsReadOnlyAutoPropertyInitialization</c>). A ReadOnly property
        /// with a Get body has no storage to initialize, so the exception never covers it.</para>
        /// </summary>
        public bool IsAutoProperty { get; set; }

        // For extern declarations
        public bool IsExtern { get; set; }
        public Dictionary<string, string> ExternImplementations { get; set; }

        // For imported symbols (from other modules)
        public bool IsImported { get; set; }
        public string SourceModule { get; set; }

        /// <summary>
        /// The <c>Module</c> block that DECLARES this module-level variable or constant, or null
        /// for anything else (a local, a parameter, a class member, a file-scope declaration).
        ///
        /// <para>⛔ This is what lets a reference lower to the REAL global. Before it existed, a
        /// qualified <c>Helpers.Value</c> fell through every resolution channel to the permissive
        /// "any PascalCase name could be a .NET type" fallback and was typed Object, so the IR
        /// builder emitted a field read on a phantom variable named <c>Helpers</c>: C++ said
        /// "'Helpers' was not declared", JavaScript threw ReferenceError, MSIL threw
        /// MissingFieldException on <c>System.Object.Value</c>, and only C# survived — by
        /// re-emitting the text and letting csc resolve it. The UNQUALIFIED cross-module form
        /// took the same fallback: it "worked" on C++ and JavaScript only because the emitted
        /// bare global happened to share the name, and <c>Value + 1</c> was refused as
        /// "requires numeric operands".</para>
        ///
        /// <para>⚠ Distinct from <see cref="IsImported"/>/<see cref="SourceModule"/>, which mean
        /// "from ANOTHER compilation unit". A same-file module member is not imported, but it
        /// lowers the same way — a global carrying its owning module — so the IR builder checks
        /// either. <see cref="SourceModule"/> is set alongside this so the one consumer that
        /// reads only that (the C# backend's cross-module qualification) sees the owner too.</para>
        /// </summary>
        public string OwningModule { get; set; }

        // Signature-level symbol registered from a parsed-but-not-yet-compiled
        // sibling's AST (order-independent cross-file resolution scaffolding).
        // Never re-exported: the declaring unit exports the real symbol itself.
        public bool IsSiblingSignature { get; set; }

        // File that declares this symbol (set for project-wide/cross-file
        // symbols so hover/definition can point at the actual defining file
        // even when several files contribute to one module)
        public string SourceFilePath { get; set; }

        // For external library symbols
        public bool IsPublic { get; set; }
        public string ExternLibrary { get; set; }
        public string ExternAlias { get; set; }
        public List<NetMemberInfo> NetMembers { get; set; }
        public Type NetType { get; set; }

        public Symbol(string name, SymbolKind kind) : this(name, kind, null, 0, 0)
        {
        }

        public Symbol(string name, SymbolKind kind, TypeInfo type, int line, int column)
        {
            Name = name;
            Kind = kind;
            Type = type;
            Line = line;
            Column = column;
            Parameters = new List<Symbol>();
            GenericParameters = new List<TypeInfo>();
            IsDefined = true;
            Access = AccessModifier.Public;
        }
        
        public override string ToString()
        {
            return $"{Kind} {Name} : {Type}";
        }
    }
    
    public enum SymbolKind
    {
        Variable,
        Constant,
        Parameter,
        Function,
        Subroutine,
        Class,
        Interface,
        Structure,
        Type,
        Module,
        Namespace,
        TypeParameter,
        Property,
        Event
    }
    
    /// <summary>
    /// Represents a scope in the program
    /// </summary>
    public class Scope
    {
        public string Name { get; set; }
        public ScopeKind Kind { get; set; }
        public Scope Parent { get; set; }
        public List<Scope> Children { get; set; }
        public Dictionary<string, Symbol> Symbols { get; set; }
        
        // For function/method scopes
        public TypeInfo ReturnType { get; set; }

        // True when the enclosing function/sub is declared Async
        public bool IsAsync { get; set; }

        /// <summary>
        /// Non-null only while the analyzer is INFERRING the return type of a multi-line
        /// <c>Function</c> lambda that has neither an <c>As</c> clause nor a <c>Func</c> target
        /// (#164): the types of the lambda's own <c>Return</c> expressions, collected so VB's
        /// dominant type can be chosen once the body is analyzed. <see cref="ReturnType"/> is
        /// unknown (null) for as long as this is set, so a <c>Return</c> is recorded here rather
        /// than checked against it. A nested lambda has its own function scope, so its
        /// <c>Return</c> never lands in an enclosing lambda's list.
        /// </summary>
        public List<TypeInfo> InferredReturnTypes { get; set; }

        // For class scopes
        public TypeInfo ClassType { get; set; }
        
        public Scope(string name, ScopeKind kind, Scope parent)
        {
            Name = name;
            Kind = kind;
            Parent = parent;
            Children = new List<Scope>();
            Symbols = new Dictionary<string, Symbol>(StringComparer.OrdinalIgnoreCase);
            
            if (parent != null)
            {
                parent.Children.Add(this);
            }
        }
        
        public bool Define(Symbol symbol)
        {
            if (Symbols.ContainsKey(symbol.Name))
            {
                return false; // Already defined
            }
            
            Symbols[symbol.Name] = symbol;
            symbol.DeclaringScope = this;
            return true;
        }
        
        public Symbol Resolve(string name)
        {
            if (Symbols.TryGetValue(name, out var symbol))
            {
                return symbol;
            }
            
            // Look in parent scope
            if (Parent != null)
            {
                return Parent.Resolve(name);
            }
            
            return null;
        }
        
        public Symbol ResolveLocal(string name)
        {
            Symbols.TryGetValue(name, out var symbol);
            return symbol;
        }
        
        public bool IsInLoop()
        {
            if (Kind == ScopeKind.Loop)
                return true;
                
            if (Parent != null)
                return Parent.IsInLoop();
                
            return false;
        }
        
        public bool IsInFunction()
        {
            if (Kind == ScopeKind.Function || Kind == ScopeKind.Subroutine)
                return true;
                
            if (Parent != null)
                return Parent.IsInFunction();
                
            return false;
        }
        
        public Scope GetFunctionScope()
        {
            if (Kind == ScopeKind.Function || Kind == ScopeKind.Subroutine)
                return this;
                
            if (Parent != null)
                return Parent.GetFunctionScope();
                
            return null;
        }
        
        public Scope GetClassScope()
        {
            if (Kind == ScopeKind.Class)
                return this;

            if (Parent != null)
                return Parent.GetClassScope();

            return null;
        }


        public override string ToString()
        {
            return $"{Kind} Scope: {Name} ({Symbols.Count} symbols)";
        }
    }
    
    public enum ScopeKind
    {
        Global,
        Namespace,
        Module,
        Class,
        Interface,
        Function,
        Subroutine,
        Block,
        Loop
    }
    
    /// <summary>
    /// Manages the type system
    /// </summary>
    public class TypeManager
    {
        private readonly Dictionary<string, TypeInfo> _types;
        
        public TypeInfo IntegerType { get; }
        public TypeInfo LongType { get; }
        public TypeInfo SingleType { get; }
        public TypeInfo DoubleType { get; }
        public TypeInfo StringType { get; }
        public TypeInfo BooleanType { get; }
        public TypeInfo CharType { get; }
        public TypeInfo VoidType { get; }
        public TypeInfo ObjectType { get; }

        // Additional numeric types
        public TypeInfo ByteType { get; }
        public TypeInfo ShortType { get; }
        public TypeInfo UByteType { get; }
        public TypeInfo UShortType { get; }
        public TypeInfo UIntegerType { get; }
        public TypeInfo ULongType { get; }

        public TypeInfo ExceptionType { get; }

        public TypeManager()
        {
            _types = new Dictionary<string, TypeInfo>(StringComparer.OrdinalIgnoreCase);

            // Define built-in types
            IntegerType = DefineBuiltInType("Integer", TypeKind.Primitive);
            LongType = DefineBuiltInType("Long", TypeKind.Primitive);
            SingleType = DefineBuiltInType("Single", TypeKind.Primitive);
            DoubleType = DefineBuiltInType("Double", TypeKind.Primitive);
            StringType = DefineBuiltInType("String", TypeKind.Primitive);
            BooleanType = DefineBuiltInType("Boolean", TypeKind.Primitive);
            CharType = DefineBuiltInType("Char", TypeKind.Primitive);
            VoidType = DefineBuiltInType("Void", TypeKind.Void);
            ObjectType = DefineBuiltInType("Object", TypeKind.Class);
            ExceptionType = DefineBuiltInType("Exception", TypeKind.Class);

            // Additional numeric types (signed)
            ByteType = DefineBuiltInType("Byte", TypeKind.Primitive);
            ShortType = DefineBuiltInType("Short", TypeKind.Primitive);

            // Unsigned types
            UByteType = DefineBuiltInType("UByte", TypeKind.Primitive);
            UShortType = DefineBuiltInType("UShort", TypeKind.Primitive);
            UIntegerType = DefineBuiltInType("UInteger", TypeKind.Primitive);
            ULongType = DefineBuiltInType("ULong", TypeKind.Primitive);

            // Add members to Exception type. All three are ReadOnly in .NET (#220): a write is VB's
            // BC30526 through the same CheckPropertyWrite as a user ReadOnly property, and a ByRef
            // argument is copied in and never written back (IsCopyOutPropertyArgument).
            ExceptionType.Members["Message"] = new Symbol("Message", SymbolKind.Property, StringType, 0, 0) { IsReadOnly = true };
            ExceptionType.Members["StackTrace"] = new Symbol("StackTrace", SymbolKind.Property, StringType, 0, 0) { IsReadOnly = true };
            ExceptionType.Members["InnerException"] = new Symbol("InnerException", SymbolKind.Property, ExceptionType, 0, 0) { IsReadOnly = true };
        }
        
        private TypeInfo DefineBuiltInType(string name, TypeKind kind)
        {
            var type = new TypeInfo(name, kind);
            _types[name] = type;
            return type;
        }
        
        public TypeInfo DefineType(string name, TypeKind kind)
        {
            if (_types.ContainsKey(name))
            {
                return null; // Already defined
            }
            
            var type = new TypeInfo(name, kind);
            _types[name] = type;
            return type;
        }
        
        /// <summary>Make a completed sibling unit's type visible to this unit's TypeManager.</summary>
        public void ImportType(TypeInfo type)
        {
            if (type == null || string.IsNullOrEmpty(type.Name)) return;
            if (!_types.ContainsKey(type.Name)) _types[type.Name] = type;
        }

        public TypeInfo GetType(string name)
        {
            _types.TryGetValue(name, out var type);
            return type;
        }
        
        public TypeInfo CreateArrayType(TypeInfo elementType, int rank, int size = 0)
        {
            var name = $"{elementType.Name}[]";

            var arrayType = new TypeInfo(name, TypeKind.Array)
            {
                ElementType = elementType,
                ArrayRank = rank,
                ArraySize = size
            };

            return arrayType;
        }

        /// <summary>
        /// Creates an array type from its per-dimension element counts (0 = that dimension's size
        /// is unknown). The rank is the number of dimensions, so rank and sizes cannot disagree —
        /// which is what a multi-dimensional declaration needs the backends to be able to trust
        /// when they size the storage.
        /// </summary>
        public TypeInfo CreateArrayType(TypeInfo elementType, List<int> dimensionSizes)
        {
            var arrayType = new TypeInfo($"{elementType.Name}[]", TypeKind.Array)
            {
                ElementType = elementType,
                ArrayRank = dimensionSizes?.Count ?? 0
            };

            if (dimensionSizes != null)
                arrayType.ArrayDimensionSizes.AddRange(dimensionSizes);

            return arrayType;
        }
        
        public TypeInfo CreatePointerType(TypeInfo targetType)
        {
            var pointerType = new TypeInfo($"Pointer To {targetType.Name}", TypeKind.Pointer)
            {
                IsPointer = true,
                ElementType = targetType  // The type the pointer points to
            };

            return pointerType;
        }
        
        public TypeInfo CreateGenericType(string name, List<TypeInfo> typeArguments)
        {
            var baseType = GetType(name);
            return baseType == null ? null : CreateGenericType(baseType, typeArguments);
        }

        public static TypeInfo CreateGenericType(TypeInfo definition, List<TypeInfo> typeArguments)
        {
            var genericType = new TypeInfo(definition.Name, definition.Kind) { GenericDefinition = definition };
            genericType.GenericArguments.AddRange(typeArguments);

            // ⛔ Shared, not copied: a reference to Box(Of Integer) is often resolved while Box's own
            // members are still being read, and a copy kept whatever had been registered by then.
            genericType.Members = definition.Members;
            genericType.Interfaces = definition.Interfaces;

            return genericType;
        }
        
        public bool AreCompatible(TypeInfo left, TypeInfo right)
        {
            return left.IsAssignableFrom(right);
        }
        
        /// <summary>
        /// Returns the promoted type for a binary operation, or NULL when the
        /// pair has no implicit common type (today only Decimal vs
        /// Single/Double, spec 6.1). This method has no diagnostics channel:
        /// the null sentinel is turned into the CType-hinted error at the
        /// Visit(BinaryExpressionNode) call site.
        /// </summary>
        public TypeInfo GetCommonType(TypeInfo left, TypeInfo right)
        {
            if (left.Equals(right))
                return left;

            // Decimal promotions come BEFORE the Double/Single/Long ladder
            // (else Decimal + Long would silently type Long): Decimal op
            // integral -> Decimal (integrals widen implicitly, matching .NET);
            // Decimal op Single/Double -> null (no implicit conversion in
            // either direction, matching C#). A Decimal paired with a
            // non-numeric type falls through to the assignability/hierarchy
            // logic below like any other type.
            if (left.Name == "Decimal" || right.Name == "Decimal")
            {
                var other = left.Name == "Decimal" ? right : left;
                if (other.Name == "Decimal" || other.IsIntegral())
                    return left.Name == "Decimal" ? left : right;
                if (other.IsFloatingPoint())
                    return null;
            }

            // Numeric promotions
            if (left.IsNumeric() && right.IsNumeric())
            {
                if (left.Name == "Double" || right.Name == "Double")
                    return DoubleType;
                if (left.Name == "Single" || right.Name == "Single")
                    return SingleType;
                if (left.Name == "Long" || right.Name == "Long")
                    return LongType;
                return IntegerType;
            }
            
            // Check if one is assignable to the other
            if (left.IsAssignableFrom(right))
                return left;
            if (right.IsAssignableFrom(left))
                return right;
                
            // Find common base class
            var leftHierarchy = new List<TypeInfo>();
            var current = left;
            while (current != null)
            {
                leftHierarchy.Add(current);
                current = current.BaseType;
            }
            
            current = right;
            while (current != null)
            {
                if (leftHierarchy.Contains(current))
                    return current;
                current = current.BaseType;
            }
            
            return ObjectType;
        }
    }
    
    /// <summary>
    /// Semantic error information
    /// </summary>
    public class SemanticError
    {
        public string Message { get; set; }
        public int Line { get; set; }
        public int Column { get; set; }
        public ErrorSeverity Severity { get; set; }
        public string ErrorCode { get; set; }
        public string Suggestion { get; set; }
        public string ExpectedType { get; set; }
        public string ActualType { get; set; }

        public SemanticError(string message, int line, int column, ErrorSeverity severity = ErrorSeverity.Error)
        {
            Message = message;
            Line = line;
            Column = column;
            Severity = severity;
        }

        /// <summary>
        /// Create an error with a suggestion for fixing it
        /// </summary>
        public static SemanticError WithSuggestion(string message, int line, int column, string suggestion)
        {
            return new SemanticError(message, line, column) { Suggestion = suggestion };
        }

        /// <summary>
        /// Create a type mismatch error with expected and actual types
        /// </summary>
        public static SemanticError TypeMismatch(string message, int line, int column, string expectedType, string actualType)
        {
            return new SemanticError(message, line, column)
            {
                ErrorCode = "BL3001",
                ExpectedType = expectedType,
                ActualType = actualType
            };
        }

        /// <summary>
        /// Create an undefined symbol error
        /// </summary>
        public static SemanticError UndefinedSymbol(string symbolName, int line, int column, string suggestion = null)
        {
            var msg = $"Undefined identifier '{symbolName}'";
            if (!string.IsNullOrEmpty(suggestion))
                msg += $". Did you mean '{suggestion}'?";
            return new SemanticError(msg, line, column)
            {
                ErrorCode = "BL3002",
                Suggestion = suggestion != null ? $"Replace '{symbolName}' with '{suggestion}'" : null
            };
        }

        public override string ToString()
        {
            var result = $"{Severity} at line {Line}, column {Column}: {Message}";
            if (!string.IsNullOrEmpty(Suggestion))
                result += $"\n  Suggestion: {Suggestion}";
            return result;
        }
    }

    public enum ErrorSeverity
    {
        Warning,
        Error
    }
}
