using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices;
using TrayFolder.Core;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace TrayFolder.Services;

/// <summary>
/// Turns a folder's <see cref="TrayIconStyle"/> into pixels, and those into what the tray or XAML
/// needs. Reading can touch a slow disk, so it belongs on a worker thread.
/// </summary>
internal static class IconImages
{
    private static readonly string AppGlyph = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");

    /// <summary>A square icon: 0xAARRGGBB with straight alpha, top row first.</summary>
    public sealed record IconPixels(uint[] Data, int Size);

    /// <summary>How big the taskbar draws tray icons, in physical pixels.</summary>
    public static int TraySize => PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, PInvoke.GetDpiForSystem());

    /// <summary>
    /// The user's own icon if it can be read, otherwise the folder's shape in its color. A file that is
    /// gone for now, on an unplugged drive for example, comes back by itself the next time.
    /// </summary>
    public static IconPixels? Render(TrayIconStyle style, bool lightTaskbar, int size)
    {
        if (style.File is { } file && Read(Environment.ExpandEnvironmentVariables(file), style.Index, size) is { } custom)
        {
            return custom;
        }

        IconPixels? glyph = IconGlyphs.Find(style.Glyph) is { } shape ? FontGlyphs.Render(shape.Symbol, size) : null;
        glyph ??= Read(AppGlyph, 0, size);
        if (glyph is not null)
        {
            IconColors.Tint(glyph.Data, IconColors.Resolve(style.Color, lightTaskbar));
        }

        return glyph;
    }

    /// <summary>An HICON, or 0 if Windows refuses the pixels. The caller owns it: see <see cref="Destroy"/>.</summary>
    public static unsafe nint CreateHandle(IconPixels pixels)
    {
        const uint IconVersion = 0x00030000;
        byte[] ico = IcoEncoder.Encode(pixels.Data, pixels.Size);
        fixed (byte* bits = ico)
        {
            return (nint)PInvoke.CreateIconFromResourceEx(bits + IcoEncoder.ImageOffset, (uint)(ico.Length - IcoEncoder.ImageOffset),
                true, IconVersion, pixels.Size, pixels.Size, IMAGE_FLAGS.LR_DEFAULTCOLOR).Value;
        }
    }

    public static unsafe void Destroy(nint icon)
    {
        if (icon != 0)
        {
            PInvoke.DestroyIcon(new HICON((void*)icon));
        }
    }

    /// <summary>Wraps pixels in an image source, which wants the alpha multiplied in. UI thread only.</summary>
    public static WriteableBitmap ToImage(IconPixels pixels)
    {
        byte[] data = new byte[pixels.Data.Length * sizeof(uint)];
        for (int i = 0; i < pixels.Data.Length; i++)
        {
            uint pixel = pixels.Data[i];
            uint alpha = pixel >> 24;
            data[i * 4] = (byte)((pixel & 0xFF) * alpha / 255);
            data[(i * 4) + 1] = (byte)(((pixel >> 8) & 0xFF) * alpha / 255);
            data[(i * 4) + 2] = (byte)(((pixel >> 16) & 0xFF) * alpha / 255);
            data[(i * 4) + 3] = (byte)alpha;
        }

        return ShellThumbnail.ToImage(new ShellThumbnail.Pixels(data, pixels.Size, pixels.Size));
    }

    /// <summary>One icon of an .ico, .exe or .dll, scaled to fit; null if the file or the icon isn't there.</summary>
    private static unsafe IconPixels? Read(string file, int index, int size)
    {
        HICON icon = default;
        ICONINFO info = default;
        try
        {
            // The large icon's size goes in the low word. S_FALSE means the file has no such icon.
            fixed (char* path = file)
            {
                if (PInvoke.SHDefExtractIcon(path, index, 0, &icon, null, (uint)size).Value != 0 || icon.IsNull ||
                    !PInvoke.GetIconInfo(icon, &info))
                {
                    return null;
                }
            }

            if (ShellThumbnail.ReadBitmap((nint)info.hbmColor.Value) is not { } color || color.Width != size || color.Height != size)
            {
                return null;
            }

            uint[] pixels = MemoryMarshal.Cast<byte, uint>(color.Data).ToArray();
            if (!color.HasAlpha && ShellThumbnail.ReadBitmap((nint)info.hbmMask.Value) is { } mask)
            {
                // Icons from before Windows XP have no alpha, only a mask that is black where the icon shows.
                ReadOnlySpan<uint> hidden = MemoryMarshal.Cast<byte, uint>(mask.Data);
                for (int i = 0; i < pixels.Length; i++)
                {
                    pixels[i] = (hidden[i] & 0xFFFFFF) == 0 ? pixels[i] | 0xFF000000 : 0;
                }
            }

            return new IconPixels(pixels, size);
        }
        finally
        {
            ShellThumbnail.DeleteBitmap((nint)info.hbmColor.Value);
            ShellThumbnail.DeleteBitmap((nint)info.hbmMask.Value);
            Destroy((nint)icon.Value);
        }
    }
}
