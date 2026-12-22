namespace Vic3ModManager.Essentials;

public static class MusicAlbumEditor
{
    public static MusicAlbum CreateAlbum(Mod project, string title)
    {
        string displayTitle = ValidateTitle(title);
        string baseId = StringHelpers.FormatString(displayTitle);
        if (string.IsNullOrWhiteSpace(baseId))
        {
            throw new ArgumentException("The album title must contain a letter, number or underscore.", nameof(title));
        }
        baseId = MusicProjectEntries.PortableFileStem(baseId);

        HashSet<string> usedKeys = MusicProjectEntries.UsedIdentifiers(project);

        string id = baseId;
        int suffix = 2;
        while (usedKeys.Contains(id)) id = $"{baseId}_{suffix++}";

        string language = GameLanguages.GetProjectDefaultName(project);
        var albumTitle = new LocalizableTextEntry(id)
        {
            Translations = [new Translation(language, displayTitle)]
        };
        var albumToAdd = new MusicAlbum(id, albumTitle);
        project.MusicAlbums.Add(albumToAdd);
        return albumToAdd;
    }

    public static bool RenameAlbum(Mod project, MusicAlbum album, string title)
    {
        EnsureMembership(project, album);
        string displayTitle = ValidateTitle(title);
        // Existing definition IDs and localization keys also identify covers and music paths.
        return MusicProjectEntries.RenameTitle(project, album.Title, displayTitle);
    }

    public static void DeleteAlbum(Mod project, MusicAlbum album)
    {
        EnsureMembership(project, album);
        project.MusicAlbums.Remove(album);
    }

    private static void EnsureMembership(Mod project, MusicAlbum album)
    {
        if (!project.MusicAlbums.Contains(album)) throw new ArgumentException("The album does not belong to this project.", nameof(album));
    }

    private static string ValidateTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Enter an album title.", nameof(title));
        return title.Trim();
    }
}
