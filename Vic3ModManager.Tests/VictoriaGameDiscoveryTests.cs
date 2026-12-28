using System.Buffers.Binary;
using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public sealed class VictoriaGameDiscoveryTests
{
    [Fact]
    public void FindsCustomSteamLibraryAndRemembersManuallySelectedRoot()
    {
        using var temp = new TemporaryDirectory();
        string steam = temp.GetPath("Steam");
        string library = temp.GetPath("Other Disk/SteamLibrary");
        string game = Path.Combine(library, "steamapps", "common", "Custom Victoria 3");
        CreateGame(game);
        string escaped = library.Replace("\\", "\\\\");
        temp.WriteText("Steam/steamapps/libraryfolders.vdf", $"\"libraryfolders\" {{ \"1\" {{ \"path\" \"{escaped}\" \"apps\" {{ \"529340\" \"1\" }} }} \"2\" \"{escaped}\" }}");
        temp.WriteText("Other Disk/SteamLibrary/steamapps/appmanifest_529340.acf", "\"AppState\" { \"appid\" \"529340\" \"installdir\" \"Custom Victoria 3\" }");
        VictoriaGameInstallation found = Assert.Single(VictoriaGameDiscovery.Find(temp.GetPath("missing"), [steam]));
        Assert.Equal(game, found.RootDirectory);
        Assert.Equal(found, Assert.Single(VictoriaGameDiscovery.Find(game, [])));
        Assert.Empty(VictoriaGameDiscovery.Find(temp.GetPath("missing"), []));
        Assert.Throws<InvalidDataException>(() => VictoriaGameDiscovery.Validate(library));
    }

    [Fact]
    public void MissingOrWrongArchitectureRuntimeIsRejectedAndStalePreferenceFallsBack()
    {
        using var temp = new TemporaryDirectory();
        string stale = temp.GetPath("Moved installation");
        CreateGame(stale);
        string library = VictoriaGameDiscovery.Validate(stale).FmodLibrary;
        File.Delete(library);
        Assert.Throws<FileNotFoundException>(() => VictoriaGameDiscovery.Validate(stale));
        File.WriteAllBytes(library, new byte[128]);
        Assert.Throws<InvalidDataException>(() => VictoriaGameDiscovery.Validate(stale));
        string fallback = temp.GetPath(Path.Combine("Steam", "steamapps", "common", "Victoria 3"));
        CreateGame(fallback);
        Assert.Equal(fallback, Assert.Single(VictoriaGameDiscovery.Find(stale, [temp.GetPath("Steam")])).RootDirectory);
    }

    [Fact]
    public void FindsDistinctInstallationsAcrossLibraryLayoutsAndUsesSavedSelection()
    {
        using var temp = new TemporaryDirectory();
        string first = temp.GetPath("Steam");
        string second = temp.GetPath("Other Library");
        string custom = Path.Combine(second, "steamapps", "common", "Victoria 3");
        CreateGame(Path.Combine(first, "steamapps", "common", "Victoria 3"));
        CreateGame(custom);
        temp.WriteText("Steam/steamapps/libraryfolders.vdf",
            $"\"LibraryFolders\" {{ \"1\" \"{second.Replace("\\", "\\\\")}\" }}");
        if (OperatingSystem.IsLinux())
        {
            string library = VictoriaGameDiscovery.Validate(custom).FmodLibrary;
            File.Move(library, library + ".13.11");
            Assert.EndsWith("libfmod.so.13.11", VictoriaGameDiscovery.Validate(custom).FmodLibrary);
            Directory.CreateSymbolicLink(temp.GetPath("linked steam"), first);
        }
        Assert.Equal(2, VictoriaGameDiscovery.Find(null, [first, temp.GetPath("linked steam"), second]).Count);
        Assert.Equal(2, VictoriaGameDiscovery.Find(null, [first]).Count);
        Assert.Equal(custom, Assert.Single(VictoriaGameDiscovery.Find(custom, [first])).RootDirectory);
    }

    private static void CreateGame(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "game"));
        string binaries = Path.Combine(root, "binaries");
        Directory.CreateDirectory(binaries);
        File.WriteAllBytes(Path.Combine(binaries, OperatingSystem.IsWindows() ? "victoria3.exe" : "victoria3"), [1]);
        var header = new byte[128];
        if (OperatingSystem.IsWindows())
        {
            BinaryPrimitives.WriteUInt16LittleEndian(header, 0x5a4d);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x3c), 64);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(64), 0x4550);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(68), 0x8664);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header, 0x464c457f);
            header[4] = 2;
            header[5] = 1;
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(18), 62);
        }
        File.WriteAllBytes(Path.Combine(binaries, OperatingSystem.IsWindows() ? "fmod.dll" : "libfmod.so"), header);
    }
}
