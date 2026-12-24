using TrayFolder.Core;

namespace TrayFolder.Tests;

[TestClass]
public sealed class IconGlyphsTests
{
    private const uint Solid = 0xFF000000;

    [TestMethod]
    public void Presets_IdsAndSymbols_AreUnique()
    {
        Assert.AreEqual(IconGlyphs.Presets.Count, IconGlyphs.Presets.Select(g => g.Id).Distinct().Count());
        Assert.AreEqual(IconGlyphs.Presets.Count, IconGlyphs.Presets.Select(g => g.Symbol).Distinct().Count());
    }

    [TestMethod]
    public void Find_Preset_ReturnsIt() => Assert.AreEqual('\uE722', IconGlyphs.Find("camera")!.Symbol);

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("no such shape")]
    public void Find_AppFolderOrUnknown_ReturnsNull(string? id) => Assert.IsNull(IconGlyphs.Find(id));

    [TestMethod]
    public void ToPixels_SmallerThanTheIcon_IsCentered()
    {
        // Two pixels wide, one high; the last two bytes of the row are padding.
        byte[] coverage = [64, 64, 9, 9];

        uint[] pixels = IconGlyphs.ToPixels(coverage, width: 2, height: 1, size: 4);

        CollectionAssert.AreEqual(new uint[]
        {
            0, 0, 0, 0,
            0, Solid, Solid, 0,
            0, 0, 0, 0,
            0, 0, 0, 0,
        }, pixels);
    }

    [TestMethod]
    public void ToPixels_PartlyCoveredPixel_IsPartlyTransparent()
    {
        uint[] pixels = IconGlyphs.ToPixels([32, 0, 0, 0], width: 1, height: 1, size: 1);

        Assert.AreEqual(0x7F000000u, pixels.Single());
    }

    [TestMethod]
    public void ToPixels_LargerThanTheIcon_CutsOffTheEdges()
    {
        byte[] coverage =
        [
            0, 0, 0, 0,
            0, 64, 0, 0,
            0, 0, 0, 0,
        ];

        uint[] pixels = IconGlyphs.ToPixels(coverage, width: 3, height: 3, size: 1);

        Assert.AreEqual(Solid, pixels.Single());
    }
}
