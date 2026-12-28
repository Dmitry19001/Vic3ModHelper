using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using Vic3ModManager.Essentials;
using System.Text.Json;

namespace Vic3ModManager.Audio;

public sealed class FmodPreviewClient : IAsyncDisposable
{
    private readonly Process process;
    private readonly Task<string> errors;
    private readonly VictoriaGameInstallation installation;
    private readonly byte[] libraryHash;
    public string LibraryHash => Convert.ToHexString(libraryHash);
    private readonly SemaphoreSlim commands = new(1, 1);
    public FmodReply InitialStatus { get; private set; } = new(false, "Audio host not connected.");

    private FmodPreviewClient(Process process, VictoriaGameInstallation installation, byte[] libraryHash)
    {
        this.process = process;
        this.installation = installation;
        this.libraryHash = libraryHash;
        errors = process.StandardError.ReadToEndAsync();
        process.StandardInput.AutoFlush = true;
    }

    public static async Task<FmodPreviewClient> StartAsync(string gameRoot)
    {
        VictoriaGameInstallation installation = VictoriaGameDiscovery.Validate(gameRoot);
        byte[] libraryHash = GetLibraryHash(installation.FmodLibrary);
        string executable = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot locate the application executable.");
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location);
        start.ArgumentList.Add("--fmod-host");
        start.ArgumentList.Add(installation.RootDirectory);
        var client = new FmodPreviewClient(Process.Start(start) ?? throw new IOException("Could not start FMOD preview host."), installation, libraryHash);
        try
        {
            client.InitialStatus = await client.ReadReplyAsync().ConfigureAwait(false);
            return client;
        }
        catch
        {
            await client.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public bool IsRuntimeCurrent()
    {
        if (process.HasExited) return false;
        try
        {
            VictoriaGameInstallation current = VictoriaGameDiscovery.Validate(installation.RootDirectory);
            return current == installation && GetLibraryHash(current.FmodLibrary).SequenceEqual(libraryHash);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException) { return false; }
    }

    private static byte[] GetLibraryHash(string path)
    {
        using var stream = File.OpenRead(path);
        return SHA256.HashData(stream);
    }

    public async Task<FmodReply> SendAsync(FmodRequest request)
    {
        await commands.WaitAsync().ConfigureAwait(false);
        try
        {
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request)).ConfigureAwait(false);
            return await ReadReplyAsync().ConfigureAwait(false);
        }
        finally { commands.Release(); }
    }

    private async Task<FmodReply> ReadReplyAsync()
    {
        string? line;
        try { line = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false); }
        catch (TimeoutException)
        {
            // A late reply cannot safely be associated with the next request.
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            throw new IOException("The FMOD preview host timed out. Use Connect FMOD to retry.");
        }
        if (line is null)
        {
            string diagnostic = await errors.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            throw new IOException($"The FMOD preview host closed. {diagnostic}");
        }
        FmodReply reply = JsonSerializer.Deserialize<FmodReply>(line) ?? throw new IOException("Invalid response from FMOD preview host.");
        if (!reply.Success) throw new IOException(reply.Message ?? "FMOD preview failed.");
        return reply;
    }

    public async ValueTask DisposeAsync()
    {
        await commands.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!process.HasExited)
            {
                try { process.StandardInput.Close(); }
                catch (IOException) { }
                try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false); }
                catch (TimeoutException) { if (!process.HasExited) process.Kill(entireProcessTree: true); await process.WaitForExitAsync().ConfigureAwait(false); }
            }
        }
        finally { process.Dispose(); commands.Release(); }
    }
}
