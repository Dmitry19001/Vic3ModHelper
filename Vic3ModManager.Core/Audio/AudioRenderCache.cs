using System.Security.Cryptography;
using System.Text;
using Vic3ModManager.Essentials;

namespace Vic3ModManager.Audio;

public sealed class AudioRenderCache(FfmpegInstallation tools, string? cacheDirectory = null)
{
    public string DirectoryPath { get; } = Path.Combine(cacheDirectory ?? ApplicationPaths.ForCurrentUser().CacheDirectory, "audio-v1");

    internal static async Task<string> HashAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false));
    }

    private async Task<string> KeyAsync(string source, AudioPlan plan, CancellationToken token)
    {
        string input = await HashAsync(source, token).ConfigureAwait(false);
        string encoder = await HashAsync(tools.FfmpegPath, token).ConfigureAwait(false);
        string key = FormattableString.Invariant($"vorbis-1|0:a:0|{input}|{encoder}|{plan.Quality:G29}|{plan.GainDb:G29}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    }

    public async Task<string?> FindAsync(string source, AudioPlan plan, CancellationToken token = default)
    {
        if (!plan.Convert) return source;
        if (!Directory.Exists(DirectoryPath)) return null;
        try
        {
            string key = await KeyAsync(source, plan, token).ConfigureAwait(false);
            return await FindVerifiedAsync(key, token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private async Task<string?> FindVerifiedAsync(string key, CancellationToken token)
    {
        foreach (string file in Directory.EnumerateFiles(DirectoryPath, key + ".*.ogg"))
        {
            string digest = await HashAsync(file, token).ConfigureAwait(false);
            if (Path.GetFileName(file) == $"{key}.{digest}.ogg") return file;
        }
        return null;
    }

    // Encode into staging even when cache storage is read-only or full. Never hard-link
    // an export to the cache, since editing an exported file must not affect previews.
    internal async Task<bool> ExportAsync(string source, AudioPlan plan, string destination, CancellationToken token)
    {
        string key = await KeyAsync(source, plan, token).ConfigureAwait(false);
        try
        {
            if (Directory.Exists(DirectoryPath) && await FindVerifiedAsync(key, token).ConfigureAwait(false) is { } hit)
            {
                await ModExporter.CopyFileAsync(hit, destination, token).ConfigureAwait(false);
                string digest = await HashAsync(destination, token).ConfigureAwait(false);
                if (Path.GetFileName(hit) == $"{key}.{digest}.ogg" &&
                    key == await KeyAsync(source, plan, token).ConfigureAwait(false)) return true;
                File.Delete(destination);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (File.Exists(destination)) File.Delete(destination);
        }

        await AudioConverter.ConvertToVorbisAsync(tools, source, destination, plan.Quality, plan.GainDb, token).ConfigureAwait(false);
        if (key != await KeyAsync(source, plan, token).ConfigureAwait(false))
            throw new IOException("The source or encoder changed during export. Export again.");

        string part = Path.Combine(DirectoryPath, $"{Guid.NewGuid():N}.part");
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            try
            {
                string digest = await HashAsync(destination, token).ConfigureAwait(false);
                await ModExporter.CopyFileAsync(destination, part, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                File.Move(part, Path.Combine(DirectoryPath, $"{key}.{digest}.ogg"), true);
            }
            finally { File.Delete(part); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return false;
    }

    public async Task<string> RenderAsync(string source, AudioPlan plan, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (!File.Exists(source)) throw new FileNotFoundException("The selected source file is missing.", source);
        if (!plan.Convert) return source;
        Directory.CreateDirectory(DirectoryPath);
        string key = await KeyAsync(source, plan, token).ConfigureAwait(false);
        string? existing = await FindVerifiedAsync(key, token).ConfigureAwait(false);
        if (existing is not null) return existing;
        string temporary = Path.Combine(DirectoryPath, $"{Guid.NewGuid():N}.part");
        try
        {
            await AudioConverter.ConvertToVorbisAsync(tools, source, temporary, plan.Quality, plan.GainDb, token).ConfigureAwait(false);
            if (key != await KeyAsync(source, plan, token).ConfigureAwait(false))
                throw new IOException("The source or encoder changed during rendering. Render again.");
            string digest = await HashAsync(temporary, token).ConfigureAwait(false);
            string output = Path.Combine(DirectoryPath, $"{key}.{digest}.ogg");
            token.ThrowIfCancellationRequested();
            File.Move(temporary, output, true);
            return output;
        }
        finally { File.Delete(temporary); }
    }

    // Only prune files owned by this cache, after the player releases its stream.
    public void Trim(long limit = 512L * 1024 * 1024)
    {
        if (!Directory.Exists(DirectoryPath)) return;
        try
        {
            long used = 0, levels = 0;
            foreach (var file in new DirectoryInfo(DirectoryPath).EnumerateFiles().OrderByDescending(f => f.LastWriteTimeUtc))
            {
                if (file.Extension == ".ogg" && file.Name.Length == 133 && file.Name[64] == '.' &&
                    file.Name[..64].All(Uri.IsHexDigit) && file.Name[65..129].All(Uri.IsHexDigit))
                {
                    if ((used += file.Length) > limit) file.Delete();
                }
                else if (file.Extension == ".levels" && file.Name.Length == 71 && file.Name[..64].All(Uri.IsHexDigit))
                {
                    if ((levels += file.Length) > Math.Min(limit, 64L * 1024 * 1024)) file.Delete();
                }
                else if (file.Extension is ".part" or ".wav" && Guid.TryParseExact(Path.GetFileNameWithoutExtension(file.Name), "N", out _) &&
                    file.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1))
                    file.Delete();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
