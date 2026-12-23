using System.Buffers.Binary;
using TrayFolder.Core;

namespace TrayFolder.Tests;

[TestClass]
public sealed class IcoEncoderTests
{
    [TestMethod]
    public void Encode_TwoByTwo_WritesTheRowsBottomUp()
    {
        byte[] ico = IcoEncoder.Encode([0x11111111, 0x22222222, 0x33333333, 0x44444444], 2);

        const int HeaderSize = 40;
        const int MaskSize = 2 * 4; // one padded row per line
        ReadOnlySpan<byte> image = ico.AsSpan(IcoEncoder.ImageOffset);
        Assert.AreEqual(IcoEncoder.ImageOffset + HeaderSize + (4 * 4) + MaskSize, ico.Length);
        Assert.AreEqual(4, BinaryPrimitives.ReadInt32LittleEndian(image[8..]), "The height counts the mask as well.");
        Assert.AreEqual(0x33333333u, BinaryPrimitives.ReadUInt32LittleEndian(image[HeaderSize..]));
        Assert.AreEqual(0x11111111u, BinaryPrimitives.ReadUInt32LittleEndian(image[(HeaderSize + 8)..]));
    }

    [TestMethod]
    public void Encode_WrongPixelCount_Throws() =>
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IcoEncoder.Encode(new uint[3], 2));
}
