using System.Collections.Generic;
using NUnit.Framework;

namespace VisualGameStudio.Tests.Compiler;

/// <summary>
/// <c>Continue For / Do / While</c>, RUN on C#, C++, JavaScript and MSIL.
///
/// <para>The statement arrived as an ordinary branch to the block that ends an iteration. The
/// goto backends (C++, MSIL) were right by construction. The two that rebuild structure read that
/// branch as "the end of the body — the braces do it" and emitted nothing, so the statements the
/// user skipped RAN: on C# for every loop but a counted For, on JavaScript for every loop — and
/// there a counted For's step was written inside the <c>If</c> that continued, so every other
/// path looped forever. All of it compiled clean. <see cref="CSharpContinueForTests"/> covers only
/// C#'s counted For.</para>
///
/// <para>Every expected string is vbc's output for the same program. Every row is HangSafe: the
/// failure mode is an endless loop.</para>
/// </summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class ContinueStatementExecutionTests
{
    /// <summary>Counted For: from an If, an Else, a Select Case, a Try with a Finally, with a Step, and as the body's last statement.</summary>
    private static readonly TempProbe CountedFor = P("continue_for", """
        Sub Main()
            Dim t As Integer = 0
            For i As Integer = 1 To 5
                If i = 3 Then Continue For
                t = t + i
            Next
            Console.WriteLine(t)

            t = 0
            For i As Integer = 10 To 1 Step -3
                If i > 5 Then
                    t = t + 100
                Else
                    Continue For
                End If
                t = t + i
            Next
            Console.WriteLine(t)

            t = 0
            For i As Integer = 1 To 6
                Select Case i
                    Case 2, 4
                        Continue For
                    Case Else
                        t = t + 10
                End Select
                t = t + i
            Next
            Console.WriteLine(t)

            t = 0
            For i As Integer = 1 To 4
                Try
                    If i = 2 Then Continue For
                    t = t + i
                Finally
                    t = t + 1000
                End Try
                t = t + 100
            Next
            Console.WriteLine(t)

            t = 0
            For i As Integer = 1 To 4
                t = t + i
                Continue For
            Next
            Console.WriteLine(t)
        End Sub
        """, "12\n217\n55\n4308\n10");

    /// <summary>For Each: from an If, a Select Case and a Try, and beside an Exit For to the same block.</summary>
    private static readonly TempProbe ForEach = P("continue_foreach", """
        Sub Main()
            Dim a As New List(Of Integer)
            a.Add(1)
            a.Add(2)
            a.Add(3)
            a.Add(4)
            Dim t As Integer = 0
            For Each x As Integer In a
                If x = 2 Then Continue For
                t = t + x
            Next
            Console.WriteLine(t)

            t = 0
            For Each x As Integer In a
                Select Case x
                    Case 2
                        Continue For
                    Case 4
                        Exit For
                End Select
                t = t + x
            Next
            Console.WriteLine(t)

            t = 0
            For Each x As Integer In a
                Try
                    If x = 3 Then Continue For
                    t = t + x
                Catch ex As Exception
                    t = -1
                End Try
                t = t + 100
            Next
            Console.WriteLine(t)

            t = 0
            For Each x As Integer In a
                Try
                    If x = 3 Then Continue For
                    t = t + x
                Finally
                    t = t + 1000
                End Try
                t = t + 100
            Next
            Console.WriteLine(t)
        End Sub
        """, "8\n4\n307\n4307");

    /// <summary>The pre-test loops: While, Do While and Do Until.</summary>
    private static readonly TempProbe PreTest = P("continue_pretest", """
        Sub Main()
            Dim t As Integer = 0
            Dim i As Integer = 0
            While i < 5
                i = i + 1
                If i = 3 Then Continue While
                t = t + i
            End While
            Console.WriteLine(t)

            t = 0
            i = 0
            Do While i < 5
                i = i + 1
                If i = 3 Then Continue Do
                t = t + i
            Loop
            Console.WriteLine(t)

            t = 0
            i = 0
            Do Until i >= 5
                i = i + 1
                If i = 3 Then Continue Do
                t = t + i
            Loop
            Console.WriteLine(t)
        End Sub
        """, "12\n12\n12");

    /// <summary>
    /// A loop condition that is itself control flow. Not on JavaScript, which refuses such a
    /// condition by name — Continue or no Continue.
    /// </summary>
    private static readonly TempProbe ShortCircuit = P("continue_shortcircuit", """
        Sub Main()
            Dim t As Integer = 0
            Dim i As Integer = 0
            While i < 5 AndAlso t < 7
                i = i + 1
                If i = 3 Then Continue While
                t = t + i
            End While
            Console.WriteLine(t)

            t = 0
            i = 0
            Do
                i = i + 1
                If i >= 5 Then Continue Do
                t = t + i
            Loop While i < 5 AndAlso t < 100
            Console.WriteLine(t)
        End Sub
        """, "7\n10", Bk.All & ~Bk.JavaScript);

    /// <summary>
    /// The bottom-tested loops. A Continue goes to the CONDITION: the last row of each shape
    /// continues on the iteration whose test ends the loop, so skipping the test runs one too many
    /// (or never ends).
    /// </summary>
    private static readonly TempProbe PostTest = P("continue_posttest", """
        Sub Main()
            Dim t As Integer = 0
            Dim i As Integer = 0
            Do
                i = i + 1
                If i = 3 Then Continue Do
                t = t + i
            Loop While i < 5
            Console.WriteLine(t)

            t = 0
            i = 0
            Do
                i = i + 1
                If i = 5 Then Continue Do
                t = t + i
            Loop Until i >= 5
            Console.WriteLine(t)

            t = 0
            i = 0
            Do
                i = i + 1
                If i = 2 Then Continue Do
                If i > 4 Then Exit Do
                t = t + i
            Loop
            Console.WriteLine(t)
        End Sub
        """, "12\n10\n8");

    /// <summary>Nested loops: each Continue belongs to the innermost loop, and the outer one keeps stepping.</summary>
    private static readonly TempProbe Nested = P("continue_nested", """
        Sub Main()
            Dim a As New List(Of Integer)
            a.Add(1)
            a.Add(2)
            a.Add(3)
            Dim t As Integer = 0
            For i As Integer = 1 To 3
                If i = 2 Then Continue For
                For Each x As Integer In a
                    If x = 2 Then Continue For
                    t = t + i * 10 + x
                Next
                t = t + 1000
            Next
            Console.WriteLine(t)

            t = 0
            Dim k As Integer = 0
            Do
                k = k + 1
                For j As Integer = 1 To 3
                    If j = 2 Then Continue For
                    t = t + j
                Next
                If k = 2 Then Continue Do
                t = t + 100
            Loop While k < 3
            Console.WriteLine(t)
        End Sub
        """, "2088\n212");

    /// <summary>ADR-0014: a body with a captured Dim runs inside a try whose finally saves it, and a For's step follows that finally.</summary>
    private static readonly TempProbe Captured = P("continue_captured", """
        Sub Main()
            Dim fs As New List(Of Func(Of Integer))
            For i As Integer = 1 To 4
                Dim x As Integer = i * 10
                If i = 2 Then Continue For
                fs.Add(Function() x)
            Next
            Dim k As Integer = 0
            Do
                k = k + 1
                Dim y As Integer = k
                If k = 2 Then Continue Do
                fs.Add(Function() y)
            Loop While k < 3
            For j As Integer = 1 To 3
                Dim z As Integer = j * 100
                Try
                    If j = 2 Then Continue For
                    fs.Add(Function() z)
                Finally
                    z = z + 1
                End Try
            Next
            For Each f As Func(Of Integer) In fs
                Console.WriteLine(f())
            Next
        End Sub
        """, "10\n30\n40\n1\n3\n101\n301");

    private static IEnumerable<TestCaseData> Rows()
    {
        foreach (var probe in new[] { CountedFor, ForEach, PreTest, PostTest, ShortCircuit, Nested, Captured })
            foreach (var backend in TempExec.Backends(probe.Agrees))
                yield return new TestCaseData(probe, backend).SetName($"{{m}}({probe.Id}, {TempExec.TargetName(backend)})");
    }

    [Test, TestCaseSource(nameof(Rows))]
    public void Continue_SkipsTheRestOfTheBody_AndTheLoopStillEnds(TempProbe probe, Bk backend)
        => TempExec.AssertMatchesInEveryEntryPoint(backend, probe.Source, probe.Vb, probe.Id, probe.HangSafe);

    private static TempProbe P(string id, string source, string vb, Bk agrees = Bk.All) => new(id, source, vb, agrees, HangSafe: true);
}
