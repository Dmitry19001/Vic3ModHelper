using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Vic3ModManager.Essentials;

public sealed record ModImportResult(Mod Project, IReadOnlyList<string> Warnings);

/// <summary>Reconstructs an editable music project from an existing Victoria 3 mod directory.</summary>
public sealed class ModImporter
{
    private const string MetadataPath = ".metadata/metadata.json";
    private const string CoverDirectory = "gfx/interface/illustrations/music_player";

    public ModImportResult Import(string modDirectory, CancellationToken cancellationToken = default)
    {
        string root = Path.GetFullPath(modDirectory);
        var extensions = new List<ScriptExtension>();
        var warnings = new List<string>();
        var consumedFiles = new HashSet<string>(StringComparer.Ordinal);
        JObject metadata = JObject.Parse(File.ReadAllText(ModRelativePath.Resolve(root, MetadataPath)));
        consumedFiles.Add(MetadataPath);

        ModLocalization localization = ReadLocalizations(root, consumedFiles);
        var entries = new Dictionary<string, LocalizableTextEntry>(StringComparer.Ordinal);
        string defaultLanguage = GetDefaultLanguage(localization);
        Dictionary<string, Song> tracks = ReadTracks(root, localization, entries, defaultLanguage, consumedFiles, warnings, extensions, cancellationToken);
        List<MusicAlbum> albums = ReadAlbums(root, tracks, localization, entries, defaultLanguage, consumedFiles, warnings, extensions);

        if (tracks.Count == 0 && albums.Count == 0)
        {
            throw new InvalidDataException($"No music definitions or categories were found in '{root}'.");
        }

        AddUnassignedTracks(albums, tracks, localization, entries, defaultLanguage, warnings);

        var project = new Mod(
            (string?)metadata["name"] ?? Path.GetFileName(root),
            (string?)metadata["short_description"] ?? string.Empty,
            (string?)metadata["version"] ?? "1.0",
            albums.ToArray(),
            GameLanguages.ToDefaultLanguage(defaultLanguage))
        {
            CustomDefaultLanguage = GameLanguages.ToDefaultLanguage(defaultLanguage) == GameLanguages.DefaultLanguages.Custom ? defaultLanguage : null,
            LocalizationLanguages = localization.Languages.Keys.ToList(),
            ImportedMetadata = metadata,
            ScriptExtensions = extensions,
            SourceModDirectory = root,
            AdditionalFiles = FindAdditionalFiles(root, consumedFiles),
            AdditionalLocalizationEntries = localization.Keys.Where(key => !entries.ContainsKey(key))
                .Select(localization.GetEntry).ToList()
        };

        return new ModImportResult(project, warnings.AsReadOnly());
    }

    private static ModLocalization ReadLocalizations(string root, HashSet<string> consumedFiles)
    {
        var localization = new ModLocalization();
        foreach (string folder in new[] { "localization", "localisation" })
        {
            foreach (string path in FindFiles(Path.Combine(root, folder), ".yml", recursive: true))
            {
                localization.ReadFile(path);
                consumedFiles.Add(ModRelativePath.GetRelativePath(root, path));
            }
        }

        return localization;
    }

    private static string GetDefaultLanguage(ModLocalization localization)
    {
        if (localization.Languages.ContainsKey("English")) return "English";
        if (localization.Languages.Count == 0) return "English";
        return localization.Languages.Keys.First();
    }

    private static LocalizableTextEntry ResolveTitle(string key, ModLocalization localization,
        Dictionary<string, LocalizableTextEntry> entries, string defaultLanguage, List<string> warnings)
    {
        if (entries.TryGetValue(key, out LocalizableTextEntry? existing)) return existing;

        LocalizableTextEntry title = localization.GetEntry(key);
        foreach (string language in localization.Languages.Keys)
        {
            if (!title.Translations.Any(translation => translation.Language == language))
            {
                warnings.Add($"Localization key '{key}' is missing in {language}.");
            }
        }

        if (title.Translations.Count == 0)
        {
            title.Translations.Add(new Translation(defaultLanguage, key));
        }

        entries.Add(key, title);
        return title;
    }

    private static Dictionary<string, Song> ReadTracks(string root, ModLocalization localization,
        Dictionary<string, LocalizableTextEntry> entries, string defaultLanguage,
        HashSet<string> consumedFiles, List<string> warnings, List<ScriptExtension> extensions, CancellationToken cancellationToken)
    {
        var tracks = new Dictionary<string, Song>(StringComparer.Ordinal);
        foreach (string path in FindFiles(Path.Combine(root, "music"), ".txt"))
        {
            ScriptBlock script = ParadoxScript.Read(path);
            bool containsTracks = false;
            foreach (ScriptEntry entry in script.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.Key is not { } id || entry.Value is not ScriptBlock definition ||
                    definition.GetAtom("music") is not { } musicPath) continue;

                containsTracks = true;
                if (tracks.ContainsKey(id)) throw new InvalidDataException($"Duplicate music definition '{id}' in '{path}'.");

                string relative = ParseMusicPath(musicPath);
                string source = ModRelativePath.Resolve(root, relative);
                string titleKey = definition.GetAtom("name") ?? id;
                int duration = ReadTrackDuration(source, warnings, cancellationToken);
                var song = new Song(ResolveTitle(titleKey, localization, entries, defaultLanguage, warnings), source,
                    duration, ReadInteger(definition, "pause_factor", 75), ReadBoolean(definition, "can_be_interrupted", false),
                    ReadBoolean(definition, "trigger_prio_override", false), ReadBoolean(definition, "mood", true))
                {
                    Id = id,
                    MusicPath = relative
                };

                tracks.Add(id, song);
                consumedFiles.Add(relative);
            }

            if (containsTracks) PreserveExtensions(script, false, ModRelativePath.GetRelativePath(root, path), consumedFiles, warnings, extensions);
        }

        return tracks;
    }

    // Retain original tokens, including quoting and nested blocks, in files we regenerate.
    private static void PreserveExtensions(ScriptBlock script, bool category, string path,
        HashSet<string> consumed, List<string> warnings, List<ScriptExtension> extensions)
    {
        consumed.Add(path);
        string? after = null;
        void Keep(ScriptEntry entry, string? owner)
        {
            extensions.Add(new(category, owner, owner is null ? after : null, entry.Raw));
            warnings.Add($"{path}: preserved unedited script entry '{entry.Key ?? "(anonymous)"}' in {owner ?? "file scope"}.");
        }
        foreach (var entry in script.Entries)
        {
            string? id = entry.Value is ScriptBlock block
                ? category ? entry.Key == "category" ? block.GetAtom("id") : null
                    : block.GetAtom("music") is not null ? entry.Key : null
                : null;
            if (id is null) { Keep(entry, null); continue; }
            after = id;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in ((ScriptBlock)entry.Value).Entries)
            {
                bool managed = category ? field.Key is "id" or "name" or "tracks"
                    : field.Key is "music" or "name" or "pause_factor" or "can_be_interrupted" or "trigger_prio_override" or "mood";
                if (!managed) { Keep(field, id); continue; }
                if (!seen.Add(field.Key!) || (field.Key == "tracks" ? field.Value is not ScriptBlock : field.Value is not ScriptAtom))
                    throw new InvalidDataException($"{path}: duplicate or unsupported '{field.Key}' in '{id}'.");
            }
        }
    }

    private static string ParseMusicPath(string path)
    {
        string relative = path.StartsWith("file:/", StringComparison.OrdinalIgnoreCase) ? path[6..] : path;
        relative = ModRelativePath.Normalize(relative);
        if (!relative.StartsWith("music/", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Music definition refers to a file outside the music directory: '{path}'.");
        }

        return relative;
    }

    private static int ReadTrackDuration(string path, List<string> warnings, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            warnings.Add($"Missing audio file '{path}'.");
            return 0;
        }

        try
        {
            return AudioMetadata.ReadDuration(path, cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or
            TagLib.CorruptFileException or TagLib.UnsupportedFormatException or ArgumentException or KeyNotFoundException or NotSupportedException or InvalidOperationException or System.Text.Json.JsonException)
        {
            warnings.Add($"Could not read the duration of '{path}': {exception.Message}");
            return 0;
        }
    }

    private static int ReadInteger(ScriptBlock definition, string field, int fallback)
    {
        string? value = definition.GetAtom(field);
        if (value is null) return fallback;
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result)) return result;
        throw new InvalidDataException($"Invalid integer value '{value}' for music property '{field}'.");
    }

    private static bool ReadBoolean(ScriptBlock definition, string field, bool fallback)
    {
        string? value = definition.GetAtom(field);
        if (value is null) return fallback;
        if (value.Equals("yes", StringComparison.OrdinalIgnoreCase)) return true;
        if (value.Equals("no", StringComparison.OrdinalIgnoreCase)) return false;
        throw new InvalidDataException($"Invalid boolean value '{value}' for music property '{field}'.");
    }

    private static List<MusicAlbum> ReadAlbums(string root, Dictionary<string, Song> tracks, ModLocalization localization,
        Dictionary<string, LocalizableTextEntry> entries, string defaultLanguage,
        HashSet<string> consumedFiles, List<string> warnings, List<ScriptExtension> extensions)
    {
        var albums = new List<MusicAlbum>();
        var albumIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (string path in FindFiles(Path.Combine(root, "music", "music_player_categories"), ".txt"))
        {
            bool containsCategories = false;
            ScriptBlock script = ParadoxScript.Read(path);
            foreach (ScriptEntry entry in script.Entries)
            {
                if (entry.Key != "category" || entry.Value is not ScriptBlock category) continue;
                containsCategories = true;
                string id = category.GetAtom("id") ?? throw new InvalidDataException($"A music category in '{path}' has no ID.");
                if (!albumIds.Add(id)) throw new InvalidDataException($"Duplicate music category '{id}'.");

                string titleKey = category.GetAtom("name") ?? id;
                var album = new MusicAlbum(id, ResolveTitle(titleKey, localization, entries, defaultLanguage, warnings));
                ScriptValue? trackValue = category.Get("tracks");
                if (trackValue is not null && trackValue is not ScriptBlock)
                {
                    throw new InvalidDataException($"Category '{id}' has an invalid track list.");
                }
                if (trackValue is ScriptBlock trackList)
                {
                    foreach (ScriptEntry reference in trackList.Entries)
                    {
                        if (reference.Key is not null || reference.Value is not ScriptAtom trackId)
                        {
                            throw new InvalidDataException($"Invalid track reference in category '{id}'.");
                        }

                        if (!tracks.TryGetValue(trackId.Text, out Song? song))
                        {
                            throw new InvalidDataException($"Category '{id}' references undefined track '{trackId.Text}'.");
                        }

                        album.AddSong(song);
                    }
                }

                string cover = $"{CoverDirectory}/{id}.dds";
                string coverPath = ModRelativePath.Resolve(root, cover);
                if (File.Exists(coverPath))
                {
                    album.CoverImagePath = coverPath;
                    consumedFiles.Add(cover);
                }

                albums.Add(album);
            }

            if (containsCategories) PreserveExtensions(script, true, ModRelativePath.GetRelativePath(root, path), consumedFiles, warnings, extensions);
        }

        return albums;
    }

    private static void AddUnassignedTracks(List<MusicAlbum> albums, Dictionary<string, Song> tracks,
        ModLocalization localization, Dictionary<string, LocalizableTextEntry> entries,
        string defaultLanguage, List<string> warnings)
    {
        var assigned = albums.SelectMany(album => album.Songs).ToHashSet();
        Song[] unassigned = tracks.Values.Where(song => !assigned.Contains(song)).ToArray();
        if (unassigned.Length == 0) return;

        string id = "Uncategorized";
        int suffix = 2;
        while (albums.Any(album => album.Id == id) || entries.ContainsKey(id)) id = $"Uncategorized_{suffix++}";
        albums.Add(new MusicAlbum(id, ResolveTitle(id, localization, entries, defaultLanguage, warnings), unassigned));
        warnings.Add($"{unassigned.Length} music definition(s) had no category and were imported into '{id}'.");
    }

    private static string[] FindFiles(string directory, string extension, bool recursive = false)
    {
        if (!Directory.Exists(directory)) return [];
        return Directory.EnumerateFiles(directory, "*", new EnumerationOptions
        {
            RecurseSubdirectories = recursive,
            AttributesToSkip = FileAttributes.ReparsePoint
        }).Where(path => Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => path, StringComparer.Ordinal).ToArray();
    }

    private static List<string> FindAdditionalFiles(string root, HashSet<string> consumedFiles)
    {
        return Directory.EnumerateFiles(root, "*", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        }).Select(path => ModRelativePath.GetRelativePath(root, path))
            .Where(path => !consumedFiles.Contains(path)).OrderBy(path => path, StringComparer.Ordinal).ToList();
    }
}
