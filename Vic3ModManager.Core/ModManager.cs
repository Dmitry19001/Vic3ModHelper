namespace Vic3ModManager;

public static class ModManager
{
    private static readonly ProjectStore Projects = new(ApplicationPaths.ForCurrentUser().ProjectsDirectory,
        Path.Combine(Environment.CurrentDirectory, "Mods"));

    public static event EventHandler? OnModSwitched;
    public static Mod? CurrentMod { get; private set; }
    public static List<Mod> AllMods { get; } = [];

    public static void AddMod(Mod mod)
    {
        ArgumentNullException.ThrowIfNull(mod);
        AllMods.Add(mod);
    }

    public static void RemoveMod(Mod mod)
    {
        AllMods.Remove(mod);
        if (CurrentMod == mod)
        {
            CurrentMod = AllMods.LastOrDefault();
            OnModSwitched?.Invoke(null, EventArgs.Empty);
        }
    }

    public static void SwitchMod(Mod mod)
    {
        if (!AllMods.Contains(mod)) return;
        CurrentMod = mod;
        OnModSwitched?.Invoke(null, EventArgs.Empty);
    }

    public static void ReplaceCurrentMod(Mod replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        int index = CurrentMod is null ? -1 : AllMods.IndexOf(CurrentMod);
        if (index < 0) throw new InvalidOperationException("There is no active project to replace.");
        AllMods[index] = replacement;
        CurrentMod = replacement;
        OnModSwitched?.Invoke(null, EventArgs.Empty);
    }

    public static string[] GetAvailableMods() => Projects.GetAvailableMods();

    public static void SaveCurrentMod()
    {
        if (CurrentMod is not null) Projects.Save(CurrentMod);
    }

    public static bool LoadMod(string file, bool isExternalFile = false)
    {
        Mod mod = Projects.Load(file, isExternalFile);
        AddMod(mod);
        SwitchMod(mod);
        return true;
    }

    public static void UpdateCurrentMod(string name, string description, string version,
        GameLanguages.DefaultLanguages defaultLanguage)
    {
        if (CurrentMod is not { } mod) return;
        Projects.UpdateMetadata(mod, name, description, version, defaultLanguage);
    }
}
