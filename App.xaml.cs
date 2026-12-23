using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using System.Diagnostics;
using TrayFolder.Core;
using TrayFolder.Services;
using TrayFolder.Views;

namespace TrayFolder;

/// <summary>
/// Tray-only application: no window at launch, just a notification-area icon for each folder that
/// toggles that folder's flyout. Windows exist only while they're in use; the idle app is its icons
/// and little else.
/// </summary>
public partial class App : Application
{
    public const string DisplayName = "Tray Folder";

    private const string MutexName = "Local\\TrayFolder_SingleInstance";
    private const string ShowEventName = "Local\\TrayFolder_ShowFlyout";

    // Startup leaves JIT and first-request state behind that the idle app never touches again.
    private static readonly TimeSpan StartupTrimDelay = TimeSpan.FromSeconds(30);

    private readonly Dictionary<uint, TrayFlyoutWindow> _flyouts = [];
    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _showEvent;
    private RegisteredWaitHandle? _showWait;
    private HotkeyRegistrar? _hotkeyRegistrar;
    private FolderTrayIcons? _icons;
    private DispatcherQueue? _dispatcher;
    private bool _isExiting;

    // Set once in OnLaunched, before anything can ask for them; a second instance quits without them.
    private FlyoutServices _services = null!;

    public App()
    {
        InitializeComponent();

        // A tray app lives on after its windows close; only the Exit menu ends it.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        UnhandledException += (_, e) => LogCrash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash(e.ExceptionObject as Exception);
    }

    public static new App Current => (App)Application.Current;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _singleInstanceMutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            // Another instance owns the tray icons: ask it to open its flyout, then quit.
            try
            {
                // Let the running instance take the foreground when it shows its flyout.
                Windows.Win32.PInvoke.AllowSetForegroundWindow(unchecked((uint)-1)); // ASFW_ANY
                using EventWaitHandle existing = EventWaitHandle.OpenExisting(ShowEventName);
                existing.Set();
            }
            catch
            {
                // The other instance may be shutting down; nothing to do.
            }

            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            Exit();
            return;
        }

        _dispatcher = DispatcherQueue.GetForCurrentThread();
        CreateServices();

        _icons = new FolderTrayIcons(_services.Profiles, _services.Folders, p => EnsureFlyout(p).Toggle(), BuildTrayMenu, _services.Errors);
        SystemThemeService.Changed += (_, _) => _dispatcher.TryEnqueue(() => _icons?.Redraw());

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent,
            (_, _) => _dispatcher.TryEnqueue(() => ShowFlyout(_services.Profiles.First)), null, Timeout.Infinite, executeOnlyOnce: false);

        // First run: show where the app lives instead of launching into silence.
        if (!SettingsService.HasLaunchedBefore)
        {
            try { SettingsService.HasLaunchedBefore = true; }
            catch (Exception ex) { Debug.WriteLine($"Save first-launch setting failed: {ex}"); }
            ShowFlyout(_services.Profiles.First);
        }
        else
        {
            MemoryService.ReleaseIdle(StartupTrimDelay);
        }
    }

    private void CreateServices()
    {
        ErrorReporter errors = new();
        FolderProfileStore profiles = new(new FolderProfileStorage(), errors);
        _hotkeyRegistrar = new HotkeyRegistrar(OnHotkeyPressed);
        _services = new FlyoutServices(
            profiles,
            profile => new FolderRepository(profile),
            new StartupService(),
            new HotkeyAssignments(profiles, _hotkeyRegistrar, SettingsService.Hotkey, gesture => SettingsService.Hotkey = gesture, errors),
            new TextProvider(),
            errors);

        // Queued, because the change can come from a page inside the window this closes.
        profiles.Changed += (_, _) => _dispatcher?.TryEnqueue(CloseFlyoutsOfRemovedFolders);
    }

    private void ShowFlyout(FolderProfile profile)
    {
        TrayFlyoutWindow flyout = EnsureFlyout(profile);
        flyout.HidePopup();
        flyout.ShowMainPage();
        flyout.ShowPopup();
    }

    /// <summary>A global shortcut opens its folder's flyout on the list, or hides it when it is already open.</summary>
    private void OnHotkeyPressed(uint owner)
    {
        FolderProfile? profile = owner == IHotkeyService.Global ? _services.Profiles.First : _services.Profiles.Find(owner);
        if (profile is null)
        {
            return;
        }

        if (_flyouts.TryGetValue(profile.Id, out TrayFlyoutWindow? flyout) && flyout.IsPopupVisible)
        {
            flyout.HidePopup();
        }
        else
        {
            ShowFlyout(profile);
        }
    }

    /// <summary>Settings are pages inside the flyout; this opens the folder's flyout on one of them.</summary>
    private void ShowSettings(FolderProfile profile, Action<TrayFlyoutWindow> showPage)
    {
        TrayFlyoutWindow flyout = EnsureFlyout(profile);
        showPage(flyout);
        if (!flyout.IsPopupVisible)
        {
            flyout.ShowPopup();
        }
    }

    private MenuFlyout BuildTrayMenu(FolderProfile profile)
    {
        ITextProvider text = _services.Text;
        MenuFlyout menu = new();
        void Add(string label, string glyph, string automationId, Action action)
        {
            MenuFlyoutItem item = new() { Text = label, Icon = new FontIcon { Glyph = glyph } };
            AutomationProperties.SetAutomationId(item, automationId);
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }

        Add(text.Format("TrayOpen", _services.Folders(profile).Name), "\uE8A7", "TrayOpenItem", () => ShowFlyout(profile));
        Add(text.Get("FolderSettings"), "\uE70F", "TrayFolderSettingsItem", () => ShowSettings(profile, f => f.ShowFolderSettingsPage(profile)));
        Add(text.Get("Settings"), "\uE713", "TraySettingsItem", () => ShowSettings(profile, f => f.ShowSettingsPage()));
        menu.Items.Add(new MenuFlyoutSeparator());
        Add(text.Get("Exit"), "\uE7E8", "TrayExitItem", ExitApp);
        return menu;
    }

    private TrayFlyoutWindow EnsureFlyout(FolderProfile profile)
    {
        if (!_flyouts.TryGetValue(profile.Id, out TrayFlyoutWindow? flyout))
        {
            // A flyout closes itself after staying hidden for a while; the next open builds a new one.
            flyout = new TrayFlyoutWindow(profile, _services, () => _icons?.IconOf(profile));
            flyout.Closed += (_, _) =>
            {
                _flyouts.Remove(profile.Id);
                if (_flyouts.Count == 0 && !_isExiting)
                {
                    MemoryService.ReleaseIdle();
                }
            };
            _flyouts[profile.Id] = flyout;
        }

        return flyout;
    }

    private void CloseFlyoutsOfRemovedFolders()
    {
        foreach ((uint id, TrayFlyoutWindow flyout) in _flyouts.ToList())
        {
            if (_services.Profiles.Find(id) is not null)
            {
                continue;
            }

            // Settings run inside a flyout: if this one removed its own folder, carry on in another.
            bool wasOpen = flyout.IsPopupVisible;
            flyout.CloseWindow();
            if (wasOpen)
            {
                ShowSettings(_services.Profiles.First, f => f.ShowSettingsPage());
            }
        }
    }

    private void ExitApp()
    {
        _isExiting = true;
        foreach (TrayFlyoutWindow flyout in _flyouts.Values.ToList())
        {
            flyout.CloseWindow();
        }

        _icons?.Dispose();
        _icons = null;
        _hotkeyRegistrar?.Dispose();
        _hotkeyRegistrar = null;
        _showWait?.Unregister(null);
        _showEvent?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        Exit();
    }

    private static void LogCrash(Exception? ex)
    {
        try
        {
            string path = Path.Combine(Path.GetTempPath(), "TrayFolder-crash.log");
            File.AppendAllText(path, $"[{DateTime.Now:O}] {ex}{Environment.NewLine}");
        }
        catch
        {
            // Never throw from the crash logger.
        }
    }
}
