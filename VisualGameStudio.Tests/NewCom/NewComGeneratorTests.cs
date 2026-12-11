using System;
using System.IO;
using BasicLang.Compiler.ProjectSystem;
using NUnit.Framework;
using VisualGameStudio.Tests.Compiler;
using VisualGameStudio.Tests.Native;

namespace VisualGameStudio.Tests.NewCom;

/// <summary>
/// <c>newcom_gen.py</c> over the GameNetworkingSockets example header. Skips, never fails, on a
/// machine without Python 3 (or, for the compile, MSVC).
/// </summary>
[TestFixture]
public class NewComGeneratorTests
{
    private string _outDir = null!;

    [SetUp]
    public void SetUp()
    {
        _outDir = Path.Combine(Path.GetTempPath(), "newcom-gen-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_outDir);
    }

    [TearDown]
    public void TearDown()
    {
        try { Directory.Delete(_outDir, recursive: true); } catch { /* best effort */ }
    }

    [Test]
    public void Generator_ProducesValidFiles()
    {
        Generate();

        foreach (var name in new[] { "gnsconnection", "gnsserver" })
            foreach (var file in new[] { name + "_newcom.h", name + "_newcom.cpp", name + ".bas" })
                Assert.That(File.Exists(Path.Combine(_outDir, file)), Is.True, file);
    }

    [Test, Category("Integration")]
    public void Generator_ProducesCppThatCompiles()
    {
        NativeBuildSkip.RequireMsvcForBasicLangNative();
        Generate();

        // A batch file, so the nested quoting is cmd's own.
        var bat = Path.Combine(_outDir, "build.bat");
        File.WriteAllText(bat,
            $"@call \"{CppToolchain.LocateVcvars64()}\" >nul && cl /nologo /LD /EHsc "
            + $"/I\"{NewComDir}\" /Fe:test.dll gnsconnection_newcom.cpp\r\n");
        var (exit, stdout, stderr) = CliTestHarness.RunProcess("cmd.exe", new[] { "/c", bat }, _outDir, 120_000);

        Assert.That(exit, Is.EqualTo(0), $"Generated C++ failed to compile:\n{stdout}\n{stderr}");
    }

    private static string NewComDir => Path.Combine(SampleSources.RepoRoot(), "NewCom");

    private void Generate()
    {
        var (exit, stdout, stderr) = CliTestHarness.RunProcess(RequirePython(), new[]
        {
            Path.Combine(NewComDir, "tools", "newcom_gen.py"),
            Path.Combine(NewComDir, "examples", "gns", "gns.h"),
            "-o", _outDir,
        }, _outDir, 60_000);

        Assert.That(exit, Is.EqualTo(0), $"Generator failed:\n{stdout}\n{stderr}");
    }

    private static string RequirePython()
    {
        foreach (var exe in new[] { "python3", "python" })
        {
            try
            {
                // Windows' Store stub is also called python3; it exits non-zero.
                var (exit, stdout, _) = CliTestHarness.RunProcess(exe, new[] { "--version" }, Path.GetTempPath(), 10_000);
                if (exit == 0 && stdout.StartsWith("Python 3", StringComparison.Ordinal)) return exe;
            }
            catch (System.ComponentModel.Win32Exception) { /* not on PATH */ }
        }
        Assert.Ignore("Python 3 is not installed.");
        return null!;
    }
}
