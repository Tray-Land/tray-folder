using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TrayFolder.Core;

namespace TrayFolder.ViewModels;

/// <summary>One folder in the settings list. Made anew each time the list shows, so only the image arrives late.</summary>
public sealed partial class FolderListItemViewModel(FolderProfile profile, string name, string path, IFlyoutNavigation navigation) : ObservableObject
{
    public FolderProfile Profile { get; } = profile;

    public string Name { get; } = name;

    public string Path { get; } = path;

    public string AutomationId => $"FolderItem{Profile.Id}";

    /// <summary>An ImageSource of the folder's tray icon; see <see cref="IFolderIcons"/>.</summary>
    [ObservableProperty]
    public partial object? Image { get; set; }

    /// <summary>What a screen reader calls the row.</summary>
    public override string ToString() => $"{Name}, {Path}";

    [RelayCommand]
    private void Open() => navigation.ShowFolderSettingsPage(Profile);
}
