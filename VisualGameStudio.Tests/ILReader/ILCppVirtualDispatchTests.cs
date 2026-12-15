using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILCppVirtualDispatchTests
{
    [Test, Category("Integration")]
    public void E2E_VirtualDispatch_PrintsOverriddenResult()
    {
        var output = ILCppHarness.CompileAndRun(
            "Class Animal\n  Public Overridable Sub Speak()\n    Console.WriteLine(\"animal\")\n  End Sub\nEnd Class\nClass Dog\n  Inherits Animal\n  Public Overrides Sub Speak()\n    Console.WriteLine(\"dog\")\n  End Sub\nEnd Class\nModule M\n  Sub Main()\n    Dim a As Animal = New Dog()\n    a.Speak()\n  End Sub\nEnd Module",
            "VirtE2E");
        TestContext.WriteLine("Output: " + output.Trim());
        Assert.That(output.Trim(), Does.Contain("dog"));
    }
}
