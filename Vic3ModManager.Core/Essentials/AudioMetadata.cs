namespace Vic3ModManager.Essentials;

public static class AudioMetadata
{
    public static int ReadDuration(string filePath)
    {
        if (Path.GetExtension(filePath).Equals(".ogg", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var vorbis = new NVorbis.VorbisReader(filePath);
                double seconds = vorbis.TotalTime.TotalSeconds;
                if (seconds < 0 || seconds > int.MaxValue) throw new InvalidDataException("Invalid Vorbis duration.");
                return (int)seconds;
            }
            catch (Exception exception) when (exception is InvalidDataException or ArgumentException or NotSupportedException)
            {
                // TagLib can identify Ogg containers that use a codec other than Vorbis.
            }
        }

        using TagLib.File file = TagLib.File.Create(filePath);
        return (int)file.Properties.Duration.TotalSeconds;
    }
}
