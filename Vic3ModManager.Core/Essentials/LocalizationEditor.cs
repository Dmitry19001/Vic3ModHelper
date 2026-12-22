namespace Vic3ModManager.Essentials;

public sealed record LocalizationRow(string Key, IReadOnlyDictionary<string, string[]> Translations);

public static class LocalizationEditor
{
    public static IReadOnlyList<string> GetLanguages(Mod project) => project.LocalizationLanguages
        .Concat(MusicProjectEntries.Localizations(project).SelectMany(entry => entry.Translations).Select(translation => translation.Language))
        .Select(GameLanguages.NormalizeName).Distinct(StringComparer.Ordinal).ToArray();

    public static IReadOnlyList<LocalizationRow> GetRows(Mod project) => MusicProjectEntries.Localizations(project).Distinct()
        .GroupBy(entry => entry.Key, StringComparer.Ordinal)
        .Select(group => new LocalizationRow(group.Key, group.SelectMany(entry => entry.Translations)
            .GroupBy(translation => GameLanguages.NormalizeName(translation.Language), StringComparer.Ordinal)
            .ToDictionary(language => language.Key, language => language.Select(translation => translation.Text ?? string.Empty)
                .Distinct(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal))).ToArray();

    public static string ValidateLanguageName(Mod project, string name, string? replacing = null)
    {
        string normalized = GameLanguages.NormalizeName(name);
        GetValidLanguageId(normalized);
        if (GetLanguages(project).Any(language => GameLanguages.SameLanguage(language, normalized) &&
            (replacing is null || !GameLanguages.SameLanguage(language, replacing))))
            throw new ArgumentException($"The language '{normalized}' already exists.");
        return normalized;
    }

    public static string AddLanguage(Mod project, string name)
    {
        string language = ValidateLanguageName(project, name);
        project.LocalizationLanguages = GetLanguages(project).Append(language).ToList();
        return language;
    }

    public static string RenameLanguage(Mod project, string previous, string name)
    {
        string oldLanguage = RequireLanguage(project, previous);
        string language = ValidateLanguageName(project, name, oldLanguage);
        if (oldLanguage == language) return language;
        string[] columns = GetLanguages(project).Select(column => column == oldLanguage ? language : column).ToArray();
        foreach (LocalizableTextEntry entry in MusicProjectEntries.Localizations(project).Distinct())
        {
            foreach (Translation translation in entry.Translations.Where(value => GameLanguages.SameLanguage(value.Language, oldLanguage)))
                translation.Language = language;
        }
        project.LocalizationLanguages = columns.ToList();
        if (GameLanguages.SameLanguage(GameLanguages.GetProjectDefaultName(project), oldLanguage)) SetDefaultLanguage(project, language);
        return language;
    }

    public static void DeleteLanguage(Mod project, string name)
    {
        string language = RequireLanguage(project, name);
        string[] remaining = GetLanguages(project).Where(column => column != language).ToArray();
        foreach (LocalizableTextEntry entry in MusicProjectEntries.Localizations(project).Distinct())
            entry.Translations.RemoveAll(translation => GameLanguages.SameLanguage(translation.Language, language));
        project.LocalizationLanguages = remaining.ToList();
        if (remaining.Length > 0 && GameLanguages.SameLanguage(GameLanguages.GetProjectDefaultName(project), language))
            SetDefaultLanguage(project, remaining[0]);
    }

    public static bool SetTranslation(Mod project, string key, string language, string text)
    {
        string column = RequireLanguage(project, language);
        LocalizableTextEntry[] entries = MusicProjectEntries.Localizations(project).Distinct().Where(entry => entry.Key == key).ToArray();
        if (entries.Length == 0) throw new ArgumentException($"Localization key '{key}' was not found.");
        return SetTranslations(entries, column, text);
    }

    internal static bool SetTranslations(IEnumerable<LocalizableTextEntry> entries, string language, string text)
    {
        ValidateText(text);
        bool changed = false;
        foreach (LocalizableTextEntry entry in entries)
        {
            Translation[] matches = entry.Translations.Where(translation => GameLanguages.SameLanguage(translation.Language, language)).ToArray();
            if (matches.Length == 1 && matches[0].Text == text) continue;
            if (matches.Length == 0) entry.Translations.Add(new Translation(language, text));
            else
            {
                matches[0].Text = text;
                int firstIndex = entry.Translations.IndexOf(matches[0]);
                for (int index = entry.Translations.Count - 1; index > firstIndex; index--)
                    if (GameLanguages.SameLanguage(entry.Translations[index].Language, language)) entry.Translations.RemoveAt(index);
            }
            changed = true;
        }
        return changed;
    }

    internal static string GetValidLanguageId(string name)
    {
        string id = GameLanguages.ToIngameId(name);
        string suffix = id[2..];
        if (string.IsNullOrEmpty(suffix) || suffix.Any(character => !char.IsLetterOrDigit(character) && character != '_') ||
            MusicProjectEntries.PortableFileStem(suffix) != suffix)
            throw new ArgumentException($"Invalid localization language '{name}'. Use a game language or an identifier containing letters, digits and underscores.");
        return id;
    }

    internal static void ValidateText(string text)
    {
        if (text.Any(character => char.IsControl(character) && character is not ('\r' or '\n' or '\t')))
            throw new ArgumentException("The translation contains an unsupported control character.");
    }

    private static string RequireLanguage(Mod project, string name)
    {
        string language = GameLanguages.NormalizeName(name);
        if (!GetLanguages(project).Contains(language, StringComparer.Ordinal))
            throw new ArgumentException($"Localization language '{name}' was not found.");
        return language;
    }

    private static void SetDefaultLanguage(Mod project, string language)
    {
        project.DefaultLanguage = GameLanguages.ToDefaultLanguage(language);
        project.CustomDefaultLanguage = project.DefaultLanguage == GameLanguages.DefaultLanguages.Custom ? language : null;
    }
}
