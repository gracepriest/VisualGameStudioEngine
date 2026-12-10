using System.Collections.Generic;
using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

/// <summary>
/// THE IL2CPP parity gate: a corpus of small vbc-answered programs, each run end-to-end
/// through the IL2CPP pipeline (source → MSIL → ilasm → IL reader → C++ → native → stdout).
/// The C#/C++/JS/MSIL backends have this through <c>FourBackends</c>; the IL2CPP design spec's
/// Phase 5 promised it ("Reuse FourBackends parity testing") and it never happened — until now
/// the backend's only claim to correctness was 27 hand-written tests.
///
/// <para>Programs that expose a genuine gap are pinned in <see cref="KnownUnsupportedPrograms"/>
/// with a stage-level diagnosis instead of being silently absent — the pin test goes RED the
/// day the gap closes, which is the signal to move the program into the corpus with its
/// expectation. First-run harvest (2026-12-10): 11 of 18 pass; 7 pins.</para>
/// </summary>
[TestFixture]
public class ILCppParityTests
{
    public static IEnumerable<TestCaseData> ParityCorpus()
    {
        yield return new TestCaseData(
            "Module M\n  Sub Main()\n    Console.WriteLine(\"Hello, IL2CPP!\")\n  End Sub\nEnd Module",
            "Hello, IL2CPP!").SetName("HelloWorld");
        yield return new TestCaseData(
            "Module M\n  Sub Main()\n    Console.WriteLine(2 + 3 * 4)\n  End Sub\nEnd Module",
            "14").SetName("Arithmetic_Precedence");
        yield return new TestCaseData(
            "Module M\n  Sub Main()\n    Console.WriteLine(7 \\ 2)\n  End Sub\nEnd Module",
            "3").SetName("IntegerDivision");
        yield return new TestCaseData(
            "Module M\n  Sub Main()\n    Dim s As String = \"Hello\"\n    Console.WriteLine(s.Length)\n    Console.WriteLine(s.ToUpper())\n  End Sub\nEnd Module",
            "5\nHELLO").SetName("String_Methods");
        yield return new TestCaseData(
            "Module M\n  Sub Main()\n    Dim sum As Integer = 0\n    For i As Integer = 1 To 5\n      sum = sum + i\n    Next\n    Console.WriteLine(sum)\n  End Sub\nEnd Module",
            "15").SetName("ForLoop_Sum");
        yield return new TestCaseData(
            "Module M\n  Sub Main()\n    Dim i As Integer = 0\n    While i < 3\n      i = i + 1\n    End While\n    Console.WriteLine(i)\n  End Sub\nEnd Module",
            "3").SetName("WhileLoop");
        yield return new TestCaseData(
            "Module M\n  Sub Main()\n    Dim a(2) As Integer\n    a(0) = 10\n    a(1) = 20\n    Console.WriteLine(a(0) + a(1))\n  End Sub\nEnd Module",
            "30").SetName("Arrays");
        yield return new TestCaseData(
            "Class Box\n  Public X As Integer\n  Public Sub New(v As Integer)\n    X = v\n  End Sub\n  Public Function GetX() As Integer\n    Return X\n  End Function\nEnd Class\nModule M\n  Sub Main()\n    Dim b As New Box(42)\n    Console.WriteLine(b.GetX())\n  End Sub\nEnd Module",
            "42").SetName("Class_Methods");
        yield return new TestCaseData(
            "Class Animal\n  Public Overridable Sub Speak()\n    Console.WriteLine(\"animal\")\n  End Sub\nEnd Class\nClass Dog\n  Inherits Animal\n  Public Overrides Sub Speak()\n    Console.WriteLine(\"dog\")\n  End Sub\nEnd Class\nModule M\n  Sub Main()\n    Dim a As Animal = New Dog()\n    a.Speak()\n  End Sub\nEnd Module",
            "dog").SetName("VirtualDispatch");
        yield return new TestCaseData(
            "Module M\n  Sub Main()\n    Try\n      Throw New Exception(\"boom\")\n    Catch ex As Exception\n      Console.WriteLine(\"caught: \" & ex.Message)\n    End Try\n  End Sub\nEnd Module",
            "caught: boom").SetName("Exceptions_TryCatch");
        yield return new TestCaseData(
            "Module M\n  Function Fact(n As Integer) As Integer\n    If n <= 1 Then\n      Return 1\n    End If\n    Return n * Fact(n - 1)\n  End Function\n  Sub Main()\n    Console.WriteLine(Fact(5))\n  End Sub\nEnd Module",
            "120").SetName("Recursion_Factorial");
        yield return new TestCaseData(
            "Module M\n  Sub Main()\n    Dim i As Integer = 0\n    Do While i < 3\n      i = i + 1\n    Loop\n    Console.WriteLine(i)\n  End Sub\nEnd Module",
            "3").SetName("DoWhileLoop");
    }

    /// <summary>
    /// Programs the pipeline cannot yet handle, pinned with a stage-level diagnosis
    /// (harvested 2026-12-10). The companion test asserts each STILL fails — closing a gap
    /// turns that pin red, and the program then moves into <see cref="ParityCorpus"/>.
    /// </summary>
    public static IEnumerable<TestCaseData> KnownUnsupportedPrograms()
    {
        yield return new TestCaseData(
            "If/Else control flow (partially fixed 2026-12-10): the emitter's VOID `ret` emitted nothing, so the merge label fell through into the else arm — \"big\" AND \"small\" from `If x > 3 Then`; now `return;` in void functions fixes the shipped CLI path (verified). The OPTIMIZED-pipeline IR shape still mis-lowers through the same labels (prints \"small\" in a loop), so the pin remains for that shape.",
            "Module M\n  Sub Main()\n    Dim x As Integer = 5\n    If x > 3 Then\n      Console.WriteLine(\"big\")\n    Else\n      Console.WriteLine(\"small\")\n    End If\n  End Sub\nEnd Module",
            "big").SetName("Pin_IfElse");
        yield return new TestCaseData(
            "Select Case lowering: emitted C++ references undeclared argN and returns a value from a void function.",
            "Module M\n  Sub Main()\n    Dim x As Integer = 2\n    Select Case x\n      Case 1\n        Console.WriteLine(\"one\")\n      Case 2\n        Console.WriteLine(\"two\")\n      Case Else\n        Console.WriteLine(\"other\")\n    End Select\n  End Sub\nEnd Module",
            "two").SetName("Pin_SelectCase");
        yield return new TestCaseData(
            "Boolean short-circuit miscompiled: True AndAlso False / True OrElse False prints False instead of False/True.",
            "Module M\n  Sub Main()\n    Dim a As Boolean = True AndAlso False\n    Console.WriteLine(a)\n    Dim b As Boolean = True OrElse False\n    Console.WriteLine(b)\n  End Sub\nEnd Module",
            "False\nTrue").SetName("Pin_Boolean_ShortCircuit");
        yield return new TestCaseData(
            "String instance methods misrouted: StartsWith prints 0 and IndexOf prints -1 (the receiver is not passed to the shim).",
            "Module M\n  Sub Main()\n    Dim s As String = \"Hello\"\n    Console.WriteLine(s.StartsWith(\"He\"))\n    Console.WriteLine(s.IndexOf(\"l\"))\n  End Sub\nEnd Module",
            "True\n2").SetName("Pin_String_StartsWith_IndexOf");
        yield return new TestCaseData(
            "Generic BCL call lowering drops the receiver: emitted `.push_back(local_0);` / `.size();` with no object, and BasicLang::List is not defined in BclShim.h.",
            "Module M\n  Sub Main()\n    Dim l As New List(Of Integer)\n    l.Add(7)\n    Console.WriteLine(l.Count)\n  End Sub\nEnd Module",
            "1").SetName("Pin_GenericList_Count");
        yield return new TestCaseData(
            "For Each over a List emits System::GetEnumerator/MoveNext/get_Current unlowered (no enumerator support).",
            "Module M\n  Sub Main()\n    Dim l As New List(Of Integer)\n    l.Add(1)\n    l.Add(2)\n    l.Add(3)\n    Dim sum As Integer = 0\n    For Each x In l\n      sum = sum + x\n    Next\n    Console.WriteLine(sum)\n  End Sub\nEnd Module",
            "6").SetName("Pin_ForEach_List");
    }

    [TestCaseSource(nameof(ParityCorpus))]
    public void RunsOnIL2Cpp(string program, string expected)
    {
        var output = ILCppHarness.CompileAndRun(program, "ParityProbe");
        var normalized = output.Replace("\r\n", "\n").Trim();
        Assert.That(normalized, Is.EqualTo(expected),
            "IL2CPP parity mismatch.\n--- program ---\n" + program + "\n--- output ---\n" + output);
    }

    /// <summary>
    /// Each pinned gap must STILL be broken — the pin asserts the broken state POSITIVELY
    /// (the repo's pinning convention: pins go RED the day the fix lands, which is the signal
    /// to move the program into <see cref="ParityCorpus"/> with its expectation and delete
    /// the pin). NUnit records a caught assertion failure anyway, so the broken-state check
    /// goes through <see cref="ILCppHarness.TryCompileAndRun"/>, which never asserts.
    /// </summary>
    [TestCaseSource(nameof(KnownUnsupportedPrograms))]
    public void PinnedGap_StillBroken(string reason, string program, string expected)
    {
        var r = ILCppHarness.TryCompileAndRun(program, "PinProbe");
        var printsVbcsAnswer = r.Compiled && r.Ran && !r.TimedOut
            && r.StdOut.Replace("\r\n", "\n").Trim() == expected;

        Assert.That(printsVbcsAnswer, Is.False,
            "This pinned gap appears CLOSED (" + reason + ") — move the program into ParityCorpus with its expected output and delete this pin.");
    }
}
