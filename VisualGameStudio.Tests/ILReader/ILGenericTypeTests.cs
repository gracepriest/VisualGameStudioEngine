using System.IO;
using BasicLang.Compiler.ILReader;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILGenericTypeTests
{
    [Test]
    public void ReadTypes_GenericList_ResolvesTypeSpec()
    {
        var pe = ILCppHarness.BuildPe(
            "Module M\n  Sub Main()\n    Dim l As New List(Of Integer)\n    l.Add(7)\n    Console.WriteLine(l.Count)\n  End Sub\nEnd Module",
            "GenTypes");
        try
        {
            using var stream = File.OpenRead(pe);
            using var peReader = new PEReader(stream);
            var mr = peReader.GetMetadataReader();
            var reader = new ILTypeReader(mr);
            var types = reader.ReadTypes();
            foreach (var t in types)
            {
                TestContext.WriteLine($"Type: {t.FullName}");
                foreach (var m in t.Methods)
                {
                    TestContext.WriteLine($"  Method: {m.Name} -> {m.ReturnType}({string.Join(",", m.ParameterTypes)})");
                }
            }
            Assert.That(types.Count, Is.GreaterThan(0));
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(pe)!, recursive: true); } catch { /* best effort */ }
        }
    }

    [Test]
    public void ILTypeMapper_GenericList_MapsToCpp()
    {
        Assert.That(ILTypeMapper.Map("System.Collections.Generic.List`1<System.Int32>"), Is.EqualTo("BasicLang::List<int32_t>"));
    }
}
