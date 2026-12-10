using NUnit.Framework;

namespace VisualGameStudio.Tests.Compiler;

/// <summary>
/// A class may <c>Inherits</c> one of the 12 known .NET exception types WITHOUT a
/// <c>Using System</c>: the front end admits the base through
/// <c>CppExceptionTypes.TryGetFullName</c> and the base carries its QUALIFIED name, so the C#
/// backend emits <c>: System.ArgumentException</c> — a name csc accepts with no using
/// directive. Before this, the bare spelling was refused as "Unknown base class".
/// </summary>
[TestFixture]
public class BclExceptionBaseTests
{
    [Test]
    public void InheritsArgumentException_WithoutUsing_EmitsQualifiedBase()
    {
        var csharp = ReturnCoercionTests.EmitCSharpForTest(
            "Class MyEx\n  Inherits ArgumentException\n  Public Sub New(m As String)\n    MyBase.New(m)\n  End Sub\nEnd Class\nModule M\n  Sub Main()\n    Console.WriteLine(New MyEx(\"boom\").Message)\n  End Sub\nEnd Module");

        // The front end admits the base (no "Unknown base class"), and the backend emits it
        // as a bare name over an injected `using System;` — csc-valid with no source Using.
        Assert.That(csharp, Does.Contain("using System;"));
        Assert.That(csharp, Does.Contain(": ArgumentException"),
            "the base must be emitted so csc resolves it without a source Using:\n" + csharp);
        Assert.That(csharp, Does.Not.Contain("Unknown base class"));
    }

    [Test]
    public void InheritsArgumentException_MessageRunsThroughCSharp()
    {
        var output = FourBackends.RunEmittedCSharp(
            "Class MyEx\n  Inherits ArgumentException\n  Public Sub New(m As String)\n    MyBase.New(m)\n  End Sub\nEnd Class\nModule M\n  Sub Main()\n    Console.WriteLine(New MyEx(\"boom\").Message)\n  End Sub\nEnd Module");

        Assert.That(FourBackends.Norm(output), Is.EqualTo("boom"));
    }
}
