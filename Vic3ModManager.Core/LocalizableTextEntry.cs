using System.Collections.Generic;

namespace Vic3ModManager
{
    public class LocalizableTextEntry
    {
        public string Key { get; set; }
        public List<Translation> Translations { get; set; } = [];

        public LocalizableTextEntry(string key)
        {
            Key = key;

            SetTranslation(key);
        }

        public void SetTranslation(string translation, string? language = null, int index = 0)
        {
            language ??= GameLanguages.GetProjectDefaultName(ModManager.CurrentMod);

            if (index >= Translations.Count)
            {
                Translations.Add(new Translation(language, translation));
            }
            else
            {
                Translations[index] = new Translation(language, translation);
            }
        }

        public override string ToString() => ToStringByLanguage(GameLanguages.GetProjectDefaultName(ModManager.CurrentMod));

        public string ToStringByLanguage(string language)
        {
            foreach (var translation in Translations)
            {
                if (GameLanguages.SameLanguage(translation.Language, language))
                {
                    return translation.Text;
                }
            }

            return Key;
        }
    }
}
