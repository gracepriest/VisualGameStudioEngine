using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Shell.Views.Controls;

namespace VisualGameStudio.Tests.Dialogs;

[TestFixture]
public class TemplateIconTests
{
    private static ResourceInclude Icons() =>
        new(new Uri("avares://VisualGameStudio/")) { Source = new Uri("avares://VisualGameStudio/Resources/Icons/TemplateIcons.axaml") };

    private static IImage? Get(ResourceInclude icons, string key) =>
        icons.TryGetResource(key, null, out var found) ? found as IImage : null;

    /// <summary>The image as pixels, 32 by 32, BGRA.</summary>
    private static byte[] Pixels(IImage image)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(32, 32));
        using (var context = bitmap.CreateDrawingContext())
            context.DrawImage(image, new Rect(0, 0, 32, 32));
        var pixels = new byte[32 * 32 * 4];
        var buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(pixels.Length);
        try
        {
            bitmap.CopyPixels(new PixelRect(0, 0, 32, 32), buffer, pixels.Length, 32 * 4);
            System.Runtime.InteropServices.Marshal.Copy(buffer, pixels, 0, pixels.Length);
        }
        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer); }
        return pixels;
    }

    [AvaloniaTest]
    public void EveryTemplate_HasAnIcon_ThatDrawsSomething()
    {
        var icons = Icons();
        var keys = ProjectTemplates.All.Select(t => t.Icon!).Append(TemplateIconImage.Fallback).Distinct().ToList();
        var missing = keys.Where(k => Get(icons, TemplateIconImage.ResourcePrefix + k) == null);
        var blank = keys.Select(k => (k, Image: Get(icons, TemplateIconImage.ResourcePrefix + k)))
            .Where(x => x.Image != null && Enumerable.Range(0, 32 * 32).Count(i => Pixels(x.Image)[i * 4 + 3] > 0) < 60)
            .Select(x => x.k);
        Assert.Multiple(() =>
        {
            Assert.That(missing, Is.Empty, "no drawing");
            Assert.That(blank, Is.Empty, "draws almost nothing");
            Assert.That(Get(icons, "TemplateBadgeCpp"), Is.Not.Null);
        });
    }

    [AvaloniaTest]
    public void NoTwoTemplateIcons_LookTheSame()
    {
        var icons = Icons();
        var seen = new Dictionary<string, string>();
        var same = new List<string>();
        foreach (var key in ProjectTemplates.All.Select(t => t.Icon!).Append(TemplateIconImage.Fallback).Distinct())
        {
            var hash = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(Pixels(Get(icons, TemplateIconImage.ResourcePrefix + key)!)));
            if (seen.TryGetValue(hash, out var other)) same.Add($"{key} = {other}");
            else seen[hash] = key;
        }
        Assert.That(same, Is.Empty);
    }

    /// <summary>A user template names a key nobody drew: it gets the blank page, not an empty space.</summary>
    [AvaloniaTest]
    public void AnUnknownKey_ShowsTheBlankPage()
    {
        var icons = Icons();
        var image = new TemplateIconImage { IconKey = "made-up" };
        var window = new Window { Content = image };
        window.Resources.MergedDictionaries.Add(icons);
        window.Show();
        Assert.That(image.Source, Is.SameAs(Get(icons, TemplateIconImage.ResourcePrefix + TemplateIconImage.Fallback)));
        image.IconKey = "game";
        Assert.That(image.Source, Is.SameAs(Get(icons, TemplateIconImage.ResourcePrefix + "game")));
        window.Close();
    }
}
