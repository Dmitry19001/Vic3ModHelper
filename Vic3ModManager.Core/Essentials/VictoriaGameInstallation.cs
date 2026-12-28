using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace Vic3ModManager.Essentials;

public sealed record VictoriaGameInstallation(string RootDirectory, string FmodLibrary)
{
    public override string ToString() => RootDirectory;
}

public static class VictoriaGameDiscovery
{
    private const string AppId = "529340";
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static IReadOnlyList<VictoriaGameInstallation> Find(string? rememberedDirectory = null, IEnumerable<string>? steamRoots = null)
    {
        if (TryValidate(rememberedDirectory) is { } remembered) return [remembered];
        var installations = new List<VictoriaGameInstallation>();
        var visited = new HashSet<string>(PathComparer);
        foreach (string steamRoot in (steamRoots ?? GetSteamRoots()).Where(Directory.Exists))
        {
            var libraries = new List<string> { steamRoot };
            Dictionary<string, object> vdf = ReadKeyValues(Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf"));
            if (vdf.GetValueOrDefault("libraryfolders") is Dictionary<string, object> configured)
            {
                foreach (var entry in configured.Where(entry => int.TryParse(entry.Key, out _)))
                {
                    string? path = entry.Value is Dictionary<string, object> library ? library.GetValueOrDefault("path") as string : entry.Value as string;
                    if (!string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path)) libraries.Add(path);
                }
            }
            foreach (string library in libraries.Where(Directory.Exists).Distinct(PathComparer))
            {
                string apps = Path.Combine(library, "steamapps");
                Dictionary<string, object> manifest = ReadKeyValues(Path.Combine(apps, $"appmanifest_{AppId}.acf"));
                string? installDir = (manifest.GetValueOrDefault("AppState") as Dictionary<string, object>)?.GetValueOrDefault("installdir") as string;
                if (!string.IsNullOrWhiteSpace(installDir) && installDir != "." && installDir != ".." &&
                    !installDir.Contains('/') && !installDir.Contains('\\') && !Path.IsPathRooted(installDir))
                    Add(Path.Combine(apps, "common", installDir));
                Add(Path.Combine(apps, "common", "Victoria 3"));
            }
        }
        return installations;

        void Add(string path)
        {
            if (TryValidate(path) is { } candidate && visited.Add(candidate.RootDirectory)) installations.Add(candidate);
        }
    }

    public static VictoriaGameInstallation Validate(string gameRoot)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameRoot));
        root = ExportDestination.ResolveLinks(root);
        string binaries = Path.Combine(root, "binaries");
        string executable = Path.Combine(binaries, OperatingSystem.IsWindows() ? "victoria3.exe" : "victoria3");
        if (!File.Exists(executable) || !Directory.Exists(Path.Combine(root, "game")))
            throw new InvalidDataException("Select the Victoria 3 installation root containing its binaries and game directories.");
        string library = Path.Combine(binaries, OperatingSystem.IsWindows() ? "fmod.dll" : "libfmod.so");
        if (!File.Exists(library) && OperatingSystem.IsLinux())
            library = Directory.EnumerateFiles(binaries, "libfmod.so.*").OrderByDescending(path => path, StringComparer.Ordinal).FirstOrDefault() ?? library;
        if (!File.Exists(library)) throw new FileNotFoundException("The installation does not contain a native FMOD Core library.", library);
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64 || !IsNativeX64(library))
            throw new InvalidDataException("The FMOD library must match the application's native x64 operating system and architecture.");
        return new VictoriaGameInstallation(root, library);
    }

    private static VictoriaGameInstallation? TryValidate(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return null;
        try { return Validate(directory); }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    private static bool IsNativeX64(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (reader.BaseStream.Length < 64) return false;
        if (OperatingSystem.IsWindows())
        {
            if (reader.ReadUInt16() != 0x5a4d) return false;
            reader.BaseStream.Position = 0x3c;
            int offset = reader.ReadInt32();
            if (offset < 0 || offset > reader.BaseStream.Length - 6) return false;
            reader.BaseStream.Position = offset;
            return reader.ReadUInt32() == 0x4550 && reader.ReadUInt16() == 0x8664;
        }
        if (!OperatingSystem.IsLinux() || reader.ReadUInt32() != 0x464c457f || reader.ReadByte() != 2 || reader.ReadByte() != 1) return false;
        reader.BaseStream.Position = 18;
        return reader.ReadUInt16() == 62;
    }

    private static IEnumerable<string> GetSteamRoots()
    {
        if (OperatingSystem.IsWindows())
        {
            foreach (string path in GetWindowsSteamRoots()) yield return path;
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam");
            yield break;
        }
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string? xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrWhiteSpace(xdg) && Path.IsPathFullyQualified(xdg)) yield return Path.Combine(xdg, "Steam");
        yield return Path.Combine(home, ".local", "share", "Steam");
        yield return Path.Combine(home, ".steam", "steam");
        yield return Path.Combine(home, ".steam", "root");
        yield return Path.Combine(home, ".steam", "debian-installation");
        string flatpak = Path.Combine(home, ".var", "app", "com.valvesoftware.Steam");
        yield return Path.Combine(flatpak, ".local", "share", "Steam");
        yield return Path.Combine(flatpak, ".steam", "steam");
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<string> GetWindowsSteamRoots()
    {
        foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            string? path = null;
            try
            {
                using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view);
                using RegistryKey? steam = baseKey.OpenSubKey(@"Software\Valve\Steam");
                path = (steam?.GetValue("SteamPath") ?? steam?.GetValue("InstallPath")) as string;
            }
            catch (Exception exception) when (exception is System.Security.SecurityException or IOException or UnauthorizedAccessException) { }
            if (!string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path)) yield return path;
        }
    }

    private static Dictionary<string, object> ReadKeyValues(string path)
    {
        if (!File.Exists(path)) return new(StringComparer.OrdinalIgnoreCase);
        try
        {
            string[] tokens = Regex.Matches(File.ReadAllText(path), "//[^\\r\\n]*|\"(?:\\\\.|[^\"\\\\])*\"|[{}]|[^\\s{}\"]+")
                .Select(match => match.Value).Where(value => !value.StartsWith("//", StringComparison.Ordinal)).ToArray();
            int index = 0;
            return ReadBlock(tokens, ref index);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException) { return new(StringComparer.OrdinalIgnoreCase); }
    }

    private static Dictionary<string, object> ReadBlock(string[] tokens, ref int index)
    {
        var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        while (index < tokens.Length)
        {
            string key = tokens[index++];
            if (key == "}") break;
            if (key == "{" || index == tokens.Length || tokens[index] == "}") throw new InvalidDataException("Malformed Steam KeyValues file.");
            string value = tokens[index++];
            values[Unquote(key)] = value == "{" ? ReadBlock(tokens, ref index) : Unquote(value);
        }
        return values;
    }

    private static string Unquote(string value) => value.StartsWith('"') && value.EndsWith('"')
        ? value[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\") : value;
}
