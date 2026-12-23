using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using TrayFolder.Core;

namespace TrayFolder.Views;

/// <summary>Functions for x:Bind. A plain bool needs none of these: x:Bind converts bool to Visibility itself.</summary>
public static class UiBindings
{
    public static Visibility Hidden(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static bool Not(bool value) => !value;

    public static Thickness RowPadding(ItemLayout layout) => new(0, layout.RowPadding, 0, layout.RowPadding);

    /// <param name="color">0xAARRGGBB.</param>
    public static Windows.UI.Color Color(uint color) =>
        Windows.UI.Color.FromArgb((byte)(color >> 24), (byte)(color >> 16), (byte)(color >> 8), (byte)color);

    /// <param name="color">0xAARRGGBB.</param>
    public static Brush Brush(uint color) => new SolidColorBrush(Color(color));

    /// <summary>Whether a radio menu item's value is the option's current one.</summary>
    public static bool Is(object current, object value) => Equals(current, value);

    public static bool Contains(List<FileKind> kinds, FileKind kind) => kinds.Contains(kind);
}
