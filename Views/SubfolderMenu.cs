using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.ApplicationModel.Resources;
using System.Globalization;
using TrayFolder.Core;
using TrayFolder.ViewModels;
using DispatcherQueuePriority = Microsoft.UI.Dispatching.DispatcherQueuePriority;

namespace TrayFolder.Views;

/// <summary>
/// A folder's contents as a menu beside its row, with a submenu for each folder in it. Every level is
/// read when it opens: submenus have no event for that, but the "Loading…" line they start with is
/// loaded at that moment, however the submenu was opened.
/// </summary>
internal sealed class SubfolderMenu(FolderViewModel viewModel)
{
    // Most folders read faster than this, so their menu opens complete.
    private static readonly TimeSpan LoadingDelay = TimeSpan.FromMilliseconds(200);

    private readonly ResourceLoader _text = new();

    public async Task ShowAsync(string path, FrameworkElement row)
    {
        MenuFlyout menu = new() { Placement = FlyoutPlacementMode.LeftEdgeAlignedTop };
        MenuFlyoutItem loading = Line("FolderMenuLoading");
        menu.Items.Add(loading);

        Task fill = FillAsync(menu.Items, path, loading);
        await Task.WhenAny(fill, Task.Delay(LoadingDelay));

        // The flyout may have been hidden, or the list refreshed, in the meantime.
        if (viewModel.IsVisible && row.IsLoaded)
        {
            menu.ShowAt(row);
        }

        await fill;
    }

    private async Task FillAsync(IList<MenuFlyoutItemBase> items, string path, MenuFlyoutItem loading)
    {
        FolderMenu? menu;
        try
        {
            menu = await viewModel.ReadMenuAsync(path);
        }
        catch (OperationCanceledException)
        {
            return; // hidden, and the menu with it
        }

        items.Clear();
        foreach (FolderMenuEntry entry in menu?.Entries ?? [])
        {
            items.Add(entry.IsFolder ? Folder(entry) : File(entry));
        }

        if (menu is null || items.Count == 0)
        {
            MenuFlyoutItem reason = Line(menu is null ? "FolderUnreadable" : "FolderEmpty");
            reason.AllowFocusWhenDisabled = true; // so that a screen reader says it
            items.Add(reason);
        }
        else if (menu.IsCutShort)
        {
            MenuFlyoutItem all = new()
            {
                Text = string.Format(CultureInfo.CurrentCulture, _text.GetString("FolderMenuShowAll"), menu.Total),
                Command = viewModel.ShowFolderCommand,
                CommandParameter = path,
            };
            AutomationProperties.SetAutomationId(all, "FolderMenuShowAll");
            items.Add(new MenuFlyoutSeparator());
            items.Add(all);
        }

        items[0].Loaded += FirstLine_Loaded;
    }

    /// <summary>
    /// A menu that opened on "Loading…" has the focus itself, because that line can't take it. Pass it on
    /// to the first real line, or the arrow keys would do nothing.
    /// </summary>
    private static void FirstLine_Loaded(object sender, RoutedEventArgs e)
    {
        MenuFlyoutItemBase first = (MenuFlyoutItemBase)sender;
        first.Loaded -= FirstLine_Loaded;
        first.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (IsMenuFocused(first))
            {
                // Programmatic shows the focus rectangle only when the keyboard was used last.
                first.Focus(FocusState.Programmatic);
            }
        });
    }

    private MenuFlyoutItem File(FolderMenuEntry entry) => Named(entry, new MenuFlyoutItem
    {
        Text = entry.Label,
        Icon = new FontIcon { Glyph = entry.Glyph },
        Command = viewModel.OpenPathCommand,
        CommandParameter = entry.Path,
    });

    private MenuFlyoutSubItem Folder(FolderMenuEntry entry)
    {
        MenuFlyoutSubItem item = Named(entry, new MenuFlyoutSubItem { Text = entry.Label, Icon = new FontIcon { Glyph = entry.Glyph } });
        MenuFlyoutItem loading = Line("FolderMenuLoading");
        loading.Loaded += Opened;
        item.Items.Add(loading);
        return item;

        void Opened(object sender, RoutedEventArgs e)
        {
            loading.Loaded -= Opened;
            _ = FillAsync(item.Items, entry.Path, loading);
        }
    }

    /// <summary>Gives a line with a shortened label its full name, for the pointer and for screen readers.</summary>
    private static T Named<T>(FolderMenuEntry entry, T item) where T : MenuFlyoutItemBase
    {
        if (entry.Label != entry.Name)
        {
            ToolTipService.SetToolTip(item, entry.Name);
            AutomationProperties.SetName(item, entry.Name);
        }

        return item;
    }

    private MenuFlyoutItem Line(string key) => new() { Text = _text.GetString(key), IsEnabled = false };

    /// <summary>Whether the focus is on the menu that shows <paramref name="line"/>, rather than on one of its lines.</summary>
    private static bool IsMenuFocused(MenuFlyoutItemBase line)
    {
        if (!line.IsLoaded || line.XamlRoot is not { } root)
        {
            return false;
        }

        object? focused = FocusManager.GetFocusedElement(root);
        for (DependencyObject? parent = VisualTreeHelper.GetParent(line); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (ReferenceEquals(parent, focused))
            {
                return true;
            }
        }

        return false;
    }
}
