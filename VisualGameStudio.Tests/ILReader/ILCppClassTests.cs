using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILCppClassTests
{
    [Test, Category("Integration")]
    public void E2E_Class_PrintsCorrectResult()
    {
        var output = ILCppHarness.CompileAndRun(
            "Class Box\n  Public X As Integer\n  Public Sub New(v As Integer)\n    X = v\n  End Sub\n  Public Function GetX() As Integer\n    Return X\n  End Function\nEnd Class\nModule M\n  Sub Main()\n    Dim b As New Box(42)\n    Console.WriteLine(b.GetX())\n  End Sub\nEnd Module",
            "ClsE2E");
        TestContext.WriteLine("Output: " + output.Trim());
        Assert.That(output.Trim(), Does.Contain("42"));
    }
}
