using System.Text;
using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class LocalizationEditorTests
{
    [Fact]
    public void RowsAndLanguagesUseUnionAndMergeSharedKeysByIdentity()
    {
        Mod project = ExampleProject();
        Assert.Equal(new[] { "Russian", "English", "French", "Brazilian Portuguese" }, LocalizationEditor.GetLanguages(project));
        Assert.Equal(new[] { "first", "shared", "second", "extra" }, LocalizationEditor.GetRows(project).Select(row => row.Key));
        Mod reopened = ProjectStore.Copy(project);
        Song first = reopened.MusicAlbums[0].Songs[0];
        Song second = reopened.MusicAlbums[1].Songs[0];
        Assert.NotSame(first.Title, second.Title);
        Assert.True(LocalizationEditor.SetTranslation(reopened, "shared", "l_RUSSIAN", "Новая песня"));
        Assert.True(LocalizationEditor.SetTranslation(reopened, "shared", "french", "Nouvelle chanson"));
        Assert.False(LocalizationEditor.SetTranslation(reopened, "shared", "French", "Nouvelle chanson"));
        Assert.All(new[] { first, second }, song =>
        {
            Assert.Equal("Новая песня", song.Title!.ToStringByLanguage("Russian"));
            Assert.Equal("Nouvelle chanson", song.Title.ToStringByLanguage("l_french"));
            Assert.Equal("English track", song.Title.ToStringByLanguage("english"));
            Assert.Equal("shared", song.Title.Key);
            Assert.Equal("shared_definition", song.Id);
        });
        Assert.Equal("Альбом", reopened.MusicAlbums[0].Title.ToStringByLanguage("Russian"));
        Assert.Equal("Extra", reopened.AdditionalLocalizationEntries[0].ToStringByLanguage("Brazilian Portuguese"));
    }

    [Fact]
    public void AddRenameDeletePersistAcrossSparseAndEmptyProjects()
    {
        using var temp = new TemporaryDirectory();
        var store = new ProjectStore(temp.GetPath("projects"));
        var mod = new Mod("Radio", "Test", "1.0");
        Assert.Empty(LocalizationEditor.GetRows(mod));
        Assert.Equal("French", LocalizationEditor.AddLanguage(mod, "l_french"));
        store.Save(mod);
        mod = store.Load("Radio");
        Assert.Equal(["French"], LocalizationEditor.GetLanguages(mod));
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(mod, "Original title");
        Assert.Equal(["French", "English"], LocalizationEditor.GetLanguages(mod));
        Assert.Equal("ukrainian", LocalizationEditor.RenameLanguage(mod, "English", "l_Ukrainian"));
        Assert.Equal(GameLanguages.DefaultLanguages.Custom, mod.DefaultLanguage);
        Assert.Equal("ukrainian", GameLanguages.GetProjectDefaultName(mod));
        Assert.Equal("Original title", album.Title.ToStringByLanguage("ukrainian"));
        Assert.Equal("Original_title", album.Title.Key);
        MusicAlbum newAlbum = MusicAlbumEditor.CreateAlbum(mod, "New album");
        Assert.Equal("ukrainian", Assert.Single(newAlbum.Title.Translations).Language);
        store.Save(mod);
        mod = store.Load("Radio");
        Assert.Equal("ukrainian", GameLanguages.GetProjectDefaultName(mod));
        LocalizationEditor.DeleteLanguage(mod, "L_UKRAINIAN");
        Assert.Equal(GameLanguages.DefaultLanguages.French, mod.DefaultLanguage);
        Assert.Null(mod.CustomDefaultLanguage);
        Assert.Equal(["French"], LocalizationEditor.GetLanguages(mod));
        Assert.All(mod.MusicAlbums, item => Assert.Empty(item.Title.Translations));
        LocalizationEditor.DeleteLanguage(mod, "French");
        store.Save(mod);
        mod = store.Load("Radio");
        Assert.Empty(LocalizationEditor.GetLanguages(mod));
        Assert.All(mod.MusicAlbums, item => Assert.Empty(item.Title.Translations));
    }

    [Fact]
    public void RejectsDuplicateAndInvalidLanguageNamesWithoutChangingTranslations()
    {
        Mod project = ExampleProject();
        string[] original = LocalizationEditor.GetLanguages(project).ToArray();
        Assert.Throws<ArgumentException>(() => LocalizationEditor.AddLanguage(project, "L_BRAZ_POR"));
        Assert.Throws<ArgumentException>(() => LocalizationEditor.RenameLanguage(project, "French", "english"));
        foreach (string invalid in new[] { "", "new language", "../escape", "l_", "CON" })
            Assert.Throws<ArgumentException>(() => LocalizationEditor.AddLanguage(project, invalid));
        Assert.Throws<ArgumentException>(() => LocalizationEditor.SetTranslation(project, "shared", "English", "Bad\0text"));
        Assert.Equal(original, LocalizationEditor.GetLanguages(project));
        Assert.Equal("English track", project.MusicAlbums[0].Songs[0].Title!.ToStringByLanguage("English"));
        Assert.Equal("l_l_custom", LocalizationEditor.AddLanguage(project, "l_l_custom"));
        Assert.Contains("l_l_custom", LocalizationEditor.GetLanguages(project));
        // Legacy invalid names remain editable and can be repaired by renaming.
        project.AdditionalLocalizationEntries[0].Translations.Add(new Translation("New language", "Original value"));
        Assert.Equal("german", GameLanguages.ToIngameId("German")[2..]);
        Assert.Equal("German", LocalizationEditor.RenameLanguage(project, "New language", "German"));
        Assert.Equal("Original value", project.AdditionalLocalizationEntries[0].ToStringByLanguage("German"));
    }

    [Fact]
    public void ExportUsesCanonicalLanguageFilesAndEscapesValuesIncludingMissingAndEmpty()
    {
        using var temp = new TemporaryDirectory();
        Mod project = ExampleProject();
        string special = "Музыка \"#1\" \\ путь\nnext\r\nline\t日本語";
        LocalizationEditor.SetTranslation(project, "shared", "Russian", special);
        LocalizationEditor.SetTranslation(project, "extra", "English", string.Empty);
        LocalizationEditor.AddLanguage(project, "l_simp_chinese");
        LocalizationEditor.SetTranslation(project, "shared", "Simplified Chinese", "新音乐");
        LocalizationEditor.AddLanguage(project, "ukrainian");
        LocalizationEditor.SetTranslation(project, "first", "ukrainian", "Альбом українською");
        string destination = temp.GetPath("export");
        new ModExporter().Export(project, destination);
        string localizationDirectory = Path.Combine(destination, "localization");
        string[] files = Directory.GetFiles(localizationDirectory, "*.yml", SearchOption.AllDirectories);
        Assert.Equal(6, files.Length);
        Assert.True(File.Exists(Path.Combine(localizationDirectory, "braz_por", "Radio_Music_l_braz_por.yml")));
        Assert.True(File.Exists(Path.Combine(localizationDirectory, "simp_chinese", "Radio_Music_l_simp_chinese.yml")));
        string russianPath = Path.Combine(localizationDirectory, "russian", "Radio_Music_l_russian.yml");
        Assert.True(File.ReadAllBytes(russianPath).AsSpan().StartsWith(Encoding.UTF8.GetPreamble()));
        Assert.Contains("\\\"#1\\\" \\\\ путь\\nnext\\r\\nline\\t", File.ReadAllText(russianPath));
        ModImportResult result = new ModImporter().Import(destination);
        Assert.Empty(result.Warnings);
        Mod imported = result.Project;
        Assert.Equal(special, imported.MusicAlbums[0].Songs[0].Title!.ToStringByLanguage("Russian"));
        Assert.Equal("新音乐", imported.MusicAlbums[0].Songs[0].Title!.ToStringByLanguage("Simplified Chinese"));
        Assert.Equal("Альбом українською", imported.MusicAlbums[0].Title.ToStringByLanguage("ukrainian"));
        Assert.Equal("first", imported.MusicAlbums[0].Title.ToStringByLanguage("French"));
        Assert.Equal(string.Empty, imported.AdditionalLocalizationEntries[0].ToStringByLanguage("English"));
        Assert.Equal("Extra", imported.AdditionalLocalizationEntries[0].ToStringByLanguage("Brazilian Portuguese"));
    }

    [Fact]
    public void ResolvesConflictingSharedTranslationsAndKeepsExportAtomic()
    {
        using var temp = new TemporaryDirectory();
        Mod project = ProjectStore.Copy(ExampleProject());
        LocalizableTextEntry first = project.MusicAlbums[0].Songs[0].Title!;
        LocalizableTextEntry second = project.MusicAlbums[1].Songs[0].Title!;
        second.Translations.Add(new Translation("l_english", "Conflicting value"));
        LocalizationRow row = LocalizationEditor.GetRows(project).Single(item => item.Key == "shared");
        Assert.Equal(new[] { "English track", "Conflicting value" }, row.Translations["English"]);
        string destination = temp.GetPath("export");
        Assert.Throws<InvalidDataException>(() => new ModExporter().Export(project, destination));
        Assert.Empty(Directory.GetFileSystemEntries(temp.Root));
        Assert.True(LocalizationEditor.SetTranslation(project, "shared", "English", "Chosen value"));
        Assert.All(new[] { first, second }, title => Assert.Equal("Chosen value", Assert.Single(title.Translations, value =>
            GameLanguages.SameLanguage(value.Language, "English")).Text));
        new ModExporter().Export(project, destination);
        Assert.Equal("Chosen value", new ModImporter().Import(destination).Project.MusicAlbums[0].Songs[0].Title!.ToStringByLanguage("English"));
    }

    [Fact]
    public void CustomOnlyModRetainsItsDefaultLanguageWhenImported()
    {
        using var temp = new TemporaryDirectory();
        var mod = new Mod("Radio", "Test", "1.0");
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(mod, "Original title");
        LocalizationEditor.RenameLanguage(mod, "English", "ukrainian");
        string destination = temp.GetPath("export");
        new ModExporter().Export(mod, destination);
        ModImportResult result = new ModImporter().Import(destination);
        Assert.Empty(result.Warnings);
        Assert.Equal(GameLanguages.DefaultLanguages.Custom, result.Project.DefaultLanguage);
        Assert.Equal("ukrainian", GameLanguages.GetProjectDefaultName(result.Project));
        Assert.Equal("Original title", result.Project.MusicAlbums[0].Title.ToStringByLanguage("ukrainian"));
        Assert.Equal(album.Id, result.Project.MusicAlbums[0].Id);
        MusicAlbum added = MusicAlbumEditor.CreateAlbum(result.Project, "Another album");
        Assert.Equal("ukrainian", Assert.Single(added.Title.Translations).Language);
    }

    [RadioTapokFact]
    public void RadioTapokLocalizationEditsSurviveSaveAndExport()
    {
        using var temp = new TemporaryDirectory();
        string source = Environment.GetEnvironmentVariable("VIC3_TEST_MOD_DIRECTORY")!;
        Mod mod = new ModImporter().Import(source).Project;
        Assert.Equal(36, LocalizationEditor.GetRows(mod).Count);
        Assert.Equal(["English", "Russian"], LocalizationEditor.GetLanguages(mod));
        MusicAlbum first = mod.MusicAlbums[0];
        string key = first.Title.Key;
        string oldEnglish = first.Title.ToStringByLanguage("English");
        string oldRussian = first.Title.ToStringByLanguage("Russian");
        LocalizationEditor.AddLanguage(mod, "French");
        LocalizationEditor.SetTranslation(mod, key, "French", "Époque des empires");
        LocalizationEditor.RenameLanguage(mod, "French", "Brazilian Portuguese");
        LocalizationEditor.SetTranslation(mod, key, "Brazilian Portuguese", "Época dos impérios");
        LocalizationEditor.AddLanguage(mod, "German");
        LocalizationEditor.SetTranslation(mod, key, "German", "Test");
        LocalizationEditor.DeleteLanguage(mod, "German");
        var store = new ProjectStore(temp.GetPath("projects"));
        store.Save(mod);
        mod = store.Load("RadioTapok");
        Assert.Equal(["English", "Russian", "Brazilian Portuguese"], LocalizationEditor.GetLanguages(mod));
        string destination = temp.GetPath("export");
        new ModExporter().Export(mod, destination);
        ModImportResult result = new ModImporter().Import(destination);
        Assert.Empty(result.Warnings);
        Assert.Equal(33, result.Project.MusicAlbums.Sum(album => album.Songs.Count));
        Assert.Equal(36, LocalizationEditor.GetRows(result.Project).Count);
        Assert.Equal(oldEnglish, result.Project.MusicAlbums[0].Title.ToStringByLanguage("English"));
        Assert.Equal(oldRussian, result.Project.MusicAlbums[0].Title.ToStringByLanguage("Russian"));
        Assert.Equal("Época dos impérios", result.Project.MusicAlbums[0].Title.ToStringByLanguage("Brazilian Portuguese"));
        Assert.False(Directory.Exists(Path.Combine(destination, "localization", "german")));
        Assert.Equal(mod.MusicAlbums.SelectMany(album => album.Songs).Select(song => song.Id),
            result.Project.MusicAlbums.SelectMany(album => album.Songs).Select(song => song.Id));
    }

    private static Mod ExampleProject()
    {
        var project = new Mod("Radio", "Test", "1.0");
        var shared = new Song(new LocalizableTextEntry("shared")
        {
            Translations = [new Translation("l_english", "English track"), new Translation("French", "Piste")]
        }, TemporaryDirectory.TestAudioPath, 1) { Id = "shared_definition", MusicPath = "music/shared.ogg" };
        project.MusicAlbums.Add(new MusicAlbum("first", new LocalizableTextEntry("first")
        {
            Translations = [new Translation("l_RUSSIAN", "Альбом"), new Translation("English", "First")]
        }, [shared]));
        project.MusicAlbums.Add(new MusicAlbum("second", new LocalizableTextEntry("second")
        {
            Translations = [new Translation("English", "Second")]
        }, [shared]));
        project.AdditionalLocalizationEntries.Add(new LocalizableTextEntry("extra")
        {
            Translations = [new Translation("l_braz_por", "Extra")]
        });
        return project;
    }
}
