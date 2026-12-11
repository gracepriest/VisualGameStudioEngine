using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILCppArrayE2ETests
{
    [Test, Category("Integration")]
    public void E2E_Array_PrintsCorrectResult()
    {
        var output = ILCppHarness.CompileAndRun(
            "Module M\n  Sub Main()\n    Dim a(2) As Integer\n    a(0) = 10\n    a(1) = 20\n    Console.WriteLine(a(0) + a(1))\n  End Sub\nEnd Module",
            "ArrE2E");
        TestContext.WriteLine("Output: " + output.Trim());
        Assert.That(output.Trim(), Does.Contain("30"));
    }
}
