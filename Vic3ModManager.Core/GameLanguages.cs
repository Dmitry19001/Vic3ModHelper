using System;

namespace Vic3ModManager
{
    // Need to convert DefaultLanguages to ingame id for localization.
    // English: "l_english" etc.
    public static class GameLanguages
    {
        // Here are all the languages that are supported by the game.
        // l_english: "English"
        // l_braz_por: "Português do Brasil"
        // l_french: "Français"
        // l_german: "Deutsch"
        // l_polish: "Polski"
        // l_russian: "Русский"
        // l_spanish: "Español"
        // l_japanese: "日本語"
        // l_simp_chinese: "中文"
        // l_korean: "한국어"
        // l_turkish: "Türkçe"
        public enum DefaultLanguages
        {
            Custom,
            English,
            BrazilianPortuguese,
            French,
            German,
            Polish,
            Russian,
            Spanish,
            Japanese,
            SimplifiedChinese,
            Korean,
            Turkish
        }

        public static string? ToIngameId(this DefaultLanguages language)
        {
            return language switch
            {
                DefaultLanguages.English => "l_english",
                DefaultLanguages.BrazilianPortuguese => "l_braz_por",
                DefaultLanguages.French => "l_french",
                DefaultLanguages.German => "l_german",
                DefaultLanguages.Polish => "l_polish",
                DefaultLanguages.Russian => "l_russian",
                DefaultLanguages.Spanish => "l_spanish",
                DefaultLanguages.Japanese => "l_japanese",
                DefaultLanguages.SimplifiedChinese => "l_simp_chinese",
                DefaultLanguages.Korean => "l_korean",
                DefaultLanguages.Turkish => "l_turkish",
                _ => null,
            };
        }

        public static string CustomToIngameId(string customLang) => ToIngameId(customLang);

        public static string ToIngameId(string? language)
        {
            string name = (language ?? string.Empty).Trim();
            string? builtIn = ToDefaultLanguage(name).ToIngameId();
            if (builtIn is not null) return builtIn;
            string suffix = name.StartsWith("l_", StringComparison.OrdinalIgnoreCase) ? name[2..] : name;
            return "l_" + suffix.ToLowerInvariant();
        }

        public static string NormalizeName(string? language)
        {
            string id = ToIngameId(language);
            string name = FromIngameId(id);
            return ToIngameId(name) == id ? name : id;
        }

        public static bool SameLanguage(string? first, string? second) => ToIngameId(first) == ToIngameId(second);

        public static string GetProjectDefaultName(Mod? project) => project?.DefaultLanguage == DefaultLanguages.Custom
            && !string.IsNullOrWhiteSpace(project.CustomDefaultLanguage)
            ? NormalizeName(project.CustomDefaultLanguage)
            : ToString(project?.DefaultLanguage ?? DefaultLanguages.English);

        public static string FromIngameId(string languageId)
        {
            foreach (DefaultLanguages language in Enum.GetValues(typeof(DefaultLanguages)))
            {
                if (string.Equals(language.ToIngameId(), languageId, StringComparison.OrdinalIgnoreCase))
                {
                    return ToString(language);
                }
            }

            return languageId.StartsWith("l_", StringComparison.OrdinalIgnoreCase)
                ? languageId.Substring(2)
                : languageId;
        }

        // Simple method to convert the enum to a string.
        // When app localization is implemented, this will be redone.
        public static string ToString(this DefaultLanguages language)
        {
            return language switch
            {
                DefaultLanguages.Custom => "Custom",
                DefaultLanguages.English => "English",
                DefaultLanguages.BrazilianPortuguese => "Brazilian Portuguese",
                DefaultLanguages.French => "French",
                DefaultLanguages.German => "German",
                DefaultLanguages.Polish => "Polish",
                DefaultLanguages.Russian => "Russian",
                DefaultLanguages.Spanish => "Spanish",
                DefaultLanguages.Japanese => "Japanese",
                DefaultLanguages.SimplifiedChinese => "Simplified Chinese",
                DefaultLanguages.Korean => "Korean",
                DefaultLanguages.Turkish => "Turkish",
                _ => language.ToString(),// Return the enum name for unknown values
            };
        }

        public static DefaultLanguages ToDefaultLanguage(string? languageString)
        {
            string name = (languageString ?? string.Empty).Trim();
            foreach (DefaultLanguages language in Enum.GetValues<DefaultLanguages>())
            {
                string? id = language.ToIngameId();
                if (id is null) continue;
                if (name.Equals(ToString(language), StringComparison.OrdinalIgnoreCase) ||
                    name.Equals(language.ToString(), StringComparison.OrdinalIgnoreCase) ||
                    name.Equals(id, StringComparison.OrdinalIgnoreCase) ||
                    name.Equals(id[2..], StringComparison.OrdinalIgnoreCase)) return language;
            }
            return DefaultLanguages.Custom;
        }

    }
}
