using Microsoft.UI;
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
    private readonly IErrorReporter _errors;
    private readonly Dictionary<uint, Entry> _entries = [];

    public FolderTrayIcons(FolderProfileStore profiles, Func<FolderProfile, IFolderRepository> folders,
        Action<FolderProfile> selected, Func<FolderProfile, MenuFlyout> buildMenu, IErrorReporter errors)
    {
        _profiles = profiles;
        _folders = folders;
        _selected = selected;
        _buildMenu = buildMenu;
        _errors = errors;
        _profiles.Changed += Profiles_Changed;
        Sync();
    }

    // Only until the folder's own icon is drawn a moment later, or for good if that fails. A white
    // glyph disappears on a light taskbar, which follows the Windows theme, not the app theme.
    private static string PlaceholderPath => Path.Combine(
        AppContext.BaseDirectory, "Assets", SystemThemeService.IsLight ? "AppIcon-dark.ico" : "AppIcon.ico");

    public TrayIcon? IconOf(FolderProfile profile) => _entries.GetValueOrDefault(profile.Id)?.Icon;

    /// <summary>Redraws every icon, because the taskbar switched between light and dark.</summary>
    public void Redraw()
    {
        foreach (Entry entry in _entries.Values)
        {
            _ = DrawAsync(entry);
        }
    }

    public void Dispose()
    {
        _profiles.Changed -= Profiles_Changed;
        foreach (uint id in _entries.Keys.ToList())
        {
            Remove(id);
        }
    }

    private void Profiles_Changed(object? sender, EventArgs e) => Sync();

    private void Sync()
    {
        foreach (uint id in _entries.Keys.Where(id => _profiles.Find(id) is null).ToList())
        {
            Remove(id);
        }

        foreach (FolderProfile profile in _profiles.Profiles)
        {
            // The folder's name leads: with several icons, it is what tells them apart without seeing them.
            string tooltip = $"{_folders(profile).Name}\n{App.DisplayName}";
            tooltip = tooltip.Length > MaxTooltipLength ? tooltip[..MaxTooltipLength] : tooltip;
            if (_entries.TryGetValue(profile.Id, out Entry? entry))
            {
                entry.Icon.Tooltip = tooltip;
            }
            else
            {
                entry = Create(profile, tooltip);
                _entries[profile.Id] = entry;
            }

            if (entry.Style != profile.Icon)
            {
                entry.Style = profile.Icon;
                _ = DrawAsync(entry);
            }
        }
    }

    private Entry Create(FolderProfile profile, string tooltip)
    {
        TrayIcon icon = new(profile.Id, PlaceholderPath, tooltip);
        icon.Selected += (_, _) => _selected(profile);
        icon.ContextMenu += (_, args) => args.Flyout = _buildMenu(profile);
        icon.IsVisible = true;
        return new Entry(icon);
    }

    private async Task DrawAsync(Entry entry)
    {
        using LatestRequest.Scope request = entry.Drawing.Begin(CancellationToken.None);
        TrayIconStyle style = entry.Style!;
        bool light = SystemThemeService.IsLight;
        try
        {
            nint handle = await Task.Run(() =>
                IconImages.Render(style, light, IconImages.TraySize) is { } pixels ? IconImages.CreateHandle(pixels) : 0);
            if (handle == 0 || request.Token.IsCancellationRequested)
            {
                IconImages.Destroy(handle);
                return;
            }

            entry.Show(handle);
        }
        catch (Exception ex)
        {
            _errors.Report("Draw tray icon", ex);
        }
    }

    private void Remove(uint id)
    {
        _entries.Remove(id, out Entry? entry);
        entry!.Dispose();
    }

    private sealed class Entry(TrayIcon icon) : IDisposable
    {
        private nint _handle;

        public TrayIcon Icon { get; } = icon;

        public LatestRequest Drawing { get; } = new();

        /// <summary>What the icon shows, or is about to.</summary>
        public TrayIconStyle? Style { get; set; }

        /// <summary>
        /// Puts up a new image and takes over its handle. The handle stays alive while it shows, because
        /// the icon is added again from it when Explorer restarts.
        /// </summary>
        public void Show(nint handle)
        {
            Icon.SetIcon(Win32Interop.GetIconIdFromIcon(handle));
            IconImages.Destroy(_handle);
            _handle = handle;

            // Changing only the image makes Windows drop the tooltip, and setting the same text again does nothing.
            string tooltip = Icon.Tooltip;
            Icon.Tooltip = string.Empty;
            Icon.Tooltip = tooltip;
        }

        public void Dispose()
        {
            Drawing.Cancel();
            Icon.IsVisible = false;
            Icon.Dispose();
            IconImages.Destroy(_handle);
            _handle = 0;
        }
    }
}
