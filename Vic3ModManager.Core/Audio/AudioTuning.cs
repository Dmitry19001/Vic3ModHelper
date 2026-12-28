using Vic3ModManager.Essentials;

namespace Vic3ModManager.Audio;

public sealed record AudioDefaults(decimal Quality = 9, decimal GainDb = -2)
{
    public static AudioDefaults For(Mod mod, AppConfig preferences) =>
        mod.AudioDefaults ?? new(preferences.VorbisQuality, preferences.ConversionGainDb);
}

public sealed record TrackTuning(decimal? Quality = null, decimal? GainDb = null, bool ReencodeVorbis = false);
public sealed record AudioPlan(decimal Quality, decimal GainDb, bool Convert);

public static class AudioTuning
{
    private sealed record Estimate(string Path, DateTime Modified, AudioPlan Plan, long Size);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Song, Estimate> Sizes = new();

    public static void RememberSize(Song song, AudioReview review) =>
        Sizes.AddOrUpdate(song, new(review.Source, File.GetLastWriteTimeUtc(review.Source), review.Plan, review.Result.Bytes));

    public sealed record Summary(int References, int Files, int Conversions, int Custom, long Bytes, int Unknown);
    private sealed record Input(string Output, string? Path, TrackTuning? Tuning, Estimate? Measured);

    // Copy only the fields needed by the worker. The UI can keep editing the original project.
    public static Task<Summary> SummarizeAsync(Mod mod, AudioDefaults defaults, CancellationToken token)
    {
        var inputs = Capture(mod);
        return Task.Run(() => Calculate(inputs, defaults, token), token);
    }

    private static Input[] Capture(Mod mod) => MusicProjectEntries.Tracks(mod).Select(t =>
        new Input(Output(t.Album, t.Song), t.Song.OriginalPath, t.Song.Tuning,
            Sizes.TryGetValue(t.Song, out var size) ? size : null)).ToArray();

    public static (long Bytes, int Unknown) EstimateSize(Mod mod, AudioDefaults defaults)
    {
        var result = Calculate(Capture(mod), defaults, default);
        return (result.Bytes, result.Unknown);
    }

    private static Summary Calculate(Input[] inputs, AudioDefaults defaults, CancellationToken token)
    {
        long bytes = 0;
        int unknown = 0, conversions = 0, custom = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var input in inputs)
        {
            token.ThrowIfCancellationRequested();
            if (input.Tuning is not null) custom++;
            if (!seen.Add(input.Output)) continue;
            bool convert = input.Tuning?.ReencodeVorbis == true || AudioMetadata.RequiresConversion(input.Path);
            if (convert) conversions++;
            if (!File.Exists(input.Path)) { unknown++; continue; }
            var file = new FileInfo(input.Path);
            if (!convert) bytes += file.Length;
            else if (input.Measured is { } estimate && estimate.Path == input.Path &&
                estimate.Modified == file.LastWriteTimeUtc && estimate.Plan == Plan(input.Tuning, defaults, true))
                bytes += estimate.Size;
            else unknown++;
        }
        return new(inputs.Length, seen.Count, conversions, custom, bytes, unknown);
    }

    public static string Output(MusicAlbum album, Song song) =>
        ModRelativePath.Normalize(MusicProjectEntries.ExportMusicPath(album, song));

    public static bool NeedsConversion(Song song) =>
        song.Tuning?.ReencodeVorbis == true || AudioMetadata.RequiresConversion(song.OriginalPath);

    public static AudioPlan Resolve(Song song, AudioDefaults defaults) => Plan(song.Tuning, defaults, NeedsConversion(song));

    public static AudioPlan Resolve(string? source, TrackTuning? tuning, AudioDefaults defaults) =>
        Plan(tuning, defaults, tuning?.ReencodeVorbis == true || AudioMetadata.RequiresConversion(source));

    internal static AudioPlan Plan(TrackTuning? tuning, AudioDefaults defaults, bool convert)
    {
        decimal quality = tuning?.Quality ?? defaults.Quality;
        decimal gain = tuning?.GainDb ?? defaults.GainDb;
        if (quality is < -1 or > 10 || gain is < -12 or > 0)
            throw new InvalidDataException("Quality must be between −1 and 10 and gain between −12 and 0 dB.");
        return new(quality, gain, convert);
    }

    public static bool Apply(Mod mod, MusicAlbum album, Song song, TrackTuning tuning)
    {
        if (!mod.MusicAlbums.Contains(album) || !album.Songs.Contains(song))
            throw new ArgumentException("Select a track in this project.");
        return ApplyMany(mod, new Dictionary<string, TrackTuning>(StringComparer.OrdinalIgnoreCase) { [Output(album, song)] = tuning });
    }

    public static bool ApplyMany(Mod mod, IReadOnlyDictionary<string, TrackTuning> changes)
    {
        foreach (var tuning in changes.Values)
            if (tuning.Quality is < -1 or > 10 || tuning.GainDb is < -12 or > 0)
                throw new ArgumentOutOfRangeException(nameof(changes));

        var updates = new List<(Song Song, TrackTuning? Value)>();
        foreach (var (album, song) in MusicProjectEntries.Tracks(mod))
        {
            if (!changes.TryGetValue(Output(album, song), out var settings)) continue;
            TrackTuning? value = settings == new TrackTuning() ? null : settings;
            if (song.Tuning != value) updates.Add((song, value));
        }
        foreach (var (song, value) in updates) song.Tuning = value;
        return updates.Count > 0;
    }
}
