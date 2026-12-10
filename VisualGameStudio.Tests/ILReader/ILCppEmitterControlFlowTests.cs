using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILCppEmitterControlFlowTests
{
    [Test]
    public void Emit_IfProgram_ProducesCpp()
    {
        var cpp = ILCppHarness.EmitCppFromSource(
            "Module M\n  Sub Main()\n    Dim x As Integer = 5\n    If x > 3 Then\n      Console.WriteLine(\"big\")\n    Else\n      Console.WriteLine(\"small\")\n    End If\n  End Sub\nEnd Module",
            "CfEmit");
        TestContext.WriteLine("=== Emitted C++ ===");
        TestContext.WriteLine(cpp);
        Assert.That(cpp, Does.Contain("#include <iostream>"));
    }
}
