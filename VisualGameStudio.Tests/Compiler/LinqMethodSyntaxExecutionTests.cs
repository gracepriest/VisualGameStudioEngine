using NUnit.Framework;

namespace VisualGameStudio.Tests.Compiler;

/// <summary>
/// The LINQ METHOD SYNTAX — <c>items.Select(Function(x) ...)</c> — as the same feature as a
/// query expression (#224). Before this, the direct form typed Object: the lambda's parameter
/// was uninferrable ("Cannot infer type for lambda parameter 'x'"), and a <c>For Each</c> over
/// the result bound <c>n</c> as Object ("Arithmetic operator '+' requires numeric operands").
/// The analyzer now types the call IEnumerable(Of U) and target-types the lambda from the
/// source element; the IR builder lowers through <c>QueryOperator</c>, the query's own seam —
/// so C#/JavaScript run it and C++/MSIL refuse it with the query's message, all measured here.
/// </summary>
[TestFixture]
[NonParallelizable]   // the C# leg redirects Console.Out (FourBackends)
public class LinqMethodSyntaxExecutionTests
{
    private const string SelectForEach =
        "Module M\n  Sub Main()\n    Dim items As New List(Of Integer)\n    items.Add(1)\n    items.Add(2)\n    items.Add(4)\n    Dim total As Integer = 0\n    For Each n In items.Select(Function(x) x * 2)\n      total = total + n\n    Next\n    Console.WriteLine(total)\n  End Sub\nEnd Module";

    private const string SelectForEachInClass =
        "Class Box\n  Public Function Evens() As Integer\n    Dim items As New List(Of Integer)\n    items.Add(1)\n    items.Add(2)\n    items.Add(4)\n    Dim total As Integer = 0\n    For Each n In items.Select(Function(x) x * 2)\n      total = total + n\n    Next\n    Return total\n  End Function\nEnd Class\nModule M\n  Sub Main()\n    Console.WriteLine(New Box().Evens())\n  End Sub\nEnd Module";

    private const string ChainedWhereSelect =
        "Module M\n  Sub Main()\n    Dim items As New List(Of Integer)\n    items.Add(1)\n    items.Add(2)\n    items.Add(3)\n    items.Add(4)\n    Dim total As Integer = 0\n    For Each n In items.Where(Function(x) x > 1).Select(Function(x) x * 10)\n      total = total + n\n    Next\n    Console.WriteLine(total)\n  End Sub\nEnd Module";

    private const string OrderByTake =
        "Module M\n  Sub Main()\n    Dim items As New List(Of Integer)\n    items.Add(3)\n    items.Add(1)\n    items.Add(2)\n    Dim first As Integer = 0\n    For Each n In items.OrderBy(Function(x) x).Take(1)\n      first = n\n    Next\n    Console.WriteLine(first)\n  End Sub\nEnd Module";

    [Test]
    public void SelectForEach_CSharp_Runs()
        => Assert.That(FourBackends.Norm(FourBackends.RunEmittedCSharp(SelectForEach)), Is.EqualTo("14"));

    [Test]
    public void SelectForEachInClass_CSharp_Runs()
        => Assert.That(FourBackends.Norm(FourBackends.RunEmittedCSharp(SelectForEachInClass)), Is.EqualTo("14"));

    [Test]
    public void SelectForEach_JavaScript_Runs()
        => Assert.That(FourBackends.Norm(JavaScriptExecutionTests.RunJs(SelectForEach)), Is.EqualTo("14"));

    [Test]
    public void ChainedWhereSelect_CSharp_Runs()
        => Assert.That(FourBackends.Norm(FourBackends.RunEmittedCSharp(ChainedWhereSelect)), Is.EqualTo("90"));

    [Test]
    public void ChainedWhereSelect_JavaScript_Runs()
        => Assert.That(FourBackends.Norm(JavaScriptExecutionTests.RunJs(ChainedWhereSelect)), Is.EqualTo("90"));

    [Test]
    public void OrderByTake_CSharp_Runs()
        => Assert.That(FourBackends.Norm(FourBackends.RunEmittedCSharp(OrderByTake)), Is.EqualTo("1"));
}
