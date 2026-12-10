using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILCppEmitterGenericTests
{
    [Test]
    public void Emit_GenericListNewobj_ProducesCpp()
    {
        var cpp = ILCppHarness.EmitCppFromSource(
            "Module M\n  Sub Main()\n    Dim l As New List(Of Integer)\n    l.Add(7)\n    Console.WriteLine(l.Count)\n  End Sub\nEnd Module",
            "GenEmit");
        TestContext.WriteLine("=== Emitted C++ ===");
        TestContext.WriteLine(cpp);
        Assert.That(cpp, Does.Contain("#include <iostream>"));
    }
}
