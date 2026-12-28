using System.ComponentModel;
using System.Diagnostics;

namespace Vic3ModManager.Essentials;

public sealed record FfmpegInstallation(string FfmpegPath, string FfprobePath);

public static class FfmpegTools
{
    public static async Task<FfmpegInstallation> FindAsync(string? configuredDirectory = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string extension = OperatingSystem.IsWindows() ? ".exe" : string.Empty;
        bool configured = !string.IsNullOrWhiteSpace(configuredDirectory);
        var directories = new List<string>();
        var pathDirectories = new List<string>();
        if (configured)
        {
            string directory = Path.GetFullPath(configuredDirectory!.Trim());
            directories.Add(directory);
            directories.Add(Path.Combine(directory, "bin"));
        }
        else
        {
            foreach (string root in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            {
                directories.Add(Path.Combine(root, "ffmpeg"));
                directories.Add(Path.Combine(root, "ffmpeg", "bin"));
            }
            directories.Add(AppContext.BaseDirectory);
            foreach (string path in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator,
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string directory = path.Trim('"');
                if (Path.IsPathFullyQualified(directory)) pathDirectories.Add(directory);
            }
        }

        StringComparer comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var installations = directories.Concat(pathDirectories).Distinct(comparer).Select(directory =>
            new FfmpegInstallation(Path.Combine(directory, "ffmpeg" + extension), Path.Combine(directory, "ffprobe" + extension)))
            .Where(installation => File.Exists(installation.FfmpegPath) && File.Exists(installation.FfprobePath)).ToList();
        // PATH also permits the two executables to live in different directories.
        string? pathFfmpeg = pathDirectories.Select(directory => Path.Combine(directory, "ffmpeg" + extension)).FirstOrDefault(File.Exists);
        string? pathFfprobe = pathDirectories.Select(directory => Path.Combine(directory, "ffprobe" + extension)).FirstOrDefault(File.Exists);
        if (pathFfmpeg is not null && pathFfprobe is not null)
        {
            var installation = new FfmpegInstallation(pathFfmpeg, pathFfprobe);
            if (!installations.Contains(installation)) installations.Add(installation);
        }

        var failures = new List<string>();
        foreach (FfmpegInstallation installation in installations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                try
                {
                    await CheckAsync(installation, timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new IOException("Timed out checking FFmpeg and ffprobe.");
                }
                return installation;
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                failures.Add($"{installation.FfmpegPath}: {exception.Message}");
            }
        }

        string message = configured
            ? $"No usable FFmpeg installation was found in '{configuredDirectory}'."
            : "No usable FFmpeg installation was found beside the application, in its ffmpeg folders, or on PATH.";
        if (failures.Count > 0) message += "\n" + string.Join("\n", failures);
        throw new InvalidOperationException(message + " Install FFmpeg with libvorbis and ffprobe, or select its binary directory in Settings.");
    }

    private static async Task CheckAsync(FfmpegInstallation installation, CancellationToken cancellationToken)
    {
        string encoders = await RunAsync(installation.FfmpegPath, ["-hide_banner", "-encoders"],
            "Checking FFmpeg encoders", cancellationToken).ConfigureAwait(false);
        bool hasVorbis = encoders.Split('\n').Any(line =>
        {
            string[] columns = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            return columns.Length >= 2 && columns[0].StartsWith('A') && columns[1] == "libvorbis";
        });
        if (!hasVorbis) throw new InvalidOperationException("FFmpeg does not provide the libvorbis audio encoder.");
        await RunAsync(installation.FfprobePath, ["-version"], "Checking ffprobe", cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<string> RunAsync(string executable, IEnumerable<string> arguments, string operation,
        CancellationToken cancellationToken, Func<Stream, CancellationToken, Task>? readBinary = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string argument in arguments) startInfo.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start()) throw new IOException($"Could not start '{executable}'.");
        }
        catch (Win32Exception exception)
        {
            throw new IOException($"Could not run '{executable}': {exception.Message}", exception);
        }

        Task<string>? standardOutput = readBinary is null ? process.StandardOutput.ReadToEndAsync() : null;
        Task<string> standardError = process.StandardError.ReadToEndAsync();
        try
        {
            if (readBinary is not null)
                await readBinary(process.StandardOutput.BaseStream, cancellationToken).ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception exception) when ((exception is InvalidOperationException or Win32Exception) && process.HasExited) { }
            await process.WaitForExitAsync().ConfigureAwait(false);
            await standardError.ConfigureAwait(false);
            if (standardOutput is not null) await standardOutput.ConfigureAwait(false);
            throw;
        }

        string error = await standardError.ConfigureAwait(false);
        string output = standardOutput is null ? string.Empty : await standardOutput.ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (process.ExitCode != 0)
        {
            string details = string.IsNullOrWhiteSpace(error) ? output.Trim() : error.Trim();
            throw new IOException($"{operation} failed (exit code {process.ExitCode}).\n{details}");
        }
        return readBinary is null ? output : error;
    }
}
