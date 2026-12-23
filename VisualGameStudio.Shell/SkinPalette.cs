using Avalonia;
using Avalonia.Media;

namespace VisualGameStudio.Shell;

/// <summary>
/// Bevel colours for an imported VS Code theme. The built-in palettes name theirs in AppStyles.axaml; an
/// imported theme has no such colours, so they are mixed from its own menu and selection colours.
/// </summary>
public static class SkinPalette
{
    public static readonly IReadOnlyList<string> Keys =
        new[] { "SkinFace", "SkinRaised", "SkinSunken", "SkinCaption", "SkinCaptionFg", "SkinCaptionInactive", "SkinCaptionInactiveFg" };

    public static IReadOnlyDictionary<string, object> Derive(Color face, Color caption)
    {
        caption = Mix(face, caption, caption.A / 255.0);
        var light = Mix(face, Colors.White, 0.28);
        var shade = Mix(face, Colors.Black, 0.45);
        // The face without its colour, halfway to mid grey. The far end moves away from the text, so both ends can be read.
        var level = (byte)((face.R + face.G + face.B) / 6 + 64);
        var grey = Color.FromRgb(level, level, level);
        var greyText = BlackOrWhiteOn(grey);
        return new Dictionary<string, object>
        {
            ["SkinFace"] = new SolidColorBrush(face),
            ["SkinRaised"] = Bevel(light, shade),
            ["SkinSunken"] = Bevel(shade, light),
            ["SkinCaption"] = LeftToRight(caption, Mix(caption, face, 0.5)),
            ["SkinCaptionFg"] = new SolidColorBrush(BlackOrWhiteOn(caption)),
            ["SkinCaptionInactive"] = LeftToRight(grey, Mix(grey, greyText == Colors.White ? Colors.Black : Colors.White, 0.2)),
            ["SkinCaptionInactiveFg"] = new SolidColorBrush(greyText)
        };
    }

    private static LinearGradientBrush LeftToRight(Color from, Color to) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
        GradientStops = { new GradientStop(from, 0), new GradientStop(to, 1) }
    };

    /// <summary><paramref name="preferred"/> when it can be read on every background, else <see cref="BlackOrWhiteOn"/>.</summary>
    public static Color ReadableOn(Color preferred, params Color[] backgrounds) =>
        backgrounds.All(b => Contrast(b, preferred) >= 4.5) ? preferred : BlackOrWhiteOn(backgrounds);

    /// <summary>Whichever of the two is easier to read on the worst of <paramref name="backgrounds"/>.</summary>
    public static Color BlackOrWhiteOn(params Color[] backgrounds) =>
        backgrounds.Min(b => Contrast(b, Colors.White)) >= backgrounds.Min(b => Contrast(b, Colors.Black)) ? Colors.White : Colors.Black;

    /// <summary>WCAG contrast ratio, 1 to 21.</summary>
    public static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static BoxShadows Bevel(Color topLeft, Color bottomRight) => new(
        new BoxShadow { IsInset = true, OffsetX = 1, OffsetY = 1, Color = topLeft },
        new[] { new BoxShadow { IsInset = true, OffsetX = -1, OffsetY = -1, Color = bottomRight } });

    private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t));

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var x = v / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
