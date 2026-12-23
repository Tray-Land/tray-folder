using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;

namespace TrayFolder.Services;

/// <summary>
/// Thumbnails straight from the shell (IShellItemImageFactory), the same images Explorer shows.
/// StorageFile.GetThumbnailAsync hands back a BMP whose alpha BitmapImage ignores, so icons and
/// transparent pictures get black backgrounds; this keeps the alpha.
/// </summary>
internal static partial class ShellThumbnail
{
    private const int SIIGBF_RESIZETOFIT = 0x0;
    private const uint DIB_RGB_COLORS = 0;
    private const int E_PENDING = unchecked((int)0x8000000A);
    private const int MaxAttempts = 5;

    private static readonly TimeSpan PendingDelay = TimeSpan.FromMilliseconds(100);

    private static readonly Guid ImageFactoryId = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");

    /// <summary>BGRA pixels, top-down. Thumbnails are premultiplied, as XAML wants them.</summary>
    public sealed record Pixels(byte[] Data, int Width, int Height)
    {
        /// <summary>False when every pixel's alpha is 0, which is how GDI hands back bitmaps that don't have any.</summary>
        public bool HasAlpha { get; } = MemoryMarshal.Cast<byte, uint>(Data).ContainsAnyInRange(0x01000000u, uint.MaxValue);
    }

    /// <summary>The thumbnail (or icon) for <paramref name="path"/>, read on a worker thread; null when the shell has none.</summary>
    /// <remarks>
    /// Until the shell has warmed up it answers "pending" for some files, and has the image a moment
    /// later. Without asking again, those rows would keep their placeholder until the next opening.
    /// </remarks>
    public static async Task<Pixels?> LoadAsync(string path, int size, CancellationToken cancellationToken)
    {
        for (int attempt = 1; ; attempt++)
        {
            (Pixels? pixels, bool isPending) = await Task.Run(() => Load(path, size), cancellationToken);
            if (!isPending || attempt == MaxAttempts)
            {
                return pixels;
            }

            await Task.Delay(PendingDelay * attempt, cancellationToken);
        }
    }

    /// <summary>One try at the image, and whether the shell says it is still on its way.</summary>
    /// <remarks>
    /// Calls the COM interface through its vtable rather than a [ComImport] interface: trimmed
    /// Release builds drop the runtime's built-in COM marshalling, which fails there at runtime.
    /// </remarks>
    private static unsafe (Pixels? Pixels, bool IsPending) Load(string path, int size)
    {
        nint factory = 0;
        nint bitmap = 0;
        try
        {
            Guid id = ImageFactoryId;
            if (SHCreateItemFromParsingName(path, 0, in id, out factory) != 0 || factory == 0)
            {
                return (null, false);
            }

            // IShellItemImageFactory: IUnknown's three slots, then GetImage(SIZE, SIIGBF, HBITMAP*).
            void** vtable = *(void***)factory;
            delegate* unmanaged[Stdcall]<nint, NativeSize, int, nint*, int> getImage = (delegate* unmanaged[Stdcall]<nint, NativeSize, int, nint*, int>)vtable[3];
            int result = getImage(factory, new NativeSize { Width = size, Height = size }, SIIGBF_RESIZETOFIT, &bitmap);
            if (result != 0 || bitmap == 0)
            {
                return (null, result == E_PENDING);
            }

            Pixels? pixels = ReadBitmap(bitmap);
            if (pixels is { HasAlpha: false })
            {
                foreach (ref uint pixel in MemoryMarshal.Cast<byte, uint>(pixels.Data.AsSpan()))
                {
                    pixel |= 0xFF000000;
                }
            }

            return (pixels, false);
        }
        catch
        {
            return (null, false);
        }
        finally
        {
            DeleteBitmap(bitmap);

            if (factory != 0)
            {
                Marshal.Release(factory);
            }
        }
    }

    /// <summary>Wraps pixels in an image source. UI thread only.</summary>
    public static WriteableBitmap ToImage(Pixels pixels)
    {
        WriteableBitmap image = new(pixels.Width, pixels.Height);
        using (Stream stream = image.PixelBuffer.AsStream())
        {
            stream.Write(pixels.Data, 0, pixels.Data.Length);
        }

        image.Invalidate();
        return image;
    }

    /// <summary>A bitmap's pixels as GDI holds them, whatever its own format.</summary>
    public static unsafe Pixels? ReadBitmap(nint bitmap)
    {
        NativeBitmap info;
        if (GetObject(bitmap, sizeof(NativeBitmap), &info) == 0 || info.Width <= 0 || info.Height == 0)
        {
            return null;
        }

        int width = info.Width;
        int height = Math.Abs(info.Height);
        byte[] data = new byte[width * height * 4];

        BitmapInfoHeader header = new()
        {
            Size = (uint)sizeof(BitmapInfoHeader),
            Width = width,
            Height = -height, // negative: top-down rows
            Planes = 1,
            BitCount = 32,
        };

        nint dc = GetDC(0);
        try
        {
            fixed (byte* bits = data)
            {
                if (GetDIBits(dc, bitmap, 0, (uint)height, bits, &header, DIB_RGB_COLORS) == 0)
                {
                    return null;
                }
            }
        }
        finally
        {
            ReleaseDC(0, dc);
        }

        return new Pixels(data, width, height);
    }

    public static void DeleteBitmap(nint bitmap)
    {
        if (bitmap != 0)
        {
            DeleteObject(bitmap);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Width;
        public int Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeBitmap
    {
        public int Type;
        public int Width;
        public int Height;
        public int WidthBytes;
        public ushort Planes;
        public ushort BitsPixel;
        public nint Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;

        // BITMAPINFO's single RGBQUAD, unused for 32bpp BI_RGB but part of the struct.
        public uint Colors;
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string path, nint bindContext, in Guid riid, out nint factory);

    [DllImport("gdi32.dll")]
    private static extern unsafe int GetObject(nint handle, int size, void* buffer);

    [DllImport("gdi32.dll")]
    private static extern unsafe int GetDIBits(nint dc, nint bitmap, uint start, uint lines, void* bits, BitmapInfoHeader* info, uint usage);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint handle);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint dc);
}
