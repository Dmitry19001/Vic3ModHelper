namespace Vic3ModManager.Essentials;

internal static class AudioConverter
{
    public static async Task ConvertToVorbisAsync(FfmpegInstallation installation, string source, string destination,
        CancellationToken cancellationToken)
    {
        await FfmpegTools.RunAsync(installation.FfmpegPath,
            ["-hide_banner", "-nostdin", "-loglevel", "error", "-xerror", "-i", source, "-map", "0:a:0",
                "-vn", "-sn", "-dn", "-map_metadata", "-1", "-map_metadata:s:a", "-1", "-map_chapters", "-1", "-c:a", "libvorbis",
                "-q:a", "5", "-f", "ogg", "-n", destination],
            $"Converting '{Path.GetFileName(source)}' to Vorbis", cancellationToken).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();
        // A successful exit must produce an actual Vorbis stream, not just an Ogg container.
        using var vorbis = new NVorbis.VorbisReader(destination);
        if (vorbis.TotalTime <= TimeSpan.Zero) throw new InvalidDataException("FFmpeg produced an empty Vorbis stream.");
    }
}
