namespace Vic3ModManager.Essentials;

public static class ExportDestination
{
    public static string GetDirectory(string parentDirectory, string projectName)
    {
        if (string.IsNullOrWhiteSpace(parentDirectory) || !Path.IsPathFullyQualified(parentDirectory.Trim()))
            throw new ArgumentException("Choose an absolute path to the Victoria 3 mod directory.");
        string name = StringHelpers.FormatString(projectName);
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidDataException("The mod name is empty or invalid.");
        return Path.Combine(Path.GetFullPath(parentDirectory.Trim()), MusicProjectEntries.PortableFileStem(name));
    }

    public static void Validate(Mod mod, string destinationDirectory, bool replaceExisting)
    {
        string destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destinationDirectory));
        if (Path.GetDirectoryName(destination) is null) throw new IOException("Choose a mod subdirectory, not the root of a drive.");
        if (File.Exists(destination)) throw new IOException($"A file already occupies the export path '{destination}'.");
        if (Directory.Exists(destination))
        {
            if ((File.GetAttributes(destination) & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"The export destination is a symbolic link or junction: '{destination}'.");
            if (!replaceExisting) throw new IOException($"Export destination already exists: '{destination}'. Choose a new mod directory or confirm replacement.");
        }

        string physicalDestination = ResolveLinks(destination);
        if (!string.IsNullOrWhiteSpace(mod.SourceModDirectory))
        {
            string source = Path.GetFullPath(mod.SourceModDirectory);
            string physicalSource = ResolveLinks(source);
            if (IsWithin(source, destination) || IsWithin(destination, source) ||
                IsWithin(physicalSource, physicalDestination) || IsWithin(physicalDestination, physicalSource))
                throw new IOException("The destination overlaps the original mod folder. Export to a separate local mod directory.");
        }

        IEnumerable<string?> sources = MusicProjectEntries.Tracks(mod).Select(track => track.Song.OriginalPath)
            .Concat(mod.MusicAlbums.Select(album => album.CoverImagePath));
        if (!string.IsNullOrWhiteSpace(mod.SourceModDirectory))
            sources = sources.Concat(mod.AdditionalFiles.Select(file => ModRelativePath.Resolve(mod.SourceModDirectory, file)));
        foreach (string? source in sources)
        {
            if (string.IsNullOrWhiteSpace(source)) continue;
            string fullSource = Path.GetFullPath(source);
            if (IsWithin(fullSource, destination) || IsWithin(ResolveLinks(fullSource), physicalDestination))
                throw new IOException($"The destination contains project source media: '{fullSource}'. Choose a separate folder.");
        }
    }

    private static bool IsWithin(string path, string directory)
    {
        string relative = Path.GetRelativePath(directory, path);
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    // Resolve existing ancestors as well as a terminal link so aliases cannot point into source media.
    internal static string ResolveLinks(string path)
    {
        string full = Path.GetFullPath(path);
        string root = Path.GetPathRoot(full)!;
        string current = root;
        foreach (string segment in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            FileSystemInfo? item = Directory.Exists(current) ? new DirectoryInfo(current) : File.Exists(current) ? new FileInfo(current) : null;
            if (item is not null && (item.Attributes & FileAttributes.ReparsePoint) != 0)
                current = item.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? current;
        }
        return Path.GetFullPath(current);
    }

    internal static string? Publish(string staging, string destination, bool replaceExisting)
    {
        if (!replaceExisting)
        {
            Directory.Move(staging, destination);
            return null;
        }

        // The two renames are short, synchronous operations. Restore the previous directory if publishing fails.
        string backup = Path.Combine(Path.GetDirectoryName(destination)!, $".vic3-previous-{Guid.NewGuid():N}");
        Directory.Move(destination, backup);
        try
        {
            Directory.Move(staging, destination);
        }
        catch (Exception publishError)
        {
            try { Directory.Move(backup, destination); }
            catch (Exception restoreError)
            {
                throw new IOException($"Export could not be published. The previous directory is preserved at '{backup}'. {restoreError.Message}", publishError);
            }
            throw;
        }

        try
        {
            Directory.Delete(backup, recursive: true);
            return null;
        }
        catch (IOException) { return backup; }
        catch (UnauthorizedAccessException) { return backup; }
    }
}
