using TrayFolder.Core;

namespace TrayFolder.Tests;

[TestClass]
public sealed class ItemLayoutTests
{
    // The list's width inside the 400-wide flyout, and the gap a GridViewItem keeps to its right.
    private const double ListWidth = 380;
    private const double TileGap = 4;

    private static ItemLayout Layout(ViewMode view, IconSize size, bool details = true) =>
        ItemLayout.For(new FolderViewOptions { View = view, IconSize = size, ShowDetails = details });

    [TestMethod]
    [DataRow(IconSize.Small, 16u)]
    [DataRow(IconSize.Medium, 32u)]
    [DataRow(IconSize.Large, 48u)]
    public void For_List_IconAndThumbnailMatch(IconSize size, uint expected)
    {
        ItemLayout layout = Layout(ViewMode.List, size);

        Assert.AreEqual(expected, layout.ThumbnailSize);
        Assert.AreEqual((double)expected, layout.PictureSize);
    }

    [TestMethod]
    [DataRow(IconSize.Small, 4)]
    [DataRow(IconSize.Medium, 3)]
    [DataRow(IconSize.Large, 2)]
    public void For_Tiles_FitsThisManyAcross(IconSize size, int expected)
    {
        ItemLayout layout = Layout(ViewMode.Tiles, size);

        Assert.AreEqual(expected, (int)(ListWidth / (layout.TileWidth + TileGap)));
    }

    [TestMethod]
    public void For_MediumTiles_KeepsTheOriginalSize()
    {
        ItemLayout layout = Layout(ViewMode.Tiles, IconSize.Medium);

        Assert.AreEqual((112.0, 124.0, 80.0, 96u), (layout.TileWidth, layout.TileHeight, layout.PictureSize, layout.ThumbnailSize));
    }

    [TestMethod]
    public void For_WithoutDetails_TightensRows()
    {
        Assert.IsTrue(Layout(ViewMode.List, IconSize.Medium, details: false).RowPadding < Layout(ViewMode.List, IconSize.Medium).RowPadding);
        Assert.IsFalse(Layout(ViewMode.List, IconSize.Medium, details: false).ShowDetails);
    }
}
