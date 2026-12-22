using System.Diagnostics;
using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class LinuxFactAttribute : FactAttribute
{
    public LinuxFactAttribute()
    {
        if (!OperatingSystem.IsLinux()) Skip = "The process fixture uses a POSIX shell.";
    }
}

public sealed class FfmpegProcessTests
{
    [LinuxFact]
    public async Task DiscoveryRejectsAnFfmpegWithoutLibvorbis()
    {
        using var temp = new TemporaryDirectory();
        string directory = temp.GetPath("tools");
        Directory.CreateDirectory(directory);
        WriteExecutable(Path.Combine(directory, "ffmpeg"), "#!/bin/sh\nprintf ' A..... vorbis native\\n'\n");
        WriteExecutable(Path.Combine(directory, "ffprobe"), "#!/bin/sh\nexit 0\n");
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => FfmpegTools.FindAsync(directory));
        Assert.Contains("does not provide the libvorbis audio encoder", error.Message);
    }

    [LinuxFact]
    public async Task CancellationTerminatesRunningConverterAndDiscardsStaging()
    {
        using var temp = new TemporaryDirectory();
        using var cancellation = new CancellationTokenSource();
        string directory = temp.GetPath("tools with spaces");
        Directory.CreateDirectory(directory);
        WriteExecutable(Path.Combine(directory, "ffmpeg"), """
            #!/bin/sh
            if [ "$2" = "-encoders" ]; then
                printf ' A..... libvorbis supported\n'
                exit 0
            fi
            printf '%s\n' "$$" > "$(dirname "$0")/started"
            sleep 60
            """);
        WriteExecutable(Path.Combine(directory, "ffprobe"), "#!/bin/sh\nexit 0\n");
        var mod = new Mod("Test Radio", "Test", "1.0");
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(mod, "Album");
        album.AddSong(new Song(new LocalizableTextEntry("track"), MediaConversionTests.Fixture("silence.mp3"), 2));
        string destination = temp.GetPath("export");
        Task export = new ModExporter().ExportAsync(mod, destination, ffmpegDirectory: directory, cancellationToken: cancellation.Token);
        string marker = Path.Combine(directory, "started");
        try
        {
            for (int attempt = 0; attempt < 100 && !File.Exists(marker) && !export.IsCompleted; attempt++) await Task.Delay(50);
            Assert.True(File.Exists(marker), "Converter process did not start.");
            int pid = int.Parse(File.ReadAllText(marker));
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => export.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.False(Directory.Exists(destination));
            Assert.Empty(Directory.GetDirectories(temp.Root, ".vic3-export-*"));
            Assert.Throws<ArgumentException>(() => Process.GetProcessById(pid));
        }
        finally
        {
            cancellation.Cancel();
            try { await export.WaitAsync(TimeSpan.FromSeconds(5)); }
            catch (OperationCanceledException) { }
        }
    }

    private static void WriteExecutable(string path, string script)
    {
        File.WriteAllText(path, script);
        if (OperatingSystem.IsLinux())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
