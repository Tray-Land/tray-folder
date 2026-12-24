using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.Storage.Pickers;
using System.Diagnostics;
using TrayFolder.Controls;
using TrayFolder.Core;
using TrayFolder.Services;
using TrayFolder.ViewModels;
using Windows.ApplicationModel;
using Windows.Graphics;
using Windows.UI.ViewManagement;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;
using WinRT.Interop;
using WinUIEx;

namespace TrayFolder.Views;

/// <summary>
/// Borderless, always-on-top popup shown against the tray icon, styled like the shell's own
/// flyouts. Slides and fades in, light-dismisses when focus leaves. Dismissing only hides it, so
/// reopening soon after is instant; after <see cref="CloseDelay"/> hidden it closes for real and
/// the next open builds a new window, so the idle app holds no XAML tree.
/// </summary>
public sealed partial class TrayFlyoutWindow : WindowEx, IFlyoutNavigation
{
    private const int PopupWidth = 400;
    private const int PopupHeight = 600;

    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_LAYERED = 0x00080000;

    // The backdrop paints behind the XAML content and ignores UIElement.Opacity, so the fade uses
    // per-window layered alpha driven by a frame timer, alongside a small slide.
    private const int ShowSlideDistance = 24;
    private const int HideSlideDistance = 12;
    private const double ShowDurationMs = 250;
    private const double HideDurationMs = 180;

    /// <summary>
    /// A tray click right after a light-dismiss is the same click that dismissed the popup (focus
    /// left to the taskbar); treat it as "close" instead of re-showing.
    /// </summary>
    private static readonly TimeSpan RecentDismissWindow = TimeSpan.FromMilliseconds(300);

    private static readonly TimeSpan CloseDelay = TimeSpan.FromMinutes(1);

    private readonly HWND _hwnd;
    private readonly FlyoutPage _page;

    private readonly FlyoutServices _services;
    private readonly Func<TrayIcon?> _trayIcon;
    private readonly ITextProvider _text;
    private readonly FileActions _files;
    private readonly FolderIcons _icons;
    private readonly ShellBackdrop _backdrop = new();
    private readonly UISettings _uiSettings = new();
    private readonly DispatcherQueueTimer _hideTimer;
    private readonly DispatcherQueueTimer _closeTimer;
    private readonly DispatcherQueueTimer _animationTimer;
    private readonly Stopwatch _animationClock = new();

    private SettingsPage? _settingsPage;
    private FolderSettingsPage? _folderSettingsPage;
    private DetailPage? _detailPage;
    private bool _isDragging;
    private bool _isConfirming;
    private int _keepOpenCount;
    private bool _isShowing;
    private bool _isPopupVisible;
    private bool _allowClose;
    private bool _isClosed;
    private DateTime _lastDismissedAtUtc = DateTime.MinValue;

    // Animation state: _baseX/_baseY is the resting position; the slide animates an offset below
    // it in physical pixels. _current* is where the last frame left off, so an animation that
    // interrupts another starts from there instead of snapping.
    private bool _isHiding;
    private int _baseX;
    private int _baseY;
    private int _fromOffset;
    private int _toOffset;
    private double _fromOpacity;
    private double _toOpacity;
    private double _durationMs = ShowDurationMs;
    private int _currentOffset;
    private double _currentOpacity;

    /// <param name="trayIcon">The folder's icon, which the flyout opens next to; null while it has none.</param>
    internal TrayFlyoutWindow(FolderProfile profile, FlyoutServices services, Func<TrayIcon?> trayIcon)
    {

        _services = services;
        _trayIcon = trayIcon;
        _text = services.Text;
        _files = new FileActions(() => PopupRoot.XamlRoot?.RasterizationScale ?? 1);
        InitializeComponent();
        _hwnd = (HWND)WindowNative.GetWindowHandle(this);
        _icons = new FolderIcons(() => PopupRoot.XamlRoot?.RasterizationScale ?? 1, () => _hwnd);
        FileTransfer transfer = new(() => _hwnd, _text);
        _page = new FlyoutPage(this, transfer, new FolderViewModel(
            services.Folders(profile), _files, new RecycleBinService(() => _hwnd), transfer, _files, new FolderWatcher(DispatcherQueue),
            this, _text, TimeProvider.System, services.Errors));
        PageHost.Content = _page;

        SystemBackdrop = _backdrop;
        ApplyShellTheme();
        _uiSettings.ColorValuesChanged += OnColorValuesChanged;

        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        ConfigureWindowChrome();

        Activated += OnWindowActivated;
        AppWindow.Closing += OnAppWindowClosing;

        _hideTimer = DispatcherQueue.CreateTimer();
        _hideTimer.Interval = TimeSpan.FromMilliseconds(150);
        _hideTimer.IsRepeating = false;
        _hideTimer.Tick += (_, _) => HideIfFocusLeftWindow();

        _closeTimer = DispatcherQueue.CreateTimer();
        _closeTimer.Interval = CloseDelay;
        _closeTimer.IsRepeating = false;
        _closeTimer.Tick += (_, _) => CloseIfStillHidden();

        _animationTimer = DispatcherQueue.CreateTimer();
        _animationTimer.Interval = TimeSpan.FromMilliseconds(15);
        _animationTimer.IsRepeating = true;
        _animationTimer.Tick += AnimationTimer_Tick;
    }

    public bool IsPopupVisible => _isPopupVisible;

    private IFlyoutPage? CurrentPage => PageHost.Content as IFlyoutPage;

    private bool IsShowingMain => ReferenceEquals(CurrentPage, _page);

    /// <summary>Shows the popup, or hides it if already visible (tray-icon click behavior).</summary>
    public void Toggle()
    {
        if (_isPopupVisible)
        {
            HidePopup();
            return;
        }

        if (DateTime.UtcNow - _lastDismissedAtUtc < RecentDismissWindow)
        {
            return;
        }

        ShowMainPage();
        ShowPopup();
    }

    public void ShowMainPage() => ShowPage(_page);

    public void ShowSettingsPage() =>
        ShowPage(_settingsPage ??= new SettingsPage(new SettingsViewModel(
            _services.Profiles, _services.Folders, _services.Startup, _services.Hotkeys, NameOfFolder, _icons, this, _text,
            _services.Errors, GetVersion())));

    public void ShowFolderSettingsPage(FolderProfile profile)
    {
        FolderSettingsPage? previous = _folderSettingsPage;
        _folderSettingsPage = new FolderSettingsPage(new FolderSettingsViewModel(profile, _services.Profiles, _services.Folders(profile),
            _services.Hotkeys, NameOfFolder, _icons, this, _text, _services.Errors));
        ShowPage(_folderSettingsPage);
        previous?.Dispose();
    }

    /// <summary>Previews a file inside the flyout; <paramref name="siblings"/> feeds previous/next.</summary>
    public void ShowDetailPage(FileItemViewModel item, IReadOnlyList<FileItemViewModel> siblings)
    {
        _detailPage ??= new DetailPage(this, _files, _text, _services.Errors);
        ShowPage(_detailPage);
        _ = _detailPage.ViewModel.ShowAsync(item, siblings);
    }

    /// <summary>A drag out of the flyout, or over it, is in progress: don't light-dismiss its source or target mid-drag.</summary>
    public void SetDragging(bool isDragging)
    {
        _isDragging = isDragging;
        if (!isDragging && _isPopupVisible)
        {
            // The drop target may have taken focus; dismiss then, as for any other click away.
            _hideTimer.Stop();
            _hideTimer.Start();
        }
    }

    /// <summary>
    /// Shows the folder picker over the flyout. The flyout stays open underneath (the picker takes
    /// focus, which would otherwise light-dismiss it) and gets focus back afterwards.
    /// </summary>
    public async Task<string?> PickFolderAsync(string startFolder, CancellationToken cancellationToken)
    {
        _keepOpenCount++;
        try
        {
            FolderPicker picker = new(AppWindow.Id)
            {
                CommitButtonText = _text.Get("ShowFolder"),
            };
            if (!string.IsNullOrEmpty(startFolder) && Directory.Exists(startFolder))
            {
                picker.SuggestedStartFolder = startFolder;
            }

            PickFolderResult? result = await picker.PickSingleFolderAsync().AsTask(cancellationToken);
            return string.IsNullOrEmpty(result?.Path) ? null : result.Path;
        }
        finally
        {
            _keepOpenCount--;
            if (_isPopupVisible)
            {
                Activate();
                PInvoke.SetForegroundWindow(_hwnd);
            }
        }
    }

    public async Task<bool> ConfirmAsync(ConfirmRequest request, CancellationToken cancellationToken)
    {
        // A ContentDialog can't be shown twice at once, and a second warning shouldn't stack on the first.
        if (_isConfirming || PopupRoot.XamlRoot is null)
        {
            return false;
        }

        _isConfirming = true;
        ContentDialog dialog = new()
        {
            XamlRoot = PopupRoot.XamlRoot,
            RequestedTheme = PopupRoot.RequestedTheme,
            Title = request.Title,
            Content = new TextBlock { Text = request.Message, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = request.ConfirmText,
            CloseButtonText = request.CancelText,
            DefaultButton = ContentDialogButton.Close,
        };
        using CancellationTokenRegistration hide = cancellationToken.Register(() => DispatcherQueue.TryEnqueue(dialog.Hide));
        try
        {
            return await dialog.ShowAsync() == ContentDialogResult.Primary && !cancellationToken.IsCancellationRequested;
        }
        finally
        {
            _isConfirming = false;
        }
    }

    public IDisposable KeepOpen()
    {
        _keepOpenCount++;
        return new KeepOpenScope(this);
    }

    private sealed class KeepOpenScope(TrayFlyoutWindow window) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            window._keepOpenCount--;
            if (window._isPopupVisible)
            {
                window.Activate();
                PInvoke.SetForegroundWindow(window._hwnd);
            }
        }
    }

    /// <summary>One level up: a folder's settings belong under all settings, and everything else under the list.</summary>
    private void GoBack()
    {
        if (CurrentPage is FolderSettingsPage)
        {
            ShowSettingsPage();
        }
        else
        {
            ShowMainPage();
        }
    }

    private void ShowPage(IFlyoutPage page)
    {
        if (!ReferenceEquals(CurrentPage, page))
        {
            CurrentPage?.OnHidden();
            PageHost.Content = page;

            // Decoded images, PDF pages and media players are the flyout's heaviest objects.
            if (!ReferenceEquals(page, _detailPage))
            {
                ReleaseDetailPage();
            }

            if (!ReferenceEquals(page, _folderSettingsPage))
            {
                ReleaseFolderSettingsPage();
            }
        }

        if (_isPopupVisible)
        {
            page.OnShown();
        }
    }

    private void ReleaseFolderSettingsPage()
    {
        _folderSettingsPage?.Dispose();
        _folderSettingsPage = null;
    }

    private void ReleaseDetailPage()
    {
        _detailPage?.Dispose();
        _detailPage = null;
    }

    public void ShowPopup()
    {
        // Position before showing so the window never flashes at a stale location.
        WindowPlacementService.PositionNearTray(this, PopupWidth, PopupHeight, _trayIcon());
        _baseX = AppWindow.Position.X;
        _baseY = AppWindow.Position.Y;

        _hideTimer.Stop();
        _closeTimer.Stop();
        _isShowing = true;
        _isPopupVisible = true;

        // Re-read here too: not every taskbar setting change raises ColorValuesChanged.
        ApplyShellTheme();
        PlayShowAnimation();

        this.Show();
        Activate();
        PInvoke.SetForegroundWindow(_hwnd);
        CurrentPage?.OnShown();
    }

    public void HidePopup()
    {
        _hideTimer.Stop();
        _isShowing = false;

        if (!_isPopupVisible)
        {
            return;
        }

        _isPopupVisible = false;
        _lastDismissedAtUtc = DateTime.UtcNow;
        CurrentPage?.OnHidden();
        PlayHideAnimation();

        _closeTimer.Stop();
        _closeTimer.Start();
    }

    /// <summary>
    /// Closes the window for real: stops its timers and unsubscribes from app-lifetime events so
    /// nothing keeps the window alive.
    /// </summary>
    public void CloseWindow()
    {
        if (_isClosed)
        {
            return;
        }

        _isClosed = true;
        _hideTimer.Stop();
        _closeTimer.Stop();
        _animationTimer.Stop();
        _page.Dispose();
        ReleaseDetailPage();
        ReleaseFolderSettingsPage();
        _settingsPage?.Dispose();
        _settingsPage = null;
        PageHost.Content = null;

        _uiSettings.ColorValuesChanged -= OnColorValuesChanged;
        Activated -= OnWindowActivated;
        AppWindow.Closing -= OnAppWindowClosing;

        _allowClose = true;
        Close();
    }

    private void CloseIfStillHidden()
    {
        if (!_isPopupVisible)
        {
            CloseWindow();
        }
    }

    private string NameOfFolder(uint id) =>
        _services.Profiles.Find(id) is { } profile ? _services.Folders(profile).Name : string.Empty;

    private string GetVersion()
    {
        try
        {
            PackageVersion version = Package.Current.Id.Version;
            return $"{App.DisplayName} {version.Major}.{version.Minor}.{version.Build}";
        }
        catch (InvalidOperationException)
        {
            return $"{App.DisplayName} {_text.Get("Unpackaged")}";
        }
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        // Alt+F4 hides like any other dismissal.
        if (!_allowClose)
        {
            args.Cancel = true;
            HidePopup();
        }
    }

    // Raised off the UI thread when the accent color or light/dark mode changes.
    private void OnColorValuesChanged(UISettings sender, object args) => DispatcherQueue.TryEnqueue(ApplyShellTheme);

    /// <summary>Matches the taskbar's mode and accent tint, like the shell's own flyouts.</summary>
    private void ApplyShellTheme()
    {
        bool isLight = SystemThemeService.IsLight;
        PopupRoot.RequestedTheme = isLight ? ElementTheme.Light : ElementTheme.Dark;
        _backdrop.Update(isLight, SystemThemeService.ShowsAccentColor ? _uiSettings.GetColorValue(UIColorType.AccentDark2) : null);
    }

    private void PlayShowAnimation()
    {
        _isHiding = false;
        _durationMs = ShowDurationMs;
        _fromOffset = ScaleForDpi(ShowSlideDistance);
        _toOffset = 0;
        _fromOpacity = 0;
        _toOpacity = 1;

        ApplyFrame(_fromOffset, 0);
        _animationClock.Restart();
        _animationTimer.Start();
    }

    private void PlayHideAnimation()
    {
        _isHiding = true;
        _durationMs = HideDurationMs;
        _fromOffset = _currentOffset;
        _toOffset = ScaleForDpi(HideSlideDistance);
        _fromOpacity = _currentOpacity;
        _toOpacity = 0;

        _animationClock.Restart();
        _animationTimer.Start();
    }

    private void AnimationTimer_Tick(DispatcherQueueTimer sender, object args)
    {
        double progress = Math.Min(1, _animationClock.Elapsed.TotalMilliseconds / _durationMs);

        // Cubic ease-out on the way in, ease-in on the way out; linear fade.
        double eased = _isHiding ? progress * progress * progress : 1 - Math.Pow(1 - progress, 3);
        int offset = _fromOffset + (int)Math.Round((_toOffset - _fromOffset) * eased);
        double opacity = _fromOpacity + ((_toOpacity - _fromOpacity) * progress);
        ApplyFrame(offset, opacity);

        if (progress < 1)
        {
            return;
        }

        _animationTimer.Stop();
        _animationClock.Reset();
        if (_isHiding)
        {
            this.Hide();
        }
    }

    private void ApplyFrame(int offset, double opacity)
    {
        _currentOffset = offset;
        _currentOpacity = opacity;

        byte alpha = (byte)Math.Clamp(Math.Round(opacity * 255), 0, 255);
        _ = PInvoke.SetLayeredWindowAttributes(_hwnd, new COLORREF(0), alpha, LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
        AppWindow.Move(new PointInt32(_baseX, _baseY + offset));
    }

    private int ScaleForDpi(int logical)
    {
        uint dpi = PInvoke.GetDpiForWindow(_hwnd);
        return (int)Math.Round(logical * (dpi == 0 ? 96 : dpi) / 96.0);
    }

    private void ConfigureWindowChrome()
    {
        OverlappedPresenter presenter = OverlappedPresenter.Create();
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsResizable = false;
        presenter.IsAlwaysOnTop = true;
        presenter.SetBorderAndTitleBar(true, false);
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;

        unsafe
        {
            DWM_WINDOW_CORNER_PREFERENCE corner = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;
            _ = PInvoke.DwmSetWindowAttribute(_hwnd, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corner, sizeof(DWM_WINDOW_CORNER_PREFERENCE));
        }

        // WS_EX_LAYERED enables the fade; WS_EX_TOOLWINDOW keeps it off the taskbar and Alt-Tab.
        int exStyle = PInvoke.GetWindowLong(_hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        _ = PInvoke.SetWindowLong(_hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, exStyle | WS_EX_LAYERED | WS_EX_TOOLWINDOW);
    }

    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != WindowActivationState.Deactivated)
        {
            _isShowing = false;
            _hideTimer.Stop();
            return;
        }

        if (_isShowing || !_isPopupVisible)
        {
            return;
        }

        // Debounce: focus bounces briefly while XAML popups (tooltips, menus, dropdowns) open.
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void HideIfFocusLeftWindow()
    {
        _hideTimer.Stop();
        if (!_isPopupVisible || ShouldRemainVisible(PInvoke.GetForegroundWindow()))
        {
            return;
        }

        if (IsMouseButtonDown())
        {
            // The press that took focus away may be the start of a drag onto the flyout. Look again until it's released.
            _hideTimer.Start();
            return;
        }

        HidePopup();
    }

    /// <summary>Either one: with the buttons swapped the right one drags, and Explorer can drag with both.</summary>
    private static bool IsMouseButtonDown() =>
        PInvoke.GetAsyncKeyState((int)VIRTUAL_KEY.VK_LBUTTON) < 0 || PInvoke.GetAsyncKeyState((int)VIRTUAL_KEY.VK_RBUTTON) < 0;

    private bool ShouldRemainVisible(HWND foreground)
    {
        if (_page.ViewModel.IsPinned || _isDragging || _keepOpenCount > 0)
        {
            return true;
        }

        if (foreground == HWND.Null)
        {
            return false;
        }

        if (foreground == _hwnd || PInvoke.GetAncestor(foreground, GET_ANCESTOR_FLAGS.GA_ROOT) == _hwnd)
        {
            return true;
        }

        // WinUI flyouts and ComboBox dropdowns open in their own popup HWNDs; classic menus use #32768.
        Span<char> buffer = stackalloc char[64];
        int length = PInvoke.GetClassName(foreground, buffer);
        if (length <= 0)
        {
            return false;
        }

        ReadOnlySpan<char> className = buffer[..length];
        return className.SequenceEqual("Xaml_WindowedPopupClass") || className.SequenceEqual("#32768");
    }

    private void Escape_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;

        // Escape steps back first: up one page, then a search to no search, then hide.
        if (!IsShowingMain)
        {
            GoBack();
        }
        else if (!_page.HandleEscape())
        {
            HidePopup();
        }
    }

    private void PopupRoot_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        // The mouse back button goes back, like in Explorer.
        if (!IsShowingMain && e.GetCurrentPoint(PopupRoot).Properties.IsXButton1Pressed)
        {
            e.Handled = true;
            GoBack();
        }
    }
}
