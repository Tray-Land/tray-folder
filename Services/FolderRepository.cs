using System.ComponentModel;
using System.Runtime.InteropServices;
using TrayFolder.Core;

namespace TrayFolder.Services;

/// <summary>
/// Reads folders from disk and tracks which folder one flyout shows. It keeps nothing of its own
/// (the path and options live in the profile, recent folders in settings), so make one wherever it's needed.
/// </summary>
internal sealed partial class FolderRepository(FolderProfile profile) : IFolderRepository
{
    private const int MaxRecentFolders = 6;

    private static readonly Guid FolderIdDownloads = new("374DE290-123F-4565-9164-39C4925E467B");
    private static readonly Guid FolderIdScreenshots = new("b7bede81-df94-4682-a7d8-57a52620b86f");

    private EventHandler? _rootChanged;

    /// <summary>
    /// Raised when the chosen folder changes, from the flyout or any settings page. The profile outlives
    /// every flyout, so this listens to it only while something listens here.
    /// </summary>
    public event EventHandler? RootChanged
    {
        add
        {
            if (_rootChanged is null)
            {
                profile.PropertyChanged += Profile_PropertyChanged;
            }

            _rootChanged += value;
        }

        remove
        {
            _rootChanged -= value;
            if (_rootChanged is null)
            {
                profile.PropertyChanged -= Profile_PropertyChanged;
            }
        }
    }

    public string DownloadsPath => GetKnownFolder(FolderIdDownloads)
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    /// <summary>The folder the flyout opens on: the user's pick, or Downloads.</summary>
    public string RootPath => profile.Path is { Length: > 0 } path ? path : DownloadsPath;

    /// <summary>What to call that folder: the known-folder name, or the last segment.</summary>
    public string Name
    {
        get
        {
            string root = RootPath;
            return KnownFolders().FirstOrDefault(k => FolderPaths.Same(k.Path, root))?.Name ?? FolderPaths.LeafName(root);
        }
    }

    public IReadOnlyList<string> RecentFolders => SettingsService.RecentFolders;

    public FolderViewOptions ViewOptions => profile.View;

    public void SetRoot(string path)
    {
        // Known folders always have their own menu entries; only other picks go in the recent list.
        List<string> recent = SettingsService.RecentFolders;
        recent.RemoveAll(p => FolderPaths.Same(p, path));
        if (!KnownFolders().Any(k => FolderPaths.Same(k.Path, path)))
        {
            recent.Insert(0, path);
        }

        SettingsService.RecentFolders = [.. recent.Take(MaxRecentFolders)];
        profile.Path = path;
    }

    public void ClearRecent() => SettingsService.RecentFolders = [];

    public bool DirectoryExists(string path) => Directory.Exists(path);

    /// <summary>Lists a folder's direct children. Runs on a worker thread; skips protected OS files as Explorer does.</summary>
    public Task<IReadOnlyList<FileEntry>> EnumerateAsync(string path, CancellationToken cancellationToken) => Task.Run<IReadOnlyList<FileEntry>>(() =>
    {
        EnumerationOptions options = new()
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            AttributesToSkip = 0,
            ReturnSpecialDirectories = false,
        };

        List<FileEntry> entries = [];
        foreach (FileSystemInfo info in new DirectoryInfo(path).EnumerateFileSystemInfos("*", options))
        {
            cancellationToken.ThrowIfCancellationRequested();
            FileAttributes attributes = info.Attributes;

            // desktop.ini and friends: hidden *and* system stays hidden even with "Hidden items" on.
            if (attributes.HasFlag(FileAttributes.Hidden) && attributes.HasFlag(FileAttributes.System))
            {
                continue;
            }

            bool isFolder = attributes.HasFlag(FileAttributes.Directory);
            entries.Add(new FileEntry(
                info.Name,
                info.FullName,
                isFolder,
                isFolder ? 0 : ((FileInfo)info).Length,
                info.LastWriteTime,
                info.CreationTime,
                attributes.HasFlag(FileAttributes.Hidden),
                attributes.HasFlag(FileAttributes.System),
                // Explorer sets read-only on folders to mean "customized", so only a file's flag is a warning.
                !isFolder && attributes.HasFlag(FileAttributes.ReadOnly)));
        }

        return entries;
    }, cancellationToken);

    /// <summary>The folder menu: the known folders, then the current and recent picks that still exist.</summary>
    public Task<IReadOnlyList<FolderChoice>> GetFolderChoicesAsync(CancellationToken cancellationToken)
    {
        List<string> recent = SettingsService.RecentFolders;
        string root = RootPath;
        return Task.Run<IReadOnlyList<FolderChoice>>(() =>
        {
            List<FolderChoice> choices = [.. KnownFolders()];
            foreach (string path in new[] { root }.Concat(recent))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!choices.Any(c => FolderPaths.Same(c.Path, path)) && (FolderPaths.Same(path, root) || Directory.Exists(path)))
                {
                    choices.Add(new FolderChoice(FolderPaths.LeafName(path), path, FolderChoice.DefaultGlyph));
                }
            }

            return choices;
        }, cancellationToken);
    }

    private void Profile_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FolderProfile.Path))
        {
            _rootChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The standard folders offered in the folder menu, skipping any that don't exist.</summary>
    private IEnumerable<FolderChoice> KnownFolders()
    {
        FolderChoice?[] folders =
        [
            new("Downloads", DownloadsPath, ""),
            new("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ""),
            new("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), ""),
            new("Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), ""),
            GetKnownFolder(FolderIdScreenshots) is { } screenshots ? new("Screenshots", screenshots, "") : null,
            new("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), ""),
        ];

        return folders.OfType<FolderChoice>().Where(f => f.Path.Length > 0 && Directory.Exists(f.Path));
    }

    private static string? GetKnownFolder(Guid id)
    {
        try
        {
            if (SHGetKnownFolderPath(id, 0, 0, out nint pathPtr) != 0)
            {
                return null;
            }

            try
            {
                return Marshal.PtrToStringUni(pathPtr);
            }
            finally
            {
                Marshal.FreeCoTaskMem(pathPtr);
            }
        }
        catch
        {
            return null;
        }
    }

    [LibraryImport("shell32.dll")]
    private static partial int SHGetKnownFolderPath(in Guid rfid, uint dwFlags, nint hToken, out nint ppszPath);
}
