using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILCppExceptionTests
{
    [Test, Category("Integration")]
    public void E2E_Exception_PrintsCaughtMessage()
    {
        var output = ILCppHarness.CompileAndRun(
            "Module M\n  Sub Main()\n    Try\n      Throw New Exception(\"boom\")\n    Catch ex As Exception\n      Console.WriteLine(\"caught: \" & ex.Message)\n    End Try\n  End Sub\nEnd Module",
            "ExcE2E");
        TestContext.WriteLine("Output: " + output.Trim());
        Assert.That(output.Trim(), Does.Contain("caught: boom"));
    }
}
