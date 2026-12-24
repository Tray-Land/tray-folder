using System.ComponentModel;

namespace TrayFolder.Core;

/// <summary>Where profiles are kept. Each is stored on its own, because one settings value holds only 8 KB.</summary>
public interface IFolderProfileStorage
{
    /// <summary>Profile ids in the user's order; null when nothing has been saved yet.</summary>
    List<uint>? Order { get; set; }

    /// <summary>The id the next new folder gets.</summary>
    uint NextId { get; set; }

    /// <summary>The profile, or null when it is missing or unreadable.</summary>
    FolderProfile? Read(uint id);

    void Write(FolderProfile profile);

    void Delete(uint id);

    /// <summary>The one folder and its view options from before there were profiles, or defaults on a new install.</summary>
    FolderProfile ReadLegacy(uint id);
}

/// <summary>
/// The folders that have tray icons, in the user's order. There is always at least one, because the
/// app's only way out is a tray icon's menu. Every change to a profile saves itself. The app holds one
/// store for its whole life. UI thread only.
/// </summary>
public sealed class FolderProfileStore
{
    /// <summary>The id the app's single tray icon always had, so an update keeps its place on the taskbar.</summary>
    public const uint FirstId = 1;

    private readonly IFolderProfileStorage _storage;
    private readonly IErrorReporter _errors;
    private readonly List<FolderProfile> _profiles;

    public FolderProfileStore(IFolderProfileStorage storage, IErrorReporter errors)
    {
        _storage = storage;
        _errors = errors;
        _profiles = [.. (storage.Order ?? []).Distinct().Select(storage.Read).OfType<FolderProfile>()];
        if (_profiles.Count == 0)
        {
            FolderProfile first = storage.ReadLegacy(FirstId);
            _profiles.Add(first);
            Save(first);
            SaveOrder();
        }

        _profiles.ForEach(Attach);
    }

    /// <summary>A folder was added, removed or moved, or one's path, icon or shortcut changed. Not raised for view options.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<FolderProfile> Profiles => _profiles;

    /// <summary>The folder that the global shortcut and a second launch open.</summary>
    public FolderProfile First => _profiles[0];

    public bool CanRemove => _profiles.Count > 1;

    public FolderProfile? Find(uint id) => _profiles.Find(p => p.Id == id);

    public FolderProfile Add(string path)
    {
        uint id = Math.Max(_storage.NextId, _profiles.Max(p => p.Id) + 1);
        FolderProfile profile = new() { Id = id, Path = path };
        Attach(profile);
        _profiles.Add(profile);
        Try("Save next folder id", () => _storage.NextId = id + 1);
        Save(profile);
        SaveOrder();
        Changed?.Invoke(this, EventArgs.Empty);
        return profile;
    }

    /// <summary>Forgets a folder and its settings; nothing on disk is touched. The last one stays.</summary>
    public void Remove(FolderProfile profile)
    {
        if (!CanRemove || !_profiles.Remove(profile))
        {
            return;
        }

        profile.PropertyChanged -= Profile_PropertyChanged;
        profile.View.PropertyChanged -= View_PropertyChanged;
        SaveOrder();
        Try("Remove folder settings", () => _storage.Delete(profile.Id));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void MakeFirst(FolderProfile profile)
    {
        if (ReferenceEquals(profile, First) || !_profiles.Remove(profile))
        {
            return;
        }

        _profiles.Insert(0, profile);
        SaveOrder();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Attach(FolderProfile profile)
    {
        profile.PropertyChanged += Profile_PropertyChanged;
        profile.View.PropertyChanged += View_PropertyChanged;
    }

    private void Profile_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        Save((FolderProfile)sender!);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void View_PropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        Save(_profiles.Find(p => ReferenceEquals(p.View, sender))!);

    private void Save(FolderProfile profile) => Try("Save folder settings", () => _storage.Write(profile));

    private void SaveOrder() => Try("Save folder order", () => _storage.Order = _profiles.ConvertAll(p => p.Id));

    // The change already applies to the running app; failing to save it must not undo that or crash.
    private void Try(string operation, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _errors.Report(operation, ex);
        }
    }
}
