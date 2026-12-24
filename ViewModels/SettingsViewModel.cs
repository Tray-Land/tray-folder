using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.ComponentModel;
using TrayFolder.Core;

namespace TrayFolder.ViewModels;

public sealed partial class SettingsViewModel : VisibleViewModel
{
    private const uint FolderImageSize = 24;

    private readonly FolderProfileStore _profiles;
    private readonly Func<FolderProfile, IFolderRepository> _folders;
    private readonly IStartupService _startup;
    private readonly IFolderIcons _icons;
    private readonly IFlyoutNavigation _navigation;
    private readonly LatestRequest _startupRequest = new();
    private StartupState _startupState;

    public SettingsViewModel(FolderProfileStore profiles, Func<FolderProfile, IFolderRepository> folders, IStartupService startup,
        IHotkeyService hotkeys, Func<uint, string> nameOfFolder, IFolderIcons icons, IFlyoutNavigation navigation, ITextProvider text,
        IErrorReporter errors, string version) : base(text, errors)
    {
        _profiles = profiles;
        _folders = folders;
        _startup = startup;
        _icons = icons;
        _navigation = navigation;
        Version = version;
        Hotkey = new HotkeyRecorderViewModel(hotkeys, IHotkeyService.Global, text, nameOfFolder);
        LoadStartupCommand.PropertyChanged += StartupCommand_PropertyChanged;
        SetStartupCommand.PropertyChanged += StartupCommand_PropertyChanged;
    }

    public string Version { get; }

    public HotkeyRecorderViewModel Hotkey { get; }

    /// <summary>The toggle waits for any read or write, including a write still finishing from before the page hid.</summary>
    public bool CanChangeStartup => !LoadStartupCommand.IsRunning && !SetStartupCommand.IsRunning &&
        _startupState is StartupState.Enabled or StartupState.Disabled;

    /// <summary>The folders with tray icons, in order.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<FolderListItemViewModel> Folders { get; private set; } = [];

    [ObservableProperty]
    public partial string RecentText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearRecentCommand))]
    public partial bool CanClearRecent { get; private set; }

    [ObservableProperty]
    public partial bool IsStartupOn { get; set; }

    [ObservableProperty]
    public partial string StartupDescription { get; private set; } = string.Empty;

    // Recent folders are the same for every icon.
    private IFolderRepository AnyFolder => _folders(_profiles.First);

    protected override void OnActivated()
    {
        RefreshFolders();
        RefreshRecent();
        Hotkey.Refresh();
        _ = LoadStartupCommand.ExecuteAsync(null);
    }

    protected override void OnDeactivated() => Hotkey.CancelCommand.Execute(null);

    // Only a change away from the known state is the user's; applying that state lands here too.
    partial void OnIsStartupOnChanged(bool value)
    {
        if (value != IsOn(_startupState) && CanChangeStartup)
        {
            _ = SetStartupCommand.ExecuteAsync(value);
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task LoadStartupAsync() => RunStartupAsync("Read startup state", _startup.GetStateAsync);

    [RelayCommand]
    private Task SetStartupAsync(bool enabled) =>
        RunStartupAsync("Change startup state", token => _startup.SetEnabledAsync(enabled, token));

    /// <summary>Adds an icon for a folder and goes on to its settings, where it can be told apart from the others.</summary>
    [RelayCommand]
    private Task AddFolderAsync() => RunAsync("Add folder", async token =>
    {
        string? path = await _navigation.PickFolderAsync(string.Empty, token);
        token.ThrowIfCancellationRequested();
        if (path is not null)
        {
            // A new tray icon brings a hidden window that takes focus, which would dismiss the flyout.
            using IDisposable open = _navigation.KeepOpen();
            _navigation.ShowFolderSettingsPage(_profiles.Add(path));
        }
    });

    [RelayCommand(CanExecute = nameof(CanClearRecent))]
    private void ClearRecent() => Run("Clear recent folders", () =>
    {
        AnyFolder.ClearRecent();
        RefreshRecent();
    });

    [RelayCommand]
    private void Back() => _navigation.ShowMainPage();

    private static bool IsOn(StartupState state) => state is StartupState.Enabled or StartupState.EnabledByPolicy;

    private async Task RunStartupAsync(string operation, Func<CancellationToken, Task<StartupState>> request)
    {
        if (!IsVisible)
        {
            return;
        }

        using LatestRequest.Scope scope = _startupRequest.Begin(VisibleToken);
        CancellationToken token = scope.Token;
        try
        {
            StartupState state = await request(token);
            token.ThrowIfCancellationRequested();
            ApplyStartupState(state);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            ReportFailure(operation, ex, token);
            if (!token.IsCancellationRequested)
            {
                ApplyStartupState(_startupState);
            }
        }
    }

    private void StartupCommand_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IAsyncRelayCommand.IsRunning))
        {
            OnPropertyChanged(nameof(CanChangeStartup));
        }
    }

    private void RefreshFolders()
    {
        Folders = _profiles.Profiles.Select(p =>
        {
            IFolderRepository folder = _folders(p);
            return new FolderListItemViewModel(p, folder.Name, folder.RootPath, _navigation);
        }).ToList();
        foreach (FolderListItemViewModel item in Folders)
        {
            _ = LoadImageAsync(item, VisibleToken);
        }
    }

    private async Task LoadImageAsync(FolderListItemViewModel item, CancellationToken token)
    {
        try
        {
            item.Image = await _icons.LoadAsync(item.Profile.Icon, FolderImageSize, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Errors.Report("Load icon preview", ex); // the row still has the folder's name
        }
    }

    private void RefreshRecent()
    {
        int count = AnyFolder.RecentFolders.Count;
        CanClearRecent = count > 0;
        RecentText = Text.Format(count == 0 ? "NoRecentFolders" : count == 1 ? "RecentFolder" : "RecentFolders", count);
    }

    private void ApplyStartupState(StartupState state)
    {
        _startupState = state;
        IsStartupOn = IsOn(state);
        StartupDescription = Text.Get(state switch
        {
            StartupState.DisabledByUser => "StartupDisabledByUser",
            StartupState.DisabledByPolicy or StartupState.EnabledByPolicy => "StartupManaged",
            StartupState.Unavailable => "StartupUnavailable",
            _ => "StartupReady",
        });
        OnPropertyChanged(nameof(CanChangeStartup));
    }
}
