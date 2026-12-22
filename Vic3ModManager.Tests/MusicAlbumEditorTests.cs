using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class MusicAlbumEditorTests
{
    [Fact]
    public void AlbumCreationAllocatesUniqueCategoryAndLocalizationKeys()
    {
        var project = new Mod("Radio", "Test mod", "1.0", defaultLanguage: GameLanguages.DefaultLanguages.Russian);
        var original = new MusicAlbum("collection", new LocalizableTextEntry("collection"));
        original.AddSong(new Song(new LocalizableTextEntry("Collection_2"), "track.ogg"));
        project.MusicAlbums.Add(original);
        project.AdditionalLocalizationEntries.Add(new LocalizableTextEntry("Collection_3"));

        MusicAlbum album = MusicAlbumEditor.CreateAlbum(project, "Collection");
        Assert.Equal("Collection_4", album.Id);
        Assert.Equal(album.Id, album.Title.Key);
        Translation translation = Assert.Single(album.Title.Translations);
        Assert.Equal("Russian", translation.Language);
        Assert.Equal("Collection", translation.Text);
        Assert.Throws<ArgumentException>(() => MusicAlbumEditor.CreateAlbum(project, "!!!"));
        Assert.Equal(2, project.MusicAlbums.Count);
    }

    [Fact]
    public void RenameKeepsExistingIdentifiersMediaAndOtherLanguages()
    {
        var project = new Mod("Radio", "Test mod", "1.0");
        var title = new LocalizableTextEntry("legacy_name")
        {
            Translations = [new Translation("Russian", "Наследие"), new Translation("English", "Legacy")]
        };
        var song = new Song(new LocalizableTextEntry("track_title"), "music/legacy.ogg", 100) { Id = "track_id" };
        var album = new MusicAlbum("legacy_id", title, [song], "legacy.dds");
        project.MusicAlbums.Add(album);

        Assert.True(MusicAlbumEditor.RenameAlbum(project, album, "New title"));
        Assert.False(MusicAlbumEditor.RenameAlbum(project, album, "New title"));
        Assert.Equal("New title", album.Title.ToStringByLanguage("English"));
        Assert.Equal("Наследие", album.Title.ToStringByLanguage("Russian"));
        Assert.Equal("legacy_id", album.Id);
        Assert.Equal("legacy_name", album.Title.Key);
        Assert.Equal("legacy.dds", album.CoverImagePath);
        Assert.Same(song, Assert.Single(album.Songs));

        using var temp = new TemporaryDirectory();
        var store = new ProjectStore(temp.Root);
        store.Save(project);
        MusicAlbum reopened = Assert.Single(store.Load("Radio").MusicAlbums);
        Assert.Equal("legacy_id", reopened.Id);
        Assert.Equal("New title", reopened.Title.ToStringByLanguage("English"));
        Assert.Equal("track_id", Assert.Single(reopened.Songs).Id);
    }

    [Fact]
    public void AlbumDeletionCanRemoveFinalAlbumWithoutChangingSavedSnapshot()
    {
        var project = new Mod("Radio", "Test mod", "1.0");
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(project, "First album");
        Mod snapshot = ProjectStore.Copy(project);
        MusicAlbumEditor.RenameAlbum(project, album, "Updated album");
        MusicAlbumEditor.DeleteAlbum(project, album);

        Assert.Empty(project.MusicAlbums);
        MusicAlbum original = Assert.Single(snapshot.MusicAlbums);
        Assert.Equal("First album", original.Title.ToStringByLanguage("English"));
        Assert.Equal("First_album", original.Id);
        Assert.Throws<ArgumentException>(() => MusicAlbumEditor.DeleteAlbum(project, original));
    }
}
