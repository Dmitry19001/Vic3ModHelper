using System.Text.Json.Nodes;
using Vic3ModManager.Audio;
using Vic3ModManager.Essentials;

namespace Vic3ModManager.Assistant;

public sealed partial class ProjectCommands
{
    private AudioAnalysis? analysis;
    private readonly Dictionary<(string Path, AudioPlan Plan), AudioReview> reviews = [];

    public static decimal? MatchGain(AudioPlan plan, double loudness, double peak, double target)
    {
        if (!plan.Convert || !double.IsFinite(loudness) || loudness <= -70 || !double.IsFinite(peak) ||
            !double.IsFinite(target)) return null;
        double adjustment = Math.Min(target - loudness, AudioAnalysis.Target - peak);
        return Math.Clamp(Math.Floor((plan.GainDb + (decimal)adjustment) * 2) / 2, -12m, 0m);
    }

    public async Task CheckMeasurementsAsync(CancellationToken token)
    {
        foreach (var review in reviews.Values.DistinctBy(r => r.Source))
            if (!await review.IsCurrentAsync(token)) throw new IOException(Tr("AudioChanged"));
    }

    private async Task<AudioReview> ReviewAsync(string id, CancellationToken token)
    {
        string path;
        TrackTuning? tuning = null;
        if (files.ContainsKey(id)) path = Resolve(id);
        else
        {
            var song = Track(id).Song;
            path = song.OriginalPath ?? throw new InvalidDataException(Tr("AudioGone"));
            tuning = song.Tuning;
        }
        var plan = AudioTuning.Resolve(path, tuning, AudioDefaults.For(Draft, config));
        if (reviews.TryGetValue((path, plan), out var cached) && await cached.IsCurrentAsync(token)) return cached;
        analysis ??= new AudioAnalysis(await FfmpegTools.FindAsync(config.FfmpegDirectory, token));
        return reviews[(path, plan)] = await analysis.ReviewAsync(path, plan, config.GameDirectory, token);
    }

    private static double? Finite(double value) => double.IsFinite(value) ? value : null;

    private static object Levels(AudioLevels levels) => new
    {
        levels.Codec, levels.Rate, levels.Channels, levels.Seconds, levels.Bytes,
        lufs = Finite(levels.Loudness), truePeakDb = Finite(levels.TruePeak), samplePeakDb = Finite(levels.SamplePeak)
    };

    private async Task<object> AnalyzeAsync(JsonObject args, CancellationToken token)
    {
        var results = new List<object>();
        foreach (var node in args["ids"]!.AsArray())
        {
            string id = node!.GetValue<string>();
            Progress?.Invoke(Tr("AiAnalyzing", results.Count + 1, args["ids"]!.AsArray().Count, id));
            var review = await ReviewAsync(id, token);
            results.Add(new
            {
                id, review.Plan, source = Levels(review.Original), output = Levels(review.Result),
                peakSafeGainDb = review.Plan.Convert ? review.SuggestedGain : null,
                fmodFullScaleSamples = review.Decoder?.FullScale, fmodVersion = review.Decoder?.Version
            });
        }
        return results;
    }

    private async Task<object> MatchAsync(JsonObject args, CancellationToken token)
    {
        string album = args["album"]!.GetValue<string>();
        var levels = new List<double>();
        var suggestions = new List<object>();
        double target;
        if (args["targetLufs"] is { } explicitTarget) target = (double)Number(explicitTarget);
        else
        {
            var reference = Album(args["reference"]?.GetValue<string>() ?? album);
            int i = 0;
            foreach (var song in reference.Songs)
            {
                Progress?.Invoke(Tr("AiAnalyzing", ++i, reference.Songs.Count, MusicProjectEntries.TrackId(song)));
                var review = await ReviewAsync(MusicProjectEntries.TrackId(song), token);
                double lufs = review.Result.Loudness;
                if (double.IsFinite(lufs) && lufs > -70) levels.Add(lufs);
            }
            if (levels.Count == 0) throw new InvalidDataException(Tr("AiNoReference"));
            levels.Sort();
            target = (levels[(levels.Count - 1) / 2] + levels[levels.Count / 2]) / 2;
        }
        foreach (var song in Album(album).Songs)
        {
            string id = MusicProjectEntries.TrackId(song);
            Progress?.Invoke(Tr("AiAnalyzing", suggestions.Count + 1, Album(album).Songs.Count, id));
            var review = await ReviewAsync(id, token);
            var output = review.Result;
            var gain = MatchGain(review.Plan, output.Loudness, output.TruePeak, target);
            suggestions.Add(new
            {
                id, review.Plan, lufs = Finite(output.Loudness), peak = Finite(output.TruePeak),
                suggestedGainDb = gain, verifyAfterEncoding = gain != null,
                peakLimitUnreachable = gain.HasValue && output.TruePeak + (double)(gain.Value - review.Plan.GainDb) > AudioAnalysis.Target
            });
        }
        return new { targetLufs = target, suggestions };
    }

    private void ApplyTuning(JsonObject args)
    {
        var updates = new Dictionary<string, TrackTuning>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in args["tracks"]!.AsArray())
        {
            string id = item!["id"]!.GetValue<string>();
            var (album, song) = Track(id);
            if (!AudioTuning.NeedsConversion(song)) throw new InvalidOperationException(Tr("AiCopyOnly"));
            var old = AudioTuning.Resolve(song, AudioDefaults.For(Draft, config));
            var tuning = new TrackTuning(Number(item["quality"]!), Number(item["gainDb"]!), song.Tuning?.ReencodeVorbis == true);
            string output = AudioTuning.Output(album, song);
            if (updates.TryGetValue(output, out var existing) && existing != tuning) throw new InvalidDataException(Tr("SharedOutput", output));
            if (song.Tuning == tuning || !updates.TryAdd(output, tuning)) continue;
            RequiresReview |= song.Tuning != null;
            FocusAlbum = album.Id;
            var ids = MusicProjectEntries.Tracks(Draft).Where(t => string.Equals(AudioTuning.Output(t.Album, t.Song), output,
                StringComparison.OrdinalIgnoreCase)).Select(t => MusicProjectEntries.TrackId(t.Song)).Distinct();
            changes.Add($"{string.Join(", ", ids)}   Q{old.Quality}, {old.GainDb} dB → Q{tuning.Quality}, {tuning.GainDb} dB");
        }
        AudioTuning.ApplyMany(Draft, updates);
    }
}
