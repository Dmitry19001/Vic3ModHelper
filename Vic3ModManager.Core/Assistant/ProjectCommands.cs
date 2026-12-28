using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vic3ModManager.Audio;
using Vic3ModManager.Essentials;

namespace Vic3ModManager.Assistant;

public sealed record ProjectSelection(string Page, string? Album, string? Track);

public sealed record ApprovedFile(string Id, string Path, long Bytes, DateTime Modified)
{
    public static ApprovedFile Select(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.LinkTarget != null) throw new IOException(Tr("AiFileChanged"));
        return new("file_" + Guid.NewGuid().ToString("N")[..12], file.FullName, file.Length, file.LastWriteTimeUtc);
    }

    public string Resolve()
    {
        var current = new FileInfo(Path);
        if (!current.Exists || current.LinkTarget != null || Bytes != current.Length || Modified != current.LastWriteTimeUtc)
            throw new IOException(Tr("AiFileChanged"));
        return Path;
    }
}

public sealed record ToolResult(bool Success, string Text);

/// <summary>One isolated draft per chat turn or external call. Only the UI can publish the draft.</summary>
public sealed partial class ProjectCommands
{
    private readonly Dictionary<string, ApprovedFile> files;
    private readonly AppConfig config;
    private readonly ProjectSelection selection;
    private readonly List<string> changes = [];
    private readonly HashSet<string> inputs = [];
    private readonly string original;
    public event Action<string>? Progress;
    public AssistantMode Mode { get; }
    public Mod Draft { get; private set; }
    public IReadOnlyList<string> Changes => changes;
    public bool RequiresReview { get; private set; }
    public string? Request { get; private set; }
    public string? FocusAlbum { get; private set; }
    public string? ErrorDetail { get; private set; }
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public ProjectCommands(Mod project, AssistantMode mode, AppConfig config, IEnumerable<ApprovedFile> approved, ProjectSelection selection)
    {
        Mode = mode;
        this.config = config;
        this.selection = selection;
        files = approved.ToDictionary(f => f.Id);
        Draft = ProjectStore.Copy(project);
        original = Fingerprint(project);
    }

    public static string Fingerprint(Mod project) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        Encoding.UTF8.GetBytes(Newtonsoft.Json.JsonConvert.SerializeObject(project))));

    public void CheckCurrent(Mod project)
    {
        if (Fingerprint(project) != original) throw new InvalidOperationException(Tr("AiStale"));
        foreach (var id in inputs) files[id].Resolve();
    }

    private string Resolve(string id)
    {
        string path = files[id].Resolve();
        inputs.Add(id);
        return path;
    }

    private MusicAlbum Album(string id) => Draft.MusicAlbums.Single(a => a.Id == id);
    private (MusicAlbum Album, Song Song) Track(string id) =>
        MusicProjectEntries.Tracks(Draft).First(t => MusicProjectEntries.TrackId(t.Song) == id);

    public object Context(int offset = 0)
    {
        const int pageSize = 25;
        var index = new LocalizationIndex(Draft);
        var tracks = MusicProjectEntries.Tracks(Draft).ToArray();
        return new
        {
            Draft.Name, Draft.Version, defaultLanguage = GameLanguages.GetProjectDefaultName(Draft), index.Languages,
            mode = Mode.ToString(), selection, defaults = AudioDefaults.For(Draft, config),
            offset, pageSize, albumCount = Draft.MusicAlbums.Count, trackCount = tracks.Length, keyCount = index.Keys.Count,
            albums = Draft.MusicAlbums.Skip(offset).Take(pageSize).Select(a => new
            {
                a.Id, a.Title.Key, tracks = a.Songs.Count, hasCover = !string.IsNullOrEmpty(a.CoverImagePath)
            }),
            tracks = tracks.Skip(offset).Take(pageSize).Select(t => new
            {
                album = t.Album.Id, id = MusicProjectEntries.TrackId(t.Song), key = t.Song.Title?.Key, t.Song.Duration,
                t.Song.Tuning, format = Path.GetExtension(t.Song.OriginalPath), missing = !File.Exists(t.Song.OriginalPath)
            }),
            translations = Enumerable.Range(0, index.Keys.Count).Skip(offset).Take(pageSize).Select(index.Row),
            files = files.Values.Select(f => new { f.Id, name = Path.GetFileName(f.Path) })
        };
    }

    public async Task<ToolResult> ExecuteAsync(string name, JsonObject args, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Mod? before = null;
        var count = changes.Count;
        var focus = FocusAlbum;
        try
        {
            var tool = AssistantTools.Check(name, args, Mode);
            if (Request is not null && tool.ChangesProject) throw new InvalidOperationException(Tr("AiSeparate"));
            object result;
            if (name == "project_get_context") result = Context(args["offset"]?.GetValue<int>() ?? 0);
            else if (name == "project_validate")
            {
                ModExporter.ValidateProject(Draft, token);
                var index = new LocalizationIndex(Draft);
                var missing = Enumerable.Range(0, index.Keys.Count).Select(index.Row)
                    .SelectMany(row => index.Languages.Where(l => !row.Translations.TryGetValue(l, out var texts) ||
                        texts.All(string.IsNullOrWhiteSpace)).Select(language => new { row.Key, language })).ToArray();
                result = new { valid = true, missingCount = missing.Length, missing = missing.Take(100) };
            }
            else if (name is "audio_analyze" or "audio_match_album")
            {
                try { result = name == "audio_analyze" ? await AnalyzeAsync(args, token) : await MatchAsync(args, token); }
                finally { analysis?.Cache.Trim(); }
            }
            else if (name is "project_export" or "project_undo")
            {
                if (count != 0) throw new InvalidOperationException(Tr("AiSeparate"));
                Request = name;
                result = new { pendingUserConfirmation = name };
            }
            else
            {
                before = Draft;
                Draft = ProjectStore.Copy(before);
                result = Edit(name, args, token);
                if (changes.Count > 500) throw new InvalidOperationException(Tr("AiBatchLimit"));
            }
            token.ThrowIfCancellationRequested();
            string json = JsonSerializer.Serialize(result, Json);
            if (json.Length > 128000) throw new InvalidOperationException(Tr("AiBatchLimit"));
            return new(true, json);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            if (before != null) Draft = before;
            changes.RemoveRange(count, changes.Count - count);
            FocusAlbum = focus;
            RequiresReview = true;
            ErrorDetail = e.Message;
            // FFmpeg and IO exceptions can include absolute paths or file contents. Keep those local.
            return new(false, name == "project_validate" ? ValidationFailure() : Tr("AiToolError"));
        }
    }

    private string ValidationFailure()
    {
        // Report identifiers only. Exporter diagnostics can include full paths and metadata.
        var missing = MusicProjectEntries.Tracks(Draft).Where(t => !File.Exists(t.Song.OriginalPath))
            .Select(t => MusicProjectEntries.TrackId(t.Song)).Take(100);
        var covers = Draft.MusicAlbums.Where(a => !string.IsNullOrEmpty(a.CoverImagePath) && !File.Exists(a.CoverImagePath))
            .Select(a => a.Id).Take(100);
        return JsonSerializer.Serialize(new { valid = false, missingTracks = missing, missingCovers = covers, message = Tr("AiToolError") }, Json);
    }

    private static decimal Number(JsonNode value) => value.Deserialize<decimal>();

    private object Edit(string name, JsonObject args, CancellationToken token)
    {
        string Field(string key) => args[key]!.GetValue<string>();
        switch (name)
        {
            case "album_create":
                var created = MusicAlbumEditor.CreateAlbum(Draft, Field("title"));
                FocusAlbum = created.Id;
                changes.Add(Tr("AiNewAlbum", Field("title"), created.Id));
                return new { created.Id, created.Title.Key };
            case "tracks_import":
                var album = Album(Field("album"));
                string[] paths = args["files"]!.AsArray().Select(id => Resolve(id!.GetValue<string>())).ToArray();
                if (paths.Distinct().Count() != paths.Length) throw new InvalidDataException(Tr("AiInvalidTool"));
                var import = MusicTrackEditor.ImportTracks(Draft, album, paths, token, config.FfmpegDirectory);
                if (import.Failures.Count > 0) throw new InvalidDataException(import.Failures[0].Message);
                FocusAlbum = album.Id;
                foreach (var song in import.Tracks)
                    changes.Add(Tr("AiNewTrack", Path.GetFileName(song.OriginalPath), album.Id, song.Id));
                return import.Tracks.Select(song => new { song.Id, song.Title!.Key, song.Duration });
            case "cover_set":
                var target = Album(Field("album"));
                string path = Resolve(Field("file"));
                ValidateCover(path);
                if (target.CoverImagePath != path)
                {
                    RequiresReview |= !string.IsNullOrWhiteSpace(target.CoverImagePath);
                    changes.Add(Tr("AiCover", target.Id, Path.GetFileName(target.CoverImagePath), Path.GetFileName(path)));
                    target.CoverImagePath = path;
                    FocusAlbum = target.Id;
                }
                break;
            case "localization_add_language":
                changes.Add(Tr("AiLanguage", LocalizationEditor.AddLanguage(Draft, Field("language"))));
                break;
            case "localization_update":
                var index = new LocalizationIndex(Draft);
                var rows = index.Keys.Select((key, i) => (key, i)).ToDictionary(x => x.key, x => x.i);
                foreach (var cell in args["entries"]!.AsArray())
                {
                    string key = cell!["key"]!.GetValue<string>(), language = GameLanguages.NormalizeName(cell["language"]!.GetValue<string>());
                    string text = cell["text"]!.GetValue<string>();
                    string old = string.Join(" / ", index.Row(rows[key]).Translations.GetValueOrDefault(language) ?? []);
                    if (!index.SetTranslation(key, language, text)) continue;
                    RequiresReview |= old.Length > 0;
                    changes.Add($"{key} [{language}]   {old} → {text}");
                }
                break;
            case "audio_apply_tuning":
                ApplyTuning(args);
                break;
            default: throw new InvalidDataException(Tr("AiInvalidTool"));
        }
        return new { staged = changes.Count };
    }

    private static void ValidateCover(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension == ".dds") { DdsCoverDecoder.Read(path, 16 * 1024 * 1024); return; }
        if (extension is not (".png" or ".jpg" or ".jpeg")) throw new InvalidDataException(Tr("ChooseImage"));
        using var codec = SkiaSharp.SKCodec.Create(path) ?? throw new InvalidDataException(Tr("InvalidCover"));
        if ((long)codec.Info.Width * codec.Info.Height > 64L * 1024 * 1024) throw new InvalidDataException(Tr("ImageLimit"));
        using var bitmap = SkiaSharp.SKBitmap.Decode(codec) ?? throw new InvalidDataException(Tr("InvalidCover"));
    }
}
