using TrayFolder.Core;

namespace TrayFolder.Tests;

[TestClass]
public sealed class IconColorsTests
{
    // Windows 11's taskbar colors, near enough: the real ones let a little of the desktop through.
    private const uint DarkTaskbar = 0xFF202020;
    private const uint LightTaskbar = 0xFFEEEEEE;

    // What WCAG asks of graphics that carry meaning.
    private const double MinimumContrast = 3;

    private static double Luminance(uint color)
    {
        static double Channel(uint value)
        {
            double c = (value & 0xFF) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(color >> 16)) + (0.7152 * Channel(color >> 8)) + (0.0722 * Channel(color));
    }

    private static double Contrast(uint a, uint b)
    {
        double first = Luminance(a);
        double second = Luminance(b);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    [TestMethod]
    public void Presets_EveryShade_StandsOutOnItsTaskbar()
    {
        foreach (IconColor color in IconColors.Presets)
        {
            Assert.IsTrue(Contrast(color.OnDark, DarkTaskbar) >= MinimumContrast, $"{color.Id} on a dark taskbar");
            Assert.IsTrue(Contrast(color.OnLight, LightTaskbar) >= MinimumContrast, $"{color.Id} on a light taskbar");
        }
    }

    [TestMethod]
    public void Presets_Ids_AreUnique() =>
        Assert.AreEqual(IconColors.Presets.Count, IconColors.Presets.Select(c => c.Id).Distinct().Count());

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("no such color")]
    [DataRow("#12345")]
    [DataRow("#GG0000")]
    public void Resolve_AutomaticOrUnreadable_SuitsTheTaskbar(string? color)
    {
        Assert.AreEqual(0xFFFFFFFF, IconColors.Resolve(color, lightTaskbar: false));
        Assert.AreEqual(0xFF000000, IconColors.Resolve(color, lightTaskbar: true));
    }

    [TestMethod]
    public void Resolve_Preset_UsesTheShadeForTheTaskbar()
    {
        IconColor blue = IconColors.Presets.Single(c => c.Id == "blue");

        Assert.AreEqual(blue.OnDark, IconColors.Resolve("blue", lightTaskbar: false));
        Assert.AreEqual(blue.OnLight, IconColors.Resolve("blue", lightTaskbar: true));
    }

    [TestMethod]
    public void Resolve_Custom_IsTheSameOnBothTaskbars()
    {
        string custom = IconColors.FormatCustom(0x12, 0xAB, 0x0F);

        Assert.AreEqual("#12AB0F", custom);
        Assert.AreEqual(0xFF12AB0F, IconColors.Resolve(custom, lightTaskbar: false));
        Assert.AreEqual(0xFF12AB0F, IconColors.Resolve(custom, lightTaskbar: true));
    }

    [TestMethod]
    public void Tint_KeepsTheAlpha()
    {
        uint[] pixels = [0x00FFFFFF, 0x80FFFFFF, 0xFFFFFFFF];

        IconColors.Tint(pixels, 0xFF0067C0);

        CollectionAssert.AreEqual(new uint[] { 0x000067C0, 0x800067C0, 0xFF0067C0 }, pixels);
    }
}
