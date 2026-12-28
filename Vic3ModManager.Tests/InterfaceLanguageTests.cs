using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class InterfaceLanguageTests
{
    [Theory]
    [InlineData("ru-RU", "ru")]
    [InlineData("fi_FI", "fi")]
    [InlineData("FI", "fi")]
    [InlineData("en-US", "en")]
    [InlineData("unknown", "en")]
    [InlineData(null, "en")]
    public void ResolvesDesktopLanguage(string? code, string expected) =>
        Assert.Equal(expected, UiText.ResolveLanguage(code));

    [Fact]
    public void CatalogHasMatchingTranslationsAndFormatFields()
    {
        using var stream = typeof(UiText).Assembly.GetManifestResourceStream("Vic3ModManager.Interface.json")!;
        using var doc = JsonDocument.Parse(stream);
        static string[] Fields(string text) => Regex.Matches(text, @"\{[^}]+\}").Select(m => m.Value).Order().ToArray();
        var keys = new HashSet<string>();
        foreach (var item in doc.RootElement.EnumerateObject())
        {
            Assert.True(keys.Add(item.Name), item.Name);
            string english = item.Value.GetProperty("en").GetString()!;
            foreach (string code in new[] { "en", "ru", "fi" })
            {
                string text = item.Value.GetProperty(code).GetString()!;
                Assert.False(string.IsNullOrWhiteSpace(text), $"{item.Name} / {code}");
                Assert.Equal(Fields(english), Fields(text));
                Assert.Equal(text, UiText.Get(item.Name, code));
                _ = CompositeFormat.Parse(text);
            }
        }
        foreach (var language in Enum.GetValues<GameLanguages.DefaultLanguages>())
            Assert.Contains(language.ToString(), keys);
        Assert.Equal("Settings", UiText.Get("Settings", "unknown"));
    }

    [Fact]
    public void InterfacePreferenceMigratesWithoutChangingProjectDefaults()
    {
        using var temp = new TemporaryDirectory();
        string path = temp.WriteText("config.json", """{"ConfigVersion":"0.2","ModDefaultLanguage":6,"ConversionGainDb":-10.5}""");
        AppConfig config = AppConfig.Load(path);
        Assert.Equal("0.3", config.ConfigVersion);
        foreach (string language in new[] { "fi", "ru", "en" })
        {
            config.InterfaceLanguage = language;
            config.Save();
            config = AppConfig.Load(path);
            Assert.Equal(language, config.InterfaceLanguage);
            Assert.Equal(GameLanguages.DefaultLanguages.Russian, config.ModDefaultLanguage);
            Assert.Equal(-10.5m, config.ConversionGainDb);
        }
    }

    [Fact]
    public void FinnishAndRussianTranslationsSurviveExportAndReimport()
    {
        using var temp = new TemporaryDirectory();
        var project = new Mod("Radio", "Test", "1.0", defaultLanguage: GameLanguages.DefaultLanguages.Finnish);
        var album = MusicAlbumEditor.CreateAlbum(project, "Yö ja päivä");
        LocalizationEditor.AddLanguage(project, "Russian");
        LocalizationEditor.SetTranslation(project, album.Title.Key, "Russian", "Ночь и день");
        var store = new ProjectStore(temp.GetPath("projects"));
        store.Save(project);
        string directory = temp.GetPath("export");
        new ModExporter().Export(store.Load("Radio"), directory);
        foreach (string id in new[] { "finnish", "russian" })
        {
            string path = Path.Combine(directory, "localization", id, $"Radio_Music_l_{id}.yml");
            Assert.StartsWith($"l_{id}:", File.ReadAllText(path));
        }
        var result = new ModImporter().Import(directory);
        Assert.Empty(result.Warnings);
        var title = Assert.Single(result.Project.MusicAlbums).Title;
        Assert.Equal("Yö ja päivä", title.ToStringByLanguage("Finnish"));
        Assert.Equal("Ночь и день", title.ToStringByLanguage("Russian"));
    }
}
