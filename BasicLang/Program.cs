using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BasicLang.Compiler;
using BasicLang.Compiler.AST;
using BasicLang.Compiler.CodeGen;
using BasicLang.Compiler.CodeGen.CSharp;
using BasicLang.Compiler.CodeGen.CPlusPlus;
using BasicLang.Compiler.CodeGen.JavaScript;
using BasicLang.Compiler.CodeGen.LLVM;
using BasicLang.Compiler.CodeGen.MSIL;
using BasicLang.Compiler.IR;
using BasicLang.Compiler.IR.Optimization;
using BasicLang.Compiler.LSP;
using BasicLang.Compiler.ProjectSystem;
using BasicLang.Compiler.Repl;
using BasicLang.Compiler.SemanticAnalysis;
using BasicLang.Compiler.StdLib;
using BasicLang.Debugger;

namespace BasicLang.Compiler.Driver
{
    /// <summary>
    /// Main entry point for the BasicLang compiler
    /// </summary>
    class Program
    {
        // 'internal' (rather than the default private) so the test suite can drive
        // the CLI entry point directly; C# permits an internal Main entry point.
        internal static async Task<int> Main(string[] args)
        {
            // Check for LSP mode
            if (args.Contains("--lsp") || args.Contains("--language-server"))
            {
                if (args.Contains("--lsp-simple"))
                {
                    // Fallback: minimal server (completion/hover/definition/diagnostics)
                    var simpleServer = new SimpleLspServer(Console.OpenStandardInput(), Console.OpenStandardOutput());
                    await simpleServer.RunAsync();
                }
                else
                {
                    // Full OmniSharp-based server with all handlers (references,
                    // rename, semantic tokens, inlay hints, code lens, formatting, ...)
                    var server = new BasicLang.Compiler.LSP.BasicLangLanguageServer();
                    await server.RunAsync();
                }
                return 0;
            }

            // Check for Debug Adapter mode
            if (args.Contains("--debug-adapter") || args.Contains("--dap"))
            {
                // Use .NET debug adapter for compiled .exe debugging
                // Falls back to interpreter-based DebugSession if --dap-legacy is specified
                if (args.Contains("--dap-legacy"))
                {
                    var debugSession = new DebugSession(Console.OpenStandardInput(), Console.OpenStandardOutput());
                    await debugSession.RunAsync();
                }
                else
                {
                    var netAdapter = new NetDebugAdapter(Console.OpenStandardInput(), Console.OpenStandardOutput());
                    await netAdapter.RunAsync();
                }
                return 0;
            }

            // Check for REPL mode
            if (args.Contains("--repl") || args.Contains("-i") || args.Contains("--interactive"))
            {
                var repl = new REPL();
                repl.Run();
                return 0;
            }

            // Check for help
            if (args.Contains("--help") || args.Contains("-h"))
            {
                PrintUsage();
                return 0;
            }

            // Check for version
            if (args.Contains("--version") || args.Contains("-v"))
            {
                PrintVersion();
                return 0;
            }

            // Handle subcommands
            if (args.Length > 0)
            {
                var command = args[0].ToLowerInvariant();
                var subArgs = args.Skip(1).ToArray();

                switch (command)
                {
                    case "new":
                        HandleNewCommand(subArgs);
                        return 0;

                    case "restore":
                        await HandleRestoreCommand(subArgs);
                        return 0;

                    case "add":
                        await HandleAddCommand(subArgs);
                        return 0;

                    case "remove":
                        HandleRemoveCommand(subArgs);
                        return 0;

                    case "build":
                        try
                        {
                            return await HandleBuildCommand(subArgs);
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine($"Build failed: {ex.Message}");
                            return 1;
                        }

                    case "component":
                        try
                        {
                            return HandleComponentCommand(subArgs);
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine($"Component command failed: {ex.Message}");
                            return 1;
                        }

                    case "run":
                        try
                        {
                            return await HandleRunCommand(subArgs);
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine($"Run failed: {ex.Message}");
                            return 1;
                        }

                    // ⛔ Shaped like `build`, NOT like the six arms above. `new`, `restore`, `add`,
                    // `remove`, `list` and `search` all `return 0` unconditionally, discarding
                    // whatever their handler decided. A `design --check` that always exited 0 would
                    // be useless in CI — which is the only place anyone would run it.
                    case "design":
                        try
                        {
                            return HandleDesignCommand(subArgs);
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine($"design failed: {ex.Message}");
                            return 2;
                        }

                    case "list":
                        HandleListCommand(subArgs);
                        return 0;

                    case "search":
                        await HandleSearchCommand(subArgs);
                        return 0;
                }
            }

            // Check for parser tests
            if (args.Contains("--parser-tests"))
            {
                BasicLang.Test.ParserTests.Run();
                return 0;
            }

            // Check for file argument (compile a file). ModuleResolver.IsSourceFile
            // is the single source of truth for compilable source extensions
            // (.bas/.bl/.basic/.mod/.cls/.class) — routing through it keeps the CLI
            // in sync so class files (.cls/.class) are no longer silently ignored.
            // .blproj is a project file, not a source file, so it is checked separately.
            // ⛔ A form document is deliberately NOT in ModuleResolver's list (it must never be
            // lexed or importable), so it must be admitted here explicitly or the CLI never routes
            // it at all — it falls through to "unrecognized argument" and exits 2, which reads as a
            // typo rather than as "that is not a program". Same reason .blproj is checked separately.
            var fileArgs = args.Where(a => !a.StartsWith("-") &&
                (ModuleResolver.IsSourceFile(a) || a.EndsWith(".blproj") || BasicCompiler.IsFormDocument(a)))
                .ToList();

            // ⛔ EXTRA SOURCE FILES ARE REFUSED, not ignored. This used to be FirstOrDefault, so
            // `basiclang Program.bas MainForm.bas --target=csharp` compiled ONLY Program.bas,
            // printed "Compilation successful!" and "Files compiled: 1", and exited 0 — while the
            // emitted C# referenced a class that had never been compiled and failed at csc with
            // "The type or namespace name 'MainForm' could not be found". Measured 2026-09-13 on
            // the shipped VSIX WinForms template, which is exactly two files.
            //
            // Single-file compilation is the documented contract (CLAUDE.md: "CLI compile a
            // file"); multi-file is what a project is for, and the resolver only ever sees the
            // files a project lists. So the fix is to say so rather than to silently widen either
            // one.
            if (fileArgs.Count > 1)
            {
                Console.Error.WriteLine(
                    $"error: {fileArgs.Count} source files were given, but compiling a file directly " +
                    "takes exactly one — the others would be silently ignored. Put them in a " +
                    ".blproj and build that instead:");
                Console.Error.WriteLine("  basiclang build MyProject.blproj");
                return 2;
            }

            var fileArg = fileArgs.FirstOrDefault();

            if (fileArg != null)
            {
                try
                {
                    if (fileArg.EndsWith(".blproj"))
                    {
                        return await HandleBuildCommand(new[] { fileArg });
                    }

                    // A form document rides in a project as a <Compile> item but is XML, not a
                    // program. Refused HERE as well as in CompileFile: this is the message a user
                    // actually sees, and CompileFile's copy guards the other callers
                    // (Debugger/DebugSession, the IDE's build service).
                    if (BasicCompiler.IsFormDocument(fileArg))
                    {
                        Console.Error.WriteLine(
                            $"BL8001: '{Path.GetFileName(fileArg)}' is a form document, not a program — " +
                            "it describes a form the designer owns. Build the project instead.");
                        return 1;
                    }

                    // A .bli is resolvable (so a project may include it) but is declarations,
                    // not a program — `BasicLang.exe dom-core.bli` must not "compile" it.
                    if (BasicCompiler.IsDeclarationFile(fileArg))
                    {
                        Console.Error.WriteLine($"Error: '{fileArg}' is a declaration file (.bli), not a program. Compile the .bas that uses it; a .bli in the same project is picked up automatically.");
                        return 1;
                    }

                    return CompileFile(fileArg, args);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"Compilation failed: {ex.Message}");
                    return 1;
                }
            }

            // A positional argument we couldn't interpret as a subcommand or a
            // compilable file/project is almost always a user mistake (typo'd
            // extension, wrong command). Report it and show usage instead of
            // silently running the demo pipeline — that "success with the wrong
            // action" behaviour was confusing (e.g. `BasicLang.exe Thing.cls`
            // used to land here before .cls was recognised).
            var unrecognizedArg = args.FirstOrDefault(a => !a.StartsWith("-"));
            if (unrecognizedArg != null)
            {
                Console.Error.WriteLine($"Error: unrecognized argument '{unrecognizedArg}' (not a command, compilable file, or option).");
                Console.Error.WriteLine();
                PrintUsage();
                return 2;
            }

            // No positional arguments at all: run the multi-target transpiler showcase.
            Console.WriteLine("=".PadRight(70, '='));
            Console.WriteLine("BasicLang Multi-Target Transpiler - Complete Pipeline Demo");
            Console.WriteLine("=".PadRight(70, '='));
            Console.WriteLine();

            // Run all demos
            DemoSimpleFunction();
            DemoFibonacci();
            DemoLoops();
            DemoArrays();
            DemoCompleteProgram();
            DemoStringOperations();
            DemoMathOperations();
            DemoTypeConversion();
            DemoArrayBoundsAndConcat();
            DemoSelectCase();
            DemoExitStatements();
            DemoDoLoopVariations();
            DemoRandomNumbers();
            DemoCppBackend();
            DemoLLVMBackend();
            DemoMSILBackend();
            DemoStdLibAbstraction();
            DemoPlatformExterns();
            DemoOOPFeatures();
            DemoAdvancedFeatures();
            DemoAsyncAndIterators();
            DemoOperatorOverloading();
            DemoInterfacesEnumsDelegates();
            DemoEvents();
            DemoExtensionMethods();
            DemoLinqQueries();
            DemoPatternMatching();
            DemoOptionalAndParamArray();

            Console.WriteLine();
            Console.WriteLine("Demo complete! Check the generated files in GeneratedCode folder.");
            return 0;
        }

        static void PrintVersion()
        {
            Console.WriteLine("BasicLang Compiler v1.0.0");
            Console.WriteLine("Target Framework: .NET 8.0");
            Console.WriteLine("Supported Backends: C#, C++, LLVM, MSIL");
            Console.WriteLine();
            Console.WriteLine("Copyright (c) 2025 BasicLang Project");
        }

        static void PrintUsage()
        {
            Console.WriteLine("BasicLang Compiler v1.0.0");
            Console.WriteLine("=========================");
            Console.WriteLine();
            Console.WriteLine("Usage: basiclang [command] [options]");
            Console.WriteLine();
            Console.WriteLine("Commands:");
            Console.WriteLine("  new <template>    Create a new project from a template");
            Console.WriteLine("  build             Build a project");
            Console.WriteLine("  run               Build and run a project");
            Console.WriteLine("  restore           Restore NuGet packages");
            Console.WriteLine("  add package <id>  Add a NuGet package to the project");
            Console.WriteLine("  remove package    Remove a NuGet package");
            Console.WriteLine("  list packages     List installed packages");
            Console.WriteLine("  search <query>    Search for NuGet packages");
            Console.WriteLine("  design --check    Check what the form designer reads from a file");
            Console.WriteLine("  design --retarget Convert a form to the other target, into --out <dir>");
            Console.WriteLine();
            Console.WriteLine("Options:");
            Console.WriteLine("  --repl, -i        Start interactive REPL");
            Console.WriteLine("  --lsp             Start Language Server Protocol mode");
            Console.WriteLine("  --debug-adapter   Start Debug Adapter Protocol mode");
            Console.WriteLine("  --help, -h        Show this help message");
            Console.WriteLine("  --version, -v     Show version information");
            Console.WriteLine("  --target=X        Target backend (csharp, cpp, javascript, llvm, msil, il2cpp)");
            Console.WriteLine("  --output=FILE     Output file path");
            Console.WriteLine("  --optimize        Enable aggressive optimizations");
            Console.WriteLine("  --search-path=DIR Add module search path");
            Console.WriteLine("  --show-generated  Show generated code (useful for debugging)");
            Console.WriteLine();
            Console.WriteLine("Examples:");
            Console.WriteLine("  basiclang new console -n MyApp         Create new console app");
            Console.WriteLine("  basiclang build                        Build current project");
            Console.WriteLine("  basiclang run                          Build and run project");
            Console.WriteLine("  basiclang add package Newtonsoft.Json  Add a package");
            Console.WriteLine("  basiclang restore                      Restore all packages");
            Console.WriteLine("  basiclang design --check MainForm.bas  Check a form for design issues");
            Console.WriteLine("  basiclang design --retarget MainForm.blform --out web   Make the web version of a form");
            Console.WriteLine("  basiclang --repl                       Start interactive mode");
            Console.WriteLine("  basiclang program.bas                  Compile a source file");
        }

        // ====================================================================
        // Command Handlers
        // ====================================================================

        /// <summary>
        /// <c>basiclang design --check &lt;files…&gt;</c> — validates what the form designer would
        /// read from each file, without opening an IDE.
        ///
        /// <para>Exit codes: <b>0</b> clean, warnings included; <b>1</b> when any error-severity
        /// finding was reported; <b>2</b> for an argument error. Warnings do not fail the build,
        /// because an unsupported control type is information, not breakage.</para>
        ///
        /// <para>⛔ Every flag here must avoid the names sniffed BEFORE the verb switch ever runs:
        /// <c>--lsp</c>, <c>--language-server</c>, <c>--debug-adapter</c>, <c>--dap</c>,
        /// <c>--repl</c>, <c>-i</c>, <c>--interactive</c>, <c>--help</c>, <c>-h</c>,
        /// <c>--version</c>, <c>-v</c>. Those checks are <c>args.Contains</c> over the WHOLE
        /// command line, so <c>design --check foo.bas -i</c> starts the REPL and never reaches this
        /// method. <c>--check</c> is safe; adding a <c>-v</c> "verbose" would not be.</para>
        /// </summary>
        static int HandleDesignCommand(string[] args)
        {
            var check = false;
            var retarget = false;
            var convert = false;
            string? outDir = null;
            var paths = new List<string>();

            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--check":
                        check = true;
                        break;

                    case "--retarget":
                        retarget = true;
                        break;

                    case "--convert":
                        convert = true;
                        break;

                    case "--out":
                        if (i + 1 >= args.Length)
                        {
                            Console.Error.WriteLine("design --retarget: --out needs a directory.");
                            return 2;
                        }

                        outDir = args[++i];
                        break;

                    default:
                        // ⚠ Reject an unrecognised flag rather than dropping it. Silently ignoring one
                        // means `design --chek file.bas` runs as if the typo were not there — and since
                        // the verb's whole job is to report, a run that quietly did something else is
                        // worse than no run.
                        if (args[i].StartsWith("-", StringComparison.Ordinal))
                        {
                            Console.Error.WriteLine($"design: unknown option '{args[i]}'.");
                            PrintDesignUsage();
                            return 2;
                        }

                        paths.Add(args[i]);
                        break;
                }
            }

            // Exactly one verb.
            var verbs = (check ? 1 : 0) + (retarget ? 1 : 0) + (convert ? 1 : 0);
            if (verbs != 1)
            {
                PrintDesignUsage();
                return 2;
            }

            if (check) return DesignCheck(paths, outDir);
            if (retarget) return DesignRetarget(paths, outDir);
            return DesignConvert(paths);
        }

        static void PrintDesignUsage()
        {
            Console.Error.WriteLine("Usage: basiclang design --check <file.bas> [more files...]");
            Console.Error.WriteLine("       basiclang design --retarget <form.blform|form.blwebform> --out <directory>");
        }

        static int DesignCheck(List<string> paths, string? outDir)
        {
            if (outDir != null)
            {
                Console.Error.WriteLine("design --check: --out is a --retarget option.");
                return 2;
            }

            if (paths.Count == 0)
            {
                Console.Error.WriteLine("design --check: no input files.");
                return 2;
            }

            var findings = new List<BasicLang.Forms.DesignDiagnostic>();
            foreach (var path in paths)
            {
                if (!File.Exists(path))
                {
                    Console.Error.WriteLine($"design --check: file not found: {path}");
                    return 2;
                }

                findings.AddRange(BasicLang.Forms.DesignCheck.CheckFile(path));
            }

            // ⛔ ALL findings go to stdout, errors included — deliberately NOT the warnings-to-stdout
            // / errors-to-stderr split the native build route uses. There, the split exists because
            // the caller treats stderr as failure. Here the EXIT CODE carries that signal, and the
            // findings are this verb's output rather than its errors: a CI step that captures only
            // stdout must still see every line it is meant to act on. stderr is left for tool-level
            // failures — bad arguments, an unreadable file — which are exit 2, not findings.
            foreach (var finding in findings)
            {
                Console.WriteLine(finding.Format());
            }

            var errors = findings.Count(f => !f.IsWarning);
            var warnings = findings.Count - errors;
            Console.WriteLine($"design --check: {paths.Count} file(s), {errors} error(s), {warnings} warning(s).");

            return errors > 0 ? 1 : 0;
        }

        /// <summary>
        /// <c>basiclang design --retarget &lt;form&gt; --out &lt;directory&gt;</c> — converts a form
        /// document to the other format (Task 21) and writes the document plus a fresh code-behind
        /// into <c>--out</c>.
        ///
        /// <para>Exit codes as <c>--check</c>: <b>0</b> written, with every loss listed on stdout;
        /// <b>1</b> the source was refused by the reader or by <c>FormRetarget.Refusals</c>, nothing
        /// written; <b>2</b> an argument
        /// error — including a destination file that already exists, which is never overwritten.</para>
        ///
        /// <para>⛔ <c>--out</c> is required. A form's document and code-behind pair by BASE NAME in
        /// one directory (<c>FormCodeBehind.PathFor</c>), so <c>LoginForm.blwebform</c> written
        /// beside <c>LoginForm.blform</c> would pair with the WinForms class already there — and the
        /// designer's next save would write web regions into it. The pair needs its own directory,
        /// and the verb refuses to guess one.</para>
        /// </summary>
        static int DesignRetarget(List<string> paths, string? outDir)
        {
            if (paths.Count != 1)
            {
                Console.Error.WriteLine("design --retarget: exactly one form document (.blform or .blwebform) is required.");
                return 2;
            }

            var source = paths[0];
            if (!File.Exists(source))
            {
                Console.Error.WriteLine($"design --retarget: file not found: {source}");
                return 2;
            }

            var from = BasicLang.Forms.Serialization.FormDocumentReader.TargetOfExtension(source);
            if (from == null)
            {
                Console.Error.WriteLine(
                    $"design --retarget: '{Path.GetFileName(source)}' is not a form document — " +
                    "expected a .blform or a .blwebform.");
                return 2;
            }

            if (outDir == null)
            {
                Console.Error.WriteLine(
                    "design --retarget: --out <directory> is required. A form's document and code-behind " +
                    "pair by base name in one directory, so the retargeted pair cannot be written beside " +
                    "the source — it would pair with the source's own .bas.");
                return 2;
            }

            var to = from == BasicLang.Forms.FormTarget.Web
                ? BasicLang.Forms.FormTarget.WinForms
                : BasicLang.Forms.FormTarget.Web;

            var file = BasicLang.Forms.Serialization.FormDocumentReader.Read(source, File.ReadAllText(source));
            if (file.IsRefused)
            {
                // The reader's refusal IS the finding, on stdout like every other. A document the
                // designer will not open must not become a second one it will not open either.
                foreach (var finding in file.Diagnostics)
                {
                    Console.WriteLine(finding.Format());
                }

                Console.WriteLine($"design --retarget: '{Path.GetFileName(source)}' was refused; nothing was written.");
                return 1;
            }

            // A document the reader accepts can still be one the DESTINATION's region writer refuses (a Canvas
            // page's unknown Anchor edge, BL8015, or a Dock it cannot honour, BL8033). Reported exactly as a reader
            // refusal: exit 1, nothing written.
            var refusals = BasicLang.Forms.FormRetarget.Refusals(file.Model, to);
            if (refusals.Count > 0)
            {
                foreach (var finding in refusals)
                {
                    Console.WriteLine(finding.Format());
                }

                Console.WriteLine(
                    $"design --retarget: '{Path.GetFileName(source)}' cannot be retargeted; nothing was written.");
                return 1;
            }

            BasicLang.Forms.FormRetargetPair pair;
            try
            {
                pair = BasicLang.Forms.FormRetarget.ConvertToPair(file.Model, to);
            }
            catch (ArgumentException ex)
            {
                Console.Error.WriteLine($"design --retarget: {ex.Message}");
                return 2;
            }

            var documentPath = Path.Combine(outDir, pair.DocumentFileName);
            var codePath = Path.Combine(outDir, pair.CodeFileName);

            // ⛔ Neither half is ever overwritten, and NEITHER is written when EITHER exists — half a
            // pair is a document whose code-behind belongs to something else.
            var existing = new[] { documentPath, codePath }.FirstOrDefault(File.Exists);
            if (existing != null)
            {
                Console.Error.WriteLine(
                    $"design --retarget: '{existing}' already exists; nothing was written. " +
                    "Choose another --out directory, or remove it first.");
                return 2;
            }

            Directory.CreateDirectory(outDir);
            File.WriteAllText(documentPath, pair.DocumentText);
            File.WriteAllText(codePath, pair.CodeText);

            foreach (var finding in pair.Diagnostics)
            {
                Console.WriteLine(finding.Format());
            }

            Console.WriteLine(
                $"design --retarget: wrote {pair.DocumentFileName} and {pair.CodeFileName} into {outDir}, " +
                $"{pair.Diagnostics.Count} warning(s).");
            Console.WriteLine(
                "The code-behind is a fresh scaffold with an empty stub per handler; the original " +
                "code-behind was not converted.");
            return 0;
        }

        static int DesignConvert(List<string> paths)
        {
            if (paths.Count != 1)
            {
                Console.Error.WriteLine("design --convert: exactly one .blwebform is required.");
                return 2;
            }

            var source = paths[0];
            if (!File.Exists(source))
            {
                Console.Error.WriteLine($"design --convert: file not found: {source}");
                return 2;
            }

            if (BasicLang.Forms.Serialization.FormDocumentReader.TargetOfExtension(source) != BasicLang.Forms.FormTarget.Web)
            {
                Console.Error.WriteLine("design --convert: only a web form (.blwebform) can be converted.");
                return 2;
            }

            var file = BasicLang.Forms.Serialization.FormDocumentReader.Read(source, File.ReadAllText(source));
            if (file.IsRefused)
            {
                foreach (var finding in file.Diagnostics) Console.WriteLine(finding.Format());
                Console.WriteLine("design --convert: the form was refused; nothing was written.");
                return 1;
            }

            var codePath = BasicLang.Forms.FormCodeBehind.PathFor(source);
            if (!File.Exists(codePath))
            {
                Console.Error.WriteLine($"design --convert: code-behind not found: {codePath}");
                return 2;
            }

            var converted = BasicLang.Forms.FormCodeConversion.Convert(file.Model, File.ReadAllText(codePath));
            foreach (var finding in converted.Diagnostics) Console.WriteLine(finding.Format());
            if (converted.Diagnostics.Any(d => !d.IsWarning))
            {
                Console.WriteLine("design --convert: conversion refused; nothing was written.");
                return 1;
            }

            File.WriteAllText(codePath, converted.Text);
            Console.WriteLine($"design --convert: wrote {Path.GetFileName(codePath)}, {converted.Diagnostics.Count} warning(s).");
            return 0;
        }
        static void HandleNewCommand(string[] args)
        {
            var templateEngine = new TemplateEngine();

            if (args.Length == 0 || args.Contains("--list") || args.Contains("-l"))
            {
                templateEngine.ListTemplates();
                return;
            }

            var templateName = args[0];
            string projectName = null;
            string outputPath = null;

            for (int i = 1; i < args.Length; i++)
            {
                if ((args[i] == "-n" || args[i] == "--name") && i + 1 < args.Length)
                {
                    projectName = args[++i];
                }
                else if ((args[i] == "-o" || args[i] == "--output") && i + 1 < args.Length)
                {
                    outputPath = args[++i];
                }
            }

            templateEngine.CreateProject(templateName, projectName, outputPath);
        }

        static async Task HandleRestoreCommand(string[] args)
        {
            var projectPath = FindProjectFile(args.FirstOrDefault(a => !a.StartsWith("-")));
            if (projectPath == null)
            {
                Console.WriteLine("No project file found. Use 'basiclang new' to create a project.");
                return;
            }

            var project = ProjectFile.Load(projectPath);
            var packageManager = new PackageManager();
            await packageManager.RestoreAsync(project);
        }

        static async Task HandleAddCommand(string[] args)
        {
            if (args.Length == 0)
            {
                Console.WriteLine("Usage: basiclang add package <package-id> [--version <version>]");
                return;
            }

            if (args[0].ToLowerInvariant() == "package")
            {
                if (args.Length < 2)
                {
                    Console.WriteLine("Usage: basiclang add package <package-id> [--version <version>]");
                    return;
                }

                var packageId = args[1];
                string version = null;

                for (int i = 2; i < args.Length; i++)
                {
                    if ((args[i] == "-v" || args[i] == "--version") && i + 1 < args.Length)
                    {
                        version = args[++i];
                    }
                }

                var projectPath = FindProjectFile(null);
                if (projectPath == null)
                {
                    Console.WriteLine("No project file found.");
                    return;
                }

                var project = ProjectFile.Load(projectPath);
                var packageManager = new PackageManager();
                await packageManager.AddPackageAsync(project, packageId, version);
            }
            else
            {
                Console.WriteLine($"Unknown add target: {args[0]}");
                Console.WriteLine("Available: package");
            }
        }

        static void HandleRemoveCommand(string[] args)
        {
            if (args.Length == 0)
            {
                Console.WriteLine("Usage: basiclang remove package <package-id>");
                return;
            }

            if (args[0].ToLowerInvariant() == "package")
            {
                if (args.Length < 2)
                {
                    Console.WriteLine("Usage: basiclang remove package <package-id>");
                    return;
                }

                var packageId = args[1];
                var projectPath = FindProjectFile(null);
                if (projectPath == null)
                {
                    Console.WriteLine("No project file found.");
                    return;
                }

                var project = ProjectFile.Load(projectPath);
                var packageManager = new PackageManager();
                packageManager.RemovePackage(project, packageId);
            }
        }

        static int HandleComponentCommand(string[] args)
        {
            if (args.Length == 0)
            {
                Console.WriteLine("Usage: basiclang component <pack|add|list> [options]");
                Console.WriteLine("  pack <dir> -o <file.ncom>   Package a built component directory into a .ncom file.");
                Console.WriteLine("  add <file.ncom>             Extract a .ncom into ~/.newcom/<name>/.");
                Console.WriteLine("  list                        List installed components.");
                return 0;
            }

            var sub = args[0].ToLowerInvariant();
            var rest = args.Skip(1).ToArray();

            switch (sub)
            {
                case "pack":
                    return PackComponent(rest);
                case "add":
                    return AddComponent(rest);
                case "list":
                    return ListComponents();
                default:
                    Console.Error.WriteLine($"Unknown component subcommand: {sub}");
                    return 1;
            }
        }

        static int PackComponent(string[] args)
        {
            string? dir = null;
            string? output = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-o" && i + 1 < args.Length) { output = args[++i]; }
                else if (dir == null) { dir = args[i]; }
            }
            if (dir == null)
            {
                Console.Error.WriteLine("Usage: basiclang component pack <dir> -o <file.ncom>");
                return 1;
            }
            dir = Path.GetFullPath(dir);
            if (!Directory.Exists(dir))
            {
                Console.Error.WriteLine($"Directory not found: {dir}");
                return 1;
            }
            if (string.IsNullOrEmpty(output))
            {
                var name = new DirectoryInfo(dir).Name;
                output = Path.Combine(Directory.GetCurrentDirectory(), name + ".ncom");
            }
            output = Path.GetFullPath(output);

            // Validate manifest exists
            var manifestPath = Path.Combine(dir, "newcom.json");
            if (!File.Exists(manifestPath))
            {
                Console.Error.WriteLine($"No newcom.json found in {dir}");
                return 1;
            }

            // Zip the directory contents into the .ncom file
            if (File.Exists(output)) File.Delete(output);
            System.IO.Compression.ZipFile.CreateFromDirectory(dir, output);
            Console.WriteLine($"Packed component: {output}");
            return 0;
        }

        static int AddComponent(string[] args)
        {
            if (args.Length == 0)
            {
                Console.Error.WriteLine("Usage: basiclang component add <file.ncom>");
                return 1;
            }
            var file = Path.GetFullPath(args[0]);
            if (!File.Exists(file))
            {
                Console.Error.WriteLine($"File not found: {file}");
                return 1;
            }

            // Read manifest from the zip to get the name
            string name = Path.GetFileNameWithoutExtension(file);
            using (var zip = System.IO.Compression.ZipFile.OpenRead(file))
            {
                var entry = zip.GetEntry("newcom.json");
                if (entry != null)
                {
                    using var s = entry.Open();
                    using var r = new StreamReader(s);
                    var json = r.ReadToEnd();
                    // Minimal JSON parse for "name"
                    var idx = json.IndexOf("\"name\"");
                    if (idx >= 0)
                    {
                        var colon = json.IndexOf(':', idx);
                        var q1 = json.IndexOf('"', colon);
                        var q2 = json.IndexOf('"', q1 + 1);
                        if (q1 >= 0 && q2 > q1) name = json.Substring(q1 + 1, q2 - q1 - 1);
                    }
                }
            }

            var cacheDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".newcom", name);
            Directory.CreateDirectory(cacheDir);
            // Clear old contents
            foreach (var f in Directory.GetFiles(cacheDir)) File.Delete(f);
            foreach (var d in Directory.GetDirectories(cacheDir)) Directory.Delete(d, true);

            System.IO.Compression.ZipFile.ExtractToDirectory(file, cacheDir);
            Console.WriteLine($"Installed component '{name}' to {cacheDir}");
            return 0;
        }

        static int ListComponents()
        {
            var cacheDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".newcom");
            if (!Directory.Exists(cacheDir))
            {
                Console.WriteLine("No components installed.");
                return 0;
            }
            foreach (var dir in Directory.GetDirectories(cacheDir))
            {
                var manifest = Path.Combine(dir, "newcom.json");
                if (File.Exists(manifest))
                {
                    Console.WriteLine(Path.GetFileName(dir));
                }
            }
            return 0;
        }

        static async Task<int> HandleBuildCommand(string[] args)
        {
            var projectPath = FindProjectFile(args.FirstOrDefault(a => !a.StartsWith("-")));
            if (projectPath == null)
            {
                Console.Error.WriteLine("No project file found.");
                return 1;
            }

            // FindProjectFile can hand back a relative path (bare positional
            // argument) — normalize before Load: CppProjectBuilder derives its
            // absolute output dir from project.FilePath.
            projectPath = Path.GetFullPath(projectPath);

            Console.WriteLine($"Building {Path.GetFileName(projectPath)}...");

            var project = ProjectFile.Load(projectPath);

            // Get configuration
            var configuration = "Debug";
            for (int i = 0; i < args.Length; i++)
            {
                if ((args[i] == "-c" || args[i] == "--configuration") && i + 1 < args.Length)
                {
                    configuration = args[++i];
                }
            }

            // ---------- IL2CPP / NewCOM component projects: route through the IL2CPP pipeline. ----------
            // A component project (OutputType=Component) is always built via IL2CPP regardless
            // of the declared Backend, so the IDE can emit Backend=CSharp and still build.
            if (project.Backend?.ToLowerInvariant() == "il2cpp" ||
                string.Equals(project.OutputType, "Component", StringComparison.OrdinalIgnoreCase))
            {
                return CompileProjectIL2CPP(project, projectPath, args);
            }

            // ---------- Native projects (Language=Cpp, or a BasicLang project on the
            // C++ backend): both route through the single native-project orchestrator. ----------
            if (project.IsNativeProject)
            {
                try
                {
                    var cppResult = ProjectSystem.CppProjectBuilder.Build(project, configuration);
                    foreach (var msg in cppResult.Messages)
                        Console.WriteLine("  " + msg);
                    foreach (var diag in cppResult.Diagnostics)
                    {
                        var line = "  " + ProjectSystem.CppDiagnosticsParser.FormatNormalized(diag);
                        if (diag.IsWarning) Console.WriteLine(line);
                        else Console.Error.WriteLine(line);
                    }
                    if (!cppResult.Success)
                    {
                        Console.Error.WriteLine("  Build failed.");
                        return 1;
                    }
                    Console.WriteLine("  Build succeeded.");
                    return 0;
                }
                catch (Exception ex)
                {
                    // Builder I/O failures (read-only project dir, locked output,
                    // ...) must exit 1 with a clean message, never a stack trace.
                    Console.Error.WriteLine($"  Build failed: {ex.Message}");
                    return 1;
                }
            }

            // Restore packages first. Native projects never reach here — they returned above,
            // and they restore + resolve their own references inside CppProjectBuilder.EmitCore.
            var packageManager = new PackageManager();
            var restoreResult = await packageManager.RestoreAsync(project);

            if (!restoreResult.Success)
            {
                Console.Error.WriteLine("Package restore failed. Fix errors and try again.");
                return 1;
            }

            // Compile each source file
            var projectDir = Path.GetDirectoryName(projectPath) ?? ".";
            var outputDir = Path.Combine(projectDir, "bin", configuration, project.TargetFramework);
            Directory.CreateDirectory(outputDir);

            var sourceFiles = project.GetSourceFiles().ToList();
            if (sourceFiles.Count == 0)
            {
                Console.Error.WriteLine("No source files found.");
                return 1;
            }

            // ⚠ JavaScript only — reading every form document on a C++ or C# build costs nothing
            // useful and puts a page-emitter warning into a build that will never emit a page.
            IReadOnlyList<Forms.FormDocument> webForms = Array.Empty<Forms.FormDocument>();
            IReadOnlyList<Forms.LoadedForm> loadedWebForms = Array.Empty<Forms.LoadedForm>();

            if (IsJavaScriptTarget(project.Backend?.ToLowerInvariant() ?? "csharp"))
            {
                // ⛔⛔ Form documents come from their OWN glob, not from GetSourceFiles(). That
                // glob cannot yield a .blwebform by design (it feeds the lexer, and a form document
                // is XML), so handing it to the page emitter meant a project with explicit
                // <Compile> items got pages and a default one — same files on disk — got none,
                // silently.
                var formErrors = new List<string>();
                loadedWebForms = Forms.FormDocumentLoader.Load(project.GetFormDocuments(), Forms.FormTarget.Web,
                    "was not turned into a page", m => Console.Error.WriteLine($"  Warning: {m}"),
                    m =>
                    {
                        formErrors.Add(m);
                        Console.Error.WriteLine($"  Error: {m}");
                    });
                webForms = loadedWebForms.Select(f => f.Model).ToList();

                // ⛔ A desktop-only control on a page is a BUILD error: the page cannot be emitted, and a
                // green build with a silently missing page is worse than a red one. Skip the rest of the
                // web route so no partial site is written.
                if (formErrors.Count > 0)
                {
                    Console.Error.WriteLine($"Build failed with {formErrors.Count} form document error(s).");
                    return 1;
                }

                // ⛔⛔ D7's dispatch, as a real source file compiled with everything else. Without
                // this the `data-form` attribute every generated page carries is read by NOTHING:
                // the helper existed only as a string the emitter could produce and no caller ever
                // asked for, so three forms produced three pages that all ran the same Main() and
                // showed nothing at all.
                var dispatchPath = Forms.FormDispatch.Write(
                    webForms, Path.Combine(projectDir, "obj", configuration),
                    m => Console.Error.WriteLine($"  Warning: {m}"));

                // ⛔ No "is it called?" warning (BL8018, retired): the JavaScript entry point starts the
                // form after Main by itself (FormAssetEmitter.IsStartupDispatch), once per page.
                if (dispatchPath != null)
                {
                    sourceFiles.Add(dispatchPath);
                }
            }

            var options = new BasicLang.Compiler.CompilerOptions
            {
                TargetBackend = project.Backend.ToLowerInvariant(),
                OutputPath = outputDir,
                // The same question CppProjectBuilder asks for a native project — one rule.
                OptimizeAggressive = project.OptimizationsEnabledFor(configuration)
            };

            // Add package assemblies to search paths
            foreach (var assembly in restoreResult.ResolvedAssemblies)
            {
                var dir = Path.GetDirectoryName(assembly);
                if (!string.IsNullOrEmpty(dir) && !options.SearchPaths.Contains(dir))
                {
                    options.SearchPaths.Add(dir);
                }
            }

            // P2a-2 Task 4 (spec §6.3): the C#-backend warning row. Resolution findings
            // (BL6016/17/18/23) are WARNINGS here, preserving late-csc behavior for anything
            // the closure cannot judge; the native path reached its own wiring inside
            // CppProjectBuilder and never gets here.
            options.EnableNetResolution(project, projectPath, restoreResult.ResolvedAssemblies);

            var compiler = new BasicCompiler(options);
            var success = true;
            IR.IRModule combinedIR = null;

            foreach (var sourceFile in sourceFiles)
            {
                Console.WriteLine($"  Compiling {Path.GetFileName(sourceFile)}...");
            }

            // Compile all project files as ONE program: every file sees every
            // other file's public symbols, and the combined IR keeps them all.
            var projectResult = compiler.CompileProjectFiles(sourceFiles);

            // §6.5 findings (their own typed channel, never on AllErrors) — rendered in the
            // problem-matcher-parsable "<label>: <message>" shape on both outcomes. All
            // warnings until the P2a-2 flip; the label honors severity so the flip needs no
            // change here.
            foreach (var netDiag in projectResult.NetDiagnostics)
            {
                var netLabel = netDiag.IsWarning ? "Warning" : "Error";
                Console.Error.WriteLine($"    {netLabel}: {netDiag.Code}: {netDiag.Message}");
            }

            if (!projectResult.Success)
            {
                success = false;
                foreach (var error in projectResult.AllErrors)
                {
                    // Label by severity: non-fatal warnings can sit alongside the
                    // errors of a failed build and must not be relabeled "Error".
                    // (The "<label>: <message with embedded location>" shape is what
                    // the VS Code problem matcher parses — keep it.)
                    var label = error.Severity == ErrorSeverity.Warning ? "Warning" : "Error";
                    Console.Error.WriteLine($"    {label}: {error.Message}");
                }
            }
            else
            {
                // Non-fatal warnings on a successful build still surface, in the
                // same problem-matcher-parsable shape as the failure path.
                foreach (var warning in projectResult.AllErrors.Where(e => e.Severity == ErrorSeverity.Warning))
                {
                    Console.Error.WriteLine($"    Warning: {warning.Message}");
                }
                combinedIR = projectResult.CombinedIR;
            }

            if (success && combinedIR != null)
            {
                // Generate output code
                Console.WriteLine("  Generating output...");

                var outputFileName = project.AssemblyName ?? project.ProjectName ?? "Program";
                var backend = project.Backend?.ToLowerInvariant() ?? "csharp";

                // ⛔ ONE dispatch, shared with the single-file route above. This used to be a
                // PRIVATE copy of the switch whose `default:` silently produced C#, so
                // `build proj.blproj` on a <TargetBackend>JavaScript</TargetBackend> project
                // wrote a .cs file, ran `dotnet build` on it, printed "Build succeeded" and
                // exited 0. GenerateCode was hardened against exactly that for --target three
                // weeks earlier (see its comment); the project route never got the same
                // treatment, which is what a second copy of a decision always costs.
                string generatedCode;
                string extension;
                ICodeGenerator generator;
                try
                {
                    generatedCode = GenerateCode(combinedIR, backend, out generator);
                    extension = GetOutputExtension(backend);
                }
                catch (Exception ex) when (ex is NotSupportedException || ex is ForeignFeatureException)
                {
                    // An unknown backend, or one that refuses a construct (BL70xx on the JS
                    // capability line). Both are the author's problem and both must read as a
                    // clean build failure rather than a stack trace.
                    Console.Error.WriteLine($"  {ex.Message}");
                    Console.Error.WriteLine("  Build failed.");
                    return 1;
                }

                var outputPath = Path.Combine(outputDir, outputFileName + extension);
                // ⛔ Not for JavaScript: JavaScriptEmitter.Emit below writes the script, with its
                // sourceMappingURL. Writing it here as well was a second write of the same file
                // milliseconds apart — see the single-file route in CompileFile.
                if (!IsJavaScriptTarget(backend))
                    File.WriteAllText(outputPath, generatedCode);

                // JavaScript has NO build step — the emitted files ARE the deliverable, so the
                // site is completed here and the csproj/`dotnet build` path below is skipped.
                if (IsJavaScriptTarget(backend))
                {
                    var scriptName = outputFileName + extension;
                    // Relative #JsImport targets resolve against the PROJECT directory and are
                    // copied beside the script: output lands in bin/<config>/<tfm>/ while the
                    // user's ./chart.js stays where they put it, so without the copy the
                    // emitted import 404s in the browser from a build that reported success.
                    JavaScriptEmitter.Emit(outputDir, scriptName, generatedCode,
                        title: project.ProjectName,
                        sourceMapJson: BuildSourceMapJson(generator, scriptName, projectDir),
                        jsImports: combinedIR.JsImports,
                        importBaseDirectory: projectDir,
                        // ⛔ Without this the markup emitter never runs: a project containing a
                        // .blwebform built successfully and wrote no .html and no .css, because
                        // `forms` is optional and nothing but the tests ever passed it.
                        forms: webForms,
                        warn: m => Console.Error.WriteLine($"  Warning: {m}"));

                    // ⛔ Slice 4 D-5c: the pages' images and icons beside them (the IDE route does the same).
                    Forms.FormAssetCopy.Copy(loadedWebForms, projectDir, outputDir,
                        d => Console.Error.WriteLine($"  {d.Format()}"));
                    Console.WriteLine($"  Site written to: {outputDir}");
                }

                // For C# backend, compile to .dll
                if (backend == "csharp" || backend == "cs")
                {
                    // ⛔ Slice 4 D-5c: every WinForms form's images and icons beside the exe (the csproj's OutputPath is
                    // outputDir), where System.AppContext.BaseDirectory points at run time. The IDE route does the same.
                    var winForms = Forms.FormDocumentLoader.Load(project.GetFormDocuments(), Forms.FormTarget.WinForms,
                        "— its images and icons were not copied into the output", m => Console.Error.WriteLine($"  Warning: {m}"));
                    Forms.FormAssetCopy.Copy(winForms, projectDir, outputDir,
                        d => Console.Error.WriteLine($"  {d.Format()}"));

                    Console.WriteLine("  Compiling to .NET assembly...");

                    // Generate a temporary .csproj
                    var csprojPath = Path.Combine(outputDir, outputFileName + ".csproj");
                    var csFileName = outputFileName + ".cs";

                    // Games use the engine via RaylibWrapper/FrameworkWrapper.
                    // Auto-inject the managed wrapper reference (hint-pathed to
                    // the compiler's own directory, where RaylibWrapper.dll and
                    // the native engine ship) so the generated C# resolves
                    // without the author wiring up engine references by hand.
                    var compilerBaseDir = AppContext.BaseDirectory;
                    var usesEngine = EngineDeployment.UsesEngine(generatedCode);
                    if (usesEngine &&
                        !project.AssemblyReferences.Any(EngineDeployment.IsWrapperReference))
                    {
                        if (EngineDeployment.WrapperExists(compilerBaseDir))
                        {
                            project.AssemblyReferences.Add(EngineDeployment.GetEngineReference(compilerBaseDir));
                        }
                        else
                        {
                            // Without the wrapper the C# build will fail on the
                            // engine types — say why up front instead of leaving
                            // the user a cryptic CS0246/MSB3245.
                            Console.ForegroundColor = ConsoleColor.Yellow;
                            Console.WriteLine($"  Warning: this program uses the game engine, but {EngineDeployment.WrapperDllName} was not found next to the compiler ({compilerBaseDir}). Install the engine runtime beside BasicLang.exe or add an explicit assembly reference to the project.");
                            Console.ResetColor();
                        }
                    }

                    // Build assembly references section
                    var referencesSection = new System.Text.StringBuilder();
                    if (project.AssemblyReferences.Count > 0)
                    {
                        referencesSection.AppendLine("  <ItemGroup>");
                        foreach (var asmRef in project.AssemblyReferences)
                        {
                            if (!string.IsNullOrEmpty(asmRef.HintPath))
                            {
                                referencesSection.AppendLine($@"    <Reference Include=""{MSBuildText.EscapeValue(asmRef.Name)}"">
      <HintPath>{MSBuildText.EscapeValue(asmRef.HintPath)}</HintPath>
    </Reference>");
                            }
                            else
                            {
                                referencesSection.AppendLine($@"    <Reference Include=""{MSBuildText.EscapeValue(asmRef.Name)}"" />");
                            }
                        }
                        referencesSection.AppendLine("  </ItemGroup>");
                    }

                    // Build package references section
                    var packageSection = new System.Text.StringBuilder();
                    if (restoreResult.ResolvedAssemblies.Count > 0 || project.PackageReferences.Count > 0)
                    {
                        packageSection.AppendLine("  <ItemGroup>");
                        foreach (var pkg in project.PackageReferences)
                        {
                            packageSection.AppendLine($@"    <PackageReference Include=""{MSBuildText.EscapeValue(pkg.Name)}"" Version=""{MSBuildText.EscapeValue(pkg.Version)}"" />");
                        }
                        packageSection.AppendLine("  </ItemGroup>");
                    }

                    // Windows desktop UI frameworks need the net*-windows TFM
                    // and their SDK feature flags, or WinForms/WPF types won't
                    // resolve.
                    var targetFramework = project.TargetFramework;
                    if ((project.UseWindowsForms || project.UseWpf) && !targetFramework.Contains("-windows"))
                    {
                        targetFramework += "-windows";
                    }

                    var outputTypeValue = project.OutputType switch
                    {
                        "Library" => "Library",
                        "WinExe" => "WinExe",
                        "Component" => "Component",
                        _ => "Exe"
                    };

                    var uiFrameworkProps = new System.Text.StringBuilder();
                    if (project.UseWindowsForms)
                        uiFrameworkProps.AppendLine("    <UseWindowsForms>true</UseWindowsForms>");
                    if (project.UseWpf)
                        uiFrameworkProps.AppendLine("    <UseWPF>true</UseWPF>");
                    // WinForms defaults to the legacy DPI-unaware mode, in which the form
                    // designer's pixel coordinates and the running window's are different units
                    // on a scaled display. Kept in step with BuildService.GenerateCsprojContent —
                    // the CLI and the IDE must emit the same csproj.
                    if (project.UseWindowsForms)
                    {
                        var highDpiMode = string.IsNullOrWhiteSpace(project.ApplicationHighDpiMode)
                            ? "PerMonitorV2"
                            : project.ApplicationHighDpiMode;
                        uiFrameworkProps.AppendLine(
                            $"    <ApplicationHighDpiMode>{MSBuildText.EscapeValue(highDpiMode)}</ApplicationHighDpiMode>");
                    }

                    // User-controlled values are XML/MSBuild-escaped: ';' in a
                    // project name splits derived item paths (MSB4094), '&'
                    // breaks the XML load (MSB4025).
                    var csprojContent = $@"<Project Sdk=""Microsoft.NET.Sdk"">
  <PropertyGroup>
    <OutputType>{outputTypeValue}</OutputType>
    <TargetFramework>{targetFramework}</TargetFramework>
    <ImplicitUsings>disable</ImplicitUsings>
    <Nullable>disable</Nullable>
    <AssemblyName>{MSBuildText.EscapeValue(outputFileName)}</AssemblyName>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
    <AppendRuntimeIdentifierToOutputPath>false</AppendRuntimeIdentifierToOutputPath>
    <OutputPath>.\</OutputPath>
{uiFrameworkProps}  </PropertyGroup>
  <ItemGroup>
    <Compile Include=""{MSBuildText.EscapeValue(csFileName)}"" />
  </ItemGroup>
{referencesSection}{packageSection}</Project>";
                    File.WriteAllText(csprojPath, csprojContent);

                    // Run dotnet build
                    var buildProcess = new System.Diagnostics.Process
                    {
                        StartInfo = new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = "dotnet",
                            // No `-o "<dir>"`: dotnet turns -o into the OutputPath
                            // PROPERTY, and MSBuild's command-line property parser
                            // splits values on ';' — a project directory containing
                            // ';' dies with MSB1006. The output location is set
                            // inside the generated csproj instead (escaped), and the
                            // csproj already lives in outputDir (IDE-pipeline parity).
                            Arguments = $"build \"{csprojPath}\" -c {configuration} --nologo -v q",
                            UseShellExecute = false,
                            RedirectStandardOutput = true,
                            RedirectStandardError = true,
                            WorkingDirectory = outputDir
                        }
                    };

                    buildProcess.Start();
                    var buildOutput = await buildProcess.StandardOutput.ReadToEndAsync();
                    var buildErrors = await buildProcess.StandardError.ReadToEndAsync();
                    await buildProcess.WaitForExitAsync();

                    if (buildProcess.ExitCode != 0)
                    {
                        success = false;
                        Console.ForegroundColor = ConsoleColor.Red;
                        Console.Error.WriteLine();
                        Console.Error.WriteLine("  .NET compilation failed!");
                        Console.ResetColor();

                        // Parse and display C# compiler errors in a more helpful format
                        var allOutput = buildOutput + "\n" + buildErrors;
                        var errorLines = allOutput.Split('\n')
                            .Where(line => line.Contains("error CS") || line.Contains("error :") || line.Contains(": error"))
                            .ToList();

                        if (errorLines.Any())
                        {
                            Console.Error.WriteLine();
                            Console.Error.WriteLine("  C# Compiler Errors:");
                            foreach (var errorLine in errorLines.Take(10))
                            {
                                // Parse error format: file(line,col): error CSxxxx: message
                                var trimmed = errorLine.Trim();
                                Console.ForegroundColor = ConsoleColor.Red;
                                Console.Error.WriteLine($"    {trimmed}");
                                Console.ResetColor();
                            }
                            if (errorLines.Count > 10)
                            {
                                Console.Error.WriteLine($"    ... and {errorLines.Count - 10} more errors");
                            }
                        }
                        else if (!string.IsNullOrWhiteSpace(allOutput))
                        {
                            // Fallback: show raw output if we couldn't parse errors
                            Console.WriteLine(allOutput);
                        }

                        Console.WriteLine();
                        Console.ForegroundColor = ConsoleColor.Yellow;
                        Console.WriteLine($"  Generated C# file: {outputPath}");
                        Console.WriteLine("  Review the generated code to diagnose the issue.");
                        Console.ResetColor();
                    }
                    else if (usesEngine)
                    {
                        // Build succeeded and the program uses the engine: copy the
                        // native engine DLL(s) next to the built game so the
                        // wrapper's P/Invoke resolves at runtime. They are not
                        // managed references, so the build won't copy them for us.
                        foreach (var nativeDll in EngineDeployment.GetNativeDllPaths(compilerBaseDir))
                        {
                            try
                            {
                                var dest = Path.Combine(outputDir, Path.GetFileName(nativeDll));
                                File.Copy(nativeDll, dest, overwrite: true);
                                Console.WriteLine($"  Deployed engine runtime: {Path.GetFileName(nativeDll)}");
                            }
                            catch (Exception copyEx)
                            {
                                Console.ForegroundColor = ConsoleColor.Yellow;
                                Console.WriteLine($"  Warning: could not deploy {Path.GetFileName(nativeDll)}: {copyEx.Message}");
                                Console.ResetColor();
                            }
                        }
                    }
                }

                if (success)
                {
                    Console.WriteLine();
                    Console.WriteLine($"Build succeeded. Output: {outputPath}");
                }
            }
            else if (!success)
            {
                Console.Error.WriteLine();
                Console.Error.WriteLine("Build failed.");
            }
            else
            {
                Console.WriteLine();
                Console.WriteLine("Build completed but no output generated.");
            }

            return success ? 0 : 1;
        }

        static async Task<int> HandleRunCommand(string[] args)
        {
            // First build
            var buildExitCode = await HandleBuildCommand(args);
            if (buildExitCode != 0)
                return buildExitCode;

            // Then run
            var projectPath = FindProjectFile(args.FirstOrDefault(a => !a.StartsWith("-")));
            if (projectPath == null)
                return 1;

            var project = ProjectFile.Load(projectPath);
            var projectDir = Path.GetDirectoryName(projectPath) ?? ".";

            // Honor -c/--configuration exactly like HandleBuildCommand does —
            // the build above already parsed it from the same args; if the
            // probe paths ignored it, `run -c Release` would build Release
            // and then launch a stale Debug exe.
            var configuration = "Debug";
            for (int i = 0; i < args.Length; i++)
            {
                if ((args[i] == "-c" || args[i] == "--configuration") && i + 1 < args.Length)
                {
                    configuration = args[++i];
                }
            }

            var outputDir = Path.Combine(projectDir, "bin", configuration, project.TargetFramework);

            // Find the output executable
            var exeName = project.AssemblyName ?? project.ProjectName;

            // A JavaScript project has NO executable — the site IS the deliverable, exactly as
            // the build's own "Site written to:" line says. Falling through to the probe below
            // made `run` report "Output not found" and four .dll/.exe paths that can never
            // exist for this backend, and `basiclang new web` printed `basiclang run` as its
            // next step, so that failure was the first thing a new web user saw. Nothing is
            // launched here: serving the site needs an HTTP server (ES modules do not load
            // over file://), which lives in the IDE (F5), not in the compiler.
            if (IsJavaScriptTarget(project.Backend))
            {
                var indexPath = Path.Combine(outputDir, CodeGen.JavaScript.JavaScriptEmitter.HarnessName);
                Console.WriteLine();
                Console.WriteLine($"{exeName} is a web project — there is nothing to launch.");
                Console.WriteLine($"  Open: {indexPath}");
                Console.WriteLine("  Serve that directory over HTTP (or press F5 in the IDE) — a browser will");
                Console.WriteLine("  not load ES modules from a file:// page.");
                return 0;
            }

            // Check multiple possible locations for the output.
            // NOTE: outputDir here is ALREADY projectDir/bin/<config>/<TFM> —
            // base the native entries on projectDir, or the paths double up.
            // Native projects (Language=Cpp, or a BasicLang project on the C++
            // backend) probe the native exe paths FIRST so a stale managed .dll
            // from before a language/backend switch is never relaunched.
            var possiblePaths = project.IsNativeProject
                ? new[]
                {
                    Path.Combine(projectDir, "bin", configuration, $"{exeName}.exe"),   // native layout (CppProjectBuilder)
                    Path.Combine(outputDir, $"{exeName}.exe"),
                    Path.Combine(outputDir, $"{exeName}.dll"),
                    Path.Combine(outputDir, "bin", configuration, project.TargetFramework, $"{exeName}.dll"),
                }
                : new[]
                {
                    Path.Combine(outputDir, $"{exeName}.dll"),
                    Path.Combine(outputDir, "bin", configuration, project.TargetFramework, $"{exeName}.dll"),
                    Path.Combine(projectDir, "bin", configuration, $"{exeName}.exe"),   // native layout (CppProjectBuilder)
                    Path.Combine(outputDir, $"{exeName}.exe"),
                };

            var exePath = possiblePaths.FirstOrDefault(File.Exists);

            if (exePath != null)
            {
                Console.WriteLine();
                Console.WriteLine($"Running {exeName}...");
                Console.WriteLine(new string('-', 40));

                // Native exes (Language=Cpp / C++-backend builds) launch
                // directly; managed .dll outputs go through the dotnet host.
                var isNativeExe = exePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                var process = new System.Diagnostics.Process
                {
                    StartInfo = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = isNativeExe ? exePath : "dotnet",
                        Arguments = isNativeExe ? "" : $"\"{exePath}\"",
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    }
                };

                process.Start();
                Console.WriteLine(await process.StandardOutput.ReadToEndAsync());
                var errors = await process.StandardError.ReadToEndAsync();
                if (!string.IsNullOrEmpty(errors))
                {
                    Console.Error.WriteLine(errors);
                }
                await process.WaitForExitAsync();
                return process.ExitCode;
            }
            else
            {
                Console.Error.WriteLine($"Output not found. Searched:");
                foreach (var p in possiblePaths)
                    Console.Error.WriteLine($"  - {p}");
                return 1;
            }
        }

        static void HandleListCommand(string[] args)
        {
            if (args.Length == 0 || args[0].ToLowerInvariant() == "packages")
            {
                var projectPath = FindProjectFile(null);
                if (projectPath == null)
                {
                    Console.WriteLine("No project file found.");
                    return;
                }

                var project = ProjectFile.Load(projectPath);
                var packageManager = new PackageManager();
                packageManager.ListPackages(project);
            }
            else if (args[0].ToLowerInvariant() == "templates")
            {
                var templateEngine = new TemplateEngine();
                templateEngine.ListTemplates();
            }
            else
            {
                Console.WriteLine($"Unknown list target: {args[0]}");
                Console.WriteLine("Available: packages, templates");
            }
        }

        static async Task HandleSearchCommand(string[] args)
        {
            if (args.Length == 0)
            {
                Console.WriteLine("Usage: basiclang search <query>");
                return;
            }

            var query = string.Join(" ", args);
            var packageManager = new PackageManager();
            var results = await packageManager.SearchAsync(query);

            if (results.Count == 0)
            {
                Console.WriteLine("No packages found.");
                return;
            }

            Console.WriteLine($"Found {results.Count} packages:");
            Console.WriteLine();

            foreach (var pkg in results)
            {
                Console.WriteLine($"  {pkg.Id} ({pkg.Version})");
                if (!string.IsNullOrEmpty(pkg.Description))
                {
                    var desc = pkg.Description.Length > 70
                        ? pkg.Description.Substring(0, 67) + "..."
                        : pkg.Description;
                    Console.WriteLine($"    {desc}");
                }
                Console.WriteLine($"    Downloads: {pkg.TotalDownloads:N0}");
                Console.WriteLine();
            }
        }

        static string FindProjectFile(string explicitPath)
        {
            if (!string.IsNullOrEmpty(explicitPath))
            {
                if (File.Exists(explicitPath))
                    return explicitPath;
                if (Directory.Exists(explicitPath))
                {
                    var projInDir = Directory.GetFiles(explicitPath, "*.blproj").FirstOrDefault();
                    if (projInDir != null)
                        return projInDir;
                }
            }

            // Search current directory
            var currentDir = Directory.GetCurrentDirectory();
            var projectFiles = Directory.GetFiles(currentDir, "*.blproj");

            if (projectFiles.Length == 1)
                return projectFiles[0];

            if (projectFiles.Length > 1)
            {
                Console.WriteLine("Multiple project files found. Please specify one:");
                foreach (var pf in projectFiles)
                {
                    Console.WriteLine($"  {Path.GetFileName(pf)}");
                }
                return null;
            }

            return null;
        }

        /// <summary>
        /// Compile a source file using the new multi-file compiler.
        /// Returns 0 on success (including success with warnings), 1 if any errors occurred.
        /// </summary>
        static int CompileFile(string filePath, string[] args)
        {
            // IL2CPP target: compile .bas -> MSIL -> read IL -> emit C++ -> compile natively.
            // This bypasses the normal IR-based pipeline since IL2CPP reads IL, not IR.
            var targetArg = args.FirstOrDefault(a => a.StartsWith("--target="));
            if (targetArg != null && targetArg.Substring("--target=".Length).ToLowerInvariant() == "il2cpp")
            {
                return CompileFileIL2CPP(filePath, args);
            }

            Console.WriteLine($"Compiling: {filePath}");
            Console.WriteLine();

            // Parse options
            var options = new BasicLang.Compiler.CompilerOptions();
            string targetBackend = "csharp";
            string outputPath = null;
            bool showGenerated = false;

            foreach (var arg in args)
            {
                if (arg.StartsWith("--target="))
                {
                    targetBackend = arg.Substring("--target=".Length).ToLowerInvariant();
                    options.TargetBackend = targetBackend;
                }
                else if (arg.StartsWith("--output="))
                {
                    outputPath = arg.Substring("--output=".Length);
                    options.OutputPath = outputPath;
                }
                else if (arg == "--optimize" || arg == "-O")
                {
                    options.OptimizeAggressive = true;
                }
                else if (arg.StartsWith("--search-path="))
                {
                    options.SearchPaths.Add(arg.Substring("--search-path=".Length));
                }
                else if (arg == "--show-generated" || arg == "--show-cs")
                {
                    showGenerated = true;
                }
            }

            // Spec §6.3: single-file compiles resolve against the shared framework closure
            // alone (there is no project to declare references). The analyzer's backend flag
            // splits behavior: --target=cpp gets the native evidence bar and ERROR-severity
            // findings (enforced by the fail gate below — the .NET channel is off AllErrors,
            // so Success cannot see it); the C# backend keeps warnings.
            options.EnableNetResolution();

            // Create compiler and compile
            var compiler = new BasicCompiler(options);
            var result = compiler.CompileFile(filePath);

            // §6.5 findings — their own typed channel, surfaced on both outcomes, colored
            // by severity (error severity only occurs on the native path — the P2a-2 flip;
            // C#-path findings are always warnings).
            var netErrorCount = 0;
            foreach (var netDiag in result.NetDiagnostics)
            {
                Console.ForegroundColor = netDiag.IsWarning ? ConsoleColor.Yellow : ConsoleColor.Red;
                var netLabel = netDiag.IsWarning ? "Warning" : "Error";
                Console.Error.WriteLine($"  {netLabel}: {netDiag.Code}: {netDiag.Message}");
                Console.ResetColor();
                if (!netDiag.IsWarning) netErrorCount++;
            }

            // P2a-2 THE FLIP fail gate (spec §6.3): a native .NET finding is a build error.
            // The .NET channel deliberately stays off AllErrors (its own typed channel), so
            // CompilationResult.Success cannot see it — this driver must enforce the
            // severity itself, exactly as CppProjectBuilder.MergeNetDiagnostics does on the
            // project path. Without this the single-file CLI printed "Error: BL6017", then
            // "Compilation successful!", and wrote C++ the native backend cannot lower.
            // (result.Success == false takes the ordinary failure path below, which renders
            // the semantic errors in full — the findings above are already on screen.)
            if (netErrorCount > 0 && result.Success)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.Error.WriteLine(
                    $"Compilation failed with {netErrorCount} .NET resolution error(s) (see above).");
                Console.ResetColor();
                return 1;
            }

            // Report results
            if (result.Success)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"Compilation successful! ({result.Duration.TotalMilliseconds:F0}ms)");
                Console.ResetColor();
                Console.WriteLine($"  Files compiled: {result.Units.Count}");

                // Warnings are non-fatal but must still surface. Post-FinalizeResult
                // messages already embed "Warning at line N, column M: ", so print the
                // message as-is — no second label, each warning rendered exactly once.
                foreach (var warning in result.AllErrors.Where(e => e.Severity == ErrorSeverity.Warning))
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.Error.WriteLine($"  {warning.Message}");
                    Console.ResetColor();
                }

                // Generate output
                if (result.CombinedIR != null)
                {
                    string outputCode = GenerateCode(result.CombinedIR, targetBackend, out var generator);
                    string actualOutputPath = !string.IsNullOrEmpty(outputPath)
                        ? outputPath
                        : Path.Combine(Path.GetDirectoryName(filePath) ?? ".",
                            Path.GetFileNameWithoutExtension(filePath) + GetOutputExtension(targetBackend));

                    // ⛔ A web target's script is written by JavaScriptEmitter.Emit ALONE. Writing
                    // it here too wrote the same .js twice within milliseconds — the first copy
                    // without its sourceMappingURL — and on Windows the second write died with
                    // ERROR_USER_MAPPED_FILE whenever something (a real-time scanner, the indexer)
                    // had mapped the freshly closed first copy in between.
                    if (!IsJavaScriptTarget(targetBackend))
                    {
                        File.WriteAllText(actualOutputPath, outputCode);
                        Console.WriteLine($"  Output written to: {actualOutputPath}");
                    }
                    else
                    {
                        // A web target needs a page to load the script from. Emitted BESIDE the
                        // .js wherever that landed — including next to the source file, which is
                        // exactly why JavaScriptEmitter refuses to overwrite an existing
                        // index.html: that is where a hand-authored one lives.
                        var siteDir = Path.GetDirectoryName(Path.GetFullPath(actualOutputPath)) ?? ".";
                        var scriptName = Path.GetFileName(actualOutputPath);
                        var hadHarness = File.Exists(Path.Combine(siteDir, JavaScriptEmitter.HarnessName));

                        // The base is the SOURCE file's directory, which on this route is
                        // usually the output directory too — so the module is already in place
                        // and the copy is a no-op (guarded, because File.Copy over itself
                        // throws). It stops being a no-op the moment -o points elsewhere.
                        JavaScriptEmitter.Emit(siteDir, scriptName, outputCode,
                            sourceMapJson: BuildSourceMapJson(generator, scriptName, siteDir),
                            jsImports: result.CombinedIR?.JsImports,
                            importBaseDirectory: Path.GetDirectoryName(Path.GetFullPath(filePath)),
                            warn: m => Console.Error.WriteLine($"  Warning: {m}"));
                        Console.WriteLine($"  Output written to: {actualOutputPath}");

                        if (!hadHarness)
                            Console.WriteLine($"  Harness written to: {Path.Combine(siteDir, JavaScriptEmitter.HarnessName)}");
                    }

                    // Show generated code if requested
                    if (showGenerated)
                    {
                        Console.WriteLine();
                        Console.WriteLine("Generated code:");
                        Console.WriteLine(new string('-', 60));
                        var lines = outputCode.Split('\n');
                        for (int i = 0; i < lines.Length; i++)
                        {
                            Console.ForegroundColor = ConsoleColor.DarkGray;
                            Console.Write($"{i + 1,4} | ");
                            Console.ResetColor();
                            Console.WriteLine(lines[i].TrimEnd('\r'));
                        }
                        Console.WriteLine(new string('-', 60));
                    }
                }

                return 0;
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.Error.WriteLine($"Compilation failed with {result.AllErrors.Count(e => e.Severity == ErrorSeverity.Error)} error(s):");
                Console.ResetColor();

                // Get source code for error context
                string sourceCode = null;
                if (result.Units.Count > 0 && !string.IsNullOrEmpty(result.Units[0].SourceCode))
                {
                    sourceCode = result.Units[0].SourceCode;
                }
                else if (File.Exists(filePath))
                {
                    sourceCode = File.ReadAllText(filePath);
                }
                var sourceLines = sourceCode?.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

                // Group errors for better display. Errors are ordered before warnings
                // (stable sort) so a same-line warning can never become a group's
                // primary and hide the real error behind a Warning-labeled line.
                var grouped = ErrorGrouper.GroupErrors(result.AllErrors
                    .OrderBy(e => e.Severity == ErrorSeverity.Warning ? 1 : 0)
                    .ToList());
                foreach (var group in grouped)
                {
                    // Label by the diagnostic's own severity — a warning grouped into
                    // a failing build must still render as a Warning, never as
                    // "Error at line N: Warning at line N: ...".
                    var isWarning = group.PrimaryError.Severity == ErrorSeverity.Warning;
                    Console.Error.WriteLine();
                    Console.ForegroundColor = isWarning ? ConsoleColor.Yellow : ConsoleColor.Red;
                    Console.Error.WriteLine($"  {(isWarning ? "Warning" : "Error")} at line {group.PrimaryError.Line}: {group.PrimaryError.Message}");
                    Console.ResetColor();

                    // Show source code context
                    if (sourceLines != null && group.PrimaryError.Line > 0 && group.PrimaryError.Line <= sourceLines.Length)
                    {
                        var lineIndex = group.PrimaryError.Line - 1;
                        var errorLine = sourceLines[lineIndex];

                        Console.ForegroundColor = ConsoleColor.DarkGray;
                        Console.Error.Write($"    {group.PrimaryError.Line,4} | ");
                        Console.ResetColor();
                        Console.Error.WriteLine(errorLine);

                        // Show error position marker
                        if (group.PrimaryError.Column > 0)
                        {
                            var indent = new string(' ', group.PrimaryError.Column - 1);
                            Console.ForegroundColor = ConsoleColor.Red;
                            Console.Error.WriteLine($"         | {indent}^");
                            Console.ResetColor();
                        }
                    }

                    if (!string.IsNullOrEmpty(group.CommonCause))
                    {
                        Console.ForegroundColor = ConsoleColor.Yellow;
                        Console.Error.WriteLine($"    Cause: {group.CommonCause}");
                        Console.ResetColor();
                    }

                    if (group.RelatedErrors.Count > 0)
                    {
                        Console.Error.WriteLine($"    ({group.RelatedErrors.Count} related error(s))");
                    }
                }

                return 1;
            }
        }

        /// <summary>
        /// Generate code for the specified backend
        /// </summary>
        internal static string GenerateCode(IRModule ir, string backend) =>
            GenerateCode(ir, backend, out _);

        /// <summary>
        /// As <see cref="GenerateCode(IRModule, string)"/>, but hands back the generator.
        ///
        /// <para>Needed because the JavaScript backend produces a SECOND artefact — its source
        /// map — that <c>ICodeGenerator.Generate</c>'s single-string contract cannot return.
        /// Widening that interface would force C#/C++/LLVM/MSIL to answer a question none of
        /// them has, so the map is a property on the JS generator and the caller has to keep
        /// the instance alive to read it.</para>
        /// </summary>
        internal static string GenerateCode(IRModule ir, string backend, out ICodeGenerator generator)
        {
            generator = backend?.ToLowerInvariant() switch
            {
                "cpp" or "c++" => new CppCodeGenerator(),
                "llvm" => new BasicLang.Compiler.CodeGen.LLVM.LLVMCodeGenerator(),
                "msil" or "il" => new BasicLang.Compiler.CodeGen.MSIL.MSILCodeGenerator(),
                "il2cpp" => throw new NotSupportedException(
                    "IL2CPP target requires the IL pipeline. Use: basiclang file.bas --target=msil, then " +
                    "run the ILCppEmitter on the resulting assembly. Full CLI integration coming soon."),
                "javascript" or "js" => new BasicLang.Compiler.CodeGen.JavaScript.JavaScriptCodeGenerator(),
                "csharp" or "c#" or "cs" => new BasicLang.Compiler.CodeGen.CSharp.CSharpCodeGenerator(),

                // No target given at all keeps the documented CLI default.
                null or "" => new BasicLang.Compiler.CodeGen.CSharp.CSharpCodeGenerator(),

                // A NON-EMPTY unrecognised target is an error, not a silent fallback. This
                // arm used to be `_ => CSharp`, so `--target=jscript` wrote a .cs file and
                // left the user to work out why their web page was empty. Emitting a
                // different language than the one asked for is the worst kind of quiet
                // wrongness: the build succeeds.
                _ => throw new NotSupportedException(
                    $"Unknown --target '{backend}'. Valid targets: csharp, cpp, javascript (js), llvm, msil, il2cpp.")
            };

            return generator.Generate(ir);
        }

        /// <summary>
        /// True for every spelling of the JavaScript target. One predicate rather than a
        /// repeated <c>== "javascript" || == "js"</c> — the repo already carries three
        /// independent backend→extension maps, and this is how that starts.
        /// </summary>
        internal static bool IsJavaScriptTarget(string backend) =>
            backend?.ToLowerInvariant() is "javascript" or "js";

        /// <summary>
        /// The Source Map v3 document for a completed JavaScript generation, or null when the
        /// generator was not the JavaScript one or recorded no mappings.
        ///
        /// <para>Source text is INLINED. The project route emits into <c>bin/…</c> while the
        /// <c>.bas</c> files stay in the project root, so a browser resolving <c>sources</c>
        /// relative to the map's own URL would 404 on every one and devtools would silently
        /// show nothing. A file that cannot be read contributes a null entry rather than
        /// failing the build — a partial map beats no map, and beats a crash.</para>
        /// </summary>
        private static string BuildSourceMapJson(ICodeGenerator generator, string scriptFileName,
            string sourceRoot)
        {
            if (generator is not BasicLang.Compiler.CodeGen.JavaScript.JavaScriptCodeGenerator js)
                return null;
            if (js.SourceMap.Count == 0) return null;

            var contents = new List<string>(js.SourceMap.Count);
            foreach (var path in js.SourceMap.Sources)
            {
                try { contents.Add(File.Exists(path) ? File.ReadAllText(path) : null); }
                catch { contents.Add(null); }
            }

            return js.SourceMap.ToJson(scriptFileName, sourceRoot, contents);
        }

        /// <summary>
        /// Get output file extension for backend
        /// </summary>
        internal static string GetOutputExtension(string backend)
        {
            return backend?.ToLowerInvariant() switch
            {
                "cpp" or "c++" => ".cpp",
                "llvm" => ".ll",
                "msil" or "il" => ".il",
                "javascript" or "js" => ".js",
                "csharp" or "c#" or "cs" => ".cs",
                null or "" => ".cs",

                // Must reject the same set GenerateCode rejects, or the two drift and a
                // typo'd target produces a file whose extension disagrees with its contents.
                _ => throw new NotSupportedException(
                    $"Unknown --target '{backend}'. Valid targets: csharp, cpp, javascript (js), llvm, msil, il2cpp.")
            };
        }

        // ====================================================================
        // Demo 1: Simple Function
        // ====================================================================

        static int CompileFileIL2CPP(string filePath, string[] args)
        {
            Console.WriteLine($"Compiling (IL2CPP): {filePath}");
            Console.WriteLine();

            var outputDir = Path.GetDirectoryName(Path.GetFullPath(filePath)) ?? ".";
            var baseName = Path.GetFileNameWithoutExtension(filePath);
            var ilPath = Path.Combine(outputDir, baseName + ".il");
            var pePath = Path.Combine(outputDir, baseName + ".exe");
            var cppPath = Path.Combine(outputDir, baseName + "_il2cpp.cpp");
            var binPath = Path.Combine(outputDir, baseName + "_il2cpp.exe");

            // Step 1: Compile .bas to MSIL
            Console.WriteLine("  Step 1: Compiling to MSIL...");
            var options = new BasicLang.Compiler.CompilerOptions();
            options.TargetBackend = "msil";
            options.EnableNetResolution();
            var compiler = new BasicLang.Compiler.BasicCompiler(options);
            var result = compiler.CompileFile(filePath);
            if (!result.Success || result.CombinedIR == null)
            {
                Console.Error.WriteLine("  MSIL compilation failed.");
                foreach (var err in result.AllErrors) Console.Error.WriteLine($"    {err.Message}");
                return 1;
            }
            // Generate MSIL code
            var msilGen = new BasicLang.Compiler.CodeGen.MSIL.MSILCodeGenerator();
            var msilCode = msilGen.Generate(result.CombinedIR);
            File.WriteAllText(ilPath, msilCode);
            Console.WriteLine("  MSIL compilation successful.");

            // Step 2: Assemble MSIL to PE with ilasm
            Console.WriteLine("  Step 2: Assembling IL with ilasm...");
            var ilasmPath = @"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\ilasm.exe";
            if (!File.Exists(ilasmPath))
            {
                ilasmPath = "ilasm";
            }
            var psi = new System.Diagnostics.ProcessStartInfo(ilasmPath,
                $"\"{ilPath}\" /exe /output=\"{pePath}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            var proc = System.Diagnostics.Process.Start(psi)!;
            proc.WaitForExit();
            if (proc.ExitCode != 0 || !File.Exists(pePath))
            {
                Console.Error.WriteLine($"  ilasm failed: {proc.StandardError.ReadToEnd()}");
                return 1;
            }
            Console.WriteLine("  IL assembly successful.");

            // Step 3: Read IL and emit C++
            Console.WriteLine("  Step 3: Emitting C++ from IL...");
            var emitter = new BasicLang.Compiler.ILReader.ILCppEmitter(pePath);
            var cppCode = emitter.Emit();
            File.WriteAllText(cppPath, cppCode);
            Console.WriteLine($"  C++ written to: {cppPath}");

            // Step 4: Compile C++ with MSVC
            Console.WriteLine("  Step 4: Compiling C++ with MSVC...");
            var vcvars = BasicLang.Compiler.ProjectSystem.CppToolchain.LocateVcvars64();
            if (vcvars == null)
            {
                Console.Error.WriteLine("  No MSVC C++ toolchain found (vswhere) — the IL2CPP backend compiles with cl.");
                return 1;
            }
            // The emitter's generated C++ does `#include "BclShim.h"`. The header ships beside
            // BasicLang.exe (BasicLang.csproj); copy it beside the generated .cpp so the
            // quote-include resolves without a machine-specific /I path.
            var shimSource = Path.Combine(AppContext.BaseDirectory, "BclShim.h");
            if (File.Exists(shimSource))
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(cppPath)!, "BclShim.h"), File.ReadAllText(shimSource));

            var compilePsi = new System.Diagnostics.ProcessStartInfo("cmd.exe",
                $"/c \"\"{vcvars}\" && cl /EHsc /Fe:\"{binPath}\" \"{cppPath}\"\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            var compileProc = System.Diagnostics.Process.Start(compilePsi)!;
            var compileOut = compileProc.StandardOutput.ReadToEnd();
            var compileErr = compileProc.StandardError.ReadToEnd();
            compileProc.WaitForExit();
            if (compileProc.ExitCode != 0)
            {
                Console.Error.WriteLine($"  C++ compilation failed:");
                Console.Error.WriteLine(compileOut + compileErr);   // cl reports on stdout
                return 1;
            }
            Console.WriteLine("  C++ compilation successful.");

            // Step 5: Run
            Console.WriteLine("  Step 5: Running...");
            Console.WriteLine();
            var runPsi = new System.Diagnostics.ProcessStartInfo(binPath)
            {
                UseShellExecute = false,
                CreateNoWindow = false
            };
            var runProc = System.Diagnostics.Process.Start(runPsi)!;
            runProc.WaitForExit();
            Console.WriteLine();
            Console.WriteLine($"  Output binary: {binPath}");
            return runProc.ExitCode;
        }

        // Phase 1: wrap an IL2CPP-generated C++ translation unit as a NewCOM component.
        // Appends INewUnknown vtable + ref counting + factory + C-ABI thunks + includes.
        static string WrapAsNewComComponent(string cppCode, List<BasicLang.Compiler.ILReader.ILCppEmitter.ComponentMethod> api, string componentName, bool isControl = false)
        {
            if (api == null || api.Count == 0)
            {
                // No public instance methods; still emit a minimal component.
            }

            // Determine the component class name: first distinct class in api, else componentName.
            string className = componentName;
            if (api != null && api.Count > 0) className = api[0].ClassName;
            if (string.IsNullOrEmpty(className)) className = componentName;

            // Filter to that class's methods.
            var methods = (api ?? new List<BasicLang.Compiler.ILReader.ILCppEmitter.ComponentMethod>())
                .Where(m => m.ClassName == className).ToList();

            var sb = new System.Text.StringBuilder();
            sb.AppendLine(cppCode);
            sb.AppendLine();
            sb.AppendLine("#include \"newcom_abi.h\"");
            sb.AppendLine("#include <cstring>");
            sb.AppendLine("#include <cstdlib>");
            sb.AppendLine("#include <atomic>");
            sb.AppendLine();

            // Forward declarations
            sb.AppendLine($"struct I{className}Vtbl;");
            sb.AppendLine($"struct I{className};");
            sb.AppendLine();

            // Impl struct
            sb.AppendLine($"struct {className}NewComImpl {{");
            sb.AppendLine($"    const I{className}Vtbl* vtbl;");
            sb.AppendLine($"    std::atomic<uint32_t> refCount;");
            sb.AppendLine($"    {className}* instance;");
            sb.AppendLine($"    {className}NewComImpl() : refCount(1), vtbl(nullptr), instance(nullptr) {{}}");
            sb.AppendLine("};");
            sb.AppendLine();

            // VTable struct: QI/AddRef/Release + method slots
            sb.AppendLine($"struct I{className}Vtbl {{");
            sb.AppendLine("    int32_t  (*QueryInterface)(INewUnknown* self, const NewComGUID* iid, void** out);");
            sb.AppendLine("    uint32_t (*AddRef)(INewUnknown* self);");
            sb.AppendLine("    uint32_t (*Release)(INewUnknown* self);");
            foreach (var m in methods)
            {
                string ret = m.ReturnType;
                bool isVoid = ret == "void";
                // NewCOM return type for the slot
                string slotRet;
                if (isVoid) slotRet = "void";
                else if (ret == "std::string") slotRet = "int32_t";
                else slotRet = "int32_t"; // non-void methods return NEWCOM_OK + out param
                // Actually keep numeric returns direct? NewCOM convention: non-void returns int (error) + out param.
                // We'll make ALL non-void return int32_t (NEWCOM_OK) with an out param.
                var paramList = new List<string>();
                // self is implicit in vtable (first arg self)
                foreach (var p in m.ParamTypes)
                {
                    string pt = MapCppToNewComParam(p);
                    paramList.Add($"{pt}");
                }
                if (!isVoid)
                {
                    string outType = MapCppToNewComOut(ret);
                    paramList.Add($"{outType}");
                }
                string paramsStr = string.Join(", ", paramList.Select((t, i) => $"{t} a{i}"));
                // vtable slot signature includes self
                string selfParam = $"I{className}* self";
                string fullParams = string.IsNullOrEmpty(paramsStr) ? selfParam : selfParam + ", " + paramsStr;
                sb.AppendLine($"    {slotRet} (*{m.MethodName})({fullParams});");
            }
            sb.AppendLine("};");
            sb.AppendLine();

            // Interface struct (vtable pointer only; QI/AddRef/Release slots live in I{className}Vtbl)
            sb.AppendLine($"struct I{className} {{");
            sb.AppendLine($"    const I{className}Vtbl* vtbl;");
            sb.AppendLine("};");
            sb.AppendLine();

            // QueryInterface/AddRef/Release
            sb.AppendLine($"static int32_t {className}_QI(INewUnknown* self, const NewComGUID* iid, void** out) {{ *out = self; reinterpret_cast<{className}NewComImpl*>(self)->refCount++; return NEWCOM_OK; }}");
            sb.AppendLine($"static uint32_t {className}_AddRef(INewUnknown* self) {{ return ++reinterpret_cast<{className}NewComImpl*>(self)->refCount; }}");
            sb.AppendLine($"static uint32_t {className}_Release(INewUnknown* self) {{");
            sb.AppendLine($"    auto impl = reinterpret_cast<{className}NewComImpl*>(self);");
            sb.AppendLine($"    uint32_t c = --impl->refCount;");
            sb.AppendLine($"    if (c == 0) {{ delete impl->instance; delete impl; }}");
            sb.AppendLine($"    return c;");
            sb.AppendLine("}");
            sb.AppendLine();

            // Method thunks (vtable impls)
            foreach (var m in methods)
            {
                bool isVoid = m.ReturnType == "void";
                // Build param list for thunk signature (self + newcom params)
                var newcomParams = new List<string>();
                for (int i = 0; i < m.ParamTypes.Count; i++)
                {
                    string pt = MapCppToNewComParam(m.ParamTypes[i]);
                    newcomParams.Add($"{pt} a{i}");
                }
                if (!isVoid)
                {
                    string outType = MapCppToNewComOut(m.ReturnType);
                    newcomParams.Add($"{outType} outResult");
                }
                string thunkParams = $"I{className}* self" + (newcomParams.Count > 0 ? ", " + string.Join(", ", newcomParams) : "");
                string thunkRet = isVoid ? "void" : "int32_t";
                sb.AppendLine($"static {thunkRet} {className}_{m.MethodName}Impl({thunkParams}) {{");
                sb.AppendLine($"    auto impl = reinterpret_cast<{className}NewComImpl*>(self);");
                // Convert input params to IL2CPP types for the call
                var callArgs = new List<string>();
                for (int i = 0; i < m.ParamTypes.Count; i++)
                {
                    string cppType = m.ParamTypes[i];
                    if (cppType == "std::string")
                        callArgs.Add($"std::string(a{i} ? a{i} : \"\")");
                    else
                        callArgs.Add($"a{i}");
                }
                string callExpr = $"{className}_{m.MethodName}(impl->instance" + (callArgs.Count > 0 ? ", " + string.Join(", ", callArgs) : "") + ")";
                if (isVoid)
                {
                    sb.AppendLine($"    {callExpr};");
                }
                else if (m.ReturnType == "std::string")
                {
                    sb.AppendLine($"    std::string __r = {callExpr};");
                    sb.AppendLine($"    if (outResult) {{ *outResult = (char*)malloc(__r.size() + 1); strcpy(*outResult, __r.c_str()); }}");
                    sb.AppendLine($"    return NEWCOM_OK;");
                }
                else
                {
                    sb.AppendLine($"    if (outResult) *outResult = {callExpr};");
                    sb.AppendLine($"    return NEWCOM_OK;");
                }
                sb.AppendLine("}");
                sb.AppendLine();
            }

            // Static vtable instance
            sb.AppendLine($"static const I{className}Vtbl g_{className}_vtbl = {{");
            sb.AppendLine($"    {className}_QI,");
            sb.AppendLine($"    {className}_AddRef,");
            sb.AppendLine($"    {className}_Release,");
            foreach (var m in methods)
            {
                sb.AppendLine($"    {className}_{m.MethodName}Impl,");
            }
            sb.AppendLine("};");
            sb.AppendLine();

            // Factory
            sb.AppendLine($"extern \"C\" NEWCOM_EXPORT I{className}* {className}_Create() {{");
            sb.AppendLine($"    auto impl = new {className}NewComImpl();");
            sb.AppendLine($"    impl->instance = new {className}();");
            // call default ctor if exists? _ctor with 0 args not emitted call; struct default. Fine.
            sb.AppendLine($"    impl->vtbl = &g_{className}_vtbl;");
            sb.AppendLine($"    return reinterpret_cast<I{className}*>(impl);");
            sb.AppendLine("}");
            sb.AppendLine();

            // C-ABI thunks
            foreach (var m in methods)
            {
                bool isVoid = m.ReturnType == "void";
                var newcomParams = new List<string>();
                for (int i = 0; i < m.ParamTypes.Count; i++)
                {
                    string pt = MapCppToNewComParam(m.ParamTypes[i]);
                    newcomParams.Add($"{pt} a{i}");
                }
                if (!isVoid)
                {
                    string outType = MapCppToNewComOut(m.ReturnType);
                    newcomParams.Add($"{outType} outResult");
                }
                string thunkSigParams = "void* h" + (newcomParams.Count > 0 ? ", " + string.Join(", ", newcomParams) : "");
                string thunkRet = isVoid ? "void" : "int32_t";
                // vtable call arg list: self + a0.. + (outResult if non-void)
                var callArgs = new List<string> { $"reinterpret_cast<I{className}*>(h)" };
                for (int i = 0; i < m.ParamTypes.Count; i++) callArgs.Add($"a{i}");
                if (!isVoid) callArgs.Add("outResult");
                string callArgsStr = string.Join(", ", callArgs);
                sb.AppendLine($"extern \"C\" NEWCOM_EXPORT {thunkRet} {className}_{m.MethodName}({thunkSigParams}) {{");
                if (isVoid)
                    sb.AppendLine($"    reinterpret_cast<I{className}*>(h)->vtbl->{m.MethodName}({callArgsStr});");
                else
                    sb.AppendLine($"    return reinterpret_cast<I{className}*>(h)->vtbl->{m.MethodName}({callArgsStr});");
                sb.AppendLine("}");
                sb.AppendLine();
            }

            // Release thunk
            sb.AppendLine($"extern \"C\" NEWCOM_EXPORT uint32_t {className}_Release(void* h) {{");
            sb.AppendLine($"    return reinterpret_cast<I{className}*>(h)->vtbl->Release(reinterpret_cast<INewUnknown*>(h));");
            sb.AppendLine("}");

            if (isControl)
            {
                // INewComControl contract stubs. A real control component overrides
                // these (e.g., by exposing a native window handle); defaults are
                // safe no-ops so the host can call them without crashing.
                sb.AppendLine();
                sb.AppendLine($"// ─── INewComControl contract (control-mode component) ─────────────────────");
                sb.AppendLine($"extern \"C\" NEWCOM_EXPORT void* {className}_GetHwnd(void* h) {{ return nullptr; }}");
                sb.AppendLine($"extern \"C\" NEWCOM_EXPORT void {className}_SetParent(void* h, void* parentHwnd) {{ (void)h; (void)parentHwnd; }}");
                sb.AppendLine($"extern \"C\" NEWCOM_EXPORT void {className}_SetBounds(void* h, int32_t x, int32_t y, int32_t w, int32_t hh) {{ (void)h; (void)x; (void)y; (void)w; (void)hh; }}");
                sb.AppendLine($"extern \"C\" NEWCOM_EXPORT void {className}_SetVisible(void* h, int32_t visible) {{ (void)h; (void)visible; }}");
                sb.AppendLine($"extern \"C\" NEWCOM_EXPORT void {className}_SetHost(void* h, void* host) {{ (void)h; (void)host; }}");
                sb.AppendLine($"extern \"C\" NEWCOM_EXPORT void {className}_Paint(void* h, void* hdc) {{ (void)h; (void)hdc; }}");
            }

            return sb.ToString();
        }

        static string GenerateNewComBinding(string componentName, List<BasicLang.Compiler.ILReader.ILCppEmitter.ComponentMethod> api)
        {
            var methods = (api ?? new List<BasicLang.Compiler.ILReader.ILCppEmitter.ComponentMethod>())
                .Where(m => m.ClassName == (api != null && api.Count > 0 ? api[0].ClassName : componentName)).ToList();
            string className = methods.Count > 0 ? methods[0].ClassName : componentName;

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"' {componentName}.bas - BasicLang binding for NewCOM {componentName} component");
            sb.AppendLine($"' Auto-generated by BasicLang IL2CPP component mode.");
            sb.AppendLine();
            // Declare functions
            sb.AppendLine($"Declare Function {componentName}_Create Lib \"{componentName}_newcom\" () As Integer");
            foreach (var m in methods)
            {
                bool isVoid = m.ReturnType == "void";
                // Build param list for the C ABI (h + params + outResult if non-void)
                var pars = new List<string>();
                for (int i = 0; i < m.ParamTypes.Count; i++)
                {
                    string bt = CppToBasicType(m.ParamTypes[i]);
                    pars.Add($"arg{i} As {bt}");
                }
                if (isVoid)
                {
                    sb.AppendLine($"Declare Sub {componentName}_{m.MethodName} Lib \"{componentName}_newcom\" (h As Integer" +
                        (pars.Count > 0 ? ", " + string.Join(", ", pars) : "") + ")");
                }
                else
                {
                    string retBt = CppToBasicType(m.ReturnType);
                    // out result param
                    string outParam = retBt == "String" ? "ByRef outResult As String" : $"ByRef outResult As {retBt}";
                    var allPars = new List<string> { "h As Integer" };
                    allPars.AddRange(pars);
                    allPars.Add(outParam);
                    sb.AppendLine($"Declare Function {componentName}_{m.MethodName} Lib \"{componentName}_newcom\" ({string.Join(", ", allPars)}) As Integer");
                }
            }
            sb.AppendLine($"Declare Sub {componentName}_Release Lib \"{componentName}_newcom\" (h As Integer)");
            sb.AppendLine();
            // Wrapper class
            sb.AppendLine($"Class {className}");
            sb.AppendLine($"    Private _handle As Integer");
            sb.AppendLine();
            sb.AppendLine($"    Public Sub New()");
            sb.AppendLine($"        _handle = {componentName}_Create()");
            sb.AppendLine($"    End Sub");
            sb.AppendLine();
            foreach (var m in methods)
            {
                bool isVoid = m.ReturnType == "void";
                if (isVoid)
                {
                    var pars = string.Join(", ", m.ParamTypes.Select((t, i) => $"{ParamName(i)} As {CppToBasicType(t)}"));
                    sb.AppendLine($"    Public Sub {m.MethodName}({pars})");
                    var callArgs = new List<string> { "_handle" };
                    for (int i = 0; i < m.ParamTypes.Count; i++) callArgs.Add(ParamName(i));
                    sb.AppendLine($"        {componentName}_{m.MethodName}({string.Join(", ", callArgs)})");
                    sb.AppendLine($"    End Sub");
                }
                else
                {
                    var pars = string.Join(", ", m.ParamTypes.Select((t, i) => $"{ParamName(i)} As {CppToBasicType(t)}"));
                    string retBt = CppToBasicType(m.ReturnType);
                    sb.AppendLine($"    Public Function {m.MethodName}({pars}) As {retBt}");
                    var callArgs = new List<string> { "_handle" };
                    for (int i = 0; i < m.ParamTypes.Count; i++) callArgs.Add(ParamName(i));
                    sb.AppendLine($"        Dim outResult As {retBt} = Nothing");
                    callArgs.Add("outResult");
                    sb.AppendLine($"        {componentName}_{m.MethodName}({string.Join(", ", callArgs)})");
                    sb.AppendLine($"        Return outResult");
                    sb.AppendLine($"    End Function");
                }
                sb.AppendLine();
            }
            sb.AppendLine($"    Public Sub Close()");
            sb.AppendLine($"        {componentName}_Release(_handle)");
            sb.AppendLine($"        _handle = 0");
            sb.AppendLine($"    End Sub");
            sb.AppendLine($"End Class");
            return sb.ToString();
        }

        static string ParamName(int i) => "arg" + i;

        static string CppToBasicType(string cppType)
        {
            if (cppType == "std::string") return "String";
            if (cppType == "int32_t") return "Integer";
            if (cppType == "int64_t") return "Long";
            if (cppType == "float") return "Single";
            if (cppType == "double") return "Double";
            if (cppType == "bool") return "Boolean";
            if (cppType == "void*") return "Integer";
            return "Integer";
        }

        static string MapCppToNewComParam(string cppType)
        {
            if (cppType == "std::string") return "const char*";
            if (cppType == "int32_t") return "int32_t";
            if (cppType == "int64_t") return "int64_t";
            if (cppType == "float") return "float";
            if (cppType == "double") return "double";
            if (cppType == "bool") return "bool";
            if (cppType == "void*") return "void*";
            return cppType;
        }

        static string MapCppToNewComOut(string cppType)
        {
            if (cppType == "std::string") return "char**";
            if (cppType == "int32_t") return "int32_t*";
            if (cppType == "int64_t") return "int64_t*";
            if (cppType == "float") return "float*";
            if (cppType == "double") return "double*";
            if (cppType == "bool") return "bool*";
            if (cppType == "void*") return "void**";
            return cppType + "*";
        }

        static void DemoSimpleFunction()
        {
            Console.WriteLine("Demo 1: Simple Function with PrintLine");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Function Add(a As Integer, b As Integer) As Integer
    Return a + b
End Function

Sub Main()
    Dim result As Integer
    result = Add(5, 3)
    PrintLine(""The result is:"")
    PrintLine(result)
End Sub
";

            var csharpCode = CompileToCSharp(source, "SimpleFunction");

            Console.WriteLine("Generated C#:");
            Console.WriteLine(csharpCode);
            Console.WriteLine();

            SaveToFile("SimpleFunction.cs", csharpCode);
        }



        // ====================================================================
        // Demo 2: Fibonacci
        // ====================================================================

        static void DemoFibonacci()
        {
            Console.WriteLine("Demo 2: Fibonacci Calculator");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Function Fibonacci(n As Integer) As Integer
    If n <= 1 Then
        Return n
    Else
        Return Fibonacci(n - 1) + Fibonacci(n - 2)
    End If
End Function

Sub Main()
    Dim result As Integer
    result = Fibonacci(10)
End Sub
";

            var csharpCode = CompileToCSharp(source, "Fibonacci");

            Console.WriteLine("Generated C#:");
            Console.WriteLine(csharpCode);
            Console.WriteLine();

            SaveToFile("Fibonacci.cs", csharpCode);
        }

        // ====================================================================
        // Demo 3: Loops
        // ====================================================================

        static void DemoLoops()
        {
            Console.WriteLine("Demo 3: Loop Examples");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Function SumNumbers(n As Integer) As Integer
    Dim sum As Integer
    Dim i As Integer
    
    sum = 0
    
    For i = 1 To n
        sum = sum + i
    Next i
    
    Return sum
End Function

Sub Main()
    Dim total As Integer
    total = SumNumbers(100)
End Sub
";

            var csharpCode = CompileToCSharp(source, "Loops");

            Console.WriteLine("Generated C#:");
            Console.WriteLine(csharpCode);
            Console.WriteLine();

            SaveToFile("Loops.cs", csharpCode);
        }

        // ====================================================================
        // Demo 4: Arrays
        // ====================================================================

        static void DemoArrays()
        {
            Console.WriteLine("Demo 4: Array Processing");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Function FindMax(arr[10] As Integer) As Integer
    Dim max As Integer
    Dim i As Integer
    
    max = arr[0]
    
    For i = 1 To 9
        If arr[i] > max Then
            max = arr[i]
        End If
    Next i
    
    Return max
End Function

Sub Main()
    Dim numbers[10] As Integer
    Dim maximum As Integer
    maximum = FindMax(numbers)
End Sub
";

            var csharpCode = CompileToCSharp(source, "Arrays");

            Console.WriteLine("Generated C#:");
            Console.WriteLine(csharpCode);
            Console.WriteLine();

            SaveToFile("Arrays.cs", csharpCode);
        }

        // ====================================================================
        // Demo 5: Complete Program
        // ====================================================================

        static void DemoCompleteProgram()
        {
            Console.WriteLine("Demo 5: Complete Program with Multiple Functions");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Function IsPrime(n As Integer) As Boolean
    Dim i As Integer
    
    If n <= 1 Then
        Return False
    End If
    
    If n <= 3 Then
        Return True
    End If
    
    For i = 2 To n \ 2
        If n % i = 0 Then
            Return False
        End If
    Next i
    
    Return True
End Function

Function CountPrimes(max As Integer) As Integer
    Dim count As Integer
    Dim i As Integer
    
    count = 0
    
    For i = 2 To max
        If IsPrime(i) Then
            count = count + 1
        End If
    Next i
    
    Return count
End Function

Sub Main()
    Dim primeCount As Integer
    primeCount = CountPrimes(100)
End Sub
";

            var csharpCode = CompileToCSharp(source, "PrimeCounter");

            Console.WriteLine("Generated C#:");
            Console.WriteLine(csharpCode);
            Console.WriteLine();

            SaveToFile("PrimeCounter.cs", csharpCode);
        }

        // ====================================================================
        // Demo 6: String Operations
        // ====================================================================

        static void DemoStringOperations()
        {
            Console.WriteLine("Demo 6: String Operations");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Sub Main()
    Dim text As String
    Dim length As Integer
    Dim upper As String
    Dim lower As String
    Dim sub1 As String
    Dim sub2 As String
    Dim sub3 As String
    Dim trimmed As String
    Dim pos As Integer
    Dim replaced As String

    text = ""  Hello World  ""
    trimmed = Trim(text)
    length = Len(trimmed)
    upper = UCase(trimmed)
    lower = LCase(trimmed)
    sub1 = Left(trimmed, 5)
    sub2 = Right(trimmed, 5)
    sub3 = Mid(trimmed, 7, 5)
    pos = InStr(trimmed, ""World"")
    replaced = Replace(trimmed, ""World"", ""BasicLang"")

    PrintLine(trimmed)
    PrintLine(length)
    PrintLine(upper)
    PrintLine(lower)
    PrintLine(sub1)
    PrintLine(sub2)
    PrintLine(sub3)
    PrintLine(pos)
    PrintLine(replaced)
End Sub
";

            var csharpCode = CompileToCSharp(source, "StringOps");

            Console.WriteLine("Generated C#:");
            Console.WriteLine(csharpCode);
            Console.WriteLine();

            SaveToFile("StringOps.cs", csharpCode);
        }

        // ====================================================================
        // Demo 7: Math Operations
        // ====================================================================

        static void DemoMathOperations()
        {
            Console.WriteLine("Demo 7: Math Operations");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Sub Main()
    Dim x As Double
    Dim y As Double
    Dim result As Double

    x = -5.5
    y = 2.0

    PrintLine(Abs(x))
    PrintLine(Sqrt(16.0))
    PrintLine(Pow(2.0, 8.0))
    PrintLine(Floor(3.7))
    PrintLine(Ceiling(3.2))
    PrintLine(Round(3.5))
    PrintLine(Min(x, y))
    PrintLine(Max(x, y))
    PrintLine(Sin(0.0))
    PrintLine(Cos(0.0))
    PrintLine(Log(2.718281828))
    PrintLine(Exp(1.0))
End Sub
";

            var csharpCode = CompileToCSharp(source, "MathOps");

            Console.WriteLine("Generated C#:");
            Console.WriteLine(csharpCode);
            Console.WriteLine();

            SaveToFile("MathOps.cs", csharpCode);
        }

        // ====================================================================
        // Demo 8: Type Conversion
        // ====================================================================

        static void DemoTypeConversion()
        {
            Console.WriteLine("Demo 8: Type Conversion");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Sub Main()
    Dim strNum As String
    Dim intVal As Integer
    Dim dblVal As Double
    Dim strResult As String
    Dim boolVal As Boolean

    strNum = ""42""
    intVal = CInt(strNum)
    dblVal = CDbl(""3.14159"")
    strResult = CStr(intVal)
    boolVal = CBool(1)

    PrintLine(intVal)
    PrintLine(dblVal)
    PrintLine(strResult)
    PrintLine(boolVal)
End Sub
";

            var csharpCode = CompileToCSharp(source, "ConversionOps");

            Console.WriteLine("Generated C#:");
            Console.WriteLine(csharpCode);
            Console.WriteLine();

            SaveToFile("ConversionOps.cs", csharpCode);
        }

        // ====================================================================
        // Demo 9: Array Bounds and String Concatenation
        // ====================================================================

        static void DemoArrayBoundsAndConcat()
        {
            Console.WriteLine("Demo 9: Array Bounds and String Concatenation");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Sub Main()
    Dim arr[5] As Integer
    Dim lower As Integer
    Dim upper As Integer
    Dim greeting As String
    Dim name As String
    Dim message As String

    lower = LBound(arr)
    upper = UBound(arr)

    name = ""World""
    greeting = ""Hello, "" & name & ""!""

    PrintLine(lower)
    PrintLine(upper)
    PrintLine(greeting)
End Sub
";

            var csharpCode = CompileToCSharp(source, "ArrayBoundsConcat");

            Console.WriteLine("Generated C#:");
            Console.WriteLine(csharpCode);
            Console.WriteLine();

            SaveToFile("ArrayBoundsConcat.cs", csharpCode);
        }

        // ====================================================================
        // Demo 10: Select Case
        // ====================================================================

        static void DemoSelectCase()
        {
            Console.WriteLine("Demo 10: Select Case");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Function GetDayName(day As Integer) As String
    Dim result As String

    Select Case day
        Case 1
            result = ""Monday""
        Case 2
            result = ""Tuesday""
        Case 3
            result = ""Wednesday""
        Case 4
            result = ""Thursday""
        Case 5
            result = ""Friday""
        Case Else
            result = ""Weekend""
    End Select

    Return result
End Function

Sub Main()
    PrintLine(GetDayName(1))
    PrintLine(GetDayName(3))
    PrintLine(GetDayName(6))
End Sub
";

            var csharpCode = CompileToCSharp(source, "SelectCaseDemo");

            Console.WriteLine("Generated C#:");
            Console.WriteLine(csharpCode);
            Console.WriteLine();

            SaveToFile("SelectCaseDemo.cs", csharpCode);
        }

        // ====================================================================
        // Demo 11: Exit Statements
        // ====================================================================

        static void DemoExitStatements()
        {
            Console.WriteLine("Demo 11: Exit Statements");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Function FindFirst(arr[10] As Integer, target As Integer) As Integer
    Dim i As Integer
    Dim result As Integer

    result = -1

    For i = 0 To 9
        If arr[i] = target Then
            result = i
            Exit For
        End If
    Next i

    Return result
End Function

Sub Main()
    Dim numbers[10] As Integer
    Dim found As Integer

    numbers[0] = 5
    numbers[1] = 10
    numbers[2] = 15
    numbers[3] = 20
    numbers[4] = 25
    numbers[5] = 30
    numbers[6] = 35
    numbers[7] = 40
    numbers[8] = 45
    numbers[9] = 50

    found = FindFirst(numbers, 25)
    PrintLine(found)

    found = FindFirst(numbers, 100)
    PrintLine(found)
End Sub
";

            var csharpCode = CompileToCSharp(source, "ExitStatements");

            Console.WriteLine("Generated C#:");
            Console.WriteLine(csharpCode);
            Console.WriteLine();

            SaveToFile("ExitStatements.cs", csharpCode);
        }

        // ====================================================================
        // Demo 12: Do...Loop Variations
        // ====================================================================

        static void DemoDoLoopVariations()
        {
            Console.WriteLine("Demo 12: Do...Loop Variations");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Sub Main()
    Dim count As Integer

    PrintLine(""Do While...Loop (condition at start):"")
    count = 1
    Do While count <= 3
        PrintLine(count)
        count = count + 1
    Loop

    PrintLine(""Do Until...Loop (condition at start):"")
    count = 1
    Do Until count > 3
        PrintLine(count)
        count = count + 1
    Loop

    PrintLine(""Do...Loop While (condition at end):"")
    count = 1
    Do
        PrintLine(count)
        count = count + 1
    Loop While count <= 3

    PrintLine(""Do...Loop Until (condition at end):"")
    count = 1
    Do
        PrintLine(count)
        count = count + 1
    Loop Until count > 3
End Sub
";

            var csharpCode = CompileToCSharp(source, "DoLoopDemo");

            Console.WriteLine("Generated C#:");
            Console.WriteLine(csharpCode);
            Console.WriteLine();

            SaveToFile("DoLoopDemo.cs", csharpCode);
        }

        // ====================================================================
        // Demo 13: Random Numbers
        // ====================================================================

        static void DemoRandomNumbers()
        {
            Console.WriteLine("Demo 13: Random Numbers");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Sub Main()
    Dim i As Integer
    Dim rand As Double
    Dim diceRoll As Integer

    PrintLine(""Random numbers (0 to 1):"")
    For i = 1 To 5
        rand = Rnd()
        PrintLine(rand)
    Next i

    PrintLine(""Simulated dice rolls:"")
    For i = 1 To 6
        diceRoll = CInt(Floor(Rnd() * 6.0)) + 1
        PrintLine(diceRoll)
    Next i
End Sub
";

            var csharpCode = CompileToCSharp(source, "RandomDemo");

            Console.WriteLine("Generated C#:");
            Console.WriteLine(csharpCode);
            Console.WriteLine();

            SaveToFile("RandomDemo.cs", csharpCode);
        }

        // ====================================================================
        // Demo 14: C++ Backend
        // ====================================================================

        static void DemoCppBackend()
        {
            Console.WriteLine("Demo 14: C++ Backend (Multi-Target)");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Function Factorial(n As Integer) As Integer
    If n <= 1 Then
        Return 1
    Else
        Return n * Factorial(n - 1)
    End If
End Function

Sub Main()
    Dim result As Integer
    result = Factorial(5)
    PrintLine(result)
End Sub
";

            var cppCode = CompileToCpp(source, "FactorialCpp");

            Console.WriteLine("Generated C++:");
            Console.WriteLine(cppCode);
            Console.WriteLine();

            SaveToFile("Factorial.cpp", cppCode);
        }

        // ====================================================================
        // Demo 15: LLVM Backend
        // ====================================================================

        static void DemoLLVMBackend()
        {
            Console.WriteLine("Demo 15: LLVM IR Backend (Native Compilation)");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Function Square(x As Integer) As Integer
    Return x * x
End Function

Function SumSquares(n As Integer) As Integer
    Dim sum As Integer
    Dim i As Integer

    sum = 0
    For i = 1 To n
        sum = sum + Square(i)
    Next i

    Return sum
End Function

Sub Main()
    Dim result As Integer
    result = SumSquares(5)
    PrintLine(result)
End Sub
";

            var llvmCode = CompileToLLVM(source, "SumSquares");

            Console.WriteLine("Generated LLVM IR:");
            Console.WriteLine(llvmCode);
            Console.WriteLine();

            SaveToFile("SumSquares.ll", llvmCode);
        }

        // ====================================================================
        // Demo 16: MSIL Backend
        // ====================================================================

        static void DemoMSILBackend()
        {
            Console.WriteLine("Demo 16: MSIL Backend (.NET IL Assembly)");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
Function Multiply2(x As Integer) As Integer
    Return x * 2
End Function

Function AddDoubled(a As Integer, b As Integer) As Integer
    Dim result As Integer
    result = Multiply2(a) + Multiply2(b)
    Return result
End Function

Sub Main()
    Dim x As Integer
    Dim y As Integer
    Dim result As Integer

    x = 5
    y = 10
    result = AddDoubled(x, y)
    PrintLine(result)
End Sub
";

            var msilCode = CompileToMSIL(source, "DoubleSumDemo");

            Console.WriteLine("Generated MSIL:");
            Console.WriteLine(msilCode);
            Console.WriteLine();

            SaveToFile("DoubleSumDemo.il", msilCode);
        }

        // ====================================================================
        // Demo 17: Standard Library Abstraction
        // ====================================================================

        static void DemoStdLibAbstraction()
        {
            Console.WriteLine("Demo 17: Standard Library Abstraction (Multi-Backend)");
            Console.WriteLine("-".PadRight(70, '-'));

            // Initialize the registry
            StdLibRegistry.Initialize();

            // Show support matrix
            Console.WriteLine(StdLibRegistry.GenerateSupportMatrix());
            Console.WriteLine();

            // Demo stdlib functions across backends
            Console.WriteLine("Sample Stdlib Emissions by Backend:");
            Console.WriteLine("-".PadRight(40, '-'));

            var testFunctions = new[] { "PrintLine", "Sqrt", "Abs", "Len", "CInt" };
            var targets = new[] { TargetPlatform.CSharp, TargetPlatform.Cpp, TargetPlatform.LLVM, TargetPlatform.MSIL };

            foreach (var func in testFunctions)
            {
                Console.WriteLine($"\n{func}():");
                foreach (var target in targets)
                {
                    if (StdLibRegistry.CanHandle(target, func))
                    {
                        var emission = StdLibRegistry.EmitCall(target, func, "value");
                        Console.WriteLine($"  {target,-8}: {emission}");
                    }
                }
            }

            Console.WriteLine();

            // Show inline implementations for C++
            Console.WriteLine("\nC++ Inline Helper Functions:");
            Console.WriteLine("-".PadRight(40, '-'));

            var cppHelpers = new[] { "UCase", "LCase", "Trim", "Replace" };
            foreach (var func in cppHelpers)
            {
                var impl = StdLibRegistry.GetInlineImplementation(TargetPlatform.Cpp, func);
                if (!string.IsNullOrEmpty(impl))
                {
                    Console.WriteLine($"// {func}");
                    Console.WriteLine(impl.Trim());
                    Console.WriteLine();
                }
            }

            // Demo: Compile a program using stdlib to all backends
            Console.WriteLine("\nCompiling Stdlib Demo to All Backends:");
            Console.WriteLine("-".PadRight(40, '-'));

            string source = @"
Sub Main()
    Dim x As Double
    Dim result As Double

    x = 16.0
    result = Sqrt(x)
    PrintLine(result)

    result = Abs(-5.5)
    PrintLine(result)

    result = Pow(2, 8)
    PrintLine(result)
End Sub
";

            // Compile to C#
            var csharpCode = CompileToCSharp(source, "StdLibDemo");
            if (csharpCode != null)
            {
                Console.WriteLine("\n--- C# Output ---");
                Console.WriteLine(csharpCode.Substring(0, Math.Min(500, csharpCode.Length)) + "...");
                SaveToFile("StdLibDemo.cs", csharpCode);
            }

            // Compile to C++
            var cppCode = CompileToCpp(source, "StdLibDemo");
            if (cppCode != null)
            {
                Console.WriteLine("\n--- C++ Output ---");
                Console.WriteLine(cppCode.Substring(0, Math.Min(500, cppCode.Length)) + "...");
                SaveToFile("StdLibDemo.cpp", cppCode);
            }

            // Compile to LLVM
            var llvmCode = CompileToLLVM(source, "StdLibDemo");
            if (llvmCode != null)
            {
                Console.WriteLine("\n--- LLVM IR Output ---");
                Console.WriteLine(llvmCode.Substring(0, Math.Min(800, llvmCode.Length)) + "...");
                SaveToFile("StdLibDemo.ll", llvmCode);
            }

            // Compile to MSIL
            var msilCode = CompileToMSIL(source, "StdLibDemo");
            if (msilCode != null)
            {
                Console.WriteLine("\n--- MSIL Output ---");
                Console.WriteLine(msilCode.Substring(0, Math.Min(800, msilCode.Length)) + "...");
                SaveToFile("StdLibDemo.il", msilCode);
            }

            Console.WriteLine();
        }

        // ====================================================================
        // Demo 18: Platform Externs
        // ====================================================================

        static void DemoPlatformExterns()
        {
            Console.WriteLine("Demo 18: Platform Externs (Native API Bindings)");
            Console.WriteLine("-".PadRight(70, '-'));

            // Demo: Parsing extern declarations
            Console.WriteLine("Platform externs allow declaring native APIs with per-backend implementations.");
            Console.WriteLine();

            string source = @"
' Platform extern declaration - maps to native APIs per backend
Extern Function ShowMessage(text As String) As Integer
    CSharp: ""System.Windows.Forms.MessageBox.Show""
    Cpp: ""MessageBoxA""
    LLVM: ""@printf""
    MSIL: ""System.Console::WriteLine""
End Extern

Extern Function GetCurrentTime() As Integer
    CSharp: ""Environment.TickCount""
    Cpp: ""time(nullptr)""
End Extern

Sub Main()
    Dim result As Integer
    result = ShowMessage(""Hello from BasicLang!"")
    PrintLine(""Message result: "")
    PrintLine(result)
End Sub
";

            Console.WriteLine("Source code with extern declarations:");
            Console.WriteLine("-".PadRight(40, '-'));
            Console.WriteLine(source);

            // Parse and show the AST
            try
            {
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();
                Console.WriteLine($"✓ Lexical analysis: {tokens.Count} tokens");

                // Show extern-related tokens
                Console.WriteLine("\nExtern-related tokens:");
                foreach (var token in tokens.Where(t =>
                    t.Type == TokenType.Extern ||
                    t.Type == TokenType.EndExtern ||
                    (t.Value?.ToString()?.Contains("CSharp") == true) ||
                    (t.Value?.ToString()?.Contains("Cpp") == true) ||
                    (t.Value?.ToString()?.Contains("LLVM") == true) ||
                    (t.Value?.ToString()?.Contains("MSIL") == true)))
                {
                    Console.WriteLine($"  {token.Type}: {token.Value}");
                }

                var parser = new Parser(tokens);
                var ast = parser.Parse();
                Console.WriteLine($"✓ Parsing: AST with {ast.Declarations.Count} declarations");

                // Count externs
                var externCount = ast.Declarations.Count(d => d is ExternDeclarationNode);
                Console.WriteLine($"  - {externCount} extern declaration(s)");

                // Show extern details
                foreach (var decl in ast.Declarations.OfType<ExternDeclarationNode>())
                {
                    Console.WriteLine($"\n  Extern {(decl.IsFunction ? "Function" : "Sub")} {decl.Name}:");
                    Console.WriteLine($"    Parameters: {decl.Parameters.Count}");
                    if (decl.IsFunction)
                    {
                        Console.WriteLine($"    Return Type: {decl.ReturnType?.Name ?? "Void"}");
                    }
                    Console.WriteLine($"    Platform Implementations:");
                    foreach (var impl in decl.PlatformImplementations)
                    {
                        Console.WriteLine($"      {impl.Key}: {impl.Value}");
                    }
                }

                // Semantic analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);

                if (semanticSuccess)
                {
                    Console.WriteLine($"✓ Semantic analysis passed");
                }
                else
                {
                    Console.WriteLine("✗ Semantic analysis failed:");
                    foreach (var error in semanticAnalyzer.Errors)
                    {
                        Console.WriteLine($"  {error}");
                    }
                }

                // IR generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, "PlatformExterns");
                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions, {irModule.ExternDeclarations.Count} externs");

                // Show IR externs
                Console.WriteLine("\nIR Extern Declarations:");
                foreach (var externDecl in irModule.ExternDeclarations.Values)
                {
                    Console.WriteLine($"  {externDecl.Name}: {externDecl.PlatformImplementations.Count} platform(s)");
                }

                // Generate code for each backend and show how extern is handled
                Console.WriteLine("\n" + "-".PadRight(40, '-'));
                Console.WriteLine("Generated Code Snippets (extern calls):");
                Console.WriteLine("-".PadRight(40, '-'));

                // C# output
                var csharpCode = CompileToCSharp(source, "PlatformExterns");
                if (csharpCode != null)
                {
                    Console.WriteLine("\n--- C# Output ---");
                    var snippet = ExtractExternCallSnippet(csharpCode, "ShowMessage");
                    Console.WriteLine(snippet ?? csharpCode.Substring(0, Math.Min(400, csharpCode.Length)) + "...");
                    SaveToFile("PlatformExterns.cs", csharpCode);
                }

                // C++ output
                var cppCode = CompileToCpp(source, "PlatformExterns");
                if (cppCode != null)
                {
                    Console.WriteLine("\n--- C++ Output ---");
                    var snippet = ExtractExternCallSnippet(cppCode, "ShowMessage");
                    Console.WriteLine(snippet ?? cppCode.Substring(0, Math.Min(400, cppCode.Length)) + "...");
                    SaveToFile("PlatformExterns.cpp", cppCode);
                }

                // LLVM output
                var llvmCode = CompileToLLVM(source, "PlatformExterns");
                if (llvmCode != null)
                {
                    Console.WriteLine("\n--- LLVM IR Output ---");
                    var snippet = ExtractExternCallSnippet(llvmCode, "ShowMessage");
                    Console.WriteLine(snippet ?? llvmCode.Substring(0, Math.Min(400, llvmCode.Length)) + "...");
                    SaveToFile("PlatformExterns.ll", llvmCode);
                }

                // MSIL output
                var msilCode = CompileToMSIL(source, "PlatformExterns");
                if (msilCode != null)
                {
                    Console.WriteLine("\n--- MSIL Output ---");
                    var snippet = ExtractExternCallSnippet(msilCode, "ShowMessage");
                    Console.WriteLine(snippet ?? msilCode.Substring(0, Math.Min(400, msilCode.Length)) + "...");
                    SaveToFile("PlatformExterns.il", msilCode);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine();
        }

        static string ExtractExternCallSnippet(string code, string functionName)
        {
            // Try to find a snippet containing the extern call
            var lines = code.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Contains(functionName) || lines[i].Contains("ShowMessage"))
                {
                    // Return context around this line
                    int start = Math.Max(0, i - 2);
                    int end = Math.Min(lines.Length - 1, i + 2);
                    return string.Join("\n", lines.Skip(start).Take(end - start + 1));
                }
            }
            return null;
        }

        // ====================================================================
        // Demo 19: OOP Features (Classes, Constructors, Properties, Inheritance)
        // ====================================================================

        static void DemoOOPFeatures()
        {
            Console.WriteLine("Demo 19: OOP Features (Classes, Constructors, Properties, Inheritance)");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
' Base class with constructor, properties, and methods
Class Person
    Private _name As String
    Private _age As Integer

    ' Constructor
    Sub New(name As String, age As Integer)
        _name = name
        _age = age
    End Sub

    ' Property with Get and Set
    Property Name As String
        Get
            Return _name
        End Get
        Set(value As String)
            _name = value
        End Set
    End Property

    ' Read-only style property (only Get)
    Property Age As Integer
        Get
            Return _age
        End Get
        Set(value As Integer)
            _age = value
        End Set
    End Property

    ' Method using Me reference
    Public Function GetInfo() As String
        Return Me.Name & "" is "" & CStr(Me.Age) & "" years old""
    End Function

    ' Virtual method to get a greeting
    Public Overridable Function Greet() As String
        Return ""Hello, I am "" & _name
    End Function

    ' Static factory method
    Public Shared Function CreateDefault() As Person
        Return New Person(""Unknown"", 0)
    End Function
End Class

' Derived class with inheritance
Class Employee Inherits Person
    Private _department As String

    ' Constructor calling base constructor
    Sub New(name As String, age As Integer, dept As String)
        MyBase.New(name, age)
        _department = dept
    End Sub

    ' Property for department
    Property Department As String
        Get
            Return _department
        End Get
        Set(value As String)
            _department = value
        End Set
    End Property

    ' Override virtual method
    Public Overrides Function Greet() As String
        Return MyBase.Greet() & "" from "" & _department
    End Function
End Class

Sub Main()
    ' Create instances
    Dim person As Person
    Dim employee As Employee

    person = New Person(""John"", 30)
    employee = New Employee(""Jane"", 25, ""Engineering"")

    ' Use properties
    PrintLine(person.Name)
    PrintLine(person.Age)

    ' Use Me reference in method
    PrintLine(person.GetInfo())

    ' Modify via property
    person.Name = ""Johnny""
    PrintLine(person.Name)

    ' Use inherited class with properties
    PrintLine(employee.Department)
    PrintLine(employee.Greet())

    ' Static method call
    Dim defaultPerson As Person
    defaultPerson = Person.CreateDefault()
End Sub
";

            Console.WriteLine("Source code with OOP features:");
            Console.WriteLine("-".PadRight(40, '-'));
            Console.WriteLine(source);

            try
            {
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();
                Console.WriteLine($"✓ Lexical analysis: {tokens.Count} tokens");

                // Show OOP-related tokens
                Console.WriteLine("\nOOP-related tokens:");
                foreach (var token in tokens.Where(t =>
                    t.Type == TokenType.Class ||
                    t.Type == TokenType.EndClass ||
                    t.Type == TokenType.Inherits ||
                    t.Type == TokenType.Property ||
                    t.Type == TokenType.EndProperty ||
                    t.Type == TokenType.Get ||
                    t.Type == TokenType.EndGet ||
                    t.Type == TokenType.Set ||
                    t.Type == TokenType.EndSet ||
                    t.Type == TokenType.Me ||
                    t.Type == TokenType.MyBase ||
                    t.Type == TokenType.Shared ||
                    t.Type == TokenType.Overridable ||
                    t.Type == TokenType.Overrides))
                {
                    Console.WriteLine($"  {token.Type}: {token.Value}");
                }

                var parser = new Parser(tokens);
                var ast = parser.Parse();
                Console.WriteLine($"✓ Parsing: AST with {ast.Declarations.Count} declarations");

                // Count classes
                var classCount = ast.Declarations.Count(d => d is ClassNode);
                Console.WriteLine($"  - {classCount} class declaration(s)");

                // Show class details
                foreach (var decl in ast.Declarations.OfType<ClassNode>())
                {
                    Console.WriteLine($"\n  Class {decl.Name}:");
                    if (!string.IsNullOrEmpty(decl.BaseClass))
                    {
                        Console.WriteLine($"    Inherits: {decl.BaseClass}");
                    }
                    Console.WriteLine($"    Members: {decl.Members.Count}");

                    // Count member types
                    var constructorCount = decl.Members.Count(m => m is ConstructorNode);
                    var propertyCount = decl.Members.Count(m => m is PropertyNode);
                    var methodCount = decl.Members.Count(m => m is FunctionNode || m is SubroutineNode);
                    var fieldCount = decl.Members.Count(m => m is VariableDeclarationNode);

                    Console.WriteLine($"      - {constructorCount} constructor(s)");
                    Console.WriteLine($"      - {propertyCount} property/properties");
                    Console.WriteLine($"      - {methodCount} method(s)");
                    Console.WriteLine($"      - {fieldCount} field(s)");
                }

                // Semantic analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);

                if (semanticSuccess)
                {
                    Console.WriteLine($"✓ Semantic analysis passed");
                }
                else
                {
                    Console.WriteLine("✗ Semantic analysis failed:");
                    foreach (var error in semanticAnalyzer.Errors)
                    {
                        Console.WriteLine($"  {error}");
                    }
                }

                // IR generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, "OOPFeatures");
                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions, {irModule.Classes.Count} classes");

                // Show IR class info
                Console.WriteLine("\nIR Class Structures:");
                foreach (var irClass in irModule.Classes.Values)
                {
                    Console.WriteLine($"  {irClass.Name}:");
                    Console.WriteLine($"    Base: {irClass.BaseClass ?? "(none)"}");
                    Console.WriteLine($"    Fields: {irClass.Fields.Count}");
                    Console.WriteLine($"    Constructors: {irClass.Constructors.Count}");
                    Console.WriteLine($"    Properties: {irClass.Properties.Count}");
                    Console.WriteLine($"    Methods: {irClass.Methods.Count}");
                }

                // Generate C# code
                Console.WriteLine("\n" + "-".PadRight(40, '-'));
                Console.WriteLine("Generated C# Code:");
                Console.WriteLine("-".PadRight(40, '-'));

                var csharpCode = CompileToCSharp(source, "OOPFeatures");
                if (csharpCode != null)
                {
                    Console.WriteLine(csharpCode);
                    SaveToFile("OOPFeatures.cs", csharpCode);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine();
        }

        // ====================================================================
        // Demo 20: Advanced Language Features (Generics, Lambdas, Exception Handling)
        // ====================================================================

        static void DemoAdvancedFeatures()
        {
            Console.WriteLine("Demo 20: Advanced Language Features (Generics, Lambdas, Exception Handling)");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
' ============================================
' Demo: Generics, Lambdas, and Exception Handling
' ============================================

' Generic class definition
Class Stack(Of T)
    Private items(100) As T
    Private count As Integer

    Sub New()
        count = 0
    End Sub

    Sub Push(item As T)
        items(count) = item
        count = count + 1
    End Sub

    Function Pop() As T
        count = count - 1
        Return items(count)
    End Function

    Function IsEmpty() As Boolean
        Return count = 0
    End Function
End Class

' Generic function
Function Max(Of T)(a As T, b As T) As T
    If a > b Then
        Return a
    Else
        Return b
    End If
End Function

' Function that demonstrates exception handling
Sub ProcessData(value As Integer)
    Try
        If value < 0 Then
            Throw New Exception(""Value cannot be negative"")
        End If
        PrintLine(""Processing: "" & Str(value))
    Catch ex As Exception
        PrintLine(""Error: "" & ex.Message)
    Finally
        PrintLine(""Cleanup complete"")
    End Try
End Sub

' Main program demonstrating all features
Sub Main()
    PrintLine(""=== Generics Demo ==="")

    ' Using generic class
    Dim intStack As Stack(Of Integer)
    intStack = New Stack(Of Integer)()
    intStack.Push(10)
    intStack.Push(20)
    intStack.Push(30)
    PrintLine(""Popped: "" & Str(intStack.Pop()))

    ' Using generic function
    Dim maxVal As Integer
    maxVal = Max(Of Integer)(42, 17)
    PrintLine(""Max value: "" & Str(maxVal))

    PrintLine("""")
    PrintLine(""=== Exception Handling Demo ==="")

    ' Normal processing
    ProcessData(100)

    ' This will throw and catch an exception
    ProcessData(-5)

    PrintLine("""")
    PrintLine(""=== Lambda Demo ==="")

    ' Lambda expressions (conceptual - showing syntax)
    ' Dim square = Function(x As Integer) x * x
    ' Dim doubled = Function(x) x * 2
    PrintLine(""Lambda syntax supported: Function(x) x * 2"")
End Sub
";

            Console.WriteLine("Source code with advanced features:");
            Console.WriteLine("-".PadRight(40, '-'));
            Console.WriteLine(source);

            try
            {
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();
                Console.WriteLine($"✓ Lexical analysis: {tokens.Count} tokens");

                // Show relevant tokens
                Console.WriteLine("\nAdvanced feature tokens found:");
                var relevantTypes = new[] {
                    TokenType.Of, TokenType.Try, TokenType.Catch, TokenType.Finally,
                    TokenType.Throw, TokenType.EndTry, TokenType.Function
                };
                foreach (var token in tokens.Where(t => relevantTypes.Contains(t.Type)))
                {
                    Console.WriteLine($"  {token.Type}: {token.Value ?? token.Lexeme}");
                }

                var parser = new Parser(tokens);
                var ast = parser.Parse();
                Console.WriteLine($"\n✓ Parsing: AST with {ast.Declarations.Count} declarations");

                // Count declarations by type
                var classCount = ast.Declarations.Count(d => d is ClassNode);
                var funcCount = ast.Declarations.Count(d => d is FunctionNode);
                var subCount = ast.Declarations.Count(d => d is SubroutineNode);
                Console.WriteLine($"  - {classCount} class(es)");
                Console.WriteLine($"  - {funcCount} function(s)");
                Console.WriteLine($"  - {subCount} subroutine(s)");

                // Show generic class details
                foreach (var decl in ast.Declarations.OfType<ClassNode>())
                {
                    if (decl.GenericParameters.Count > 0)
                    {
                        Console.WriteLine($"\n  Generic Class: {decl.Name}<{string.Join(", ", decl.GenericParameters)}>");
                    }
                }

                // Show generic function details
                foreach (var decl in ast.Declarations.OfType<FunctionNode>())
                {
                    if (decl.GenericParameters.Count > 0)
                    {
                        Console.WriteLine($"  Generic Function: {decl.Name}<{string.Join(", ", decl.GenericParameters)}>");
                    }
                }

                // Semantic analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);

                if (semanticSuccess)
                {
                    Console.WriteLine($"✓ Semantic analysis passed");
                }
                else
                {
                    Console.WriteLine("✗ Semantic analysis had warnings/errors:");
                    foreach (var error in semanticAnalyzer.Errors.Take(5))
                    {
                        Console.WriteLine($"  {error}");
                    }
                }

                // IR generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, "AdvancedFeatures");
                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions, {irModule.Classes.Count} classes");

                // Show IR info
                Console.WriteLine("\nIR Details:");
                foreach (var func in irModule.Functions)
                {
                    var genericInfo = func.GenericParameters.Count > 0
                        ? $"<{string.Join(", ", func.GenericParameters)}>"
                        : "";
                    Console.WriteLine($"  Function: {func.Name}{genericInfo}");
                }
                foreach (var irClass in irModule.Classes.Values)
                {
                    var genericInfo = irClass.GenericParameters.Count > 0
                        ? $"<{string.Join(", ", irClass.GenericParameters)}>"
                        : "";
                    Console.WriteLine($"  Class: {irClass.Name}{genericInfo}");
                }

                // Generate C# code
                Console.WriteLine("\n" + "-".PadRight(40, '-'));
                Console.WriteLine("Generated C# Code:");
                Console.WriteLine("-".PadRight(40, '-'));

                var csharpCode = CompileToCSharp(source, "AdvancedFeatures");
                if (csharpCode != null)
                {
                    Console.WriteLine(csharpCode);
                    SaveToFile("AdvancedFeatures.cs", csharpCode);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine();
        }

        // ====================================================================
        // Demo 21: Async/Await and Iterators
        // ====================================================================

        static void DemoAsyncAndIterators()
        {
            Console.WriteLine("Demo 21: Async/Await and Iterators");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
' Demo: Async Functions and Iterators

' Async function that simulates an HTTP call
Async Function GetStringAsync(url As String) As String
    Return ""Response from: "" & url
End Function

' Async function example
Async Function FetchDataAsync(url As String) As String
    Dim result As String
    result = Await GetStringAsync(url)
    Return result
End Function

' Async subroutine example
Async Sub ProcessAsync()
    Dim data As String
    data = Await FetchDataAsync(""https://example.com/api"")
    PrintLine(data)
End Sub

' Simple iterator function
Iterator Function CountTo(max As Integer) As Integer
    Dim i As Integer
    For i = 1 To max
        Yield i
    Next
End Function

Sub Main()
    PrintLine(""Async/Await and Iterator Demo"")
    ProcessAsync()
End Sub
";

            Console.WriteLine("Source code with Async/Await and Iterators:");
            Console.WriteLine("-".PadRight(40, '-'));
            Console.WriteLine(source);

            try
            {
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();
                Console.WriteLine($"\n✓ Lexical analysis: {tokens.Count} tokens");

                // Show relevant tokens
                Console.WriteLine("\nAsync/Iterator tokens found:");
                var relevantTypes = new[] {
                    TokenType.Async, TokenType.Await, TokenType.Iterator, TokenType.Yield
                };
                foreach (var token in tokens.Where(t => relevantTypes.Contains(t.Type)))
                {
                    Console.WriteLine($"  {token.Type}: {token.Value ?? token.Lexeme}");
                }

                var parser = new Parser(tokens);
                var ast = parser.Parse();
                Console.WriteLine($"\n✓ Parsing: AST with {ast.Declarations.Count} declarations");

                // Count declarations by type and features
                var asyncFuncs = ast.Declarations.OfType<FunctionNode>().Where(f => f.IsAsync).ToList();
                var asyncSubs = ast.Declarations.OfType<SubroutineNode>().Where(s => s.IsAsync).ToList();
                var iteratorFuncs = ast.Declarations.OfType<FunctionNode>().Where(f => f.IsIterator).ToList();

                Console.WriteLine($"  - {asyncFuncs.Count} async function(s)");
                foreach (var f in asyncFuncs)
                    Console.WriteLine($"      {f.Name}");
                Console.WriteLine($"  - {asyncSubs.Count} async subroutine(s)");
                foreach (var s in asyncSubs)
                    Console.WriteLine($"      {s.Name}");
                Console.WriteLine($"  - {iteratorFuncs.Count} iterator function(s)");
                foreach (var f in iteratorFuncs)
                    Console.WriteLine($"      {f.Name}");

                // Semantic analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);
                Console.WriteLine($"✓ Semantic analysis: {semanticAnalyzer.Errors.Count} errors, {semanticAnalyzer.Errors.Count(e => e.Severity == ErrorSeverity.Warning)} warnings");

                // IR generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, "AsyncIteratorDemo");
                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions");

                // Generate C# code
                Console.WriteLine("\n" + "-".PadRight(40, '-'));
                Console.WriteLine("Generated C# Code:");
                Console.WriteLine("-".PadRight(40, '-'));

                var csharpCode = CompileToCSharp(source, "AsyncIteratorDemo");
                if (csharpCode != null)
                {
                    Console.WriteLine(csharpCode);
                    SaveToFile("AsyncIteratorDemo.cs", csharpCode);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine();
        }

        // ====================================================================
        // Demo 22: Operator Overloading and Namespaces
        // ====================================================================

        static void DemoOperatorOverloading()
        {
            Console.WriteLine("Demo 22: Operator Overloading and Namespaces");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
' Demo: Operator Overloading and Namespaces
' Shows how to define custom operators and organize code in namespaces

Namespace MathLibrary

Class Vector2D
    Private _x As Double
    Private _y As Double

    Sub New(x As Double, y As Double)
        _x = x
        _y = y
    End Sub

    Property X As Double
        Get
            Return _x
        End Get
        Set(value As Double)
            _x = value
        End Set
    End Property

    Property Y As Double
        Get
            Return _y
        End Get
        Set(value As Double)
            _y = value
        End Set
    End Property

    ' Operator overloads
    Public Shared Operator +(left As Vector2D, right As Vector2D) As Vector2D
        Return New Vector2D(left.X + right.X, left.Y + right.Y)
    End Operator

    Public Shared Operator -(left As Vector2D, right As Vector2D) As Vector2D
        Return New Vector2D(left.X - right.X, left.Y - right.Y)
    End Operator

    Public Shared Operator *(vec As Vector2D, scalar As Double) As Vector2D
        Return New Vector2D(vec.X * scalar, vec.Y * scalar)
    End Operator

    Public Overridable Function ToString() As String
        Return ""("" & _x & "", "" & _y & "")""
    End Function
End Class

End Namespace

Sub Main()
    ' Create two vectors
    Dim v1 As Vector2D = New Vector2D(3.0, 4.0)
    Dim v2 As Vector2D = New Vector2D(1.0, 2.0)

    ' Note: Binary operator usage in expressions will be fully supported
    ' after semantic analyzer recognizes operator overloads
    PrintLine(""Vector2D class with operators +, -, * defined"")
    PrintLine(""v1 = "" & v1.ToString())
    PrintLine(""v2 = "" & v2.ToString())
End Sub
";

            try
            {
                // Lexical Analysis
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();
                Console.WriteLine($"✓ Lexical analysis: {tokens.Count} tokens");

                // Parse
                var parser = new Parser(tokens);
                var ast = parser.Parse();
                Console.WriteLine($"✓ Parsing: {ast.Declarations.Count} declarations");

                // Find namespaces and operator declarations
                var namespaces = ast.Declarations.OfType<NamespaceNode>().ToList();
                if (namespaces.Any())
                {
                    Console.WriteLine($"  - {namespaces.Count} namespace(s) declared:");
                    foreach (var ns in namespaces)
                    {
                        Console.WriteLine($"      {ns.Name}");
                        // Find classes in namespace
                        var classesInNs = ns.Members.OfType<ClassNode>().ToList();
                        foreach (var cls in classesInNs)
                        {
                            var operators = cls.Members.OfType<OperatorDeclarationNode>().ToList();
                            Console.WriteLine($"      └─ Class '{cls.Name}' has {operators.Count} operator(s)");
                        }
                    }
                }

                var classes = ast.Declarations.OfType<ClassNode>().ToList();
                foreach (var cls in classes)
                {
                    var operators = cls.Members.OfType<OperatorDeclarationNode>().ToList();
                    if (operators.Any())
                    {
                        Console.WriteLine($"  - Class '{cls.Name}' has {operators.Count} operator(s):");
                        foreach (var op in operators)
                        {
                            Console.WriteLine($"      operator {op.OperatorSymbol}");
                        }
                    }
                }

                // Semantic analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);
                Console.WriteLine($"✓ Semantic analysis: {semanticAnalyzer.Errors.Count} errors");

                // IR generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, "OperatorOverloading");
                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions");

                // Generate C# code
                Console.WriteLine("\n" + "-".PadRight(40, '-'));
                Console.WriteLine("Generated C# Code:");
                Console.WriteLine("-".PadRight(40, '-'));

                var csharpCode = CompileToCSharp(source, "OperatorOverloading");
                if (csharpCode != null)
                {
                    Console.WriteLine(csharpCode);
                    SaveToFile("OperatorOverloading.cs", csharpCode);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine();
        }

        // ====================================================================
        // Demo 23: Interfaces, Enums, and Delegates
        // ====================================================================

        static void DemoInterfacesEnumsDelegates()
        {
            Console.WriteLine("Demo 23: Interfaces, Enums, and Delegates");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
' Demo: Interfaces, Enums, and Delegates

' Define an interface
Interface IShape
    Function GetArea() As Double
    Function GetPerimeter() As Double
End Interface

' Define an enum
Enum Color
    Red
    Green = 5
    Blue
End Enum

Enum DayOfWeek As Integer
    Sunday = 0
    Monday
    Tuesday
    Wednesday
    Thursday
    Friday
    Saturday
End Enum

' Define a delegate
Delegate Function MathOperation(a As Integer, b As Integer) As Integer
Delegate Sub EventHandler(sender As Object, args As String)

' Class implementing interface
Class Circle
    Private _radius As Double

    Sub New(radius As Double)
        _radius = radius
    End Sub

    Public Function GetArea() As Double
        Return 3.14159 * _radius * _radius
    End Function

    Public Function GetPerimeter() As Double
        Return 2 * 3.14159 * _radius
    End Function
End Class

Sub Main()
    Dim circle As Circle = New Circle(5.0)
    PrintLine(""Circle area: "" & circle.GetArea())
    PrintLine(""Circle perimeter: "" & circle.GetPerimeter())
End Sub
";

            try
            {
                // Lexical Analysis
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();
                Console.WriteLine($"✓ Lexical analysis: {tokens.Count} tokens");

                // Parse
                var parser = new Parser(tokens);
                var ast = parser.Parse();
                Console.WriteLine($"✓ Parsing: {ast.Declarations.Count} declarations");

                // Count types
                var interfaces = ast.Declarations.OfType<InterfaceNode>().ToList();
                var enums = ast.Declarations.OfType<EnumNode>().ToList();
                var delegates = ast.Declarations.OfType<DelegateDeclarationNode>().ToList();

                Console.WriteLine($"  - {interfaces.Count} interface(s): {string.Join(", ", interfaces.Select(i => i.Name))}");
                Console.WriteLine($"  - {enums.Count} enum(s): {string.Join(", ", enums.Select(e => e.Name))}");
                Console.WriteLine($"  - {delegates.Count} delegate(s): {string.Join(", ", delegates.Select(d => d.Name))}");

                // Semantic analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);
                Console.WriteLine($"✓ Semantic analysis: {semanticAnalyzer.Errors.Count} errors");

                // IR generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, "InterfacesEnumsDelegates");
                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions, {irModule.Interfaces.Count} interfaces, {irModule.Enums.Count} enums, {irModule.Delegates.Count} delegates");

                // Generate C# code
                Console.WriteLine("\n" + "-".PadRight(40, '-'));
                Console.WriteLine("Generated C# Code:");
                Console.WriteLine("-".PadRight(40, '-'));

                var csharpCode = CompileToCSharp(source, "InterfacesEnumsDelegates");
                if (csharpCode != null)
                {
                    Console.WriteLine(csharpCode);
                    SaveToFile("InterfacesEnumsDelegates.cs", csharpCode);
                }

                // Generate C++ code
                Console.WriteLine("\n" + "-".PadRight(40, '-'));
                Console.WriteLine("Generated C++ Code:");
                Console.WriteLine("-".PadRight(40, '-'));

                var cppCode = CompileToCpp(source, "InterfacesEnumsDelegates");
                if (cppCode != null)
                {
                    Console.WriteLine(cppCode);
                    SaveToFile("InterfacesEnumsDelegates.cpp", cppCode);
                }

                // Generate LLVM IR
                Console.WriteLine("\n" + "-".PadRight(40, '-'));
                Console.WriteLine("Generated LLVM IR:");
                Console.WriteLine("-".PadRight(40, '-'));

                var llvmCode = CompileToLLVM(source, "InterfacesEnumsDelegates");
                if (llvmCode != null)
                {
                    Console.WriteLine(llvmCode);
                    SaveToFile("InterfacesEnumsDelegates.ll", llvmCode);
                }

                // Generate MSIL
                Console.WriteLine("\n" + "-".PadRight(40, '-'));
                Console.WriteLine("Generated MSIL:");
                Console.WriteLine("-".PadRight(40, '-'));

                var msilCode = CompileToMSIL(source, "InterfacesEnumsDelegates");
                if (msilCode != null)
                {
                    Console.WriteLine(msilCode);
                    SaveToFile("InterfacesEnumsDelegates.il", msilCode);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine();
        }

        // ====================================================================
        // Demo 24: Events
        // ====================================================================

        static void DemoEvents()
        {
            Console.WriteLine("Demo 24: Events");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
' Demo: Events in Classes

' Define a delegate for the event
Delegate Sub ClickHandler(sender As Object, x As Integer, y As Integer)
Delegate Sub MessageHandler(message As String)

' Button class with events
Class Button
    Private _text As String

    ' Declare events
    Public Event Click As ClickHandler
    Public Event MouseEnter As MessageHandler

    Sub New(text As String)
        _text = text
    End Sub

    Property Text As String
        Get
            Return _text
        End Get
        Set(value As String)
            _text = value
        End Set
    End Property

    ' Method that raises the Click event
    Public Sub OnClick(x As Integer, y As Integer)
        PrintLine(""Button '"" & _text & ""' clicked at ("" & x & "", "" & y & "")"")
        ' Note: RaiseEvent would invoke the event handlers
    End Sub

    ' Method that raises the MouseEnter event
    Public Sub OnMouseEnter()
        PrintLine(""Mouse entered button '"" & _text & ""'"")
        ' Note: RaiseEvent would invoke the event handlers
    End Sub
End Class

' Main program
Sub Main()
    Dim btn As Button = New Button(""Submit"")

    PrintLine(""Button text: "" & btn.Text)

    ' Simulate events
    btn.OnClick(100, 200)
    btn.OnMouseEnter()
End Sub
";

            try
            {
                // Lexical Analysis
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();
                Console.WriteLine($"✓ Lexical analysis: {tokens.Count} tokens");

                // Parse
                var parser = new Parser(tokens);
                var ast = parser.Parse();
                Console.WriteLine($"✓ Parsing: {ast.Declarations.Count} declarations");

                // Count types
                var delegates = ast.Declarations.OfType<DelegateDeclarationNode>().ToList();
                var classes = ast.Declarations.OfType<ClassNode>().ToList();

                Console.WriteLine($"  - {delegates.Count} delegate(s): {string.Join(", ", delegates.Select(d => d.Name))}");
                Console.WriteLine($"  - {classes.Count} class(es): {string.Join(", ", classes.Select(c => c.Name))}");

                // Semantic analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);
                Console.WriteLine($"✓ Semantic analysis: {semanticAnalyzer.Errors.Count} errors");

                // IR generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, "EventDemo");

                // Count events in classes
                int totalEvents = irModule.Classes.Values.Sum(c => c.Events.Count);
                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions, {irModule.Classes.Count} classes, {totalEvents} events");

                // Generate C# code
                Console.WriteLine("\n" + "-".PadRight(40, '-'));
                Console.WriteLine("Generated C# Code:");
                Console.WriteLine("-".PadRight(40, '-'));

                var csharpCode = CompileToCSharp(source, "EventDemo");
                if (csharpCode != null)
                {
                    Console.WriteLine(csharpCode);
                    SaveToFile("EventDemo.cs", csharpCode);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine();
        }

        // ====================================================================
        // Demo 25: Extension Methods
        // ====================================================================

        static void DemoExtensionMethods()
        {
            Console.WriteLine("Demo 25: Extension Methods");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
' Demo: Extension Methods

' Extension method for Double - squares the value
Extension Function Squared(value As Double) As Double
    Return value * value
End Function

' Extension method for Integer - doubles the value
Extension Function Doubled(value As Integer) As Integer
    Return value + value
End Function

Sub Main()
    Dim num As Integer = 5
    Dim d As Double = 3.5

    PrintLine(""5 doubled: "" & Doubled(num))
    PrintLine(""3.5 squared: "" & Squared(d))
End Sub
";

            try
            {
                // Lexical Analysis
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();
                Console.WriteLine($"✓ Lexical analysis: {tokens.Count} tokens");

                // Parse
                var parser = new Parser(tokens);
                var ast = parser.Parse();
                Console.WriteLine($"✓ Parsing: {ast.Declarations.Count} declarations");

                // Count extension methods
                var extensionMethods = ast.Declarations.OfType<ExtensionMethodNode>().ToList();
                Console.WriteLine($"  - {extensionMethods.Count} extension method(s): {string.Join(", ", extensionMethods.Select(e => e.Method?.Name))}");

                // Semantic analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);
                Console.WriteLine($"✓ Semantic analysis: {semanticAnalyzer.Errors.Count} errors");

                // IR generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, "ExtensionMethods");

                // Count extension methods in IR
                int extMethodCount = irModule.Functions.Count(f => f.IsExtension);
                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions ({extMethodCount} extension methods)");

                // Generate C# code
                Console.WriteLine("\n" + "-".PadRight(40, '-'));
                Console.WriteLine("Generated C# Code:");
                Console.WriteLine("-".PadRight(40, '-'));

                var csharpCode = CompileToCSharp(source, "ExtensionMethods");
                if (csharpCode != null)
                {
                    Console.WriteLine(csharpCode);
                    SaveToFile("ExtensionMethods.cs", csharpCode);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine();
        }

        // ====================================================================
        // Demo 26: LINQ-style Queries
        // ====================================================================

        static void DemoLinqQueries()
        {
            Console.WriteLine("Demo 26: LINQ-style Queries");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
' Demo: LINQ-style Queries
' Note: LINQ tokens are recognized, full method chain generation is in progress

Sub Main()
    Dim numbers[10] As Integer

    ' Initialize array
    numbers[0] = 5
    numbers[1] = 2
    numbers[2] = 8
    numbers[3] = 1
    numbers[4] = 9

    ' LINQ query expression is parsed (tokens recognized)
    ' Full code gen would use method chains like:
    ' numbers.Where(n => n > 5).Select(n => n)

    PrintLine(""LINQ infrastructure is in place"")
    PrintLine(""Query tokens: From, Where, Select, OrderBy, etc."")
End Sub
";

            try
            {
                // Lexical Analysis
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();
                Console.WriteLine($"✓ Lexical analysis: {tokens.Count} tokens");

                // Parse
                var parser = new Parser(tokens);
                var ast = parser.Parse();
                Console.WriteLine($"✓ Parsing: {ast.Declarations.Count} declarations");

                // Semantic analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);
                Console.WriteLine($"✓ Semantic analysis: {semanticAnalyzer.Errors.Count} errors");

                // IR generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, "LinqQueries");
                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions");

                // Generate C# code
                Console.WriteLine("\n" + "-".PadRight(40, '-'));
                Console.WriteLine("Generated C# Code:");
                Console.WriteLine("-".PadRight(40, '-'));

                var csharpCode = CompileToCSharp(source, "LinqQueries");
                if (csharpCode != null)
                {
                    Console.WriteLine(csharpCode);
                    SaveToFile("LinqQueries.cs", csharpCode);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine();
        }

        // ====================================================================
        // Demo 27: Pattern Matching
        // ====================================================================

        static void DemoPatternMatching()
        {
            Console.WriteLine("Demo 27: Pattern Matching");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
' Demo: Pattern Matching with Select Case

Sub Main()
    ' Simple value patterns
    Dim day As Integer = 3
    Select Case day
        Case 1
            PrintLine(""Monday"")
        Case 2
            PrintLine(""Tuesday"")
        Case 3
            PrintLine(""Wednesday"")
        Case 4
            PrintLine(""Thursday"")
        Case 5
            PrintLine(""Friday"")
        Case 6
            PrintLine(""Saturday"")
        Case 7
            PrintLine(""Sunday"")
        Case Else
            PrintLine(""Invalid day"")
    End Select

    ' String pattern matching
    Dim command As String = ""save""
    Select Case command
        Case ""open""
            PrintLine(""Opening file..."")
        Case ""save""
            PrintLine(""Saving file..."")
        Case ""close""
            PrintLine(""Closing file..."")
        Case Else
            PrintLine(""Unknown command"")
    End Select
End Sub
";

            try
            {
                // Lexical Analysis
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();
                Console.WriteLine($"✓ Lexical analysis: {tokens.Count} tokens");

                // Parse
                var parser = new Parser(tokens);
                var ast = parser.Parse();
                Console.WriteLine($"✓ Parsing: {ast.Declarations.Count} declarations");

                // Semantic analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);
                Console.WriteLine($"✓ Semantic analysis: {semanticAnalyzer.Errors.Count} errors");

                // IR generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, "PatternMatching");
                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions");

                // Generate C# code
                Console.WriteLine("\n" + "-".PadRight(40, '-'));
                Console.WriteLine("Generated C# Code:");
                Console.WriteLine("-".PadRight(40, '-'));

                var csharpCode = CompileToCSharp(source, "PatternMatching");
                if (csharpCode != null)
                {
                    Console.WriteLine(csharpCode);
                    SaveToFile("PatternMatching.cs", csharpCode);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine();
        }

        // ====================================================================
        // Demo 28: Optional Parameters, ParamArray, and With Blocks
        // ====================================================================

        static void DemoOptionalAndParamArray()
        {
            Console.WriteLine("Demo 28: Optional Parameters, ParamArray, and With Blocks");
            Console.WriteLine("-".PadRight(70, '-'));

            string source = @"
' Demo: Optional Parameters, ParamArray, and With Block Improvements

' Class to demonstrate With block
Class Person
    Public Name As String
    Public Age As Integer

    Sub New(n As String, a As Integer)
        Name = n
        Age = a
    End Sub
End Class

' Function with optional parameters
Function Greet(name As String, Optional greeting As String = ""Hello"", Optional excited As Boolean = False) As String
    Dim result As String
    result = greeting & "", "" & name
    If excited Then
        result = result & ""!""
    End If
    Return result
End Function

' Function with ParamArray for variable arguments
' Note: ParamArray receives an array, demonstrated via C# code generation
Function Sum(ParamArray numbers As Integer) As Integer
    Return 0
End Function

' Subroutine with ByRef parameter
Sub Increment(ByRef value As Integer)
    value = value + 1
End Sub

Sub Main()
    PrintLine(""=== Optional Parameters Demo ==="")

    ' Using all defaults
    PrintLine(Greet(""World""))

    ' Providing custom greeting
    PrintLine(Greet(""User"", ""Hi""))

    ' Providing all arguments
    PrintLine(Greet(""Developer"", ""Welcome"", True))

    PrintLine("""")
    PrintLine(""=== ParamArray Demo ==="")

    ' ParamArray allows variable number of arguments
    Dim result As Integer
    result = Sum(1, 2, 3)
    PrintLine(result)

    PrintLine("""")
    PrintLine(""=== ByRef Parameter Demo ==="")

    Dim counter As Integer = 10
    PrintLine(counter)
    Increment(counter)
    PrintLine(counter)
End Sub
";

            try
            {
                // Lexical Analysis
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();
                Console.WriteLine($"✓ Lexical analysis: {tokens.Count} tokens");

                // Check for Optional and ParamArray tokens
                var optionalTokens = tokens.Where(t => t.Type == TokenType.Optional).ToList();
                var paramArrayTokens = tokens.Where(t => t.Type == TokenType.ParamArray).ToList();
                var byRefTokens = tokens.Where(t => t.Type == TokenType.ByRef).ToList();

                if (optionalTokens.Count > 0 || paramArrayTokens.Count > 0 || byRefTokens.Count > 0)
                {
                    Console.WriteLine($"  Found: {optionalTokens.Count} Optional, {paramArrayTokens.Count} ParamArray, {byRefTokens.Count} ByRef tokens");
                }

                // Parse
                var parser = new Parser(tokens);
                var ast = parser.Parse();
                Console.WriteLine($"✓ Parsing: {ast.Declarations.Count} declarations");

                // Semantic analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);

                if (semanticSuccess)
                {
                    Console.WriteLine($"✓ Semantic analysis passed");
                }
                else
                {
                    Console.WriteLine($"✗ Semantic analysis had warnings/errors:");
                    foreach (var error in semanticAnalyzer.Errors)
                    {
                        Console.WriteLine($"  {error}");
                    }
                }

                // IR generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, "OptionalParamArray");
                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions");

                // Check IR for optional/paramarray parameters
                foreach (var func in irModule.Functions)
                {
                    var optParams = func.Parameters.Where(p => p.IsOptional).ToList();
                    var paramArrayParams = func.Parameters.Where(p => p.IsParamArray).ToList();
                    var byRefParams = func.Parameters.Where(p => p.IsByRef).ToList();

                    if (optParams.Count > 0 || paramArrayParams.Count > 0 || byRefParams.Count > 0)
                    {
                        Console.WriteLine($"  {func.Name}: {optParams.Count} optional, {paramArrayParams.Count} ParamArray, {byRefParams.Count} ByRef params");
                    }
                }

                // Generate C# code
                Console.WriteLine("\n" + "-".PadRight(40, '-'));
                Console.WriteLine("Generated C# Code:");
                Console.WriteLine("-".PadRight(40, '-'));

                var csharpCode = CompileToCSharp(source, "OptionalParamArray");
                if (csharpCode != null)
                {
                    Console.WriteLine(csharpCode);
                    SaveToFile("OptionalParamArray.cs", csharpCode);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine();
        }

        // ====================================================================
        // Compilation Pipeline
        // ====================================================================

        static string CompileToCSharp(string source, string className)
        {
            try
            {
                // Phase 1: Lexical Analysis
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();

                Console.WriteLine($"✓ Lexical analysis: {tokens.Count} tokens");

                // Phase 2: Parsing
                var parser = new Parser(tokens);
                var ast = parser.Parse();

                Console.WriteLine($"✓ Parsing: AST with {ast.Declarations.Count} declarations");

                // Phase 3: Semantic Analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);

                if (!semanticSuccess)
                {
                    Console.WriteLine("✗ Semantic analysis failed:");
                    foreach (var error in semanticAnalyzer.Errors)
                    {
                        Console.WriteLine($"  {error}");
                    }
                    return null;
                }

                Console.WriteLine($"✓ Semantic analysis: {semanticAnalyzer.Errors.Count} errors");

                // Phase 4: IR Generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, className);

                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions");

                // Phase 5: Optimization
                var optimizer = new OptimizationPipeline();
                optimizer.AddStandardPasses();

                var optimizationResult = optimizer.Run(irModule);

                Console.WriteLine($"✓ Optimization: {optimizationResult.TotalModifications} improvements");

                // Phase 6: C# Code Generation
                var codeGenOptions = new CodeGenOptions
                {
                    Namespace = "GeneratedCode",
                    ClassName = className,
                    GenerateMainMethod = true
                };

                var csharpGenerator = new CSharpCodeGenerator(codeGenOptions);
                var csharpCode = csharpGenerator.Generate(irModule);

                Console.WriteLine($"✓ C# code generation: {csharpCode.Length} characters");

                return csharpCode;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Compilation failed: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
                return null;
            }
        }

        /// <summary>
        /// Compile BasicLang source to C++
        /// </summary>
        static string CompileToCpp(string source, string className)
        {
            try
            {
                // Phase 1: Lexical Analysis
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();

                Console.WriteLine($"✓ Lexical analysis: {tokens.Count} tokens");

                // Phase 2: Parsing
                var parser = new Parser(tokens);
                var ast = parser.Parse();

                Console.WriteLine($"✓ Parsing: AST with {ast.Declarations.Count} declarations");

                // Phase 3: Semantic Analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);

                if (!semanticSuccess)
                {
                    Console.WriteLine("✗ Semantic analysis failed:");
                    foreach (var error in semanticAnalyzer.Errors)
                    {
                        Console.WriteLine($"  {error}");
                    }
                    return null;
                }

                Console.WriteLine($"✓ Semantic analysis: {semanticAnalyzer.Errors.Count} errors");

                // Phase 4: IR Generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, className);

                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions");

                // Phase 5: Optimization
                var optimizer = new OptimizationPipeline();
                optimizer.AddStandardPasses();

                var optimizationResult = optimizer.Run(irModule);

                Console.WriteLine($"✓ Optimization: {optimizationResult.TotalModifications} improvements");

                // Phase 6: C++ Code Generation
                var cppOptions = new CppCodeGenOptions
                {
                    GenerateComments = true,
                    GenerateMainFunction = true
                };

                var cppGenerator = new CppCodeGenerator(cppOptions);
                var cppCode = cppGenerator.Generate(irModule);

                Console.WriteLine($"✓ C++ code generation: {cppCode.Length} characters");

                return cppCode;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Compilation failed: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
                return null;
            }
        }

        /// <summary>
        /// Compile BasicLang source to LLVM IR
        /// </summary>
        static string CompileToLLVM(string source, string className)
        {
            try
            {
                // Phase 1: Lexical Analysis
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();

                Console.WriteLine($"✓ Lexical analysis: {tokens.Count} tokens");

                // Phase 2: Parsing
                var parser = new Parser(tokens);
                var ast = parser.Parse();

                Console.WriteLine($"✓ Parsing: AST with {ast.Declarations.Count} declarations");

                // Phase 3: Semantic Analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);

                if (!semanticSuccess)
                {
                    Console.WriteLine("✗ Semantic analysis failed:");
                    foreach (var error in semanticAnalyzer.Errors)
                    {
                        Console.WriteLine($"  {error}");
                    }
                    return null;
                }

                Console.WriteLine($"✓ Semantic analysis: {semanticAnalyzer.Errors.Count} errors");

                // Phase 4: IR Generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, className);

                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions");

                // Phase 5: Optimization
                var optimizer = new OptimizationPipeline();
                optimizer.AddStandardPasses();

                var optimizationResult = optimizer.Run(irModule);

                Console.WriteLine($"✓ Optimization: {optimizationResult.TotalModifications} improvements");

                // Phase 6: LLVM IR Code Generation
                var llvmOptions = new LLVMCodeGenOptions
                {
                    GenerateComments = true
                };

                var llvmGenerator = new LLVMCodeGenerator(llvmOptions);
                var llvmCode = llvmGenerator.Generate(irModule);

                Console.WriteLine($"✓ LLVM IR generation: {llvmCode.Length} characters");

                return llvmCode;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Compilation failed: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
                return null;
            }
        }

        /// <summary>
        /// Compile BasicLang source to MSIL (.NET IL)
        /// </summary>
        static string CompileToMSIL(string source, string className)
        {
            try
            {
                // Phase 1: Lexical Analysis
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();

                Console.WriteLine($"✓ Lexical analysis: {tokens.Count} tokens");

                // Phase 2: Parsing
                var parser = new Parser(tokens);
                var ast = parser.Parse();

                Console.WriteLine($"✓ Parsing: AST with {ast.Declarations.Count} declarations");

                // Phase 3: Semantic Analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                bool semanticSuccess = semanticAnalyzer.Analyze(ast);

                if (!semanticSuccess)
                {
                    Console.WriteLine("✗ Semantic analysis failed:");
                    foreach (var error in semanticAnalyzer.Errors)
                    {
                        Console.WriteLine($"  {error}");
                    }
                    return null;
                }

                Console.WriteLine($"✓ Semantic analysis: {semanticAnalyzer.Errors.Count} errors");

                // Phase 4: IR Generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, className);

                Console.WriteLine($"✓ IR generation: {irModule.Functions.Count} functions");

                // Phase 5: Optimization
                var optimizer = new OptimizationPipeline();
                optimizer.AddStandardPasses();

                var optimizationResult = optimizer.Run(irModule);

                Console.WriteLine($"✓ Optimization: {optimizationResult.TotalModifications} improvements");

                // Phase 6: MSIL Code Generation
                var msilOptions = new MSILCodeGenOptions
                {
                    GenerateComments = true,
                    AssemblyName = className
                };

                var msilGenerator = new MSILCodeGenerator(msilOptions);
                var msilCode = msilGenerator.Generate(irModule);

                Console.WriteLine($"✓ MSIL generation: {msilCode.Length} characters");

                return msilCode;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Compilation failed: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
                return null;
            }
        }

        /// <summary>
        /// Generic compile method using BackendRegistry
        /// </summary>
        static string Compile(string source, string className, TargetPlatform target)
        {
            try
            {
                // Phase 1: Lexical Analysis
                var lexer = new Lexer(source);
                var tokens = lexer.Tokenize();

                // Phase 2: Parsing
                var parser = new Parser(tokens);
                var ast = parser.Parse();

                // Phase 3: Semantic Analysis
                var semanticAnalyzer = new SemanticAnalyzer();
                if (!semanticAnalyzer.Analyze(ast))
                {
                    return null;
                }

                // Phase 4: IR Generation
                var irBuilder = new IRBuilder(semanticAnalyzer);
                var irModule = irBuilder.Build(ast, className);

                // Phase 5: Optimization
                var optimizer = new OptimizationPipeline();
                optimizer.AddStandardPasses();
                optimizer.Run(irModule);

                // Phase 6: Code Generation using BackendRegistry
                var options = new CodeGenOptions
                {
                    Namespace = "GeneratedCode",
                    ClassName = className,
                    GenerateMainMethod = true,
                    TargetBackend = target
                };

                var generator = BackendRegistry.Create(target, options);
                return generator.Generate(irModule);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Compilation failed: {ex.Message}");
                return null;
            }
        }

        static void SaveToFile(string filename, string content)
        {
            if (content == null) return;
            
            try
            {
                string outputPath = Path.Combine("GeneratedCode", filename);
                Directory.CreateDirectory("GeneratedCode");
                File.WriteAllText(outputPath, content);
                Console.WriteLine($"✓ Saved to: {outputPath}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Failed to save file: {ex.Message}");
            }
        }
﻿        static int CompileProjectIL2CPP(BasicLang.Compiler.ProjectSystem.ProjectFile project, string projectPath, string[] args)
        {
            var projectDir = Path.GetDirectoryName(projectPath) ?? ".";
            var outputDir = Path.Combine(projectDir, "bin", "Debug", project.TargetFramework ?? "net8.0");
            Directory.CreateDirectory(outputDir);

            var sourceFiles = project.GetSourceFiles().ToList();
            if (sourceFiles.Count == 0)
            {
                Console.Error.WriteLine("No source files found.");
                return 1;
            }

            var baseName = project.AssemblyName ?? project.ProjectName ?? "Program";
            bool componentMode = string.Equals(project.OutputType, "Component", StringComparison.OrdinalIgnoreCase);
            bool controlMode = componentMode && string.Equals(project.NewComKind, "control", StringComparison.OrdinalIgnoreCase);
            var ilPath = Path.Combine(outputDir, baseName + ".il");
            var pePath = componentMode
                ? Path.Combine(outputDir, baseName + ".dll")
                : Path.Combine(outputDir, baseName + ".exe");
            var cppPath = Path.Combine(outputDir, baseName + "_il2cpp.cpp");
            var binPath = componentMode
                ? Path.Combine(outputDir, baseName + "_newcom.dll")
                : Path.Combine(outputDir, baseName + "_il2cpp.exe");

            Console.WriteLine("  Step 1: Compiling to MSIL...");
            var options = new BasicLang.Compiler.CompilerOptions();
            options.TargetBackend = "msil";
            options.OutputPath = outputDir;
            options.EnableNetResolution();
            var compiler = new BasicLang.Compiler.BasicCompiler(options);
            var projectResult = compiler.CompileProjectFiles(sourceFiles);
            if (!projectResult.Success || projectResult.CombinedIR == null)
            {
                Console.Error.WriteLine("  MSIL compilation failed.");
                foreach (var err in projectResult.AllErrors) Console.Error.WriteLine($"    {err.Message}");
                return 1;
            }
            var msilGen = new BasicLang.Compiler.CodeGen.MSIL.MSILCodeGenerator();
            var msilCode = msilGen.Generate(projectResult.CombinedIR);
            File.WriteAllText(ilPath, msilCode);
            Console.WriteLine("  MSIL compilation successful.");

            Console.WriteLine("  Step 2: Assembling IL with ilasm...");
            var ilasmPath = @"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\ilasm.exe";
            if (!File.Exists(ilasmPath)) ilasmPath = "ilasm";
            var ilasmFlag = componentMode ? "/dll" : "/exe";
            var psi = new System.Diagnostics.ProcessStartInfo(ilasmPath, $"\"{ilPath}\" {ilasmFlag} /output=\"{pePath}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            var proc = System.Diagnostics.Process.Start(psi)!;
            proc.WaitForExit();
            if (proc.ExitCode != 0 || !File.Exists(pePath))
            {
                Console.Error.WriteLine($"  ilasm failed: {proc.StandardError.ReadToEnd()}");
                return 1;
            }
            Console.WriteLine("  IL assembly successful.");

            Console.WriteLine("  Step 3: Emitting C++ from IL...");
            var emitter = new BasicLang.Compiler.ILReader.ILCppEmitter(pePath);
            emitter.ComponentMode = componentMode;
            var cppCode = emitter.Emit();
            if (componentMode)
            {
                cppCode = WrapAsNewComComponent(cppCode, emitter.ComponentApi, baseName, controlMode);
                // Generate BasicLang binding module
                var bindingPath = Path.Combine(outputDir, baseName + ".bas");
                File.WriteAllText(bindingPath, GenerateNewComBinding(baseName, emitter.ComponentApi));
                Console.WriteLine($"  Binding written to: {bindingPath}");
                var manifestPath = Path.Combine(outputDir, "newcom.json");
                var clsid = Guid.NewGuid().ToString();
                var kindLine = controlMode ? $"  \"kind\": \"control\",\n" : "";
                var propsLine = controlMode ? $"  \"properties\": [],\n  \"events\": [],\n  \"defaultSize\": [100, 30],\n" : "";
                File.WriteAllText(manifestPath,
                    "{\n" +
                    $"  \"name\": \"{baseName}\",\n" +
                    kindLine +
                    $"  \"clsid\": \"{clsid}\",\n" +
                    $"  \"library\": \"{Path.GetFileName(binPath)}\",\n" +
                    propsLine +
                    $"  \"factory\": \"{baseName}_Create\"\n" +
                    "}\n");
                Console.WriteLine($"  Manifest written to: {manifestPath}");
            }
            File.WriteAllText(cppPath, cppCode);
            Console.WriteLine($"  C++ written to: {cppPath}");

            Console.WriteLine("  Step 4: Compiling C++ with MSVC...");
            var vcvars = BasicLang.Compiler.ProjectSystem.CppToolchain.LocateVcvars64();
            if (vcvars == null)
            {
                Console.Error.WriteLine("  No MSVC C++ toolchain found (vswhere) — the IL2CPP backend compiles with cl.");
                return 1;
            }

            // The emitted C++ quote-includes BclShim.h (and, for components, newcom_abi.h).
            // Both headers ship beside BasicLang.exe (BasicLang.csproj); copy them beside the
            // generated .cpp so the quote-includes resolve without machine-specific /I paths.
            var cppDir = Path.GetDirectoryName(cppPath)!;
            foreach (var header in new[] { "BclShim.h", "newcom_abi.h" })
            {
                var source = Path.Combine(AppContext.BaseDirectory, header);
                if (File.Exists(source))
                    File.WriteAllText(Path.Combine(cppDir, header), File.ReadAllText(source));
            }

            string clFlags = componentMode
                ? $"/LD /EHsc /Fe:\"{binPath}\" \"{cppPath}\""
                : $"/EHsc /Fe:\"{binPath}\" \"{cppPath}\"";

            var compilePsi = new System.Diagnostics.ProcessStartInfo("cmd.exe",
                $"/c \"\"{vcvars}\" && cl {clFlags}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            var compileProc = System.Diagnostics.Process.Start(compilePsi)!;
            var compileOut = compileProc.StandardOutput.ReadToEnd();
            var compileErr = compileProc.StandardError.ReadToEnd();
            compileProc.WaitForExit();
            if (compileProc.ExitCode != 0)
            {
                Console.Error.WriteLine($"  C++ compilation failed:");
                Console.Error.WriteLine(compileOut + compileErr);   // cl reports on stdout
                return 1;
            }
            Console.WriteLine("  C++ compilation successful.");

            if (componentMode)
            {
                Console.WriteLine();
                Console.WriteLine($"  Component built: {binPath}");
                Console.WriteLine($"  Manifest: {Path.Combine(outputDir, "newcom.json")}");
                return 0;
            }

            Console.WriteLine("  Step 5: Running...");
            Console.WriteLine();
            var runPsi = new System.Diagnostics.ProcessStartInfo(binPath) { UseShellExecute = false, CreateNoWindow = false };
            var runProc = System.Diagnostics.Process.Start(runPsi)!;
            runProc.WaitForExit();
            Console.WriteLine();
            Console.WriteLine($"  Output binary: {binPath}");
            return runProc.ExitCode;
        }

    }
}
