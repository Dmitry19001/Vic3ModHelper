using System.Buffers.Binary;
using Pfim;

namespace Vic3ModManager.Essentials;

public sealed record DdsCoverPixels(int Width, int Height, byte[] Bgra);

public static class DdsCoverDecoder
{
    public static DdsCoverPixels Read(string path, int maxPixels = int.MaxValue / 4)
    {
        using FileStream stream = File.OpenRead(path);
        var header = new DdsHeader(stream);
        if (header.Width == 0 || header.Height == 0 || (ulong)header.Width * header.Height > (ulong)Math.Clamp(maxPixels, 1, int.MaxValue / 4))
            throw new InvalidDataException("Invalid DDS image dimensions.");
        stream.Position = 0;
        using MemoryStream? packedRows = PrepareUncompressedSurface(stream, header, out bool forceOpaque);
        using Dds image = Dds.Create(packedRows ?? (Stream)stream, new PfimConfig());
        if (image.Compressed) image.Decompress();

        int bytesPerPixel = image.BitsPerPixel / 8;
        int rowBytes = checked(image.Width * bytesPerPixel);
        if (image.Stride < rowBytes || image.DataLen < (long)image.Stride * (image.Height - 1) + rowBytes)
            throw new InvalidDataException("Incomplete DDS pixel data.");

        var pixels = new byte[checked(image.Width * image.Height * 4)];
        bool opaque = forceOpaque || (image.Header.PixelFormat.FourCC == CompressionAlgorithm.None && image.Header.PixelFormat.ABitMask == 0);
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.Data.AsSpan(y * image.Stride, rowBytes);
            Span<byte> destination = pixels.AsSpan(y * image.Width * 4, image.Width * 4);
            for (int x = 0; x < image.Width; x++)
            {
                ReadOnlySpan<byte> source = row.Slice(x * bytesPerPixel, bytesPerPixel);
                Span<byte> pixel = destination.Slice(x * 4, 4);
                // Pfim emits BGR(A) bytes, even though its format names use RGB(A).
                switch (image.Format)
                {
                    case ImageFormat.Rgba32:
                        source.CopyTo(pixel);
                        if (opaque) pixel[3] = 255;
                        break;
                    case ImageFormat.Rgb24:
                        source.CopyTo(pixel);
                        pixel[3] = 255;
                        break;
                    case ImageFormat.Rgb8:
                        pixel[0] = pixel[1] = pixel[2] = source[0];
                        pixel[3] = 255;
                        break;
                    case ImageFormat.R5g6b5:
                    case ImageFormat.R5g5b5:
                    case ImageFormat.R5g5b5a1:
                        ushort packed = BinaryPrimitives.ReadUInt16LittleEndian(source);
                        bool sixGreenBits = image.Format == ImageFormat.R5g6b5;
                        pixel[0] = Expand(packed & 31, 31);
                        pixel[1] = Expand((packed >> 5) & (sixGreenBits ? 63 : 31), sixGreenBits ? 63 : 31);
                        pixel[2] = Expand((packed >> (sixGreenBits ? 11 : 10)) & 31, 31);
                        pixel[3] = image.Format == ImageFormat.R5g5b5a1 && (packed & 0x8000) == 0 ? (byte)0 : (byte)255;
                        break;
                    default:
                        throw new NotSupportedException($"DDS pixel format {image.Format} is unsupported.");
                }
            }
        }
        return new DdsCoverPixels(image.Width, image.Height, pixels);
    }

    private static MemoryStream? PrepareUncompressedSurface(FileStream stream, DdsHeader header, out bool forceOpaque)
    {
        forceOpaque = false;
        bool dx10 = header.PixelFormat.FourCC == CompressionAlgorithm.DX10;
        if (!dx10 && header.PixelFormat.FourCC != CompressionAlgorithm.None) return null;
        byte[] fileHeader = new byte[dx10 ? 148 : 128];
        stream.ReadExactly(fileHeader);
        uint bits = header.PixelFormat.RGBBitCount;
        if (dx10)
        {
            uint format = BinaryPrimitives.ReadUInt32LittleEndian(fileHeader.AsSpan(128, 4));
            // B8G8R8X8 variants have the same layout as B8G8R8A8, with an unused alpha byte.
            forceOpaque = format is 88 or 92 or 93;
            if (forceOpaque) BinaryPrimitives.WriteUInt32LittleEndian(fileHeader.AsSpan(128, 4), 87);
            bits = format is 28 or 29 or 87 or 88 or 90 or 91 or 92 or 93 ? 32u : 0u;
        }
        if (bits is not (8 or 16 or 24 or 32))
        {
            stream.Position = 0;
            return null;
        }
        int rowBytes = checked((int)(header.Width * (bits / 8)));
        // Pfim aligns decoded rows but expects tightly packed input. DDSD_PITCH indicates
        // that an uncompressed surface specifies its on-disk row size, including padding.
        bool hasPitch = (BinaryPrimitives.ReadUInt32LittleEndian(fileHeader.AsSpan(8, 4)) & 8) != 0;
        long pitch = hasPitch ? Math.Max(header.PitchOrLinearSize, (uint)rowBytes) : rowBytes;
        if (!forceOpaque && pitch == rowBytes)
        {
            stream.Position = 0;
            return null;
        }
        if (pitch * header.Height > stream.Length - fileHeader.Length)
            throw new InvalidDataException("Incomplete DDS pixel data.");
        BinaryPrimitives.WriteUInt32LittleEndian(fileHeader.AsSpan(20, 4), (uint)rowBytes);
        // The cover preview uses the top-level surface only, so subsequent mipmaps can be omitted.
        BinaryPrimitives.WriteUInt32LittleEndian(fileHeader.AsSpan(28, 4), 1);
        var packed = new MemoryStream(checked(fileHeader.Length + rowBytes * (int)header.Height));
        try
        {
            packed.Write(fileHeader);
            var row = new byte[rowBytes];
            for (int y = 0; y < header.Height; y++)
            {
                stream.ReadExactly(row);
                packed.Write(row);
                stream.Position += pitch - rowBytes;
            }
            packed.Position = 0;
            return packed;
        }
        catch
        {
            packed.Dispose();
            throw;
        }
    }

    private static byte Expand(int value, int maximum) => (byte)((value * 255 + maximum / 2) / maximum);
}
