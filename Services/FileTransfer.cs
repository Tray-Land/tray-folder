using System.Runtime.InteropServices;
using TrayFolder.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Win32;

namespace TrayFolder.Services;

/// <summary>Reads the files another app offers and has the shell copy or move them in.</summary>
/// <param name="ownerWindow">The flyout's window, so the shell's dialogs sit on top of it. Read on the UI thread.</param>
internal sealed class FileTransfer(Func<nint> ownerWindow, ITextProvider text) : IFileTransfer
{
    public bool HasClipboardFiles
    {
        get
        {
            try
            {
                return Clipboard.GetContent().Contains(StandardDataFormats.StorageItems);
            }
            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
            {
                // Another app has the clipboard open right now.
                return false;
            }
        }
    }

    public async Task<ClipboardFiles> ReadClipboardAsync(CancellationToken cancellationToken)
    {
        uint version = PInvoke.GetClipboardSequenceNumber();
        DataPackageView data = Clipboard.GetContent();

        // Explorer offers copied files as "copy or link", so only a plain Move means they were cut.
        bool isCut = data.RequestedOperation == DataPackageOperation.Move;
        IReadOnlyList<string> paths = await ReadPathsAsync(data);
        cancellationToken.ThrowIfCancellationRequested();
        return new ClipboardFiles(paths, isCut, version);
    }

    /// <summary>The paths of the files in a drop or on the clipboard.</summary>
    /// <exception cref="IOException">Some have none, like a mail attachment or a file inside a zip folder.</exception>
    public async Task<IReadOnlyList<string>> ReadPathsAsync(DataPackageView data)
    {
        IReadOnlyList<IStorageItem> items = await data.GetStorageItemsAsync();
        return items.Any(i => string.IsNullOrEmpty(i.Path))
            ? throw new IOException(text.Get("NoFilePath"))
            : items.Select(i => i.Path).ToList();
    }

    public Task<bool> RunAsync(TransferPlan plan)
    {
        nint owner = ownerWindow();
        return Task.Run(() =>
        {
            uint function = plan.IsMove ? PInvoke.FO_MOVE : PInvoke.FO_COPY;
            return Run(owner, function, ShellFileOperation.AllowUndo, plan.Sources, plan.Folder)
                && Run(owner, PInvoke.FO_COPY, ShellFileOperation.AllowUndo | ShellFileOperation.RenameOnCollision, plan.Duplicates, plan.Folder);
        });
    }

    public void EndCut(ClipboardFiles files)
    {
        if (PInvoke.GetClipboardSequenceNumber() == files.Version)
        {
            Clipboard.Clear();
        }
    }

    private bool Run(nint owner, uint function, ushort flags, IReadOnlyList<string> sources, string folder)
    {
        if (sources.Count == 0)
        {
            return true;
        }

        ShellFileResult result = ShellFileOperation.Run(owner, function, flags, sources, folder);
        return result.IsFailure
            ? throw new IOException(text.Format("TransferFailed", $"0x{result.Error:X}"))
            : result is { Error: 0, WasAborted: false };
    }
}
