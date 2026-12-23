using System.Globalization;

namespace TrayFolder.Core;

/// <summary>A named tray icon color. Each taskbar theme gets its own shade, so the icon stands out on both.</summary>
/// <param name="Id">What settings store; never shown.</param>
/// <param name="OnDark">0xAARRGGBB, for a dark taskbar.</param>
/// <param name="OnLight">0xAARRGGBB, for a light taskbar.</param>
public sealed record IconColor(string Id, uint OnDark, uint OnLight);

/// <summary>
/// The colors a folder's icon can have. <see cref="TrayIconStyle.Color"/> holds null (black or white,
/// to suit the taskbar), a preset's id, or a custom color as #RRGGBB, which is the same on both themes.
/// </summary>
public static class IconColors
{
    private const uint Opaque = 0xFF000000;
    private const uint White = 0xFFFFFFFF;
    private const uint Black = 0xFF000000;

    public static IReadOnlyList<IconColor> Presets { get; } = new IconColor[]
    {
        new("red", 0xFFFF7B72, 0xFFC42B1C),
        new("orange", 0xFFFF9F45, 0xFFB34A00),
        new("yellow", 0xFFFFD43B, 0xFF856400),
        new("green", 0xFF6CCB5F, 0xFF0F7B0F),
        new("teal", 0xFF3DD6C6, 0xFF00756B),
        new("blue", 0xFF60B8FF, 0xFF0067C0),
        new("indigo", 0xFF9CA8FF, 0xFF4450C4),
        new("purple", 0xFFC99BFF, 0xFF7A3FC0),
        new("pink", 0xFFFF8AC7, 0xFFB8247A),
        new("gray", 0xFFB5B5B5, 0xFF5C5C5C),
    };

    /// <summary>The color to draw, as 0xAARRGGBB. Anything unreadable counts as automatic.</summary>
    public static uint Resolve(string? color, bool lightTaskbar)
    {
        if (TryParseCustom(color, out uint custom))
        {
            return custom;
        }

        IconColor? preset = Presets.FirstOrDefault(p => p.Id == color);
        return lightTaskbar ? preset?.OnLight ?? Black : preset?.OnDark ?? White;
    }

    public static bool TryParseCustom(string? text, out uint color)
    {
        color = 0;
        if (text is not ['#', _, _, _, _, _, _] ||
            !uint.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb))
        {
            return false;
        }

        color = Opaque | rgb;
        return true;
    }

    public static string FormatCustom(byte red, byte green, byte blue) =>
        string.Create(CultureInfo.InvariantCulture, $"#{red:X2}{green:X2}{blue:X2}");

    /// <summary>Recolors a one-color glyph: its shape is all in the alpha, which stays as it is.</summary>
    /// <param name="pixels">0xAARRGGBB with straight (not premultiplied) alpha.</param>
    /// <param name="color">0xAARRGGBB; its alpha is ignored.</param>
    public static void Tint(Span<uint> pixels, uint color)
    {
        uint rgb = color & ~Opaque;
        foreach (ref uint pixel in pixels)
        {
            pixel = (pixel & Opaque) | rgb;
        }
    }
}
