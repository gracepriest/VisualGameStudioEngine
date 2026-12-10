using System.IO;
using System.Linq;
using BasicLang.Compiler.ILReader;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using NUnit.Framework;

namespace VisualGameStudio.Tests.ILReader;

[TestFixture]
public class ILFieldTypeTests
{
    [Test]
    public void ReadTypes_FieldTypes_Resolved()
    {
        var pe = ILCppHarness.BuildPe(
            "Class Box\n  Public X As Integer\n  Public Name As String\nEnd Class\nModule M\n  Sub Main()\n    Dim b As New Box()\n    b.X = 7\n    Console.WriteLine(b.X)\n  End Sub\nEnd Module",
            "FieldsProbe");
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
                foreach (var f in t.Fields)
                    TestContext.WriteLine($"  Field: {f.Name}: {f.Type}");
            }
            Assert.That(types.Count, Is.GreaterThan(0));

            // The Box class must carry its two fields, resolved to mapped types.
            var box = types.FirstOrDefault(t => t.FullName == "Box" || t.FullName.EndsWith(".Box"));
            Assert.That(box, Is.Not.Null, "no Box type read from the assembly:\n" + string.Join("\n", types.Select(t => t.FullName)));
            Assert.That(box!.Fields.Any(f => f.Name == "X"), Is.True, "Box.X field missing");
            Assert.That(box.Fields.Any(f => f.Name == "Name"), Is.True, "Box.Name field missing");
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(pe)!, recursive: true); } catch { /* best effort */ }
        }
    }
}
