using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TrayFolder.Core;

namespace TrayFolder.ViewModels;

/// <summary>A color the user can click. <paramref name="Id"/> is null for the automatic black or white.</summary>
/// <param name="Color">0xAARRGGBB as it looks on the current taskbar.</param>
public sealed record IconColorChoice(string? Id, string Name, uint Color)
{
    /// <summary>What a screen reader calls the swatch.</summary>
    public override string ToString() => Name;
}

/// <summary>A shape the user can click. <paramref name="id"/> is null for the app's own folder.</summary>
public sealed partial class IconGlyphChoice(string? id, string name) : ObservableObject
{
    public string? Id { get; } = id;

    public string Name { get; } = name;

    /// <summary>An ImageSource of the shape; see <see cref="IFolderIcons"/>.</summary>
    [ObservableProperty]
    public partial object? Image { get; set; }

    /// <summary>What a screen reader calls the shape.</summary>
    public override string ToString() => Name;
}

/// <summary>Everything that belongs to one folder: where it points, its icon, its shortcut and how it looks.</summary>
public sealed partial class FolderSettingsViewModel : VisibleViewModel
{
    private const uint PreviewSize = 32;
    private const uint GlyphSize = 20;

    private readonly FolderProfile _profile;
    private readonly FolderProfileStore _profiles;
    private readonly IFolderRepository _folders;
    private readonly IFolderIcons _icons;
    private readonly IFlyoutNavigation _navigation;
    private readonly LatestRequest _imageRequest = new();
    private bool _isShowingIcon;

    public FolderSettingsViewModel(FolderProfile profile, FolderProfileStore profiles, IFolderRepository folders, IHotkeyService hotkeys,
        Func<uint, string> nameOfFolder, IFolderIcons icons, IFlyoutNavigation navigation, ITextProvider text, IErrorReporter errors) : base(text, errors)
    {
        _profile = profile;
        _profiles = profiles;
        _folders = folders;
        _icons = icons;
        _navigation = navigation;
        Hotkey = new HotkeyRecorderViewModel(hotkeys, profile.Id, text, nameOfFolder);
        List<IconGlyphChoice> glyphs = [new(null, text.Get("IconGlyph_folder"))];
        glyphs.AddRange(IconGlyphs.Presets.Select(p => new IconGlyphChoice(p.Id, text.Get($"IconGlyph_{p.Id}"))));
        Glyphs = glyphs;
    }

    public HotkeyRecorderViewModel Hotkey { get; }

    public FolderViewOptions Options => _profile.View;

    [ObservableProperty]
    public partial string Name { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string FolderPath { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool CanResetFolder { get; private set; }

    /// <summary>An ImageSource of the tray icon; see <see cref="IFolderIcons"/>.</summary>
    [ObservableProperty]
    public partial object? Image { get; private set; }

    /// <summary>The icon in words, because color alone doesn't tell everyone what's chosen.</summary>
    [ObservableProperty]
    public partial string IconDescription { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<IconColorChoice> Colors { get; private set; } = [];

    /// <summary>The swatch in use; null while the folder has a custom color.</summary>
    [ObservableProperty]
    public partial IconColorChoice? SelectedColor { get; set; }

    public IReadOnlyList<IconGlyphChoice> Glyphs { get; }

    /// <summary>The shape in use; null while the folder has an icon from a file.</summary>
    [ObservableProperty]
    public partial IconGlyphChoice? SelectedGlyph { get; set; }

    /// <summary>What the custom color button shows, and where its picker starts. 0xAARRGGBB.</summary>
    [ObservableProperty]
    public partial uint CurrentColor { get; private set; }

    /// <summary>An icon from a file keeps its own colors.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChooseColor))]
    public partial bool HasOwnIcon { get; private set; }

    public bool CanChooseColor => !HasOwnIcon;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MakeFirstCommand))]
    public partial bool IsFirst { get; private set; }

    [ObservableProperty]
    public partial string OrderDescription { get; private set; } = string.Empty;

    /// <summary>The icon size as a list position.</summary>
    public int IconSizeIndex
    {
        get => (int)Options.IconSize;
        set
        {
            // A drop-down reports -1 when it has no selection, which isn't a choice.
            if (value >= 0)
            {
                Options.IconSize = (IconSize)value;
            }
        }
    }

    public bool CanRemove => _profiles.CanRemove;

    private bool CanMakeFirst => !IsFirst;

    public void SetCustomColor(byte red, byte green, byte blue) =>
        SetIcon(_profile.Icon with { Color = IconColors.FormatCustom(red, green, blue) });

    protected override void OnActivated()
    {
        bool light = _icons.IsTaskbarLight;
        List<IconColorChoice> colors = [new(null, Text.Get("IconColor_automatic"), IconColors.Resolve(null, light))];
        colors.AddRange(IconColors.Presets.Select(p => new IconColorChoice(p.Id, Text.Get($"IconColor_{p.Id}"), IconColors.Resolve(p.Id, light))));
        Colors = colors;
        RefreshFolder();
        RefreshIcon();
        foreach (IconGlyphChoice glyph in Glyphs)
        {
            _ = LoadGlyphAsync(glyph, VisibleToken);
        }

        RefreshOrder();
        Hotkey.Refresh();
        OnPropertyChanged(nameof(IconSizeIndex));
        OnPropertyChanged(nameof(CanRemove));
        RemoveCommand.NotifyCanExecuteChanged();
    }

    protected override void OnDeactivated() => Hotkey.CancelCommand.Execute(null);

    // Showing the current color lands here too; only a change after that is the user's choice.
    partial void OnSelectedColorChanged(IconColorChoice? value)
    {
        if (value is not null && !_isShowingIcon)
        {
            SetIcon(_profile.Icon with { Color = value.Id });
        }
    }

    // As for the color. A shape takes the place of an icon from a file, and the folder's color comes back.
    partial void OnSelectedGlyphChanged(IconGlyphChoice? value)
    {
        if (value is not null && !_isShowingIcon)
        {
            SetIcon(new TrayIconStyle(_profile.Icon.Color, Glyph: value.Id));
        }
    }

    [RelayCommand]
    private Task ChooseFolderAsync() => RunAsync("Choose folder", async token =>
    {
        string? path = await _navigation.PickFolderAsync(_folders.RootPath, token);
        token.ThrowIfCancellationRequested();
        if (path is not null)
        {
            _folders.SetRoot(path);
            RefreshFolder();
        }
    });

    [RelayCommand]
    private void ResetFolder() => Run("Reset folder", () =>
    {
        _folders.SetRoot(_folders.DownloadsPath);
        RefreshFolder();
    });

    [RelayCommand]
    private Task ChooseIconAsync() => RunAsync("Choose icon", async token =>
    {
        using IDisposable open = _navigation.KeepOpen();
        TrayIconStyle? picked = await _icons.PickAsync(_profile.Icon);
        token.ThrowIfCancellationRequested();
        if (picked is not null)
        {
            SetIcon(picked);
        }
    });

    [RelayCommand(CanExecute = nameof(CanMakeFirst))]
    private void MakeFirst()
    {
        _profiles.MakeFirst(_profile);
        RefreshOrder();
    }

    [RelayCommand(CanExecute = nameof(CanRemove))]
    private Task RemoveAsync() => RunAsync("Remove folder", async token =>
    {
        ConfirmRequest request = new(Text.Format("RemoveFolderConfirm", Name), Text.Get("RemoveFolderMessage"),
            Text.Get("RemoveFolderButton"), Text.Get("Cancel"));
        if (await _navigation.ConfirmAsync(request, token) && !token.IsCancellationRequested)
        {
            // If this page is in the removed folder's own flyout, the app reopens settings in another one.
            _profiles.Remove(_profile);
            _navigation.ShowSettingsPage();
        }
    });

    [RelayCommand]
    private void Back() => _navigation.ShowSettingsPage();

    private void SetIcon(TrayIconStyle icon)
    {
        _profile.Icon = icon;
        RefreshIcon();
    }

    private void RefreshFolder()
    {
        Name = _folders.Name;
        FolderPath = _folders.RootPath;
        CanResetFolder = !FolderPaths.Same(FolderPath, _folders.DownloadsPath);
    }

    private void RefreshIcon()
    {
        TrayIconStyle icon = _profile.Icon;
        CurrentColor = IconColors.Resolve(icon.Color, _icons.IsTaskbarLight);
        HasOwnIcon = icon.File is not null;

        // Settings from a newer version may name a color or shape this one doesn't have. It draws as
        // automatic, or as the app's own folder.
        bool isCustom = IconColors.TryParseCustom(icon.Color, out _);
        _isShowingIcon = true;
        SelectedColor = isCustom ? null : Colors.FirstOrDefault(c => c.Id == icon.Color) ?? Colors[0];
        SelectedGlyph = HasOwnIcon ? null : Glyphs.FirstOrDefault(g => g.Id == icon.Glyph) ?? Glyphs[0];
        _isShowingIcon = false;
        string color = isCustom ? Text.Format("IconCustomColor", icon.Color)
            : icon.Color is null ? Text.Get("IconAutomatic")
            : SelectedColor!.Name;
        IconDescription = icon.File is { } file
            ? Text.Format("IconFromFile", Path.GetFileName(file))
            : Text.Format("IconGlyphAndColor", SelectedGlyph!.Name, color);
        _ = LoadImageAsync(icon);
    }

    private async Task LoadImageAsync(TrayIconStyle icon)
    {
        using LatestRequest.Scope request = _imageRequest.Begin(VisibleToken);
        try
        {
            object? image = await _icons.LoadAsync(icon, PreviewSize, request.Token);
            request.Token.ThrowIfCancellationRequested();
            Image = image;
        }
        catch (OperationCanceledException) when (request.Token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Errors.Report("Load icon preview", ex); // the description still says which icon it is
        }
    }

    // In black or white rather than the folder's color, so the shapes are easy to compare.
    private async Task LoadGlyphAsync(IconGlyphChoice glyph, CancellationToken token)
    {
        try
        {
            glyph.Image = await _icons.LoadAsync(new TrayIconStyle(Glyph: glyph.Id), GlyphSize, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Errors.Report("Load icon shape", ex); // it still has a name and can be chosen
        }
    }

    private void RefreshOrder()
    {
        IsFirst = ReferenceEquals(_profiles.First, _profile);
        OrderDescription = Text.Get(IsFirst ? "FolderIsFirst" : "FolderIsNotFirst");
    }
}
