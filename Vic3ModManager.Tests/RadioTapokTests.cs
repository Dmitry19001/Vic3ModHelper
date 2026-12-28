using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class RadioTapokFactAttribute : FactAttribute
{
    public RadioTapokFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("VIC3_TEST_MOD_DIRECTORY")))
        {
            Skip = "Set VIC3_TEST_MOD_DIRECTORY to the RadioTapok Workshop folder to run this integration test.";
        }
    }
}

public sealed class RadioTapokConversionFactAttribute : FactAttribute
{
    public RadioTapokConversionFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("VIC3_TEST_MOD_DIRECTORY")) ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("VIC3_TEST_FFMPEG_DIRECTORY")))
            Skip = "Set the RadioTapok Workshop and FFmpeg directories to run the mixed-media integration test.";
    }
}

public sealed class RadioTapokTests
{
    [RadioTapokFact]
    public void ImportSaveReloadAndExportRadioTapok()
    {
        string source = Environment.GetEnvironmentVariable("VIC3_TEST_MOD_DIRECTORY")!;
        string? artifacts = Environment.GetEnvironmentVariable("VIC3_TEST_ARTIFACTS_DIRECTORY");
        using var temp = new TemporaryDirectory();
        string output = string.IsNullOrWhiteSpace(artifacts)
            ? temp.Root
            : Path.Combine(artifacts, $"roundtrip-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(output);

        var importer = new ModImporter();
        ModImportResult imported = importer.Import(source);
        Assert.Empty(imported.Warnings);
        Mod original = imported.Project;
        Assert.Equal("RadioTapok", original.Name);
        Assert.Equal("1.5", original.Version);
        Assert.Equal(new[] { "Epoch_of_Empires", "Legacy", "Covers" }, original.MusicAlbums.Select(album => album.Id));
        Assert.Equal(new[] { 8, 9, 16 }, original.MusicAlbums.Select(album => album.Songs.Count));
        Assert.Equal(["thumbnail.png"], original.AdditionalFiles);
        Assert.Empty(original.AdditionalLocalizationEntries);

        foreach (MusicAlbum album in original.MusicAlbums)
        {
            Assert.True(File.Exists(album.CoverImagePath));
            AssertTranslations(album.Title);
            foreach (Song song in album.Songs)
            {
                Assert.True(File.Exists(song.OriginalPath));
                Assert.True(song.Duration > 0);
                AssertTranslations(song.Title!);
            }
        }

        string projectPath = Path.Combine(output, "RadioTapok.json");
        ProjectStore.SaveToFile(original, projectPath);
        var store = new ProjectStore(output);
        Mod reloaded = store.Load(projectPath, isExternalFile: true);
        string exported = Path.Combine(output, "RadioTapok");
        new ModExporter().Export(reloaded, exported);

        ModImportResult roundtrip = importer.Import(exported);
        Assert.Empty(roundtrip.Warnings);
        AssertEquivalent(original, roundtrip.Project);
        Assert.Equal(Hash(Path.Combine(source, "thumbnail.png")), Hash(Path.Combine(exported, "thumbnail.png")));
        Assert.Equal(Hash(Path.Combine(source, "thumbnail.png")), Hash(Path.Combine(exported, ".metadata", "thumbnail.png")));

        // Exercise the add-track workflow using a short generated audio fixture in a disposable export.
        MusicAlbum targetAlbum = reloaded.MusicAlbums[0];
        targetAlbum.AddSong(new Song(new LocalizableTextEntry("Vic3ModHelper_test_track")
        {
            Translations = [new Translation("English", "Test track"), new Translation("Russian", "Тестовая запись")]
        }, TemporaryDirectory.TestAudioPath, 1));
        string expanded = temp.GetPath("expanded");
        new ModExporter().Export(reloaded, expanded);
        ModImportResult expandedMod = importer.Import(expanded);
        Assert.Empty(expandedMod.Warnings);
        Assert.Equal(34, expandedMod.Project.MusicAlbums.Sum(album => album.Songs.Count));
        Assert.Equal("Vic3ModHelper_test_track", expandedMod.Project.MusicAlbums[0].Songs[^1].Id);
        Assert.Equal(original.MusicAlbums[0].Songs.Select(song => song.Id),
            expandedMod.Project.MusicAlbums[0].Songs.Take(8).Select(song => song.Id));
    }

    [RadioTapokConversionFact]
    public async Task ExportsRadioTapokWithNewMp3AndPngJpegCovers()
    {
        using var temp = new TemporaryDirectory();
        var importer = new ModImporter();
        string source = Environment.GetEnvironmentVariable("VIC3_TEST_MOD_DIRECTORY")!;
        Mod original = importer.Import(source).Project;
        Mod project = ProjectStore.Copy(original);
        MusicAlbum png = MusicAlbumEditor.CreateAlbum(project, "Test new music");
        png.CoverImagePath = MediaConversionTests.Fixture("cover.png");
        Song mp3 = Assert.Single(MusicTrackEditor.ImportTracks(project, png, [MediaConversionTests.Fixture("silence.mp3")]).Tracks);
        mp3.Title!.Translations.Add(new Translation("Russian", "Тестовая запись"));
        MusicAlbum jpeg = MusicAlbumEditor.CreateAlbum(project, "Test new covers");
        jpeg.CoverImagePath = MediaConversionTests.Fixture("cover.jpg");
        Song ogg = Assert.Single(MusicTrackEditor.ImportTracks(project, jpeg, [TemporaryDirectory.TestAudioPath]).Tracks);
        ogg.Title!.Translations.Add(new Translation("Russian", "Тестовая запись OGG"));
        var store = new ProjectStore(temp.GetPath("projects"));
        store.Save(project);
        Mod reloaded = store.Load(project.Name);

        string? artifacts = Environment.GetEnvironmentVariable("VIC3_TEST_CONVERSION_ARTIFACTS_DIRECTORY");
        string output = string.IsNullOrWhiteSpace(artifacts) ? temp.Root :
            Path.Combine(artifacts, $"mixed-radiotapok-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        string destination = Path.Combine(output, "RadioTapok");
        await new ModExporter().ExportAsync(reloaded, destination, ffmpegDirectory: MediaConversionTests.FfmpegDirectory);
        ModImportResult result = importer.Import(destination);
        Assert.Empty(result.Warnings);
        Mod converted = result.Project;
        Assert.Equal(5, converted.MusicAlbums.Count);
        Assert.Equal(35, converted.MusicAlbums.Sum(album => album.Songs.Count));
        Song convertedMp3 = Assert.Single(converted.MusicAlbums[3].Songs);
        Assert.Equal(mp3.Id, convertedMp3.Id);
        Assert.Equal(mp3.MusicPath, convertedMp3.MusicPath);
        Assert.Equal("Тестовая запись", convertedMp3.Title!.ToStringByLanguage("Russian"));
        using (var vorbis = new NVorbis.VorbisReader(convertedMp3.OriginalPath!))
            Assert.InRange(vorbis.TotalTime.TotalSeconds, 2.0, 2.4);
        MediaConversionTests.AssertLegacyDds(converted.MusicAlbums[3].CoverImagePath, 160, 90);
        MediaConversionTests.AssertLegacyDds(converted.MusicAlbums[4].CoverImagePath, 160, 90);
        Assert.Equal(Hash(TemporaryDirectory.TestAudioPath), Hash(converted.MusicAlbums[4].Songs[0].OriginalPath!));
        converted.MusicAlbums.RemoveRange(3, 2);
        AssertEquivalent(original, converted);
        Assert.Equal(Hash(Path.Combine(source, "thumbnail.png")), Hash(Path.Combine(destination, "thumbnail.png")));
        Assert.Equal(Hash(Path.Combine(source, "thumbnail.png")), Hash(Path.Combine(destination, ".metadata", "thumbnail.png")));
    }

    private static void AssertTranslations(LocalizableTextEntry title)
    {
        Assert.Equal(new[] { "English", "Russian" }, title.Translations.Select(translation => translation.Language));
        Assert.All(title.Translations, translation => Assert.False(string.IsNullOrWhiteSpace(translation.Text)));
    }

    private static void AssertEquivalent(Mod original, Mod exported)
    {
        Assert.True(JToken.DeepEquals(original.ImportedMetadata, exported.ImportedMetadata));
        Assert.Equal(original.MusicAlbums.Count, exported.MusicAlbums.Count);
        for (int albumIndex = 0; albumIndex < original.MusicAlbums.Count; albumIndex++)
        {
            MusicAlbum before = original.MusicAlbums[albumIndex];
            MusicAlbum after = exported.MusicAlbums[albumIndex];
            Assert.Equal(before.Id, after.Id);
            Assert.Equal(before.Title.Key, after.Title.Key);
            Assert.Equal(before.Title.Translations.Select(x => (x.Language, x.Text)), after.Title.Translations.Select(x => (x.Language, x.Text)));
            Assert.Equal(Hash(before.CoverImagePath), Hash(after.CoverImagePath));
            Assert.Equal(before.Songs.Count, after.Songs.Count);

            for (int songIndex = 0; songIndex < before.Songs.Count; songIndex++)
            {
                Song oldSong = before.Songs[songIndex];
                Song newSong = after.Songs[songIndex];
                Assert.Equal(oldSong.Id, newSong.Id);
                Assert.Equal(oldSong.MusicPath, newSong.MusicPath);
                Assert.Equal(oldSong.Title!.Key, newSong.Title!.Key);
                Assert.Equal(oldSong.Title.Translations.Select(x => (x.Language, x.Text)), newSong.Title.Translations.Select(x => (x.Language, x.Text)));
                Assert.Equal(oldSong.Duration, newSong.Duration);
                Assert.Equal(oldSong.PauseFactor, newSong.PauseFactor);
                Assert.Equal(oldSong.CanBeInterrupted, newSong.CanBeInterrupted);
                Assert.Equal(oldSong.TriggerPrioOverride, newSong.TriggerPrioOverride);
                Assert.Equal(oldSong.Mood, newSong.Mood);
                Assert.Equal(Hash(oldSong.OriginalPath!), Hash(newSong.OriginalPath!));
            }
        }
    }

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
