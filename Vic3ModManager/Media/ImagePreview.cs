using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Vic3ModManager.Essentials;

namespace Vic3ModManager.Media;

internal sealed record ImagePreview(string Path, Bitmap Image, PixelSize OriginalSize, DateTime LastWriteTimeUtc, long Length) : IDisposable
{
    public static ImagePreview Load(FileInfo file)
    {
        if (!file.Exists) throw new FileNotFoundException("The image no longer exists.", file.FullName);
        string extension = file.Extension.ToLowerInvariant();
        if (extension is ".png" or ".jpg" or ".jpeg")
        {
            using var codec = SkiaSharp.SKCodec.Create(file.FullName) ?? throw new InvalidDataException("Invalid cover image.");
            var size = new PixelSize(codec.Info.Width, codec.Info.Height);
            if (size.Width <= 0 || size.Height <= 0 || (long)size.Width * size.Height > 64L * 1024 * 1024)
                throw new InvalidDataException("Image exceeds the preview limit of 64 megapixels.");
            using var stream = file.OpenRead();
            Bitmap decoded = Math.Max(size.Width, size.Height) <= 480 ? new Bitmap(stream) :
                size.Width >= size.Height ? Bitmap.DecodeToWidth(stream, 480) : Bitmap.DecodeToHeight(stream, 480);
            return new(file.FullName, decoded, size, file.LastWriteTimeUtc, file.Length);
        }
        if (extension != ".dds") throw new NotSupportedException("Select a PNG, JPEG or DDS image.");
        using var source = ReadDds(file.FullName);
        PixelSize original = source.PixelSize;
        double scale = Math.Min(1, 480.0 / Math.Max(original.Width, original.Height));
        var previewSize = new PixelSize(Math.Max(1, (int)Math.Round(original.Width * scale)),
            Math.Max(1, (int)Math.Round(original.Height * scale)));
        return new(file.FullName, source.CreateScaledBitmap(previewSize), original, file.LastWriteTimeUtc, file.Length);
    }

    public bool Matches(FileInfo file) => Path == file.FullName && file.Exists &&
        file.Length == Length && file.LastWriteTimeUtc == LastWriteTimeUtc;

    private static Bitmap ReadDds(string path)
    {
        DdsCoverPixels decoded = DdsCoverDecoder.Read(path, 16 * 1024 * 1024);
        GCHandle handle = GCHandle.Alloc(decoded.Bgra, GCHandleType.Pinned);
        try
        {
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Unpremul, handle.AddrOfPinnedObject(),
                new PixelSize(decoded.Width, decoded.Height), new Vector(96, 96), decoded.Width * 4);
        }
        finally
        {
            handle.Free();
        }
    }

    public void Dispose() => Image.Dispose();
}
