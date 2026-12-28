using System.Globalization;
using System.Text.Json;

namespace Vic3ModManager;

/// <summary>Presentation strings only. Game identifiers and project data always use GameLanguages.</summary>
public static class UiText
{
    private static readonly Dictionary<string, Dictionary<string, string>> Catalog = LoadCatalog();

    private static Dictionary<string, Dictionary<string, string>> LoadCatalog()
    {
        using var stream = typeof(UiText).Assembly.GetManifestResourceStream("Vic3ModManager.Interface.json")
            ?? throw new InvalidDataException("Missing interface translations.");
        return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
    }

    public static string Language { get; private set; } = "en";
    public static IEnumerable<string> Keys => Catalog.Keys;

    public static string ResolveLanguage(string? code) => code?.Split('-', '_')[0].ToLowerInvariant() switch
    {
        "ru" => "ru",
        "fi" => "fi",
        _ => "en"
    };

    public static void SetLanguage(string? code) => Language = ResolveLanguage(code);

    public static string Get(string key, string language)
    {
        var entry = Catalog[key];
        return entry.GetValueOrDefault(language) ?? entry["en"];
    }

    public static string Tr(string key) => Get(key, Language);

    public static string Tr(string key, params object?[] values) =>
        string.Format(CultureInfo.CurrentCulture, Tr(key), values);
}
