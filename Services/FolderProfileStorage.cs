using TrayFolder.Core;

namespace TrayFolder.Services;

/// <summary>Keeps folder profiles in <see cref="SettingsService"/>, one value each.</summary>
internal sealed class FolderProfileStorage : IFolderProfileStorage
{
    public List<uint>? Order
    {
        get => SettingsService.GetJson("FolderOrder", CoreJsonContext.Default.ListUInt32);
        set => SettingsService.SetJson("FolderOrder", value, CoreJsonContext.Default.ListUInt32);
    }

    public uint NextId
    {
        get => SettingsService.NextFolderId;
        set => SettingsService.NextFolderId = value;
    }

    public FolderProfile? Read(uint id) => SettingsService.GetJson(Key(id), CoreJsonContext.Default.FolderProfile);

    public void Write(FolderProfile profile) =>
        SettingsService.SetJson(Key(profile.Id), profile, CoreJsonContext.Default.FolderProfile);

    public void Delete(uint id) => SettingsService.SetJson(Key(id), null, CoreJsonContext.Default.FolderProfile);

    public FolderProfile ReadLegacy(uint id) => new()
    {
        Id = id,
        Path = SettingsService.LegacyFolderPath,
        View = SettingsService.LegacyViewOptions,
    };

    private static string Key(uint id) => $"Folder.{id}";
}
