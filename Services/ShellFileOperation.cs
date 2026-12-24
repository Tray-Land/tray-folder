using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

namespace TrayFolder.Services;

/// <summary>What SHFileOperation reported: its error code (0 for none), and whether the user stopped it or skipped something.</summary>
internal readonly record struct ShellFileResult(int Error, bool WasAborted)
{
    // The shell has two codes for "the user pressed Cancel": ERROR_CANCELLED and its own, older DE_OPCANCELLED.
    private const int ErrorCancelled = 0x4C7;
    private const int OperationCancelled = 0x75;

    /// <summary>It failed, rather than being canceled by the user.</summary>
    public bool IsFailure => Error is not (0 or ErrorCancelled or OperationCancelled);
}

/// <summary>Deletes, copies and moves files through the shell, which prompts, shows progress and reports errors like Explorer.</summary>
internal static class ShellFileOperation
{
    /// <summary>Lets the user take it back: a delete goes to the Recycle Bin, and Explorer's Ctrl+Z undoes a copy or move.</summary>
    public const ushort AllowUndo = 0x0040;

    /// <summary>Ask before deleting for good something that can't be recycled (too big, or on a drive with no bin).</summary>
    public const ushort WantNukeWarning = 0x4000;

    /// <summary>Give a copy a new name when its name is taken, rather than asking.</summary>
    public const ushort RenameOnCollision = 0x0008;

    /// <summary>Blocks until the shell is done, so call it on a worker thread.</summary>
    /// <param name="owner">The window the shell's dialogs sit on top of.</param>
    /// <param name="to">The folder to copy or move into. It must exist: the shell would take a missing one for a new file's name.</param>
    public static unsafe ShellFileResult Run(nint owner, uint function, ushort flags, IEnumerable<string> from, string? to = null)
    {
        fixed (char* sources = PathList(from), target = to is null ? null : PathList(new[] { to }))
        {
            SHFILEOPSTRUCTW operation = new()
            {
                hwnd = new HWND(owner),
                wFunc = function,
                pFrom = sources,
                pTo = target,
                fFlags = flags,
            };
            int error = PInvoke.SHFileOperation(ref operation);
            return new ShellFileResult(error, operation.fAnyOperationsAborted);
        }
    }

    /// <summary>Each path ends in a NUL, and the list in one more.</summary>
    private static char[] PathList(IEnumerable<string> paths) => [.. string.Concat(paths.Select(p => p + '\0')), '\0'];
}
