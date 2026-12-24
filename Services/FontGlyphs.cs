using TrayFolder.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace TrayFolder.Services;

/// <summary>
/// Draws the shapes of <see cref="IconGlyphs"/> from Windows' icon font. The tray wants pixels, not
/// text, and drawing them at the size it asks for keeps them sharp on every display scale.
/// </summary>
internal static class FontGlyphs
{
    private const uint MarkMissingGlyphs = 1; // GGI_MARK_NONEXISTING_GLYPHS
    private const ushort MissingGlyph = 0xFFFF;
    private const uint GdiError = 0xFFFFFFFF;

    // Windows 11's, then Windows 10's.
    private static readonly string[] Fonts = ["Segoe Fluent Icons", "Segoe MDL2 Assets"];

    /// <summary>The shape in black, filling the icon as its font intends; null if Windows has no font with it.</summary>
    public static IconImages.IconPixels? Render(char symbol, int size)
    {
        HDC dc = PInvoke.CreateCompatibleDC(default);
        try
        {
            return Fonts.Select(font => Render(dc, font, symbol, size)).FirstOrDefault(pixels => pixels is not null);
        }
        finally
        {
            PInvoke.DeleteDC(dc);
        }
    }

    private static unsafe IconImages.IconPixels? Render(HDC dc, string fontName, char symbol, int size)
    {
        LOGFONTW description = new() { lfHeight = -size, lfCharSet = FONT_CHARSET.DEFAULT_CHARSET, lfFaceName = fontName };
        HFONT font = PInvoke.CreateFontIndirect(&description);
        HGDIOBJ previous = PInvoke.SelectObject(dc, font);
        try
        {
            // Windows quietly replaces a font it doesn't have with one that lacks these characters.
            ushort index = MissingGlyph;
            if (PInvoke.GetGlyphIndices(dc, new PCWSTR(&symbol), 1, &index, MarkMissingGlyphs) != 1 || index == MissingGlyph)
            {
                return null;
            }

            MAT2 unchanged = default;
            unchanged.eM11.value = 1;
            unchanged.eM22.value = 1;
            GLYPHMETRICS metrics;
            uint length = PInvoke.GetGlyphOutline(dc, symbol, GET_GLYPH_OUTLINE_FORMAT.GGO_GRAY8_BITMAP, &metrics, 0, null, &unchanged);
            if (length is 0 or GdiError)
            {
                return null;
            }

            byte[] coverage = new byte[length];
            fixed (byte* bits = coverage)
            {
                if (PInvoke.GetGlyphOutline(dc, symbol, GET_GLYPH_OUTLINE_FORMAT.GGO_GRAY8_BITMAP, &metrics, length, bits, &unchanged) == GdiError)
                {
                    return null;
                }
            }

            return new IconImages.IconPixels(IconGlyphs.ToPixels(coverage, (int)metrics.gmBlackBoxX, (int)metrics.gmBlackBoxY, size), size);
        }
        finally
        {
            PInvoke.SelectObject(dc, previous);
            PInvoke.DeleteObject(font);
        }
    }
}
