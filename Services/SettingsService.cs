using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using TrayFolder.Core;
using Windows.Storage;

namespace TrayFolder.Services;

/// <summary>
/// Typed wrapper over <see cref="ApplicationData.LocalSettings"/>. Every read falls back to a
/// default so a missing or corrupt value never crashes the app. Not for secrets.
/// </summary>
/// <remarks>
/// LocalSettings values must be small (8 KB each) WinRT primitives. Store enums as int, and lists
/// or records as JSON through a source-generated <c>JsonSerializerContext</c> (trim-safe) with
/// <see cref="GetJson"/> / <see cref="SetJson"/>. Anything larger belongs in a file under
/// <c>ApplicationData.Current.LocalFolder</c>. Folder settings go through <see cref="FolderProfileStorage"/>.
/// </remarks>
internal static class SettingsService
{
    /// <summary>False until the first launch has shown the flyout.</summary>
    public static bool HasLaunchedBefore
    {
        get => Get(nameof(HasLaunchedBefore), false);
        set => Set(nameof(HasLaunchedBefore), value);
    }

    /// <summary>Folders picked before, most recent first, for the header's folder menu. All flyouts share them.</summary>
    public static List<string> RecentFolders
    {
        get => GetJson(nameof(RecentFolders), CoreJsonContext.Default.ListString) ?? [];
        set => SetJson(nameof(RecentFolders), value, CoreJsonContext.Default.ListString);
    }

    /// <summary>The app-wide hotkey: Ctrl+Alt+F until the user changes it; null when they turned it off.</summary>
    public static HotkeyGesture? Hotkey
    {
        get => Get<string?>(nameof(Hotkey), null) is { } text ? HotkeyGesture.TryParse(text) : HotkeyGesture.Default;
        set => Set(nameof(Hotkey), value?.ToString() ?? string.Empty);
    }

    /// <summary>The id the next new folder gets; 0 until one has been added.</summary>
    public static uint NextFolderId
    {
        get => Get(nameof(NextFolderId), 0u);
        set => Set(nameof(NextFolderId), value);
    }

    /// <summary>The folder from before there could be several (version 1.1 and older), to carry over once.</summary>
    public static string? LegacyFolderPath => Get<string?>("FolderPath", null);

    /// <summary>The view options that went with <see cref="LegacyFolderPath"/>.</summary>
    public static FolderViewOptions LegacyViewOptions =>
        GetJson("ViewOptions", CoreJsonContext.Default.FolderViewOptions) ?? new FolderViewOptions();

    public static T? GetJson<T>(string key, JsonTypeInfo<T> typeInfo)
    {
        if (Get<string?>(key, null) is not { } json)
        {
            return default;
        }

        try
        {
            return JsonSerializer.Deserialize(json, typeInfo);
        }
        catch (JsonException ex)
        {
            Debug.WriteLine($"Read JSON setting failed: {ex}");
            return default;
        }
    }

    public static void SetJson<T>(string key, T? value, JsonTypeInfo<T> typeInfo) =>
        Set(key, value is null ? null : JsonSerializer.Serialize(value, typeInfo));

    private static T Get<T>(string key, T defaultValue)
    {
        try
        {
            return ApplicationData.Current.LocalSettings.Values.TryGetValue(key, out object? value) && value is T typed
                ? typed
                : defaultValue;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Read setting failed: {ex}");
            return defaultValue;
        }
    }

    private static void Set(string key, object? value)
    {
        if (value is null)
        {
            ApplicationData.Current.LocalSettings.Values.Remove(key);
        }
        else
        {
            ApplicationData.Current.LocalSettings.Values[key] = value;
        }
    }
}
