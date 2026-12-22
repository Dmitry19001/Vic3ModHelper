using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Vic3ModManager.Essentials;

namespace Vic3ModManager.Media;

internal sealed record AlbumCoverPreview(Bitmap Image, PixelSize OriginalSize, DateTime LastWriteTimeUtc, long Length) : IDisposable
{
    public static AlbumCoverPreview Load(FileInfo file)
    {
        if (!file.Exists) throw new FileNotFoundException("The cover image no longer exists.", file.FullName);
        string extension = file.Extension.ToLowerInvariant();
        using Bitmap source = extension switch
        {
            ".dds" => ReadDds(file.FullName),
            ".png" or ".jpg" or ".jpeg" => new Bitmap(file.FullName),
            _ => throw new NotSupportedException("Select a PNG, JPEG or DDS image.")
        };
        PixelSize size = source.PixelSize;
        if (size.Width <= 0 || size.Height <= 0) throw new InvalidDataException("Invalid cover image dimensions.");
        // Retain a small preview for each album while preserving the original dimensions and path.
        double scale = Math.Min(1, 480.0 / Math.Max(size.Width, size.Height));
        var previewSize = new PixelSize(Math.Max(1, (int)Math.Round(size.Width * scale)),
            Math.Max(1, (int)Math.Round(size.Height * scale)));
        return new AlbumCoverPreview(source.CreateScaledBitmap(previewSize), size, file.LastWriteTimeUtc, file.Length);
    }

    private static Bitmap ReadDds(string path)
    {
        DdsCoverPixels decoded = DdsCoverDecoder.Read(path);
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
