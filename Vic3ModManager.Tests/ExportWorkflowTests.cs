using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class ExportWorkflowTests
{
    [Fact]
    public async Task SkippingMp3RemovesDefinitionsCategoryReferencesAndLocalization()
    {
        using var temp = new TemporaryDirectory();
        Mod mod = NewProject();
        MusicAlbum album = mod.MusicAlbums[0];
        var skipped = new Song(new LocalizableTextEntry("skipped_track"), temp.GetPath("missing.mp3"), 2)
        {
            Id = "skipped_definition", MusicPath = "music/album/skipped.ogg"
        };
        album.AddSong(skipped);
        MusicAlbum second = MusicAlbumEditor.CreateAlbum(mod, "Second album");
        second.AddSong(skipped);
        second.CoverImagePath = MediaConversionTests.Fixture("cover.png");
        string destination = temp.GetPath("export");
        ModExportResult result = await new ModExporter().ExportAsync(mod, destination, ffmpegDirectory: temp.GetPath("missing-ffmpeg"),
            options: new ModExportOptions(SkipMp3Conversion: true, RequireTracks: true));
        Assert.Equal(2, result.Albums);
        Assert.Equal(1, result.Tracks);
        Assert.Equal(2, result.SkippedTracks);
        Assert.Equal(0, result.ConvertedAudioFiles);
        Assert.Equal(1, result.ConvertedCovers);
        Assert.False(File.Exists(Path.Combine(destination, "music", "album", "skipped.ogg")));
        ModImportResult imported = new ModImporter().Import(destination);
        Assert.Empty(imported.Warnings);
        Assert.Single(imported.Project.MusicAlbums[0].Songs);
        Assert.Empty(imported.Project.MusicAlbums[1].Songs);
        Assert.DoesNotContain(LocalizationEditor.GetRows(imported.Project), row => row.Key == "skipped_track");
        Assert.Equal(2, album.Songs.Count);
        Assert.Single(second.Songs);
    }

    [Fact]
    public async Task EmptyExportAndAllSkippedTracksAreReportedBeforeStaging()
    {
        using var temp = new TemporaryDirectory();
        var mod = new Mod("Radio", "Test", "1.0");
        var exporter = new ModExporter();
        string destination = temp.GetPath("export");
        InvalidDataException empty = await Assert.ThrowsAsync<InvalidDataException>(() => exporter.ExportAsync(mod, destination,
            options: new ModExportOptions(RequireTracks: true)));
        Assert.Contains("at least one audio track", empty.Message);
        MusicAlbumEditor.CreateAlbum(mod, "Album").AddSong(new Song(new LocalizableTextEntry("song"), temp.GetPath("missing.mp3"), 2));
        InvalidDataException skipped = await Assert.ThrowsAsync<InvalidDataException>(() => exporter.ExportAsync(mod, destination,
            options: new ModExportOptions(SkipMp3Conversion: true, RequireTracks: true)));
        Assert.Contains("No tracks remain", skipped.Message);
        Assert.Empty(Directory.GetFileSystemEntries(temp.Root));
    }

    [Fact]
    public async Task RepeatExportReplacesTheFolderAndRemovesObsoleteMediaAndLanguages()
    {
        using var temp = new TemporaryDirectory();
        Mod mod = NewProject();
        MusicAlbum album = mod.MusicAlbums[0];
        album.AddSong(new Song(new LocalizableTextEntry("obsolete"), TemporaryDirectory.TestAudioPath, 1));
        album.CoverImagePath = MediaConversionTests.Fixture("cover.dds");
        LocalizationEditor.AddLanguage(mod, "French");
        string destination = temp.GetPath("export");
        var exporter = new ModExporter();
        await exporter.ExportAsync(mod, destination);
        string oldFile = Path.Combine(destination, "music", album.Title.Key, "obsolete.ogg");
        Assert.True(File.Exists(oldFile));
        Assert.True(Directory.Exists(Path.Combine(destination, "localization", "french")));
        string previousMarker = Path.Combine(destination, "old-export.txt");
        File.WriteAllText(previousMarker, "previous attempt");
        album.Songs.RemoveAt(1);
        album.CoverImagePath = string.Empty;
        LocalizationEditor.DeleteLanguage(mod, "French");
        ModExportResult result = await exporter.ExportAsync(mod, destination, options: new ModExportOptions(ReplaceExisting: true));
        Assert.Equal(1, result.Tracks);
        Assert.Null(result.RetainedBackupDirectory);
        Assert.False(File.Exists(oldFile));
        Assert.False(File.Exists(previousMarker));
        Assert.False(Directory.Exists(Path.Combine(destination, "localization", "french")));
        Assert.False(Directory.Exists(Path.Combine(destination, "gfx")));
        Assert.Empty(Directory.GetDirectories(temp.Root, ".vic3-*"));
        Assert.Empty(new ModImporter().Import(destination).Warnings);
    }

    [Fact]
    public async Task CanceledAndFailedReplacementsPreservePreviousExportAndPermitRetry()
    {
        using var temp = new TemporaryDirectory();
        Mod mod = NewProject();
        string destination = temp.GetPath("export");
        var exporter = new ModExporter();
        await exporter.ExportAsync(mod, destination);
        string marker = Path.Combine(destination, "keep-until-published.txt");
        File.WriteAllText(marker, "Keep me");
        using var cancellation = new CancellationTokenSource();
        var progress = new InlineProgress<ExportStageProgress>(update =>
        {
            if (update.Message.StartsWith("Prepared ", StringComparison.Ordinal)) cancellation.Cancel();
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => exporter.ExportAsync(mod, destination,
            cancellationToken: cancellation.Token, options: new ModExportOptions(ReplaceExisting: true), stageProgress: progress));
        Assert.Equal("Keep me", File.ReadAllText(marker));
        Assert.Empty(Directory.GetDirectories(temp.Root, ".vic3-*"));
        mod.MusicAlbums[0].CoverImagePath = temp.WriteText("corrupt.png", "bad image");
        await Assert.ThrowsAsync<IOException>(() => exporter.ExportAsync(mod, destination, options: new ModExportOptions(ReplaceExisting: true)));
        Assert.Equal("Keep me", File.ReadAllText(marker));
        Assert.Empty(Directory.GetDirectories(temp.Root, ".vic3-*"));
        mod.MusicAlbums[0].CoverImagePath = MediaConversionTests.Fixture("cover.png");
        await exporter.ExportAsync(mod, destination, options: new ModExportOptions(ReplaceExisting: true));
        Assert.False(File.Exists(marker));
        Assert.Empty(Directory.GetDirectories(temp.Root, ".vic3-*"));
    }

    [Fact]
    public async Task InvalidGameReadyMediaAndGeneratedFileCollisionsFailBeforeStaging()
    {
        using var source = new TemporaryDirectory();
        using var output = new TemporaryDirectory();
        Mod mod = NewProject();
        string destination = output.GetPath("export");
        var exporter = new ModExporter();
        string validAudio = mod.MusicAlbums[0].Songs[0].OriginalPath!;
        mod.MusicAlbums[0].Songs[0].OriginalPath = source.WriteText("corrupt.ogg", "bad audio");
        InvalidDataException audio = await Assert.ThrowsAsync<InvalidDataException>(() => exporter.ExportAsync(mod, destination));
        Assert.Contains("Invalid OGG Vorbis audio", audio.Message);
        mod.MusicAlbums[0].Songs[0].OriginalPath = validAudio;
        mod.MusicAlbums[0].CoverImagePath = source.WriteBytes("corrupt.dds", [1, 2, 3]);
        InvalidDataException cover = await Assert.ThrowsAsync<InvalidDataException>(() => exporter.ExportAsync(mod, destination));
        Assert.Contains("Invalid DDS cover", cover.Message);
        mod.MusicAlbums[0].CoverImagePath = string.Empty;
        mod.SourceModDirectory = source.Root;
        source.WriteText("music/Radio_music.txt", "would overwrite generated script");
        mod.AdditionalFiles.Add("music/Radio_music.txt");
        InvalidDataException collision = await Assert.ThrowsAsync<InvalidDataException>(() => exporter.ExportAsync(mod, destination));
        Assert.Contains("Multiple output entries", collision.Message);
        Assert.Empty(Directory.GetFileSystemEntries(output.Root));
    }

    [Fact]
    public void DestinationProtectionRefusesOverlapWithSourceModAndMedia()
    {
        using var temp = new TemporaryDirectory();
        Mod mod = NewProject();
        string source = temp.GetPath("source");
        Directory.CreateDirectory(source);
        mod.SourceModDirectory = source;
        foreach (string destination in new[] { source, Path.Combine(source, "export"), temp.Root })
            Assert.Contains("overlaps", Assert.Throws<IOException>(() => ExportDestination.Validate(mod, destination, replaceExisting: true)).Message);
        mod.SourceModDirectory = null;
        mod.MusicAlbums[0].Songs[0].OriginalPath = temp.CopyAudio("existing/track.ogg");
        Assert.Contains("contains project source media", Assert.Throws<IOException>(() =>
            ExportDestination.Validate(mod, temp.GetPath("existing"), replaceExisting: true)).Message);
        Assert.True(File.Exists(mod.MusicAlbums[0].Songs[0].OriginalPath));
    }

    [LinuxFact]
    public void DestinationProtectionResolvesSymlinkedAncestors()
    {
        using var temp = new TemporaryDirectory();
        Mod mod = NewProject();
        string source = temp.GetPath("source");
        Directory.CreateDirectory(source);
        mod.SourceModDirectory = source;
        string link = temp.GetPath("link");
        Directory.CreateSymbolicLink(link, source);
        Assert.Contains("overlaps", Assert.Throws<IOException>(() =>
            ExportDestination.Validate(mod, Path.Combine(link, "nested"), replaceExisting: false)).Message);
    }

    [Fact]
    public async Task ProgressTracksSuccessfulStagesAndResultSignalsPublishedDirectory()
    {
        using var temp = new TemporaryDirectory();
        var updates = new List<ExportStageProgress>();
        Mod mod = NewProject();
        string destination = temp.GetPath("export");
        var reporter = new InlineProgress<ExportStageProgress>(update =>
        {
            Assert.False(Directory.Exists(destination));
            updates.Add(update);
        });
        ModExportResult result = await new ModExporter().ExportAsync(mod, destination, stageProgress: reporter);
        Assert.True(Directory.Exists(result.Destination));
        Assert.Contains(updates, update => update.Message == "Generated mod metadata.");
        Assert.Contains(updates, update => update.Message == "Generated music player categories.");
        Assert.Contains(updates, update => update.Message == "Generated localization files.");
        Assert.Equal(updates[^1].TotalSteps - 1, updates[^1].CompletedSteps);
        Assert.Equal(updates.Select(update => update.CompletedSteps).Order(), updates.Select(update => update.CompletedSteps));
        Assert.All(updates.Where(update => update.TotalSteps > 0), update => Assert.True(update.CompletedSteps < update.TotalSteps));
    }

    private static Mod NewProject()
    {
        var project = new Mod("Radio", "Test", "1.0");
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(project, "Album");
        album.AddSong(new Song(new LocalizableTextEntry("track"), TemporaryDirectory.TestAudioPath, 1));
        return project;
    }

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
