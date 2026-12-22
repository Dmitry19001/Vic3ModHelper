namespace Vic3ModManager.Essentials;

internal static class ModRelativePath
{
    public static string Normalize(string relativePath)
    {
        string normalized = relativePath.Replace('\\', '/');
        string[] parts = normalized.Split('/');
        if (parts.Any(part => string.IsNullOrWhiteSpace(part) || part.EndsWith(' ') || part.EndsWith('.') ||
                MusicProjectEntries.PortableFileStem(part.Split('.')[0]) != part.Split('.')[0] ||
                part.Any(character => char.IsControl(character) || character is ':' or '*' or '?' or '"' or '<' or '>' or '|')))
        {
            throw new InvalidDataException($"Invalid relative mod path '{relativePath}'.");
        }

        return normalized;
    }

    public static string Resolve(string root, string relativePath)
    {
        string normalized = Normalize(relativePath);
        return Path.Combine(root, normalized.Replace('/', Path.DirectorySeparatorChar));
    }

    public static string GetRelativePath(string root, string filePath)
    {
        return Normalize(Path.GetRelativePath(root, filePath));
    }
}
