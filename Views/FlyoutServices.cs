using TrayFolder.Core;

namespace TrayFolder.Views;

/// <summary>The app-lifetime services every flyout shares.</summary>
internal sealed record FlyoutServices(
    FolderProfileStore Profiles,
    Func<FolderProfile, IFolderRepository> Folders,
    IStartupService Startup,
    IHotkeyService Hotkeys,
    ITextProvider Text,
    IErrorReporter Errors);
