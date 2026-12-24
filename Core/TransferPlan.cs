namespace TrayFolder.Core;

/// <summary>What goes into a folder when files are pasted or dropped there, and how.</summary>
/// <param name="Folder">Where the files go.</param>
/// <param name="Sources">Files and folders that come from elsewhere.</param>
/// <param name="Duplicates">Ones that are in the folder already, to copy under a new name ("notes - Copy.txt").</param>
/// <param name="IsMove">The sources are moved rather than copied.</param>
public sealed record TransferPlan(string Folder, IReadOnlyList<string> Sources, IReadOnlyList<string> Duplicates, bool IsMove)
{
    /// <summary>Like Explorer: cut files move, and files copied from this same folder are duplicated.</summary>
    public static TransferPlan ForPaste(ClipboardFiles files, string folder) =>
        new(folder, Elsewhere(files.Paths, folder), files.IsCut ? [] : files.Paths.Where(p => IsIn(p, folder)).ToArray(), files.IsCut);

    /// <summary>A drop always copies. Files dropped on the folder they are in stay as they are; that's a slip of the hand.</summary>
    public static TransferPlan ForDrop(IReadOnlyList<string> paths, string folder) =>
        new(folder, Elsewhere(paths, folder), [], IsMove: false);

    private static string[] Elsewhere(IReadOnlyList<string> paths, string folder) => [.. paths.Where(p => !IsIn(p, folder))];

    private static bool IsIn(string path, string folder) =>
        Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)) is { } parent && FolderPaths.Same(parent, folder);
}
