using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using BasicLang.Compiler;
using BasicLang.Compiler.IR.Optimization;
using BasicLang.Compiler.CodeGen.CSharp;
using BasicLang.Compiler.CodeGen.CPlusPlus;
using BasicLang.Compiler.CodeGen.JavaScript;

namespace VisualGameStudio.Tests.Compiler;

/// <summary>
/// Language features that compiled to the wrong program, or not at all, on one backend: each is
/// compiled through the project path, optimized, and RUN on C#, JavaScript and C++, with the files
/// in both orders.
/// </summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable] // the C# leg redirects Console.Out
public class LanguageGapRunTests
{
    private string _dir = "";

    [SetUp]
    public void SetUp() =>
        _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "BasicLang_Gaps_" + Path.GetRandomFileName())).FullName;

    [TearDown]
    public void TearDown()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private void RunsOnEveryBackend(string expected, params (string Name, string Text)[] files) => Run(expected, true, files);

    private void RunsOnCSharpAndCpp(string expected, params (string Name, string Text)[] files) => Run(expected, false, files);

    private void Run(string expected, bool javaScript, (string Name, string Text)[] files)
    {
        expected = expected.Replace("\r\n", "\n");
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(_dir, name), text);
        var paths = files.Where(f => Path.GetExtension(f.Name) is ".bas" or ".mod").Select(f => Path.Combine(_dir, f.Name)).ToArray();
        foreach (var order in paths.Length == 1 ? new[] { paths } : new[] { paths, paths.Reverse().ToArray() })
        {
            var label = string.Join(",", order.Select(Path.GetFileName));
            var result = new BasicCompiler().CompileProjectFiles(order);
            Assert.That(result.HasErrors, Is.False, $"[{label}] {string.Join(" | ", result.AllErrors.Select(e => e.Message))}");
            var ir = result.CombinedIR!;
            var pipeline = new OptimizationPipeline();
            pipeline.AddStandardPasses();
            pipeline.Run(ir);

            var cs = new CSharpCodeGenerator().Generate(ir);
            Assert.That(FourBackends.Norm(FourBackends.RunEmittedCSharpText(cs)), Is.EqualTo(expected), $"C# [{label}]\n{cs}");
            if (javaScript)
            {
                var js = new JavaScriptCodeGenerator().Generate(ir);
                Assert.That(FourBackends.Norm(JavaScriptExecutionTests.RunNodeScript(js)), Is.EqualTo(expected), $"JavaScript [{label}]\n{js}");
            }
            var cpp = new CppCodeGenerator(new CppCodeGenOptions { GenerateComments = false }).Generate(ir);
            // The harness calls cl without /utf-8; the mark says the same thing.
            Assert.That(FourBackends.Norm(BclE2E.CompileRun(cpp.Any(c => c > 127) ? "\uFEFF" + cpp : cpp)), Is.EqualTo(expected), $"C++ [{label}]");
        }
    }

    /// <summary>A member of <c>Box(Of Integer)</c> is an Integer: it was typed as the bare T.</summary>
    [Test]
    public void AGenericClass_KeepsTheTypesOfItsMembers() => RunsOnEveryBackend(@"8
Rex!
Rex
Rex!
7",
        ("Main.bas", @"Class Box(Of T)
    Public Value As T
    Public Items As List(Of T)
    Public Sub New(v As T)
        Value = v
        Items = New List(Of T)()
        Items.Add(v)
    End Sub
    Public Function Top() As T
        Return Items(0)
    End Function
    Public Function Size() As Integer
        Return Items.Count
    End Function
End Class
Class Dog
    Public Name As String
    Public Function Bark() As String
        Return Name & ""!""
    End Function
End Class
Module Program
    Function Same(Of T)(x As T) As T
        Return x
    End Function
    Sub Main()
        Dim b As New Box(Of Integer)(7)
        Console.WriteLine(b.Top() + b.Size())
        Dim d As New Dog()
        d.Name = ""Rex""
        Dim c As New Box(Of Dog)(d)
        Console.WriteLine(c.Top().Bark())
        Console.WriteLine(c.Value.Name)
        Console.WriteLine(Same(Of Dog)(d).Bark())
        Dim n As New Box(Of Box(Of Integer))(b)
        Console.WriteLine(n.Top().Top())
    End Sub
End Module
"));

    /// <summary>The same class from another file, in either compile order.</summary>
    [Test]
    public void AGenericClassInAnotherFile_KeepsTheTypesOfItsMembers() => RunsOnEveryBackend(@"8
q
q
q
6
6",
        ("Main.bas", @"Module Program
    Sub Main()
        Dim b As New Box(Of Integer)(7)
        Console.WriteLine(b.Top() + 1)
        Dim w As New Box(Of Widget)(New Widget(""q""))
        Console.WriteLine(w.Top().Label)
        Console.WriteLine(Pick(Of Widget)(w.Top()).Label)
        Console.WriteLine(Pick(w.Top()).Label)
        Dim l As List(Of Integer) = MakeList()
        Console.WriteLine(l(0) + 1)
        Console.WriteLine(First2(l) + 1)
    End Sub
    Function Pick(Of T)(x As T) As T
        Return x
    End Function
    Function First2(Of T)(x As List(Of T)) As T
        Return x(0)
    End Function
    Function MakeList() As List(Of Integer)
        Dim r As New List(Of Integer)
        r.Add(5)
        Return r
    End Function
End Module
"),
        ("ZBox.bas", @"Class Box(Of T)
    Public Value As T
    Public Sub New(v As T)
        Value = v
    End Sub
    Public Function Top() As T
        Return Value
    End Function
End Class
Class Widget
    Public Label As String
    Public Sub New(s As String)
        Label = s
    End Sub
End Class
"));

    /// <summary><c>T As IShape</c>: C++ wrote <c>.</c> on a shared_ptr.</summary>
    [Test]
    public void AConstrainedTypeParameter_ReachesTheMembersOfItsInterface() => RunsOnEveryBackend(@"meow!
meow!",
        ("Main.bas", @"Interface ISay
    Function Say() As String
End Interface
Class Cat
    Implements ISay
    Public Function Say() As String Implements ISay.Say
        Return ""meow""
    End Function
End Class
Module Program
    Function Talk(Of T As ISay)(x As T) As String
        Return x.Say() & ""!""
    End Function
    Sub Main()
        Console.WriteLine(Talk(Of Cat)(New Cat()))
        Console.WriteLine(Talk(New Cat()))
    End Sub
End Module
"));

    /// <summary>Two objects' handlers, a lambda, and a class listening to itself. C++ had no working event.</summary>
    [Test]
    public void Events_AreRaisedToEveryHandler_AndRemoveHandlerFindsTheSameOne() => RunsOnEveryBackend(@"at1
bt1
total 1
lambda
bt2
total 3
lambda",
        ("Main.bas", @"Class Clock
    Public Event Tick(n As Integer, s As String)
    Public Event Done()
    Private total As Integer
    Public Sub New()
        AddHandler Tick, AddressOf Count
        AddHandler Me.Done, AddressOf Me.Finish
    End Sub
    Private Sub Count(n As Integer, s As String)
        total = total + n
    End Sub
    Private Sub Finish()
        Console.WriteLine(""total "" & total)
    End Sub
    Public Sub Go(n As Integer)
        RaiseEvent Tick(n, ""t"")
        RaiseEvent Done()
    End Sub
End Class
Class Listener
    Public Name As String
    Public Sub Hear(n As Integer, s As String)
        Console.WriteLine(Name & s & n)
    End Sub
End Class
Module Program
    Sub Main()
        Dim c As New Clock()
        Dim a As New Listener()
        a.Name = ""a""
        Dim b As New Listener()
        b.Name = ""b""
        AddHandler c.Tick, AddressOf a.Hear
        AddHandler c.Tick, AddressOf b.Hear
        AddHandler c.Done, Sub() Console.WriteLine(""lambda"")
        c.Go(1)
        RemoveHandler c.Tick, AddressOf a.Hear
        c.Go(2)
    End Sub
End Module
"));

    /// <summary>RaiseEvent in a lambda goes through the captured Me.</summary>
    [Test]
    public void AnEventOfADelegateType_IsRaisedInsideALambda() => RunsOnEveryBackend(@"5
6
5",
        ("Main.bas", @"Delegate Sub Mover(x As Integer)
Class Pad
    Public Event Moved As Mover
    Public Event Hit As Action(Of Integer)
    Public Sub Go()
        Dim k As Integer = 5
        Dim f As Action = Sub() RaiseEvent Moved(k)
        f()
        RaiseEvent Hit(6)
    End Sub
End Class
Module Program
    Sub Show(x As Integer)
        Console.WriteLine(x)
    End Sub
    Sub Main()
        Dim p As New Pad()
        AddHandler p.Moved, AddressOf Show
        Dim h As Action(Of Integer) = AddressOf Show
        AddHandler p.Hit, h
        p.Go()
        RemoveHandler p.Hit, h
        p.Go()
    End Sub
End Module
"));

    /// <summary>Two files' Modules with the same names were two C++ definitions of one name.</summary>
    [Test]
    public void TwoFilesModules_MayDeclareTheSameVariables() => RunsOnEveryBackend(@"1
2",
        ("Main.bas", @"Module Program
    Sub Main()
        M1.Put()
        M2.Put()
        Console.WriteLine(M1.Value())
        Console.WriteLine(M2.Value())
    End Sub
End Module
"),
        ("M1.bas", @"Module M1
    Private K As Integer
    Public Sub Put()
        K = 1
    End Sub
    Public Function Value() As Integer
        Return K
    End Function
End Module
"),
        ("M2.bas", @"Module M2
    Private K As Integer
    Public Sub Put()
        K = 2
    End Sub
    Public Function Value() As Integer
        Return K
    End Function
End Module
"));

    /// <summary><c>Go()</c> inside M2 is M2's, though M1 in another file has one too.</summary>
    [Test]
    public void ABareNameInAModule_IsThatModulesOwn() => RunsOnEveryBackend(@"1:2
2:11
2:6",
        ("Main.bas", @"Module Program
    Sub Main()
        M1.Start()
        M2.Start()
        M2.N = 5
        M2.Start()
    End Sub
End Module
"),
        ("M1.bas", @"Module M1
    Public N As Integer = 1
    Public Sub Start()
        Go()
    End Sub
    Public Sub Go()
        N = N + 1
        Console.WriteLine(""1:"" & N)
    End Sub
End Module
"),
        ("M2.bas", @"Module M2
    Public N As Integer = 10
    Public Sub Start()
        Go()
    End Sub
    Public Sub Go()
        N = N + 1
        Console.WriteLine(""2:"" & N)
    End Sub
End Module
"));

    /// <summary><c>Up(1)</c> was CS1510 on C#. JavaScript refuses ByRef by design.</summary>
    [Test]
    public void ALiteralPassedByRef_IsCopied() => RunsOnCSharpAndCpp(@"2
4
8
21
8
d!
e!
seed1
seed2
3
8
11
12",
        ("Main.bas", @"Class Base1
    Public Sub Up(ByRef n As Integer)
        n = n + 1
        Console.WriteLine(n)
    End Sub
End Class
Class Kid
    Inherits Base1
    Public Sub Go()
        MyBase.Up(1)
        Me.Up(2 + 1)
        Up(7)
    End Sub
End Class
Module Helpers
    Public Function Twice(ByRef n As Integer) As Integer
        n = n * 2
        Return n
    End Function
    Public Sub Opt(Optional ByRef s As String = ""d"")
        s = s & ""!""
        Console.WriteLine(s)
    End Sub
End Module
Module Program
    Function Seed(n As Integer) As Integer
        Console.WriteLine(""seed"" & n)
        Return n
    End Function
    Function Add2(a As Integer, ByRef b As Integer) As Integer
        b = b + a
        Return b
    End Function
    Sub Main()
        Dim k As New Kid()
        k.Go()
        k.Up(20)
        Console.WriteLine(Helpers.Twice(4))
        Opt()
        Opt(""e"")
        Console.WriteLine(Add2(Seed(1), Seed(2)))
        Dim x As Integer = 3
        Console.WriteLine(Add2(1, x) + x)
        For i = 1 To 2
            Console.WriteLine(Add2(i, 10))
        Next
    End Sub
End Module
"));

    /// <summary>The lexer cut <c>Länge</c> at the ä.</summary>
    [Test]
    public void NonEnglishNames_AreNames() => RunsOnEveryBackend(@"8",
        ("Main.bas", @"Class Größe
    Public Größe2 As Integer
    Public Function Länge() As Integer
        Return Größe2 * 2
    End Function
End Class
Module Program
    Sub Main()
        Dim ß1 As New Größe()
        ß1.Größe2 = 4
        Console.WriteLine(ß1.Länge())
    End Sub
End Module
"));

    /// <summary>An include under an active #If.</summary>
    [Test]
    public void AnIncludeInsideAnIf_IsIncludedOnce() => RunsOnEveryBackend(@"1",
        ("Main.bas", @"#Define FOO
#IfDef FOO
#Include ""Extra.inc""
#EndIf
Module Program
    Sub Main()
        Console.WriteLine(One1())
    End Sub
End Module
"),
        ("Extra.inc", @"Module Extra
    Public Function One1() As Integer
        Return 1
    End Function
End Module
"));

    /// <summary>Two Modules with an <c>H</c>: bare it is the own one, declared above or below; <c>Other.H</c> is the other.</summary>
    [Test]
    public void AddressOf_NamesTheProcedureOfTheModuleMeant() => RunsOnEveryBackend(@"p
o
main1
other1
other1
o
p",
        ("Main.bas", @"Class Btn
    Public Event Done(s As String)
    Public Sub Fire()
        RaiseEvent Done(""1"")
    End Sub
End Class
Module Program
    Sub Main()
        Dim f As Action = AddressOf H
        f()
        Dim g As Action = AddressOf Other.H
        g()
        Dim b As New Btn()
        AddHandler b.Done, AddressOf OnDone
        AddHandler b.Done, AddressOf Other.OnDone
        b.Fire()
        RemoveHandler b.Done, AddressOf OnDone
        b.Fire()
        Other.Run()
        h()
    End Sub
    Sub H()
        Console.WriteLine(""p"")
    End Sub
    Sub OnDone(s As String)
        Console.WriteLine(""main"" & s)
    End Sub
End Module
"),
        ("Oth.bas", @"Module Other
    Public Sub Run()
        Dim f As Action = AddressOf H
        f()
    End Sub
    Public Sub H()
        Console.WriteLine(""o"")
    End Sub
    Public Sub OnDone(s As String)
        Console.WriteLine(""other"" & s)
    End Sub
End Module
"));

    /// <summary>A class method keeps its name when Modules share it.</summary>
    [Test]
    public void AddressOf_AMethodThatSharesAModuleProceduresName_IsTheMethod() => RunsOnEveryBackend(@"box
box
box",
        ("Main.bas", @"Class Box
    Public Sub H()
        Console.WriteLine(""box"")
    End Sub
    Public Sub Go()
        Dim f As Action = AddressOf H
        f()
        Dim g As Action = AddressOf Me.H
        g()
    End Sub
End Class
Module Program
    Sub H()
        Console.WriteLine(""p"")
    End Sub
    Sub Main()
        Dim b As New Box()
        b.Go()
        Dim f As Action = AddressOf b.H
        f()
    End Sub
End Module
"),
        ("Oth.bas", @"Module Other
    Public Sub H()
        Console.WriteLine(""o"")
    End Sub
End Module
"));

    /// <summary>AA's N is emitted as <c>AA_N</c>, which a local or parameter may already be called.</summary>
    [Test]
    public void ALocalSpelledLikeAQualifiedGlobal_DoesNotHideIt() => RunsOnEveryBackend(@"9
7",
        ("Main.bas", @"Module Program
    Dim N As Integer = 1
    Sub Show(AA_N As Integer)
        Console.WriteLine(AA.N + AA_N)
    End Sub
    Sub Main()
        Dim AA_N As Integer = 3
        Console.WriteLine(AA.N + AA_N + N)
        Show(2)
    End Sub
End Module
"),
        ("AA.bas", @"Module AA
    Public N As Integer = 5
End Module
"));

    /// <summary>Without the Import it is ambiguous; with it the imported file's is meant.</summary>
    [Test]
    public void AnImport_DecidesABareNameTwoFilesDeclare() => RunsOnEveryBackend(@"4
2",
        ("Main.bas", @"Import B
Module Program
    Sub Main()
        Console.WriteLine(Count)
        Console.WriteLine(Go())
    End Sub
End Module
"),
        ("A.mod", @"Public Count As Integer = 3
Public Function Go() As Integer
    Return 1
End Function
"),
        ("B.mod", @"Public Count As Integer = 4
Public Function Go() As Integer
    Return 2
End Function
"));

    /// <summary>AddHandler and RemoveHandler on a base class's event.</summary>
    [Test]
    public void AnInheritedEvent_CanBeNamedBare() => RunsOnEveryBackend(@"m1
end",
        ("Main.bas", @"Class Btn
    Public Event Done(s As String)
    Public Sub Fire()
        RaiseEvent Done(""1"")
    End Sub
End Class
Class Sub1
    Inherits Btn
    Public Sub Hook()
        AddHandler Done, AddressOf Mine
    End Sub
    Public Sub Unhook()
        RemoveHandler Done, AddressOf Mine
    End Sub
    Sub Mine(s As String)
        Console.WriteLine(""m"" & s)
    End Sub
End Class
Module Program
    Sub Main()
        Dim s As New Sub1()
        s.Hook()
        s.Fire()
        s.Unhook()
        s.Fire()
        Console.WriteLine(""end"")
    End Sub
End Module
"));

    /// <summary>C++ deduces no T from a string literal or a lambda.</summary>
    [Test]
    public void ATypeArgument_ReachesCpp() => RunsOnEveryBackend(@"b
q
2.5
v4
z
8",
        ("Main.bas", @"Class Box(Of T)
    Public V As T
    Public Sub New(x As T)
        V = x
    End Sub
    Public Function Map(Of R)(f As Func(Of T, R)) As R
        Return f(V)
    End Function
End Class
Module Program
    Function Pick(Of T)(a As T, b As T) As T
        Return b
    End Function
    Function Same(Of T)(a As T) As T
        Return a
    End Function
    Function Twice(Of T)(b As Box(Of T)) As String
        Return b.Map(Of String)(Function(x As T) ""z"")
    End Function
    Sub Main()
        Console.WriteLine(Pick(""a"", ""b""))
        Console.WriteLine(Same(""q""))
        Console.WriteLine(Pick(1, 2.5))
        Dim s As New Box(Of Integer)(4)
        Console.WriteLine(s.Map(Of String)(Function(x As Integer) ""v"" & x))
        Console.WriteLine(Twice(s))
        Dim n() As Integer = {7, 8}
        Console.WriteLine(Same(n)(1))
    End Sub
End Module
"));

    /// <summary>Its members were read as Module variables called <c>PtFinish</c>.</summary>
    [Test]
    public void AnEnumInAModule_Works() => RunsOnEveryBackend(@"e
s
f
light",
        ("Main.bas", @"Module Program
    Enum Pt
        Start
        Finish
    End Enum
    Function Flip(p As Pt) As Pt
        If p = Pt.Start Then Return Pt.Finish
        Return Pt.Start
    End Function
    Sub Main()
        Dim p As Pt = Pt.Finish
        If p = Pt.Finish Then Console.WriteLine(""e"")
        If Flip(p) = Pt.Start Then Console.WriteLine(""s"")
        Select Case p
            Case Pt.Start
                Console.WriteLine(""no"")
            Case Pt.Finish
                Console.WriteLine(""f"")
        End Select
        Other.Show()
    End Sub
End Module
"),
        ("Oth.bas", @"Module Other
    Public Enum Shade
        Dark = 3
        Light = 7
    End Enum
    Public Sub Show()
        Dim s As Shade = Shade.Light
        If s = Shade.Light Then Console.WriteLine(""light"")
    End Sub
End Module
"));

    /// <summary>In either compile order.</summary>
    [Test]
    public void AnEnumInAnotherFilesModule_Works() => RunsOnEveryBackend(@"light",
        ("Main.bas", @"Module Program
    Sub Main()
        Dim s As Shade = Shade.Light
        If s = Shade.Light Then Console.WriteLine(""light"")
    End Sub
End Module
"),
        ("Oth.bas", @"Module Other
    Public Enum Shade
        Dark = 3
        Light = 7
    End Enum
End Module
"));

    /// <summary><c>Case Top.A</c> and <c>Case Limits.Max</c>.</summary>
    [Test]
    public void ACase_CanNameAMember() => RunsOnEveryBackend(@"ab
ba
max
guard",
        ("Main.bas", @"Enum Top
    A
    B
End Enum
Module Limits
    Public Const Max As Integer = 9
End Module
Module Program
    Sub Say(t As Top)
        Select Case t
            Case Top.A Or Top.B
                Console.WriteLine(""ab"")
        End Select
        Select Case t
            Case Top.B, Top.A
                Console.WriteLine(""ba"")
            Case Else
                Console.WriteLine(""else"")
        End Select
    End Sub
    Sub Main()
        Say(Top.B)
        Dim n As Integer = 9
        Select Case n
            Case 1
                Console.WriteLine(""one"")
            Case Limits.Max
                Console.WriteLine(""max"")
        End Select
        Select Case n
            Case Limits.Max When n > 100
                Console.WriteLine(""no"")
            Case Else
                Console.WriteLine(""guard"")
        End Select
    End Sub
End Module
"));

    /// <summary>A member with a value of its own was written as the bare number.</summary>
    [Test]
    public void AnEnumWithValues_KeepsItsType() => RunsOnEveryBackend(@"light
flip
3",
        ("Main.bas", @"Enum Shade
    Dark = 3
    Light = 7
End Enum
Module Program
    Function Flip(s As Shade) As Shade
        If s = Shade.Dark Then Return Shade.Light
        Return Shade.Dark
    End Function
    Sub Main()
        Dim s As Shade = Shade.Light
        If s = Shade.Light Then Console.WriteLine(""light"")
        s = Shade.Dark
        If Flip(s) = Shade.Light Then Console.WriteLine(""flip"")
        Console.WriteLine(CInt(s))
    End Sub
End Module
"));
}
