using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILCppStringTests
{
    [Test, Category("Integration")]
    public void E2E_String_Methods_PrintCorrectResult()
    {
        var output = ILCppHarness.CompileAndRun(
            "Module M\n  Sub Main()\n    Dim s As String = \"Hello\"\n    Console.WriteLine(s.Length)\n    Console.WriteLine(s.ToUpper())\n  End Sub\nEnd Module",
            "StrE2E");
        TestContext.WriteLine("Output: " + output.Trim());
        Assert.That(output.Trim(), Does.Contain("5"));
        Assert.That(output.Trim(), Does.Contain("HELLO"));
    }
}
