namespace Vic3ModManager.Essentials;

public sealed record TrackImportFailure(string FilePath, string Message);
public sealed record TrackImportResult(IReadOnlyList<Song> Tracks, IReadOnlyList<TrackImportFailure> Failures);

public static class MusicTrackEditor
{
    public static TrackImportResult ImportTracks(Mod project, MusicAlbum album, IEnumerable<string> files,
        CancellationToken cancellationToken = default, string? ffmpegDirectory = null)
    {
        EnsureAlbum(project, album);
        var tracks = new List<Song>();
        var failures = new List<TrackImportFailure>();
        var ffmpeg = new Lazy<FfmpegInstallation>(() =>
            FfmpegTools.FindAsync(ffmpegDirectory, cancellationToken).GetAwaiter().GetResult());
        HashSet<string> usedIdentifiers = MusicProjectEntries.UsedIdentifiers(project);
        var usedPaths = MusicProjectEntries.Tracks(project).Select(track => MusicProjectEntries.ExportMusicPath(track.Album, track.Song))
            .Concat(project.AdditionalFiles).Select(path => path.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);

        string folder = StringHelpers.FormatString(album.Title.Key);
        if (string.IsNullOrWhiteSpace(folder)) folder = StringHelpers.FormatString(album.Id);
        if (string.IsNullOrWhiteSpace(folder)) folder = "Album";
        folder = MusicProjectEntries.PortableFileStem(folder);
        string language = GameLanguages.GetProjectDefaultName(project);

        foreach (string file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var (source, duration) = ReadAudio(file, ffmpeg, cancellationToken);
                string title = Path.GetFileNameWithoutExtension(source);
                if (string.IsNullOrWhiteSpace(title)) title = "Untitled track";
                string baseId = StringHelpers.FormatString(title);
                if (string.IsNullOrWhiteSpace(baseId)) baseId = "Track";
                baseId = MusicProjectEntries.PortableFileStem(baseId);

                string id = baseId;
                string musicPath = $"music/{folder}/{id}.ogg";
                int suffix = 2;
                while (usedIdentifiers.Contains(id) || usedPaths.Contains(musicPath))
                {
                    id = $"{baseId}_{suffix++}";
                    musicPath = $"music/{folder}/{id}.ogg";
                }

                var text = new LocalizableTextEntry(id) { Translations = [new Translation(language, title)] };
                tracks.Add(new Song(text, source, duration) { Id = id, MusicPath = musicPath });
                usedIdentifiers.Add(id);
                usedPaths.Add(musicPath);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or
                ArgumentException or NotSupportedException or FormatException or OverflowException or TagLib.CorruptFileException or TagLib.UnsupportedFormatException or KeyNotFoundException or InvalidOperationException or System.Text.Json.JsonException)
            {
                failures.Add(new TrackImportFailure(file, exception.Message));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        album.Songs.AddRange(tracks);
        return new TrackImportResult(tracks.AsReadOnly(), failures.AsReadOnly());
    }

    public static bool RenameTrack(Mod project, MusicAlbum album, Song song, string title)
    {
        EnsureTrack(project, album, song);
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Enter a track title.", nameof(title));
        string displayTitle = title.Trim();
        if (string.IsNullOrWhiteSpace(song.Title?.Key))
        {
            string baseId = StringHelpers.FormatString(displayTitle);
            if (string.IsNullOrWhiteSpace(baseId)) baseId = "Track";
            baseId = MusicProjectEntries.PortableFileStem(baseId);
            HashSet<string> used = MusicProjectEntries.UsedIdentifiers(project);
            string key = baseId;
            int suffix = 2;
            while (used.Contains(key)) key = $"{baseId}_{suffix++}";
            song.Title = new LocalizableTextEntry(key) { Translations = [] };
            if (string.IsNullOrWhiteSpace(song.Id)) song.Id = key;
        }

        return MusicProjectEntries.RenameTitle(project, song.Title!, displayTitle);
    }

    public static bool RelinkTrack(Mod project, MusicAlbum album, Song song, string filePath, string? ffmpegDirectory = null, CancellationToken cancellationToken = default)
    {
        EnsureTrack(project, album, song);
        var ffmpeg = new Lazy<FfmpegInstallation>(() =>
            FfmpegTools.FindAsync(ffmpegDirectory, cancellationToken).GetAwaiter().GetResult());
        var (source, duration) = ReadAudio(filePath, ffmpeg, cancellationToken);
        string id = MusicProjectEntries.TrackId(song);
        string musicPath = Audio.AudioTuning.Output(album, song);
        bool changed = false;

        // A definition can be referenced by several categories, and several definitions can share one audio file.
        foreach (var track in MusicProjectEntries.Tracks(project))
        {
            Song candidate = track.Song;
            bool sharesDefinition = !string.IsNullOrWhiteSpace(id) && MusicProjectEntries.TrackId(candidate) == id;
            bool sharesFile = (!string.IsNullOrWhiteSpace(id) || song.MusicPath is not null) &&
                Audio.AudioTuning.Output(track.Album, candidate).Equals(musicPath, StringComparison.OrdinalIgnoreCase);
            if (candidate != song && !sharesDefinition && !sharesFile) continue;
            if (candidate.OriginalPath == source && candidate.Duration == duration) continue;

            candidate.OriginalPath = source;
            candidate.Duration = duration;
            changed = true;
        }

        return changed;
    }

    public static void DeleteTrack(Mod project, MusicAlbum album, int index)
    {
        EnsureAlbum(project, album);
        album.RemoveSongAt(index);
    }

    private static (string Path, int Duration) ReadAudio(string filePath, Lazy<FfmpegInstallation> ffmpeg, CancellationToken cancellationToken)
    {
        string path = Path.GetFullPath(filePath);
        if (!File.Exists(path)) throw new FileNotFoundException("The audio file no longer exists.", path);
        return (path, AudioMetadata.ReadDuration(path, ffmpeg, cancellationToken));
    }

    private static void EnsureAlbum(Mod project, MusicAlbum album)
    {
        if (!project.MusicAlbums.Contains(album)) throw new ArgumentException("The album does not belong to this project.", nameof(album));
    }

    private static void EnsureTrack(Mod project, MusicAlbum album, Song song)
    {
        EnsureAlbum(project, album);
        if (!album.Songs.Contains(song)) throw new ArgumentException("The track does not belong to this album.", nameof(song));
    }
}
