using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILCppLoopTests
{
    [Test, Category("Integration")]
    public void E2E_Loop_PrintsCorrectResult()
    {
        var output = ILCppHarness.CompileAndRun(
            "Module M\n  Sub Main()\n    Dim sum As Integer = 0\n    For i As Integer = 1 To 5\n      sum = sum + i\n    Next\n    Console.WriteLine(sum)\n  End Sub\nEnd Module",
            "LoopE2E");
        TestContext.WriteLine("Output: " + output.Trim());
        Assert.That(output.Trim(), Does.Contain("15"));
    }
}
