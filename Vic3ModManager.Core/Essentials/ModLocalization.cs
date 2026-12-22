using System.Text.RegularExpressions;

namespace Vic3ModManager.Essentials;

internal sealed class ModLocalization
{
    private static readonly Regex Header = new(@"^\s*(l_[\w]+)\s*:\s*(?:#.*)?$", RegexOptions.CultureInvariant);
    private static readonly Regex Entry = new("^\\s*([^\\s:#]+)\\s*:\\s*(?:\\d+\\s*)?\"((?:\\\\.|[^\"\\\\])*)\"\\s*(?:#.*)?$",
        RegexOptions.CultureInvariant);

    public Dictionary<string, Dictionary<string, string>> Languages { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void ReadFile(string path)
    {
        Dictionary<string, string>? values = null;
        string? language = null;
        int lineNumber = 0;
        foreach (string originalLine in File.ReadLines(path))
        {
            lineNumber++;
            string line = originalLine.TrimStart('\uFEFF');
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith('#')) continue;

            Match header = Header.Match(line);
            if (header.Success)
            {
                language = GameLanguages.NormalizeName(header.Groups[1].Value);
                if (!Languages.TryGetValue(language, out values))
                {
                    values = new Dictionary<string, string>(StringComparer.Ordinal);
                    Languages.Add(language, values);
                }
                continue;
            }

            Match entry = Entry.Match(line);
            if (values is null || !entry.Success)
            {
                throw new InvalidDataException($"{path}:{lineNumber}: Invalid localization entry.");
            }

            string key = entry.Groups[1].Value;
            string translation = ParadoxText.Unescape(entry.Groups[2].Value);
            if (values.TryGetValue(key, out string? previous) && previous != translation)
            {
                throw new InvalidDataException($"{path}:{lineNumber}: Conflicting translation for '{key}' in {language}.");
            }

            values[key] = translation;
        }
    }

    public LocalizableTextEntry GetEntry(string key)
    {
        return new LocalizableTextEntry(key)
        {
            Translations = Languages.Where(language => language.Value.ContainsKey(key))
                .Select(language => new Translation(language.Key, language.Value[key])).ToList()
        };
    }

    public IEnumerable<string> Keys => Languages.Values.SelectMany(language => language.Keys).Distinct(StringComparer.Ordinal);
}
