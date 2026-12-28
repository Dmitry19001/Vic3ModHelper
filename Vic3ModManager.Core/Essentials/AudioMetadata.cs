using System.Globalization;
using System.Text.Json;

namespace Vic3ModManager.Essentials;

public static class AudioMetadata
{
    // Hints only. Export always classifies each distinct input again.
    private sealed record Probe(long Bytes, DateTime Modified, bool Vorbis, int Seconds);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Probe> Probes =
        new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    public static bool RequiresConversion(string? filePath, bool verify = false)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return false;
        if (!IsOggExtension(filePath)) return true;
        // Missing OGG files are reported by the normal source validation at export.
        return File.Exists(filePath) && !TryReadVorbisDuration(filePath, out _, verify);
    }

    public static int ReadDuration(string filePath, string? ffmpegDirectory = null, CancellationToken cancellationToken = default) =>
        ReadDuration(filePath, new Lazy<FfmpegInstallation>(() =>
            FfmpegTools.FindAsync(ffmpegDirectory, cancellationToken).GetAwaiter().GetResult()), cancellationToken);

    internal static int ReadDuration(string filePath, Lazy<FfmpegInstallation> ffmpeg, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (IsOggExtension(filePath) && TryReadVorbisDuration(filePath, out int duration)) return duration;

        // Preserve the lightweight, FFmpeg-free import path for ordinary MP3 files.
        if (Path.GetExtension(filePath).Equals(".mp3", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using TagLib.File file = TagLib.File.Create(filePath);
                if (file.Properties.MediaTypes.HasFlag(TagLib.MediaTypes.Audio) && file.Properties.Duration > TimeSpan.Zero)
                    return ToSeconds(file.Properties.Duration.TotalSeconds);
            }
            catch (Exception exception) when (exception is TagLib.CorruptFileException or TagLib.UnsupportedFormatException or
                IOException or ArgumentException or NotSupportedException or InvalidDataException)
            {
                // FFprobe can recognize other containers even when the file extension is misleading.
            }
        }

        string output = FfmpegTools.RunAsync(ffmpeg.Value.FfprobePath,
            ["-v", "error", "-protocol_whitelist", "file", "-select_streams", "a:0", "-show_entries",
                "stream=codec_name,sample_rate,channels,duration:stream_tags=DURATION:format=duration", "-of", "json", filePath],
            Tr("ReadingSource", Path.GetFileName(filePath)), cancellationToken).GetAwaiter().GetResult();
        using JsonDocument document = JsonDocument.Parse(output);
        JsonElement root = document.RootElement;
        if (!root.TryGetProperty("streams", out JsonElement streams) || streams.GetArrayLength() == 0)
            throw new InvalidDataException(Tr("NoAudioStream"));
        JsonElement stream = streams[0];
        if (!stream.TryGetProperty("codec_name", out JsonElement codec) || string.IsNullOrWhiteSpace(codec.GetString()) || codec.GetString() == "unknown")
            throw new InvalidDataException(Tr("UnknownCodec"));
        if (!stream.TryGetProperty("channels", out JsonElement channels) || !channels.TryGetInt32(out int channelCount) || channelCount <= 0 ||
            !stream.TryGetProperty("sample_rate", out JsonElement sampleRate) || !int.TryParse(sampleRate.GetString(), out int rate) || rate <= 0)
            throw new InvalidDataException(Tr("UnreadableAudio"));

        if (TryReadDuration(stream, out duration)) return duration;
        if (stream.TryGetProperty("tags", out JsonElement tags) && tags.TryGetProperty("DURATION", out JsonElement audioDuration) &&
            TimeSpan.TryParse(audioDuration.GetString(), CultureInfo.InvariantCulture, out TimeSpan time) && time > TimeSpan.Zero)
            return ToSeconds(time.TotalSeconds);
        if (root.TryGetProperty("format", out JsonElement format) && TryReadDuration(format, out duration)) return duration;
        // Some streamed or raw formats supply no duration until decoding the entire file.
        return 0;
    }

    private static bool IsOggExtension(string filePath) => Path.GetExtension(filePath).ToLowerInvariant() is ".ogg" or ".oga";

    private static bool TryReadVorbisDuration(string filePath, out int duration, bool verify = false)
    {
        var file = new FileInfo(filePath);
        duration = 0;
        if (!file.Exists) return false;
        long bytes = file.Length;
        var modified = file.LastWriteTimeUtc;
        if (!verify && Probes.TryGetValue(file.FullName, out var cached) &&
            cached.Bytes == bytes && cached.Modified == modified)
        {
            duration = cached.Seconds;
            return cached.Vorbis;
        }
        bool vorbis = ProbeVorbis(filePath, out duration);
        if (Probes.Count >= 8192) Probes.Clear();
        Probes[file.FullName] = new(bytes, modified, vorbis, duration);
        return vorbis;
    }

    internal static TimeSpan ReadVorbisDuration(string filePath)
    {
        // Keep ownership even when NVorbis rejects a non-Vorbis stream during construction.
        using var stream = File.OpenRead(filePath);
        using var vorbis = new NVorbis.VorbisReader(stream, closeOnDispose: false);
        return vorbis.TotalTime;
    }

    private static bool ProbeVorbis(string filePath, out int duration)
    {
        try
        {
            double seconds = ReadVorbisDuration(filePath).TotalSeconds;
            if (seconds > 0)
            {
                duration = ToSeconds(seconds);
                return true;
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or
            NotSupportedException or InvalidOperationException or UnauthorizedAccessException or KeyNotFoundException)
        {
            // An Ogg container may contain Opus, FLAC or other non-Vorbis streams.
        }
        duration = 0;
        return false;
    }

    private static bool TryReadDuration(JsonElement element, out int duration)
    {
        if (element.TryGetProperty("duration", out JsonElement value) &&
            double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) && seconds > 0)
        {
            duration = ToSeconds(seconds);
            return true;
        }
        duration = 0;
        return false;
    }

    private static int ToSeconds(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0 || seconds > int.MaxValue)
            throw new InvalidDataException(Tr("InvalidDuration"));
        return (int)seconds;
    }
}
