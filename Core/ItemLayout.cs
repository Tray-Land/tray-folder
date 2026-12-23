namespace TrayFolder.Core;

/// <summary>
/// How big each row or tile and the parts inside it are, in layout pixels. The flyout is a fixed 400
/// wide, so tiles are sized to fit about 4, 3 or 2 across.
/// </summary>
/// <param name="PictureSize">A row's icon box, or the height of a tile's picture.</param>
/// <param name="GlyphSize">The symbol that stands in until a thumbnail loads.</param>
/// <param name="ThumbnailSize">What to ask the shell for.</param>
/// <param name="RowPadding">Space above and below a row.</param>
/// <param name="ShowDetails">Whether rows have their date and size line. Tiles never do.</param>
public sealed record ItemLayout(
    double PictureSize, double GlyphSize, uint ThumbnailSize, double RowPadding, double TileWidth, double TileHeight, bool ShowDetails)
{
    // A tile's padding, the gap under its picture, and two lines of caption text.
    private const double TileChrome = 44;

    public static ItemLayout Default { get; } = For(new FolderViewOptions());

    public static ItemLayout For(FolderViewOptions options) => options.View == ViewMode.Tiles
        ? options.IconSize switch
        {
            IconSize.Small => Tile(88, 48, 24, 48, options.ShowDetails),
            IconSize.Large => Tile(180, 144, 56, 168, options.ShowDetails),
            _ => Tile(112, 80, 36, 96, options.ShowDetails),
        }
        : options.IconSize switch
        {
            IconSize.Small => Row(16, 14, options.ShowDetails),
            IconSize.Large => Row(48, 30, options.ShowDetails),
            _ => Row(32, 20, options.ShowDetails),
        };

    private static ItemLayout Row(uint icon, double glyph, bool details) => new(icon, glyph, icon, details ? 6 : 3, 0, 0, details);

    private static ItemLayout Tile(double width, double picture, double glyph, uint thumbnail, bool details) =>
        new(picture, glyph, thumbnail, 0, width, picture + TileChrome, details);
}
