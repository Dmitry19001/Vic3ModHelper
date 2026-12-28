using System.Globalization;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vic3ModManager.Audio;

namespace Vic3ModManager.Essentials;

public enum ExportFileAction { Copy, ConvertAudio, ConvertCover }

public sealed record ExportMediaProgress(int CompletedFiles, int TotalFiles, string RelativePath, ExportFileAction Action);

// VorbisQuality and ConversionGainDb are fallback values for projects without saved defaults.
public sealed record ModExportOptions(bool SkipAudioConversion = false, bool ReplaceExisting = false, bool RequireTracks = false,
    decimal VorbisQuality = AudioConverter.DefaultQuality, decimal ConversionGainDb = AudioConverter.DefaultGainDb,
    string? PreviewCacheDirectory = null, int Workers = 2);
public sealed record ExportStageProgress(int CompletedSteps, int TotalSteps, string Message);
public sealed record ModExportResult(string Destination, int Albums, int Tracks, int SkippedTracks,
    int ConvertedAudioFiles, int ConvertedCovers, string? RetainedBackupDirectory, int ReusedAudioFiles = 0, int CopiedAudioFiles = 0)
{
    public int EncodedAudioFiles => ConvertedAudioFiles - ReusedAudioFiles;
}

/// <summary>Prepares a complete Victoria 3 mod in staging and publishes it after successful validation and conversion.</summary>
public sealed class ModExporter
{
    private sealed record TrackDefinition(string Id, string TitleKey, string MusicPath, string OriginalPath,
        int PauseFactor, bool CanBeInterrupted, bool TriggerPrioOverride, bool Mood);

    private sealed record CategoryDefinition(string Id, string TitleKey, List<string> TrackIds);
    private enum FileKind { Resource, Audio, Cover }
    private sealed record ExportFile(string Source, ExportFileAction Action, FileKind Kind, AudioPlan? Plan = null);

    private sealed class ExportData
    {
        public Dictionary<string, TrackDefinition> Tracks { get; } = new(StringComparer.Ordinal);
        public List<CategoryDefinition> Categories { get; } = [];
        public Dictionary<string, ExportFile> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Dictionary<string, string>> Localization { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> Languages { get; } = new(StringComparer.Ordinal);
        public ILookup<(bool Category, string? Owner, string? After), ScriptExtension> Extensions { get; set; } = null!;
        public int SkippedTracks { get; set; }
    }

    public void Export(Mod mod, string destinationDirectory, CancellationToken cancellationToken = default) =>
        Task.Run(() => ExportAsync(mod, destinationDirectory, cancellationToken: cancellationToken), cancellationToken)
            .GetAwaiter().GetResult();

    public async Task<ModExportResult> ExportAsync(Mod mod, string destinationDirectory, string? ffmpegDirectory = null,
        IProgress<ExportMediaProgress>? progress = null, CancellationToken cancellationToken = default,
        ModExportOptions? options = null, IProgress<ExportStageProgress>? stageProgress = null)
    {
        ArgumentNullException.ThrowIfNull(mod);
        cancellationToken.ThrowIfCancellationRequested();
        options ??= new ModExportOptions();
        mod = ProjectStore.Copy(mod);
        string destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destinationDirectory));
        stageProgress?.Report(new ExportStageProgress(0, 0, "Validating project and source files…"));
        ExportDestination.Validate(mod, destination, options.ReplaceExisting);
        bool replaceExisting = options.ReplaceExisting && Directory.Exists(destination);
        string modName = StringHelpers.FormatString(mod.Name);
        if (string.IsNullOrWhiteSpace(modName)) throw new InvalidDataException("The mod name is empty or invalid.");
        modName = MusicProjectEntries.PortableFileStem(modName);
        ExportData data = Prepare(mod, options, cancellationToken);
        int tracks = data.Categories.Sum(category => category.TrackIds.Count);
        if (options.RequireTracks && tracks == 0)
            throw new InvalidDataException(data.SkippedTracks == 0 ? "Add at least one audio track before exporting." : "No tracks remain after skipping audio conversion.");
        ValidateOutputPaths(data, modName);
        ValidateCopiedMedia(data, cancellationToken);
        JObject metadata = CreateMetadata(mod);
        FfmpegInstallation? ffmpeg = null;
        int audioConversions = data.Files.Values.Count(file => file.Action == ExportFileAction.ConvertAudio);
        int coverConversions = data.Files.Values.Count(file => file.Action == ExportFileAction.ConvertCover);
        if (audioConversions > 0)
        {
            stageProgress?.Report(new ExportStageProgress(0, 0, "Checking FFmpeg and the Vorbis encoder…"));
            ffmpeg = await FfmpegTools.FindAsync(ffmpegDirectory, cancellationToken).ConfigureAwait(false);
        }
        cancellationToken.ThrowIfCancellationRequested();
        var previews = ffmpeg is null ? null : new AudioRenderCache(ffmpeg, options.PreviewCacheDirectory);

        int total = data.Files.Count + 6; // validation, media files, four generated file stages, and publishing
        int steps = 1;
        stageProgress?.Report(new ExportStageProgress(steps, total,
            $"Validated {tracks} track(s), {audioConversions} audio conversion(s), {coverConversions} cover conversion(s). Skipped {data.SkippedTracks} track reference(s) requiring audio conversion."));
        string parent = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(parent);
        string staging = Path.Combine(parent, $".vic3-export-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            int completed = 0, reused = 0;
            object reporting = new();
            void Report(string message)
            {
                lock (reporting) stageProgress?.Report(new(steps, total, message));
            }
            var parallel = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(options.Workers, 1, audioConversions > 1 ? 2 : 1), CancellationToken = cancellationToken };
            await Parallel.ForEachAsync(data.Files, parallel, async (file, token) =>
            {
                token.ThrowIfCancellationRequested();
                string path = ModRelativePath.Resolve(staging, file.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                try
                {
                    switch (file.Value.Action)
                    {
                        case ExportFileAction.ConvertAudio:
                            AudioPlan plan = file.Value.Plan!;
                            Report($"Preparing {file.Key} at quality {plan.Quality}, gain {plan.GainDb} dB");
                            if (await previews!.ExportAsync(file.Value.Source, plan, path, token).ConfigureAwait(false))
                            {
                                Interlocked.Increment(ref reused);
                                Report($"Using verified preview for {file.Key}");
                            }
                            break;
                        case ExportFileAction.ConvertCover:
                            Report($"Converting cover: {Path.GetFileName(file.Value.Source)}");
                            await CoverConverter.ConvertToDdsAsync(file.Value.Source, path, token).ConfigureAwait(false);
                            break;
                        default:
                            await CopyFileAsync(file.Value.Source, path, token).ConfigureAwait(false);
                            break;
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    throw new IOException($"Could not prepare '{file.Key}' from '{file.Value.Source}': {exception.Message}", exception);
                }
                lock (reporting)
                {
                    completed++;
                    progress?.Report(new ExportMediaProgress(completed, data.Files.Count, file.Key, file.Value.Action));
                    stageProgress?.Report(new ExportStageProgress(++steps, total, $"Prepared {file.Key}"));
                }
            }).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();
            WriteFile(staging, ".metadata/metadata.json", metadata.ToString(Formatting.Indented), new UTF8Encoding(false));
            stageProgress?.Report(new ExportStageProgress(++steps, total, "Generated mod metadata."));
            cancellationToken.ThrowIfCancellationRequested();
            WriteMusicDefinitions(data, modName, staging);
            stageProgress?.Report(new ExportStageProgress(++steps, total, "Generated music definitions."));
            cancellationToken.ThrowIfCancellationRequested();
            WriteCategories(data, modName, staging);
            stageProgress?.Report(new ExportStageProgress(++steps, total, "Generated music player categories."));
            cancellationToken.ThrowIfCancellationRequested();
            WriteLocalizations(data, modName, staging);
            stageProgress?.Report(new ExportStageProgress(++steps, total, "Generated localization files."));

            cancellationToken.ThrowIfCancellationRequested();
            ExportDestination.Validate(mod, destination, replaceExisting);
            stageProgress?.Report(new ExportStageProgress(steps, total, "Publishing the complete export…"));
            cancellationToken.ThrowIfCancellationRequested();
            string? backup = ExportDestination.Publish(staging, destination, replaceExisting);
            return new ModExportResult(destination, data.Categories.Count, tracks, data.SkippedTracks, audioConversions, coverConversions, backup,
                reused, data.Files.Values.Count(x => x.Kind == FileKind.Audio && x.Action == ExportFileAction.Copy));
        }
        finally
        {
            previews?.Trim();
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private static bool ConvertAudio(Song song, Dictionary<string, bool> facts)
    {
        if (song.Tuning?.ReencodeVorbis == true) return true;
        if (string.IsNullOrEmpty(song.OriginalPath)) return false;
        if (!facts.TryGetValue(song.OriginalPath, out bool convert))
            facts[song.OriginalPath] = convert = AudioMetadata.RequiresConversion(song.OriginalPath, verify: true);
        return convert;
    }

    public static int CountConversions(Mod mod, CancellationToken token)
    {
        var facts = new Dictionary<string, bool>(StringComparer.Ordinal);
        int count = 0;
        foreach (var (_, song) in MusicProjectEntries.Tracks(mod).DistinctBy(
            t => AudioTuning.Output(t.Album, t.Song), StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            if (ConvertAudio(song, facts)) count++;
        }
        return count;
    }

    private static ExportData Prepare(Mod mod, ModExportOptions options, CancellationToken cancellationToken)
    {
        var data = new ExportData();
        foreach (string language in LocalizationEditor.GetLanguages(mod))
        {
            try { data.Languages.Add(language, LocalizationEditor.GetValidLanguageId(language)); }
            catch (ArgumentException exception) { throw new InvalidDataException(exception.Message, exception); }
        }
        var albumIds = new HashSet<string>(StringComparer.Ordinal);
        var defaults = mod.AudioDefaults ?? new AudioDefaults(options.VorbisQuality, options.ConversionGainDb);
        var facts = new Dictionary<string, bool>(StringComparer.Ordinal);
        var outputs = new Dictionary<string, (string? Source, TrackTuning? Settings)>(StringComparer.OrdinalIgnoreCase);
        foreach (MusicAlbum album in mod.MusicAlbums)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string albumId = ValidateScriptKey(album.Id);
            string albumKey = AddLocalizations(data, album.Title);
            if (!albumIds.Add(albumId)) throw new InvalidDataException($"Duplicate album ID '{albumId}'.");

            var category = new CategoryDefinition(albumId, albumKey, []);
            foreach (Song song in album.Songs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string output = AudioTuning.Output(album, song);
                var input = (song.OriginalPath, song.Tuning);
                if (outputs.TryGetValue(output, out var other) && other != input)
                    throw new InvalidDataException($"Multiple files would be exported to '{output}'. Shared tracks must have the same source and tuning.");
                outputs[output] = input;
                AudioPlan plan = AudioTuning.Plan(song.Tuning, defaults, ConvertAudio(song, facts));
                if (options.SkipAudioConversion && plan.Convert)
                {
                    data.SkippedTracks++;
                    continue;
                }
                TrackDefinition track = PrepareTrack(data, album, song, plan);
                if (data.Tracks.TryGetValue(track.Id, out TrackDefinition? previous) && previous != track)
                {
                    throw new InvalidDataException($"Conflicting music definitions for '{track.Id}'.");
                }

                data.Tracks[track.Id] = track;
                category.TrackIds.Add(track.Id);
            }

            data.Categories.Add(category);
            if (!string.IsNullOrEmpty(album.CoverImagePath))
            {
                ExportFileAction action = Path.GetExtension(album.CoverImagePath).ToLowerInvariant() switch
                {
                    ".dds" => ExportFileAction.Copy,
                    ".png" or ".jpg" or ".jpeg" => ExportFileAction.ConvertCover,
                    _ => throw new NotSupportedException($"Unsupported cover image '{album.CoverImagePath}'. Use PNG, JPEG or DDS.")
                };
                AddFile(data, $"gfx/interface/illustrations/music_player/{albumId}.dds", album.CoverImagePath, action, FileKind.Cover);
            }
        }

        foreach (LocalizableTextEntry entry in mod.AdditionalLocalizationEntries) AddLocalizations(data, entry);
        if (mod.AdditionalFiles.Count > 0)
        {
            if (string.IsNullOrWhiteSpace(mod.SourceModDirectory))
            {
                throw new InvalidDataException("The original mod folder is required to copy its additional files.");
            }

            foreach (string file in mod.AdditionalFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string relative = ModThumbnail.IsLauncherThumbnail(file) ? ModThumbnail.LauncherPath : file;
                AddFile(data, relative, ModRelativePath.Resolve(mod.SourceModDirectory, file));
            }
        }

        // The launcher reads its thumbnail from .metadata. Workshop-only mods may have
        // only a root thumbnail, which can also serve as the launcher preview.
        if (!data.Files.ContainsKey(ModThumbnail.LauncherPath) && data.Files.TryGetValue(ModThumbnail.WorkshopPath, out ExportFile? thumbnail))
            AddFile(data, ModThumbnail.LauncherPath, thumbnail.Source);

        // A deleted anchor must not remove an unrelated file-level entry.
        var categoryIds = data.Categories.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        data.Extensions = mod.ScriptExtensions.ToLookup(x => (x.Category, x.Owner,
            x.After is not null && (x.Category ? categoryIds.Contains(x.After) : data.Tracks.ContainsKey(x.After)) ? x.After : null));
        return data;
    }

    private static TrackDefinition PrepareTrack(ExportData data, MusicAlbum album, Song song, AudioPlan plan)
    {
        LocalizableTextEntry title = song.Title ?? throw new InvalidDataException("A track is missing its title.");
        string titleKey = AddLocalizations(data, title);
        string id = ValidateScriptKey(MusicProjectEntries.TrackId(song));
        string source = song.OriginalPath ?? throw new InvalidDataException($"Track '{id}' has no audio source.");
        ExportFileAction action = plan.Convert ? ExportFileAction.ConvertAudio : ExportFileAction.Copy;

        string musicPath = MusicProjectEntries.ExportMusicPath(album, song);
        musicPath = ModRelativePath.Normalize(musicPath);
        if (!musicPath.StartsWith("music/", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Track '{id}' has an invalid game music path '{musicPath}'.");
        }
        AddFile(data, musicPath, source, action, FileKind.Audio, plan);

        return new TrackDefinition(id, titleKey, musicPath, Path.GetFullPath(source), song.PauseFactor,
            song.CanBeInterrupted, song.TriggerPrioOverride, song.Mood);
    }

    private static void AddFile(ExportData data, string relativePath, string source, ExportFileAction action = ExportFileAction.Copy, FileKind kind = FileKind.Resource, AudioPlan? plan = null)
    {
        string relative = ModRelativePath.Normalize(relativePath);
        string fullSource = Path.GetFullPath(source);
        if (!File.Exists(fullSource)) throw new FileNotFoundException($"Source file was not found: '{fullSource}'.", fullSource);

        var planned = new ExportFile(fullSource, action, kind, plan);
        if (data.Files.TryGetValue(relative, out ExportFile? previous))
        {
            if (previous.Source != planned.Source || previous.Action != planned.Action || !data.Files.Keys.Contains(relative, StringComparer.Ordinal))
            {
                throw new InvalidDataException($"Multiple files would be exported to '{relative}'.");
            }
            return;
        }

        data.Files.Add(relative, planned);
    }

    private static void ValidateOutputPaths(ExportData data, string name)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IEnumerable<string> generated = new[] { ".metadata/metadata.json", $"music/{name}_music.txt", $"music/music_player_categories/{name}_categories.txt" }
            .Concat(data.Languages.Values.Select(id => $"localization/{id[2..]}/{name}_Music_{id}.yml"));
        foreach (string path in data.Files.Keys.Concat(generated))
        {
            string relative = ModRelativePath.Normalize(path);
            if (!files.Add(relative) || directories.Contains(relative))
                throw new InvalidDataException($"Multiple output entries use '{relative}'.");
            int separator = relative.LastIndexOf('/');
            while (separator >= 0)
            {
                string directory = relative[..separator];
                if (files.Contains(directory)) throw new InvalidDataException($"An output file conflicts with directory '{directory}'.");
                directories.Add(directory);
                separator = directory.LastIndexOf('/');
            }
        }
    }

    private static void ValidateCopiedMedia(ExportData data, CancellationToken cancellationToken)
    {
        foreach (ExportFile file in data.Files.Values.Where(file => file.Action == ExportFileAction.Copy && file.Kind != FileKind.Resource).Distinct())
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (file.Kind == FileKind.Audio)
                {
                    using var vorbis = new NVorbis.VorbisReader(file.Source);
                    if (vorbis.TotalTime <= TimeSpan.Zero) throw new InvalidDataException("The OGG Vorbis stream is empty.");
                }
                else DdsCoverDecoder.Read(file.Source);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new InvalidDataException($"Invalid {(file.Kind == FileKind.Audio ? "OGG Vorbis audio" : "DDS cover")} '{file.Source}': {exception.Message}", exception);
            }
        }
    }

    internal static async Task CopyFileAsync(string source, string destination, CancellationToken cancellationToken)
    {
        await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
    }

    private static string ValidateScriptKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Any(character => char.IsWhiteSpace(character) || char.IsControl(character) || character is '=' or '{' or '}' or '#' or '"'))
        {
            throw new InvalidDataException($"Invalid music identifier '{key}'.");
        }

        return key;
    }

    private static string AddLocalizations(ExportData data, LocalizableTextEntry entry)
    {
        string key = ValidateScriptKey(entry.Key);
        if (key.Contains(':')) throw new InvalidDataException($"Invalid localization key '{key}'.");

        if (!data.Localization.TryGetValue(key, out Dictionary<string, string>? translations))
        {
            translations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            data.Localization.Add(key, translations);
        }

        foreach (Translation translation in entry.Translations)
        {
            string language = GameLanguages.NormalizeName(translation.Language);
            string text = translation.Text ?? string.Empty;
            try { LocalizationEditor.ValidateText(text); }
            catch (ArgumentException exception) { throw new InvalidDataException($"Localization '{key}' in {language}: {exception.Message}", exception); }
            if (translations.TryGetValue(language, out string? previous) && previous != text)
            {
                throw new InvalidDataException($"Conflicting translations of '{key}' in {language}.");
            }
            translations[language] = text;
        }

        return key;
    }

    private static JObject CreateMetadata(Mod mod)
    {
        JObject metadata = mod.ImportedMetadata is not null
            ? (JObject)mod.ImportedMetadata.DeepClone()
            : JObject.FromObject(new ModData { tags = ["sound"], game_custom_data = new GameCustomData() });
        metadata["name"] = mod.ImportedMetadata is null ? mod.Name.Replace(" ", "") : mod.Name;
        metadata["version"] = mod.Version;
        metadata["short_description"] = mod.Description;
        return metadata;
    }

    private static void AppendExtensions(StringBuilder text, ExportData data, bool category, string? owner = null, string? after = null)
    {
        foreach (var field in data.Extensions[(category, owner, after)])
            text.Append(owner is null ? "" : "    ").AppendLine(field.Raw);
    }

    private static void WriteMusicDefinitions(ExportData data, string name, string root)
    {
        var text = new StringBuilder();
        AppendExtensions(text, data, false);
        foreach (TrackDefinition track in data.Tracks.Values)
        {
            text.AppendLine($"{track.Id} = {{");
            text.AppendLine($"    music = {ParadoxText.Quote("file:/" + track.MusicPath)}");
            text.AppendLine($"    name = {ParadoxText.Quote(track.TitleKey)}");
            text.AppendLine($"    pause_factor = {track.PauseFactor.ToString(CultureInfo.InvariantCulture)}");
            text.AppendLine($"    can_be_interrupted = {ToGameBoolean(track.CanBeInterrupted)}");
            text.AppendLine($"    trigger_prio_override = {ToGameBoolean(track.TriggerPrioOverride)}");
            text.AppendLine($"    mood = {ToGameBoolean(track.Mood)}");
            AppendExtensions(text, data, false, track.Id);
            text.AppendLine("}");
            AppendExtensions(text, data, false, after: track.Id);
        }
        text.AppendLine("\n### GENERATED BY VIC3MODMANAGER ###");
        WriteFile(root, $"music/{name}_music.txt", text.ToString(), Encoding.UTF8);
    }

    private static void WriteCategories(ExportData data, string name, string root)
    {
        var text = new StringBuilder();
        AppendExtensions(text, data, true);
        foreach (CategoryDefinition category in data.Categories)
        {
            text.AppendLine("category = {");
            text.AppendLine($"    id = {ParadoxText.Quote(category.Id)}");
            text.AppendLine($"    name = {ParadoxText.Quote(category.TitleKey)}");
            text.AppendLine("    tracks = {");
            foreach (string id in category.TrackIds) text.AppendLine($"        {ParadoxText.Quote(id)}");
            text.AppendLine("    }");
            AppendExtensions(text, data, true, category.Id);
            text.AppendLine("}");
            AppendExtensions(text, data, true, after: category.Id);
        }
        text.AppendLine("\n### GENERATED BY VIC3MODMANAGER ###");
        WriteFile(root, $"music/music_player_categories/{name}_categories.txt", text.ToString(), Encoding.UTF8);
    }

    private static void WriteLocalizations(ExportData data, string name, string root)
    {
        foreach (var language in data.Languages)
        {
            string id = language.Value;
            string suffix = id[2..];
            var text = new StringBuilder().AppendLine(id + ":");
            foreach (var entry in data.Localization)
            {
                string translation = entry.Value.TryGetValue(language.Key, out string? value) ? value : entry.Key;
                text.AppendLine($"  {entry.Key}: {ParadoxText.Quote(translation)}");
            }
            text.AppendLine("### GENERATED BY VIC3MODMANAGER ###");
            WriteFile(root, $"localization/{suffix}/{name}_Music_{id}.yml", text.ToString(), Encoding.UTF8);
        }
    }

    private static string ToGameBoolean(bool value) => value ? "yes" : "no";

    private static void WriteFile(string root, string relativePath, string content, Encoding encoding)
    {
        string path = ModRelativePath.Resolve(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using var writer = new StreamWriter(stream, encoding);
        writer.Write(content);
    }
}
