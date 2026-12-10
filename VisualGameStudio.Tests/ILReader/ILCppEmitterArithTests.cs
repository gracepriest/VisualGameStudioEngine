using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILCppEmitterArithTests
{
    [Test]
    public void Emit_ArithProgram_ProducesCpp()
    {
        var cpp = ILCppHarness.EmitCppFromSource(
            "Module M\n  Sub Main()\n    Dim x As Integer = 2 + 3 * 4\n    Console.WriteLine(x)\n  End Sub\nEnd Module",
            "ArithEmit");
        TestContext.WriteLine("=== Emitted C++ ===");
        TestContext.WriteLine(cpp);
        Assert.That(cpp, Does.Contain("#include <iostream>"));
    }
}
