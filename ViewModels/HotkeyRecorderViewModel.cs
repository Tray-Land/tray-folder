using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TrayFolder.Core;

namespace TrayFolder.ViewModels;

/// <summary>
/// Shows and changes one global shortcut: the app-wide one or a folder's own. The page that hosts it
/// calls <see cref="Refresh"/> when it shows and <see cref="CancelCommand"/> when it hides.
/// </summary>
/// <param name="nameOfFolder">What to call a folder that already has the shortcut the user pressed.</param>
public sealed partial class HotkeyRecorderViewModel(IHotkeyService hotkeys, uint owner, ITextProvider text,
    Func<uint, string> nameOfFolder) : ObservableObject
{
    private IDisposable? _suspension;

    private bool IsGlobal => owner == IHotkeyService.Global;

    [ObservableProperty]
    public partial string GestureText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Description { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    public partial bool IsRecording { get; private set; }

    /// <summary>Only the app-wide shortcut has a default to go back to.</summary>
    [ObservableProperty]
    public partial bool CanReset { get; private set; }

    [ObservableProperty]
    public partial bool CanTurnOff { get; private set; }

    public void Refresh() => Refresh(null);

    /// <summary>Applies a shortcut the view captured. One that can't be used is explained, not applied.</summary>
    public void Record(HotkeyGesture gesture)
    {
        if (gesture.IsValid)
        {
            Apply(gesture);
        }
        else
        {
            Refresh(text.Get("HotkeyInvalid"));
        }
    }

    [RelayCommand]
    private void Start()
    {
        // Windows would act on a shortcut that is already in use instead of letting the button see it.
        _suspension ??= hotkeys.Suspend();
        IsRecording = true;
        Description = text.Get("HotkeyRecording");
    }

    [RelayCommand(CanExecute = nameof(IsRecording))]
    private void Cancel()
    {
        StopRecording();
        Refresh();
    }

    [RelayCommand]
    private void Reset() => Apply(HotkeyGesture.Default);

    [RelayCommand]
    private void TurnOff() => Apply(null);

    private void Apply(HotkeyGesture? gesture)
    {
        StopRecording();
        HotkeyChange change = hotkeys.Set(owner, gesture);
        Refresh(change.Result switch
        {
            HotkeyResult.InUse => text.Format("HotkeyInUse", gesture),
            HotkeyResult.Taken when change.HeldBy == IHotkeyService.Global => text.Format("HotkeyTakenGlobal", gesture),
            HotkeyResult.Taken => text.Format("HotkeyTakenFolder", gesture, nameOfFolder(change.HeldBy!.Value)),
            _ => null,
        });
    }

    private void StopRecording()
    {
        IsRecording = false;
        _suspension?.Dispose();
        _suspension = null;
    }

    private void Refresh(string? message)
    {
        HotkeyGesture? gesture = hotkeys.GestureOf(owner);
        GestureText = gesture?.ToString() ?? text.Get(IsGlobal ? "HotkeyOff" : "HotkeyNone");
        CanReset = IsGlobal && gesture != HotkeyGesture.Default;
        CanTurnOff = gesture is not null;
        Description = message ?? (hotkeys.StatusOf(owner) switch
        {
            HotkeyResult.Registered => text.Format(IsGlobal ? "HotkeyReady" : "HotkeyFolderReady", GestureText),
            HotkeyResult.InUse => text.Format("HotkeyInUse", GestureText),
            _ => text.Get(IsGlobal ? "HotkeyOffDescription" : "HotkeyFolderOff"),
        });
    }
}
