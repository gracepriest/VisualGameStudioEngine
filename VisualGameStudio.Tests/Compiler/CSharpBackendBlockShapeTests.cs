using NUnit.Framework;

namespace VisualGameStudio.Tests.Compiler;

/// <summary>
/// The C# backend rebuilds <c>If</c>/<c>Else</c> from BLOCK NAMES (<c>.then</c>, <c>.else</c>,
/// <c>{prefix}.end</c> — see the wiki's Backends page). A CFG whose blocks carry different
/// names silently emits BOTH arms and no merge, with nothing failing the build. This fixture
/// pins the structural contract on representative control-flow shapes: every arm's body must
/// appear exactly once, and an arm's body must never be duplicated (the symptom of the
/// broken reconstruction).
///
/// <para>These are TEXT pins over the emitted C# (through the same seams the parity matrix
/// uses, <c>ReturnCoercionTests.EmitCSharpForTest</c>) — they do not run csc, they guard the
/// reconstruction itself, which execution tests can hide when a duplicated arm happens to
/// print a value the test accepts.</para>
/// </summary>
[TestFixture]
public class CSharpBackendBlockShapeTests
{
    [Test]
    public void IfElse_BodiesEmittedOnceEach()
    {
        var csharp = ReturnCoercionTests.EmitCSharpForTest(
            "Module M\n  Sub Main()\n    Dim x As Integer = 5\n    If x > 3 Then\n      Console.WriteLine(\"armTHEN\")\n    Else\n      Console.WriteLine(\"armELSE\")\n    End If\n  End Sub\nEnd Module");

        Assert.That(Count(csharp, "\"armTHEN\""), Is.EqualTo(1),
            "the then-arm body must appear exactly once (a duplicated arm is the broken-reconstruction symptom):\n" + csharp);
        Assert.That(Count(csharp, "\"armELSE\""), Is.EqualTo(1),
            "the else-arm body must appear exactly once:\n" + csharp);
        Assert.That(Count(csharp, "else"), Is.EqualTo(1),
            "exactly one else keyword:\n" + csharp);
    }

    [Test]
    public void IfWithoutElse_ThenOnly_NoElseKeyword()
    {
        var csharp = ReturnCoercionTests.EmitCSharpForTest(
            "Module M\n  Sub Main()\n    Dim x As Integer = 5\n    If x > 3 Then\n      Console.WriteLine(\"armONLY\")\n    End If\n  End Sub\nEnd Module");

        Assert.That(Count(csharp, "\"armONLY\""), Is.EqualTo(1));
        Assert.That(Count(csharp, "else"), Is.EqualTo(0),
            "an If without Else must not emit the else keyword:\n" + csharp);
    }

    [Test]
    public void ElseIfChain_EachArmOnce()
    {
        var csharp = ReturnCoercionTests.EmitCSharpForTest(
            "Module M\n  Sub Main()\n    Dim x As Integer = 2\n    If x = 1 Then\n      Console.WriteLine(\"arm1\")\n    ElseIf x = 2 Then\n      Console.WriteLine(\"arm2\")\n    ElseIf x = 3 Then\n      Console.WriteLine(\"arm3\")\n    Else\n      Console.WriteLine(\"armOther\")\n    End If\n  End Sub\nEnd Module");

        Assert.That(Count(csharp, "\"arm1\""), Is.EqualTo(1), csharp);
        Assert.That(Count(csharp, "\"arm2\""), Is.EqualTo(1), csharp);
        Assert.That(Count(csharp, "\"arm3\""), Is.EqualTo(1), csharp);
        Assert.That(Count(csharp, "\"armOther\""), Is.EqualTo(1), csharp);
    }

    [Test]
    public void NestedIf_EachBodyOnce()
    {
        var csharp = ReturnCoercionTests.EmitCSharpForTest(
            "Module M\n  Sub Main()\n    Dim x As Integer = 5\n    If x > 3 Then\n      If x > 4 Then\n        Console.WriteLine(\"inner\")\n      End If\n      Console.WriteLine(\"outer\")\n    End If\n  End Sub\nEnd Module");

        Assert.That(Count(csharp, "\"inner\""), Is.EqualTo(1), csharp);
        Assert.That(Count(csharp, "\"outer\""), Is.EqualTo(1), csharp);
    }

    [Test]
    public void SelectCase_EachCaseBodyOnce()
    {
        var csharp = ReturnCoercionTests.EmitCSharpForTest(
            "Module M\n  Sub Main()\n    Dim x As Integer = 2\n    Select Case x\n      Case 1\n        Console.WriteLine(\"case1\")\n      Case 2\n        Console.WriteLine(\"case2\")\n      Case Else\n        Console.WriteLine(\"caseOther\")\n    End Select\n  End Sub\nEnd Module");

        Assert.That(Count(csharp, "\"case1\""), Is.EqualTo(1), csharp);
        Assert.That(Count(csharp, "\"case2\""), Is.EqualTo(1), csharp);
        Assert.That(Count(csharp, "\"caseOther\""), Is.EqualTo(1), csharp);
    }

    [Test]
    public void IfInsideLoop_BodyOnce()
    {
        var csharp = ReturnCoercionTests.EmitCSharpForTest(
            "Module M\n  Sub Main()\n    For i As Integer = 1 To 3\n      If i > 1 Then\n        Console.WriteLine(\"big\")\n      Else\n        Console.WriteLine(\"small\")\n      End If\n    Next\n  End Sub\nEnd Module");

        Assert.That(Count(csharp, "\"big\""), Is.EqualTo(1), csharp);
        Assert.That(Count(csharp, "\"small\""), Is.EqualTo(1), csharp);
    }

    [Test]
    public void LoopInsideIf_BodyOnce()
    {
        var csharp = ReturnCoercionTests.EmitCSharpForTest(
            "Module M\n  Sub Main()\n    Dim go As Boolean = True\n    If go Then\n      For i As Integer = 1 To 3\n        Console.WriteLine(\"loopBody\")\n      Next\n    End If\n  End Sub\nEnd Module");

        Assert.That(Count(csharp, "\"loopBody\""), Is.EqualTo(1), csharp);
    }

    private static int Count(string text, string needle)
    {
        int count = 0, at = 0;
        while ((at = text.IndexOf(needle, at, System.StringComparison.Ordinal)) >= 0)
        {
            count++;
            at += needle.Length;
        }
        return count;
    }
}
