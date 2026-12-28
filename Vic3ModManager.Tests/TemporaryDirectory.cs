using System.Text;

namespace Vic3ModManager.Tests;

internal sealed class TemporaryDirectory : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), $"vic3modhelper-tests-{Guid.NewGuid():N}");

    public TemporaryDirectory() => Directory.CreateDirectory(Root);

    public string GetPath(string relative) => Path.GetFullPath(relative, Root);

    public string WriteText(string relative, string content)
    {
        string path = GetPath(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(true));
        return path;
    }

    public string WriteBytes(string relative, byte[] bytes)
    {
        string path = GetPath(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    public string CopyAudio(string relative)
    {
        string destination = GetPath(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(TestAudioPath, destination);
        return destination;
    }

    public static string TestAudioPath => Path.Combine(AppContext.BaseDirectory, "Fixtures", "silence.ogg");

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
