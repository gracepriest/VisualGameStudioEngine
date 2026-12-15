using System.Collections.Generic;
using System.Linq;
using BasicLang.Compiler;
using BasicLang.Compiler.SemanticAnalysis;
using NUnit.Framework;

namespace VisualGameStudio.Tests.Compiler;

/// <summary>
/// <c>Exit</c> and <c>Continue</c> act on the nearest loop of the kind they NAME, RUN on C#, C++,
/// JavaScript and MSIL: <c>Exit Do</c> inside a For inside a Do leaves both loops. They used to act
/// on the innermost loop whatever they named, silently.
///
/// <para>Every expected string is vbc's output for the same program. Every row is HangSafe: the
/// failure mode is an endless loop.</para>
/// </summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class ExitContinueLoopKindExecutionTests
{
    /// <summary>Every mix of loops an Exit leaves two or three of, a Select Case in between, and loops only such an Exit ends.</summary>
    private static readonly TempProbe ExitKind = P("exit_kind", """
        Function FirstOver(limit As Integer) As Integer
            Dim n As Integer = 0
            Do
                For i As Integer = 1 To 10
                    n = n + i
                    If n > limit Then Exit Do
                Next
                n = n + 100
            Loop
            Return n
        End Function

        Sub Main()
            Dim a As New List(Of Integer)
            a.Add(1)
            a.Add(2)
            a.Add(3)
            Dim t As Integer = 0
            Dim k As Integer = 0

            ' Exit Do out of a For, pre-test and bottom-tested
            Do While k < 3
                k = k + 1
                For i As Integer = 1 To 4
                    If i = 3 AndAlso k = 2 Then Exit Do
                    t = t + i
                Next
                t = t + 100
            Loop
            Console.WriteLine(t)

            t = 0
            k = 0
            Do
                k = k + 1
                For i As Integer = 1 To 4
                    If i = 3 Then Exit Do
                    t = t + i
                Next
                t = t + 100
            Loop Until k >= 3
            Console.WriteLine(t)

            ' Exit While out of a For Each
            t = 0
            k = 0
            While k < 3
                k = k + 1
                For Each x As Integer In a
                    If x = 2 AndAlso k = 2 Then Exit While
                    t = t + x
                Next
                t = t + 100
            End While
            Console.WriteLine(t)

            ' Exit For out of a Do, a While, and (from a For Each) both at once
            t = 0
            For i As Integer = 1 To 3
                k = 0
                Do
                    k = k + 1
                    If i = 2 Then Exit For
                    t = t + k
                Loop While k < 2
                t = t + 100
            Next
            Console.WriteLine(t)

            t = 0
            For Each x As Integer In a
                k = 0
                Do
                    k = k + 1
                    While True
                        t = t + 1
                        If x = 3 Then Exit For
                        If t > 5 Then Exit Do
                        Exit While
                    End While
                    t = t + 10
                Loop While k < 2
                t = t + 100
            Next
            Console.WriteLine(t)

            ' The nearest loop of the kind, not the outermost
            t = 0
            For i As Integer = 1 To 2
                Do
                    For j As Integer = 1 To 5
                        Select Case j
                            Case 2
                                t = t + 10
                            Case 3
                                Exit Do
                        End Select
                        t = t + 1
                    Next
                    t = t + 1000
                Loop
                t = t + 100
            Next
            Console.WriteLine(t)

            ' Loops left only by the exit
            Console.WriteLine(FirstOver(20))
            Do
                For Each x As Integer In a
                    Exit Do
                Next
            Loop
            Console.WriteLine("end")
        End Sub
        """, "113\n3\n107\n103\n214\n224\n21\nend");

    /// <summary>Every loop form, continued from a loop of another kind inside it.</summary>
    private static readonly TempProbe ContinueKind = P("continue_kind", """
        Sub Main()
            Dim a As New List(Of Integer)
            a.Add(1)
            a.Add(2)
            a.Add(3)
            Dim t As Integer = 0
            Dim k As Integer = 0

            ' Continue Do out of a For and a For Each; pre-test, While test, Until test, no test
            Do While k < 3
                k = k + 1
                For i As Integer = 1 To 4
                    If i = 3 AndAlso k = 2 Then Continue Do
                    t = t + i
                Next
                t = t + 100
            Loop
            Console.WriteLine(t)

            t = 0
            k = 0
            Do
                k = k + 1
                For Each x As Integer In a
                    If x = 2 Then Continue Do
                    t = t + x
                Next
                t = t + 100
            Loop While k < 3
            Console.WriteLine(t)

            t = 0
            k = 0
            Do
                k = k + 1
                For Each x As Integer In a
                    If x = 2 AndAlso k > 1 Then Continue Do
                    t = t + x
                Next
                t = t + 100
            Loop Until k >= 3
            Console.WriteLine(t)

            t = 0
            k = 0
            Do
                k = k + 1
                If k > 3 Then Exit Do
                For i As Integer = 1 To 3
                    If i = 2 Then Continue Do
                    t = t + i
                Next
                t = t + 100
            Loop
            Console.WriteLine(t)

            ' Continue While out of a For Each inside a Do
            t = 0
            k = 0
            While k < 3
                k = k + 1
                Do
                    For Each x As Integer In a
                        If x = 2 AndAlso k = 2 Then Continue While
                        t = t + x
                    Next
                    t = t + 10
                    Exit Do
                Loop
                t = t + 100
            End While
            Console.WriteLine(t)

            ' Continue For out of a While and a Do, with a step
            t = 0
            For i As Integer = 10 To 1 Step -3
                k = 0
                While True
                    k = k + 1
                    If k = 2 AndAlso i = 7 Then Continue For
                    t = t + i
                    If k = 3 Then Exit While
                End While
                t = t + 100
            Next
            Console.WriteLine(t)

            t = 0
            For Each x As Integer In a
                k = 0
                Do
                    k = k + 1
                    Select Case x
                        Case 2
                            Continue For
                        Case Else
                            t = t + x
                    End Select
                Loop Until k >= 2
                t = t + 100
            Next
            Console.WriteLine(t)
        End Sub
        """, "223\n3\n108\n3\n233\n352\n208");

    /// <summary>A loop condition that is itself control flow. Not on JavaScript, which refuses such a condition by name.</summary>
    private static readonly TempProbe ShortCircuit = P("kind_shortcircuit", """
        Sub Main()
            Dim t As Integer = 0
            Dim k As Integer = 0
            While k < 4 AndAlso t < 200
                k = k + 1
                For i As Integer = 1 To 3
                    If i = 2 Then Continue While
                    t = t + i
                Next
                t = t + 100
            End While
            Console.WriteLine(t)

            t = 0
            k = 0
            Do
                k = k + 1
                For i As Integer = 1 To 3
                    If i = 2 Then Continue Do
                    If k = 3 Then Exit Do
                    t = t + i
                Next
                t = t + 100
            Loop While k < 9 AndAlso t < 200
            Console.WriteLine(t)
        End Sub
        """, "4\n2", Bk.All & ~Bk.JavaScript);

    /// <summary>The jump also leaves a Try: between the loops, inside the inner one, with a Finally at each level; and loops wholly inside a Catch or a Finally.</summary>
    private static readonly TempProbe AcrossTry = P("kind_try", """
        Sub Main()
            Dim a As New List(Of Integer)
            a.Add(1)
            a.Add(2)
            a.Add(3)
            Dim t As Integer = 0
            Dim k As Integer = 0

            ' Two Finallys crossed, one inside each loop
            For i As Integer = 1 To 3
                Try
                    k = 0
                    Do
                        k = k + 1
                        Try
                            If i = 2 Then Exit For
                            If k = 2 Then Continue For
                            t = t + 1
                        Finally
                            t = t + 10
                        End Try
                        t = t + 100
                    Loop
                Finally
                    t = t + 1000
                End Try
            Next
            Console.WriteLine(t)

            ' The Try between the loops
            t = 0
            k = 0
            Do While k < 3
                k = k + 1
                Try
                    For Each x As Integer In a
                        If x = 2 AndAlso k = 1 Then Continue Do
                        If x = 2 AndAlso k = 2 Then Exit Do
                        t = t + x
                    Next
                Catch ex As Exception
                    t = -1
                Finally
                    t = t + 1000
                End Try
                t = t + 100
            Loop
            Console.WriteLine(t)

            ' The Try inside the inner loop
            t = 0
            k = 0
            While k < 3
                k = k + 1
                For Each x As Integer In a
                    Try
                        If x = 2 AndAlso k = 2 Then Continue While
                        t = t + x
                    Finally
                        t = t + 1000
                    End Try
                Next
                t = t + 100
            End While
            Console.WriteLine(t)

            ' All of it inside a Catch, and inside a Finally
            t = 0
            Try
                Throw New ArgumentException("x")
            Catch ex As ArgumentException
                k = 0
                Do
                    k = k + 1
                    For Each x As Integer In a
                        If x = 2 AndAlso k = 1 Then Continue Do
                        If x = 3 Then Exit Do
                        t = t + x
                    Next
                Loop
            Catch ex As Exception
                t = -1
            Finally
                Do
                    For Each x As Integer In a
                        If x = 3 Then Exit Do
                        t = t + 100
                    Next
                Loop
            End Try
            Console.WriteLine(t)
        End Sub
        """, "2131\n2002\n8213\n204");

    /// <summary>ADR-0014: the jump leaves two loops whose bodies each run inside the try that saves a captured Dim.</summary>
    private static readonly TempProbe Captured = P("kind_captured", """
        Sub Main()
            Dim fs As New List(Of Func(Of Integer))
            Dim a As New List(Of Integer)
            a.Add(1)
            a.Add(2)
            a.Add(3)
            Dim k As Integer = 0

            ' A captured Dim in each of two loops, both left at once
            Do While k < 3
                k = k + 1
                Dim outer As Integer = k * 100
                For i As Integer = 1 To 3
                    Dim inner As Integer = outer + i
                    fs.Add(Function() inner + outer)
                    inner = inner + 10
                    If k = 1 AndAlso i = 2 Then Continue Do
                    If k = 2 AndAlso i = 1 Then Exit Do
                Next
            Loop

            ' A counted For's step, after the finally, from a While
            For i As Integer = 1 To 3
                Dim x As Integer = i
                k = 0
                While True
                    k = k + 1
                    Dim y As Integer = x * 10
                    fs.Add(Function() x + y)
                    If i = 2 Then Continue For
                    If k = 2 Then Exit While
                End While
                x = x + 1000
            Next

            ' A For Each, from a bottom-tested Do
            For Each e As Integer In a
                Dim z As Integer = e
                k = 0
                Do
                    k = k + 1
                    fs.Add(Function() z + e * 10)
                    If e = 2 Then Continue For
                Loop While k < 2
                z = z + 5000
            Next

            ' A For Each body with a captured Dim, left for the Do around it
            k = 0
            Do
                k = k + 1
                For Each e As Integer In a
                    Dim w As Integer = e + k * 100
                    fs.Add(Function() w)
                    If e = 2 AndAlso k = 1 Then Continue Do
                    If e = 1 AndAlso k = 2 Then Exit Do
                Next
            Loop
            For Each f As Func(Of Integer) In fs
                Console.WriteLine(f())
            Next
        End Sub
        """, "211\n212\n411\n1011\n1011\n22\n1033\n1033\n5011\n5011\n22\n5033\n5033\n101\n102\n201");

    private static IEnumerable<TestCaseData> Rows()
    {
        foreach (var probe in new[] { ExitKind, ContinueKind, ShortCircuit, AcrossTry, Captured })
            foreach (var backend in TempExec.Backends(probe.Agrees))
                yield return new TestCaseData(probe, backend).SetName($"{{m}}({probe.Id}, {TempExec.TargetName(backend)})");
    }

    [Test, TestCaseSource(nameof(Rows))]
    public void ExitAndContinue_ActOnTheLoopTheyName(TempProbe probe, Bk backend)
        => TempExec.AssertMatchesInEveryEntryPoint(backend, probe.Source, probe.Vb, probe.Id, probe.HangSafe);

    private static TempProbe P(string id, string source, string vb, Bk agrees = Bk.All) => new(id, source, vb, agrees, HangSafe: true);
}

/// <summary>An <c>Exit</c> or <c>Continue</c> with no loop of that kind around it is refused, with
/// vbc's numbers, words and lines.</summary>
[TestFixture]
public class ExitContinueLoopKindDiagnosticsTests
{
    private const string NoSuchLoop = """
        Sub Main()
            For i As Integer = 1 To 2
                Exit Do
                Continue Do
                Exit While
                Continue While
            Next
            Do
                Exit For
                Continue For
                Dim f As Action = Sub()
                                      Exit Do
                                  End Sub
            Loop
            Exit For
        End Sub
        """;

    [Test]
    public void NoLoopOfThatKind_IsRefused()
    {
        var parser = new Parser(new Lexer(NoSuchLoop).Tokenize());
        var ast = parser.Parse();
        Assert.That(parser.Errors, Is.Empty);
        var analyzer = new SemanticAnalyzer();
        analyzer.Analyze(ast);

        Assert.That(analyzer.Errors.Select(e => (e.Line, e.ErrorCode)), Is.EqualTo(new[]
        {
            (3, "BC30089"), (4, "BC30782"), (5, "BC30097"), (6, "BC30784"),
            (9, "BC30096"), (10, "BC30783"), (12, "BC30089"), (15, "BC30096"),
        }));
        Assert.That(analyzer.Errors.First().Message, Does.Contain("'Exit Do' can only appear inside a 'Do' statement."));
    }
}
