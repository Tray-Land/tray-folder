namespace TrayFolder.Core;

/// <summary>A shape for a folder's tray icon, which takes the folder's color like the app's own glyph does.</summary>
/// <param name="Id">What settings store; never shown.</param>
/// <param name="Symbol">Its character in Windows' icon fonts, the same in Windows 10's and Windows 11's.</param>
public sealed record IconGlyph(string Id, char Symbol);

/// <summary>
/// The shapes a folder's icon can have. <see cref="TrayIconStyle.Glyph"/> holds null (the app's own
/// folder) or a preset's id.
/// </summary>
public static class IconGlyphs
{
    // How GetGlyphOutline counts the part of a pixel that a shape covers.
    private const int FullCoverage = 64;

    public static IReadOnlyList<IconGlyph> Presets { get; } = new IconGlyph[]
    {
        new("document", '\uE8A5'),
        new("picture", '\uE8B9'),
        new("camera", '\uE722'),
        new("video", '\uE714'),
        new("music", '\uE8D6'),
        new("download", '\uE896'),
        new("desktop", '\uE7F4'),
        new("home", '\uE80F'),
        new("star", '\uE734'),
        new("heart", '\uEB51'),
        new("work", '\uE821'),
        new("school", '\uE7BE'),
        new("books", '\uE8F1'),
        new("code", '\uE943'),
        new("art", '\uE790'),
        new("games", '\uE7FC'),
        new("mail", '\uE715'),
        new("calendar", '\uE787'),
        new("tag", '\uE8EC'),
        new("cloud", '\uE753'),
        new("lock", '\uE72E'),
    };

    /// <summary>The preset, or null for the app's own folder and for one that only a newer version knows.</summary>
    public static IconGlyph? Find(string? id) => Presets.FirstOrDefault(p => p.Id == id);

    /// <summary>Centers a shape in a square icon as black pixels, ready for <see cref="IconColors.Tint"/>.</summary>
    /// <param name="coverage">How much of each pixel the shape covers, 0 to 64; rows are padded to 4 bytes.</param>
    /// <param name="width">The shape's width. What doesn't fit in the icon is cut off.</param>
    /// <param name="height">The shape's height.</param>
    /// <param name="size">The icon's width and height.</param>
    /// <returns>0xAARRGGBB with straight alpha, top row first.</returns>
    public static uint[] ToPixels(ReadOnlySpan<byte> coverage, int width, int height, int size)
    {
        int stride = (width + 3) & ~3;
        int left = (size - width) / 2;
        int top = (size - height) / 2;
        uint[] pixels = new uint[size * size];
        for (int y = Math.Max(0, top); y < Math.Min(size, top + height); y++)
        {
            for (int x = Math.Max(0, left); x < Math.Min(size, left + width); x++)
            {
                uint alpha = (uint)(coverage[((y - top) * stride) + x - left] * 255 / FullCoverage);
                pixels[(y * size) + x] = alpha << 24;
            }
        }

        return pixels;
    }
}
