namespace Vic3ModManager;

public sealed record ApplicationPaths(string ConfigurationDirectory, string DataDirectory, string CacheDirectory)
{
    private const string ApplicationName = "Vic3ModHelper";

    public string ConfigurationFile => Path.Combine(ConfigurationDirectory, "config.json");
    public string ProjectsDirectory => Path.Combine(DataDirectory, "Mods");

    public static ApplicationPaths ForCurrentUser()
    {
        if (OperatingSystem.IsWindows())
        {
            string roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ApplicationName);
            string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ApplicationName);
            return new ApplicationPaths(roaming, roaming, Path.Combine(local, "Cache"));
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new ApplicationPaths(
            Path.Combine(GetXdgDirectory("XDG_CONFIG_HOME", Path.Combine(home, ".config")), ApplicationName),
            Path.Combine(GetXdgDirectory("XDG_DATA_HOME", Path.Combine(home, ".local", "share")), ApplicationName),
            Path.Combine(GetXdgDirectory("XDG_CACHE_HOME", Path.Combine(home, ".cache")), ApplicationName));
    }

    public static string GetDefaultGameModDirectory()
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "Paradox Interactive", "Victoria 3", "mod");
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string data = GetXdgDirectory("XDG_DATA_HOME", Path.Combine(home, ".local", "share"));
        string native = Path.Combine(data, "Paradox Interactive", "Victoria 3", "mod");
        string flatpak = Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share",
            "Paradox Interactive", "Victoria 3", "mod");

        if (Directory.Exists(native)) return native;
        if (Directory.Exists(flatpak)) return flatpak;
        return native;
    }

    public static IEnumerable<string> GetInstalledModSearchDirectories()
    {
        yield return GetDefaultGameModDirectory();
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            yield return Path.Combine(programFiles, "Steam", "steamapps", "workshop", "content", "529340");
            yield break;
        }

        string data = GetXdgDirectory("XDG_DATA_HOME", Path.Combine(home, ".local", "share"));
        string flatpakData = Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share");
        yield return Path.Combine(data, "Paradox Interactive", "Victoria 3", "mod");
        yield return Path.Combine(flatpakData, "Paradox Interactive", "Victoria 3", "mod");
        yield return Path.Combine(data, "Steam", "steamapps", "workshop", "content", "529340");
        yield return Path.Combine(home, ".steam", "steam", "steamapps", "workshop", "content", "529340");
        yield return Path.Combine(flatpakData, "Steam", "steamapps", "workshop", "content", "529340");
    }

    private static string GetXdgDirectory(string variable, string fallback)
    {
        string? configured = Environment.GetEnvironmentVariable(variable);
        return !string.IsNullOrWhiteSpace(configured) && Path.IsPathFullyQualified(configured)
            ? configured
            : fallback;
    }
}
