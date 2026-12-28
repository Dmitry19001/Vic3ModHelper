using Vic3ModManager.Audio;
using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class Stage9Tests
{
    [Theory]
    [InlineData("6")]
    [InlineData("experimental")]
    public void UnsupportedSavesRemainUntouched(string version)
    {
        using var temp = new TemporaryDirectory();
        var store = new ProjectStore(temp.Root);
        string file = temp.WriteText("Future.json", $$"""
            {"Name":"Future","ModStructureIteration":"{{version}}","MusicAlbums":[],"FutureSetting":true}
            """);
        byte[] before = File.ReadAllBytes(file);
        Assert.Throws<InvalidDataException>(() => store.Load("Future"));
        Assert.Throws<InvalidDataException>(() => store.Load(file, true, false));
        Assert.Equal(before, File.ReadAllBytes(file));
        Assert.Single(Directory.GetFiles(temp.Root));
    }

    [Fact]
    public void BackupsAreRecoverableButExcludedFromProjectChooser()
    {
        using var temp = new TemporaryDirectory();
        var store = new ProjectStore(temp.Root);
        temp.WriteText("Old.json", """{"Name":"Old","ModStructureIteration":"4","MusicAlbums":[]}""");
        store.Load("Old");
        var backup = Assert.Single(Directory.GetFiles(temp.Root, "*_backup_*.json"));
        Assert.Equal(["Old"], store.GetAvailableMods());
        Assert.Equal("Old", store.Load(backup, true, false).Name);
    }

    [Fact]
    public async Task ExtraScriptEntriesSurviveEditsAndRoundTrip()
    {
        using var source = new TemporaryDirectory();
        using var output = new TemporaryDirectory();
        source.WriteText(".metadata/metadata.json", """{"name":"Mixed","version":"1"}""");
        source.CopyAudio("music/song.ogg");
        source.WriteText("music/definitions.txt", """
            before = yes
            theme = { music = "file:/music/song.ogg" name = "theme" custom = "a \"quoted\" # label" nested = { priority = 3 } }
            other_setting = "coexist"
            """);
        source.WriteText("music/music_player_categories/mix.txt", """
            category = { id = "mix" name = "mix" tracks = { "theme" } marker = { a b c } }
            footer = { more = yes }
            """);
        var importer = new ModImporter();
        var imported = importer.Import(source.Root);
        Assert.Contains(imported.Warnings, warning => warning.Contains("custom") && warning.Contains("definitions.txt"));
        var project = ProjectStore.Copy(imported.Project);
        var album = Assert.Single(project.MusicAlbums);
        MusicTrackEditor.RenameTrack(project, album, album.Songs[0], "Changed");
        await new ModExporter().ExportAsync(project, output.GetPath("mod"));
        var reopened = importer.Import(output.GetPath("mod")).Project;
        Assert.Equal(6, reopened.ScriptExtensions.Count);
        Assert.Equal(project.ScriptExtensions, reopened.ScriptExtensions);
        Assert.Equal("Changed", reopened.MusicAlbums[0].Songs[0].Title!.ToStringByLanguage("English"));
    }

    [Fact]
    public async Task SummaryHandlesSharedPathsRelinksMissingMediaAndCancellation()
    {
        using var temp = new TemporaryDirectory();
        var mod = new Mod("Summary", "", "1");
        var album = MusicAlbumEditor.CreateAlbum(mod, "Album");
        string path = temp.CopyAudio("audio.ogg");
        var song = Assert.Single(MusicTrackEditor.ImportTracks(mod, album, [path]).Tracks);
        MusicAlbumEditor.CreateAlbum(mod, "Shared").AddSong(song);
        var summary = await AudioTuning.SummarizeAsync(mod, new(), default);
        Assert.Equal(2, summary.References);
        Assert.Equal(1, summary.Files);
        Assert.Equal(0, summary.Conversions);
        Assert.Equal(new FileInfo(path).Length, summary.Bytes);
        File.Copy(MediaConversionTests.Fixture("opus.ogg"), path, true);
        Assert.Equal(1, (await AudioTuning.SummarizeAsync(mod, new(), default)).Conversions);
        MusicTrackEditor.RelinkTrack(mod, album, song, temp.CopyAudio("new.ogg"));
        Assert.Equal(0, ModExporter.CountConversions(mod, default));
        AudioTuning.Apply(mod, album, song, new(ReencodeVorbis: true));
        Assert.Equal(1, ModExporter.CountConversions(mod, default));
        File.Delete(song.OriginalPath!);
        Assert.Equal(1, (await AudioTuning.SummarizeAsync(mod, new(), default)).Unknown);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AudioTuning.SummarizeAsync(mod, new(), new(true)));
    }

    [Fact]
    public void IndexedEditsUpdateSharedKeysAndRecreatedRows()
    {
        var mod = new Mod("Big", "", "1");
        var album = MusicAlbumEditor.CreateAlbum(mod, "Music");
        for (int i = 0; i < 2000; i++)
            album.AddSong(new Song(new LocalizableTextEntry($"key_{i % 1000}")
                { Translations = [new Translation("Russian", $"old_{i}")] }, "unused.ogg"));
        var index = new LocalizationIndex(mod);
        Assert.Equal(1001, index.Keys.Count);
        Assert.True(index.SetTranslation("key_4", "l_russian", "Edited"));
        Assert.Equal("Edited", album.Songs[1004].Title!.ToStringByLanguage("Russian"));
        Assert.Equal("Edited", Assert.Single(index.Row(5).Translations["Russian"]));
        Assert.False(index.SetTranslation("key_4", "Russian", "Edited"));
    }

    [FfmpegFact]
    public async Task UnchangedExportsReuseOnlyVerifiedOutputs()
    {
        using var temp = new TemporaryDirectory();
        var mod = new Mod("Cache", "", "1");
        var album = MusicAlbumEditor.CreateAlbum(mod, "Music");
        string tools = MediaConversionTests.FfmpegDirectory;
        var songs = MusicTrackEditor.ImportTracks(mod, album,
            [MediaConversionTests.Fixture("tone.flac"), MediaConversionTests.Fixture("tone.wav"), TemporaryDirectory.TestAudioPath],
            ffmpegDirectory: tools).Tracks;
        var exporter = new ModExporter();
        var options = new ModExportOptions(PreviewCacheDirectory: temp.Root);
        Task<ModExportResult> Run(string folder, ModExportOptions settings) =>
            exporter.ExportAsync(mod, temp.GetPath(folder), tools, options: settings);
        var first = await Run("first", options);
        Assert.Equal(2, first.EncodedAudioFiles);
        Assert.Equal(1, first.CopiedAudioFiles);
        var next = await Run("next", options with { Workers = 1 });
        Assert.Equal(2, next.ReusedAudioFiles);
        Assert.Equal(0, next.EncodedAudioFiles);
        AudioTuning.Apply(mod, album, songs[0], new(GainDb: -6));
        var edited = await Run("modified", options);
        Assert.Equal(1, edited.ReusedAudioFiles);
        Assert.Equal(1, edited.EncodedAudioFiles);
        foreach (var file in Directory.GetFiles(temp.GetPath("audio-v1"), "*.ogg")) File.WriteAllText(file, "corrupt");
        Assert.Equal(2, (await Run("fixed", options)).EncodedAudioFiles);
        var noCache = options with { PreviewCacheDirectory = temp.WriteText("blocked", "regular file") };
        Assert.Equal(2, (await Run("fallback", noCache)).EncodedAudioFiles);
    }

    [FfmpegFact]
    public async Task ReanalysisReusesOriginalMeasurementsAndRepairsCorruptCache()
    {
        using var temp = new TemporaryDirectory();
        var tools = await FfmpegTools.FindAsync(MediaConversionTests.FfmpegDirectory);
        var engine = new AudioAnalysis(tools, temp.Root);
        string input = temp.WriteBytes("source.flac", File.ReadAllBytes(MediaConversionTests.Fixture("tone.flac")));
        var original = await engine.ReviewAsync(input, new(9, -2, true), null);
        string[] Entries() => Directory.GetFiles(engine.Cache.DirectoryPath, "*.levels");
        Assert.Equal(2, Entries().Length);
        var second = await new AudioAnalysis(tools, temp.Root).ReviewAsync(input, new(9, -4, true), null);
        Assert.Equal(3, Entries().Length);
        Assert.Equal(original.Original.Waveform, second.Original.Waveform);
        foreach (var entry in Entries()) File.WriteAllText(entry, "broken");
        var repaired = await engine.ReviewAsync(input, second.Plan, null);
        Assert.Equal(second.Result.Waveform, repaired.Result.Waveform);
        Assert.Equal(2, Entries().Count(path => new FileInfo(path).Length > 32));
        Assert.True(await repaired.IsCurrentAsync(default));
        File.WriteAllText(input, "changed");
        File.SetLastWriteTimeUtc(input, repaired.SourceModified);
        Assert.False(await repaired.IsCurrentAsync(default));
        engine.Cache.Trim(0);
        Assert.Empty(Entries());
    }
}
