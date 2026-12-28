namespace Vic3ModManager;

public sealed record GameLanguageOption(GameLanguages.DefaultLanguages Value, string? CustomName = null)
{
    public string ProjectName => CustomName ?? GameLanguages.ToString(Value);

    public override string ToString() => !string.IsNullOrWhiteSpace(CustomName)
        ? Tr("CustomName", CustomName) : Tr(Value.ToString());

    public static string DisplayName(string name)
    {
        var value = GameLanguages.ToDefaultLanguage(name);
        return value == GameLanguages.DefaultLanguages.Custom ? name : Tr(value.ToString());
    }

    public static GameLanguageOption[] GetAll(string? customName = null) => Enum.GetValues<GameLanguages.DefaultLanguages>()
        .Select(value => new GameLanguageOption(value, value == GameLanguages.DefaultLanguages.Custom ? customName : null)).ToArray();
}
