using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.ApplicationModel.Resources;
using TrayFolder.Core;
using TrayFolder.ViewModels;
using Windows.System;
using Windows.UI.Core;

namespace TrayFolder.Views;

/// <summary>A settings card that shows a global shortcut and records a new one from the keyboard.</summary>
public sealed partial class HotkeyRecorder : UserControl
{
    public HotkeyRecorder() => InitializeComponent();

    /// <summary>Set by the hosting page before it loads, and never changed after.</summary>
    public HotkeyRecorderViewModel? ViewModel
    {
        get;
        set
        {
            field = value;
            Bindings.Update();
        }
    }

    public string Header { get; set; } = string.Empty;

    private string ChangeName => $"{Header}: {new ResourceLoader().GetString("ChangeShortcut")}";

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private void HotkeyButton_Click(object sender, RoutedEventArgs e) => ViewModel?.StartCommand.Execute(null);

    private void HotkeyButton_LostFocus(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { IsRecording: true } recorder)
        {
            recorder.CancelCommand.Execute(null);
        }
    }

    // Raw input only a view can read: turn the pressed combination into a gesture for the ViewModel.
    private void HotkeyButton_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (ViewModel is not { IsRecording: true } recorder)
        {
            return;
        }

        e.Handled = true;
        switch (e.Key)
        {
            case VirtualKey.Shift or VirtualKey.Control or VirtualKey.Menu or VirtualKey.LeftWindows or
                VirtualKey.RightWindows or VirtualKey.LeftShift or VirtualKey.RightShift or VirtualKey.LeftControl or
                VirtualKey.RightControl or VirtualKey.LeftMenu or VirtualKey.RightMenu:
                return; // wait for the key that completes the shortcut

            case VirtualKey.Escape:
                recorder.CancelCommand.Execute(null);
                return;
        }

        HotkeyModifiers modifiers = HotkeyModifiers.None;
        if (IsDown(VirtualKey.Control)) { modifiers |= HotkeyModifiers.Control; }
        if (IsDown(VirtualKey.Menu)) { modifiers |= HotkeyModifiers.Alt; }
        if (IsDown(VirtualKey.Shift)) { modifiers |= HotkeyModifiers.Shift; }
        if (IsDown(VirtualKey.LeftWindows) || IsDown(VirtualKey.RightWindows)) { modifiers |= HotkeyModifiers.Windows; }

        recorder.Record(new HotkeyGesture(modifiers, (uint)e.Key));
    }
}
