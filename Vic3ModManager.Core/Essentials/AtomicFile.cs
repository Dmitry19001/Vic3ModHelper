using System.Text;

namespace Vic3ModManager.Essentials;

internal static class AtomicFile
{
    public static void WriteAllText(string path, string content, Encoding encoding)
    {
        string fullPath = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);
        string temporaryPath = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");

        try
        {
            File.WriteAllText(temporaryPath, content, encoding);
            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }
}
