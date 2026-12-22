using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Vic3ModManager.Essentials;

public sealed record InstalledMusicMod(string Name, string Version, string DirectoryPath)
{
    public override string ToString() => string.IsNullOrWhiteSpace(Version) ? Name : $"{Name} ({Version})";
}

public static class InstalledModDiscovery
{
    public static IReadOnlyList<InstalledMusicMod> Find(IEnumerable<string> searchDirectories)
    {
        var mods = new List<InstalledMusicMod>();
        var visited = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (string directory in searchDirectories.Where(Directory.Exists))
        {
            try
            {
                string root = new DirectoryInfo(directory).ResolveLinkTarget(true)?.FullName ?? Path.GetFullPath(directory);
                if (!visited.Add(root)) continue;
                foreach (string folder in Directory.EnumerateDirectories(root))
                {
                    string metadata = Path.Combine(folder, ".metadata", "metadata.json");
                    if (!File.Exists(metadata) || !Directory.Exists(Path.Combine(folder, "music"))) continue;
                    try
                    {
                        JObject document = JObject.Parse(File.ReadAllText(metadata));
                        string name = (string?)document["name"] ?? Path.GetFileName(folder);
                        mods.Add(new InstalledMusicMod(name, (string?)document["version"] ?? string.Empty, folder));
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidCastException)
                    {
                        // An unreadable or malformed subscription can still be selected manually for diagnostics.
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Other installation directories and manual folder selection remain available.
            }
        }

        return mods.OrderBy(mod => mod.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
