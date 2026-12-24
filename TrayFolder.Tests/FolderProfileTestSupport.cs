using System.Text.Json;
using TrayFolder.Core;

namespace TrayFolder.Tests;

/// <summary>Keeps profiles as the JSON the app saves, so tests cover the saved format too.</summary>
internal sealed class TestProfileStorage : IFolderProfileStorage
{
    public Dictionary<uint, string> Saved { get; } = [];
    public List<uint>? Order { get; set; }
    public uint NextId { get; set; }
    public int Writes { get; private set; }
    public Exception? WriteError { get; set; }
    public string? LegacyPath { get; set; }
    public string LegacyViewOptions { get; set; } = "{}";

    public FolderProfile? Read(uint id) =>
        Saved.TryGetValue(id, out string? json) ? JsonSerializer.Deserialize(json, CoreJsonContext.Default.FolderProfile) : null;

    public void Write(FolderProfile profile)
    {
        if (WriteError is { } error)
        {
            throw error;
        }

        Writes++;
        Saved[profile.Id] = JsonSerializer.Serialize(profile, CoreJsonContext.Default.FolderProfile);
    }

    public void Delete(uint id) => Saved.Remove(id);

    public FolderProfile ReadLegacy(uint id) => new()
    {
        Id = id,
        Path = LegacyPath,
        View = JsonSerializer.Deserialize(LegacyViewOptions, CoreJsonContext.Default.FolderViewOptions)!,
    };
}

/// <summary>Windows' side of global hotkeys: <see cref="OtherApps"/> have some, and one combination has one owner.</summary>
internal sealed class TestRegistrar : IHotkeyRegistrar
{
    public Dictionary<uint, HotkeyGesture> Active { get; } = [];
    public HashSet<string> OtherApps { get; } = [];

    public bool Register(uint id, HotkeyGesture gesture)
    {
        if (OtherApps.Contains(gesture.ToString()) || Active.ContainsValue(gesture))
        {
            return false;
        }

        Active.Add(id, gesture);
        return true;
    }

    public void Unregister(uint id) => Active.Remove(id);
}

/// <summary>A store with <paramref name="folders"/> extra folders beside the first, and its shortcuts.</summary>
internal sealed class TestProfiles
{
    public TestProfiles(int folders = 0, HotkeyGesture? global = null, bool globalOff = false)
    {
        Store = new FolderProfileStore(Storage, Errors);
        for (int i = 0; i < folders; i++)
        {
            Store.Add($@"C:\folder{i + 2}");
        }

        Hotkeys = new HotkeyAssignments(Store, Registrar, globalOff ? null : global ?? HotkeyGesture.Default, g => SavedGlobal.Add(g), Errors);
    }

    public TestProfileStorage Storage { get; } = new() { LegacyPath = @"C:\files" };
    public TestErrors Errors { get; } = new();
    public TestRegistrar Registrar { get; } = new();
    public FolderProfileStore Store { get; }
    public HotkeyAssignments Hotkeys { get; }
    public List<HotkeyGesture?> SavedGlobal { get; } = [];

    public static HotkeyGesture Gesture(string text) => HotkeyGesture.TryParse(text)!.Value;

    public string NameOf(uint id) => FolderPaths.LeafName(Store.Find(id)!.Path!);
}
