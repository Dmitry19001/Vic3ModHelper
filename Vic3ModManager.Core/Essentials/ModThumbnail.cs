namespace Vic3ModManager.Essentials;

public static class ModThumbnail
{
    public const string WorkshopPath = "thumbnail.png";
    public const string LauncherPath = ".metadata/thumbnail.png";

    public static string? GetProjectPath(Mod? mod)
    {
        if (string.IsNullOrWhiteSpace(mod?.SourceModDirectory)) return null;
        string? thumbnail = mod.AdditionalFiles.FirstOrDefault(IsLauncherThumbnail) ??
            mod.AdditionalFiles.FirstOrDefault(file => string.Equals(file, WorkshopPath, StringComparison.OrdinalIgnoreCase));
        return thumbnail is null ? null : ModRelativePath.Resolve(mod.SourceModDirectory, thumbnail);
    }

    public static string? FindInDirectory(string directory) =>
        FindInFolder(Path.Combine(directory, ".metadata")) ?? FindInFolder(directory);

    internal static bool IsLauncherThumbnail(string relativePath) =>
        string.Equals(relativePath.Replace('\\', '/'), LauncherPath, StringComparison.OrdinalIgnoreCase);

    private static string? FindInFolder(string directory)
    {
        if (!Directory.Exists(directory)) return null;
        try
        {
            return Directory.EnumerateFiles(directory).FirstOrDefault(path =>
                string.Equals(Path.GetFileName(path), WorkshopPath, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
