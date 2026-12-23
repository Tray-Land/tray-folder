using System.Runtime.InteropServices;
using TrayFolder.Core;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace TrayFolder.Services;

/// <summary>Tray icons for the settings pages: how they look, and the shell's dialog for picking one from a file.</summary>
internal sealed class FolderIcons(Func<double> rasterizationScale, Func<nint> window) : IFolderIcons
{
    // Windows' own set, where the dialog starts. It isn't documented, but the dialog lets the user go elsewhere.
    private const string SystemIcons = @"%SystemRoot%\System32\imageres.dll";
    private const int MaxPath = 1024;

    public bool IsTaskbarLight => SystemThemeService.IsLight;

    public async Task<object?> LoadAsync(TrayIconStyle style, uint size, CancellationToken cancellationToken)
    {
        bool light = IsTaskbarLight;
        int pixelSize = (int)Math.Ceiling(size * rasterizationScale());
        IconImages.IconPixels? pixels = await Task.Run(() => IconImages.Render(style, light, pixelSize), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return pixels is null ? null : IconImages.ToImage(pixels);
    }

    // On a thread of its own: the dialog runs a message loop, which must not reenter XAML's.
    public Task<TrayIconStyle?> PickAsync(TrayIconStyle current)
    {
        TaskCompletionSource<TrayIconStyle?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        nint owner = window();
        Thread thread = new(() =>
        {
            try
            {
                result.SetResult(ShowDialog(owner, current));
            }
            catch (Exception ex)
            {
                result.SetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "Icon picker",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }

    private static unsafe TrayIconStyle? ShowDialog(nint owner, TrayIconStyle current)
    {
        char* path = stackalloc char[MaxPath];
        Span<char> buffer = new(path, MaxPath);
        buffer.Clear();
        string start = Environment.ExpandEnvironmentVariables(current.File is { Length: < MaxPath } file ? file : SystemIcons);
        start.CopyTo(buffer);
        int index = current.File is null ? 0 : current.Index;

        // 0 means canceled, or that the dialog couldn't open; either way there is nothing to change.
        if (PInvoke.PickIconDlg(new HWND((void*)owner), new PWSTR(path), MaxPath, &index) == 0)
        {
            return null;
        }

        string picked = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(path).ToString();
        return picked.Length == 0 ? null : current with { File = picked, Index = index };
    }
}
