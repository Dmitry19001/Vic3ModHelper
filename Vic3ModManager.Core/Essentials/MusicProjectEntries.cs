namespace Vic3ModManager.Essentials;

internal static class MusicProjectEntries
{
    public static IEnumerable<(MusicAlbum Album, Song Song)> Tracks(Mod project) =>
        project.MusicAlbums.SelectMany(album => album.Songs.Select(song => (album, song)));

    public static IEnumerable<LocalizableTextEntry> Localizations(Mod project) =>
        project.MusicAlbums.SelectMany(album => new[] { album.Title }
            .Concat(album.Songs.Select(song => song.Title).OfType<LocalizableTextEntry>()))
            .Concat(project.AdditionalLocalizationEntries);

    public static string TrackId(Song song) => song.Id ?? StringHelpers.FormatString(song.Title?.Key ?? string.Empty);

    public static string MusicPath(MusicAlbum album, Song song) => song.MusicPath ??
        $"music/{StringHelpers.FormatString(album.Title.Key)}/{StringHelpers.FormatString(TrackId(song))}.ogg";

    public static string ExportMusicPath(MusicAlbum album, Song song)
    {
        string path = MusicPath(album, song).Replace('\\', '/');
        return Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase) ? path : Path.ChangeExtension(path, ".ogg");
    }

    public static HashSet<string> UsedIdentifiers(Mod project) => project.MusicAlbums.Select(album => album.Id)
        .Concat(Localizations(project).Select(entry => entry.Key))
        .Concat(Tracks(project).Select(track => TrackId(track.Song)))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static string PortableFileStem(string stem)
    {
        string upper = stem.ToUpperInvariant();
        bool reserved = upper is "CON" or "PRN" or "AUX" or "NUL" ||
            (upper.Length == 4 && (upper.StartsWith("COM") || upper.StartsWith("LPT")) && upper[3] is >= '1' and <= '9');
        return reserved ? stem + "_" : stem;
    }

    public static bool RenameTitle(Mod project, LocalizableTextEntry title, string displayTitle) =>
        LocalizationEditor.SetTranslations(Localizations(project).Append(title).Distinct().Where(entry => entry.Key == title.Key),
            GameLanguages.GetProjectDefaultName(project), displayTitle);
}
