using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vic3ModManager.Audio;

// Each file stores the payload digest followed by UTF-8 JSON. Damaged entries are cache misses.
// Use separate identities for FFmpeg levels and the game's optional decoder.
internal sealed class MeasurementCache(string directory)
{
    private const int MaxEntrySize = 8 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    public async Task<T> GetAsync<T>(string identity, Func<Task<T>> measure, CancellationToken token) where T : class
    {
        token.ThrowIfCancellationRequested();
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        string path = Path.Combine(directory, key + ".levels");
        try
        {
            if (new FileInfo(path) is { Exists: true, Length: > 32 and <= MaxEntrySize })
            {
                byte[] entry = await File.ReadAllBytesAsync(path, token).ConfigureAwait(false);
                if (entry.Length > 32 && SHA256.HashData(entry.AsSpan(32)).AsSpan().SequenceEqual(entry.AsSpan(0, 32)) &&
                    JsonSerializer.Deserialize<T>(entry.AsSpan(32), Options) is { } result)
                    return result;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }

        T measured = await measure().ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(measured, Options);
        if (payload.Length + 32 > MaxEntrySize) return measured;
        string temporary = Path.Combine(directory, $"{Guid.NewGuid():N}.part");
        try
        {
            Directory.CreateDirectory(directory);
            try
            {
                await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, true))
                {
                    await stream.WriteAsync(SHA256.HashData(payload), token).ConfigureAwait(false);
                    await stream.WriteAsync(payload, token).ConfigureAwait(false);
                }
                token.ThrowIfCancellationRequested();
                File.Move(temporary, path, true);
            }
            finally { File.Delete(temporary); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return measured;
    }
}
