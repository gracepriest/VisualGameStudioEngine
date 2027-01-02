using System;
using System.Collections.Generic;
using System.Linq;
using BasicLang.Compiler.AST;

namespace BasicLang.Compiler
{
    /// <summary>
    /// Recursive descent parser for BasicLang
    /// </summary>
    public class Parser
    {
        private readonly List<Token> _tokens;
        private int _current;
        private readonly List<ParseError> _errors;
        private readonly Stack<string> _context;
        private const int MaxErrors = 100;
        private bool _panicMode;

        public Parser(List<Token> tokens)
        {
            _tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
            _current = 0;
            _errors = new List<ParseError>();
            _context = new Stack<string>();
            _panicMode = false;

            // Remove comments and filter unnecessary tokens
            _tokens = _tokens.Where(t => t.Type != TokenType.Comment).ToList();
        }

        /// <summary>
        /// Gets all parsing errors collected during parsing
        /// </summary>
        public IReadOnlyList<ParseError> Errors => _errors.AsReadOnly();

        /// <summary>
        /// Parse the token stream into an AST
        /// </summary>
        public ProgramNode Parse()
        {
            var program = new ProgramNode(1, 1);

            while (!IsAtEnd())
            {
                SkipNewlines();

                if (IsAtEnd())
                    break;

                try
                {
                    var declaration = ParseTopLevelDeclaration();
                    if (declaration != null)
                    {
                        program.Declarations.Add(declaration);
                    }
                }
                catch (ParseException ex)
                {
                    // Record error and attempt recovery
                    RecordError(ex.Message, ex.Token, ex.Suggestion);
                    Synchronize();
                }

                SkipNewlines();
            }

            return program;
        }

        // ====================================================================
        // Top-Level Declarations
        // ====================================================================

        /// <summary>
        /// The access a declaration gets when it names none. VB's table: a Module's (or a file's)
        /// Functions and Subs are <b>Public</b>; its variables and constants are <b>Private</b>.
        ///
        /// <para>⛔ A procedure defaulted to Private here — the opposite of the language — and only
        /// C# ever noticed, because csc is the one backend that enforces the <c>private static</c>
        /// the C# backend emits per Module class: a plain <c>Function Twice</c> ran from any module
        /// on C++, JavaScript and MSIL and was CS0122 on C#. Every arm that used to write
        /// <c>Private</c> for a Function or Sub now writes this; variables, constants and nested
        /// types keep the Private they always had.</para>
        /// </summary>
        private const AccessModifier ImplicitProcedureAccess = AccessModifier.Public;

        /// <summary>The no-modifier default for a Dim, Const, Class, Enum or Structure member.</summary>
        private const AccessModifier ImplicitMemberAccess = AccessModifier.Private;

        private ASTNode ParseTopLevelDeclaration()
        {
            SkipNewlines();

            if (Check(TokenType.Namespace))
                return ParseNamespace();
            if (Check(TokenType.Module))
                return ParseModule();
            if (Check(TokenType.Using))
                return ParseUsing();
            if (Check(TokenType.Import))
                return ParseImport();
            if (Check(TokenType.Class))
                return ParseClass();
            if (Check(TokenType.Interface))
                return ParseInterface();
            if (Check(TokenType.Enum))
                return ParseEnum();
            if (Check(TokenType.Type))
                return ParseType();
            if (Check(TokenType.Structure))
                return ParseStructure();
            if (Check(TokenType.Union))
                return ParseUnion();
            if (Check(TokenType.Template))
                return ParseTemplate();
            if (Check(TokenType.Delegate))
                return ParseDelegate();
            if (Check(TokenType.TypeDefine))
                return ParseTypeDefine();
            if (Check(TokenType.Extern))
                return ParseExtern();
            if (Check(TokenType.Declare))
                return ParseDeclare();
            if (Check(TokenType.Extension))
                return ParseExtensionMethod();
            // Handle MustInherit modifier for classes
            if (Check(TokenType.MustInherit))
            {
                Advance(); // consume MustInherit
                if (Check(TokenType.Class))
                {
                    var cls = ParseClass();
                    cls.IsAbstract = true;
                    return cls;
                }
                throw new ParseException("Expected 'Class' after 'MustInherit'", Peek());
            }
            // Handle visibility and other modifiers for top-level declarations
            if (Check(TokenType.Public) || Check(TokenType.Private) || Check(TokenType.Friend) ||
                Check(TokenType.Protected) ||
                Check(TokenType.Async) || Check(TokenType.Iterator) || Check(TokenType.Inline) ||
                Check(TokenType.Shared) || Check(TokenType.Extern))
            {
                var declarationStart = Peek();  // the first modifier — where a refusal points
                AccessModifier? access = null;  // none written: each arm applies its kind's default
                bool isAsync = false;
                bool isIterator = false;
                bool isInline = false;
                bool isStatic = false;
                bool isExtern = false;

                // Parse modifiers in any order
                while (Check(TokenType.Public) || Check(TokenType.Private) || Check(TokenType.Friend) ||
                       Check(TokenType.Protected) ||
                       Check(TokenType.Async) || Check(TokenType.Iterator) || Check(TokenType.Inline) ||
                       Check(TokenType.Shared) || Check(TokenType.Extern))
                {
                    if (Match(TokenType.Public)) access = AccessModifier.Public;
                    else if (Match(TokenType.Private)) access = AccessModifier.Private;
                    else if (Match(TokenType.Protected))
                    {
                        if (Match(TokenType.Friend))
                            access = AccessModifier.ProtectedFriend;
                        else
                            access = AccessModifier.Protected;
                    }
                    else if (Match(TokenType.Friend)) access = AccessModifier.Friend;
                    else if (Match(TokenType.Async)) isAsync = true;
                    else if (Match(TokenType.Iterator)) isIterator = true;
                    else if (Match(TokenType.Inline)) isInline = true;
                    else if (Match(TokenType.Shared)) isStatic = true;
                    else if (Match(TokenType.Extern)) isExtern = true;
                }

                // ⛔ THE SECOND PARSER EDIT. `Public Extern Class` never reaches ParseExtern —
                // the modifier loop above consumes `Public`, so dispatch happens HERE instead.
                // Bare `Extern Class` working says nothing about this path.
                if (isExtern)
                {
                    if (!Check(TokenType.Class))
                        throw new ParseException(
                            "'Extern' as a modifier is only valid on a Class. Use " +
                            "'Extern Function'/'Extern Sub' (with per-backend bodies) or " +
                            "'Extern Dim' for the other extern forms.", Peek());

                    // A silently-dropped modifier teaches the wrong model, so say so.
                    if (isAsync || isIterator || isInline || isStatic)
                        throw new ParseException(
                            "'Extern Class' cannot be combined with Async, Iterator, Inline or " +
                            "Shared — an extern type is a declaration of something that already " +
                            "exists in the target runtime, so those modifiers have nothing to " +
                            "apply to.", Peek());

                    var externCls = ParseClass(isExtern: true);
                    externCls.Access = access ?? ImplicitMemberAccess;
                    return externCls;
                }

                if (Check(TokenType.Function))
                {
                    var func = ParseFunction();
                    func.Access = access ?? ImplicitProcedureAccess;
                    func.IsAsync = isAsync;
                    func.IsIterator = isIterator;
                    func.IsInline = isInline;
                    func.IsStatic = isStatic;
                    return func;
                }
                if (Check(TokenType.Sub))
                {
                    var sub = ParseSubroutine();
                    sub.Access = access ?? ImplicitProcedureAccess;
                    sub.IsAsync = isAsync;
                    sub.IsStatic = isStatic;
                    return sub;
                }
                if (Check(TokenType.Dim))
                {
                    var statement = ParseVariableDeclaration();
                    if (statement is VariableDeclarationNode variable)
                    {
                        variable.Access = access ?? ImplicitMemberAccess;
                        variable.IsStatic = isStatic;
                    }
                    return statement;
                }
                if (Check(TokenType.Const))
                {
                    var statement = ParseConstantDeclaration();
                    if (statement is ConstantDeclarationNode constant)
                    {
                        constant.Access = access ?? ImplicitMemberAccess;
                    }
                    return statement;
                }
                if (Check(TokenType.Class))
                {
                    var cls = ParseClass();
                    cls.Access = access ?? ImplicitMemberAccess;
                    return cls;
                }
                // #202: `Public Delegate Sub D(…)` — a Delegate is a TYPE and takes an access
                // modifier. This arm was missing, so only a bare `Delegate` parsed: "Expected
                // Function, Sub, Class, … after modifiers, got 'Delegate'".
                //
                // ⛔ Only the modifiers VB allows HERE, at file (namespace) level: Public and Friend.
                // Every other one was refused before this arm existed and stays refused, with vbc's
                // own diagnostic — Private and Protected are for a type inside another type
                // (BC31089, BC31047), and Shared/Async/Iterator never apply to a Delegate (BC30385).
                // The declaration is read first, so the error leaves no half-parsed delegate behind.
                // (A file-level `Private Class` is still accepted; that is a separate follow-up.)
                if (Check(TokenType.Delegate))
                {
                    var del = ParseDelegate();
                    var invalidModifier = isStatic ? "Shared" : isAsync ? "Async" : isIterator ? "Iterator"
                        : isInline ? "Inline" : null;
                    if (access == AccessModifier.Private)
                        throw new ParseException(
                            "BC31089: Types declared 'Private' must be inside another type.", declarationStart);
                    if (access == AccessModifier.Protected || access == AccessModifier.ProtectedFriend)
                        throw new ParseException(
                            "BC31047: Protected types can only be declared inside of a class.", declarationStart);
                    if (invalidModifier != null)
                        throw new ParseException(
                            (invalidModifier == "Inline" ? "" : "BC30385: ") +
                            $"'{invalidModifier}' is not valid on a Delegate declaration.", declarationStart);
                    del.Access = access ?? AccessModifier.Public;
                    return del;
                }
                if (Check(TokenType.Module))
                {
                    return ParseModule();
                }
                if (Check(TokenType.Interface))
                {
                    return ParseInterface();
                }
                if (Check(TokenType.Enum))
                {
                    var en = ParseEnum();
                    en.Access = access ?? ImplicitMemberAccess;
                    return en;
                }
                if (Check(TokenType.Structure))
                {
                    var st = ParseStructure();
                    st.Access = access ?? ImplicitMemberAccess;
                    return st;
                }
                if (Check(TokenType.MustInherit))
                {
                    Advance(); // consume MustInherit
                    if (Check(TokenType.Class))
                    {
                        var cls = ParseClass();
                        cls.Access = access ?? ImplicitMemberAccess;
                        cls.IsAbstract = true;
                        return cls;
                    }
                    throw new ParseException("Expected 'Class' after 'MustInherit'", Peek());
                }
                throw new ParseException(
                    $"Expected Function, Sub, Class, Delegate, Module, Interface, Enum, Structure, Dim, or Const after modifiers, got '{Peek().Lexeme}'",
                    Peek());
            }
            if (Check(TokenType.Function))
                return ParseFunction();
            if (Check(TokenType.Sub))
                return ParseSubroutine();
            if (Check(TokenType.Dim))
                return ParseVariableDeclaration();
            if (Check(TokenType.Auto))
                return ParseAutoDeclaration();
            if (Check(TokenType.Const))
                return ParseConstantDeclaration();

            throw new ParseException(
                $"Unexpected token at top level: '{Peek().Lexeme}' ({Peek().Type})",
                Peek(),
                "Top-level code must be inside a Module, Class, Function, or Sub. Valid declarations include: Module, Class, Interface, Function, Sub, Dim, Const, or Namespace.");
        }

        // ====================================================================
        // Namespaces and Modules
        // ====================================================================

        private NamespaceNode ParseNamespace()
        {
            var token = Consume(TokenType.Namespace, "Expected 'Namespace'");
            var node = new NamespaceNode(token.Line, token.Column);

            node.Name = Consume(TokenType.Identifier, "Expected namespace name").Lexeme;
            // A DOTTED name � `Namespace System.Windows.Forms` � means the same as the nested spelling.
            while (Check(TokenType.Dot) && PeekNext().Type == TokenType.Identifier)
            {
                Advance();
                node.Name += "." + Advance().Lexeme;
            }
            _context.Push($"Namespace '{node.Name}'");

            try
            {
                ConsumeNewlines();

                while (!Check(TokenType.EndNamespace) && !IsAtEnd())
                {
                    try
                    {
                        var member = ParseTopLevelDeclaration();
                        if (member != null)
                        {
                            node.Members.Add(member);
                        }
                    }
                    catch (ParseException ex)
                    {
                        RecordError(ex.Message, ex.Token, ex.Suggestion);
                        Synchronize();
                    }
                    SkipNewlines();
                }

                Consume(TokenType.EndNamespace, "Expected 'End Namespace'");
            }
            finally
            {
                _context.Pop();
            }

            return node;
        }

        private ModuleNode ParseModule()
        {
            var token = Consume(TokenType.Module, "Expected 'Module'");
            var node = new ModuleNode(token.Line, token.Column);

            node.Name = Consume(TokenType.Identifier, "Expected module name").Lexeme;
            ConsumeNewlines();

            while (!Check(TokenType.EndModule) && !IsAtEnd())
            {
                var member = ParseModuleMember();
                if (member != null)
                {
                    node.Members.Add(member);
                }
                // Same rule as a statement in a block: `Dim G As Integer = 5 E3` must not read
                // E3 as the start of a second declaration.
                ExpectEndOfStatement(TokenType.EndModule);
                SkipStatementSeparators();
            }

            node.EndLine = Consume(TokenType.EndModule, "Expected 'End Module'").Line;
            return node;
        }

        /// <summary>
        /// Parse a whole token stream as the BODY of an implicit Module named
        /// <paramref name="moduleName"/> (the .mod file semantics) WITHOUT
        /// altering source text or line numbers: the ModuleNode wrapper is
        /// synthesized in the AST. Leading Using/Import directives stay at
        /// program level.
        /// </summary>
        public ProgramNode ParseAsImplicitModule(string moduleName)
        {
            var program = new ProgramNode(1, 1);
            var module = new ModuleNode(1, 1) { Name = moduleName };

            while (!IsAtEnd())
            {
                SkipNewlines();
                if (IsAtEnd())
                    break;

                try
                {
                    if (Check(TokenType.Using))
                    {
                        program.Declarations.Add(ParseUsing());
                    }
                    else if (Check(TokenType.Import))
                    {
                        program.Declarations.Add(ParseImport());
                    }
                    else
                    {
                        var member = ParseModuleMember();
                        if (member != null)
                        {
                            module.Members.Add(member);
                        }
                    }
                }
                catch (ParseException ex)
                {
                    RecordError(ex.Message, ex.Token, ex.Suggestion);
                    Synchronize();
                }

                SkipNewlines();
            }

            module.EndLine = LastTokenLine();
            program.Declarations.Add(module);
            return program;
        }

        /// <summary>
        /// Parse a whole token stream as the BODY of an implicit Class named
        /// <paramref name="className"/> (the .cls file semantics) WITHOUT
        /// altering source text or line numbers. Mirrors the compiler's
        /// PreprocessClassFile: a standalone "Public" first line makes the
        /// class public (default is Private); leading Inherits/Implements
        /// clauses apply to the implicit class.
        /// </summary>
        /// <param name="hasOptionPublicDirective">
        /// Whether the raw source's first code line is exactly the canonical
        /// "Option Public" directive, as determined by
        /// <see cref="ModuleResolver.HasOptionPublicDirective"/>. The parser
        /// works on a normalized token stream that hides extra whitespace and
        /// drops comments, so it CANNOT tell "Option Public" apart from the
        /// compiler-rejected "Option  Public" / "Option Public ' note" forms on
        /// its own — the caller decides from the raw text so the editor and
        /// <c>BasicLang.exe build</c> agree.
        /// </param>
        public ProgramNode ParseAsImplicitClass(string className, bool hasOptionPublicDirective)
        {
            var program = new ProgramNode(1, 1);
            var node = new ClassNode(1, 1) { Name = className };

            SkipNewlines();

            // Compiler parity: the "Option Public" directive as the first code
            // line makes the class public (PreprocessClassFile replaces it in
            // place); the bare "Public" first line is the deprecated legacy form.
            // Honor the directive only when the raw source matches the compiler's
            // exact-match rule — the token check alone would also accept the
            // non-canonical forms the build rejects.
            if (hasOptionPublicDirective &&
                Check(TokenType.Identifier) &&
                string.Equals(Peek().Lexeme, "Option", StringComparison.OrdinalIgnoreCase) &&
                PeekNext().Type == TokenType.Public &&
                (_current + 2 >= _tokens.Count ||
                 _tokens[_current + 2].Type == TokenType.Newline ||
                 _tokens[_current + 2].Type == TokenType.EOF))
            {
                Advance(); // Option
                Advance(); // Public
                node.Access = AccessModifier.Public;
                SkipNewlines();
            }
            else if (Check(TokenType.Public) &&
                (PeekNext().Type == TokenType.Newline || PeekNext().Type == TokenType.EOF))
            {
                Advance();
                node.Access = AccessModifier.Public;
                SkipNewlines();
            }

            // Leading Using/Import directives stay at program level
            while (Check(TokenType.Using) || Check(TokenType.Import))
            {
                try
                {
                    if (Check(TokenType.Using))
                        program.Declarations.Add(ParseUsing());
                    else
                        program.Declarations.Add(ParseImport());
                }
                catch (ParseException ex)
                {
                    RecordError(ex.Message, ex.Token, ex.Suggestion);
                    Synchronize();
                }
                SkipNewlines();
            }

            // Inheritance clause
            if (Match(TokenType.Inherits))
            {
                try
                {
                    node.BaseClass = Consume(TokenType.Identifier, "Expected base class name").Lexeme;
                    ConsumeNewlines();
                }
                catch (ParseException ex)
                {
                    RecordError(ex.Message, ex.Token, ex.Suggestion);
                    Synchronize();
                }
            }

            // Interface clauses
            while (Match(TokenType.Implements))
            {
                try
                {
                    do
                    {
                        node.Interfaces.Add(Consume(TokenType.Identifier, "Expected interface name").Lexeme);
                    } while (Match(TokenType.Comma));
                    ConsumeNewlines();
                }
                catch (ParseException ex)
                {
                    RecordError(ex.Message, ex.Token, ex.Suggestion);
                    Synchronize();
                }
            }

            // Class members until end of file
            while (!IsAtEnd())
            {
                SkipNewlines();
                if (IsAtEnd())
                    break;

                try
                {
                    var member = ParseClassMember();
                    if (member != null)
                    {
                        node.Members.Add(member);
                    }
                }
                catch (ParseException ex)
                {
                    RecordError(ex.Message, ex.Token, ex.Suggestion);
                    Synchronize();
                }

                SkipNewlines();
            }

            node.EndLine = LastTokenLine();
            program.Declarations.Add(node);
            return program;
        }

        private int LastTokenLine()
        {
            for (int i = _tokens.Count - 1; i >= 0; i--)
            {
                if (_tokens[i].Line > 0)
                    return _tokens[i].Line;
            }
            return 1;
        }

        private ASTNode ParseModuleMember()
        {
            // Handle attribute syntax <Extension>
            if (Check(TokenType.LessThan))
            {
                Advance(); // consume <
                if (Check(TokenType.Extension))
                {
                    Advance(); // consume Extension
                    Consume(TokenType.GreaterThan, "Expected '>' after attribute");
                    SkipNewlines();
                    return ParseExtensionMethodFromAttribute();
                }
                // Skip other unrecognized attributes
                while (!Check(TokenType.GreaterThan) && !IsAtEnd())
                    Advance();
                if (Check(TokenType.GreaterThan))
                    Advance();
                SkipNewlines();
            }

            // Handle access modifiers (Public, Private, Friend). None written means the
            // member KIND's default — Public for a procedure, Private for the rest (see
            // ImplicitProcedureAccess) — applied at each arm below.
            AccessModifier? access = null;
            if (Check(TokenType.Public) || Check(TokenType.Private) || Check(TokenType.Friend))
            {
                if (Match(TokenType.Public)) access = AccessModifier.Public;
                else if (Match(TokenType.Private)) access = AccessModifier.Private;
                else if (Match(TokenType.Friend)) access = AccessModifier.Friend;
                SkipNewlines(); // Skip any whitespace after access modifier
            }

            // Handle Async/Iterator modifiers
            if (Check(TokenType.Async) || Check(TokenType.Iterator))
            {
                bool isAsync = false;
                bool isIterator = false;
                while (Check(TokenType.Async) || Check(TokenType.Iterator))
                {
                    if (Match(TokenType.Async)) isAsync = true;
                    if (Match(TokenType.Iterator)) isIterator = true;
                }
                if (Check(TokenType.Function))
                {
                    var func = ParseFunction();
                    func.IsAsync = isAsync;
                    func.IsIterator = isIterator;
                    func.Access = access ?? ImplicitProcedureAccess;
                    return func;
                }
                if (Check(TokenType.Sub))
                {
                    var sub = ParseSubroutine();
                    sub.IsAsync = isAsync;
                    sub.Access = access ?? ImplicitProcedureAccess;
                    return sub;
                }
            }
            if (Check(TokenType.Function))
            {
                var func = ParseFunction();
                func.Access = access ?? ImplicitProcedureAccess;
                return func;
            }
            if (Check(TokenType.Sub))
            {
                var sub = ParseSubroutine();
                sub.Access = access ?? ImplicitProcedureAccess;
                return sub;
            }
            if (Check(TokenType.Dim))
            {
                var statement = ParseVariableDeclaration();
                if (statement is VariableDeclarationNode varDecl)
                {
                    varDecl.Access = access ?? ImplicitMemberAccess;
                }
                return statement;
            }
            if (Check(TokenType.Const))
            {
                var statement = ParseConstantDeclaration();
                if (statement is ConstantDeclarationNode constDecl)
                {
                    constDecl.Access = access ?? ImplicitMemberAccess;
                }
                return statement;
            }
            if (Check(TokenType.Extension))
                return ParseExtensionMethod();
            if (Check(TokenType.Class))
            {
                var cls = ParseClass();
                cls.Access = access ?? ImplicitMemberAccess;
                return cls;
            }
            if (Check(TokenType.Module))
                return ParseModule();
            if (Check(TokenType.Interface))
                return ParseInterface();
            if (Check(TokenType.Enum))
            {
                var en = ParseEnum();
                en.Access = access ?? ImplicitMemberAccess;
                return en;
            }
            if (Check(TokenType.Structure))
            {
                var st = ParseStructure();
                st.Access = access ?? ImplicitMemberAccess;
                return st;
            }
            // Module-level field without 'Dim' (VB.NET style):
            // "Public Score As Integer = 0"
            if (Check(TokenType.Identifier))
            {
                var statement = ParseVariableDeclaration(requireDim: false);
                if (statement is VariableDeclarationNode fieldDecl)
                {
                    fieldDecl.Access = access ?? ImplicitMemberAccess;
                }
                return statement;
            }

            throw new ParseException(
                $"Unexpected token in module: '{Peek().Lexeme}' ({Peek().Type})",
                Peek(),
                "Inside a Module, valid declarations include: Function, Sub, Dim, Const, Type, Structure, Class, or nested Module.");
        }

        private UsingDirectiveNode ParseUsing()
        {
            var token = Consume(TokenType.Using, "Expected 'Using'");
            var node = new UsingDirectiveNode(token.Line, token.Column);

            // Parse the first identifier
            var firstIdent = Consume(TokenType.Identifier, "Expected namespace name").Lexeme;

            // Check for alias syntax: Using Alias = Namespace.Name
            if (Match(TokenType.Equals))
            {
                node.Alias = firstIdent;
                firstIdent = Consume(TokenType.Identifier, "Expected namespace name after '='").Lexeme;
            }

            // Build the full namespace name (handle dotted names like System.IO.File)
            var namespaceBuilder = new System.Text.StringBuilder(firstIdent);
            while (Match(TokenType.Dot))
            {
                namespaceBuilder.Append('.');
                namespaceBuilder.Append(Consume(TokenType.Identifier, "Expected identifier after '.'").Lexeme);
            }

            node.Namespace = namespaceBuilder.ToString();

            // Detect if this is a .NET namespace
            // Common .NET namespace prefixes
            var netNamespacePrefixes = new[] { "System", "Microsoft", "Windows", "Mono" };
            node.IsNetNamespace = node.Namespace.Contains('.') ||
                                  Array.Exists(netNamespacePrefixes, prefix =>
                                      node.Namespace.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                                      node.Namespace.StartsWith(prefix + ".", StringComparison.OrdinalIgnoreCase));

            ConsumeNewlines();

            return node;
        }

        private ImportDirectiveNode ParseImport()
        {
            var token = Consume(TokenType.Import, "Expected 'Import'");
            var node = new ImportDirectiveNode(token.Line, token.Column);

            // Check for direct string path: Import "path/to/lib.dll"
            if (Check(TokenType.StringLiteral))
            {
                var pathToken = Consume(TokenType.StringLiteral, "Expected library path");
                node.LibraryPath = pathToken.Lexeme;
                // Module name is derived from the library filename
                node.Module = System.IO.Path.GetFileNameWithoutExtension(pathToken.Lexeme);
            }
            else
            {
                // Import ModuleName or Import ModuleName From "path"
                node.Module = Consume(TokenType.Identifier, "Expected module name").Lexeme;

                // Check for "From" clause: Import ModuleName From "path/to/lib.dll"
                if (Check(TokenType.Identifier) && Peek().Lexeme.Equals("From", System.StringComparison.OrdinalIgnoreCase))
                {
                    Advance(); // consume "From"
                    var pathToken = Consume(TokenType.StringLiteral, "Expected library path after 'From'");
                    node.LibraryPath = pathToken.Lexeme;
                }
            }

            ConsumeNewlines();
            return node;
        }

        // ====================================================================
        // Classes and Interfaces
        // ====================================================================

        /// <summary>
        /// True while the members of an <c>Extern Class</c> are being parsed, which makes
        /// <see cref="ParseClassMember"/> read SIGNATURES instead of bodies.
        ///
        /// <para>A field rather than a parameter threaded through every member helper, because
        /// <see cref="ParseClassMember"/> is reached through several arms and only two of them
        /// need to know. Saved and restored around <see cref="ParseClass"/> so a nested class
        /// (or a parse that unwinds through Synchronize) cannot leave it set.</para>
        /// </summary>
        private bool _parsingExternClass;

        private ClassNode ParseClass(bool isExtern = false)
        {
            var token = Consume(TokenType.Class, "Expected 'Class'");
            var node = new ClassNode(token.Line, token.Column);

            node.Name = Consume(TokenType.Identifier, "Expected class name").Lexeme;
            node.IsExtern = isExtern;
            _context.Push($"Class '{node.Name}'");

            var wasParsingExtern = _parsingExternClass;
            _parsingExternClass = isExtern;

            try
            {
                // Generic parameters with optional constraints
                // e.g., Class Foo(Of T As Class, U As IComparable)
                if (Match(TokenType.LeftParen) && Check(TokenType.Of))
                {
                    Consume(TokenType.Of, "Expected 'Of'");
                    do
                    {
                        var typeParam = ParseGenericTypeParameter();
                        node.GenericParameters.Add(typeParam.Name);
                        node.GenericTypeParams.Add(typeParam);
                    } while (Match(TokenType.Comma));

                    Consume(TokenType.RightParen, "Expected ')' after generic parameters");
                }

                // Allow Inherits/Implements on same line or next line(s)
                ConsumeNewlines();

                // Inheritance (can appear on its own line)
                if (Match(TokenType.Inherits))
                {
                    node.BaseClass = Consume(TokenType.Identifier, "Expected base class name").Lexeme;
                    ConsumeNewlines();
                }

                // Interfaces (can appear on its own line, supports multiple)
                while (Match(TokenType.Implements))
                {
                    do
                    {
                        node.Interfaces.Add(Consume(TokenType.Identifier, "Expected interface name").Lexeme);
                    } while (Match(TokenType.Comma));
                    ConsumeNewlines();
                }

                // Class members
                while (!Check(TokenType.EndClass) && !IsAtEnd())
                {
                    try
                    {
                        var member = ParseClassMember();
                        if (member != null)
                        {
                            node.Members.Add(member);
                        }
                    }
                    catch (ParseException ex)
                    {
                        RecordError(ex.Message, ex.Token, ex.Suggestion);
                        Synchronize();
                    }
                    SkipNewlines();
                }

                node.EndLine = Consume(TokenType.EndClass, "Expected 'End Class'").Line;
            }
            finally
            {
                _parsingExternClass = wasParsingExtern;
                _context.Pop();
            }

            return node;
        }

        private ASTNode ParseClassMember()
        {
            AccessModifier access = AccessModifier.Public;
            bool isStatic = false;
            bool isVirtual = false;
            bool isOverride = false;
            bool isAbstract = false;
            bool isSealed = false;
            bool isReadOnly = false;
            bool isWriteOnly = false;
            bool isAsync = false;
            bool isIterator = false;

            // Parse modifiers in any order
            while (true)
            {
                if (Check(TokenType.Public))
                {
                    Advance();
                    access = AccessModifier.Public;
                }
                else if (Check(TokenType.Private))
                {
                    Advance();
                    access = AccessModifier.Private;
                }
                else if (Check(TokenType.Protected))
                {
                    Advance();
                    access = AccessModifier.Protected;
                }
                else if (Check(TokenType.Shared))
                {
                    Advance();
                    isStatic = true;
                }
                else if (Check(TokenType.Overridable))
                {
                    Advance();
                    isVirtual = true;
                }
                else if (Check(TokenType.Overrides))
                {
                    Advance();
                    isOverride = true;
                }
                else if (Check(TokenType.MustOverride))
                {
                    Advance();
                    isAbstract = true;
                }
                else if (Check(TokenType.NotOverridable))
                {
                    Advance();
                    isSealed = true;
                }
                else if (Check(TokenType.ReadOnly))
                {
                    Advance();
                    isReadOnly = true;
                }
                else if (Check(TokenType.WriteOnly))
                {
                    Advance();
                    isWriteOnly = true;
                }
                else if (Check(TokenType.Async))
                {
                    Advance();
                    isAsync = true;
                }
                else if (Check(TokenType.Iterator))
                {
                    Advance();
                    isIterator = true;
                }
                else if (Check(TokenType.Widening))
                {
                    Advance();
                    isReadOnly = true;  // Reuse for Widening
                }
                else if (Check(TokenType.Narrowing))
                {
                    Advance();
                    isWriteOnly = true;  // Reuse for Narrowing
                }
                else
                {
                    break;
                }
            }

            // Property declaration
            if (Check(TokenType.Property))
            {
                var prop = ParseProperty();
                prop.Access = access;
                prop.IsStatic = isStatic;
                prop.IsReadOnly = isReadOnly;
                prop.IsWriteOnly = isWriteOnly;
                // ⛔ isVirtual/isOverride are parsed for EVERY member by the loop above; this arm
                // used to read them and throw them away, while the Function and Sub arms below
                // copy them. That one omission is the whole property-override defect.
                prop.IsVirtual = isVirtual;
                prop.IsOverride = isOverride;
                return prop;
            }

            // Event declaration
            if (Check(TokenType.Event))
            {
                var evt = ParseEventDeclaration();
                evt.Access = access;
                return evt;
            }

            // Operator overload declaration
            if (Check(TokenType.Operator))
            {
                var op = ParseOperatorDeclaration();
                op.Access = access;
                op.IsWidening = isReadOnly;   // Widening modifier reuses ReadOnly position
                op.IsNarrowing = isWriteOnly; // Narrowing modifier reuses WriteOnly position
                return op;
            }

            // Function declaration
            if (Check(TokenType.Function))
            {
                // ⛔ An EXTERN member is a signature, not an implementation — the type already
                // exists in the runtime and nothing is emitted for it. Reuses the INTERFACE
                // parsers, which read exactly this shape already; a second body-less parser
                // would drift from them and would not inherit their progress-invariant fix.
                var func = _parsingExternClass ? ParseInterfaceFunction() : ParseFunction();
                func.Access = access;
                func.IsStatic = isStatic;
                func.IsVirtual = isVirtual;
                func.IsOverride = isOverride;
                func.IsAbstract = isAbstract;
                func.IsSealed = isSealed;
                func.IsAsync = isAsync;
                func.IsIterator = isIterator;
                return func;
            }

            // Sub declaration - could be constructor (Sub New)
            if (Check(TokenType.Sub))
            {
                // Peek ahead to see if this is Sub New (constructor)
                if (PeekNext().Type == TokenType.New)
                {
                    var ctor = ParseConstructor();
                    ctor.Access = access;
                    ctor.IsShared = isStatic;
                    return ctor;
                }

                // ⛔ Not a ternary: an interface Sub is a FunctionNode while an ordinary one is a
                // SubroutineNode — different types, and only the extern path wants the former.
                // (Both are body-less-capable; the difference is which node the rest of the
                // pipeline already knows how to treat as a signature.)
                if (_parsingExternClass)
                {
                    var externSub = ParseInterfaceSub();
                    externSub.Access = access;
                    externSub.IsStatic = isStatic;
                    return externSub;
                }

                var sub = ParseSubroutine();
                sub.Access = access;
                sub.IsStatic = isStatic;
                sub.IsVirtual = isVirtual;
                sub.IsOverride = isOverride;
                sub.IsAbstract = isAbstract;
                sub.IsSealed = isSealed;
                sub.IsAsync = isAsync;
                return sub;
            }

            // Field declaration with Dim
            if (Check(TokenType.Dim))
            {
                var field = ParseVariableDeclaration();
                if (field is VariableDeclarationNode varDecl)
                {
                    varDecl.Access = access;
                    varDecl.IsStatic = isStatic;
                }
                return field;
            }

            // Const declaration. ⛔ This arm did not exist, so `Private Const K As Integer = 9`
            // inside a Class was a PARSE ERROR — "Unexpected token in class: 'Const'" — while the
            // suggestion this method throws below has always listed Const as a valid member. The
            // module-level member parser has had the identical arm all along; this is the same
            // three lines, so the two cannot disagree about the shape they accept.
            //
            // ⚠ Kept as a ConstantDeclarationNode rather than desugared to a Shared field.
            // Constness is REAL here and enforced elsewhere: assigning to a module or local Const
            // is already "Cannot assign to constant 'K'", and a class Const that quietly became a
            // writable static field would be the one scope where that check disappears.
            if (Check(TokenType.Const))
            {
                var constant = ParseConstantDeclaration();
                constant.Access = access;
                return constant;
            }

            // Field declaration without Dim (e.g., "Private _name As String" or "Private items(10) As Integer")
            // If we see an identifier (or a contextual soft keyword like First) followed
            // by As or ( or [ (array), it's a field
            if (CheckIdentifierLike())
            {
                var nextType = PeekNext().Type;
                if (nextType == TokenType.As || nextType == TokenType.LeftBracket || nextType == TokenType.LeftParen)
                {
                    var token = Peek();
                    var name = Advance().Lexeme;

                    // Parse array dimensions if present (support both [] and () syntax).
                    // This site used to have its own cut-down parser that accepted at most ONE
                    // integer literal, so `Public Grid(4, 3) As Integer` could not be written and
                    // `Public Cells(N) As Integer` silently lost its size. It shares the one
                    // declaration-site helper now.
                    List<ExpressionNode> arrayDimensions = null;
                    if (Match(TokenType.LeftParen))
                        arrayDimensions = ParseArrayDimensionList(TokenType.RightParen, ")");
                    else if (Match(TokenType.LeftBracket))
                        arrayDimensions = ParseArrayDimensionList(TokenType.RightBracket, "]");

                    if (arrayDimensions != null)
                        RejectChainedArrayDimensions(name);

                    Consume(TokenType.As, "Expected 'As' in field declaration");

                    var fieldTypeToken = Peek();
                    var field = new VariableDeclarationNode(token.Line, token.Column)
                    {
                        Name = name,
                        Access = access,
                        IsStatic = isStatic
                    };
                    if (arrayDimensions == null && Match(TokenType.New))
                    {
                        ParseAsNew(field);
                        return field;
                    }
                    field.Type = ParseTypeReference();

                    // Add array dimensions to type.
                    // IsArray IS THE LOAD-BEARING HALF. Recording the dimensions without it left
                    // the resolved TypeInfo a SCALAR (ResolveTypeReference only takes its array
                    // branch when IsArray is set), so `Public Cells(9) As Integer` emitted
                    // `int32_t Cells;` and every `b.Cells(0)` was an invalid subscript on an int.
                    // Locals (ParseVariableDeclaration) and parameters (ParseParameter) always set
                    // both; fields were the one path that set only one.
                    if (arrayDimensions != null)
                    {
                        RejectArrayOnNameAndType(name, field.Type, fieldTypeToken);
                        field.Type.IsArray = true;
                        field.Type.ArrayDimensions = arrayDimensions;
                    }

                    // Optional initializer. '=' lexes as Assignment, not Equal —
                    // checking Equal here left "Public X As Single = 400" broken.
                    if (Match(TokenType.Assignment) || Match(TokenType.Equal))
                    {
                        field.Initializer = ParseExpression();
                    }

                    return field;
                }
            }

            // Nested Class declaration
            if (Check(TokenType.Class))
            {
                var nestedClass = ParseClass();
                nestedClass.Access = access;
                return nestedClass;
            }

            // Nested Enum declaration
            if (Check(TokenType.Enum))
            {
                var en = ParseEnum();
                en.Access = access;
                return en;
            }

            // Nested Structure declaration
            if (Check(TokenType.Structure))
            {
                var st = ParseStructure();
                st.Access = access;
                return st;
            }

            // Nested Interface declaration
            if (Check(TokenType.Interface))
            {
                return ParseInterface();
            }

            // ⛔ Inside an Extern Class this arm is reached by the MOST LIKELY mistake — writing
            // a member body — and the generic suggestion below actively misleads there: it
            // lists Sub and Function as valid, which they are, so the reader concludes the
            // parser is confused rather than that bodies are the problem. An extern member is a
            // SIGNATURE; the body is dropped by the reader's own eye, not by the compiler.
            if (_parsingExternClass)
                throw new ParseException(
                    $"Unexpected token in Extern Class: '{Peek().Lexeme}' ({Peek().Type})",
                    Peek(),
                    "An Extern Class declares a type that ALREADY EXISTS in the target runtime, " +
                    "so its members are signatures only: write the declaration line and nothing " +
                    "else — no body, no 'End Sub'/'End Function'. (A body here could never run, " +
                    "because nothing is emitted for an extern type.) For a type you want " +
                    "BasicLang itself to define, drop the 'Extern'.");

            throw new ParseException(
                $"Unexpected token in class: '{Peek().Lexeme}' ({Peek().Type})",
                Peek(),
                "Inside a Class, valid members include: Function, Sub, Property, Event, Field declarations (Dim), Const, or nested Class.");
        }

        private ConstructorNode ParseConstructor()
        {
            var token = Consume(TokenType.Sub, "Expected 'Sub'");
            Consume(TokenType.New, "Expected 'New'");
            var node = new ConstructorNode(token.Line, token.Column);

            // Parameters
            if (Match(TokenType.LeftParen))
            {
                if (!Check(TokenType.RightParen))
                {
                    do
                    {
                        node.Parameters.Add(ParseParameter());
                    } while (Match(TokenType.Comma));
                }
                Consume(TokenType.RightParen, "Expected ')' after parameters");
            }

            ConsumeNewlines();

            // Check for MyBase.New() call as first statement
            if (Check(TokenType.MyBase))
            {
                Advance();  // consume MyBase
                Consume(TokenType.Dot, "Expected '.' after MyBase");

                // ⛔ Never TokenType.New here. The lexer demotes EVERY keyword that follows a
                // '.' to an Identifier so that member names can be keywords (obj.Property), so
                // `MyBase.New` arrives as Identifier("New") and a Consume(TokenType.New) can
                // never succeed — this branch was unreachable for as long as it existed, and
                // no base constructor was ever called. Match the demoted lexeme by name instead.
                if (Check(TokenType.New) ||
                    (Check(TokenType.Identifier) &&
                     string.Equals(Peek().Lexeme, "New", StringComparison.OrdinalIgnoreCase)))
                    Advance();
                else
                    throw new ParseException($"Expected 'New' after MyBase. but found {Peek().Type}",
                        Peek(), GetSuggestionForExpectedToken(TokenType.New));
                Consume(TokenType.LeftParen, "Expected '(' after MyBase.New");

                if (!Check(TokenType.RightParen))
                {
                    do
                    {
                        node.BaseConstructorArgs.Add(ParseExpression());
                    } while (Match(TokenType.Comma));
                }

                Consume(TokenType.RightParen, "Expected ')' after arguments");
                ConsumeNewlines();
            }

            // Parse body
            node.Body = ParseBlock(TokenType.EndSub);
            node.EndLine = Consume(TokenType.EndSub, "Expected 'End Sub'").Line;

            return node;
        }

        private PropertyNode ParseProperty()
        {
            var token = Consume(TokenType.Property, "Expected 'Property'");
            var node = new PropertyNode(token.Line, token.Column);

            node.Name = ConsumeMemberName("Expected property name").Lexeme;

            // Property type
            if (Match(TokenType.As))
            {
                node.PropertyType = ParseTypeReference();
            }

            // #210: `Public Property P As Integer = 7`. Read here, before the accessor block is
            // known, the way a field's initializer is read (`=` lexes as Assignment; Equal is
            // accepted as the field arm accepts it); whether this property may carry one is the
            // analyzer's call (BC36714). ⛔ Before this arm the `=` reached the class member loop
            // as "Unexpected token in class: '='" on every backend.
            if (Match(TokenType.Assignment) || Match(TokenType.Equal))
            {
                node.Initializer = ParseExpression();
            }

            ConsumeNewlines();

            // Auto-property: `Public Property V As Integer` with no accessor block and no
            // `End Property`. Getter/Setter stay null and IRBuilder synthesizes a backing
            // field plus accessors, so every backend's existing property path is unchanged.
            //
            // Returning here rather than falling through matters: the Consume(EndProperty)
            // below used to throw, and Parse()'s recovery Synchronize()s to EOF — so one
            // bodyless property silently discarded the REST OF THE FILE, including unrelated
            // top-level declarations. The CLI did report the parse error, but the language
            // could not express the most common property form.
            if (!Check(TokenType.Get) && !Check(TokenType.Set) && !Check(TokenType.EndProperty))
            {
                node.IsAuto = true;
                return node;
            }

            // Parse Get and Set blocks
            while (!Check(TokenType.EndProperty) && !IsAtEnd())
            {
                if (Check(TokenType.Get))
                {
                    Consume(TokenType.Get, "Expected 'Get'");
                    ConsumeNewlines();
                    node.Getter = ParseBlock(TokenType.EndGet);
                    Consume(TokenType.EndGet, "Expected 'End Get'");
                    ConsumeNewlines();
                }
                else if (Check(TokenType.Set))
                {
                    Consume(TokenType.Set, "Expected 'Set'");

                    // Optional setter parameter: Set(value As Type)
                    if (Match(TokenType.LeftParen))
                    {
                        node.SetterParameter = ParseParameter();
                        Consume(TokenType.RightParen, "Expected ')' after setter parameter");
                    }

                    ConsumeNewlines();
                    node.Setter = ParseBlock(TokenType.EndSet);
                    Consume(TokenType.EndSet, "Expected 'End Set'");
                    ConsumeNewlines();
                }
                else
                {
                    break;
                }
            }

            Consume(TokenType.EndProperty, "Expected 'End Property'");

            return node;
        }

        private EventDeclarationNode ParseEventDeclaration()
        {
            var token = Consume(TokenType.Event, "Expected 'Event'");
            var node = new EventDeclarationNode(token.Line, token.Column);

            node.Name = Consume(TokenType.Identifier, "Expected event name").Lexeme;

            // Inline signature: Event Click(sender As Object, args As String). MEASURED before
            // this arm: "Unexpected token in class: '('" on every backend — the comment below
            // promised the shape and nothing parsed it.
            if (Match(TokenType.LeftParen))
            {
                node.HasParameterList = true;
                if (!Check(TokenType.RightParen))
                {
                    do
                    {
                        node.Parameters.Add(ParseParameter());
                    } while (Match(TokenType.Comma));
                }
                Consume(TokenType.RightParen, "Expected ')' after event parameters");
            }

            // Delegate type: Event Click As EventHandler
            if (Match(TokenType.As))
            {
                node.EventType = ParseTypeReference();
            }

            return node;
        }

        private OperatorDeclarationNode ParseOperatorDeclaration()
        {
            var token = Consume(TokenType.Operator, "Expected 'Operator'");
            var node = new OperatorDeclarationNode(token.Line, token.Column);
            node.IsShared = true;  // Operators are always Shared/static

            // Parse operator symbol: +, -, *, /, \, ^, &, Mod, Like, =, <>, <, >, <=, >=, And, Or, Xor, Not, IsTrue, IsFalse, CType
            if (Check(TokenType.Plus))
            {
                Advance();
                node.OperatorSymbol = "+";
            }
            else if (Check(TokenType.Minus))
            {
                Advance();
                node.OperatorSymbol = "-";
            }
            else if (Check(TokenType.Multiply))
            {
                Advance();
                node.OperatorSymbol = "*";
            }
            else if (Check(TokenType.Divide))
            {
                Advance();
                node.OperatorSymbol = "/";
            }
            else if (Check(TokenType.IntegerDivide))
            {
                Advance();
                node.OperatorSymbol = "\\";
            }
            else if (Check(TokenType.Caret))
            {
                Advance();
                node.OperatorSymbol = "^";
            }
            else if (Check(TokenType.Concatenate))
            {
                Advance();
                node.OperatorSymbol = "&";
            }
            else if (Check(TokenType.Modulo))
            {
                Advance();
                node.OperatorSymbol = "Mod";
            }
            else if (Check(TokenType.Equal) || Check(TokenType.Assignment))
            {
                // `=` lexes as Assignment (ParseEquality normalises it the same way), so
                // `Operator =(…)` never matched Equal and failed "Expected operator symbol".
                Advance();
                node.OperatorSymbol = "=";
            }
            else if (Check(TokenType.NotEqual))
            {
                Advance();
                node.OperatorSymbol = "<>";
            }
            else if (Check(TokenType.LessThan))
            {
                Advance();
                node.OperatorSymbol = "<";
            }
            else if (Check(TokenType.GreaterThan))
            {
                Advance();
                node.OperatorSymbol = ">";
            }
            else if (Check(TokenType.LessThanOrEqual))
            {
                Advance();
                node.OperatorSymbol = "<=";
            }
            else if (Check(TokenType.GreaterThanOrEqual))
            {
                Advance();
                node.OperatorSymbol = ">=";
            }
            else if (Check(TokenType.And))
            {
                Advance();
                node.OperatorSymbol = "And";
            }
            else if (Check(TokenType.Or))
            {
                Advance();
                node.OperatorSymbol = "Or";
            }
            else if (Check(TokenType.BitwiseXor))
            {
                Advance();
                node.OperatorSymbol = "Xor";
            }
            else if (Check(TokenType.Not))
            {
                Advance();
                node.OperatorSymbol = "Not";
            }
            else if (Check(TokenType.Identifier))
            {
                // Handle Xor, Like, CType, IsTrue, IsFalse as identifiers
                var opName = Advance().Lexeme;
                if (opName == "Xor" || opName == "Like" || opName == "CType" || opName == "IsTrue" || opName == "IsFalse")
                {
                    node.OperatorSymbol = opName;
                }
                else
                {
                    throw new ParseException($"Unknown operator: {opName}", token);
                }
            }
            else
            {
                throw new ParseException($"Expected operator symbol after 'Operator'", Peek());
            }

            // Parse parameters
            Consume(TokenType.LeftParen, "Expected '(' after operator");
            if (!Check(TokenType.RightParen))
            {
                do
                {
                    var param = new ParameterNode(Peek().Line, Peek().Column);
                    param.Name = Consume(TokenType.Identifier, "Expected parameter name").Lexeme;
                    Consume(TokenType.As, "Expected 'As' after parameter name");
                    param.Type = ParseTypeReference();
                    node.Parameters.Add(param);
                } while (Match(TokenType.Comma));
            }
            Consume(TokenType.RightParen, "Expected ')' after parameters");

            // Parse return type
            Consume(TokenType.As, "Expected 'As' after operator parameters");
            node.ReturnType = ParseTypeReference();
            ConsumeNewlines();

            // Parse body
            node.Body = ParseBlock(TokenType.EndOperator);
            Consume(TokenType.EndOperator, "Expected 'End Operator'");

            return node;
        }

        private InterfaceNode ParseInterface()
        {
            var token = Consume(TokenType.Interface, "Expected 'Interface'");
            var node = new InterfaceNode(token.Line, token.Column);

            node.Name = Consume(TokenType.Identifier, "Expected interface name").Lexeme;
            ConsumeNewlines();

            while (!Check(TokenType.EndInterface) && !IsAtEnd())
            {
                SkipNewlines();
                if (Check(TokenType.EndInterface) || IsAtEnd()) break;

                // ReadOnly/WriteOnly may precede a property.
                var isReadOnly = Match(TokenType.ReadOnly);
                var isWriteOnly = !isReadOnly && Match(TokenType.WriteOnly);

                if (Check(TokenType.Function))
                {
                    var method = ParseInterfaceFunction();
                    method.IsAbstract = true;
                    node.Methods.Add(method);
                }
                else if (Check(TokenType.Sub))
                {
                    var method = ParseInterfaceSub();
                    method.IsAbstract = true;
                    node.Methods.Add(method);
                }
                else if (Check(TokenType.Property))
                {
                    // An interface property is inherently bodyless, so ParseProperty's
                    // auto-property path handles it: no Get/Set block, no `End Property`.
                    var prop = ParseProperty();
                    prop.IsReadOnly = isReadOnly;
                    prop.IsWriteOnly = isWriteOnly;
                    node.Properties.Add(prop);
                }
                else
                {
                    // ⛔ PROGRESS INVARIANT. This arm is the real fix. The loop previously
                    // fell through to a bare SkipNewlines(), which cannot advance past a
                    // NON-newline token — so any unrecognised member (`Property` among them)
                    // spun the parser forever: measured at 11.86s of CPU with output frozen,
                    // still running when killed. A parse loop must consume something on every
                    // iteration or report and stop; never neither.
                    RecordError(
                        $"'{Peek().Lexeme}' is not valid inside an Interface — only Sub, " +
                        "Function and Property declarations are allowed.",
                        Peek(),
                        "Remove it, or move it into a Class that implements this interface.");
                    Advance();
                }

                SkipNewlines();
            }

            Consume(TokenType.EndInterface, "Expected 'End Interface'");
            return node;
        }

        private FunctionNode ParseInterfaceFunction()
        {
            var token = Consume(TokenType.Function, "Expected 'Function'");
            var node = new FunctionNode(token.Line, token.Column);

            node.Name = ConsumeMemberName("Expected function name").Lexeme;

            Consume(TokenType.LeftParen, "Expected '(' after function name");
            if (!Check(TokenType.RightParen))
            {
                do
                {
                    node.Parameters.Add(ParseParameter());
                } while (Match(TokenType.Comma));
            }
            Consume(TokenType.RightParen, "Expected ')' after parameters");

            if (Match(TokenType.As))
            {
                node.ReturnType = ParseTypeReference();
            }

            // Interface methods have no body
            ConsumeNewlines();
            return node;
        }

        private FunctionNode ParseInterfaceSub()
        {
            var token = Consume(TokenType.Sub, "Expected 'Sub'");
            var node = new FunctionNode(token.Line, token.Column);

            node.Name = ConsumeMemberName("Expected sub name").Lexeme;

            Consume(TokenType.LeftParen, "Expected '(' after sub name");
            if (!Check(TokenType.RightParen))
            {
                do
                {
                    node.Parameters.Add(ParseParameter());
                } while (Match(TokenType.Comma));
            }
            Consume(TokenType.RightParen, "Expected ')' after parameters");

            node.ReturnType = new TypeReference("Void");

            // Interface methods have no body
            ConsumeNewlines();
            return node;
        }

        // ====================================================================
        // Enums
        // ====================================================================

        private EnumNode ParseEnum()
        {
            var token = Consume(TokenType.Enum, "Expected 'Enum'");
            var node = new EnumNode(token.Line, token.Column);

            node.Name = Consume(TokenType.Identifier, "Expected enum name").Lexeme;

            // Optional underlying type: Enum Color As Integer
            if (Match(TokenType.As))
            {
                node.UnderlyingType = ParseTypeReference();
            }

            ConsumeNewlines();

            // Parse enum members
            long nextValue = 0;
            while (!Check(TokenType.EndEnum) && !IsAtEnd())
            {
                SkipNewlines();
                if (Check(TokenType.EndEnum)) break;

                var memberToken = Consume(TokenType.Identifier, "Expected enum member name");
                var member = new EnumMemberNode(memberToken.Line, memberToken.Column)
                {
                    Name = memberToken.Lexeme
                };

                // Optional explicit value: Red = 1
                if (Match(TokenType.Assignment))
                {
                    member.Value = ParseExpression();
                }

                node.Members.Add(member);
                SkipNewlines();
            }

            Consume(TokenType.EndEnum, "Expected 'End Enum'");
            return node;
        }

        // ====================================================================
        // Types and Structures
        // ====================================================================

        private TypeNode ParseType()
        {
            var token = Consume(TokenType.Type, "Expected 'Type'");
            var node = new TypeNode(token.Line, token.Column);

            node.Name = Consume(TokenType.Identifier, "Expected type name").Lexeme;
            ConsumeNewlines();

            while (!Check(TokenType.EndType) && !IsAtEnd())
            {
                SkipNewlines();
                if (Check(TokenType.EndType) || IsAtEnd())
                    break;

                // Type members default to Public in VB
                var access = AccessModifier.Public;
                if (Match(TokenType.Public)) access = AccessModifier.Public;
                else if (Match(TokenType.Private)) access = AccessModifier.Private;
                else if (Match(TokenType.Friend)) access = AccessModifier.Friend;
                Match(TokenType.Dim);

                var member = new VariableDeclarationNode(Peek().Line, Peek().Column);
                member.Access = access;
                member.Name = ConsumeIdentifierLike("Expected member name").Lexeme;
                Consume(TokenType.As, "Expected 'As'");
                member.Type = ParseTypeReference();
                node.Members.Add(member);
                SkipNewlines();
            }

            Consume(TokenType.EndType, "Expected 'End Type'");
            return node;
        }

        private StructureNode ParseStructure()
        {
            var token = Consume(TokenType.Structure, "Expected 'Structure'");
            var node = new StructureNode(token.Line, token.Column);

            node.Name = Consume(TokenType.Identifier, "Expected structure name").Lexeme;
            ConsumeNewlines();
            _context.Push($"Structure '{node.Name}'");

            try
            {
                // #230: a Structure body is read by the CLASS member parser — methods, properties,
                // constructors, Shared members and constants included — never by a second grammar.
                // A field is the same node a class field is (array dimensions and all), so the
                // fields-only Structure every backend already emits reads exactly as it did. What
                // VB forbids in a Structure (a parameterless instance Sub New, an instance field
                // initializer, a lambda using Me) is the analyzer's to report, by VB's number.
                while (!Check(TokenType.EndStructure) && !IsAtEnd())
                {
                    SkipNewlines();
                    if (Check(TokenType.EndStructure) || IsAtEnd())
                        break;

                    try
                    {
                        // ⚠ `Friend` is not a class-member modifier here (a Class member does not
                        // take it either), but a Structure field always did. Read first and
                        // applied after, so `Friend X As Integer` keeps parsing.
                        var isFriend = Match(TokenType.Friend);
                        var member = ParseClassMember();
                        if (isFriend) ApplyFriendAccess(member);

                        if (member is VariableDeclarationNode field)
                            node.Members.Add(field);
                        else if (member != null)
                            node.NonFieldMembers.Add(member);
                    }
                    catch (ParseException ex)
                    {
                        RecordError(ex.Message, ex.Token, ex.Suggestion);
                        Synchronize();
                    }
                    SkipNewlines();
                }

                Consume(TokenType.EndStructure, "Expected 'End Structure'");
            }
            finally
            {
                _context.Pop();
            }
            return node;
        }

        /// <summary>#230: a leading <c>Friend</c> on a Structure member, applied to the node
        /// <see cref="ParseClassMember"/> returned (which defaults it to Public).</summary>
        private static void ApplyFriendAccess(ASTNode member)
        {
            switch (member)
            {
                case VariableDeclarationNode field: field.Access = AccessModifier.Friend; break;
                case FunctionNode function: function.Access = AccessModifier.Friend; break;
                case SubroutineNode sub: sub.Access = AccessModifier.Friend; break;
                case PropertyNode property: property.Access = AccessModifier.Friend; break;
                case ConstructorNode constructor: constructor.Access = AccessModifier.Friend; break;
                case ConstantDeclarationNode constant: constant.Access = AccessModifier.Friend; break;
            }
        }

        private UnionNode ParseUnion()
        {
            var token = Consume(TokenType.Union, "Expected 'Union'");
            var node = new UnionNode(token.Line, token.Column);

            node.Name = Consume(TokenType.Identifier, "Expected union name").Lexeme;
            ConsumeNewlines();

            while (!Check(TokenType.EndUnion) && !IsAtEnd())
            {
                SkipNewlines();
                if (Check(TokenType.EndUnion) || IsAtEnd())
                    break;

                // Union members default to Public in VB
                var access = AccessModifier.Public;
                if (Match(TokenType.Public)) access = AccessModifier.Public;
                else if (Match(TokenType.Private)) access = AccessModifier.Private;
                else if (Match(TokenType.Friend)) access = AccessModifier.Friend;
                Match(TokenType.Dim);

                var member = new VariableDeclarationNode(Peek().Line, Peek().Column);
                member.Access = access;
                member.Name = ConsumeIdentifierLike("Expected member name").Lexeme;
                Consume(TokenType.As, "Expected 'As'");
                member.Type = ParseTypeReference();
                node.Members.Add(member);
                SkipNewlines();
            }

            Consume(TokenType.EndUnion, "Expected 'End Union'");
            return node;
        }

        private TypeDefineNode ParseTypeDefine()
        {
            var token = Consume(TokenType.TypeDefine, "Expected 'TypeDefine'");
            var node = new TypeDefineNode(token.Line, token.Column);

            node.AliasName = Consume(TokenType.Identifier, "Expected alias name").Lexeme;
            Consume(TokenType.As, "Expected 'As'");
            node.BaseType = ParseTypeReference();

            return node;
        }

        // ====================================================================
        // Templates and Delegates
        // ====================================================================

        private TemplateDeclarationNode ParseTemplate()
        {
            var token = Consume(TokenType.Template, "Expected 'Template'");
            var node = new TemplateDeclarationNode(token.Line, token.Column);

            // Template Function or Template Class
            if (Check(TokenType.Function) || Check(TokenType.Class))
            {
                if (Check(TokenType.Function))
                {
                    Advance();
                    var func = new FunctionNode(token.Line, token.Column);
                    func.Name = ConsumeIdentifierLike("Expected function name").Lexeme;

                    // Generic parameters
                    if (Match(TokenType.LeftParen) && Check(TokenType.Of))
                    {
                        Consume(TokenType.Of, "Expected 'Of'");
                        do
                        {
                            node.TypeParameters.Add(Consume(TokenType.Identifier, "Expected type parameter").Lexeme);
                        } while (Match(TokenType.Comma));

                        Consume(TokenType.RightParen, "Expected ')' after generic parameters");
                    }

                    // Regular parameters
                    if (Match(TokenType.LeftParen))
                    {
                        if (!Check(TokenType.RightParen))
                        {
                            do
                            {
                                func.Parameters.Add(ParseParameter());
                            } while (Match(TokenType.Comma));
                        }
                        Consume(TokenType.RightParen, "Expected ')' after parameters");
                    }

                    // Return type
                    if (Match(TokenType.As))
                    {
                        func.ReturnType = ParseTypeReference();
                    }

                    ConsumeNewlines();
                    func.Body = ParseBlock(TokenType.EndFunction);
                    func.EndLine = Consume(TokenType.EndFunction, "Expected 'End Function'").Line;

                    node.Declaration = func;
                }
                else // Template Class
                {
                    node.Declaration = ParseClass();
                }
            }

            return node;
        }

        private DelegateDeclarationNode ParseDelegate()
        {
            var token = Consume(TokenType.Delegate, "Expected 'Delegate'");
            var node = new DelegateDeclarationNode(token.Line, token.Column);

            if (Match(TokenType.Function))
            {
                node.Name = Consume(TokenType.Identifier, "Expected delegate name").Lexeme;

                if (Match(TokenType.LeftParen))
                {
                    if (!Check(TokenType.RightParen))
                    {
                        do
                        {
                            node.Parameters.Add(ParseParameter());
                        } while (Match(TokenType.Comma));
                    }
                    Consume(TokenType.RightParen, "Expected ')' after parameters");
                }

                if (Match(TokenType.As))
                {
                    node.ReturnType = ParseTypeReference();
                }
            }
            else if (Match(TokenType.Sub))
            {
                node.Name = Consume(TokenType.Identifier, "Expected delegate name").Lexeme;

                if (Match(TokenType.LeftParen))
                {
                    if (!Check(TokenType.RightParen))
                    {
                        do
                        {
                            node.Parameters.Add(ParseParameter());
                        } while (Match(TokenType.Comma));
                    }
                    Consume(TokenType.RightParen, "Expected ')' after parameters");
                }
            }

            return node;
        }

        /// <summary>
        /// Parse an extern declaration with platform-specific implementations
        /// </summary>
        /// <remarks>
        /// Syntax:
        /// Extern Function Name(params) As ReturnType
        ///     CSharp: "implementation"
        ///     Cpp: "implementation"
        ///     LLVM: "implementation"
        ///     MSIL: "implementation"
        /// End Extern
        ///
        /// Or for Sub:
        /// Extern Sub Name(params)
        ///     CSharp: "implementation"
        /// End Extern
        /// </remarks>
        private ASTNode ParseExtern()
        {
            var token = Consume(TokenType.Extern, "Expected 'Extern'");

            // Check if this is an extern variable (Extern Dim)
            if (Match(TokenType.Dim))
            {
                var varNode = new VariableDeclarationNode(token.Line, token.Column);
                varNode.IsExtern = true;
                varNode.Name = ConsumeIdentifierLike("Expected variable name").Lexeme;

                if (Match(TokenType.As))
                {
                    varNode.Type = ParseTypeReference();
                }
                else
                {
                    // Default to Object if no type specified
                    varNode.Type = new TypeReference("Object");
                }

                ConsumeNewlines();
                return varNode;
            }

            // Extern Class Name ... End Class — a declaration-only type.
            //
            // Delegates to ParseClass so there is ONE class parser and only the flag differs.
            // ParseClass accepts body-less members when _parsingExternClass is set, reusing the
            // INTERFACE member parsers rather than growing a second body-less parser that would
            // drift from them (and would not inherit their progress-invariant fix).
            if (Check(TokenType.Class))
            {
                var externClass = ParseClass(isExtern: true);
                externClass.IsExtern = true;
                return externClass;
            }

            var node = new ExternDeclarationNode(token.Line, token.Column);

            if (Match(TokenType.Function))
            {
                node.IsFunction = true;
                node.Name = Consume(TokenType.Identifier, "Expected extern function name").Lexeme;

                // Parse parameters
                if (Match(TokenType.LeftParen))
                {
                    if (!Check(TokenType.RightParen))
                    {
                        do
                        {
                            node.Parameters.Add(ParseParameter());
                        } while (Match(TokenType.Comma));
                    }
                    Consume(TokenType.RightParen, "Expected ')' after parameters");
                }

                // Parse return type
                if (Match(TokenType.As))
                {
                    node.ReturnType = ParseTypeReference();
                }
            }
            else if (Match(TokenType.Sub))
            {
                node.IsFunction = false;
                node.Name = Consume(TokenType.Identifier, "Expected extern sub name").Lexeme;

                // Parse parameters
                if (Match(TokenType.LeftParen))
                {
                    if (!Check(TokenType.RightParen))
                    {
                        do
                        {
                            node.Parameters.Add(ParseParameter());
                        } while (Match(TokenType.Comma));
                    }
                    Consume(TokenType.RightParen, "Expected ')' after parameters");
                }
            }
            else
            {
                throw new ParseException("Expected 'Function', 'Sub', or 'Dim' after 'Extern'", Peek());
            }

            SkipNewlines();

            // Parse platform implementations
            // Format: PlatformName: "implementation string"
            while (!Check(TokenType.EndExtern) && !IsAtEnd())
            {
                SkipNewlines();

                if (Check(TokenType.EndExtern))
                    break;

                // Parse platform name (identifier followed by colon)
                var platformToken = Consume(TokenType.Identifier, "Expected platform name (CSharp, Cpp, LLVM, MSIL)");
                var platformName = platformToken.Lexeme;

                Consume(TokenType.Colon, $"Expected ':' after platform name '{platformName}'");

                // Parse implementation string
                var implToken = Consume(TokenType.StringLiteral, $"Expected string literal for {platformName} implementation");
                var implementation = implToken.Lexeme;

                // Remove quotes from the string literal
                if (implementation.StartsWith("\"") && implementation.EndsWith("\""))
                {
                    implementation = implementation.Substring(1, implementation.Length - 2);
                }

                node.PlatformImplementations[platformName] = implementation;

                SkipNewlines();
            }

            Consume(TokenType.EndExtern, "Expected 'End Extern'");

            return node;
        }

        /// <summary>
        /// Parse a Declare statement for C library interop
        /// </summary>
        /// <remarks>
        /// Syntax:
        /// Declare [CDecl|StdCall] Function Name Lib "library.dll" [Alias "realname"] (params) As ReturnType
        /// Declare [CDecl|StdCall] Sub Name Lib "library.dll" [Alias "realname"] (params)
        /// </remarks>
        private DeclareNode ParseDeclare()
        {
            var token = Consume(TokenType.Declare, "Expected 'Declare'");
            var node = new DeclareNode(token.Line, token.Column);

            // Check for optional calling convention
            if (Match(TokenType.CDecl))
            {
                node.Convention = CallingConvention.CDecl;
            }
            else if (Match(TokenType.StdCall))
            {
                node.Convention = CallingConvention.StdCall;
            }
            else
            {
                node.Convention = CallingConvention.Default;
            }

            // Parse Function or Sub
            if (Match(TokenType.Function))
            {
                node.IsFunction = true;
            }
            else if (Match(TokenType.Sub))
            {
                node.IsFunction = false;
            }
            else
            {
                throw new ParseException("Expected 'Function' or 'Sub' after 'Declare'", Peek());
            }

            // Parse function/sub name
            node.Name = Consume(TokenType.Identifier, "Expected function/sub name").Lexeme;

            // Parse Lib clause
            Consume(TokenType.Lib, "Expected 'Lib' keyword");
            var libToken = Consume(TokenType.StringLiteral, "Expected library name string");
            node.LibraryName = libToken.Lexeme;
            if (node.LibraryName.StartsWith("\"") && node.LibraryName.EndsWith("\""))
            {
                node.LibraryName = node.LibraryName.Substring(1, node.LibraryName.Length - 2);
            }

            // Parse optional Alias clause
            if (Match(TokenType.Alias))
            {
                var aliasToken = Consume(TokenType.StringLiteral, "Expected alias name string");
                node.AliasName = aliasToken.Lexeme;
                if (node.AliasName.StartsWith("\"") && node.AliasName.EndsWith("\""))
                {
                    node.AliasName = node.AliasName.Substring(1, node.AliasName.Length - 2);
                }
            }

            // Parse parameters
            if (Match(TokenType.LeftParen))
            {
                if (!Check(TokenType.RightParen))
                {
                    do
                    {
                        node.Parameters.Add(ParseParameter());
                    } while (Match(TokenType.Comma));
                }
                Consume(TokenType.RightParen, "Expected ')' after parameters");
            }

            // Parse return type for functions
            if (node.IsFunction)
            {
                if (Match(TokenType.As))
                {
                    node.ReturnType = ParseTypeReference();
                }
                else
                {
                    // Default return type if not specified
                    node.ReturnType = new TypeReference("Object");
                }
            }

            return node;
        }

        private ExtensionMethodNode ParseExtensionMethod()
        {
            var token = Consume(TokenType.Extension, "Expected 'Extension'");
            var node = new ExtensionMethodNode(token.Line, token.Column);

            Consume(TokenType.Function, "Expected 'Function' after 'Extension'");

            var func = new FunctionNode(token.Line, token.Column);

            // Check for traditional syntax: Extension Function String.Reverse()
            // vs simpler syntax: Extension Function IsNullOrEmpty(s As String)
            var firstIdent = Consume(TokenType.Identifier, "Expected method name or type").Lexeme;

            if (Check(TokenType.Dot))
            {
                // Traditional syntax: TypeName.MethodName
                Advance(); // consume dot
                node.ExtendedType = firstIdent;
                func.Name = Consume(TokenType.Identifier, "Expected method name").Lexeme;
            }
            else
            {
                // Simpler syntax: MethodName(self As Type, ...)
                // The extended type comes from the first parameter
                func.Name = firstIdent;
            }

            if (Match(TokenType.LeftParen))
            {
                if (!Check(TokenType.RightParen))
                {
                    do
                    {
                        func.Parameters.Add(ParseParameter());
                    } while (Match(TokenType.Comma));
                }
                Consume(TokenType.RightParen, "Expected ')' after parameters");
            }

            // For simpler syntax, the extended type is the first parameter's type
            if (string.IsNullOrEmpty(node.ExtendedType) && func.Parameters.Count > 0)
            {
                node.ExtendedType = func.Parameters[0].Type?.Name ?? "Object";
            }

            if (Match(TokenType.As))
            {
                func.ReturnType = ParseTypeReference();
            }

            ConsumeNewlines();
            func.Body = ParseBlock(TokenType.EndFunction);
            func.EndLine = Consume(TokenType.EndFunction, "Expected 'End Function'").Line;

            node.Method = func;
            return node;
        }

        private ExtensionMethodNode ParseExtensionMethodFromAttribute()
        {
            // Called after <Extension> attribute is consumed
            var token = Consume(TokenType.Function, "Expected 'Function' after <Extension>");
            var node = new ExtensionMethodNode(token.Line, token.Column);

            // Parse extended type (e.g., String.Reverse()) - can be identifier or type keyword
            if (Check(TokenType.Identifier))
            {
                node.ExtendedType = Advance().Lexeme;
            }
            else if (Check(TokenType.String) || Check(TokenType.Integer) || Check(TokenType.Double) ||
                     Check(TokenType.Boolean) || Check(TokenType.Long) || Check(TokenType.Single))
            {
                node.ExtendedType = Advance().Lexeme;
            }
            else
            {
                throw new ParseException($"Expected type name but found {Peek().Type}", Peek());
            }
            Consume(TokenType.Dot, "Expected '.' after type name");

            var func = new FunctionNode(token.Line, token.Column);
            func.Name = Consume(TokenType.Identifier, "Expected method name").Lexeme;

            if (Match(TokenType.LeftParen))
            {
                if (!Check(TokenType.RightParen))
                {
                    do
                    {
                        func.Parameters.Add(ParseParameter());
                    } while (Match(TokenType.Comma));
                }
                Consume(TokenType.RightParen, "Expected ')' after parameters");
            }

            if (Match(TokenType.As))
            {
                func.ReturnType = ParseTypeReference();
            }

            ConsumeNewlines();
            func.Body = ParseBlock(TokenType.EndFunction);
            func.EndLine = Consume(TokenType.EndFunction, "Expected 'End Function'").Line;

            node.Method = func;
            return node;
        }

        // ====================================================================
        // Functions and Subroutines
        // ====================================================================

        private FunctionNode ParseFunction()
        {
            var token = Consume(TokenType.Function, "Expected 'Function'");
            var node = new FunctionNode(token.Line, token.Column);

            node.Name = ConsumeMemberName("Expected function name").Lexeme;
            _context.Push($"Function '{node.Name}'");

            try
            {
                // Generic type parameters: Function Foo(Of T, U)(...)
                // With optional constraints: Function Foo(Of T As Class, U As IComparable)(...)
                if (Check(TokenType.LeftParen) && PeekNext().Type == TokenType.Of)
                {
                    Advance(); // consume '('
                    Consume(TokenType.Of, "Expected 'Of'");
                    do
                    {
                        var typeParam = ParseGenericTypeParameter();
                        node.GenericParameters.Add(typeParam.Name);
                        node.GenericTypeParams.Add(typeParam);
                    } while (Match(TokenType.Comma));
                    Consume(TokenType.RightParen, "Expected ')' after generic parameters");
                }

                // Parameters
                if (Match(TokenType.LeftParen))
                {
                    if (!Check(TokenType.RightParen))
                    {
                        do
                        {
                            node.Parameters.Add(ParseParameter());
                        } while (Match(TokenType.Comma));
                    }
                    Consume(TokenType.RightParen, "Expected ')' after parameters");
                }

                // Return type
                if (Match(TokenType.As))
                {
                    node.ReturnType = ParseTypeReference();
                }

                // Implements clause
                if (Match(TokenType.Implements))
                {
                    node.ImplementsInterface = Consume(TokenType.Identifier, "Expected interface name").Lexeme;
                    Consume(TokenType.Dot, "Expected '.'");
                    node.ImplementsInterface += "." + Consume(TokenType.Identifier, "Expected method name").Lexeme;
                }

                ConsumeNewlines();

                // Body (if not abstract)
                if (!node.IsAbstract)
                {
                    node.Body = ParseBlock(TokenType.EndFunction);
                    node.EndLine = Consume(TokenType.EndFunction, "Expected 'End Function'").Line;
                }
            }
            finally
            {
                _context.Pop();
            }

            return node;
        }

        private SubroutineNode ParseSubroutine()
        {
            var token = Consume(TokenType.Sub, "Expected 'Sub'");
            var node = new SubroutineNode(token.Line, token.Column);

            node.Name = ConsumeMemberName("Expected subroutine name").Lexeme;
            _context.Push($"Sub '{node.Name}'");

            try
            {
                // Generic type parameters: Sub Foo(Of T, U)(...)
                // With optional constraints: Sub Foo(Of T As Class, U As IComparable)(...)
                if (Check(TokenType.LeftParen) && PeekNext().Type == TokenType.Of)
                {
                    Advance(); // consume '('
                    Consume(TokenType.Of, "Expected 'Of'");
                    do
                    {
                        var typeParam = ParseGenericTypeParameter();
                        node.GenericParameters.Add(typeParam.Name);
                        node.GenericTypeParams.Add(typeParam);
                    } while (Match(TokenType.Comma));
                    Consume(TokenType.RightParen, "Expected ')' after generic parameters");
                }

                // Parameters
                if (Match(TokenType.LeftParen))
                {
                    if (!Check(TokenType.RightParen))
                    {
                        do
                        {
                            node.Parameters.Add(ParseParameter());
                        } while (Match(TokenType.Comma));
                    }
                    Consume(TokenType.RightParen, "Expected ')' after parameters");
                }

                // Implements clause
                if (Match(TokenType.Implements))
                {
                    node.ImplementsInterface = Consume(TokenType.Identifier, "Expected interface name").Lexeme;
                    Consume(TokenType.Dot, "Expected '.'");
                    node.ImplementsInterface += "." + Consume(TokenType.Identifier, "Expected method name").Lexeme;
                }

                ConsumeNewlines();
                node.Body = ParseBlock(TokenType.EndSub);
                node.EndLine = Consume(TokenType.EndSub, "Expected 'End Sub'").Line;
            }
            finally
            {
                _context.Pop();
            }

            return node;
        }

        private ParameterNode ParseParameter()
        {
            var token = Peek();
            var node = new ParameterNode(token.Line, token.Column);

            // Check for Optional keyword
            if (Match(TokenType.Optional))
            {
                node.IsOptional = true;
            }

            // Check for ParamArray keyword
            if (Match(TokenType.ParamArray))
            {
                node.IsParamArray = true;
            }

            // Check for ByVal/ByRef keywords
            if (Match(TokenType.ByRef))
            {
                node.IsByRef = true;
            }
            else if (Match(TokenType.ByVal))
            {
                node.IsByRef = false; // Explicitly ByVal (default)
            }

            node.Name = Consume(TokenType.Identifier, "Expected parameter name").Lexeme;

            // Check for array brackets before 'As': `v[] As T`, or VB's `v() As T`, which used to
            // be refused here with "Expected 'As'" although Dim and fields accepted it.
            bool isArray = false;
            List<ExpressionNode> arrayDimensions = new List<ExpressionNode>();

            if (Match(TokenType.LeftBracket))
            {
                isArray = true;
                arrayDimensions = ParseArrayDimensionList(TokenType.RightBracket, "]");
                RejectChainedArrayDimensions(node.Name);
            }
            else if (Match(TokenType.LeftParen))
            {
                isArray = true;
                arrayDimensions = ParseArrayDimensionList(TokenType.RightParen, ")");
                RejectChainedArrayDimensions(node.Name);
            }

            Consume(TokenType.As, "Expected 'As'");
            var typeToken = Peek();
            node.Type = ParseTypeReference();

            // If we had array brackets, mark the type as an array
            if (isArray)
            {
                RejectArrayOnNameAndType(node.Name, node.Type, typeToken);
                node.Type.IsArray = true;
                node.Type.ArrayDimensions = arrayDimensions;
            }

            // ParamArray parameters must be array types
            if (node.IsParamArray && !node.Type.IsArray)
            {
                node.Type.IsArray = true;
                node.Type.ArrayDimensions = new List<ExpressionNode> { null };
            }

            // Default value (required for Optional, not allowed for ParamArray)
            if (Match(TokenType.Assignment))
            {
                node.DefaultValue = ParseExpression();
                // If has default value, treat as optional
                if (!node.IsOptional && !node.IsParamArray)
                {
                    node.IsOptional = true;
                }
            }

            return node;
        }

        // ====================================================================
        // Variable Declarations
        // ====================================================================

        /// <summary>
        /// Parses the dimension list of an array DECLARATION, with the opening bracket already
        /// consumed, and returns one entry per dimension — the size expression as written, or
        /// <c>null</c> for a dimension left empty (<c>Dim a() As Integer</c>). The count is the
        /// array's RANK.
        ///
        /// <para>ONE helper for all three declaration sites — locals/globals (<c>Dim</c>), fields,
        /// and parameters — because they are one grammar and had drifted into three: the field
        /// site accepted at most a single INTEGER LITERAL, the parameter site accepted only the
        /// bracket spelling, and none of them accepted the comma list that
        /// <c>Dim g(4, 3) As Integer</c> needs.</para>
        ///
        /// <para><b>Dimensions are comma-separated, not chained.</b> The previous loop closed the
        /// bracket and then re-opened it, so it accepted <c>Dim a(2)(3)</c> and rejected
        /// <c>Dim a(2, 3)</c> — exactly backwards. The chained spelling is rejected by the caller
        /// (see <see cref="RejectChainedArrayDimensions"/>) rather than left to lower silently:
        /// it used to reach codegen carrying only its FIRST size and no rank, so it emitted a flat
        /// one-dimensional array for a declaration that reads as two-dimensional.</para>
        /// </summary>
        /// <param name="closeToken">The matching closer for the bracket already consumed.</param>
        /// <param name="closeStr">Spelling of that closer, for the diagnostic.</param>
        private List<ExpressionNode> ParseArrayDimensionList(TokenType closeToken, string closeStr)
        {
            var dimensions = new List<ExpressionNode>();

            // An immediately-closing bracket is ONE unspecified dimension ("Dim a() As Integer"),
            // not zero: the declaration is still an array, just unsized.
            if (Check(closeToken))
            {
                dimensions.Add(null);
                Consume(closeToken, $"Expected '{closeStr}'");
                return dimensions;
            }

            // The two spellings mean different things, and this is the one place both pass:
            //  - `Dim a[n]` (BasicLang's preferred form) declares n ELEMENTS, C-style.
            //  - `Dim a(n)` (kept so older BASIC programs run) declares UPPER BOUND n, as VB does:
            //    n + 1 elements, indices 0..n.
            // Everything downstream reads a dimension as an element COUNT, so the paren form is
            // turned into one here. Both spellings used to mean n elements, contradicting
            // language.md's `Dim nums(9) As Integer ' 10 elements`: C# threw
            // IndexOutOfRangeException on `a(9) = x` and C++ wrote past the end.
            var upperBounds = closeToken == TokenType.RightParen;

            do
            {
                // An empty slot inside the list keeps that dimension unspecified while still
                // declaring the rank: "Dim a(,) As Integer" is a 2-D array of unknown size.
                if (Check(TokenType.Comma) || Check(closeToken))
                    dimensions.Add(null);
                else
                {
                    var dimension = ParseExpression();
                    dimensions.Add(upperBounds ? UpperBoundToCount(dimension) : dimension);
                }
            } while (Match(TokenType.Comma));

            Consume(closeToken, $"Expected '{closeStr}'");
            return dimensions;
        }

        /// <summary>
        /// <c>ReDim [Preserve] name(upperBound) [As Type]</c> or <c>ReDim [Preserve] name[count]</c>,
        /// lowered to the assignment <c>name = &lt;resize&gt;</c> so later passes see an ordinary
        /// write. The size follows the Dim rule: parentheses are an upper bound, brackets a
        /// count, and it may be computed at run time (that is what ReDim is for).
        /// </summary>
        private StatementNode ParseReDimStatement()
        {
            var reDim = Advance(); // ReDim

            var preserve = false;
            if (Check(TokenType.Identifier) && Peek().Lexeme.Equals("Preserve", StringComparison.OrdinalIgnoreCase)
                && PeekNext().Type == TokenType.Identifier)
            {
                Advance();
                preserve = true;
            }

            var nameToken = Consume(TokenType.Identifier, "Expected the array to resize after 'ReDim'");
            ExpressionNode Name() => new IdentifierExpressionNode(nameToken.Line, nameToken.Column) { Name = nameToken.Lexeme };

            List<ExpressionNode> sizes;
            if (Match(TokenType.LeftParen))
                sizes = ParseArrayDimensionList(TokenType.RightParen, ")");
            else if (Match(TokenType.LeftBracket))
                sizes = ParseArrayDimensionList(TokenType.RightBracket, "]");
            else
                throw new ParseException($"Expected '(' or '[' with the new size after 'ReDim {nameToken.Lexeme}'", Peek(),
                    "Write ReDim a[count] (or ReDim a(upperBound), as older BASICs do).");

            if (sizes.Count != 1 || sizes[0] == null)
                throw new ParseException(
                    sizes.Count != 1
                        ? "ReDim resizes a one-dimensional array; give exactly one size"
                        : "ReDim needs a size", nameToken, null);

            TypeReference elementType = null;
            if (Match(TokenType.As))
                elementType = ParseTypeReference();

            if (Check(TokenType.Comma))
                throw new ParseException("ReDim resizes one array per statement; put each on its own line", Peek(), null);

            return new AssignmentStatementNode(reDim.Line, reDim.Column)
            {
                Target = Name(),
                Operator = "=",
                Value = new ArrayResizeExpressionNode(reDim.Line, reDim.Column)
                {
                    Array = Name(),
                    Size = sizes[0],
                    Preserve = preserve,
                    ElementType = elementType,
                },
            };
        }

        /// <summary>
        /// An upper bound as an element count: a literal is folded (<c>(9)</c> is 10), so every
        /// consumer that wants a constant size still gets one; anything else becomes
        /// <c>bound + 1</c>.
        /// </summary>
        private static ExpressionNode UpperBoundToCount(ExpressionNode bound)
        {
            if (bound is LiteralExpressionNode { LiteralType: TokenType.IntegerLiteral } literal
                && literal.Value is int n && n < int.MaxValue)
            {
                return new LiteralExpressionNode(literal.Line, literal.Column)
                {
                    Value = n + 1,
                    LiteralType = TokenType.IntegerLiteral,
                    Text = (n + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                };
            }

            var one = new LiteralExpressionNode(bound.Line, bound.Column)
            {
                Value = 1,
                LiteralType = TokenType.IntegerLiteral,
                Text = "1",
            };
            return new BinaryExpressionNode(bound.Line, bound.Column) { Left = bound, Operator = "+", Right = one };
        }

        /// <summary>
        /// Refuses the chained array-dimension spelling <c>Dim a(2)(3)</c> / <c>Dim a[2][3]</c>.
        /// Rank is declared with a comma list; a second bracket pair after the first is not a
        /// second dimension in this language and must not be quietly accepted, because everything
        /// downstream reads a single dimension list.
        /// </summary>
        private void RejectChainedArrayDimensions(string name)
        {
            if (!Check(TokenType.LeftParen) && !Check(TokenType.LeftBracket))
                return;

            var open = Peek();
            var openStr = open.Type == TokenType.LeftParen ? "(" : "[";
            var closeStr = open.Type == TokenType.LeftParen ? ")" : "]";
            throw new ParseException(
                $"Unexpected '{openStr}' after the array dimensions of '{name}'. Declare rank with a "
                + $"comma list — 'Dim {name}(4, 3) As Integer' — not chained brackets "
                + $"('{name}(4){openStr}3{closeStr}').",
                open, "Replace the chained brackets with a single comma-separated dimension list");
        }

        private StatementNode ParseVariableDeclaration(bool requireDim = true)
        {
            Token token;
            if (requireDim)
            {
                token = Consume(TokenType.Dim, "Expected 'Dim'");

                // Check for tuple deconstruction: Dim (x, y) = ...
                if (Check(TokenType.LeftParen))
                {
                    return ParseTupleDeconstruction(token);
                }
            }
            else
            {
                // Field declaration without 'Dim' (e.g. module/class-level
                // "Public Score As Integer = 0"); cursor is at the name.
                token = Peek();
            }

            var node = new VariableDeclarationNode(token.Line, token.Column);

            node.Name = ConsumeIdentifierLike("Expected variable name").Lexeme;

            // Array dimensions - support both [] (C#-style) and () (VB-style) syntax
            if (Match(TokenType.LeftBracket) || Match(TokenType.LeftParen))
            {
                var isVBStyle = Previous().Type == TokenType.LeftParen;
                var closeToken = isVBStyle ? TokenType.RightParen : TokenType.RightBracket;
                var closeStr = isVBStyle ? ")" : "]";

                var dimensions = ParseArrayDimensionList(closeToken, closeStr);
                RejectChainedArrayDimensions(node.Name);

                Consume(TokenType.As, "Expected 'As'");
                var typeToken = Peek();
                var elementType = ParseTypeReference();
                RejectArrayOnNameAndType(node.Name, elementType, typeToken);
                elementType.IsArray = true;
                elementType.ArrayDimensions = dimensions;
                node.Type = elementType;
            }
            else if (Check(TokenType.Assignment))
            {
                // 'Dim x = expr' - no As clause; infer the type from the initializer
                // (same inference path as the Auto keyword; initializer parsed below)
                node.IsAuto = true;
            }
            else
            {
                Consume(TokenType.As, "Expected 'As <Type>' or '= <initializer>' after variable name");

                // Handle "As New Type" pattern - creates initializer with New expression
                if (Match(TokenType.New))
                {
                    ParseAsNew(node);
                }
                else
                {
                    node.Type = ParseTypeReference();
                }
            }

            // Initializer (for regular "Dim x As Type = value" pattern)
            if (Match(TokenType.Assignment))
            {
                node.Initializer = ParseExpression();
            }

            return node;
        }

        /// <summary>
        /// The rest of <c>As New T(args)</c>, after the <c>New</c>, for every declaration that can
        /// have it: a local, a module variable, and a class field with or without <c>Dim</c>.
        /// </summary>
        private void ParseAsNew(VariableDeclarationNode node)
        {
            var newToken = Previous();
            var newExpr = new NewExpressionNode(newToken.Line, newToken.Column);
            newExpr.Type = ParseTypeReference(allowArraySuffix: false);

            // Check for constructor arguments
            if (Match(TokenType.LeftParen))
            {
                if (!Check(TokenType.RightParen))
                {
                    do
                    {
                        newExpr.Arguments.Add(ParseExpression());
                    } while (Match(TokenType.Comma));
                }
                Consume(TokenType.RightParen, "Expected ')' after arguments");
            }

            // Task 24a: VB has no `Dim x As New T() {…}`; the array form is `Dim x() As T = New T() {…}`.
            // The type is interpolated as the TypeReference (ToString), never `.Name` —
            // see the `New` expression branch in ParsePrimary for why.
            if (Check(TokenType.LeftBrace))
            {
                throw new ParseException(
                    $"`Dim {node.Name} As New {newExpr.Type}() {{…}}` is not a form: write " +
                    $"`Dim {node.Name}() As {newExpr.Type} = New {newExpr.Type}() {{…}}`",
                    Peek(), "Move the initializer after `=`.");
            }

            node.Type = newExpr.Type;
            node.Initializer = newExpr;
        }

        private VariableDeclarationNode ParseAutoDeclaration()
        {
            var token = Consume(TokenType.Auto, "Expected 'Auto'");
            var node = new VariableDeclarationNode(token.Line, token.Column);
            node.IsAuto = true;

            node.Name = ConsumeIdentifierLike("Expected variable name").Lexeme;

            // Initializer is required for Auto, but parse it optionally
            // so semantic analyzer can report a better error
            if (Match(TokenType.Assignment))
            {
                node.Initializer = ParseExpression();
            }
            // If no initializer, node.Initializer remains null
            // and semantic analyzer will report error

            return node;
        }

        /// <summary>
        /// Parse tuple deconstruction: Dim (x, y) = GetPair()
        /// Or with types: Dim (x As Integer, y As String) = GetPair()
        /// </summary>
        private TupleDeconstructionNode ParseTupleDeconstruction(Token dimToken)
        {
            var node = new TupleDeconstructionNode(dimToken.Line, dimToken.Column);

            Consume(TokenType.LeftParen, "Expected '(' for tuple deconstruction");

            do
            {
                var varName = ConsumeIdentifierLike("Expected variable name").Lexeme;
                TypeReference varType = null;

                // Optional type: x As Integer
                if (Match(TokenType.As))
                {
                    varType = ParseTypeReference();
                }

                node.Variables.Add((varName, varType));

            } while (Match(TokenType.Comma));

            Consume(TokenType.RightParen, "Expected ')' after tuple variables");
            Consume(TokenType.Assignment, "Expected '=' after tuple deconstruction pattern");
            node.Initializer = ParseExpression();

            return node;
        }

        private ConstantDeclarationNode ParseConstantDeclaration()
        {
            var token = Consume(TokenType.Const, "Expected 'Const'");
            var node = new ConstantDeclarationNode(token.Line, token.Column);

            node.Name = Consume(TokenType.Identifier, "Expected constant name").Lexeme;
            // #123: the As clause is optional, as in VB. `Const X = 800` leaves Type null and the
            // analyzer gives the constant the type of its constant expression (Integer here).
            if (Match(TokenType.As))
                node.Type = ParseTypeReference();

            // Value is required for Const, but parse it optionally
            // so semantic analyzer can report a better error
            if (Match(TokenType.Assignment))
            {
                node.Value = ParseExpression();
            }
            // If no value, node.Value remains null
            // and semantic analyzer will report error

            return node;
        }

        // ====================================================================
        // Type References
        // ====================================================================

        /// <summary>
        /// Parse a generic type parameter with optional constraints
        /// e.g., T, T As Class, T As IComparable, T As {Class, IComparable, New}
        /// </summary>
        private GenericTypeParameter ParseGenericTypeParameter()
        {
            var name = Consume(TokenType.Identifier, "Expected type parameter name").Lexeme;
            var param = new GenericTypeParameter(name);

            // Check for constraints: As Class, As Structure, As New, As TypeName
            if (Match(TokenType.As))
            {
                // Check for multiple constraints in braces: As {Class, IComparable, New}
                if (Match(TokenType.LeftBrace))
                {
                    do
                    {
                        param.Constraints.Add(ParseSingleConstraint());
                    } while (Match(TokenType.Comma));
                    Consume(TokenType.RightBrace, "Expected '}' after constraint list");
                }
                else
                {
                    // Single constraint
                    param.Constraints.Add(ParseSingleConstraint());
                }
            }

            return param;
        }

        /// <summary>
        /// Parse a single constraint: Class, Structure, New, or a type name
        /// </summary>
        private GenericConstraint ParseSingleConstraint()
        {
            if (Match(TokenType.Class))
                return new GenericConstraint(GenericConstraintKind.Class);

            if (Match(TokenType.Structure))
                return new GenericConstraint(GenericConstraintKind.Structure);

            if (Match(TokenType.New))
                return new GenericConstraint(GenericConstraintKind.New);

            // Must be a type name (interface or base class)
            var typeName = Consume(TokenType.Identifier, "Expected constraint type name").Lexeme;
            return new GenericConstraint(GenericConstraintKind.Type, typeName);
        }

        /// <summary>
        /// Parses a type, including an array suffix written on the TYPE rather than the name:
        /// <c>As Integer()</c>, <c>As Integer[]</c>, <c>As Integer(,)</c>. VB puts the suffix
        /// here wherever there is no name to put it on — a Function's return type, a Property's
        /// type, a generic argument (<c>List(Of Integer())</c>), a cast target — so without it an
        /// array could not be returned at all: every one of those failed to parse.
        ///
        /// <para>The suffix is always EMPTY (only commas for rank): a type names no size, and a
        /// sized one (<c>As Integer(3)</c>) is refused. Before that refusal the <c>(3)</c> was
        /// left behind and swallowed by whatever parsed next, so the declaration silently became
        /// a SCALAR <c>Integer</c>.</para>
        /// </summary>
        /// <param name="allowArraySuffix">
        /// False after <c>New</c>, where <c>T()</c> is an empty CONSTRUCTOR argument list
        /// (<c>New List(Of Integer)()</c>, <c>New T() {…}</c>) and must stay the caller's to read.
        /// </param>
        /// <param name="refuseSizedSuffix">
        /// False for a lambda's return type, where a single-line body may begin with <c>(</c>.
        /// </param>
        private TypeReference ParseTypeReference(bool allowArraySuffix = true, bool refuseSizedSuffix = true)
        {
            var type = ParseTypeReferenceCore();
            if (!allowArraySuffix)
                return type;

            if (!TryParseArrayTypeSuffix(out var dimensions))
            {
                if (refuseSizedSuffix && (Check(TokenType.LeftBracket) || (Check(TokenType.LeftParen) && PeekNext().Type != TokenType.Of)))
                {
                    throw new ParseException(
                        $"An array size cannot appear in a type ('{type}{Peek().Lexeme}…'): a type names no size.",
                        Peek(), $"Put the size on the name — 'Dim a[3] As {type.Name}' — or leave the type unsized: '{type.Name}()'");
                }
                return type;
            }

            if (TryPeekArrayTypeSuffix())
            {
                throw new ParseException(
                    $"Jagged array types ('{type.Name}()()') are not supported. "
                    + $"Declare rank with a comma list — '{type.Name}(,)' — instead.",
                    Peek(), "Use a single comma-separated suffix");
            }

            type.IsArray = true;
            type.ArrayDimensions = dimensions;
            return type;
        }

        /// <summary>True when the next tokens are an empty array suffix: <c>()</c>, <c>(,)</c>, <c>[]</c>, <c>[,]</c>.</summary>
        private bool TryPeekArrayTypeSuffix()
        {
            var next = PeekNext().Type;
            if (Check(TokenType.LeftParen))
                return next == TokenType.RightParen || next == TokenType.Comma;
            if (Check(TokenType.LeftBracket))
                return next == TokenType.RightBracket || next == TokenType.Comma;
            return false;
        }

        private bool TryParseArrayTypeSuffix(out List<ExpressionNode> dimensions)
        {
            dimensions = null;
            if (!TryPeekArrayTypeSuffix())
                return false;

            var close = Advance().Type == TokenType.LeftParen ? TokenType.RightParen : TokenType.RightBracket;
            var closeStr = close == TokenType.RightParen ? ")" : "]";
            dimensions = new List<ExpressionNode> { null };
            while (Match(TokenType.Comma))
                dimensions.Add(null);
            Consume(close, $"Expected '{closeStr}' to close the array type suffix (a type names no size)");
            return true;
        }

        /// <summary>
        /// Refuses an array suffix on BOTH the name and the type (<c>Dim a() As Integer()</c>): in
        /// VB that is a jagged array, which this compiler does not have, and taking either half
        /// alone would silently declare a different type than the one written.
        /// </summary>
        private void RejectArrayOnNameAndType(string name, TypeReference type, Token at)
        {
            if (type.IsArray)
            {
                throw new ParseException(
                    $"'{name}' has an array suffix on both its name and its type, which declares a jagged "
                    + "array; jagged arrays are not supported.",
                    at, $"Write the suffix once: '{name}() As {type.Name}' or '{name} As {type.Name}()'");
            }
        }

        private TypeReference ParseTypeReferenceCore()
        {
            TypeReference type;

            // Tuple type: (Integer, Integer) or (x As Integer, y As String)
            if (Check(TokenType.LeftParen))
            {
                // Look ahead to determine if this is a tuple type or generic arguments
                // Tuple types have the form: (Type, Type, ...) or (name As Type, name As Type, ...)
                int startPos = _current;
                Advance(); // consume '('

                // Check if it looks like a tuple type (not (Of ...))
                if (!Check(TokenType.Of))
                {
                    var tupleType = new TypeReference("Tuple");
                    tupleType.IsTuple = true;

                    do
                    {
                        string elementName = null;

                        // Check for named element: name As Type
                        if (Check(TokenType.Identifier) && PeekNext().Type == TokenType.As)
                        {
                            elementName = Advance().Lexeme;
                            Consume(TokenType.As, "Expected 'As'");
                        }

                        var elementType = ParseTypeReference();
                        tupleType.TupleElementTypes.Add(elementType);
                        tupleType.TupleElementNames.Add(elementName);

                    } while (Match(TokenType.Comma));

                    Consume(TokenType.RightParen, "Expected ')' after tuple type elements");

                    // Nullable tuple: (Integer, String)?
                    if (Match(TokenType.QuestionMark))
                    {
                        tupleType.IsNullable = true;
                    }

                    return tupleType;
                }
                else
                {
                    // Backtrack - this is not a tuple type
                    _current = startPos;
                }
            }

            // Pointer type
            if (Match(TokenType.Pointer))
            {
                Consume(TokenType.To, "Expected 'To' after 'Pointer'");
                type = ParseTypeReference();
                type.IsPointer = true;
                return type;
            }

            // Base type - accept both type keywords and identifiers
            string typeName;
            if (Check(TokenType.Integer) || Check(TokenType.Long) || Check(TokenType.Single) ||
                Check(TokenType.Double) || Check(TokenType.String) || Check(TokenType.Boolean) ||
                Check(TokenType.Char) || Check(TokenType.Byte) || Check(TokenType.Short) ||
                Check(TokenType.UByte) || Check(TokenType.UShort) || Check(TokenType.UInteger) ||
                Check(TokenType.ULong))
            {
                typeName = Advance().Lexeme;
            }
            else if (Check(TokenType.Identifier) || Check(TokenType.ScopeResolution))
            {
                // Parse a potentially dotted (.NET) or ::-qualified (foreign C++) type name.
                //   System.IO.File          -> "System.IO.File"
                //   std::unordered_map      -> "std::unordered_map"
                //   ::GlobalType            -> "::GlobalType"   (leading global scope)
                // The '::' segments are stitched into one type-name string; the Task-2
                // MapType foreign branch (name.Contains("::")) emits them verbatim.
                var typeNameBuilder = new System.Text.StringBuilder();
                // Track whether this is a ::-qualified (foreign C++) name. Only foreign
                // segments accept keyword-spelled names verbatim (e.g. std::string::iterator,
                // ns::First); a plain/dotted .NET name keeps the stricter identifier rule.
                bool isForeign = Check(TokenType.ScopeResolution);
                if (Match(TokenType.ScopeResolution))
                {
                    // Leading '::' — a global-scope-qualified name.
                    typeNameBuilder.Append("::");
                    typeNameBuilder.Append(ConsumeForeignNameSegment("Expected type name after '::'").Lexeme);
                }
                else
                {
                    typeNameBuilder.Append(Advance().Lexeme);
                }
                while (true)
                {
                    if (Match(TokenType.Dot))
                    {
                        typeNameBuilder.Append('.');
                        // A '.' segment in a foreign name (std::string::iterator has none,
                        // but System::foo.bar could) still accepts keyword names verbatim.
                        typeNameBuilder.Append(isForeign
                            ? ConsumeForeignNameSegment("Expected type name after '.'").Lexeme
                            : Consume(TokenType.Identifier, "Expected type name after '.'").Lexeme);
                    }
                    else if (Match(TokenType.ScopeResolution))
                    {
                        isForeign = true;
                        typeNameBuilder.Append("::");
                        // C++ segment after '::' — accept ANY word-like token (identifier OR
                        // keyword). C++ identifiers are unrelated to BasicLang keywords, so
                        // names like 'iterator'/'First'/'Where' must pass through verbatim
                        // instead of throwing (which would Synchronize away the statement).
                        typeNameBuilder.Append(ConsumeForeignNameSegment("Expected type name after '::'").Lexeme);
                    }
                    else
                    {
                        break;
                    }
                }
                typeName = typeNameBuilder.ToString();
            }
            else
            {
                throw new ParseException($"Expected type name but found {Peek().Type}", Peek());
            }

            type = new TypeReference(typeName);

            // Fixed-length string: String * 20
            if (typeName.Equals("String", StringComparison.OrdinalIgnoreCase) && Match(TokenType.Multiply))
            {
                if (Check(TokenType.IntegerLiteral))
                {
                    type.IsFixedLengthString = true;
                    type.FixedStringLength = int.Parse(Advance().Value.ToString());
                }
                else
                {
                    throw new ParseException("Expected integer literal after 'String *'", Peek());
                }
            }

            // Generic arguments - only if we see '(' followed by 'Of'
            // Check both before consuming the paren
            if (Check(TokenType.LeftParen) && PeekNext().Type == TokenType.Of)
            {
                Advance();  // consume '('
                Consume(TokenType.Of, "Expected 'Of'");
                do
                {
                    type.GenericArguments.Add(ParseTypeReference());
                } while (Match(TokenType.Comma));

                Consume(TokenType.RightParen, "Expected ')' after generic arguments");

                // A ::-qualified segment AFTER the generic arguments applies to the
                // instantiated type: std::vector(Of Integer)::iterator ->
                // std::vector<int32_t>::iterator. Stitch it into ForeignSuffix (foreign
                // C++ names only; accepts keyword-spelled segments like 'iterator').
                if (typeName.Contains("::"))
                {
                    var suffix = new System.Text.StringBuilder();
                    while (true)
                    {
                        if (Match(TokenType.ScopeResolution))
                        {
                            suffix.Append("::");
                            suffix.Append(ConsumeForeignNameSegment("Expected type name after '::'").Lexeme);
                        }
                        else if (Match(TokenType.Dot))
                        {
                            suffix.Append("::");
                            suffix.Append(ConsumeForeignNameSegment("Expected type name after '.'").Lexeme);
                        }
                        else
                        {
                            break;
                        }
                    }
                    if (suffix.Length > 0)
                        type.ForeignSuffix = suffix.ToString();
                }
            }

            // Nullable type: Integer?
            if (Match(TokenType.QuestionMark))
            {
                type.IsNullable = true;
            }

            return type;
        }

        // ====================================================================
        // Statements
        // ====================================================================

        private BlockNode ParseBlock(TokenType endToken)
        {
            var block = new BlockNode(Peek().Line, Peek().Column);

            while (!Check(endToken) && !IsAtEnd())
            {
                SkipStatementSeparators();

                if (Check(endToken) || IsAtEnd())
                    break;

                try
                {
                    var statement = ParseStatement();
                    if (statement != null)
                    {
                        block.Statements.Add(statement);
                    }
                    ExpectEndOfStatement(endToken);
                }
                catch (ParseException ex)
                {
                    // Error-tolerant: Record error and skip to next statement
                    // This allows IntelliSense to work with partial/incomplete code
                    RecordError(ex.Message, ex.Token, ex.Suggestion);
                    Synchronize();

                    // If we've synchronized to the end token, break out
                    if (Check(endToken))
                        break;
                }

                SkipStatementSeparators();
            }

            return block;
        }

        private StatementNode ParseStatement()
        {
            SkipNewlines();

            if (Check(TokenType.If))
                return ParseIfStatement();
            if (Check(TokenType.Select))
                return ParseSelectStatement();
            if (Check(TokenType.For))
                return ParseForLoop();
            if (Check(TokenType.While))
                return ParseWhileLoop();
            if (Check(TokenType.Do))
                return ParseDoLoop();
            if (Check(TokenType.Try))
                return ParseTryStatement();
            if (Check(TokenType.With))
                return ParseWithStatement();
            if (Check(TokenType.Throw))
                return ParseThrowStatement();
            if (Check(TokenType.Return))
                return ParseReturnStatement();
            if (Check(TokenType.Exit))
                return ParseExitStatement();
            if (Check(TokenType.Continue))
                return ParseContinueStatement();
            if (Check(TokenType.Dim))
                return ParseVariableDeclaration();
            if (Check(TokenType.Auto))
                return ParseAutoDeclaration();
            if (Check(TokenType.Const))
                return ParseConstantDeclaration();
            // ReDim is CONTEXTUAL (an identifier token), like Preserve after it, so a program
            // that already names something ReDim keeps compiling: it is ReDim only when an
            // identifier follows. ⛔ It used to fall through to the expression-statement path,
            // so `ReDim a(n)` compiled "successfully" to a call to a nonexistent function
            // `ReDim(a[n])`, and `ReDim Preserve a(6)` to `ReDim(Preserve)`, silently dropping
            // the array and its size.
            if (Check(TokenType.Identifier)
                && Peek().Lexeme.Equals("ReDim", StringComparison.OrdinalIgnoreCase)
                && PeekNext().Type == TokenType.Identifier)
                return ParseReDimStatement();
            if (Check(TokenType.Yield))
                return ParseYieldStatement();
            if (Check(TokenType.RaiseEvent))
                return ParseRaiseEventStatement();
            if (Check(TokenType.AddHandler))
                return ParseAddHandlerStatement();
            if (Check(TokenType.RemoveHandler))
                return ParseRemoveHandlerStatement();
            if (Check(TokenType.InlineCode))
                return ParseInlineCode();

            if (Check(TokenType.Identifier) && Peek().Lexeme.Equals("End", StringComparison.OrdinalIgnoreCase)
                && !IsAssignmentOperator(PeekNext().Type)
                && PeekNext().Type is not (TokenType.Dot or TokenType.LeftParen))
            {
                // Both used to compile to nothing at all.
                throw new ParseException(
                    PeekNext().Type is TokenType.Newline or TokenType.Colon or TokenType.EOF
                        ? "The 'End' statement (stop the whole program) is not supported. Use 'Return' to leave the procedure"
                        : $"'End {PeekNext().Lexeme}' does not end any block", Peek());
            }

            // Assignment or expression statement
            return ParseAssignmentOrExpressionStatement();
        }

        private YieldStatementNode ParseYieldStatement()
        {
            var token = Consume(TokenType.Yield, "Expected 'Yield'");
            var node = new YieldStatementNode(token.Line, token.Column);

            // Check for Yield Break (for exiting an iterator)
            // Note: VB.NET doesn't have Yield Break, but we support it as an extension
            if (Check(TokenType.Exit))
            {
                Advance();
                node.IsBreak = true;
            }
            else if (Check(TokenType.Return))
            {
                // Yield Return value
                Advance();
                node.Value = ParseExpression();
            }
            else if (!Check(TokenType.Newline) && !IsAtEnd())
            {
                // Yield value (without Return keyword)
                node.Value = ParseExpression();
            }

            return node;
        }

        private InlineCodeNode ParseInlineCode()
        {
            var token = Consume(TokenType.InlineCode, "Expected inline code block");
            var inlineValue = token.Value as InlineCodeValue;

            var node = new InlineCodeNode(token.Line, token.Column)
            {
                Language = inlineValue?.Language ?? "unknown",
                Code = inlineValue?.Code ?? ""
            };

            return node;
        }

        private RaiseEventStatementNode ParseRaiseEventStatement()
        {
            var token = Consume(TokenType.RaiseEvent, "Expected 'RaiseEvent'");
            var node = new RaiseEventStatementNode(token.Line, token.Column);

            node.EventName = Consume(TokenType.Identifier, "Expected event name").Lexeme;

            // Optional arguments: RaiseEvent Click(sender, args)
            if (Match(TokenType.LeftParen))
            {
                if (!Check(TokenType.RightParen))
                {
                    do
                    {
                        node.Arguments.Add(ParseExpression());
                    } while (Match(TokenType.Comma));
                }
                Consume(TokenType.RightParen, "Expected ')' after event arguments");
            }

            return node;
        }

        private AddHandlerStatementNode ParseAddHandlerStatement()
        {
            var token = Consume(TokenType.AddHandler, "Expected 'AddHandler'");
            var node = new AddHandlerStatementNode(token.Line, token.Column);

            // Parse event expression: obj.Event
            node.EventExpression = ParseExpression();

            Consume(TokenType.Comma, "Expected ',' after event expression");

            // Parse handler expression: AddressOf Handler
            node.HandlerExpression = ParseExpression();

            return node;
        }

        private RemoveHandlerStatementNode ParseRemoveHandlerStatement()
        {
            var token = Consume(TokenType.RemoveHandler, "Expected 'RemoveHandler'");
            var node = new RemoveHandlerStatementNode(token.Line, token.Column);

            // Parse event expression: obj.Event
            node.EventExpression = ParseExpression();

            Consume(TokenType.Comma, "Expected ',' after event expression");

            // Parse handler expression: AddressOf Handler
            node.HandlerExpression = ParseExpression();

            return node;
        }

        private IfStatementNode ParseIfStatement()
        {
            var token = Consume(TokenType.If, "Expected 'If'");
            var node = new IfStatementNode(token.Line, token.Column);

            node.Condition = ParseExpression();

            // Check for single-line vs multi-line if
            if (Check(TokenType.Then))
            {
                Consume(TokenType.Then, "Expected 'Then'");

                // ✓ Check if this is a single-line or multi-line if BEFORE consuming newlines
                if (Check(TokenType.Newline))  // ✓ Now checks FIRST
                {
                    // Multi-line if: If condition Then [newline] ... End If
                    ConsumeNewlines();  // ✓ NOW safe to consume
                    node.ThenBlock = ParseBlock(TokenType.Else, TokenType.ElseIf, TokenType.EndIf);

                    // ✓ Handle Else and ElseIf clauses (fully implemented)
                    while (Check(TokenType.ElseIf))
                    {
                        Advance(); // consume ElseIf
                        var elseIfCondition = ParseExpression();
                        Consume(TokenType.Then, "Expected 'Then' after ElseIf condition");
                        ConsumeNewlines();
                        var elseIfBlock = ParseBlock(TokenType.Else, TokenType.ElseIf, TokenType.EndIf);

                        // Add to ElseIfClauses list
                        node.ElseIfClauses.Add((elseIfCondition, elseIfBlock));
                    }

                    // ✓ Handle Else clause (fully implemented)
                    if (Check(TokenType.Else))
                    {
                        Advance(); // consume Else
                        ConsumeNewlines();
                        node.ElseBlock = ParseBlock(TokenType.EndIf);
                    }

                    // ✓ Consume EndIf (fully implemented)
                    Consume(TokenType.EndIf, "Expected 'End If'");
                }
                else
                {
                    // Single-line if, as in VB: `If c Then s1 : s2 Else s3 : s4`. Everything up to
                    // the end of the line belongs to the If — a `:`-joined statement is part of the
                    // Then (or Else) list, not a statement after the If. ⛔ This took ONE statement
                    // and returned, so the enclosing block met `Else` (or `:`) where a statement
                    // should start: `If x > 3 Then A() Else B()` failed to parse at all.
                    node.ThenBlock = ParseSingleLineIfList(token);
                    if (Match(TokenType.Else))
                        node.ElseBlock = ParseSingleLineIfList(token);
                }
            }
            else
            {
                throw new ParseException("Expected 'Then' after If condition", Peek(),
                    "Did you forget 'Then' after the If condition?");
            }

            return node;
        }
        /// <summary>
        /// The statement list of a single-line If's Then or Else part: statements joined by
        /// <c>:</c>, ending at the end of the line or at the single-line <c>Else</c>. An empty
        /// list is legal (<c>If c Then Else x</c>). A nested single-line If consumes the rest of
        /// the line, its own Else included — VB binds an Else to the nearest If.
        /// </summary>
        private BlockNode ParseSingleLineIfList(Token ifToken)
        {
            var block = new BlockNode(ifToken.Line, ifToken.Column);
            while (!IsAtEnd() && !Check(TokenType.Newline) && !Check(TokenType.Else))
            {
                if (Match(TokenType.Colon))
                    continue;

                var statement = ParseStatement();
                if (statement != null)
                    block.Statements.Add(statement);

                // Only a `:` continues the list; anything else ends it, and the enclosing
                // block's ExpectEndOfStatement reports a stray token.
                if (!Check(TokenType.Colon))
                    break;
            }
            return block;
        }

        private BlockNode ParseBlock(params TokenType[] endTokens)
        {
            var block = new BlockNode(Peek().Line, Peek().Column);

            while (!endTokens.Any(t => Check(t)) && !IsAtEnd())
            {
                SkipStatementSeparators();

                if (endTokens.Any(t => Check(t)) || IsAtEnd())
                    break;

                try
                {
                    var statement = ParseStatement();
                    if (statement != null)
                    {
                        block.Statements.Add(statement);
                    }
                    ExpectEndOfStatement(endTokens);
                }
                catch (ParseException ex)
                {
                    RecordError(ex.Message, ex.Token, ex.Suggestion);
                    Synchronize();

                    // If we've synchronized to an end token, break out
                    if (endTokens.Any(t => Check(t)))
                        break;
                }

                SkipStatementSeparators();
            }

            return block;
        }

        private SelectStatementNode ParseSelectStatement()
        {
            var token = Consume(TokenType.Select, "Expected 'Select'");
            Consume(TokenType.Case, "Expected 'Case' after 'Select'");
            var node = new SelectStatementNode(token.Line, token.Column);

            node.Expression = ParseExpression();
            ConsumeNewlines();

            while (Check(TokenType.Case) && !IsAtEnd())
            {
                var caseNode = ParseCaseClause();
                node.Cases.Add(caseNode);
                SkipNewlines();
            }

            Consume(TokenType.EndSelect, "Expected 'End Select'");
            return node;
        }

        private CaseClauseNode ParseCaseClause()
        {
            var token = Consume(TokenType.Case, "Expected 'Case'");
            var node = new CaseClauseNode(token.Line, token.Column);

            if (Match(TokenType.Else))
            {
                node.IsElse = true;
            }
            else
            {
                do
                {
                    var pattern = ParseCasePatternOrExpression();
                    if (pattern != null)
                    {
                        node.Patterns.Add(pattern);
                    }
                } while (Match(TokenType.Comma));
            }

            ConsumeNewlines();
            node.Body = ParseBlock(TokenType.Case, TokenType.EndSelect);

            return node;
        }

        /// <summary>
        /// Parse a pattern or expression in a Case clause, handling Or patterns
        /// </summary>
        private PatternNode ParseCasePatternOrExpression()
        {
            var token = Peek();
            var alternatives = new List<PatternNode>();

            // Parse first pattern or value
            var first = ParseSingleCasePattern();
            if (first == null)
            {
                // Parse as simple expression value
                var expr = ParsePrimaryExpression();
                if (expr != null)
                {
                    first = new ConstantPatternNode(expr.Line, expr.Column) { Value = expr };
                }
            }

            if (first == null)
                return null;

            alternatives.Add(first);

            // Check for Or pattern: Case 1 Or 2 Or 3
            while (Match(TokenType.Or))
            {
                var next = ParseSingleCasePattern();
                if (next == null)
                {
                    // Parse as simple expression value
                    var expr = ParsePrimaryExpression();
                    if (expr != null)
                    {
                        next = new ConstantPatternNode(expr.Line, expr.Column) { Value = expr };
                    }
                }

                if (next != null)
                {
                    alternatives.Add(next);
                }
            }

            PatternNode result;
            if (alternatives.Count == 1)
            {
                result = alternatives[0];
            }
            else
            {
                result = new OrPatternNode(token.Line, token.Column)
                {
                    Alternatives = alternatives
                };
            }

            // Parse When guard at the end
            return ParseWhenGuard(result);
        }

        /// <summary>
        /// Parse a simple primary expression (stopping at Or, When, Comma, newline)
        /// </summary>
        private ExpressionNode ParsePrimaryExpression()
        {
            // Signed Case value (Case -1, Case -3.75, Case +2, Case -kMax): a prefix -/+ on a
            // primary. Only the sign, not a full expression — `Case -1 Or 2` must still split
            // at `Or` into two alternatives rather than parse as a bitwise Or.
            if (Check(TokenType.Minus) || Check(TokenType.Plus))
            {
                int signPos = _current;
                var op = Advance();
                var operand = ParsePrimaryExpression();
                if (operand == null)
                {
                    _current = signPos;
                    return null;
                }
                return new UnaryExpressionNode(op.Line, op.Column)
                {
                    Operator = op.Lexeme,
                    Operand = operand,
                    IsPostfix = false
                };
            }

            // Parse only the primary part, not full binary expressions
            if (Check(TokenType.IntegerLiteral) || Check(TokenType.LongLiteral) ||
                Check(TokenType.SingleLiteral) || Check(TokenType.DoubleLiteral) ||
                Check(TokenType.StringLiteral) || Check(TokenType.CharLiteral) ||
                Check(TokenType.BooleanLiteral))
            {
                var t = Advance();
                return new LiteralExpressionNode(t.Line, t.Column) { Value = t.Value, LiteralType = t.Type, Text = t.Lexeme };
            }
            if (Match(TokenType.Nothing))
            {
                var t = Previous();
                return new LiteralExpressionNode(t.Line, t.Column) { Value = null, LiteralType = TokenType.Nothing, Text = t.Lexeme };
            }
            // ::-qualified foreign C++ name as a simple Case value (Case ns::const, Case ::kMax).
            // Reuse the same foreign-name stitcher as full expression parsing so a foreign
            // constant in a Case value is captured VERBATIM (and honesty-guarded), not truncated
            // to its head identifier ('mathlib') with the '::' segment dropped. Must precede the
            // plain-identifier branch so `id ::` is captured whole.
            if (Check(TokenType.ScopeResolution) ||
                (Check(TokenType.Identifier) && PeekNext().Type == TokenType.ScopeResolution))
            {
                return ParseForeignQualifiedNameExpression();
            }
            if (Check(TokenType.Identifier))
            {
                var t = Advance();
                ExpressionNode value = new IdentifierExpressionNode(t.Line, t.Column) { Name = t.Lexeme };
                // `Case Shade.Dark`, `Case Limits.Max`: the name alone left `.Dark` to be read as a statement.
                while (Match(TokenType.Dot))
                {
                    value = new MemberAccessExpressionNode(t.Line, t.Column)
                    {
                        Object = value,
                        MemberName = ConsumeMemberName("Expected a member name after '.'").Lexeme
                    };
                }
                return value;
            }
            return null;
        }

        /// <summary>
        /// Parse a single case pattern (without Or combinations)
        /// </summary>
        private PatternNode ParseSingleCasePattern()
        {
            return ParseCasePattern();
        }

        /// <summary>
        /// Parse a pattern in a Case clause
        /// Returns null if the next tokens are not a pattern (fallback to expression)
        /// </summary>
        private PatternNode ParseCasePattern()
        {
            int startPos = _current;
            var token = Previous();

            // Case Nothing - null pattern
            if (Match(TokenType.Nothing))
            {
                var pattern = new NothingPatternNode(token.Line, token.Column);
                return ParseWhenGuard(pattern);
            }

            // Case (x, y, z) - tuple/deconstruction pattern
            if (Check(TokenType.LeftParen))
            {
                var tuplePattern = ParseTuplePattern();
                if (tuplePattern != null)
                    return ParseWhenGuard(tuplePattern);
            }

            // Case Is > 10, Case Is Integer, Case Is Nothing
            if (Match(TokenType.Is))
            {
                // Case Is Nothing — the identity test (ADR-0011 D2 (2)), marked so the analyzer
                // can hold it to `x Is Nothing`'s operand rule; `Case Nothing` above is not one.
                if (Match(TokenType.Nothing))
                {
                    var pattern = new NothingPatternNode(token.Line, token.Column) { WrittenWithIs = true };
                    return ParseWhenGuard(pattern);
                }

                // Check for comparison pattern: Case Is > 10
                if (Check(TokenType.GreaterThan) || Check(TokenType.LessThan) ||
                    Check(TokenType.GreaterThanOrEqual) || Check(TokenType.LessThanOrEqual) ||
                    Check(TokenType.Assignment) || Check(TokenType.NotEqual))
                {
                    var opToken = Advance();
                    var op = opToken.Type switch
                    {
                        TokenType.GreaterThan => ">",
                        TokenType.LessThan => "<",
                        TokenType.GreaterThanOrEqual => ">=",
                        TokenType.LessThanOrEqual => "<=",
                        TokenType.Assignment => "=",
                        TokenType.NotEqual => "<>",
                        _ => "="
                    };
                    var value = ParseExpression();
                    var pattern = new ComparisonPatternNode(startPos, 0) { Operator = op, Value = value };
                    return ParseWhenGuard(pattern);
                }

                // Check for type pattern: Case Is String, Case Is Integer
                if (Check(TokenType.Identifier) || Check(TokenType.Integer) || Check(TokenType.String) ||
                    Check(TokenType.Boolean) || Check(TokenType.Double) || Check(TokenType.Single))
                {
                    var typeRef = ParseTypeReference();
                    var pattern = new TypePatternNode(startPos, 0) { MatchType = typeRef };
                    return ParseWhenGuard(pattern);
                }

                // Rollback if not a valid pattern after Is
                _current = startPos;
                return null;
            }

            // Check for range pattern: Case 1 To 10
            // We need to look ahead to see if there's a "To" keyword
            var expr = ParseExpression();
            if (Match(TokenType.To))
            {
                var upperBound = ParseExpression();
                var pattern = new RangePatternNode(startPos, 0)
                {
                    LowerBound = expr,
                    UpperBound = upperBound
                };
                return ParseWhenGuard(pattern);
            }

            // Check for type pattern with binding: Case x As Integer
            if (expr is IdentifierExpressionNode ident)
            {
                if (Match(TokenType.As))
                {
                    var typeRef = ParseTypeReference();
                    var pattern = new TypePatternNode(startPos, 0)
                    {
                        VariableName = ident.Name,
                        MatchType = typeRef
                    };
                    return ParseWhenGuard(pattern);
                }

                // Check for binding pattern with When guard: Case n When n > 0
                if (Check(TokenType.When))
                {
                    var pattern = new BindingPatternNode(ident.Line, ident.Column)
                    {
                        VariableName = ident.Name
                    };
                    return ParseWhenGuard(pattern);
                }
            }

            // Not a pattern, rollback and return null
            _current = startPos;
            return null;
        }

        /// <summary>
        /// Parse a When guard clause after a pattern: Case x When x > 0
        /// </summary>
        private PatternNode ParseWhenGuard(PatternNode pattern)
        {
            if (Match(TokenType.When))
            {
                pattern.WhenGuard = ParseExpression();
            }
            return pattern;
        }

        /// <summary>
        /// Parse a tuple/deconstruction pattern: Case (x, y, z)
        /// </summary>
        private TuplePatternNode ParseTuplePattern()
        {
            int startPos = _current;
            var token = Peek();

            if (!Match(TokenType.LeftParen))
                return null;

            var tuplePattern = new TuplePatternNode(token.Line, token.Column);

            do
            {
                // Each element can be:
                // - An identifier (capture variable)
                // - A nested pattern
                // - An underscore/discard pattern (represented as identifier "_")
                if (Check(TokenType.Identifier))
                {
                    var identToken = Advance();
                    // Check if it's a type pattern: x As Integer
                    if (Match(TokenType.As))
                    {
                        var typeRef = ParseTypeReference();
                        tuplePattern.Elements.Add(new TypePatternNode(identToken.Line, identToken.Column)
                        {
                            VariableName = identToken.Lexeme,
                            MatchType = typeRef
                        });
                    }
                    else
                    {
                        // Simple capture variable - use ConstantPatternNode with identifier
                        tuplePattern.Elements.Add(new ConstantPatternNode(identToken.Line, identToken.Column)
                        {
                            Value = new IdentifierExpressionNode(identToken.Line, identToken.Column) { Name = identToken.Lexeme }
                        });
                    }
                }
                else if (Check(TokenType.LeftParen))
                {
                    // Nested tuple pattern
                    var nested = ParseTuplePattern();
                    if (nested != null)
                        tuplePattern.Elements.Add(nested);
                }
                else
                {
                    // Constant value
                    var value = ParseExpression();
                    tuplePattern.Elements.Add(new ConstantPatternNode(token.Line, token.Column) { Value = value });
                }
            } while (Match(TokenType.Comma));

            if (!Match(TokenType.RightParen))
            {
                // Rollback if not a valid tuple pattern
                _current = startPos;
                return null;
            }

            return tuplePattern;
        }

        private StatementNode ParseForLoop()
        {
            var token = Consume(TokenType.For, "Expected 'For'");

            // Check for For Each
            if (Match(TokenType.Each))
            {
                return ParseForEachLoop(token);
            }

            var node = new ForLoopNode(token.Line, token.Column);
            node.Variable = Consume(TokenType.Identifier, "Expected loop variable").Lexeme;

            // Support optional inline type declaration: For i As Integer = ...
            if (Match(TokenType.As))
            {
                node.VariableType = ParseTypeReference().Name;
            }

            Consume(TokenType.Assignment, "Expected '='");
            node.Start = ParseExpression();
            Consume(TokenType.To, "Expected 'To'");
            node.End = ParseExpression();

            if (Match(TokenType.Step))
            {
                node.Step = ParseExpression();
            }

            ConsumeNewlines();
            node.Body = ParseBlock(TokenType.Next);
            Consume(TokenType.Next, "Expected 'Next'");

            // Optional variable after Next
            if (Check(TokenType.Identifier))
            {
                Advance();
            }

            return node;
        }

        private StatementNode ParseForEachLoop(Token startToken)
        {
            var node = new ForEachLoopNode(startToken.Line, startToken.Column);

            node.Variable = Consume(TokenType.Identifier, "Expected loop variable").Lexeme;

            // Optional type declaration: For Each n As Integer In ...
            if (Match(TokenType.As))
            {
                node.VariableType = ParseTypeReference();
            }

            Consume(TokenType.In, "Expected 'In'");
            node.Collection = ParseExpression();

            ConsumeNewlines();
            node.Body = ParseBlock(TokenType.Next);
            Consume(TokenType.Next, "Expected 'Next'");

            // Optional variable after Next
            if (Check(TokenType.Identifier))
            {
                Advance();
            }

            return node;
        }

        private WhileLoopNode ParseWhileLoop()
        {
            var token = Consume(TokenType.While, "Expected 'While'");
            var node = new WhileLoopNode(token.Line, token.Column);

            node.Condition = ParseExpression();
            ConsumeNewlines();
            node.Body = ParseBlock(TokenType.Wend);
            Consume(TokenType.Wend, "Expected 'Wend'");

            return node;
        }

        private DoLoopNode ParseDoLoop()
        {
            var token = Consume(TokenType.Do, "Expected 'Do'");
            var node = new DoLoopNode(token.Line, token.Column);

            // Check for condition at start: Do While/Until <condition>
            if (Match(TokenType.While))
            {
                node.IsConditionAtStart = true;
                node.IsWhile = true;
                node.Condition = ParseExpression();
            }
            else if (Match(TokenType.Until))
            {
                node.IsConditionAtStart = true;
                node.IsWhile = false;
                node.Condition = ParseExpression();
            }

            ConsumeNewlines();
            node.Body = ParseBlock(TokenType.Loop);
            Consume(TokenType.Loop, "Expected 'Loop'");

            // Check for condition at end: Loop While/Until <condition>
            if (Match(TokenType.While))
            {
                node.IsConditionAtStart = false;
                node.IsWhile = true;
                node.Condition = ParseExpression();
            }
            else if (Match(TokenType.Until))
            {
                node.IsConditionAtStart = false;
                node.IsWhile = false;
                node.Condition = ParseExpression();
            }

            return node;
        }

        private TryStatementNode ParseTryStatement()
        {
            var token = Consume(TokenType.Try, "Expected 'Try'");
            var node = new TryStatementNode(token.Line, token.Column);

            ConsumeNewlines();
            node.TryBlock = ParseBlock(TokenType.Catch, TokenType.Finally, TokenType.EndTry);

            while (Check(TokenType.Catch))
            {
                var catchClause = ParseCatchClause();
                node.CatchClauses.Add(catchClause);
            }

            if (Check(TokenType.Finally))
            {
                Advance(); // consume Finally
                ConsumeNewlines();
                node.FinallyBlock = ParseBlock(TokenType.EndTry);
            }

            Consume(TokenType.EndTry, "Expected 'End Try'");
            return node;
        }

        private WithStatementNode ParseWithStatement()
        {
            var token = Consume(TokenType.With, "Expected 'With'");
            var node = new WithStatementNode(token.Line, token.Column);

            node.Object = ParseExpression();
            ConsumeNewlines();

            // The receiver every `.Member` in the body reads. A plain name (or Me) is named again
            // directly; anything else is evaluated once into a carrier local (see Carrier).
            string receiverName;
            if (node.Object is IdentifierExpressionNode { IsForeignQualified: false } plain)
            {
                receiverName = plain.Name;
            }
            else
            {
                receiverName = $"__with{++_withCarrierCount}";
                node.Carrier = new VariableDeclarationNode(token.Line, token.Column)
                {
                    Name = receiverName,
                    Initializer = node.Object,
                    IsAuto = true   // typed from the initializer, exactly as `Dim x = expr`
                };
            }

            _withReceivers.Push(receiverName);
            try
            {
                node.Body = ParseBlock(TokenType.EndWith);
            }
            finally
            {
                _withReceivers.Pop();
            }
            Consume(TokenType.EndWith, "Expected 'End With'");

            return node;
        }

        /// <summary>The receiver name of each enclosing With block, innermost on top.</summary>
        private readonly Stack<string> _withReceivers = new();
        private int _withCarrierCount;

        private CatchClauseNode ParseCatchClause()
        {
            var token = Consume(TokenType.Catch, "Expected 'Catch'");
            var node = new CatchClauseNode(token.Line, token.Column);

            // Optional exception variable
            if (Check(TokenType.Identifier))
            {
                node.ExceptionVariable = Advance().Lexeme;
                if (Check(TokenType.As))
                {
                    Advance();
                    node.ExceptionType = ParseTypeReference();
                }
            }

            ConsumeNewlines();
            node.Body = ParseBlock(TokenType.Catch, TokenType.Finally, TokenType.EndTry);

            return node;
        }

        private ThrowStatementNode ParseThrowStatement()
        {
            var token = Consume(TokenType.Throw, "Expected 'Throw'");
            var node = new ThrowStatementNode(token.Line, token.Column);

            if (!Check(TokenType.Newline) && !IsAtEnd())
            {
                node.Exception = ParseExpression();
            }

            return node;
        }

        private ReturnStatementNode ParseReturnStatement()
        {
            var token = Consume(TokenType.Return, "Expected 'Return'");
            var node = new ReturnStatementNode(token.Line, token.Column);

            if (!Check(TokenType.Newline) && !IsAtEnd())
            {
                node.Value = ParseExpression();
            }

            return node;
        }

        private ExitStatementNode ParseExitStatement()
        {
            var token = Consume(TokenType.Exit, "Expected 'Exit'");
            var node = new ExitStatementNode(token.Line, token.Column);

            // Expect the kind of exit: For, Do, While, Sub, Function, Property
            if (Check(TokenType.For))
            {
                Advance();
                node.Kind = ExitKind.For;
            }
            else if (Check(TokenType.Do))
            {
                Advance();
                node.Kind = ExitKind.Do;
            }
            else if (Check(TokenType.While))
            {
                Advance();
                node.Kind = ExitKind.While;
            }
            else if (Check(TokenType.Sub))
            {
                Advance();
                node.Kind = ExitKind.Sub;
            }
            else if (Check(TokenType.Function))
            {
                Advance();
                node.Kind = ExitKind.Function;
            }
            else if (Check(TokenType.Property))
            {
                // #219: leaves a property accessor; a Get returns its implicit return variable.
                Advance();
                node.Kind = ExitKind.Property;
            }
            else
            {
                throw new ParseException("Expected 'For', 'Do', 'While', 'Sub', 'Function', or 'Property' after 'Exit'", Peek());
            }

            return node;
        }

        private ContinueStatementNode ParseContinueStatement()
        {
            var token = Consume(TokenType.Continue, "Expected 'Continue'");
            var node = new ContinueStatementNode(token.Line, token.Column);

            // Expect the kind of continue: For, Do, or While
            if (Check(TokenType.For))
            {
                Advance();
                node.Kind = ContinueKind.For;
            }
            else if (Check(TokenType.Do))
            {
                Advance();
                node.Kind = ContinueKind.Do;
            }
            else if (Check(TokenType.While))
            {
                Advance();
                node.Kind = ContinueKind.While;
            }
            else
            {
                throw new ParseException("Expected 'For', 'Do', or 'While' after 'Continue'", Peek());
            }

            return node;
        }

        private StatementNode ParseAssignmentOrExpressionStatement()
        {
            // #267: read before the parentheses vanish into the expression they enclose.
            var beginsWithParenthesis = Check(TokenType.LeftParen);

            // Parse the left-hand side WITHOUT treating '=' as equality
            // This is the assignment target or the start of an expression
            var target = ParseAssignmentTarget();

            // Check for assignment operators
            if (IsAssignmentOperator(Peek().Type))
            {
                var token = Advance();
                var assignment = new AssignmentStatementNode(token.Line, token.Column);
                assignment.Target = target;
                assignment.Operator = token.Lexeme;
                assignment.Value = ParseExpression();
                return assignment;
            }

            // Check for VB-style subroutine call without parentheses: PrintLine "Hello"
            // This is an identifier (or member access) followed by an argument
            if (IsVbStyleCallStatement(target))
            {
                var callExpr = new CallExpressionNode(target.Line, target.Column);
                callExpr.Callee = target;

                // Parse arguments until end of line
                while (!Check(TokenType.Newline) && !Check(TokenType.Colon) && !IsAtEnd() &&
                       !IsStatementTerminator())
                {
                    callExpr.Arguments.Add(ParseExpression());
                    if (!Match(TokenType.Comma))
                        break;
                }

                var exprStmt = new ExpressionStatementNode(callExpr.Line, callExpr.Column);
                exprStmt.Expression = callExpr;
                exprStmt.BeginsWithParenthesis = beginsWithParenthesis;
                return exprStmt;
            }

            // Not an assignment - continue parsing as a full expression
            // The target we parsed is just the start of the expression
            var expr = ParseExpressionContinuation(target);

            // Expression statement
            var exprStmt2 = new ExpressionStatementNode(expr.Line, expr.Column);
            exprStmt2.Expression = expr;
            exprStmt2.BeginsWithParenthesis = beginsWithParenthesis;
            return exprStmt2;
        }

        /// <summary>
        /// `=` and VB's compound assignments. The lexer produced no `\=`, `&amp;=`, `&lt;&lt;=` or
        /// `&gt;&gt;=` token, so each was a parse error ("End of statement expected, found '\'")
        /// although IRBuilder already lowered all four.
        /// </summary>
        internal static bool IsAssignmentOperator(TokenType type) => type is
            TokenType.Assignment or TokenType.PlusAssign or TokenType.MinusAssign or
            TokenType.MultiplyAssign or TokenType.DivideAssign or TokenType.IntegerDivideAssign or
            TokenType.ConcatAssign or TokenType.LeftShiftAssign or TokenType.RightShiftAssign;

        /// <summary>
        /// Check if the current state indicates a VB-style call statement without parentheses.
        /// E.g., PrintLine "Hello" or Debug.Print message
        /// </summary>
        private bool IsVbStyleCallStatement(ExpressionNode target)
        {
            // Target must be an identifier or member access (potential subroutine/function name)
            if (!(target is IdentifierExpressionNode) && !(target is MemberAccessExpressionNode))
                return false;

            // If the target is already a call expression, it's not a VB-style call
            if (target is CallExpressionNode)
                return false;

            // Next token must be the start of an expression (potential argument)
            // but NOT an assignment operator, binary operator, or end of statement
            var next = Peek();

            // Skip if it's end of statement
            if (next.Type == TokenType.Newline || next.Type == TokenType.Colon ||
                next.Type == TokenType.EOF)
                return false;

            // Skip if it's an assignment operator
            if (IsAssignmentOperator(next.Type))
                return false;

            // Skip if it's a binary operator (not a call, but a binary expression)
            if (IsBinaryOperator(next))
                return false;

            // Skip if it's a postfix operator (dot, paren, bracket)
            if (next.Type == TokenType.Dot || next.Type == TokenType.LeftParen ||
                next.Type == TokenType.LeftBracket)
                return false;

            // It looks like a VB-style call: identifier followed by an expression argument
            return IsExpressionStart(next);
        }

        /// <summary>
        /// Check if a token could start an expression
        /// </summary>
        private bool IsExpressionStart(Token token)
        {
            return token.Type switch
            {
                TokenType.StringLiteral => true,
                TokenType.IntegerLiteral => true,
                TokenType.LongLiteral => true,
                TokenType.SingleLiteral => true,
                TokenType.DoubleLiteral => true,
                TokenType.CharLiteral => true,
                TokenType.BooleanLiteral => true,
                TokenType.Identifier => true,
                TokenType.LeftParen => true,
                TokenType.New => true,
                TokenType.Not => true,
                TokenType.TypeOf => true,
                TokenType.Minus => true,
                TokenType.AddressOf => true,
                TokenType.Me => true,
                TokenType.MyBase => true,
                TokenType.InterpolatedStringLiteral => true,
                _ => false
            };
        }

        /// <summary>
        /// Check if current token terminates a statement
        /// </summary>
        private bool IsStatementTerminator()
        {
            var t = Peek().Type;
            return t == TokenType.Then || t == TokenType.Else || t == TokenType.ElseIf ||
                   t == TokenType.EndIf || t == TokenType.EndSub || t == TokenType.EndFunction ||
                   t == TokenType.EndClass || t == TokenType.EndModule || t == TokenType.EndNamespace ||
                   t == TokenType.Loop || t == TokenType.Wend || t == TokenType.Next ||
                   t == TokenType.Case || t == TokenType.EndSelect || t == TokenType.Catch ||
                   t == TokenType.Finally || t == TokenType.EndTry;
        }

        /// <summary>
        /// Parse a potential assignment target: identifier, member access, array access,
        /// or prefix increment/decrement.
        /// Does NOT consume '=' as equality.
        /// </summary>
        private ExpressionNode ParseAssignmentTarget()
        {
            // Handle prefix increment/decrement as expression statements
            if (Check(TokenType.Increment) || Check(TokenType.Decrement))
            {
                var op = Advance();
                var operand = ParsePostfix();
                var unary = new UnaryExpressionNode(op.Line, op.Column);
                unary.Operator = op.Lexeme;
                unary.Operand = operand;
                unary.IsPostfix = false;
                return unary;
            }

            return ParsePostfix();
        }

        /// <summary>
        /// Continue parsing an expression given an already-parsed left side.
        /// Used when we determined something is NOT an assignment.
        /// </summary>
        private ExpressionNode ParseExpressionContinuation(ExpressionNode left)
        {
            // Continue with binary operators if present
            return ParseBinaryExpressionContinuation(left, 0);
        }

        private ExpressionNode ParseBinaryExpressionContinuation(ExpressionNode left, int minPrecedence)
        {
            while (IsBinaryOperator(Peek()) && GetPrecedence(Peek()) >= minPrecedence)
            {
                var op = Advance();
                int prec = GetPrecedence(op);
                // After And/Or, `Not` takes a comparison-level operand (#195); after a tighter
                // operator it is the operand-position unary, as in ParseUnary.
                var right = prec < NotOperandPrecedence && Check(TokenType.Not)
                    ? ParseNotContinuation()
                    : ParseUnary();

                while (IsBinaryOperator(Peek()) && GetPrecedence(Peek()) > prec)
                {
                    right = ParseBinaryExpressionContinuation(right, GetPrecedence(Peek()));
                }

                var binary = new BinaryExpressionNode(op.Line, op.Column);
                binary.Left = left;
                binary.Operator = BinaryOperatorSpelling(op);
                binary.Right = right;
                left = binary;
            }
            return left;
        }

        /// <summary>
        /// The operator string a <see cref="BinaryExpressionNode"/> carries. The raw lexeme,
        /// except for the reference-identity operators, which are stored in ONE canonical
        /// spelling (<c>Is</c> / <c>IsNot</c>) whatever case the source used — BOTH expression
        /// parsers go through here, so the two can never hand the analyzer different strings for
        /// the same source (ADR-0011 D1).
        /// </summary>
        private static string BinaryOperatorSpelling(Token op) => op.Type switch
        {
            TokenType.Is => "Is",
            TokenType.IsNot => "IsNot",
            _ => op.Lexeme
        };

        private bool IsBinaryOperator(Token token)
        {
            return token.Type switch
            {
                TokenType.Plus or TokenType.Minus or TokenType.Multiply or TokenType.Divide or
                TokenType.Modulo or TokenType.And or TokenType.Or or TokenType.BitwiseXor or
                TokenType.AndAlso or TokenType.OrElse or
                TokenType.AndAnd or TokenType.OrOr or TokenType.Assignment or
                TokenType.Equal or TokenType.NotEqual or TokenType.LessThan or
                TokenType.LessThanOrEqual or TokenType.GreaterThan or TokenType.GreaterThanOrEqual or
                // ADR-0011 D1: reference identity, in THIS table and in ParseEquality's.
                TokenType.Is or TokenType.IsNot => true,
                _ => false
            };
        }

        private int GetPrecedence(Token token)
        {
            return token.Type switch
            {
                // ⚠ This is the SECOND expression parser. Parser.cs has two with independent
                // operator tables — a recursive-descent chain (ParseLogicalOr/ParseLogicalAnd)
                // and this precedence-climbing continuation, reached for a bare expression
                // statement whose target was already consumed. Adding an operator to only one
                // gives position-dependent parsing: `Dim r = a AndAlso b` would compile while
                // `r = a AndAlso b` would not.
                TokenType.OrOr or TokenType.Or or TokenType.OrElse => 1,
                TokenType.AndAnd or TokenType.And or TokenType.AndAlso => 2,
                // `Is` / `IsNot` sit at VB's level: the same as `=` / `<>` (ADR-0011 D1).
                TokenType.Assignment or TokenType.Equal or TokenType.NotEqual or
                TokenType.Is or TokenType.IsNot => 3,
                TokenType.LessThan or TokenType.LessThanOrEqual or
                TokenType.GreaterThan or TokenType.GreaterThanOrEqual => 4,
                TokenType.Plus or TokenType.Minus => 5,
                TokenType.Multiply or TokenType.Divide or TokenType.Modulo => 6,
                TokenType.BitwiseXor => 7,
                _ => 0
            };
        }

        // ====================================================================
        // Expressions
        // ====================================================================

        private ExpressionNode ParseExpression()
        {
            return ParseLogicalOr();
        }

        private ExpressionNode ParseLogicalOr()
        {
            var expr = ParseLogicalAnd();

            // OrElse shares Or's precedence level in VB, so it belongs here rather than at a
            // new level of its own.
            while (Check(TokenType.Or) || Check(TokenType.OrOr) || Check(TokenType.OrElse))
            {
                var op = Advance();
                var right = ParseLogicalAnd();
                var binary = new BinaryExpressionNode(op.Line, op.Column);
                binary.Left = expr;
                binary.Operator = op.Lexeme;
                binary.Right = right;
                expr = binary;
            }

            return expr;
        }

        private ExpressionNode ParseLogicalAnd()
        {
            var expr = ParseLogicalNot();

            // AndAlso shares And's precedence level in VB — same reasoning as OrElse above.
            while (Check(TokenType.And) || Check(TokenType.AndAnd) || Check(TokenType.AndAlso))
            {
                var op = Advance();
                var right = ParseLogicalNot();
                var binary = new BinaryExpressionNode(op.Line, op.Column);
                binary.Left = expr;
                binary.Operator = op.Lexeme;
                binary.Right = right;
                expr = binary;
            }

            return expr;
        }

        /// <summary>
        /// <c>Not</c> at VB's precedence: looser than every comparison, tighter than <c>And</c>
        /// (#195). <c>Not x Is Nothing</c> is <c>Not (x Is Nothing)</c> and <c>Not n = 5</c> is
        /// <c>Not (n = 5)</c> — at unary precedence both read as <c>(Not x) …</c>. A <c>Not</c>
        /// in operand position (<c>x = Not b</c>) still goes through <see cref="ParseUnary"/>.
        /// The continuation parser mirrors this in <see cref="ParseNotContinuation"/>.
        /// </summary>
        private ExpressionNode ParseLogicalNot()
        {
            if (Check(TokenType.Not))
            {
                var op = Advance();
                return new UnaryExpressionNode(op.Line, op.Column)
                {
                    Operator = op.Lexeme,
                    Operand = ParseLogicalNot(),
                    IsPostfix = false
                };
            }
            return ParseEquality();
        }

        /// <summary>
        /// The precedence-climbing twin of <see cref="ParseLogicalNot"/>: a <c>Not</c> that is the
        /// right operand of <c>And</c>/<c>Or</c> takes a whole comparison-level operand, so
        /// <c>r = a AndAlso Not x Is Nothing</c> parses as it does after <c>Dim r =</c>.
        /// </summary>
        private ExpressionNode ParseNotContinuation()
        {
            var op = Advance();
            var operand = Check(TokenType.Not)
                ? ParseNotContinuation()
                : ParseBinaryExpressionContinuation(ParseUnary(), NotOperandPrecedence);
            return new UnaryExpressionNode(op.Line, op.Column)
            {
                Operator = op.Lexeme,
                Operand = operand,
                IsPostfix = false
            };
        }

        /// <summary>The loosest level a <c>Not</c> operand takes: comparisons (= GetPrecedence of <c>=</c>).</summary>
        private const int NotOperandPrecedence = 3;

        private ExpressionNode ParseEquality()
        {
            var expr = ParseComparison();

            // `Is` / `IsNot` (reference identity) share this level with `=` / `<>`, as in VB —
            // and the precedence-climbing table (GetPrecedence) says the same (ADR-0011 D1).
            // `Not` sits one level looser (ParseLogicalNot, #195), so `Not x Is Nothing` is
            // `Not (x Is Nothing)`.
            while (Check(TokenType.Equal) || Check(TokenType.NotEqual) ||
                   Check(TokenType.IsEqual) || Check(TokenType.Assignment) || // Include Assignment here
                   Check(TokenType.Is) || Check(TokenType.IsNot))
            {
                var op = Advance();
                // Normalize = to == in expression context
                if (op.Type == TokenType.Assignment)
                    op = new Token(TokenType.Equal, "=", op.Value, op.Line, op.Column);

                var right = ParseComparison();
                var binary = new BinaryExpressionNode(op.Line, op.Column);
                binary.Left = expr;
                binary.Operator = BinaryOperatorSpelling(op);
                binary.Right = right;
                expr = binary;
            }

            return expr;
        }
        private ExpressionNode ParseComparison()
        {
            var expr = ParseAdditive();

            while (Check(TokenType.LessThan) || Check(TokenType.LessThanOrEqual) ||
                   Check(TokenType.GreaterThan) || Check(TokenType.GreaterThanOrEqual))
            {
                var op = Advance();
                var right = ParseAdditive();
                var binary = new BinaryExpressionNode(op.Line, op.Column);
                binary.Left = expr;
                binary.Operator = op.Lexeme;
                binary.Right = right;
                expr = binary;
            }

            return expr;
        }

        private ExpressionNode ParseAdditive()
        {
            var expr = ParseMultiplicative();

            while (Check(TokenType.Plus) || Check(TokenType.Minus) || Check(TokenType.Concatenate))
            {
                var op = Advance();
                var right = ParseMultiplicative();
                var binary = new BinaryExpressionNode(op.Line, op.Column);
                binary.Left = expr;
                binary.Operator = op.Lexeme;
                binary.Right = right;
                expr = binary;
            }

            return expr;
        }

        private ExpressionNode ParseMultiplicative()
        {
            var expr = ParseUnary();

            while (Check(TokenType.Multiply) || Check(TokenType.Divide) ||
                   Check(TokenType.IntegerDivide) || Check(TokenType.Modulo))
            {
                var op = Advance();
                var right = ParseUnary();
                var binary = new BinaryExpressionNode(op.Line, op.Column);
                binary.Left = expr;
                binary.Operator = op.Lexeme;
                binary.Right = right;
                expr = binary;
            }

            return expr;
        }

        private ExpressionNode ParseUnary()
        {
            // Prefix operators: Not, !, -, +
            if (Check(TokenType.Not) || Check(TokenType.Bang) ||
                Check(TokenType.Minus) || Check(TokenType.Plus))
            {
                var op = Advance();
                var operand = ParseUnary();
                var unary = new UnaryExpressionNode(op.Line, op.Column);
                unary.Operator = op.Lexeme;
                unary.Operand = operand;
                unary.IsPostfix = false;
                return unary;
            }

            // Prefix increment/decrement: ++x, --y
            if (Check(TokenType.Increment) || Check(TokenType.Decrement))
            {
                var op = Advance();
                var operand = ParseUnary();
                var unary = new UnaryExpressionNode(op.Line, op.Column);
                unary.Operator = op.Lexeme;
                unary.Operand = operand;
                unary.IsPostfix = false;
                return unary;
            }

            return ParsePostfix();
        }

        private ExpressionNode ParsePostfix()
        {
            var expr = ParsePrimary();

            while (true)
            {
                if (Match(TokenType.Increment) || Match(TokenType.Decrement))
                {
                    var op = Previous();
                    var unary = new UnaryExpressionNode(op.Line, op.Column);
                    unary.Operator = op.Lexeme;
                    unary.Operand = expr;
                    unary.IsPostfix = true;
                    expr = unary;
                }
                else if (Match(TokenType.Dot))
                {
                    // Allow identifiers and keywords as member names (e.g., obj.Property, obj.Value)
                    var memberToken = Peek();
                    string member;
                    if (Check(TokenType.Identifier))
                    {
                        member = Advance().Lexeme;
                    }
                    else if (IsKeywordUsableAsMemberName(memberToken.Type))
                    {
                        member = Advance().Lexeme;
                    }
                    else
                    {
                        // Error-tolerant: If no member name after dot, create incomplete member access
                        // This allows IntelliSense to still work when user has typed "obj." and waiting for completion
                        var incompleteMemberAccess = new MemberAccessExpressionNode(expr.Line, expr.Column);
                        incompleteMemberAccess.Object = expr;
                        incompleteMemberAccess.MemberName = ""; // Empty member name indicates incomplete
                        incompleteMemberAccess.IsIncomplete = true;
                        expr = incompleteMemberAccess;
                        break; // Stop parsing this expression - it's incomplete
                    }
                    var memberAccess = new MemberAccessExpressionNode(expr.Line, expr.Column);
                    memberAccess.Object = expr;
                    memberAccess.MemberName = member;
                    expr = memberAccess;
                }
                else if (Match(TokenType.LeftParen))
                {
                    // Check if this is generic type arguments: func(Of T)(args)
                    if (Check(TokenType.Of))
                    {
                        // Parse generic type arguments
                        Advance(); // consume 'Of'
                        var genericArgs = new List<TypeReference>();
                        do
                        {
                            genericArgs.Add(ParseTypeReference());
                        } while (Match(TokenType.Comma));
                        Consume(TokenType.RightParen, "Expected ')' after generic type arguments");

                        // Now expect the actual function arguments
                        var call = new CallExpressionNode(expr.Line, expr.Column);
                        call.Callee = expr;
                        call.GenericArguments = genericArgs;

                        if (Match(TokenType.LeftParen))
                        {
                            if (!Check(TokenType.RightParen))
                            {
                                do
                                {
                                    call.Arguments.Add(ParseExpression());
                                } while (Match(TokenType.Comma));
                            }
                            Consume(TokenType.RightParen, "Expected ')' after arguments");
                        }
                        expr = call;
                    }
                    else
                    {
                        // Regular function call
                        var call = new CallExpressionNode(expr.Line, expr.Column);
                        call.Callee = expr;

                        if (!Check(TokenType.RightParen))
                        {
                            do
                            {
                                call.Arguments.Add(ParseExpression());
                            } while (Match(TokenType.Comma));
                        }

                        Consume(TokenType.RightParen, "Expected ')' after arguments");
                        expr = call;
                    }
                }
                else if (Match(TokenType.LeftBracket))
                {
                    var arrayAccess = new ArrayAccessExpressionNode(expr.Line, expr.Column);
                    arrayAccess.Array = expr;

                    // A comma list inside the brackets, as the paren form takes: `grid[2, 3]` must
                    // index what `Dim grid[3, 4]` declared (it failed "Expected ']' but found
                    // Comma"). Chained `a[i][j]` still adds one index per bracket pair.
                    do
                    {
                        do
                        {
                            arrayAccess.Indices.Add(ParseExpression());
                        } while (Match(TokenType.Comma));
                        Consume(TokenType.RightBracket, "Expected ']'");
                    } while (Match(TokenType.LeftBracket));

                    expr = arrayAccess;
                }
                else if (Match(TokenType.Caret))
                {
                    // Pointer dereference
                    var unary = new UnaryExpressionNode(expr.Line, expr.Column);
                    unary.Operator = "^";
                    unary.Operand = expr;
                    unary.IsPostfix = true;
                    expr = unary;
                }
                else
                {
                    break;
                }
            }

            return expr;
        }

        /// <summary>
        /// <c>TypeOf x Is T</c> / <c>TypeOf x IsNot T</c> (#197). The lexer had the token and
        /// nothing parsed it: "Unexpected token in expression: 'TypeOf'".
        ///
        /// <para>Desugared here to <c>TryCast(x, T) IsNot Nothing</c> (<c>Is Nothing</c> for
        /// <c>IsNot T</c>) — the same test, built from two forms every backend already lowers:
        /// TryCast (C# <c>as</c>, C++ <c>dynamic_pointer_cast</c>, JavaScript <c>instanceof</c>)
        /// and the ADR-0011 identity node. The cast is flagged <c>IsTypeOfTest</c> so the analyzer
        /// judges it by TypeOf's rules and speaks about TypeOf, not TryCast.</para>
        /// </summary>
        /// <summary>
        /// <c>If(condition, whenTrue, whenFalse)</c> (#123) — see <see cref="ConditionalExpressionNode"/>.
        /// ⚠ The two-argument coalescing form <c>If(value, fallback)</c> is REFUSED here rather than
        /// read as something else: it needs a <c>value Is Nothing</c> test on the carrier, and what
        /// that test means for a String or a nullable value type differs between backends — its own
        /// characterization, not a ride-along.
        /// </summary>
        private ExpressionNode ParseConditionalExpression()
        {
            var ifToken = Consume(TokenType.If, "Expected 'If'");
            Consume(TokenType.LeftParen, "Expected '(' after 'If'");

            var arguments = new List<ExpressionNode>();
            if (!Check(TokenType.RightParen))
            {
                do
                {
                    arguments.Add(ParseExpression());
                } while (Match(TokenType.Comma));
            }
            var closing = Consume(TokenType.RightParen, "Expected ')' after the arguments of 'If('");

            if (arguments.Count == 2)
            {
                throw new ParseException(
                    "The two-argument If(value, fallback) is not supported yet; write " +
                    "If(value IsNot Nothing, value, fallback), or test the value in an If statement",
                    ifToken, "Use the three-argument form If(condition, whenTrue, whenFalse).");
            }

            if (arguments.Count != 3)
            {
                throw new ParseException(
                    $"If() takes three arguments — If(condition, whenTrue, whenFalse) — but was given {arguments.Count}",
                    closing, "Write If(condition, whenTrue, whenFalse).");
            }

            return new ConditionalExpressionNode(ifToken.Line, ifToken.Column)
            {
                Condition = arguments[0],
                WhenTrue = arguments[1],
                WhenFalse = arguments[2]
            };
        }

        private ExpressionNode ParseTypeOfExpression()
        {
            var typeOf = Consume(TokenType.TypeOf, "Expected 'TypeOf'");
            var operand = ParsePostfix();

            bool negated;
            if (Match(TokenType.Is)) negated = false;
            else if (Match(TokenType.IsNot)) negated = true;
            else throw new ParseException("Expected 'Is' or 'IsNot' after 'TypeOf' expression", Peek());

            var cast = new CastExpressionNode(typeOf.Line, typeOf.Column)
            {
                Expression = operand,
                TargetType = ParseTypeReference(),
                IsTryCast = true,
                IsTypeOfTest = true
            };
            return new BinaryExpressionNode(typeOf.Line, typeOf.Column)
            {
                Left = cast,
                Operator = negated ? "Is" : "IsNot",
                Right = new LiteralExpressionNode(typeOf.Line, typeOf.Column)
                {
                    Value = null, LiteralType = TokenType.Nothing, Text = "Nothing"
                }
            };
        }

        private ExpressionNode ParsePrimary()
        {
            // Implicit With member access: .Member inside a With block
            if (Check(TokenType.Dot))
            {
                var dotToken = Advance();
                var memberToken = Consume(TokenType.Identifier, "Expected member name after '.'");
                var node = new ImplicitWithMemberNode(dotToken.Line, dotToken.Column);
                node.MemberName = memberToken.Lexeme;
                // A FRESH receiver node per use: the analyzer keys types and symbols by node.
                if (_withReceivers.Count > 0)
                    node.Object = new IdentifierExpressionNode(dotToken.Line, dotToken.Column) { Name = _withReceivers.Peek() };
                return node;
            }

            // Literals
            if (Check(TokenType.IntegerLiteral) || Check(TokenType.LongLiteral) ||
                Check(TokenType.SingleLiteral) || Check(TokenType.DoubleLiteral) ||
                Check(TokenType.StringLiteral) || Check(TokenType.CharLiteral) ||
                Check(TokenType.BooleanLiteral))
            {
                var token = Advance();
                var literal = new LiteralExpressionNode(token.Line, token.Column);
                literal.Value = token.Value;
                literal.LiteralType = token.Type;
                literal.Text = token.Lexeme;
                return literal;
            }

            // Nothing literal (null)
            if (Match(TokenType.Nothing))
            {
                var token = Previous();
                var literal = new LiteralExpressionNode(token.Line, token.Column);
                literal.Value = null;
                literal.LiteralType = TokenType.Nothing;
                literal.Text = token.Lexeme;
                return literal;
            }

            if (Check(TokenType.TypeOf))
                return ParseTypeOfExpression();

            // #123: VB's conditional operator `If(condition, whenTrue, whenFalse)`. In EXPRESSION
            // position only — a statement that begins with `If` never reaches ParsePrimary, so
            // `If (x > 0) Then` stays an If statement.
            if (Check(TokenType.If) && PeekNext().Type == TokenType.LeftParen)
                return ParseConditionalExpression();

            // Interpolated string: $"Hello {name}"
            if (Check(TokenType.InterpolatedStringLiteral))
            {
                return ParseInterpolatedString();
            }

            // New expression
            if (Match(TokenType.New))
            {
                var token = Previous();
                var newExpr = new NewExpressionNode(token.Line, token.Column);
                newExpr.Type = ParseTypeReference(allowArraySuffix: false);

                var sawParens = false;
                if (Match(TokenType.LeftParen))
                {
                    sawParens = true;
                    if (!Check(TokenType.RightParen))
                    {
                        do
                        {
                            newExpr.Arguments.Add(ParseExpression());
                        } while (Match(TokenType.Comma));
                    }
                    Consume(TokenType.RightParen, "Expected ')' after arguments");
                }

                // Task 24a — `New T() { e1, e2 }`: an array creation WITH an initializer. Measured
                // before this branch existed: in a CALL ARGUMENT, `New ToolStripItem()` was a
                // parameterless constructor call and the `{` fell to the enclosing call's
                // "Expected ')' after arguments"; in a DIM INITIALIZER every shape the refusals
                // below cover parsed with NO diagnostic at all — the `New T` / `New T(n)` ended
                // the statement and the `{…}` became an orphan expression statement (the
                // bare-brace literal), so the program built with the array silently missing.
                // ⛔ The parentheses are REQUIRED (VB's shape), and a stated size is refused: VB's
                // `New T(2) {…}` names an UPPER BOUND while this compiler's array sizes are element
                // COUNTS, so accepting it would be a silent off-by-one.
                // ⚠ The messages interpolate the TypeReference (its ToString), never `.Name`:
                // Name is the bare identifier and drops the generic arguments, so `.Name` told
                // the user to write `New List() {…}` for `New List(Of Integer) {…}` — a fix that
                // names a different type.
                if (Check(TokenType.LeftBrace))
                {
                    if (!sawParens)
                    {
                        throw new ParseException(
                            "An array creation with an initializer needs its parentheses: write `New " +
                            $"{newExpr.Type}() {{…}}`", Peek(), "Add `()` after the type name.");
                    }

                    if (newExpr.Arguments.Count > 0)
                    {
                        // ⚠ The spec's phrase, and the test's: "the initializer sets the size".
                        throw new ParseException(
                            "An array creation with an initializer cannot also state a size — the " +
                            $"initializer sets the size; write `New {newExpr.Type}() {{…}}` (VB's " +
                            "`New T(n) {…}` names an upper bound, and this compiler's sizes are element counts)",
                            Peek(), "Remove the size.");
                    }

                    return ParseTypedCollectionInitializer(newExpr.Type);
                }

                return newExpr;
            }

            // AddressOf
            if (Match(TokenType.AddressOf))
            {
                var token = Previous();
                var unary = new UnaryExpressionNode(token.Line, token.Column);
                unary.Operator = "AddressOf";
                // ⛔ The operand is the whole member chain, not a primary. With ParsePrimary,
                // `AddressOf Me.OnClicked` parsed as `(AddressOf Me).OnClicked` — the enclosing
                // postfix loop applied `.OnClicked` to the AddressOf node — which lowered to an
                // UNBOUND method read and a TypeError at the handler's first field access.
                // Found by review.
                unary.Operand = ParsePostfix();
                unary.IsPostfix = false;
                return unary;
            }

            // Deref - dereference pointer
            if (Match(TokenType.Deref))
            {
                var token = Previous();
                var unary = new UnaryExpressionNode(token.Line, token.Column);
                unary.Operator = "Deref";
                unary.Operand = ParsePrimary();
                unary.IsPostfix = false;
                return unary;
            }

            // Await expression: Await SomeAsyncMethod()
            if (Match(TokenType.Await))
            {
                var token = Previous();
                var awaitExpr = new AwaitExpressionNode(token.Line, token.Column);
                awaitExpr.Expression = ParseUnary();  // Parse the expression to await
                return awaitExpr;
            }

            // LINQ query expression: From x In collection Where x > 0 Select x
            if (Check(TokenType.From))
            {
                return ParseLinqQuery();
            }

            // Lambda expression: Function(x) expr or Sub(x) statement
            if (Check(TokenType.Function) || Check(TokenType.Sub))
            {
                bool isFunction = Check(TokenType.Function);
                var token = Advance();

                // Check if this is a lambda (followed by open paren)
                if (Check(TokenType.LeftParen))
                {
                    return ParseLambdaExpression(token, isFunction);
                }
                else
                {
                    // Put the token back and let normal parsing handle it
                    _current--;
                }
            }

            // Me (this)
            if (Match(TokenType.Me))
            {
                var token = Previous();
                return new IdentifierExpressionNode(token.Line, token.Column) { Name = "Me" };
            }

            // MyBase (base class reference)
            if (Match(TokenType.MyBase))
            {
                var token = Previous();
                return new MyBaseExpressionNode(token.Line, token.Column);
            }

            // Cast expressions: CType(expr, Type), DirectCast(expr, Type), TryCast(expr, Type)
            // The second argument is a TYPE reference, not an expression, so these cannot
            // be parsed as regular calls.
            if (Check(TokenType.Identifier) && PeekNext().Type == TokenType.LeftParen &&
                (Peek().Lexeme.Equals("CType", StringComparison.OrdinalIgnoreCase) ||
                 Peek().Lexeme.Equals("DirectCast", StringComparison.OrdinalIgnoreCase) ||
                 Peek().Lexeme.Equals("TryCast", StringComparison.OrdinalIgnoreCase)))
            {
                var castToken = Advance();
                Consume(TokenType.LeftParen, $"Expected '(' after '{castToken.Lexeme}'");

                var castNode = new CastExpressionNode(castToken.Line, castToken.Column);
                castNode.Expression = ParseExpression();
                Consume(TokenType.Comma, $"Expected ',' between value and target type in '{castToken.Lexeme}(value, Type)'");
                castNode.TargetType = ParseTypeReference();
                Consume(TokenType.RightParen, $"Expected ')' after target type in '{castToken.Lexeme}(value, Type)'");
                castNode.IsTryCast = castToken.Lexeme.Equals("TryCast", StringComparison.OrdinalIgnoreCase);
                castNode.IsDirectCast = castToken.Lexeme.Equals("DirectCast", StringComparison.OrdinalIgnoreCase);

                return castNode;
            }

            // ::-qualified foreign C++ name in EXPRESSION position — a free-function
            // reference (mathlib::freeAdd, ns::sub::compute) or a global variable/constant
            // (mathlib::kAnswer), plus the leading-'::' global-scope form (::globalFn).
            // Stitched into one verbatim IdentifierExpressionNode (IsForeignQualified); a
            // trailing '(args)' postfix becomes a CallExpressionNode (a free-function CALL),
            // a bare name stays an opaque foreign VALUE. This must precede the plain
            // identifier branch so `id ::` is captured as one foreign name rather than the
            // identifier alone (leaving a dangling '::' that ParsePrimary would reject).
            if (Check(TokenType.ScopeResolution) ||
                ((Check(TokenType.Identifier) || (!IsAtEnd() && IsSoftExpressionKeyword(Peek().Type)))
                 && PeekNext().Type == TokenType.ScopeResolution))
            {
                return ParseForeignQualifiedNameExpression();
            }

            // A built-in type keyword naming its TYPE, for a Shared member: `String.Format(...)`,
            // `Integer.Parse(s)`, `Integer.MaxValue`, `Char.IsDigit(c)`. These lex as keywords, so
            // every one of them was "Unexpected token in expression: 'String'" — while `Math.Max`,
            // an ordinary identifier, worked. Only when a `.` follows: a bare `String` is still a
            // type in a type position and nothing in an expression.
            if (!IsAtEnd() && IsBuiltInTypeKeyword(Peek().Type) && PeekNext().Type == TokenType.Dot)
            {
                var token = Advance();
                return new IdentifierExpressionNode(token.Line, token.Column) { Name = token.Lexeme };
            }

            // Identifier (soft keywords like First/Take are valid identifiers outside
            // their query-clause positions)
            if (Check(TokenType.Identifier) || (!IsAtEnd() && IsSoftExpressionKeyword(Peek().Type)))
            {
                var token = Advance();
                return new IdentifierExpressionNode(token.Line, token.Column) { Name = token.Lexeme };
            }

            // Parenthesized expression or tuple literal
            if (Match(TokenType.LeftParen))
            {
                var token = Previous();
                var firstExpr = ParseExpression();

                // Check if this is a tuple literal: (expr, expr, ...)
                if (Match(TokenType.Comma))
                {
                    var tupleNode = new TupleLiteralNode(token.Line, token.Column);
                    tupleNode.Elements.Add(firstExpr);
                    tupleNode.ElementNames.Add(null); // No name for positional element

                    do
                    {
                        tupleNode.Elements.Add(ParseExpression());
                        tupleNode.ElementNames.Add(null);
                    } while (Match(TokenType.Comma));

                    Consume(TokenType.RightParen, "Expected ')' after tuple elements");
                    return tupleNode;
                }

                Consume(TokenType.RightParen, "Expected ')' after expression");
                return firstExpr;
            }

            // Collection initializer: { 1, 2, 3 }
            if (Match(TokenType.LeftBrace))
            {
                var token = Previous();
                var node = new CollectionInitializerNode(token.Line, token.Column);

                if (!Check(TokenType.RightBrace))
                {
                    do
                    {
                        node.Elements.Add(ParseExpression());
                    } while (Match(TokenType.Comma));
                }

                Consume(TokenType.RightBrace, "Expected '}' after collection initializer");
                return node;
            }

            throw new ParseException(
                $"Unexpected token in expression: '{Peek().Lexeme}' ({Peek().Type})",
                Peek(),
                "Expected a value, variable, function call, or operator. Valid expression elements include: literals, identifiers, parentheses, or operators like +, -, *, /.");
        }

        /// <summary>The data-type keywords (the lexer's "Data Types" group).</summary>
        private static bool IsBuiltInTypeKeyword(TokenType type) => type is
            TokenType.Integer or TokenType.Long or TokenType.Single or TokenType.Double or
            TokenType.String or TokenType.Boolean or TokenType.Char or TokenType.Byte or
            TokenType.Short or TokenType.UByte or TokenType.UShort or TokenType.UInteger or
            TokenType.ULong;

        /// <summary>The brace list of `New T() { … }`, typed by T (spec §9).</summary>
        private CollectionInitializerNode ParseTypedCollectionInitializer(TypeReference elementType)
        {
            Consume(TokenType.LeftBrace, "Expected '{'");
            var token = Previous();
            var node = new CollectionInitializerNode(token.Line, token.Column) { ElementType = elementType };

            if (!Check(TokenType.RightBrace))
            {
                do
                {
                    node.Elements.Add(ParseExpression());
                } while (Match(TokenType.Comma));
            }

            Consume(TokenType.RightBrace, "Expected '}' after array initializer");
            return node;
        }

        private InterpolatedStringNode ParseInterpolatedString()
        {
            var token = Advance(); // consume the InterpolatedStringLiteral token
            var node = new InterpolatedStringNode(token.Line, token.Column);

            // The token.Value contains the raw string content like "Hello {name}, age {age}"
            string content = token.Value?.ToString() ?? "";

            // Parse the content into parts
            int i = 0;
            var currentText = new System.Text.StringBuilder();

            while (i < content.Length)
            {
                // {{ and }} are literal braces (the lexer keeps them doubled for us).
                if ((content[i] == '{' || content[i] == '}')
                    && i + 1 < content.Length && content[i + 1] == content[i])
                {
                    currentText.Append(content[i]);
                    i += 2;
                }
                else if (content[i] == '{')
                {
                    // Save any accumulated text
                    if (currentText.Length > 0)
                    {
                        node.Parts.Add(currentText.ToString());
                        currentText.Clear();
                    }

                    // Find matching closing brace
                    int braceDepth = 1;
                    int start = i + 1;
                    i++;
                    while (i < content.Length && braceDepth > 0)
                    {
                        if (content[i] == '{') braceDepth++;
                        else if (content[i] == '}') braceDepth--;
                        if (braceDepth > 0) i++;
                    }

                    // Extract the expression text
                    string exprText = content.Substring(start, i - start);
                    i++; // skip the closing brace

                    // Parse the expression
                    var exprLexer = new Lexer(exprText);
                    var exprTokens = exprLexer.Tokenize();
                    var exprParser = new Parser(exprTokens);
                    var expr = exprParser.ParseExpression();
                    node.Parts.Add(expr);
                }
                else
                {
                    currentText.Append(content[i]);
                    i++;
                }
            }

            // Add any remaining text
            if (currentText.Length > 0)
            {
                node.Parts.Add(currentText.ToString());
            }

            return node;
        }

        private LambdaExpressionNode ParseLambdaExpression(Token token, bool isFunction)
        {
            var lambda = new LambdaExpressionNode(token.Line, token.Column);
            lambda.IsFunction = isFunction;

            // Parse parameters
            Consume(TokenType.LeftParen, "Expected '(' after Function/Sub in lambda");

            if (!Check(TokenType.RightParen))
            {
                do
                {
                    var param = new ParameterNode(Peek().Line, Peek().Column);
                    param.Name = Consume(TokenType.Identifier, "Expected parameter name").Lexeme;

                    // `q() As T` / `q[] As T`, as on a named Sub's parameter.
                    TryParseArrayTypeSuffix(out var nameDimensions);

                    if (Match(TokenType.As))
                    {
                        var typeToken = Peek();
                        param.Type = ParseTypeReference();
                        if (nameDimensions != null)
                        {
                            RejectArrayOnNameAndType(param.Name, param.Type, typeToken);
                            param.Type.IsArray = true;
                            param.Type.ArrayDimensions = nameDimensions;
                        }
                    }
                    else if (nameDimensions != null)
                    {
                        throw new ParseException(
                            $"Array parameter '{param.Name}' needs its element type", Peek(),
                            $"Write '{param.Name}() As <Type>'");
                    }

                    lambda.Parameters.Add(param);
                } while (Match(TokenType.Comma));
            }

            Consume(TokenType.RightParen, "Expected ')' after lambda parameters");

            // Optional return type for Function lambdas
            if (isFunction && Match(TokenType.As))
            {
                lambda.ReturnType = ParseTypeReference(refuseSizedSuffix: false);
            }

            // Single-line vs multi-line is decided by whether a NEWLINE follows the parameter
            // list — which is what the language says — not by peeking for a statement keyword.
            //
            // ⛔ The keyword peek (Dim/If/For/…) it replaces mis-parsed two everyday shapes,
            // both MEASURED: a multi-line Sub lambda whose first statement is a call or an
            // assignment fell through to the single-line path and left its End Sub dangling;
            // and a single-line `Sub(x) total = total + x` was parsed with ParseExpression, in
            // which `=` is EQUALITY — the lambda computed a boolean, discarded it, and the
            // accumulator never changed, from a build that succeeded on every backend.
            var multiLine = Check(TokenType.Newline);
            SkipNewlines();

            if (multiLine)
            {
                // Multi-line lambda with statements
                lambda.StatementBody = new BlockNode(token.Line, token.Column);

                var endToken = isFunction ? TokenType.EndFunction : TokenType.EndSub;

                while (!Check(endToken) && !IsAtEnd())
                {
                    try
                    {
                        var stmt = ParseStatement();
                        if (stmt != null)
                        {
                            lambda.StatementBody.Statements.Add(stmt);
                        }
                        ExpectEndOfStatement(endToken);
                    }
                    catch (ParseException ex)
                    {
                        RecordError(ex.Message, ex.Token, ex.Suggestion);
                        Synchronize();
                    }
                    SkipNewlines();
                }

                Consume(endToken, $"Expected '{(isFunction ? "End Function" : "End Sub")}' to close lambda");
            }
            else if (isFunction)
            {
                // Single-line Function lambda: an expression, and its value is the result.
                lambda.Body = ParseExpression();
            }
            else
            {
                // Single-line Sub lambda: ONE statement (an assignment or a call). It has no
                // value, so there is nothing an expression could mean here.
                lambda.StatementBody = new BlockNode(token.Line, token.Column);
                var stmt = ParseStatement();
                if (stmt != null)
                {
                    lambda.StatementBody.Statements.Add(stmt);
                }
            }

            return lambda;
        }

        private LinqQueryExpressionNode ParseLinqQuery()
        {
            var token = Consume(TokenType.From, "Expected 'From'");
            var query = new LinqQueryExpressionNode(token.Line, token.Column);

            // From clause: From x In collection
            var fromClause = new FromClause { Line = token.Line, Column = token.Column };
            fromClause.VariableName = ConsumeIdentifierLike("Expected variable name").Lexeme;
            Consume(TokenType.In, "Expected 'In' after variable name");
            fromClause.Collection = ParseExpression();
            query.Clauses.Add(fromClause);

            // Parse additional clauses
            while (true)
            {
                // #224: a SECOND range variable (`From a In xs From b In ys`, `From a In xs, b In ys`) is a
                // cross join — SelectMany over a composite of both variables, which the query lowering does
                // not build. Refused by name here; without this the statement parser reported "End of
                // statement expected, found 'From'", which names nothing the user wrote wrong.
                if (Check(TokenType.From) || IsSecondRangeVariableAfterComma())
                {
                    throw new ParseException(
                        "A query with more than one range variable (a second 'From', or 'From a In xs, b In ys') " +
                        "is not supported", Peek(),
                        "Use one range variable per query, or nest a For Each loop for the cross join.");
                }

                if (Check(TokenType.Where))
                {
                    Advance();
                    var whereClause = new WhereClause { Line = Previous().Line, Column = Previous().Column };
                    whereClause.Condition = ParseExpression();
                    query.Clauses.Add(whereClause);
                }
                else if (MatchQueryKeywordPair(TokenType.OrderBy, "Order") is Token orderByToken)
                {
                    var orderByClause = new OrderByClause { Line = orderByToken.Line, Column = orderByToken.Column };
                    orderByClause.KeySelector = ParseExpression();
                    if (Match(TokenType.Descending))
                        orderByClause.Descending = true;
                    else
                        Match(TokenType.Ascending);  // Optional Ascending
                    query.Clauses.Add(orderByClause);
                }
                else if (MatchQueryKeywordPair(TokenType.GroupBy, "Group") is Token groupByToken)
                {
                    var groupByClause = new GroupByClause { Line = groupByToken.Line, Column = groupByToken.Column };
                    groupByClause.KeySelector = ParseExpression();

                    // Optional Into clause: Into g = Group
                    if (Match(TokenType.Into))
                    {
                        groupByClause.IntoVariable = Consume(TokenType.Identifier, "Expected variable name after Into").Lexeme;
                        Consume(TokenType.Assignment, "Expected '=' after Into variable");

                        // Check for "Group" keyword or expression
                        if (Check(TokenType.Identifier) && Peek().Lexeme.Equals("Group", StringComparison.OrdinalIgnoreCase))
                        {
                            Advance();
                            groupByClause.IsGroupKeyword = true;
                        }
                        else
                        {
                            groupByClause.ElementSelector = ParseExpression();
                        }
                    }
                    query.Clauses.Add(groupByClause);
                }
                else if (Check(TokenType.Join))
                {
                    Advance();
                    var joinClause = new JoinClause { Line = Previous().Line, Column = Previous().Column };
                    joinClause.VariableName = ConsumeIdentifierLike("Expected variable name").Lexeme;
                    Consume(TokenType.In, "Expected 'In' after variable name");
                    joinClause.Collection = ParseExpression();
                    Consume(TokenType.On, "Expected 'On' in join clause");
                    joinClause.OuterKeySelector = ParseExpression();
                    Consume(TokenType.Equals, "Expected 'Equals' in join clause");
                    joinClause.InnerKeySelector = ParseExpression();

                    // Optional Into for group join
                    if (Match(TokenType.Into))
                    {
                        joinClause.IntoVariable = Consume(TokenType.Identifier, "Expected variable name after Into").Lexeme;
                    }
                    query.Clauses.Add(joinClause);
                }
                else if (Check(TokenType.Aggregate))
                {
                    Advance();
                    var aggClause = new AggregateClause { Line = Previous().Line, Column = Previous().Column };
                    aggClause.VariableName = ConsumeIdentifierLike("Expected variable name").Lexeme;
                    Consume(TokenType.In, "Expected 'In' after variable name");
                    aggClause.Collection = ParseExpression();

                    if (Match(TokenType.Into))
                    {
                        aggClause.IntoVariable = Consume(TokenType.Identifier, "Expected variable name after Into").Lexeme;
                        Consume(TokenType.Assignment, "Expected '=' after Into variable");
                        aggClause.Selector = ParseExpression();
                    }
                    query.Clauses.Add(aggClause);
                }
                else if (Check(TokenType.Select))
                {
                    Advance();
                    var selectClause = new SelectClause { Line = Previous().Line, Column = Previous().Column };
                    selectClause.Selector = ParseExpression();
                    query.Clauses.Add(selectClause);
                    break;  // Select is usually the final clause
                }
                else if (Check(TokenType.Take))
                {
                    Advance();
                    var takeClause = new TakeClause { Line = Previous().Line, Column = Previous().Column };
                    takeClause.Count = ParseExpression();
                    query.Clauses.Add(takeClause);
                }
                else if (Check(TokenType.Skip))
                {
                    Advance();
                    var skipClause = new SkipClause { Line = Previous().Line, Column = Previous().Column };
                    skipClause.Count = ParseExpression();
                    query.Clauses.Add(skipClause);
                }
                else if (Check(TokenType.Distinct))
                {
                    Advance();
                    var distinctClause = new DistinctClause { Line = Previous().Line, Column = Previous().Column };
                    query.Clauses.Add(distinctClause);
                }
                else if (Check(TokenType.Let))
                {
                    Advance();
                    var letClause = new LetClause { Line = Previous().Line, Column = Previous().Column };
                    letClause.VariableName = Consume(TokenType.Identifier, "Expected variable name after Let").Lexeme;
                    Consume(TokenType.Assignment, "Expected '=' after variable name");
                    letClause.Value = ParseExpression();
                    query.Clauses.Add(letClause);
                }
                else
                {
                    break;  // No more clauses
                }
            }

            return query;
        }

        /// <summary>
        /// #224: a two-word query keyword (<c>Order By</c>, <c>Group By</c>), consumed and its FIRST
        /// token returned, or null. The lexer forms multi-word keywords only after <c>End</c>, so these
        /// arrive as two identifiers; they are recognised here, inside a query only, which keeps
        /// <c>Order</c> and <c>Group</c> ordinary names everywhere else. The single-token spelling is
        /// still accepted for a lexer that does produce it.
        /// </summary>
        private Token MatchQueryKeywordPair(TokenType singleToken, string firstWord)
        {
            if (Check(singleToken)) return Advance();

            if (Check(TokenType.Identifier)
                && Peek().Lexeme.Equals(firstWord, StringComparison.OrdinalIgnoreCase)
                && PeekNext().Type == TokenType.Identifier
                && PeekNext().Lexeme.Equals("By", StringComparison.OrdinalIgnoreCase))
            {
                var first = Advance();
                Advance();   // By
                return first;
            }

            return null;
        }

        /// <summary>#224: <c>, b In</c> directly after a <c>From</c> collection — a second range variable.</summary>
        private bool IsSecondRangeVariableAfterComma() =>
            Check(TokenType.Comma)
            && _current + 2 < _tokens.Count
            && (_tokens[_current + 1].Type == TokenType.Identifier || IsSoftNameKeyword(_tokens[_current + 1].Type))
            && _tokens[_current + 2].Type == TokenType.In;

        // ====================================================================
        // Utility Methods
        // ====================================================================

        private bool IsKeywordUsableAsMemberName(TokenType type)
        {
            // Keywords that can be used as member names after a dot
            // Only include tokens that actually exist in TokenType
            return type == TokenType.Property ||
                   type == TokenType.Type ||
                   type == TokenType.ReadOnly ||
                   type == TokenType.Select ||
                   type == TokenType.New ||
                   type == TokenType.Get ||
                   type == TokenType.Set ||
                   type == TokenType.Me ||
                   type == TokenType.Len ||
                   type == TokenType.String ||
                   type == TokenType.Integer ||
                   type == TokenType.Double ||
                   type == TokenType.Boolean ||
                   IsSoftNameKeyword(type);
        }

        /// <summary>
        /// LINQ query-operator keywords are contextual: they only have meaning inside a
        /// query expression, so they are valid as declaration and member names
        /// (Public First As T, Function Where(...), obj.Take, ...).
        /// </summary>
        private static bool IsSoftNameKeyword(TokenType type) =>
            type == TokenType.Where || type == TokenType.Ascending || type == TokenType.Descending ||
            type == TokenType.Equals || type == TokenType.Into || type == TokenType.Let ||
            type == TokenType.Aggregate || type == TokenType.Take || type == TokenType.Skip ||
            type == TokenType.Distinct || type == TokenType.Any || type == TokenType.All ||
            type == TokenType.First || type == TokenType.Last || type == TokenType.From ||
            type == TokenType.Join || type == TokenType.On;

        /// <summary>
        /// Subset of soft keywords safe at expression-head position. Excludes tokens that
        /// begin query expressions (From, Aggregate) or introduce clauses the query parser
        /// consumes at expression boundaries (Let, Join, On).
        /// </summary>
        private static bool IsSoftExpressionKeyword(TokenType type) =>
            type == TokenType.Where || type == TokenType.Ascending || type == TokenType.Descending ||
            type == TokenType.Take || type == TokenType.Skip || type == TokenType.Distinct ||
            type == TokenType.Any || type == TokenType.All || type == TokenType.First ||
            type == TokenType.Last || type == TokenType.Into || type == TokenType.Equals;

        private bool CheckIdentifierLike() =>
            !IsAtEnd() && (Check(TokenType.Identifier) || IsSoftNameKeyword(Peek().Type));

        private Token ConsumeMemberName(string message)
        {
            if (!IsAtEnd() && IsKeywordUsableAsMemberName(Peek().Type)) return Advance();
            return Consume(TokenType.Identifier, message);
        }

        private Token ConsumeIdentifierLike(string message)
        {
            if (CheckIdentifierLike()) return Advance();
            return Consume(TokenType.Identifier, message);
        }

        /// <summary>
        /// Consume one segment of a foreign ::-qualified (C++) type name. C++ identifiers
        /// are unrelated to BasicLang keywords, so ANY word-like token is accepted verbatim
        /// via its .Lexeme — an identifier OR a keyword whose spelling happens to collide
        /// (iterator, First, Where, string, ...). Punctuation, operators, and literals are
        /// rejected (their lexemes don't start with a letter/underscore) so we never swallow
        /// '(', '::', '.', '&lt;', etc. Without this, a keyword-spelled segment threw a
        /// ParseException that ParseBlock caught and Synchronize()'d, silently dropping the
        /// whole statement.
        /// </summary>
        private Token ConsumeForeignNameSegment(string message)
        {
            var lexeme = Peek().Lexeme;
            if (!IsAtEnd() && !string.IsNullOrEmpty(lexeme) &&
                (char.IsLetter(lexeme[0]) || lexeme[0] == '_'))
            {
                return Advance();
            }
            // Fall back to the standard identifier error for a genuinely bad token.
            return Consume(TokenType.Identifier, message);
        }

        /// <summary>
        /// Parse a ::-qualified foreign C++ name in EXPRESSION position, returning it as an
        /// IdentifierExpressionNode carrying the verbatim '::'-joined string with
        /// <see cref="IdentifierExpressionNode.IsForeignQualified"/> set. Handles a LEADING '::'
        /// (global scope: <c>::name</c>) and identifier chains (<c>a::b::c</c>). Each segment is
        /// consumed via <see cref="ConsumeForeignNameSegment"/> so keyword-spelled C++ names
        /// (<c>std::string</c>, <c>ns::First</c>) pass through verbatim. A trailing '(args)' is
        /// later turned into a CallExpressionNode by ParsePostfix (a free-function CALL); a bare
        /// name is an opaque foreign VALUE (a global variable / constant read). This mirrors the
        /// '::' stitch loop in ParseType so the type and expression sides stay in lock-step.
        /// </summary>
        private ExpressionNode ParseForeignQualifiedNameExpression()
        {
            var start = Peek();
            var sb = new System.Text.StringBuilder();
            if (Match(TokenType.ScopeResolution))
            {
                // Leading '::' — a global-scope-qualified name.
                sb.Append("::");
                sb.Append(ConsumeForeignNameSegment("Expected name after '::'").Lexeme);
            }
            else
            {
                // First segment is an identifier or a keyword-spelled soft keyword.
                sb.Append(Advance().Lexeme);
            }
            while (Match(TokenType.ScopeResolution))
            {
                sb.Append("::");
                sb.Append(ConsumeForeignNameSegment("Expected name after '::'").Lexeme);
            }
            return new IdentifierExpressionNode(start.Line, start.Column)
            {
                Name = sb.ToString(),
                IsForeignQualified = true
            };
        }

        private bool Check(TokenType type)
        {
            if (IsAtEnd()) return false;
            return Peek().Type == type;
        }

        private bool Match(params TokenType[] types)
        {
            foreach (var type in types)
            {
                if (Check(type))
                {
                    Advance();
                    return true;
                }
            }
            return false;
        }

        private Token Advance()
        {
            if (!IsAtEnd()) _current++;
            return Previous();
        }

        private Token Peek()
        {
            return _tokens[_current];
        }

        private Token PeekNext()
        {
            if (_current + 1 >= _tokens.Count) return _tokens[_current];
            return _tokens[_current + 1];
        }

        private Token Previous()
        {
            return _tokens[_current - 1];
        }

        private bool IsAtEnd()
        {
            return _current >= _tokens.Count || Peek().Type == TokenType.EOF;
        }

        private Token Consume(TokenType type, string message)
        {
            if (Check(type)) return Advance();

            // Generate suggestion based on expected token type
            string suggestion = GetSuggestionForExpectedToken(type);

            // A ')' or ']' expected where the next token instead STARTS a new
            // expression almost always means a separator (comma) was omitted between
            // list items — e.g. Foo(1, 2 3). That is a far more useful hint than the
            // generic "did you forget a closing parenthesis".
            if ((type == TokenType.RightParen || type == TokenType.RightBracket)
                && CanStartExpression(Peek()))
            {
                suggestion = "Did you forget a comma ',' between items?";
            }

            string errorMsg = message + $" but found {Peek().Type}";

            throw new ParseException(errorMsg, Peek(), suggestion);
        }

        /// <summary>
        /// True when the token can BEGIN an expression. Used to tell a missing
        /// separator (comma) apart from a genuinely missing ')'/']' in list contexts.
        /// Deliberately excludes prefix operators (-, Not) and '(' whose presence after
        /// a complete expression is ambiguous, to avoid a misleading comma suggestion.
        /// </summary>
        private bool CanStartExpression(Token token)
        {
            switch (token.Type)
            {
                case TokenType.IntegerLiteral:
                case TokenType.LongLiteral:
                case TokenType.SingleLiteral:
                case TokenType.DoubleLiteral:
                case TokenType.StringLiteral:
                case TokenType.InterpolatedStringLiteral:
                case TokenType.CharLiteral:
                case TokenType.BooleanLiteral:
                case TokenType.Nothing:
                case TokenType.Identifier:
                case TokenType.New:
                case TokenType.Me:
                case TokenType.MyBase:
                case TokenType.AddressOf:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Get a helpful suggestion based on the expected token type
        /// </summary>
        private string GetSuggestionForExpectedToken(TokenType expected)
        {
            switch (expected)
            {
                case TokenType.Then:
                    return "Did you forget 'Then' after the If condition?";
                case TokenType.EndIf:
                    return "Make sure your If statement is properly closed with 'End If'.";
                case TokenType.EndFunction:
                    return "Make sure your Function is properly closed with 'End Function'.";
                case TokenType.EndSub:
                    return "Make sure your Sub is properly closed with 'End Sub'.";
                case TokenType.EndClass:
                    return "Make sure your Class is properly closed with 'End Class'.";
                case TokenType.EndNamespace:
                    return "Make sure your Namespace is properly closed with 'End Namespace'.";
                case TokenType.EndModule:
                    return "Make sure your Module is properly closed with 'End Module'.";
                case TokenType.EndSelect:
                    return "Make sure your Select statement is properly closed with 'End Select'.";
                case TokenType.Wend:
                    return "Make sure your While loop is properly closed with 'Wend'.";
                case TokenType.Loop:
                    return "Make sure your Do loop is properly closed with 'Loop'.";
                case TokenType.Next:
                    return "Make sure your For loop is properly closed with 'Next'.";
                case TokenType.RightParen:
                    return "Did you forget a closing parenthesis ')'?";
                case TokenType.LeftParen:
                    return "Did you forget an opening parenthesis '('?";
                case TokenType.RightBracket:
                    return "Did you forget a closing bracket ']'?";
                case TokenType.LeftBracket:
                    return "Did you forget an opening bracket '['?";
                case TokenType.Identifier:
                    return "Expected an identifier (variable or function name).";
                case TokenType.Assignment:
                    return "Did you forget the assignment operator '='?";
                case TokenType.As:
                    return "Did you forget 'As' for type declaration?";
                case TokenType.Comma:
                    return "Multiple items should be separated by commas.";
                default:
                    return null;
            }
        }

        /// <summary>
        /// Between statements: newlines and <c>:</c> separators. <c>:</c> joins statements on one
        /// line, as in VB — the lexer has always produced it, but no statement loop consumed it,
        /// so <c>a() : b()</c> failed with "Unexpected token in expression: ':'".
        /// </summary>
        private void SkipStatementSeparators()
        {
            while ((Check(TokenType.Newline) || Check(TokenType.Colon)) && !IsAtEnd())
            {
                Advance();
            }
        }

        private void SkipNewlines()
        {
            while (Check(TokenType.Newline) && !IsAtEnd())
            {
                Advance();
            }
        }

        /// <summary>
        /// VB's BC30205, "End of statement expected": after a statement in a block, the line must
        /// end — a newline, end of file, one of the block's own terminators, or a <c>:</c>
        /// separator (consumed here, so the next statement on the line parses normally).
        ///
        /// <para>⛔ The block loops used to go straight on to the next statement, so anything left
        /// on the line after a complete statement was parsed as ANOTHER statement and a bare
        /// expression there was silently dropped. MEASURED on master e7df955, every one compiling
        /// clean on every backend: <c>Dim x As Integer = 1 y</c> (x = 1), <c>y = 1 2</c>,
        /// <c>Console.WriteLine(y) 7</c>, <c>If y &gt; 1 Then y = 2 y</c>, <c>y += 1 y</c>. It
        /// is also what hid <c>1E40</c> lexing as <c>1</c> then <c>E40</c> (x = 1).</para>
        /// </summary>
        private void ExpectEndOfStatement(params TokenType[] endTokens)
        {
            if (IsAtEnd() || Check(TokenType.Newline)) return;
            if (Check(TokenType.Colon)) { Advance(); return; }
            // A statement whose parser already consumed the line end (block statements do).
            if (_current > 0 && Previous().Type == TokenType.Newline) return;
            if (endTokens.Any(t => Check(t))) return;

            throw new ParseException(
                $"End of statement expected, found '{Peek().Lexeme}'", Peek(),
                "Each statement must end at the end of its line (or at a ':' separator).");
        }

        private void ConsumeNewlines()
        {
            if (!Check(TokenType.Newline) && !IsAtEnd())
            {
                // Optional newline consumption
                return;
            }

            while (Check(TokenType.Newline))
            {
                Advance();
            }
        }

        // ====================================================================
        // Error Recovery
        // ====================================================================

        /// <summary>
        /// Record a parsing error with context information
        /// </summary>
        private void RecordError(string message, Token token, string suggestion = null)
        {
            if (_errors.Count >= MaxErrors)
            {
                throw new TooManyErrorsException($"Too many parse errors (>{MaxErrors}). Aborting.", _errors);
            }

            if (_panicMode)
            {
                // Skip recording multiple errors while in panic mode
                return;
            }

            string contextInfo = _context.Count > 0 ? $" in {string.Join(" -> ", _context.Reverse())}" : "";
            var error = new ParseError(message, token, contextInfo, suggestion);
            _errors.Add(error);

            _panicMode = true;
        }

        /// <summary>
        /// Synchronize the parser to a known recovery point after an error
        /// </summary>
        private void Synchronize()
        {
            _panicMode = false;

            // Always advance at least one token to avoid infinite loops
            if (!IsAtEnd())
            {
                Advance();
            }

            // Skip tokens until we find a synchronization point
            while (!IsAtEnd())
            {
                // After a newline, we might be at the start of a new statement
                if (Previous().Type == TokenType.Newline)
                {
                    return;
                }

                // These tokens typically start new declarations or statements
                switch (Peek().Type)
                {
                    // Top-level synchronization points
                    case TokenType.Namespace:
                    case TokenType.Module:
                    case TokenType.Class:
                    case TokenType.Interface:
                    case TokenType.Enum:
                    case TokenType.Type:
                    case TokenType.Structure:
                    case TokenType.Function:
                    case TokenType.Sub:
                    case TokenType.Dim:
                    case TokenType.Const:
                    case TokenType.Auto:

                    // Statement synchronization points
                    case TokenType.If:
                    case TokenType.For:
                    case TokenType.While:
                    case TokenType.Do:
                    case TokenType.Select:
                    case TokenType.Try:
                    case TokenType.With:
                    case TokenType.Return:
                    case TokenType.Exit:
                    case TokenType.Continue:
                    case TokenType.Throw:

                    // End tokens (block terminators)
                    case TokenType.EndIf:
                    case TokenType.EndFunction:
                    case TokenType.EndSub:
                    case TokenType.EndClass:
                    case TokenType.EndModule:
                    case TokenType.EndNamespace:
                    case TokenType.EndSelect:
                    case TokenType.Wend:
                    case TokenType.EndStructure:
                    case TokenType.EndInterface:
                    case TokenType.EndEnum:
                    case TokenType.Loop:
                    case TokenType.Next:
                    case TokenType.Else:
                    case TokenType.ElseIf:
                    case TokenType.Case:
                    case TokenType.Catch:
                    case TokenType.Finally:
                        return;
                }

                Advance();
            }
        }
    }

    /// <summary>
    /// Exception thrown during parsing
    /// </summary>
    public class ParseException : Exception
    {
        public Token Token { get; }
        public string Suggestion { get; }

        public ParseException(string message, Token token, string suggestion = null) : base(message)
        {
            Token = token;
            Suggestion = suggestion;
        }

        public override string ToString()
        {
            string result = $"Parse error at line {Token.Line}, column {Token.Column}: {Message}";
            if (!string.IsNullOrEmpty(Suggestion))
            {
                result += $"\n  Suggestion: {Suggestion}";
            }
            return result;
        }
    }

    /// <summary>
    /// Represents a parsing error with context information
    /// </summary>
    public class ParseError
    {
        public string Message { get; }
        public Token Token { get; }
        public string Context { get; }
        public string Suggestion { get; }

        public ParseError(string message, Token token, string context = null, string suggestion = null)
        {
            Message = message;
            Token = token;
            Context = context;
            Suggestion = suggestion;
        }

        public override string ToString()
        {
            string result = $"Error at line {Token.Line}, column {Token.Column}{Context}: {Message}";
            if (!string.IsNullOrEmpty(Suggestion))
            {
                result += $"\n  Suggestion: {Suggestion}";
            }
            return result;
        }
    }

    /// <summary>
    /// Exception thrown when too many errors are encountered
    /// </summary>
    public class TooManyErrorsException : Exception
    {
        public List<ParseError> CollectedErrors { get; }

        public TooManyErrorsException(string message, List<ParseError> errors = null) : base(message)
        {
            CollectedErrors = errors ?? new List<ParseError>();
        }
    }
}