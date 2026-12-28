using Avalonia;
using Avalonia.Controls;

namespace Vic3ModManager;

internal sealed record InterfaceLanguage(string Code, string NativeName)
{
    private static ResourceDictionary? current;

    internal static readonly InterfaceLanguage[] Options =
    [
        new("en", "English"),
        new("ru", "Русский"),
        new("fi", "Suomi")
    ];

    public override string ToString() => NativeName;

    internal static void Apply(string code)
    {
        UiText.SetLanguage(code);
        var resources = new ResourceDictionary();
        foreach (string key in UiText.Keys)
            resources["Ui." + key] = UiText.Tr(key);
        var dictionaries = Application.Current!.Resources.MergedDictionaries;
        if (current is null) dictionaries.Add(resources);
        else dictionaries[dictionaries.IndexOf(current)] = resources;
        current = resources;
    }
}
