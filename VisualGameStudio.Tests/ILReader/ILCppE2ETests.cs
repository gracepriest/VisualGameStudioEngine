using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILCppE2ETests
{
    [Test, Category("Integration")]
    public void FullPipeline_EmitsAndCompiles()
    {
        var output = ILCppHarness.CompileAndRun(
            "Module M\n  Sub Main()\n    Console.WriteLine(\"Hello from IL2CPP!\")\n  End Sub\nEnd Module",
            "HelloE2E");
        TestContext.WriteLine("Output: " + output.Trim());
        Assert.That(output, Does.Contain("Hello from IL2CPP!"));
    }
}
