using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text;
using Vic3ModManager.Essentials;

namespace Vic3ModManager;

public sealed class ProjectStore(string directory, string? legacyDirectory = null)
{
    private static readonly JsonSerializerSettings SerializerSettings = new()
    {
        Formatting = Formatting.Indented,
        NullValueHandling = NullValueHandling.Ignore
    };

    public string DirectoryPath { get; } = Path.GetFullPath(directory);
    public string? LegacyDirectoryPath { get; } = legacyDirectory is null ? null : Path.GetFullPath(legacyDirectory);

    public string[] GetAvailableMods()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddNames(DirectoryPath, names);
        if (LegacyDirectoryPath is not null) AddNames(LegacyDirectoryPath, names);
        return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static void AddNames(string path, HashSet<string> names)
    {
        if (!Directory.Exists(path)) return;
        foreach (string file in Directory.EnumerateFiles(path, "*.json"))
        {
            if (!IsBackup(file)) names.Add(Path.GetFileNameWithoutExtension(file));
        }
    }

    public static bool IsBackup(string path) => System.Text.RegularExpressions.Regex.IsMatch(
        Path.GetFileName(path), @"_backup_\d{8}_\d{6}_\d{3}_[a-fA-F0-9]{32}\.json$");

    public string GetPath(string modName)
    {
        string fileName = StringHelpers.FormatString(modName);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new ArgumentException("The mod name must produce a valid project filename.", nameof(modName));
        }

        return Path.Combine(DirectoryPath, fileName + ".json");
    }

    public void Save(Mod mod)
    {
        ArgumentNullException.ThrowIfNull(mod);
        SaveToFile(mod, GetPath(mod.Name));
    }

    public void UpdateMetadata(Mod mod, string name, string description, string version,
        GameLanguages.DefaultLanguages defaultLanguage)
    {
        string oldPath = GetPath(mod.Name);
        string newPath = GetPath(name);
        bool pathChanged = !string.Equals(oldPath, newPath, OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        if (pathChanged && File.Exists(newPath))
        {
            throw new IOException($"A saved project already exists at '{newPath}'.");
        }

        var original = (mod.Name, mod.Description, mod.Version, mod.DefaultLanguage, mod.CustomDefaultLanguage);
        (mod.Name, mod.Description, mod.Version, mod.DefaultLanguage) = (name, description, version, defaultLanguage);
        if (defaultLanguage != GameLanguages.DefaultLanguages.Custom) mod.CustomDefaultLanguage = null;
        try
        {
            Save(mod);
        }
        catch
        {
            (mod.Name, mod.Description, mod.Version, mod.DefaultLanguage, mod.CustomDefaultLanguage) = original;
            throw;
        }

        if (pathChanged && File.Exists(oldPath)) File.Delete(oldPath);
    }

    public static void SaveToFile(Mod mod, string filePath)
    {
        ArgumentNullException.ThrowIfNull(mod);
        string json = JsonConvert.SerializeObject(mod, SerializerSettings);
        AtomicFile.WriteAllText(filePath, json, Encoding.UTF8);
    }

    public static Mod Copy(Mod mod)
    {
        ArgumentNullException.ThrowIfNull(mod);
        string json = JsonConvert.SerializeObject(mod, SerializerSettings);
        return JsonConvert.DeserializeObject<Mod>(json) ?? throw new InvalidDataException("Unable to copy the project.");
    }

    public Mod Load(string file, bool isExternalFile = false, bool persistMigration = true)
    {
        string source = isExternalFile ? Path.GetFullPath(file) : FindSavedProject(file);
        string json = File.ReadAllText(source);
        JObject document = JObject.Parse(json);
        if (document.GetValue(nameof(Mod.MusicAlbums), StringComparison.OrdinalIgnoreCase) is not JArray)
        {
            throw new InvalidDataException($"'{source}' is missing the music albums collection of a Vic3ModManager project.");
        }

        string? iteration = (string?)document.GetValue(nameof(Mod.ModStructureIteration), StringComparison.OrdinalIgnoreCase);
        if (iteration is not (null or "1" or "2" or "3" or "4" or Mod.MOD_STUCTURE_ITERATION))
            throw new InvalidDataException($"Unsupported project version '{iteration}'. Open this file with a compatible version of Vic3ModHelper. The original was left unchanged.");

        Mod mod = document.ToObject<Mod>() ?? throw new InvalidDataException($"Unable to read project '{source}'.");

        if (mod.ModStructureIteration != Mod.MOD_STUCTURE_ITERATION)
        {
            if (persistMigration)
            {
                Directory.CreateDirectory(DirectoryPath);
                Backup(source);
                string destination = GetPath(mod.Name);
                if (File.Exists(destination) && !string.Equals(source, destination, OperatingSystem.IsWindows()
                        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                {
                    Backup(destination);
                }
            }
            mod.ModStructureIteration = Mod.MOD_STUCTURE_ITERATION;
            if (persistMigration) Save(mod);
        }

        return mod;
    }

    private void Backup(string source)
    {
        string backup = Path.Combine(DirectoryPath,
            $"{Path.GetFileNameWithoutExtension(source)}_backup_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid():N}.json");
        File.Copy(source, backup);
    }

    private string FindSavedProject(string name)
    {
        if (Path.GetFileName(name) != name || name.Contains('\\'))
        {
            throw new ArgumentException("Select a saved project by its filename.", nameof(name));
        }

        string preferred = Path.Combine(DirectoryPath, name + ".json");
        if (File.Exists(preferred) || LegacyDirectoryPath is null) return preferred;
        string legacy = Path.Combine(LegacyDirectoryPath, name + ".json");
        return File.Exists(legacy) ? legacy : preferred;
    }
}
