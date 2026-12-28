using Vic3ModManager.Audio;
using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class AudioTuningTests
{
    private static (Mod, MusicAlbum, Song, Song) Pair(string source)
    {
        Mod mod = new("Tuning", "Audio test", "1.0");
        var album = MusicAlbumEditor.CreateAlbum(mod, "Test");
        var first = new Song(new LocalizableTextEntry("first"), source) { Id = "first", MusicPath = "music/test/first.ogg" };
        var other = new Song(new LocalizableTextEntry("other"), source) { Id = "other", MusicPath = "music/test/other.ogg" };
        album.Songs.AddRange([first, other]);
        return (mod, album, first, other);
    }

    [Fact]
    public void InheritancePersistsAndResetRestoresDefaults()
    {
        using var temp = new TemporaryDirectory();
        var (mod, album, first, second) = Pair("source.flac");
        mod.AudioDefaults = new(8, -1.5m);
        AudioTuning.Apply(mod, album, first, new(Quality: 5));
        AudioTuning.Apply(mod, album, second, new(GainDb: -4));
        var store = new ProjectStore(temp.Root);
        store.Save(mod);
        Mod loaded = store.Load("Tuning");
        Assert.Equal(mod.AudioDefaults, loaded.AudioDefaults);
        var tracks = loaded.MusicAlbums[0].Songs;
        Assert.Equal(new AudioPlan(5, -1.5m, true), AudioTuning.Resolve(tracks[0], loaded.AudioDefaults!));
        Assert.Equal(new AudioPlan(10, -4, true), AudioTuning.Resolve(tracks[1], new(10, -1)));
        Assert.True(AudioTuning.Apply(loaded, loaded.MusicAlbums[0], tracks[0], new()));
        Assert.Null(tracks[0].Tuning);
        Assert.Throws<ArgumentOutOfRangeException>(() => AudioTuning.Apply(mod, album, first, new(GainDb: 2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => AudioTuning.Apply(mod, album, first, new(Quality: 11)));
    }

    [Fact]
    public async Task SharedGamePathSynchronizesAcrossCategoriesAndRejectsConflicts()
    {
        using var temp = new TemporaryDirectory();
        var (mod, album, first, second) = Pair(TemporaryDirectory.TestAudioPath);
        var other = MusicAlbumEditor.CreateAlbum(mod, "Second");
        album.Songs.Remove(second);
        other.Songs.Add(second);
        second.MusicPath = @"music\test\first.ogg";
        AudioTuning.Apply(mod, album, first, new(7, -3, true));
        Assert.Equal(first.Tuning, second.Tuning);
        string replacement = temp.CopyAudio("replacement.ogg");
        MusicTrackEditor.RelinkTrack(mod, album, first, replacement);
        Assert.Equal(replacement, second.OriginalPath);
        Assert.Equal(-3m, second.Tuning!.GainDb);
        second.Tuning = null;
        await Assert.ThrowsAsync<InvalidDataException>(() => new ModExporter().ExportAsync(mod, temp.GetPath("conflict"),
            options: new(SkipAudioConversion: true)));
        AudioTuning.Apply(mod, album, first, new());
        Assert.False(AudioTuning.NeedsConversion(second));
    }

    [FfmpegFact]
    public async Task VerifiedCandidatesAreReusedAndDifferentOutputsRemainIndependent()
    {
        using var temp = new TemporaryDirectory();
        var (mod, album, first, second) = Pair(MediaConversionTests.Fixture("tone.flac"));
        mod.AudioDefaults = new(9, -2);
        AudioTuning.Apply(mod, album, first, new(5, -6));
        var tools = await FfmpegTools.FindAsync(MediaConversionTests.FfmpegDirectory);
        var engine = new AudioAnalysis(tools, temp.Root);
        var review = await engine.ReviewAsync(first.OriginalPath!, AudioTuning.Resolve(first, mod.AudioDefaults), null);
        Assert.Equal("vorbis", review.Result.Codec);
        Assert.InRange(review.Result.Loudness - review.Original.Loudness, -6.3, -5.7);
        Assert.InRange(review.MonitorGain(false), 0.48f, 0.53f);
        Assert.Equal(1, review.MonitorGain(true));
        Assert.NotEmpty(review.Result.Waveform);
        Assert.True(double.IsFinite(review.Result.TruePeak));
        var output = temp.GetPath("output");
        var result = await new ModExporter().ExportAsync(mod, output, MediaConversionTests.FfmpegDirectory,
            options: new(PreviewCacheDirectory: temp.Root));
        Assert.Equal(2, result.ConvertedAudioFiles);
        Assert.Equal(File.ReadAllBytes(review.Output), File.ReadAllBytes(Path.Combine(output, first.MusicPath!)));
        using var reader1 = new NVorbis.VorbisReader(Path.Combine(output, first.MusicPath!));
        using var reader2 = new NVorbis.VorbisReader(Path.Combine(output, second.MusicPath!));
        Assert.Equal(160000, reader1.NominalBitrate);
        Assert.Equal(320000, reader2.NominalBitrate);
        Assert.Null(await engine.Cache.FindAsync(review.Source, review.Plan with { GainDb = -4 }));
        Assert.Null(await engine.Cache.FindAsync(MediaConversionTests.Fixture("tone.wav"), review.Plan));
        File.WriteAllText(review.Output, "invalid");
        Assert.Null(await engine.Cache.FindAsync(review.Source, review.Plan));
        var repaired = await engine.Cache.RenderAsync(review.Source, review.Plan);
        Assert.Equal(repaired, await engine.Cache.FindAsync(review.Source, review.Plan));
        engine.Cache.Trim(0);
        Assert.False(File.Exists(repaired));
    }

    [FfmpegFact]
    public async Task ExplicitReencodingIsIncludedInSkipAndExport()
    {
        using var temp = new TemporaryDirectory();
        var (mod, album, first, second) = Pair(TemporaryDirectory.TestAudioPath);
        AudioTuning.Apply(mod, album, first, new(10, -3, true));
        Assert.True(AudioTuning.NeedsConversion(first));
        Assert.False(AudioTuning.NeedsConversion(second));
        var exporter = new ModExporter();
        var skipped = await exporter.ExportAsync(mod, temp.GetPath("skip"), options: new(SkipAudioConversion: true));
        Assert.Equal(1, skipped.SkippedTracks);
        Assert.False(File.Exists(Path.Combine(skipped.Destination, first.MusicPath!)));
        var output = await exporter.ExportAsync(mod, temp.GetPath("all"), MediaConversionTests.FfmpegDirectory);
        Assert.Equal(1, output.ConvertedAudioFiles);
        byte[] source = File.ReadAllBytes(first.OriginalPath!);
        Assert.Equal(source, File.ReadAllBytes(Path.Combine(output.Destination, second.MusicPath!)));
        Assert.NotEqual(source, File.ReadAllBytes(Path.Combine(output.Destination, first.MusicPath!)));
    }

    [FfmpegFact]
    public async Task AnalysisSupportsVideoSilenceInvalidAndCanceledSources()
    {
        using var temp = new TemporaryDirectory();
        var engine = new AudioAnalysis(await FfmpegTools.FindAsync(MediaConversionTests.FfmpegDirectory), temp.Root);
        var video = MediaConversionTests.Fixture("with-audio.mp4");
        var result = await engine.ReviewAsync(video, new(9, -2, true), null);
        Assert.Equal("vorbis", result.Result.Codec);
        Assert.True(result.Result.Seconds > 0);
        string pcm = await engine.PreparePcmAsync(video, default);
        Assert.Equal("pcm_s16le", (await engine.MeasureAsync(pcm)).Codec);
        var silence = await engine.MeasureAsync(TemporaryDirectory.TestAudioPath);
        Assert.True(double.IsNegativeInfinity(silence.TruePeak));
        await Assert.ThrowsAsync<InvalidDataException>(() => engine.MeasureAsync(MediaConversionTests.Fixture("no-audio.mp4")));
        await Assert.ThrowsAsync<IOException>(() => engine.MeasureAsync(temp.WriteText("bad.ogg", "corrupt")));
        await Assert.ThrowsAsync<FileNotFoundException>(() => engine.Cache.RenderAsync(temp.GetPath("missing"), new(9, -2, true)));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.ReviewAsync(video, new(6, 0, true), null, cts.Token));
        Assert.Empty(Directory.GetFiles(engine.Cache.DirectoryPath, "*.part"));
    }

    [Fact]
    public void GainRecommendationRoundsDownAndRespectsLimits()
    {
        Assert.Equal(-2.5m, AudioAnalysis.SuggestGain(0, 1.1));
        Assert.Equal(-3.0m, AudioAnalysis.SuggestGain(-2, -0.3));
        Assert.Equal(-12m, AudioAnalysis.SuggestGain(-11, 3));
        Assert.Null(AudioAnalysis.SuggestGain(-12, 0));
        Assert.Null(AudioAnalysis.SuggestGain(-2, -1));
        Assert.Null(AudioAnalysis.SuggestGain(-2, double.NegativeInfinity));
    }
}
