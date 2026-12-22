using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using SkiaSharp;

namespace Vic3ModManager.Essentials;

internal static class CoverConverter
{
    public static async Task ConvertToDdsAsync(string source, string destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using FileStream input = File.OpenRead(source);
        using SKCodec codec = SKCodec.Create(input) ?? throw new InvalidDataException("Could not decode the cover image.");
        if (codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg))
            throw new InvalidDataException("A PNG or JPEG cover image is required.");

        using SKColorSpace colorSpace = SKColorSpace.CreateSrgb();
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul, colorSpace);
        if (info.Width <= 0 || info.Height <= 0) throw new InvalidDataException("Invalid cover image dimensions.");
        var pixels = new byte[checked(info.Width * info.Height * 4)];
        SKCodecResult result = codec.GetPixels(info, pixels);
        if (result != SKCodecResult.Success) throw new InvalidDataException($"Could not decode the complete cover image ({result}).");
        cancellationToken.ThrowIfCancellationRequested();

        // The existing RadioTapok covers use legacy ARGB8888 DDS surfaces with one top level.
        // Preserve the source size and alpha, using BGRA byte order and no generated mipmaps.
        var encoder = new BcEncoder(CompressionFormat.Bgra);
        encoder.OutputOptions.FileFormat = OutputFileFormat.Dds;
        encoder.OutputOptions.GenerateMipMaps = false;
        encoder.OutputOptions.DdsPreferDxt10Header = false;
        await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await encoder.EncodeToStreamAsync(pixels, info.Width, info.Height, PixelFormat.Bgra32, output, cancellationToken)
            .ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (output.Length <= 128) throw new InvalidDataException("The DDS encoder produced no image data.");
    }
}
