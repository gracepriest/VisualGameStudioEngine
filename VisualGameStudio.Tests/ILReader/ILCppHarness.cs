using System;
using System.Collections.Generic;
using System.IO;
using BasicLang.Compiler.ILReader;
using NUnit.Framework;
using VisualGameStudio.Tests.Compiler;
using VisualGameStudio.Tests.Msil;
using VisualGameStudio.Tests.Native;

namespace VisualGameStudio.Tests.ILReader;

/// <summary>
/// THE IL2CPP test harness: BasicLang source → MSIL (in-process, through the same seams the
/// CLI's <c>--target=msil</c> uses) → <c>ilasm</c> → a real PE → <c>ILCppEmitter</c> → C++ →
/// a real native compiler → a running process → its stdout.
///
/// <para><b>Why this harness exists.</b> The first generation of ILReader tests hardcoded
/// machine-specific absolute paths (<c>C:\Users\melvi\...</c>), required hand-built PE files to
/// already sit in temp directories, and had no skip gates — so the suite was green on exactly
/// one machine and FAILED (rather than skipping) everywhere else, violating the repo's own
/// skip-not-fail convention. Every test here builds its own inputs and skips when a
/// prerequisite (<c>ilasm</c>, MSVC) is missing.</para>
/// </summary>
internal static class ILCppHarness
{
    // ====================================================================================
    // Gates — call OUTSIDE any Assert.Multiple (NUnit refuses Assert.Ignore inside one).
    // ====================================================================================

    /// <summary>Skip unless <c>ilasm</c> is available (Windows ships one in-box; see
    /// <see cref="MsilHarness.RequireIlasm"/>).</summary>
    public static void RequireIlasm() => MsilHarness.RequireIlasm();

    /// <summary>
    /// Skip unless MSVC is installed. The emitted C++ targets the repo's native toolchain
    /// convention: BasicLang native builds ALWAYS use MSVC (owner directive), so a clang/gcc
    /// machine must skip, not fail — <see cref="NativeBuildSkip.RequireMsvcForBasicLangNative"/>.
    /// ⛔ The same goes for the compile itself (<see cref="CppCompile.FindMsvc"/>): FindRunCompiler
    /// prefers a clang++/g++ on PATH, which GitHub's Windows image has and a dev machine may not.
    /// </summary>
    public static void RequireMsvc() => NativeBuildSkip.RequireMsvcForBasicLangNative();

    // ====================================================================================
    // Source → IL → PE.
    // ====================================================================================

    /// <summary>
    /// Source → a real PE on disk (in a fresh temp dir). The caller owns cleanup of the
    /// returned directory; <see cref="EmitCppFromSource"/> and <see cref="CompileAndRun"/>
    /// already handle it.
    /// </summary>
    public static string BuildPe(string source, string moduleName)
    {
        RequireIlasm();
        var il = MsilHarness.CompileToIl(source, moduleName);

        var dir = Path.Combine(Path.GetTempPath(), "blil2cpp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var ilPath = Path.Combine(dir, moduleName + ".il");
        var exePath = Path.Combine(dir, moduleName + ".exe");
        File.WriteAllText(ilPath, il);

        var ilasm = MsilHarness.RequireIlasm();
        // ArgumentList means NO shell parsing: do not embed quotes in the args (ilasm then
        // sees them as part of the path — "Could not open ...il").
        var asm = CliTestHarness.RunProcess(ilasm, new[] { ilPath, "-exe", "-output=" + exePath }, dir, 60_000);
        Assert.That(asm.ExitCode, Is.EqualTo(0), "ilasm failed:\n" + asm.StdOut + "\n" + asm.StdErr);
        Assert.That(File.Exists(exePath), Is.True, "ilasm produced no PE at " + exePath);
        return exePath;
    }

    /// <summary>Source → C++ text, cleaning up the intermediate PE.</summary>
    public static string EmitCppFromSource(string source, string moduleName)
    {
        var exePath = BuildPe(source, moduleName);
        try
        {
            return new ILCppEmitter(exePath).Emit();
        }
        finally
        {
            Cleanup(Path.GetDirectoryName(exePath)!);
        }
    }

    // ====================================================================================
    // Source → C++ → native binary → stdout.
    // ====================================================================================

    /// <summary>
    /// The full IL2CPP round trip, asserting compile (exit 0) and run (exit 0), returning the
    /// program's stdout. Requires ilasm AND MSVC — both gates skip where missing.
    /// </summary>
    public static string CompileAndRun(string source, string moduleName)
    {
        RequireMsvc();

        var cpp = EmitCppFromSource(source, moduleName);
        var shim = ReadShimHeader();
        var compiler = CppCompile.FindMsvc();
        if (compiler == null)
        {
            Assert.Ignore("MSVC not found via vswhere — cannot compile the emitted C++.");
        }

        return CppCompile.CompileAndRunFiles(
            new Dictionary<string, string>
            {
                ["prog.cpp"] = cpp,
                ["BclShim.h"] = shim,
            },
            new[] { "prog.cpp" },
            compiler.Value);
    }

    /// <summary>
    /// The emitter's <c>#include "BclShim.h"</c> resolves against the compile dir, so the
    /// shim is deployed next to the tests (see the csproj's <c>BclShim.h</c> link) and copied
    /// into the temp compile dir rather than referenced by a hardcoded repo path.
    /// </summary>
    public static string ReadShimHeader()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "BclShim.h");
        Assert.That(File.Exists(path), Is.True,
            "BclShim.h not deployed next to the tests — check the VisualGameStudio.Tests.csproj link.");
        return File.ReadAllText(path);
    }

    /// <summary>
    /// The full pipeline WITHOUT asserting — for a pin whose contract is "still broken" (NUnit
    /// records a caught assertion failure anyway, so a pin cannot wrap
    /// <see cref="CompileAndRun"/> in try/catch; it must ask for the outcome).
    /// </summary>
    public static CppCompile.UncheckedRun TryCompileAndRun(string source, string moduleName)
    {
        RequireMsvc(); // without it every pin would read "still broken" having run nothing

        var cpp = EmitCppFromSource(source, moduleName);
        var shim = ReadShimHeader();
        var compiler = CppCompile.FindMsvc();
        if (compiler == null)
            return new CppCompile.UncheckedRun(false, false, false, -1, "", "MSVC not found");

        return CppCompile.CompileAndRunFilesUnchecked(
            new Dictionary<string, string>
            {
                ["prog.cpp"] = cpp,
                ["BclShim.h"] = shim,
            },
            new[] { "prog.cpp" },
            compiler.Value);
    }

    private static void Cleanup(string dir)
    {
        try { Directory.Delete(dir, recursive: true); } catch { /* best-effort temp cleanup */ }
    }
}
