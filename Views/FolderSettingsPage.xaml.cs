using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using TrayFolder.Core;
using TrayFolder.ViewModels;
using Windows.UI;

namespace TrayFolder.Views;

/// <summary>The settings of one folder and its tray icon.</summary>
public sealed partial class FolderSettingsPage : Page, IFlyoutPage
{
    public FolderSettingsPage(FolderSettingsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public FolderSettingsViewModel ViewModel { get; }

    public FolderViewOptions Options => ViewModel.Options;

    public void OnShown()
    {
        ViewModel.OnShown();
        BackButton.Focus(FocusState.Programmatic);
    }

    public void OnHidden() => ViewModel.OnHidden();

    public void Dispose()
    {
        // The switches bind to the folder's options, which outlive this page and would keep it in memory.
        Bindings.StopTracking();
        ViewModel.Dispose();
    }

    // Backspace and Alt+Left go back to all settings, unless the shortcut recorder is listening for keys.
    private void Back_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!ViewModel.Hotkey.IsRecording)
        {
            ViewModel.BackCommand.Execute(null);
            args.Handled = true;
        }
    }

    private void ColorFlyout_Opening(object sender, object e) => CustomColorPicker.Color = UiBindings.Color(ViewModel.CurrentColor);

    private void ColorFlyout_Closed(object sender, object e)
    {
        Color color = CustomColorPicker.Color;
        if (color != UiBindings.Color(ViewModel.CurrentColor))
        {
            ViewModel.SetCustomColor(color.R, color.G, color.B);
        }
    }
}
