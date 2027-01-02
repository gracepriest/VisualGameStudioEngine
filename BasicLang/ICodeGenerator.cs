using System;
using System.Collections.Generic;
using BasicLang.Compiler.IR;
using BasicLang.Compiler.SemanticAnalysis;

namespace BasicLang.Compiler.CodeGen
{
    /// <summary>
    /// Target platforms supported by the compiler
    /// </summary>
    public enum TargetPlatform
    {
        CSharp,
        Cpp,
        LLVM,
        MSIL,
        // APPEND ONLY — these ordinals are persisted in .blproj <TargetBackend> values.
        // Inserting a member above shifts the existing four and silently retargets
        // every stored project. Pinned by JavaScriptBackendRegistrationTests.
        JavaScript
    }

    /// <summary>
    /// Abstract interface for all code generators
    /// Enables pluggable backends for different target languages
    /// </summary>
    public interface ICodeGenerator : IIRVisitor
    {
        /// <summary>
        /// Generate code from IR module
        /// </summary>
        string Generate(IRModule module);

        /// <summary>
        /// Get the backend name
        /// </summary>
        string BackendName { get; }

        /// <summary>
        /// Get the target platform
        /// </summary>
        TargetPlatform Target { get; }

        /// <summary>
        /// Get the type mapper for this backend
        /// </summary>
        ITypeMapper TypeMapper { get; }
    }

    /// <summary>
    /// Interface for mapping BasicLang types to target language types
    /// </summary>
    public interface ITypeMapper
    {
        /// <summary>
        /// Map a BasicLang type to target language type string
        /// </summary>
        string MapType(TypeInfo type);

        /// <summary>
        /// Map a binary operator to target language operator
        /// </summary>
        string MapBinaryOperator(BinaryOpKind op);

        /// <summary>
        /// Map a comparison operator to target language operator
        /// </summary>
        string MapComparisonOperator(CompareKind op);

        /// <summary>
        /// Map a unary operator to target language operator
        /// </summary>
        string MapUnaryOperator(UnaryOpKind op);

        /// <summary>
        /// Get default value expression for a type
        /// </summary>
        string GetDefaultValue(TypeInfo type);
    }
    
    /// <summary>
    /// Base class for code generators with common functionality
    /// </summary>
    public abstract class CodeGeneratorBase : ICodeGenerator
    {
        protected int _indentLevel;
        protected int _tempCounter;
        protected IRFunction _currentFunction;
        protected readonly Dictionary<IRValue, string> _valueNames;
        protected readonly HashSet<string> _usings;
        protected readonly Dictionary<string, string> _typeMap;
        protected ITypeMapper _typeMapper;

        /// <summary>
        /// Temp-shaped names the PROGRAM owns (<see cref="IRTempNames.UserOwned"/>), which
        /// <see cref="NextTempName"/> must never hand out. A generator sets this at the start of
        /// each Generate; empty (the default, and almost every program) changes nothing.
        /// </summary>
        protected HashSet<string> _userTempShapedNames = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The next <c>t{N}</c> temp name that is not a user name. ⛔ A bare counter emitted a
        /// temp called <c>t1</c> into a C++ function that already declares the user's local
        /// <c>t1</c> — "redeclaration of 'int32_t t1'" (MEASURED on master 883fb1d).
        /// </summary>
        protected string NextTempName()
        {
            string name;
            do { name = $"t{_tempCounter++}"; } while (_userTempShapedNames.Contains(name));
            return name;
        }

        public abstract string BackendName { get; }
        public abstract TargetPlatform Target { get; }
        public ITypeMapper TypeMapper => _typeMapper;

        protected CodeGeneratorBase()
        {
            _indentLevel = 0;
            _tempCounter = 0;
            _valueNames = new Dictionary<IRValue, string>();
            _usings = new HashSet<string>();
            _typeMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            InitializeTypeMap();
        }

        /// <summary>
        /// Initialize language-specific type mappings
        /// Override in derived classes
        /// </summary>
        protected virtual void InitializeTypeMap()
        {
            _typeMap["Integer"] = "int";
            _typeMap["Long"] = "long";
            _typeMap["Single"] = "float";
            _typeMap["Double"] = "double";
            _typeMap["String"] = "string";
            _typeMap["Boolean"] = "bool";
            _typeMap["Char"] = "char";
            _typeMap["Void"] = "void";
            _typeMap["Object"] = "object";
        }
        
        public abstract string Generate(IRModule module);
        
        // Visitor methods - implement in derived classes
        public abstract void Visit(IRFunction function);
        public abstract void Visit(BasicBlock block);
        public abstract void Visit(IRConstant constant);
        public abstract void Visit(IRVariable variable);
        public abstract void Visit(IRBinaryOp binaryOp);
        public abstract void Visit(IRUnaryOp unaryOp);
        public abstract void Visit(IRAssignment assignment);
        public abstract void Visit(IRLoad load);
        public abstract void Visit(IRStore store);
        public abstract void Visit(IRCall call);
        public abstract void Visit(IRReturn ret);
        public abstract void Visit(IRBranch branch);
        public abstract void Visit(IRConditionalBranch condBranch);
        public abstract void Visit(IRPhi phi);
        public abstract void Visit(IRAlloca alloca);
        public abstract void Visit(IRGetElementPtr gep);
        public abstract void Visit(IRCast cast);
        public abstract void Visit(IRCompare compare);

        /// <summary>
        /// ABSTRACT, deliberately (ADR-0011 D5): `Is` / `IsNot` is reference identity, and a
        /// backend that has not implemented it must not compile — never inherit a no-op or a
        /// value comparison.
        /// </summary>
        public abstract void Visit(IRIdentityCompare identityCompare);
        public abstract void Visit(IRSwitch switchInst);
        public abstract void Visit(IRLabel label);
        public abstract void Visit(IRComment comment);
        public abstract void Visit(IRArrayAlloc arrayAlloc);
        public abstract void Visit(IRArrayStore arrayStore);
        public abstract void Visit(IRAwait awaitInst);
        public abstract void Visit(IRYield yieldInst);
        public abstract void Visit(IRNewObject newObj);
        public abstract void Visit(IRInstanceMethodCall methodCall);
        public abstract void Visit(IRBaseMethodCall baseCall);
        public abstract void Visit(IRFieldAccess fieldAccess);
        public abstract void Visit(IRFieldStore fieldStore);
        public abstract void Visit(IRTupleElement tupleElement);
        public abstract void Visit(IRTryCatch tryCatch);
        public abstract void Visit(IRInlineCode inlineCode);
        public abstract void Visit(IRForEach forEach);
        public abstract void Visit(IRIndexerAccess indexer);

        /// <summary>Virtual no-op: backends without exception support (LLVM, MSIL) ignore throws.</summary>
        public virtual void Visit(IRThrow throwInst) { }

        /// <summary>
        /// Virtual: collection-indexer write (`coll[i] = v`). Backends that don't yet lower
        /// this (LLVM, MSIL) inherit the no-op; C++ overrides for List/Dictionary semantics.
        /// </summary>
        // TODO(Task 6): LLVM/MSIL silently drop collection indexed writes until ForeignFeatureChecker rejects collections on those backends.
        public virtual void Visit(IRIndexerStore indexerStore) { }

        /// <summary>
        /// Virtual that THROWS: an <see cref="IRDelegateCreate"/> exists only in ClosureLowering's
        /// output, which only the MSIL and C++ backends run, on a clone of the module (ADR-0010 D1;
        /// C++ since #140). Both override this; LLVM reaching it means the lowered form leaked.
        /// </summary>
        public virtual void Visit(IRDelegateCreate delegateCreate) =>
            throw new InvalidOperationException(
                $"{BackendName} reached an IRDelegateCreate. That node is produced only by "
                + "ClosureLowering, which only the MSIL backend runs, on a clone of the module "
                + "(ADR-0010 D1).");

        /// <summary>
        /// ABSTRACT (ADR-0016 D1): the explicit base-constructor call is an instruction in the
        /// constructor's prologue, and a backend that emitted nothing for it would construct an
        /// object whose base never ran. C++, MSIL and LLVM each say what they do with it.
        /// </summary>
        public abstract void Visit(IRBaseConstructorCall baseConstructorCall);

        /// <summary>
        /// Map IR type to target language type
        /// </summary>
        protected virtual string MapType(TypeInfo type)
        {
            if (type == null) return "object";
            
            if (_typeMap.TryGetValue(type.Name, out var mapped))
                return mapped;
            
            return type.Name;
        }
        
        /// <summary>
        /// Get or generate name for IR value.
        /// Virtual so backends can intercept special values (e.g. inline lambda references).
        /// </summary>
        protected virtual string GetValueName(IRValue value)
        {
            if (value is IRConstant constant)
                return EmitConstant(constant);
            
            if (_valueNames.TryGetValue(value, out var name))
                return name;
            
            // Generate new name
            if (value is IRVariable variable)
                name = SanitizeName(variable.Name);
            else
                name = NextTempName();

            _valueNames[value] = name;
            return name;
        }
        
        /// <summary>
        /// Emit a constant value in target language syntax
        /// Override in derived classes for language-specific formatting
        /// </summary>
        protected virtual string EmitConstant(IRConstant constant)
        {
            if (constant.Value == null) return "null";
            if (constant.Value is bool b) return b ? "true" : "false";
            if (constant.Value is string s) return $"\"{EscapeString(s)}\"";
            if (constant.Value is char c) return $"'{EscapeChar(c)}'";
            if (constant.Value is float f) return $"{f}f";
            return constant.Value.ToString();
        }
        
        /// <summary>
        /// Sanitize identifiers for target language
        /// </summary>
        protected virtual string SanitizeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "_unnamed";

            // Convert VB.NET's "Me" to "this" (C#/C++/etc.)
            if (name.Equals("Me", StringComparison.OrdinalIgnoreCase))
                return "this";

            var sanitized = "";
            foreach (var ch in name)
            {
                if (char.IsLetterOrDigit(ch) || ch == '_' || Lexer.IsCombiningMark(ch))
                    sanitized += ch;
            }

            if (sanitized.Length == 0) return "_unnamed";
            if (char.IsDigit(sanitized[0])) sanitized = "_" + sanitized;

            return sanitized;
        }
        
        protected string EscapeString(string str)
        {
            return str.Replace("\\", "\\\\")
                     .Replace("\"", "\\\"")
                     .Replace("\n", "\\n")
                     .Replace("\r", "\\r")
                     .Replace("\t", "\\t");
        }
        
        protected string EscapeChar(char ch)
        {
            return ch switch
            {
                '\'' => "\\'",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                _ => ch.ToString()
            };
        }
        
        protected void Indent() => _indentLevel++;
        protected void Unindent() => _indentLevel = Math.Max(0, _indentLevel - 1);
    }
}
