using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class MediaFormatsTests
{
    [Theory]
    [InlineData("silence.ogg", false)]
    [InlineData("opus.ogg", true)]
    public void OggProbeReleasesFileImmediately(string fixture, bool requiresConversion)
    {
        using var temp = new TemporaryDirectory();
        string path = temp.GetPath("audio.ogg");
        File.Copy(MediaConversionTests.Fixture(fixture), path);

        Assert.Equal(requiresConversion, AudioMetadata.RequiresConversion(path));
        using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [FfmpegFact]
    public async Task ImportsAudioAndVideoByContentAndExportsOnlyVorbisAudio()
    {
        using var temp = new TemporaryDirectory();
        var mod = new Mod("Mixed media", "Test", "1.0");
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(mod, "Album");
        string unknownExtension = temp.GetPath("Музыка без расширения");
        File.Copy(MediaConversionTests.Fixture("tone.flac"), unknownExtension);
        string[] convertible = new[] { "tone.flac", "tone.wav", "tone.m4a", "opus.ogg", "with-audio.mp4", "with-audio.webm" }
            .Select(MediaConversionTests.Fixture).Append(unknownExtension).ToArray();
        string ogg = TemporaryDirectory.TestAudioPath;
        string noAudio = MediaConversionTests.Fixture("no-audio.mp4");
        string invalid = temp.WriteText("bad.flac", "Not media");
        var sources = convertible.Append(ogg).ToDictionary(path => path, File.ReadAllBytes);
        TrackImportResult imported = MusicTrackEditor.ImportTracks(mod, album, convertible.Concat([ogg, noAudio, invalid]),
            ffmpegDirectory: MediaConversionTests.FfmpegDirectory);
        Assert.Equal(convertible.Length + 1, imported.Tracks.Count);
        Assert.Equal(2, imported.Failures.Count);
        Assert.Contains(imported.Failures, failure => failure.FilePath == noAudio && failure.Message.Contains("no audio stream"));
        Assert.All(imported.Tracks, song =>
        {
            Assert.Equal(1, song.Duration);
            Assert.EndsWith(".ogg", song.MusicPath);
        });
        Assert.All(imported.Tracks.Take(convertible.Length), song => Assert.True(AudioMetadata.RequiresConversion(song.OriginalPath)));
        Assert.False(AudioMetadata.RequiresConversion(ogg));

        mod = ProjectStore.Copy(mod);
        album = mod.MusicAlbums[0];
        string destination = temp.GetPath("export");
        ModExportResult result = await new ModExporter().ExportAsync(mod, destination, MediaConversionTests.FfmpegDirectory);
        Assert.Equal(convertible.Length, result.ConvertedAudioFiles);
        Assert.Equal(convertible.Length + 1, result.Tracks);
        foreach (Song song in album.Songs)
        {
            string output = Path.Combine(destination, song.MusicPath!);
            using var vorbis = new NVorbis.VorbisReader(output);
            Assert.InRange(vorbis.TotalTime.TotalSeconds, 1, 1.6);
            Assert.Equal(sources[song.OriginalPath!], File.ReadAllBytes(song.OriginalPath!));
        }
        Assert.Equal(sources[ogg], File.ReadAllBytes(Path.Combine(destination, album.Songs[^1].MusicPath!)));
        Assert.Empty(new ModImporter().Import(destination).Warnings);

        string skippedPath = temp.GetPath("skipped");
        ModExportResult skipped = await new ModExporter().ExportAsync(mod, skippedPath, temp.GetPath("missing-ffmpeg"),
            options: new ModExportOptions(SkipAudioConversion: true, RequireTracks: true));
        Assert.Equal(convertible.Length, skipped.SkippedTracks);
        Assert.Equal(0, skipped.ConvertedAudioFiles);
        Assert.Single(new ModImporter().Import(skippedPath).Project.MusicAlbums[0].Songs);
    }

    [FfmpegFact]
    public async Task RelinksToVideoAndRejectsVideoWithoutAudio()
    {
        var mod = new Mod("Radio", "Test", "1.0");
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(mod, "Album");
        Song song = Assert.Single(MusicTrackEditor.ImportTracks(mod, album, [TemporaryDirectory.TestAudioPath]).Tracks);
        string? id = song.Id;
        string? path = song.MusicPath;
        string video = MediaConversionTests.Fixture("with-audio.mp4");
        Assert.True(MusicTrackEditor.RelinkTrack(mod, album, song, video, MediaConversionTests.FfmpegDirectory));
        Assert.Equal(video, song.OriginalPath);
        Assert.Equal(id, song.Id);
        Assert.Equal(path, song.MusicPath);
        Assert.Throws<InvalidDataException>(() => MusicTrackEditor.RelinkTrack(mod, album, song,
            MediaConversionTests.Fixture("no-audio.mp4"), MediaConversionTests.FfmpegDirectory));
        Assert.Equal(video, song.OriginalPath);
    }

    [FfmpegFact]
    public async Task CorruptOggCannotBePublishedAsVorbis()
    {
        using var temp = new TemporaryDirectory();
        var mod = new Mod("Radio", "Test", "1.0");
        string source = temp.WriteText("corrupt.ogg", "bad audio");
        MusicAlbumEditor.CreateAlbum(mod, "Album").AddSong(new Song(new LocalizableTextEntry("track"), source, 2));
        IOException error = await Assert.ThrowsAsync<IOException>(() => new ModExporter().ExportAsync(mod, temp.GetPath("export"),
            MediaConversionTests.FfmpegDirectory));
        Assert.Contains("corrupt.ogg", error.Message);
        Assert.Equal([source], Directory.GetFileSystemEntries(temp.Root));
    }
}
