using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Vic3ModManager.Essentials;

namespace Vic3ModManager.Audio;

public sealed record FmodMeasurement(string Version, string LibraryHash, long Samples, long FullScale, long[] ClippedFrames);

public sealed record AudioLevels(string Codec, int Rate, int Channels, double Seconds, long Bytes,
    double SamplePeak, double TruePeak, double Loudness, double LoudestAt, double PeakAt, float[] Waveform)
{
    public double Kbps => Bytes * 0.008 / Seconds;
}

public sealed record AudioReview(string Source, string Output, AudioPlan Plan, AudioLevels Original, AudioLevels Result,
    FmodMeasurement? Decoder, string? DecoderError)
{
    public decimal? SuggestedGain => AudioAnalysis.SuggestGain(Plan.Convert ? Plan.GainDb : 0, Result.TruePeak);
    public string? SourceHash { get; init; }
    public async Task<bool> IsCurrentAsync(CancellationToken token) =>
        File.Exists(Source) && File.GetLastWriteTimeUtc(Source) == SourceModified &&
        SourceHash == await AudioRenderCache.HashAsync(Source, token).ConfigureAwait(false);

    public DateTime SourceModified { get; } = File.GetLastWriteTimeUtc(Source);

    public float MonitorGain(bool output)
    {
        if (Original.Loudness <= -70 || Result.Loudness <= -70) return 1f;
        double level = output ? Result.Loudness : Original.Loudness;
        return (float)Math.Pow(10, (Math.Min(Original.Loudness, Result.Loudness) - level) / 20);
    }
}

public sealed class AudioAnalysis(FfmpegInstallation tools, string? cacheDirectory = null)
{
    public AudioRenderCache Cache { get; } = new(tools, cacheDirectory);
    public const double Target = -1;

    public static decimal? SuggestGain(decimal current, double truePeak)
    {
        if (!double.IsFinite(truePeak) || truePeak <= Target || current <= -12) return null;
        return Math.Max(-12m, Math.Floor((current + (decimal)(Target - truePeak)) * 2) / 2);
    }

    public async Task<AudioReview> ReviewAsync(string source, AudioPlan plan, string? gameRoot, CancellationToken token = default)
    {
        var modified = File.GetLastWriteTimeUtc(source);
        string output = await Cache.RenderAsync(source, plan, token).ConfigureAwait(false);
        var measurements = new MeasurementCache(Cache.DirectoryPath);
        string inputHash = await AudioRenderCache.HashAsync(source, token).ConfigureAwait(false);
        string outputHash = output == source ? inputHash : await AudioRenderCache.HashAsync(output, token).ConfigureAwait(false);
        string encoder = await AudioRenderCache.HashAsync(tools.FfmpegPath, token).ConfigureAwait(false);
        string probe = await AudioRenderCache.HashAsync(tools.FfprobePath, token).ConfigureAwait(false);
        Task<AudioLevels> Levels(string path, string digest) => measurements.GetAsync($"levels-1|{digest}|{encoder}|{probe}", async () =>
        {
            var levels = await MeasureAsync(path, token).ConfigureAwait(false);
            if (digest != await AudioRenderCache.HashAsync(path, token).ConfigureAwait(false))
                throw new IOException("Audio changed while measuring. Analyze again.");
            return levels;
        }, token);
        var original = await Levels(source, inputHash).ConfigureAwait(false);
        var result = output == source ? original : await Levels(output, outputHash).ConfigureAwait(false);
        FmodMeasurement? decoder = null;
        string? error = null;
        if (!string.IsNullOrEmpty(gameRoot))
        {
            try
            {
                string library = VictoriaGameDiscovery.Validate(gameRoot).FmodLibrary;
                string hash = await AudioRenderCache.HashAsync(library, token).ConfigureAwait(false);
                decoder = await measurements.GetAsync($"fmod-1|{outputHash}|{hash}", async () =>
                {
                    string executable = Environment.ProcessPath!;
                    List<string> args = [];
                    if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                        args.Add(Assembly.GetEntryAssembly()!.Location);
                    args.AddRange(["--fmod-measure", gameRoot, output]);
                    string json = await FfmpegTools.RunAsync(executable, args, "FMOD analysis", token).ConfigureAwait(false);
                    var measurement = JsonSerializer.Deserialize<FmodMeasurement>(json);
                    if (measurement is null || measurement.LibraryHash != hash ||
                        outputHash != await AudioRenderCache.HashAsync(output, token).ConfigureAwait(false))
                        throw new IOException("Game runtime or output changed during measurement.");
                    return measurement;
                }, token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or JsonException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { error = e.Message; }
        }
        token.ThrowIfCancellationRequested();
        if (modified != File.GetLastWriteTimeUtc(source))
            throw new IOException("The source changed during analysis. Analyze again.");
        return new(source, output, plan, original, result, decoder, error) { SourceHash = inputHash };
    }

    public async Task<string> PreparePcmAsync(string path, CancellationToken token)
    {
        Directory.CreateDirectory(Cache.DirectoryPath);
        string wav = Path.Combine(Cache.DirectoryPath, $"{Guid.NewGuid():N}.wav");
        try
        {
            await FfmpegTools.RunAsync(tools.FfmpegPath,
                ["-nostdin", "-v", "error", "-xerror", "-protocol_whitelist", "file", "-i", path, "-map", "0:a:0",
                    "-map_metadata", "-1", "-c:a", "pcm_s16le", "-f", "wav", "-n", wav],
                "Preparing source audio", token).ConfigureAwait(false);
            return wav;
        }
        catch { File.Delete(wav); throw; }
    }

    public async Task<AudioLevels> MeasureAsync(string path, CancellationToken token = default)
    {
        string meta = await FfmpegTools.RunAsync(tools.FfprobePath,
            ["-v", "error", "-protocol_whitelist", "file", "-select_streams", "a:0", "-show_entries",
             "stream=codec_name,sample_rate,channels", "-of", "json", path], "Inspecting audio", token).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(meta);
        var streams = doc.RootElement.GetProperty("streams");
        if (streams.GetArrayLength() == 0) throw new InvalidDataException("This file has no audio stream.");
        var stream = streams[0];
        string codec = stream.GetProperty("codec_name").GetString()!;
        int rate = int.Parse(stream.GetProperty("sample_rate").GetString()!, CultureInfo.InvariantCulture);
        int channels = stream.GetProperty("channels").GetInt32();
        if (rate is < 1000 or > 768000 || channels is < 1 or > 64) throw new InvalidDataException("Unsupported audio layout.");

        // Reduce PCM to 50 ms windows while FFmpeg measures inter-sample peaks and gated loudness.
        long count = 0, peakIndex = 0, loudestIndex = 0;
        double maxEnergy = 0;
        float peak = 0;
        var waveform = new List<float>();
        async Task ReadPcm(Stream pcm, CancellationToken cancellation)
        {
            byte[] buffer = new byte[rate / 20 * channels * sizeof(float)];
            int bytes;
            while ((bytes = await pcm.ReadAtLeastAsync(buffer, buffer.Length, false, cancellation).ConfigureAwait(false)) > 0)
            {
                var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(buffer.AsSpan(0, bytes));
                double energy = 0;
                float high = 0;
                for (int i = 0; i < samples.Length; i++)
                {
                    float sample = Math.Abs(samples[i]);
                    if (!float.IsFinite(sample)) throw new InvalidDataException("The decoder returned an invalid sample.");
                    if (sample > peak) { peak = sample; peakIndex = count + i; }
                    high = Math.Max(high, sample);
                    energy += sample * sample;
                }
                if (energy > maxEnergy) { maxEnergy = energy; loudestIndex = count; }
                count += samples.Length;
                waveform.Add(high);
            }
        }

        string log = await FfmpegTools.RunAsync(tools.FfmpegPath,
            ["-hide_banner", "-nostats", "-nostdin", "-xerror", "-protocol_whitelist", "file", "-i", path, "-map", "0:a:0",
                "-af", "ebur128=peak=true:framelog=verbose", "-c:a", "pcm_f32le", "-f", "f32le", "pipe:1"],
            "Measuring loudness and true peak", token, ReadPcm).ConfigureAwait(false);
        if (count == 0) throw new InvalidDataException("The audio stream is empty.");
        double Measurement(string field)
        {
            var match = Regex.Match(log, @"(?m)^\s*" + field + @":\s*(-?inf|[-+0-9.]+)\s", RegexOptions.RightToLeft);
            if (!match.Success) throw new InvalidDataException($"FFmpeg did not report {field}. Check the ebur128 filter.");
            return match.Groups[1].Value == "-inf" ? double.NegativeInfinity :
                double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        }
        double samplesPerSecond = (double)channels * rate;
        return new(codec, rate, channels, count / samplesPerSecond, new FileInfo(path).Length, 20 * Math.Log10(peak),
            Measurement("Peak"), Measurement("I"), loudestIndex / samplesPerSecond, peakIndex / samplesPerSecond, waveform.ToArray());
    }
}
