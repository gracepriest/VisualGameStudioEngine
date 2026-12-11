using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILCppInheritanceTests
{
    [Test, Category("Integration")]
    public void E2E_Inheritance_PrintsCorrectResult()
    {
        var output = ILCppHarness.CompileAndRun(
            "Class Animal\n  Public Sub Speak()\n    Console.WriteLine(\"animal\")\n  End Sub\nEnd Class\nClass Dog\n  Inherits Animal\n  Public Sub Speak()\n    Console.WriteLine(\"dog\")\n  End Sub\nEnd Class\nModule M\n  Sub Main()\n    Dim d As New Dog()\n    d.Speak()\n  End Sub\nEnd Module",
            "InhE2E");
        TestContext.WriteLine("Output: " + output.Trim());
        Assert.That(output.Trim(), Does.Contain("dog"));
    }
}
