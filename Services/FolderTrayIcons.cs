using Microsoft.UI.Xaml.Controls;
using TrayFolder.Core;
using WinUIEx;

namespace TrayFolder.Services;

/// <summary>
/// One notification-area icon for each folder, kept in step with the store. Windows decides whether a
/// new icon shows on the taskbar or in the overflow; an app can't change that. UI thread only.
/// </summary>
internal sealed class FolderTrayIcons : IDisposable
{
    private const int MaxTooltipLength = 127; // NOTIFYICONDATA.szTip limit

    private readonly FolderProfileStore _profiles;
    private readonly Func<FolderProfile, IFolderRepository> _folders;
    private readonly Action<FolderProfile> _selected;
    private readonly Func<FolderProfile, MenuFlyout> _buildMenu;
    private readonly Dictionary<uint, TrayIcon> _icons = [];

    public FolderTrayIcons(FolderProfileStore profiles, Func<FolderProfile, IFolderRepository> folders,
        Action<FolderProfile> selected, Func<FolderProfile, MenuFlyout> buildMenu)
    {
        _profiles = profiles;
        _folders = folders;
        _selected = selected;
        _buildMenu = buildMenu;
        _profiles.Changed += Profiles_Changed;
        Sync();
    }

    // A white glyph disappears on a light taskbar, which follows the Windows theme, not the app theme.
    private static string IconPath => Path.Combine(
        AppContext.BaseDirectory, "Assets", SystemThemeService.IsLight ? "AppIcon-dark.ico" : "AppIcon.ico");

    public TrayIcon? IconOf(FolderProfile profile) => _icons.GetValueOrDefault(profile.Id);

    /// <summary>Redraws every icon, because the taskbar switched between light and dark.</summary>
    public void Redraw()
    {
        foreach (TrayIcon icon in _icons.Values)
        {
            icon.SetIcon(IconPath);
        }
    }

    public void Dispose()
    {
        _profiles.Changed -= Profiles_Changed;
        foreach (uint id in _icons.Keys.ToList())
        {
            Remove(id);
        }
    }

    private void Profiles_Changed(object? sender, EventArgs e) => Sync();

    private void Sync()
    {
        foreach (uint id in _icons.Keys.Where(id => _profiles.Find(id) is null).ToList())
        {
            Remove(id);
        }

        foreach (FolderProfile profile in _profiles.Profiles)
        {
            // The folder's name leads: with several icons, it is what tells them apart without seeing them.
            string tooltip = $"{_folders(profile).Name}\n{App.DisplayName}";
            tooltip = tooltip.Length > MaxTooltipLength ? tooltip[..MaxTooltipLength] : tooltip;
            if (_icons.TryGetValue(profile.Id, out TrayIcon? icon))
            {
                icon.Tooltip = tooltip;
            }
            else
            {
                _icons[profile.Id] = Create(profile, tooltip);
            }
        }
    }

    private TrayIcon Create(FolderProfile profile, string tooltip)
    {
        TrayIcon icon = new(profile.Id, IconPath, tooltip);
        icon.Selected += (_, _) => _selected(profile);
        icon.ContextMenu += (_, args) => args.Flyout = _buildMenu(profile);
        icon.IsVisible = true;
        return icon;
    }

    private void Remove(uint id)
    {
        _icons.Remove(id, out TrayIcon? icon);
        icon!.IsVisible = false;
        icon.Dispose();
    }
}
