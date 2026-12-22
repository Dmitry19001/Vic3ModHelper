namespace Vic3ModManager;

public sealed record GameLanguageOption(GameLanguages.DefaultLanguages Value, string? CustomName = null)
{
    public override string ToString() => Value == GameLanguages.DefaultLanguages.Custom && !string.IsNullOrWhiteSpace(CustomName)
        ? $"Custom ({CustomName})" : GameLanguages.ToString(Value);
    public static GameLanguageOption[] GetAll(string? customName = null) => Enum.GetValues<GameLanguages.DefaultLanguages>()
        .Select(value => new GameLanguageOption(value, value == GameLanguages.DefaultLanguages.Custom ? customName : null)).ToArray();
}
