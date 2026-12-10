using System.IO;
using BasicLang.Compiler.ILReader;
using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILReaderSpikeTests
{
    [Test]
    public void ReadSummary_PrintsTypesAndMethods()
    {
        var pe = ILCppHarness.BuildPe(
            "Module M\n  Sub Main()\n    Console.WriteLine(\"Hello, IL2CPP!\")\n  End Sub\nEnd Module",
            "HelloSummary");
        try
        {
            var reader = new ILAssemblyReader(pe);
            var summary = reader.ReadSummary();
            TestContext.WriteLine(summary);
            Assert.That(summary, Does.Contain("Method: Main"));
        }
        finally
        {
            Cleanup(pe);
        }
    }

    [Test]
    public void ReadMethodBody_Main_ReturnsBytes()
    {
        var pe = ILCppHarness.BuildPe(
            "Module M\n  Sub Main()\n    Console.WriteLine(\"Hello, IL2CPP!\")\n  End Sub\nEnd Module",
            "HelloBody");
        try
        {
            var reader = new ILAssemblyReader(pe);
            var body = reader.ReadMethodBody("Main");
            Assert.That(body, Is.Not.Null);
            Assert.That(body.Length, Is.GreaterThan(0));
            TestContext.WriteLine($"Main body: {body.Length} bytes");
        }
        finally
        {
            Cleanup(pe);
        }
    }

    private static void Cleanup(string pe)
    {
        try { Directory.Delete(Path.GetDirectoryName(pe)!, recursive: true); } catch { /* best effort */ }
    }
}
