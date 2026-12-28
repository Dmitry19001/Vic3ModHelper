using Newtonsoft.Json.Linq;
using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class ModImportExportTests
{
    private static void CreateFixture(TemporaryDirectory fixture)
    {
        fixture.WriteText(".metadata/metadata.json", """
            {"name":"Example Radio","version":"1.0","short_description":"Fixture", "tags":["sound"],"custom_field":"keep"}
            """);
        fixture.WriteText("music/fixture_music.txt", """
            # comments and repeated whitespace are valid
            music_id={ music="file:/music/album/song.ogg" name="song_title" pause_factor=40 can_be_interrupted=yes trigger_prio_override=yes mood=no }
            """);
        fixture.WriteText("music/music_player_categories/fixture_categories.txt", """
            category = {
                id = "album_id" name = "album_title"
                tracks = { "music_id" }
            }
            category = { id="second_album" name="second_album" tracks={music_id} }
            """);
        fixture.WriteText("localization/english/fixture_l_english.yml", """
            l_english:
              album_title:0 "First album"
              second_album: "Second album"
              song_title: "A \"quoted\" song #1" # inline comment
              other_text: "Additional text"
            """);
        fixture.WriteText("localization/russian/fixture_l_russian.yml", """
            l_russian:
              album_title: "Альбом"
              second_album: "Второй альбом"
              song_title: "Музыка"
              other_text: "Другой текст"
            """);
        fixture.CopyAudio("music/album/song.ogg");
        fixture.WriteBytes("gfx/interface/illustrations/music_player/album_id.dds", File.ReadAllBytes(MediaConversionTests.Fixture("cover.dds")));
        fixture.WriteBytes("thumbnail.png", File.ReadAllBytes(MediaConversionTests.Fixture("cover.png")));
    }

    [Fact]
    public void ImportsAndReexportsExistingDefinitionsWithAnAddedTrack()
    {
        using var fixture = new TemporaryDirectory();
        using var output = new TemporaryDirectory();
        CreateFixture(fixture);
        var importer = new ModImporter();
        ModImportResult result = importer.Import(fixture.Root);
        Mod project = result.Project;

        Assert.Empty(result.Warnings);
        Assert.Equal("Example Radio", project.Name);
        Assert.Equal(2, project.MusicAlbums.Count);
        MusicAlbum album = project.MusicAlbums[0];
        Assert.Equal("album_id", album.Id);
        Assert.Equal("album_title", album.Title.Key);
        Song song = Assert.Single(album.Songs);
        Assert.Same(song, Assert.Single(project.MusicAlbums[1].Songs));
        Assert.Equal("music_id", song.Id);
        Assert.Equal("song_title", song.Title!.Key);
        Assert.Equal("A \"quoted\" song #1", song.Title.ToStringByLanguage("English"));
        Assert.Equal("Музыка", song.Title.ToStringByLanguage("Russian"));
        Assert.Equal(1, song.Duration);
        Assert.Equal(40, song.PauseFactor);
        Assert.True(song.CanBeInterrupted);
        Assert.True(song.TriggerPrioOverride);
        Assert.False(song.Mood);
        Assert.Equal(["thumbnail.png"], project.AdditionalFiles);
        Assert.Equal(fixture.GetPath("thumbnail.png"), ModThumbnail.GetProjectPath(project));
        Assert.Equal(fixture.GetPath("thumbnail.png"), ModThumbnail.FindInDirectory(fixture.Root));
        Assert.Equal("other_text", Assert.Single(project.AdditionalLocalizationEntries).Key);

        var store = new ProjectStore(output.GetPath("projects"));
        store.Save(project);
        project = store.Load("Example_Radio");
        Assert.Equal(fixture.GetPath("thumbnail.png"), ModThumbnail.GetProjectPath(project));

        var addedTitle = new LocalizableTextEntry("new_track")
        {
            Translations = [new Translation("English", "New song"), new Translation("Russian", "Новая песня")]
        };
        project.MusicAlbums[0].AddSong(new Song(addedTitle, TemporaryDirectory.TestAudioPath, 1));

        string exported = output.GetPath("mod");
        new ModExporter().Export(project, exported);
        ModImportResult reopened = importer.Import(exported);
        Assert.Empty(reopened.Warnings);
        Assert.Equal(Path.Combine(exported, ".metadata", "thumbnail.png"), ModThumbnail.GetProjectPath(reopened.Project));
        Assert.Equal(2, reopened.Project.MusicAlbums[0].Songs.Count);
        Assert.Equal("music_id", reopened.Project.MusicAlbums[0].Songs[0].Id);
        Assert.Equal("song_title", reopened.Project.MusicAlbums[0].Songs[0].Title!.Key);
        Assert.Equal("New song", reopened.Project.MusicAlbums[0].Songs[1].Title!.ToStringByLanguage("English"));
        Assert.Equal("keep", (string?)reopened.Project.ImportedMetadata!["custom_field"]);
        Assert.Equal("Additional text", Assert.Single(reopened.Project.AdditionalLocalizationEntries).ToStringByLanguage("English"));
        Assert.Equal(File.ReadAllBytes(fixture.GetPath("thumbnail.png")), File.ReadAllBytes(Path.Combine(exported, "thumbnail.png")));
        Assert.Equal(File.ReadAllBytes(fixture.GetPath("thumbnail.png")), File.ReadAllBytes(Path.Combine(exported, ".metadata", "thumbnail.png")));
        Assert.Equal(File.ReadAllBytes(fixture.GetPath("music/album/song.ogg")), File.ReadAllBytes(Path.Combine(exported, "music/album/song.ogg")));
        Assert.Equal(File.ReadAllBytes(album.CoverImagePath), File.ReadAllBytes(reopened.Project.MusicAlbums[0].CoverImagePath));
    }

    [Fact]
    public void FindsModThumbnailsInSupportedLocationsAndHandlesMissingSources()
    {
        using var fixture = new TemporaryDirectory();
        fixture.WriteBytes("gfx/thumbnail.png", [1]);
        Assert.Null(ModThumbnail.FindInDirectory(fixture.Root));
        string thumbnail = fixture.WriteBytes("Thumbnail.PNG", [1]);
        Assert.Equal(thumbnail, ModThumbnail.FindInDirectory(fixture.Root));
        var mod = new Mod("Radio", "Test", "1.0") { SourceModDirectory = fixture.Root, AdditionalFiles = ["Thumbnail.PNG", "gfx/thumbnail.png"] };
        Assert.Equal(thumbnail, ModThumbnail.GetProjectPath(mod));
        File.Delete(thumbnail);
        Assert.Null(ModThumbnail.FindInDirectory(fixture.Root));
        Assert.Equal(thumbnail, ModThumbnail.GetProjectPath(mod));
        Assert.Null(ModThumbnail.GetProjectPath(new Mod("New mod", "Test", "1.0")));
    }

    [Fact]
    public void PreservesDistinctWorkshopAndLauncherThumbnailsAndPrefersLauncher()
    {
        using var fixture = new TemporaryDirectory();
        using var output = new TemporaryDirectory();
        CreateFixture(fixture);
        string launcher = fixture.WriteBytes(".metadata/Thumbnail.PNG", File.ReadAllBytes(MediaConversionTests.Fixture("cover-alpha.png")));
        var importer = new ModImporter();
        Mod mod = importer.Import(fixture.Root).Project;
        Assert.Equal(launcher, ModThumbnail.GetProjectPath(mod));
        Assert.Equal(launcher, ModThumbnail.FindInDirectory(fixture.Root));

        string export = output.GetPath("with-both");
        new ModExporter().Export(mod, export);
        string exportedLauncher = Path.Combine(export, ".metadata", "thumbnail.png");
        Assert.Equal(File.ReadAllBytes(launcher), File.ReadAllBytes(exportedLauncher));
        Assert.Equal(File.ReadAllBytes(fixture.GetPath("thumbnail.png")), File.ReadAllBytes(Path.Combine(export, "thumbnail.png")));
        Assert.Equal(exportedLauncher, ModThumbnail.GetProjectPath(importer.Import(export).Project));

        File.Delete(fixture.GetPath("thumbnail.png"));
        string launcherOnly = output.GetPath("launcher-only");
        new ModExporter().Export(importer.Import(fixture.Root).Project, launcherOnly);
        Assert.Equal(File.ReadAllBytes(launcher), File.ReadAllBytes(Path.Combine(launcherOnly, ".metadata", "thumbnail.png")));
        Assert.False(File.Exists(Path.Combine(launcherOnly, "thumbnail.png")));
    }

    [Fact]
    public void RefusesUndefinedTracksAndPathTraversal()
    {
        using var fixture = new TemporaryDirectory();
        CreateFixture(fixture);
        fixture.WriteText("music/music_player_categories/fixture_categories.txt", "category={id=album name=album tracks={missing}}");
        Assert.Contains("undefined track", Assert.Throws<InvalidDataException>(() => new ModImporter().Import(fixture.Root)).Message);

        fixture.WriteText("music/fixture_music.txt", "music_id={music=\"file:/music/../../outside.ogg\" name=title}");
        Assert.Contains("Invalid relative mod path", Assert.Throws<InvalidDataException>(() => new ModImporter().Import(fixture.Root)).Message);
    }

    [Fact]
    public void MissingAudioIsReportedAndFailedExportLeavesNoPartialDirectory()
    {
        using var fixture = new TemporaryDirectory();
        using var output = new TemporaryDirectory();
        CreateFixture(fixture);
        File.Delete(fixture.GetPath("music/album/song.ogg"));
        ModImportResult imported = new ModImporter().Import(fixture.Root);
        Assert.Contains(imported.Warnings, warning => warning.Contains("Missing audio file"));
        string target = output.GetPath("failed");
        Assert.Throws<FileNotFoundException>(() => new ModExporter().Export(imported.Project, target));
        Assert.False(Directory.Exists(target));
        Assert.Empty(Directory.GetFileSystemEntries(output.Root));
    }

    [Fact]
    public void ExistingDestinationIsPreserved()
    {
        using var fixture = new TemporaryDirectory();
        using var output = new TemporaryDirectory();
        CreateFixture(fixture);
        Mod mod = new ModImporter().Import(fixture.Root).Project;
        string existing = output.WriteText("mod/keep.txt", "keep me");
        Assert.Throws<IOException>(() => new ModExporter().Export(mod, output.GetPath("mod")));
        Assert.Equal("keep me", File.ReadAllText(existing));
    }

    [Fact]
    public void DiscoversInstalledMusicModsAndSkipsUnrelatedOrMalformedFolders()
    {
        using var temp = new TemporaryDirectory();
        temp.WriteText("workshop/123/.metadata/metadata.json", "{\"name\":\"Example Radio\",\"version\":\"1.5\"}");
        temp.WriteText("workshop/123/music/definitions.txt", "");
        temp.WriteText("workshop/456/.metadata/metadata.json", "{\"name\":\"Gameplay mod\"}");
        temp.WriteText("workshop/789/.metadata/metadata.json", "{invalid}");
        temp.WriteText("workshop/789/music/definitions.txt", "");
        var mods = InstalledModDiscovery.Find([temp.GetPath("workshop"), temp.GetPath("workshop"), temp.GetPath("missing")]);

        InstalledMusicMod mod = Assert.Single(mods);
        Assert.Equal("Example Radio (1.5)", mod.ToString());
        Assert.Equal(Path.GetFullPath(temp.GetPath("workshop/123")), mod.DirectoryPath);
    }
}
