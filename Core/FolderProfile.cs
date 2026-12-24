using CommunityToolkit.Mvvm.ComponentModel;
using System.Text.Json.Serialization;

namespace TrayFolder.Core;

/// <summary>
/// How a folder's tray icon looks. <paramref name="Color"/> is null for black or white to suit the
/// taskbar, or the text of an icon color. <paramref name="Glyph"/> is the shape that gets the color:
/// null for the app's own folder, or the id of an icon glyph. A <paramref name="File"/> replaces both
/// with icon <paramref name="Index"/> of an .ico, .exe or .dll (negative: a resource id).
/// </summary>
public sealed record TrayIconStyle(string? Color = null, string? File = null, int Index = 0, string? Glyph = null);

/// <summary>One folder with a tray icon of its own: where it points, how it looks, and its shortcut.</summary>
public sealed partial class FolderProfile : ObservableObject
{
    /// <summary>
    /// Also the id Windows knows the tray icon by, which is how it remembers whether the user put that
    /// icon on the taskbar. Never reused, so a new folder doesn't inherit a removed one's place.
    /// </summary>
    public required uint Id { get; init; }

    /// <summary>The folder the flyout opens on; null until the user picks one (Downloads is the default).</summary>
    [ObservableProperty]
    public partial string? Path { get; set; }

    /// <summary>This folder's own global shortcut, as <see cref="HotkeyGesture"/> text; null for none.</summary>
    [ObservableProperty]
    public partial string? Hotkey { get; set; }

    [ObservableProperty]
    public partial TrayIconStyle Icon { get; set; } = new();

    /// <summary>Shared by everything that shows or edits this folder, so a change in one place reaches the others.</summary>
    public FolderViewOptions View
    {
        get;

        // The JSON source generator passes null here when the saved text has no view options.
        init => field = value ?? new FolderViewOptions();
    } = new();
}

[JsonSerializable(typeof(FolderProfile))]
[JsonSerializable(typeof(FolderViewOptions))]
[JsonSerializable(typeof(List<uint>))]
[JsonSerializable(typeof(List<string>))]
public sealed partial class CoreJsonContext : JsonSerializerContext;
