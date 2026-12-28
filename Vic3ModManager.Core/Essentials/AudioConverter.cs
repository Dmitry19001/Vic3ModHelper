using System.Globalization;

namespace Vic3ModManager.Essentials;

internal static class AudioConverter
{
    public const decimal DefaultQuality = 9m;
    public const decimal DefaultGainDb = -2m;

    public static async Task ConvertToVorbisAsync(FfmpegInstallation installation, string source, string destination,
        decimal quality, decimal gainDb, CancellationToken cancellationToken)
    {
        var arguments = new List<string>
        {
            "-hide_banner", "-nostdin", "-loglevel", "error", "-xerror", "-protocol_whitelist", "file", "-i", source,
            "-map", "0:a:0", "-vn", "-sn", "-dn", "-map_metadata", "-1", "-map_metadata:s:a", "-1", "-map_chapters", "-1"
        };
        // A fixed gain reduction leaves the source's dynamic range and frequency balance intact.
        if (gainDb != 0)
            arguments.AddRange(["-af", $"volume={gainDb.ToString(CultureInfo.InvariantCulture)}dB"]);
        arguments.AddRange(["-c:a", "libvorbis", "-q:a", quality.ToString(CultureInfo.InvariantCulture), "-f", "ogg", "-n", destination]);
        await FfmpegTools.RunAsync(installation.FfmpegPath, arguments,
            $"Converting '{Path.GetFileName(source)}' to Vorbis", cancellationToken).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();
        // A successful exit must produce an actual Vorbis stream, not just an Ogg container.
        using var vorbis = new NVorbis.VorbisReader(destination);
        if (vorbis.TotalTime <= TimeSpan.Zero) throw new InvalidDataException("FFmpeg produced an empty Vorbis stream.");
    }
}
