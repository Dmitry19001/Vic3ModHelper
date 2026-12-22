using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class MusicTrackEditorTests
{
    private static string Mp3Fixture => Path.Combine(AppContext.BaseDirectory, "Fixtures", "silence.mp3");

    [Fact]
    public void BatchImportReadsBothFormatsAndAllocatesUniqueIdsAndPaths()
    {
        using var temp = new TemporaryDirectory();
        var project = new Mod("Radio", "Test mod", "1.0", defaultLanguage: GameLanguages.DefaultLanguages.Russian);
        var album = new MusicAlbum("collection", new LocalizableTextEntry("collection"));
        project.MusicAlbums.Add(album);
        album.AddSong(new Song(new LocalizableTextEntry("existing_title"), TemporaryDirectory.TestAudioPath, 1) { Id = "silence" });
        project.AdditionalFiles.Add("music/collection/silence_2.ogg");
        project.AdditionalLocalizationEntries.Add(new LocalizableTextEntry("silence_3"));
        string ogg = temp.CopyAudio("silence.ogg");
        string mp3 = temp.GetPath("silence.mp3");
        File.Copy(Mp3Fixture, mp3);
        string invalid = temp.WriteText("wrong.txt", "Not audio");
        string corrupt = temp.WriteBytes("corrupt.ogg", [1, 2, 3, 4, 5]);

        TrackImportResult result = MusicTrackEditor.ImportTracks(project, album, [ogg, mp3, invalid, corrupt, temp.GetPath("missing.ogg")]);

        Assert.Equal(2, result.Tracks.Count);
        Assert.Equal(3, result.Failures.Count);
        Assert.Equal(3, album.Songs.Count);
        Assert.Equal("silence_4", result.Tracks[0].Id);
        Assert.Equal("silence_5", result.Tracks[1].Id);
        Assert.Equal("music/collection/silence_4.ogg", result.Tracks[0].MusicPath);
        Assert.Equal("music/collection/silence_5.ogg", result.Tracks[1].MusicPath);
        Assert.Equal(1, result.Tracks[0].Duration);
        Assert.InRange(result.Tracks[1].Duration, 2, 3);
        Assert.Equal(mp3, result.Tracks[1].OriginalPath);
        Assert.All(result.Tracks, song =>
        {
            Assert.Equal(song.Id, song.Title!.Key);
            Assert.Equal("silence", song.Title.ToStringByLanguage("Russian"));
            Assert.Equal(75, song.PauseFactor);
            Assert.True(song.Mood);
            Assert.False(song.CanBeInterrupted);
        });

        var store = new ProjectStore(temp.GetPath("projects"));
        store.Save(project);
        Mod reopened = store.Load("Radio");
        Assert.Equal("silence_5", reopened.MusicAlbums[0].Songs[2].Id);
        Assert.Equal(mp3, reopened.MusicAlbums[0].Songs[2].OriginalPath);
    }

    [Fact]
    public void SharedDefinitionAndLocalizationEditsSurviveJsonRoundTrip()
    {
        using var temp = new TemporaryDirectory();
        string source = temp.CopyAudio("source.ogg");
        string replacement = temp.CopyAudio("replacement.ogg");
        var project = new Mod("Radio", "Test mod", "1.0");
        var title = new LocalizableTextEntry("track_title")
        {
            Translations = [new Translation("Russian", "Музыка"), new Translation("English", "Original title")]
        };
        var shared = new Song(title, source, 100, 25, true, true, false)
        {
            Id = "track_id", MusicPath = "music/shared.ogg"
        };
        project.MusicAlbums.Add(new MusicAlbum("first", songs: [shared]));
        project.MusicAlbums.Add(new MusicAlbum("second", songs: [shared, new Song(title, source, 100)
        {
            Id = "other_id", MusicPath = "music/shared.ogg"
        }]));
        project.MusicAlbums[0].Title = new LocalizableTextEntry("first");
        project.MusicAlbums[1].Title = new LocalizableTextEntry("second");

        Mod reopened = ProjectStore.Copy(project);
        MusicAlbum album = reopened.MusicAlbums[0];
        Song selected = album.Songs[0];
        Assert.NotSame(selected, reopened.MusicAlbums[1].Songs[0]);
        Assert.True(MusicTrackEditor.RenameTrack(reopened, album, selected, "New title"));
        Assert.True(MusicTrackEditor.RelinkTrack(reopened, album, selected, replacement));
        Assert.All(reopened.MusicAlbums.SelectMany(item => item.Songs), song =>
        {
            Assert.Equal("New title", song.Title!.ToStringByLanguage("English"));
            Assert.Equal("Музыка", song.Title.ToStringByLanguage("Russian"));
            Assert.Equal("track_title", song.Title.Key);
            Assert.Equal("music/shared.ogg", song.MusicPath);
            Assert.Equal(replacement, song.OriginalPath);
            Assert.Equal(1, song.Duration);
        });
        Assert.Equal("track_id", selected.Id);
        Assert.Equal(25, selected.PauseFactor);
        Assert.True(selected.CanBeInterrupted);
        Assert.True(selected.TriggerPrioOverride);
        Assert.False(selected.Mood);

        string output = temp.GetPath("export");
        new ModExporter().Export(reopened, output);
        Mod roundtrip = new ModImporter().Import(output).Project;
        Assert.Equal("track_id", roundtrip.MusicAlbums[0].Songs[0].Id);
        Assert.Equal("New title", roundtrip.MusicAlbums[1].Songs[1].Title!.ToStringByLanguage("English"));
        MusicTrackEditor.DeleteTrack(reopened, album, 0);
        Assert.Empty(album.Songs);
        Assert.Equal(2, reopened.MusicAlbums[1].Songs.Count);
        Assert.True(File.Exists(source));
        Assert.True(File.Exists(replacement));
    }

    [Fact]
    public void InvalidRelinkAndCancelledImportLeaveExistingTrackIntact()
    {
        using var temp = new TemporaryDirectory();
        var project = new Mod("Radio", "Test mod", "1.0");
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(project, "First album");
        string missing = temp.GetPath("missing.ogg");
        var song = new Song(new LocalizableTextEntry("track"), missing, 123) { Id = "track", MusicPath = "music/track.ogg" };
        album.AddSong(song);
        Assert.Throws<FileNotFoundException>(() => MusicTrackEditor.RelinkTrack(project, album, song, missing));
        Assert.Equal(missing, song.OriginalPath);
        Assert.Equal(123, song.Duration);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => MusicTrackEditor.ImportTracks(project, album, [TemporaryDirectory.TestAudioPath], cancellation.Token));
        Assert.Single(album.Songs);

        Assert.True(MusicTrackEditor.RelinkTrack(project, album, song, Mp3Fixture));
        Assert.Equal("music/track.ogg", song.MusicPath);
        Assert.Equal("track", song.Id);
        Assert.Equal(Mp3Fixture, song.OriginalPath);
        Assert.InRange(song.Duration, 2, 3);
    }
}
