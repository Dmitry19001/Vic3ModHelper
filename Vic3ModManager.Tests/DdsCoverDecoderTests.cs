using System.Buffers.Binary;
using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class DdsCoverDecoderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rgb24PreservesColorAndRowsWithPaddedDecoderStride(bool paddedFile)
    {
        using var temp = new TemporaryDirectory();
        byte[] source = [0, 0, 255, 0, 255, 0, 255, 0, 0,
            255, 255, 255, 0, 0, 0, 0, 255, 255];
        string path = WriteDds(temp, 3, 2, 24, 0, source);
        if (paddedFile)
        {
            byte[] data = File.ReadAllBytes(path);
            Array.Resize(ref data, 128 + 24);
            source.AsSpan(9, 9).CopyTo(data.AsSpan(140));
            data.AsSpan(137, 3).Fill(17);
            data.AsSpan(149, 3).Fill(17);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20, 4), 12);
            File.WriteAllBytes(path, data);
        }
        DdsCoverPixels image = DdsCoverDecoder.Read(path);
        Assert.Equal(3, image.Width);
        Assert.Equal(2, image.Height);
        Assert.Equal(new byte[] { 0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255,
            255, 255, 255, 255, 0, 0, 0, 255, 0, 255, 255, 255 }, image.Bgra);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Rgb32RespectsAlphaMask(bool hasAlpha)
    {
        using var temp = new TemporaryDirectory();
        byte[] source = [20, 40, 200, 64, 190, 25, 10, 0];
        DdsCoverPixels image = DdsCoverDecoder.Read(WriteDds(temp, 2, 1, 32, hasAlpha ? 0xff000000u : 0u, source));
        Assert.Equal(new byte[] { 20, 40, 200, hasAlpha ? (byte)64 : (byte)255,
            190, 25, 10, hasAlpha ? (byte)0 : (byte)255 }, image.Bgra);
    }

    [Fact]
    public void Dxt1DecompressesColorBlock()
    {
        using var temp = new TemporaryDirectory();
        byte[] source = [0x00, 0xf8, 0x00, 0x00, 0, 0, 0, 0];
        string path = WriteDds(temp, 4, 4, 0, 0, source, compressed: true);
        DdsCoverPixels image = DdsCoverDecoder.Read(path);
        Assert.Equal(4, image.Width);
        Assert.Equal(4, image.Height);
        Assert.Equal(Enumerable.Repeat(new byte[] { 0, 0, 255, 255 }, 16).SelectMany(pixel => pixel), image.Bgra);
    }

    [Fact]
    public void Rgb565ExpandsPackedColorChannels()
    {
        using var temp = new TemporaryDirectory();
        string path = WriteDds(temp, 3, 1, 16, 0, [0x00, 0xf8, 0xe0, 0x07, 0x1f, 0x00]);
        byte[] data = File.ReadAllBytes(path);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(92, 4), 0xf800);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(96, 4), 0x07e0);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(100, 4), 0x001f);
        File.WriteAllBytes(path, data);
        DdsCoverPixels image = DdsCoverDecoder.Read(path);
        Assert.Equal(new byte[] { 0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255 }, image.Bgra);
    }

    [Theory]
    [InlineData(87, 64)] // B8G8R8A8_UNORM
    [InlineData(88, 255)] // B8G8R8X8_UNORM
    public void Dx10BgraAndBgrxRespectAlpha(uint format, byte expectedAlpha)
    {
        using var temp = new TemporaryDirectory();
        string path = WriteDds(temp, 1, 1, 32, 0, [20, 40, 200, 64]);
        byte[] original = File.ReadAllBytes(path);
        var data = new byte[original.Length + 20];
        original.AsSpan(0, 128).CopyTo(data);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(80, 4), 4);
        "DX10"u8.CopyTo(data.AsSpan(84));
        data.AsSpan(88, 20).Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(128, 4), format);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(132, 4), 3); // Texture2D
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(140, 4), 1); // Array size
        original.AsSpan(128).CopyTo(data.AsSpan(148));
        File.WriteAllBytes(path, data);
        DdsCoverPixels image = DdsCoverDecoder.Read(path);
        Assert.Equal(new byte[] { 20, 40, 200, expectedAlpha }, image.Bgra);
    }

    [Fact]
    public void RejectsTruncatedImageData()
    {
        using var temp = new TemporaryDirectory();
        string path = WriteDds(temp, 3, 2, 24, 0, [0, 1, 2]);
        Assert.ThrowsAny<Exception>(() => DdsCoverDecoder.Read(path));
    }

    private static string WriteDds(TemporaryDirectory temp, int width, int height, int bits, uint alphaMask,
        byte[] pixels, bool compressed = false)
    {
        var data = new byte[128 + pixels.Length];
        "DDS "u8.CopyTo(data);
        void Write(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset, 4), value);
        Write(4, 124);
        Write(8, compressed ? 0x81007u : 0x100fu);
        Write(12, (uint)height);
        Write(16, (uint)width);
        Write(20, compressed ? (uint)pixels.Length : (uint)(width * bits / 8));
        Write(76, 32);
        Write(80, compressed ? 4u : alphaMask == 0 ? 0x40u : 0x41u);
        if (compressed) "DXT1"u8.CopyTo(data.AsSpan(84));
        Write(88, (uint)bits);
        Write(92, 0x00ff0000);
        Write(96, 0x0000ff00);
        Write(100, 0x000000ff);
        Write(104, alphaMask);
        Write(108, 0x1000);
        pixels.CopyTo(data, 128);
        return temp.WriteBytes("cover.dds", data);
    }
}
