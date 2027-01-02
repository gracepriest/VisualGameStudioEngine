using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using BasicLang.Compiler;
using BasicLang.Compiler.CodeGen.CPlusPlus;
using BasicLang.Compiler.ProjectSystem;
using BasicLang.Forms;
using BasicLang.Forms.Serialization;

namespace VisualGameStudio.Tests.Compiler;

/// <summary>The refusals, line numbers and file writers beside <see cref="LanguageGapRunTests"/>; nothing here runs a program.</summary>
[TestFixture]
public class LanguageGapTests
{
    private string _dir = "";

    [SetUp]
    public void SetUp() =>
        _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "BasicLang_GapsFast_" + Path.GetRandomFileName())).FullName;

    [TearDown]
    public void TearDown()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private CompilationResult Compile(params (string Name, string Text)[] files)
    {
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(_dir, name), text);
        return new BasicCompiler().CompileProjectFiles(
            files.Where(f => f.Name.EndsWith(".bas")).Select(f => Path.Combine(_dir, f.Name)).ToArray());
    }

    private static string Main(string body) => "Module Program\n Sub Main()\n" + body + "\n End Sub\nEnd Module\n";

    [TestCase("  End", "not supported")]
    [TestCase("  End Bogus", "End Bogus")]
    public void AnEndThatClosesNothing_IsRefused(string line, string says)
    {
        var result = Compile(("Main.bas", Main(line)));
        Assert.That(string.Join("|", result.AllErrors.Select(e => e.Message)), Does.Contain(says));
    }

    [Test]
    public void ABareNameTwoFilesModulesDeclare_IsAmbiguous_AndQualifyingItWorks()
    {
        var m1 = ("M1.bas", "Module M1\n Public Sub Go()\n End Sub\nEnd Module\n");
        var m2 = ("M2.bas", "Module M2\n Public Sub Go()\n End Sub\nEnd Module\n");
        var refused = Compile(("Main.bas", Main("  Go()")), m1, m2);
        Assert.That(refused.AllErrors.Count(e => e.Message.Contains("ambiguous between modules 'M1', 'M2'")), Is.EqualTo(1),
            string.Join("|", refused.AllErrors.Select(e => e.Message)));
        Assert.That(Compile(("Main.bas", Main("  M2.Go()")), m1, m2).HasErrors, Is.False);
    }

    [Test]
    public void APrivateNamesake_IsNotAmbiguous() => Assert.That(Compile(
        ("Main.bas", Main("  Go()")),
        ("M1.bas", "Module M1\n Public Sub Go()\n End Sub\nEnd Module\n"),
        ("M2.bas", "Module M2\n Private Sub Go()\n End Sub\nEnd Module\n")).HasErrors, Is.False);

    [Test]
    public void AnErrorBelowAnInclude_NamesTheLineTheUserSees()
    {
        var result = Compile(
            ("Extra.inc", "Module Extra\n Public Function One1() As Integer\n  Return 1\n End Function\nEnd Module\n"),
            ("Main.bas", "#Include \"Extra.inc\"\nModule Program\n Sub Main()\n  Dim a As Integer = \"x\"\n End Sub\nEnd Module\n"));
        Assert.That(result.AllErrors.Select(e => e.Line), Is.EqualTo(new[] { 4 }));
    }

    [Test]
    public void TheLineMap_CoversEveryLineOfTheResult_AndADefineKeepsItsLine()
    {
        File.WriteAllText(Path.Combine(_dir, "a.inc"), "' one\n' two\n");
        var preprocessor = new Preprocessor();
        var source = "#Define X\n#If X Then\n#Include \"a.inc\"\n#EndIf\nlast\n";
        var lines = preprocessor.Process(source, Path.Combine(_dir, "m.bas")).Replace("\r\n", "\n").Split('\n');
        var at = Array.IndexOf(lines, "last");
        Assert.That(preprocessor.LineMap![at], Is.EqualTo(5), string.Join("\n", lines));
        Assert.That(preprocessor.LineMap[Array.IndexOf(lines, "' two")], Is.EqualTo(3));

        preprocessor.Process("#Define Y\nlast", Path.Combine(_dir, "m.bas"));
        Assert.That(preprocessor.LineMap, Is.Null, "without an include the lines already agree");
    }

    [Test]
    public void AnEventWithANetDelegateType_IsRefusedByName_OnCpp()
    {
        var result = Compile(("Main.bas", "Class C\n Public Event Done As EventHandler\nEnd Class\n" + Main("  Dim c As New C()")));
        Assert.That(result.HasErrors, Is.False, string.Join("|", result.AllErrors.Select(e => e.Message)));
        var refusal = Assert.Throws<CppCapabilityException>(() => new CppCodeGenerator(new CppCodeGenOptions()).Generate(result.CombinedIR!));
        Assert.That(refusal!.Message, Does.Contain("Done"));
    }

    // ------------------------------------------------------------------ files

    private const string WinForms =
        "<BasicLangProject Version=\"1.0\">\r\n  <!-- mine -->\r\n  <PropertyGroup>\r\n    <ProjectName>App</ProjectName>\r\n" +
        "    <UseWindowsForms>true</UseWindowsForms>\r\n    <Mine>1</Mine>\r\n  </PropertyGroup>\r\n</BasicLangProject>\r\n";

    [Test]
    public void AddingAndRemovingAPackage_ChangesNothingElseInTheProjectFile()
    {
        var path = Path.Combine(_dir, "App.blproj");
        File.WriteAllText(path, WinForms);

        var project = ProjectFile.Load(path);
        project.AddPackage("Some.Package", "1.2.3");
        project.SavePackageReferences();
        var added = File.ReadAllText(path);
        Assert.That(added, Does.Contain("<PackageReference Include=\"Some.Package\" Version=\"1.2.3\" />\r\n"));
        Assert.That(added.Replace("\r\n", ""), Does.Not.Contain("\n"));
        foreach (var line in WinForms.Split("\r\n")) Assert.That(added, Does.Contain(line));

        project = ProjectFile.Load(path);
        project.AddPackage("Some.Package", "2.0.0");
        project.SavePackageReferences();
        Assert.That(ProjectFile.Load(path).PackageReferences.Single().Version, Is.EqualTo("2.0.0"));

        project = ProjectFile.Load(path);
        project.RemovePackage("Some.Package");
        project.SavePackageReferences();
        Assert.That(File.ReadAllText(path), Is.EqualTo(WinForms));
    }

    [Test]
    public void SavingAProject_KeepsItsWindowsFormsSetting()
    {
        var path = Path.Combine(_dir, "App.blproj");
        File.WriteAllText(path, WinForms);
        ProjectFile.Load(path).Save();
        Assert.That(ProjectFile.Load(path).UseWindowsForms, Is.True);
    }

    [TestCase("8px", true)]
    [TestCase("minmax(100px, 1fr),repeat(2, 1fr)", true)]
    [TestCase("[a] 1fr", true)]
    [TestCase("8px; } body { display: none", false)]
    [TestCase("calc(1px", false)]
    [TestCase("1fr)", false)]
    [TestCase("1fr /* ", false)]
    [TestCase("\"a", false)]
    [TestCase("1px\\", false)]
    public void ACssValue_CannotEndItsDeclaration(string value, bool usable) =>
        Assert.That(FormTracks.IsCssValue(value), Is.EqualTo(usable));

    [Test]
    public void AnUnusableGap_IsKeptInTheDocument_AndLeftOutOfThePage()
    {
        const string xml = "<WebForm Name=\"F\" Version=\"1\"><Layout Kind=\"Grid\" Cols=\"1fr\" Gap=\"8px; } body { color: red\"/><Controls/></WebForm>";
        var file = FormDocumentReader.Read("F.blwebform", xml);
        Assert.That(file.DegradedRoot.Single().Property, Is.EqualTo("Gap"));
        Assert.That(FormDocumentWriter.Write(file), Is.EqualTo(xml));
        var css = FormAssetEmitter.Css(file.Model);
        Assert.That(css, Does.Contain("grid-template-columns: 1fr").And.Not.Contain("color: red"));
    }

    /// <summary>A call is checked against the real signature even when the procedure is declared below it; an argument
    /// that fits the parameter must still be taken.</summary>
    [Test]
    public void ACallAboveTheDeclaration_TakesEveryArgumentThatFits()
    {
        var result = Compile(("Main.bas", @"Class Animal
    Public Nm As String = ""a""
End Class
Class Cat
    Inherits Animal
End Class
Module Program
    Sub Main()
        Dim s(0) As String
        s(0) = ""k""
        ShowO(s)
        Dim n() As Integer = {1, 2}
        SumUp(n)
        Dim l As New List(Of Cat)()
        l.Add(New Cat())
        Names(l)
        Test(Function(x As Integer) x > 1)
        Cmp(Function(a As Integer, b As Integer) a - b)
        PrintAll(Of Integer)(n)
    End Sub
    Sub ShowO(c As Object())
        Console.WriteLine(c(0))
    End Sub
    Sub SumUp(c As IEnumerable(Of Integer))
        Dim t As Integer = 0
        For Each i In c
            t = t + i
        Next
        Console.WriteLine(t)
    End Sub
    Sub Names(c As IEnumerable(Of Animal))
        For Each i In c
            Console.WriteLine(i.Nm)
        Next
    End Sub
    Sub Test(p As Predicate(Of Integer))
        Console.WriteLine(p(2))
    End Sub
    Sub Cmp(p As Comparison(Of Integer))
        Console.WriteLine(p(5, 2))
    End Sub
    Sub PrintAll(Of T)(c As IEnumerable(Of T))
        For Each i In c
            Console.WriteLine(i)
        Next
    End Sub
End Module
"));
        Assert.That(result.HasErrors, Is.False, string.Join("|", result.AllErrors.Select(x => x.Message)));
    }
}
