using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILCppEmitterSpikeTests
{
    [Test]
    public void Emit_ProducesCppWithHelloWorld()
    {
        var cpp = ILCppHarness.EmitCppFromSource(
            "Module M\n  Sub Main()\n    Console.WriteLine(\"Hello, IL2CPP!\")\n  End Sub\nEnd Module",
            "HelloSpike");
        TestContext.WriteLine("=== Emitted C++ ===");
        TestContext.WriteLine(cpp);
        Assert.That(cpp, Does.Contain("#include <iostream>"));
        Assert.That(cpp, Does.Contain("Hello, IL2CPP!"));
        Assert.That(cpp, Does.Contain("std::cout"));
    }
}
