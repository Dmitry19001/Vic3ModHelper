using System.Buffers.Binary;
using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class FfmpegFactAttribute : FactAttribute
{
    public FfmpegFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("VIC3_TEST_FFMPEG_DIRECTORY")))
            Skip = "Set VIC3_TEST_FFMPEG_DIRECTORY to a directory with ffmpeg, ffprobe and libvorbis support.";
    }
}

public sealed class MediaConversionTests
{
    internal static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
    internal static string FfmpegDirectory => Environment.GetEnvironmentVariable("VIC3_TEST_FFMPEG_DIRECTORY")!;

    [Fact]
    public async Task ExportsPngAndJpegToLegacyBgraDdsWithoutFfmpeg()
    {
        using var temp = new TemporaryDirectory();
        var mod = new Mod("Test Radio", "Test", "1.0");
        MusicAlbum png = MusicAlbumEditor.CreateAlbum(mod, "PNG album");
        png.CoverImagePath = Fixture("cover-alpha.png");
        png.AddSong(new Song(new LocalizableTextEntry("track"), TemporaryDirectory.TestAudioPath, 1));
        MusicAlbum jpeg = MusicAlbumEditor.CreateAlbum(mod, "JPEG album");
        jpeg.CoverImagePath = Fixture("cover.jpg");
        string destination = temp.GetPath("export");
        var updates = new List<ExportMediaProgress>();
        await new ModExporter().ExportAsync(mod, destination, ffmpegDirectory: temp.GetPath("absent-ffmpeg"),
            progress: new InlineProgress(updates.Add));

        Mod imported = new ModImporter().Import(destination).Project;
        Assert.Equal(2, imported.MusicAlbums.Count);
        string pngPath = imported.MusicAlbums[0].CoverImagePath;
        string jpegPath = imported.MusicAlbums[1].CoverImagePath;
        AssertLegacyDds(pngPath, 3, 2);
        AssertLegacyDds(jpegPath, 160, 90);
        DdsCoverPixels pixels = DdsCoverDecoder.Read(pngPath);
        Assert.Equal(new byte[] { 0, 0, 255, 255, 0, 255, 0, 128, 255, 0, 0, 255,
            255, 255, 255, 255, 0, 0, 0, 0, 0, 255, 255, 64 }, pixels.Bgra);
        DdsCoverPixels jpegPixels = DdsCoverDecoder.Read(jpegPath);
        Assert.Equal(160 * 90 * 4, jpegPixels.Bgra.Length);
        Assert.All(jpegPixels.Bgra.Where((_, index) => index % 4 == 3), alpha => Assert.Equal(255, alpha));
        Assert.Equal(File.ReadAllBytes(TemporaryDirectory.TestAudioPath), File.ReadAllBytes(imported.MusicAlbums[0].Songs[0].OriginalPath!));
        Assert.Equal(new[] { ExportFileAction.Copy, ExportFileAction.ConvertCover, ExportFileAction.ConvertCover }, updates.Select(update => update.Action));
        Assert.Equal(new[] { 1, 2, 3 }, updates.Select(update => update.CompletedFiles));
        Assert.All(updates, update => Assert.Equal(3, update.TotalFiles));
        Assert.Equal(Fixture("cover-alpha.png"), png.CoverImagePath);
    }

    [FfmpegFact]
    public async Task Mp3ConvertsToActualVorbisAndPreservesSharedDefinition()
    {
        using var temp = new TemporaryDirectory();
        string mp3 = temp.GetPath("Новая запись.MP3");
        File.Copy(Fixture("silence.mp3"), mp3);
        byte[] sourceBytes = File.ReadAllBytes(mp3);
        var mod = new Mod("Test Radio", "Test", "1.0");
        MusicAlbum first = MusicAlbumEditor.CreateAlbum(mod, "First album");
        MusicAlbum second = MusicAlbumEditor.CreateAlbum(mod, "Second album");
        Song song = Assert.Single(MusicTrackEditor.ImportTracks(mod, first, [mp3]).Tracks);
        song.PauseFactor = 42;
        song.CanBeInterrupted = true;
        song.TriggerPrioOverride = true;
        song.Mood = false;
        second.AddSong(song);
        string destination = temp.GetPath("export");
        FfmpegInstallation installation = await FfmpegTools.FindAsync(FfmpegDirectory);
        Assert.True(File.Exists(installation.FfmpegPath));
        Assert.True(File.Exists(installation.FfprobePath));
        var updates = new List<ExportMediaProgress>();
        await new ModExporter().ExportAsync(mod, destination, ffmpegDirectory: FfmpegDirectory, progress: new InlineProgress(updates.Add));
        Assert.Equal(ExportFileAction.ConvertAudio, Assert.Single(updates).Action);
        ModImportResult result = new ModImporter().Import(destination);
        Assert.Empty(result.Warnings);
        Song converted = Assert.Single(result.Project.MusicAlbums[0].Songs);
        Assert.Same(converted, Assert.Single(result.Project.MusicAlbums[1].Songs));
        Assert.Equal(song.Id, converted.Id);
        Assert.Equal(song.MusicPath, converted.MusicPath);
        Assert.Equal(song.Title!.ToStringByLanguage("English"), converted.Title!.ToStringByLanguage("English"));
        Assert.Equal(42, converted.PauseFactor);
        Assert.True(converted.CanBeInterrupted);
        Assert.True(converted.TriggerPrioOverride);
        Assert.False(converted.Mood);
        using var vorbis = new NVorbis.VorbisReader(converted.OriginalPath!);
        Assert.InRange(vorbis.TotalTime.TotalSeconds, 2.0, 2.4);
        Assert.Equal(sourceBytes, File.ReadAllBytes(mp3));
    }

    [Fact]
    public async Task MissingConfiguredFfmpegFailsBeforeCreatingOutput()
    {
        using var temp = new TemporaryDirectory();
        var mod = new Mod("Test Radio", "Test", "1.0");
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(mod, "Album");
        album.AddSong(new Song(new LocalizableTextEntry("track"), Fixture("silence.mp3"), 2));
        string missingDirectory = temp.GetPath("absent-ffmpeg");
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ModExporter().ExportAsync(mod, temp.GetPath("export"), missingDirectory));
        Assert.Contains(missingDirectory, error.Message);
        Assert.Contains("libvorbis", error.Message);
        Assert.Empty(Directory.GetFileSystemEntries(temp.Root));
    }

    [Fact]
    public async Task CorruptCoverLeavesNoPartialExportAndRetrySucceeds()
    {
        using var temp = new TemporaryDirectory();
        var mod = new Mod("Test Radio", "Test", "1.0");
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(mod, "Album");
        album.CoverImagePath = temp.WriteText("corrupt.png", "Not a PNG");
        album.AddSong(new Song(new LocalizableTextEntry("track"), TemporaryDirectory.TestAudioPath, 1));
        string destination = temp.GetPath("export");
        IOException error = await Assert.ThrowsAsync<IOException>(() => new ModExporter().ExportAsync(mod, destination));
        Assert.Contains("corrupt.png", error.Message);
        Assert.Contains("Album.dds", error.Message);
        Assert.Equal([album.CoverImagePath], Directory.GetFileSystemEntries(temp.Root));
        album.CoverImagePath = Fixture("cover.png");
        await new ModExporter().ExportAsync(mod, destination);
        AssertLegacyDds(new ModImporter().Import(destination).Project.MusicAlbums[0].CoverImagePath, 160, 90);
    }

    [FfmpegFact]
    public async Task CorruptMp3ReportsFfmpegFailureAndLeavesNoPartialExport()
    {
        using var temp = new TemporaryDirectory();
        var mod = new Mod("Test Radio", "Test", "1.0");
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(mod, "Album");
        string invalid = temp.WriteText("corrupt.mp3", "Not an MP3");
        album.AddSong(new Song(new LocalizableTextEntry("track"), invalid, 2));
        IOException error = await Assert.ThrowsAsync<IOException>(() => new ModExporter().ExportAsync(mod, temp.GetPath("export"), FfmpegDirectory));
        Assert.Contains("corrupt.mp3", error.Message);
        Assert.Contains("exit code", error.Message);
        Assert.Equal([invalid], Directory.GetFileSystemEntries(temp.Root));
    }

    [Fact]
    public async Task CancellationAfterCoverConversionRemovesStagingAndAllowsRetry()
    {
        using var temp = new TemporaryDirectory();
        using var cancellation = new CancellationTokenSource();
        var mod = new Mod("Test Radio", "Test", "1.0");
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(mod, "Album");
        album.CoverImagePath = Fixture("cover.png");
        string destination = temp.GetPath("export");
        var progress = new InlineProgress(update =>
        {
            Assert.Equal(ExportFileAction.ConvertCover, update.Action);
            cancellation.Cancel();
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ModExporter().ExportAsync(mod, destination,
            progress: progress, cancellationToken: cancellation.Token));
        Assert.Empty(Directory.GetFileSystemEntries(temp.Root));
        await new ModExporter().ExportAsync(mod, destination);
        Assert.True(Directory.Exists(destination));
    }

    internal static void AssertLegacyDds(string path, int width, int height)
    {
        byte[] data = File.ReadAllBytes(path);
        uint Read(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4));
        Assert.True(data.AsSpan(0, 4).SequenceEqual("DDS "u8));
        Assert.Equal((uint)width, Read(16));
        Assert.Equal((uint)height, Read(12));
        Assert.Equal(0u, Read(84)); // No FourCC or DX10 extension.
        Assert.Equal(32u, Read(88));
        Assert.Equal(0x00ff0000u, Read(92));
        Assert.Equal(0x0000ff00u, Read(96));
        Assert.Equal(0x000000ffu, Read(100));
        Assert.Equal(0xff000000u, Read(104));
        Assert.InRange(Read(28), 0u, 1u);
        Assert.Equal(128 + width * height * 4, data.Length);
    }

    private sealed class InlineProgress(Action<ExportMediaProgress> onProgress) : IProgress<ExportMediaProgress>
    {
        public void Report(ExportMediaProgress value) => onProgress(value);
    }
}
