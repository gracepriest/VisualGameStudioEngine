using System.IO;
using NUnit.Framework;
using VisualGameStudio.Tests.Compiler;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILCppProjectTests
{
    [Test, Category("Integration")]
    public void E2E_Project_PrintsCorrectResult()
    {
        // The CLI's IL2CPP project pipeline compiles MSIL -> IL reader -> C++ -> native, so it
        // needs both prerequisites; skip (not fail) where either is missing.
        ILCppHarness.RequireMsvc();
        ILCppHarness.RequireIlasm();

        var dir = Path.Combine(Path.GetTempPath(), "blil2cpp-proj-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(Path.Combine(dir, "src"));
        try
        {
            var proj = "<Project>\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>net8.0</TargetFramework>\n    <AssemblyName>projtest3</AssemblyName>\n    <Backend>IL2CPP</Backend>\n  </PropertyGroup>\n</Project>";
            File.WriteAllText(Path.Combine(dir, "projtest3.blproj"), proj);
            File.WriteAllText(Path.Combine(dir, "src", "main.bas"),
                "Module M\n  Sub Main()\n    Console.WriteLine(\"Hello from project IL2CPP!\")\n  End Sub\nEnd Module");

            var (exitCode, stdout, stderr) = CliTestHarness.RunCli(dir, "projtest3.blproj").GetAwaiter().GetResult();
            TestContext.WriteLine(stdout);
            TestContext.WriteLine(stderr);
            Assert.That(exitCode, Is.EqualTo(0), $"Build failed:\n{stderr}");

            var binPath = Path.Combine(dir, "bin", "Debug", "net8.0", "projtest3_il2cpp.exe");
            Assert.That(File.Exists(binPath), Is.True, "build claimed success but produced no " + binPath);

            var (runExit, runOut, runErr) = CliTestHarness.RunProcess(binPath, System.Array.Empty<string>(), Path.GetDirectoryName(binPath)!, 60_000);
            TestContext.WriteLine("Output: " + runOut.Trim());
            Assert.That(runExit, Is.EqualTo(0), $"compiled program exited {runExit}:\n{runOut}\n{runErr}");
            Assert.That(runOut.Trim(), Does.Contain("Hello from project IL2CPP!"));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        }
    }
}
