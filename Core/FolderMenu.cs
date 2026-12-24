namespace TrayFolder.Core;

/// <param name="Label"><paramref name="Name"/>, shortened when it is too long for a menu.</param>
public sealed record FolderMenuEntry(string Name, string Label, string Path, bool IsFolder, string Glyph);

/// <summary>A folder's contents as one level of a menu, in the same order and with the same filters as the list.</summary>
/// <param name="Total">How many entries the folder shows; more than <paramref name="Entries"/> holds when it was cut short.</param>
public sealed record FolderMenu(IReadOnlyList<FolderMenuEntry> Entries, int Total)
{
    /// <summary>A longer menu is slower to scan than the list, which has search.</summary>
    public const int MaxEntries = 50;

    /// <summary>A menu is as wide as its longest line, so one long name could make it cover the list.</summary>
    public const int MaxLabelLength = 48;

    public bool IsCutShort => Total > Entries.Count;

    public static FolderMenu From(IEnumerable<FileEntry> entries, FolderViewOptions options, DateTime now)
    {
        List<FileEntry> sorted = FolderViewPolicy.Sorted(entries, options, search: null, now);
        return new FolderMenu(sorted.Take(MaxEntries).Select(e => EntryFor(e, options)).ToList(), sorted.Count);
    }

    /// <summary>Cuts a long name in the middle: its end, with the extension or a number, is what tells similar files apart.</summary>
    public static string Shorten(string name)
    {
        if (name.Length <= MaxLabelLength)
        {
            return name;
        }

        int end = MaxLabelLength / 3;
        int start = MaxLabelLength - end - 1;

        // Don't leave half of an emoji on either side.
        start -= char.IsHighSurrogate(name[start - 1]) ? 1 : 0;
        end -= char.IsLowSurrogate(name[^end]) ? 1 : 0;
        return $"{name.AsSpan(0, start).TrimEnd()}…{name.AsSpan(name.Length - end).TrimStart()}";
    }

    private static FolderMenuEntry EntryFor(FileEntry entry, FolderViewOptions options)
    {
        string name = FolderViewPolicy.DisplayName(entry, options.ShowExtensions);
        return new FolderMenuEntry(name, Shorten(name), entry.FullPath, entry.IsFolder, FileKinds.Glyph(entry.Kind));
    }
}
