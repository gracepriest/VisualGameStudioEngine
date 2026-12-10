using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILCppArrayTests
{
    [Test]
    public void Emit_ArrayProgram_ProducesCpp()
    {
        var cpp = ILCppHarness.EmitCppFromSource(
            "Module M\n  Sub Main()\n    Dim a(2) As Integer\n    a(0) = 10\n    a(1) = 20\n    Console.WriteLine(a(0) + a(1))\n  End Sub\nEnd Module",
            "ArrEmit");
        TestContext.WriteLine("=== Emitted C++ ===");
        TestContext.WriteLine(cpp);
        Assert.That(cpp, Does.Contain("#include <iostream>"));
    }
}
