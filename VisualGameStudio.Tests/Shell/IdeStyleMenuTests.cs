using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;
using VisualGameStudio.Shell;

namespace VisualGameStudio.Tests.Shell;

[TestFixture]
public class IdeStyleMenuTests
{
    /// <summary>The menu is written out by hand, so this is what keeps it equal to the list of styles.</summary>
    [Test]
    public void TheViewMenu_OffersEveryStyle_AndChecksTheOneInUse()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "VisualGameStudio.Shell", "Views", "MainWindow.axaml");
            if (!File.Exists(file)) continue;

            var items = XDocument.Load(file).Descendants()
                .Where(e => e.Attribute("Command")?.Value == "{Binding SetIdeStyleCommand}").ToList();
            Assert.That(items.Select(i => i.Attribute("CommandParameter")?.Value), Is.EqualTo(IdeStyle.All.Select(s => s.Id)));
            Assert.That(items.Select(i => i.Attribute("Header")?.Value.Replace("_", "")), Is.EqualTo(IdeStyle.All.Select(s => s.DisplayName)));
            foreach (var item in items)
            {
                var check = item.Descendants().Single(e => e.Name.LocalName == "CheckBox").Attribute("IsChecked")!.Value;
                Assert.That(check, Does.StartWith("{Binding IdeStyleId").And.EndsWith($"ConverterParameter={item.Attribute("CommandParameter")!.Value}}}"));
            }
            return;
        }
        Assert.Ignore("MainWindow.axaml not found from the test base directory.");
    }
}
