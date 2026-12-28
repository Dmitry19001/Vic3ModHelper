using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class ProjectStoreTests
{
    private const string LegacyJson = """
        {
          "ModStructureIteration": "5",
          "Name": "Test Radio",
          "Description": "Legacy project",
          "Version": "1.5",
          "MusicAlbums": [
            {
              "Id": "Legacy",
              "Title": {"Key": "Legacy", "Translations": [{"Language": "English", "Text": "Legacy"}]},
              "CoverImagePath": "C:\\Music\\cover.dds",
              "Songs": [
                {"Title": {"Key": "song_1", "Translations": [{"Language": "English", "Text": "Track"}, {"Language": "Russian", "Text": "Музыка"}]},
                 "OriginalPath": "C:\\Music\\track.ogg", "Duration": 120, "PauseFactor": 45,
                 "CanBeInterrupted": true, "TriggerPrioOverride": true, "Mood": false}
              ]
            }
          ],
          "DefaultLanguage": 6
        }
        """;

    [Fact]
    public void LegacyProjectLoadsAndSavesWithoutLosingData()
    {
        using var temp = new TemporaryDirectory();
        string legacyDirectory = temp.GetPath("legacy");
        string original = temp.WriteText("legacy/Test_Radio.json", LegacyJson);
        var store = new ProjectStore(temp.GetPath("projects"), legacyDirectory);

        Assert.Equal(["Test_Radio"], store.GetAvailableMods());
        Mod mod = store.Load("Test_Radio");
        Assert.Equal(GameLanguages.DefaultLanguages.Russian, mod.DefaultLanguage);
        MusicAlbum album = Assert.Single(mod.MusicAlbums);
        Song song = Assert.Single(album.Songs);
        Assert.Equal("Музыка", song.Title!.ToStringByLanguage("Russian"));
        Assert.Equal(@"C:\Music\track.ogg", song.OriginalPath);
        Assert.Equal(@"C:\Music\cover.dds", album.CoverImagePath);
        Assert.Equal("2:00", song.DurationToString());
        Assert.Equal(45, song.PauseFactor);
        Assert.True(song.CanBeInterrupted);
        Assert.True(song.TriggerPrioOverride);
        Assert.False(song.Mood);

        store.Save(mod);
        Mod reloaded = store.Load("Test_Radio");
        Assert.Equal(song.OriginalPath, reloaded.MusicAlbums[0].Songs[0].OriginalPath);
        Assert.Equal(LegacyJson, File.ReadAllText(original));
    }

    [Fact]
    public void MigrationPreservesOriginalAndMakesBackup()
    {
        using var temp = new TemporaryDirectory();
        string original = temp.WriteText("old.json", LegacyJson.Replace("\"5\"", "\"4\""));
        var store = new ProjectStore(temp.GetPath("projects"));
        Mod migrated = store.Load(original, isExternalFile: true);

        Assert.Equal(Mod.MOD_STUCTURE_ITERATION, migrated.ModStructureIteration);
        Assert.Contains("\"4\"", File.ReadAllText(original));
        Assert.Single(Directory.GetFiles(store.DirectoryPath, "*_backup_*.json"));
        Assert.Equal("5", store.Load("Test_Radio").ModStructureIteration);
    }

    [Fact]
    public void LegacySettingsMigrateToUserDirectory()
    {
        using var temp = new TemporaryDirectory();
        const string oldConfig = "{\"ConfigVersion\":\"0.1\",\"AskForConversionConfirm\":false,\"AutoSaveIsEnabled\":false,\"ModDefaultLanguage\":6}";
        string legacy = temp.WriteText("legacy/config.json", oldConfig);
        string current = temp.GetPath("config/config.json");

        AppConfig config = AppConfig.Load(current, legacy);
        Assert.False(config.AskForConversionConfirm);
        Assert.False(config.AutoSaveIsEnabled);
        Assert.Equal(GameLanguages.DefaultLanguages.Russian, config.ModDefaultLanguage);
        Assert.Equal("0.2", config.ConfigVersion);
        Assert.Equal(oldConfig, File.ReadAllText(legacy));
        Assert.False(AppConfig.Load(current).AutoSaveIsEnabled);
        Assert.Equal(string.Empty, config.FfmpegDirectory);
        Assert.Equal(string.Empty, config.ExportDirectory);
        Assert.Equal(9m, config.VorbisQuality);
        Assert.Equal(-2m, config.ConversionGainDb);
        config.VorbisQuality = 8.5m;
        config.ConversionGainDb = -3.5m;
        config.FfmpegDirectory = temp.GetPath("FFmpeg binaries");
        config.ExportDirectory = temp.GetPath("Victoria 3 mods");
        config.Save();
        AppConfig reopened = AppConfig.Load(current);
        Assert.Equal(config.FfmpegDirectory, reopened.FfmpegDirectory);
        Assert.Equal(config.ExportDirectory, reopened.ExportDirectory);
        Assert.Equal(8.5m, reopened.VorbisQuality);
        Assert.Equal(-3.5m, reopened.ConversionGainDb);
    }

    [Fact]
    public void FormattingRetainsLegacyIdentifierRules()
    {
        Assert.Equal("Radio_Tapok_Muzyka", StringHelpers.FormatString("Radio Tapok - Музыка!"));
        Assert.Equal("Russian", GameLanguages.FromIngameId("l_russian"));
        Assert.Equal("Brazilian Portuguese", GameLanguages.FromIngameId("l_braz_por"));
    }

    [Fact]
    public void MetadataUpdateRenamesProjectAndProtectsExistingProject()
    {
        using var temp = new TemporaryDirectory();
        var store = new ProjectStore(temp.GetPath("projects"));
        var project = new Mod("Old name", "Description", "1.0");
        store.Save(project);
        store.Save(new Mod("Existing project", "Other project", "1.5"));

        store.UpdateMetadata(project, "New name", "Updated", "2.0", GameLanguages.DefaultLanguages.Russian);
        Assert.False(File.Exists(store.GetPath("Old name")));
        Assert.Equal("2.0", store.Load("New_name").Version);
        Assert.Equal(GameLanguages.DefaultLanguages.Russian, store.Load("New_name").DefaultLanguage);

        Assert.Throws<IOException>(() => store.UpdateMetadata(project, "Existing project", "Overwrite", "3.0", GameLanguages.DefaultLanguages.English));
        Assert.Equal("New name", project.Name);
        Assert.Equal("Other project", store.Load("Existing_project").Description);
    }

    [Fact]
    public void ExternalProjectPreviewDoesNotMigrateOrOverwriteSavedProject()
    {
        using var temp = new TemporaryDirectory();
        var store = new ProjectStore(temp.GetPath("projects"));
        store.Save(new Mod("Test Radio", "Existing save", "2.0"));
        string original = temp.WriteText("old.json", LegacyJson.Replace("\"5\"", "\"4\""));
        Mod preview = store.Load(original, isExternalFile: true, persistMigration: false);

        Assert.Equal("5", preview.ModStructureIteration);
        Assert.Equal("Legacy project", preview.Description);
        Assert.Equal("Existing save", store.Load("Test_Radio").Description);
        Assert.Empty(Directory.GetFiles(store.DirectoryPath, "*_backup_*.json"));
        Assert.Contains("\"4\"", File.ReadAllText(original));
    }
}
