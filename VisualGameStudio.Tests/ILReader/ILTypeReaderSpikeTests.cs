using System.IO;
using BasicLang.Compiler.ILReader;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILTypeReaderSpikeTests
{
    [Test]
    public void ReadTypes_PrintsTypeAndMethodInfo()
    {
        var pe = ILCppHarness.BuildPe(
            "Module M\n  Sub Main()\n    Console.WriteLine(\"Hello, IL2CPP!\")\n  End Sub\nEnd Module",
            "HelloTypes");
        try
        {
            using var stream = File.OpenRead(pe);
            using var peReader = new PEReader(stream);
            var mr = peReader.GetMetadataReader();
            var reader = new ILTypeReader(mr);
            var types = reader.ReadTypes();
            foreach (var t in types)
            {
                TestContext.WriteLine($"Type: {t.FullName} (base: {t.BaseType})");
                foreach (var m in t.Methods)
                    TestContext.WriteLine($"  Method: {m.Name} -> {m.ReturnType}({string.Join(",", m.ParameterTypes)})");
                foreach (var f in t.Fields)
                    TestContext.WriteLine($"  Field: {f.Name}: {f.Type}");
            }
            Assert.That(types.Count, Is.GreaterThan(0));
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(pe)!, recursive: true); } catch { /* best effort */ }
        }
    }
}
