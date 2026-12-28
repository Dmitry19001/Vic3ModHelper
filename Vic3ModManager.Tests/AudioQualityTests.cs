using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class AudioQualityTests
{
    [FfmpegFact]
    public async Task VorbisQualityAndGainAreAppliedOnlyToConvertedTracks()
    {
        using var temp = new TemporaryDirectory();
        var mod = new Mod("Radio", "Test", "1.0");
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(mod, "Album");
        string flac = MediaConversionTests.Fixture("tone.flac");
        byte[] sourceBytes = File.ReadAllBytes(flac);
        TrackImportResult imported = MusicTrackEditor.ImportTracks(mod, album, [flac, TemporaryDirectory.TestAudioPath],
            ffmpegDirectory: MediaConversionTests.FfmpegDirectory);
        Assert.Empty(imported.Failures);
        Song converted = imported.Tracks[0];
        Song copied = imported.Tracks[1];
        string compact = temp.GetPath("compact");
        string high = temp.GetPath("high");
        var exporter = new ModExporter();
        await exporter.ExportAsync(mod, compact, MediaConversionTests.FfmpegDirectory,
            options: new ModExportOptions(VorbisQuality: 5, ConversionGainDb: 0));
        ModExportResult result = await exporter.ExportAsync(mod, high, MediaConversionTests.FfmpegDirectory,
            options: new ModExportOptions(VorbisQuality: 9, ConversionGainDb: -2));
        Assert.Equal(1, result.ConvertedAudioFiles);
        using var oldReader = new NVorbis.VorbisReader(Path.Combine(compact, converted.MusicPath!));
        using var newReader = new NVorbis.VorbisReader(Path.Combine(high, converted.MusicPath!));
        Assert.Equal(160000, oldReader.NominalBitrate);
        Assert.Equal(320000, newReader.NominalBitrate);
        Assert.Equal(44100, newReader.SampleRate);
        Assert.Equal(2, newReader.Channels);
        Assert.Equal(oldReader.TotalTime, newReader.TotalTime);
        double expectedRatio = Math.Pow(10, -2.0 / 20);
        double actualRatio = RootMeanSquare(newReader) / RootMeanSquare(oldReader);
        Assert.InRange(actualRatio, expectedRatio - 0.02, expectedRatio + 0.02);
        Assert.Equal(sourceBytes, File.ReadAllBytes(flac));
        Assert.Equal(File.ReadAllBytes(TemporaryDirectory.TestAudioPath), File.ReadAllBytes(Path.Combine(high, copied.MusicPath!)));
    }

    private static double RootMeanSquare(NVorbis.VorbisReader reader)
    {
        reader.ClipSamples = false;
        var buffer = new float[8192];
        double sumSquares = 0;
        long count = 0;
        int read;
        while ((read = reader.ReadSamples(buffer, 0, buffer.Length)) > 0)
        {
            for (int index = 0; index < read; index++) sumSquares += (double)buffer[index] * buffer[index];
            count += read;
        }
        return Math.Sqrt(sumSquares / count);
    }
}
