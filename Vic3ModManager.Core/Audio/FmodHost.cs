using System.Text.Json;
using Vic3ModManager.Essentials;

namespace Vic3ModManager.Audio;

public sealed record FmodRequest(string Command, string? Path = null, uint Milliseconds = 0, float Volume = 0.25f, uint LoopEnd = 0);
public sealed record FmodReply(bool Success, string? Message, string? Version = null, string State = "Empty", uint PositionMilliseconds = 0, uint LengthMilliseconds = 0);

public static class FmodHost
{
    public static async Task<int> MeasureAsync(string gameRoot, string path)
    {
        try
        {
            var installation = VictoriaGameDiscovery.Validate(gameRoot);
            string hash = await AudioRenderCache.HashAsync(installation.FmodLibrary, default);
            using var player = new FmodPlayer(installation.FmodLibrary, offline: true);
            Console.WriteLine(JsonSerializer.Serialize(player.Measure(path, hash)));
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }

    public static async Task<int> RunAsync(string gameRoot)
    {
        try
        {
            VictoriaGameInstallation installation = VictoriaGameDiscovery.Validate(gameRoot);
            using var player = new FmodPlayer(installation.FmodLibrary);
            Write(player.Status());
            using var reader = new StreamReader(Console.OpenStandardInput());
            Task<string?> input = reader.ReadLineAsync();
            while (true)
            {
                if (await Task.WhenAny(input, Task.Delay(20)).ConfigureAwait(false) == input)
                {
                    string? line = await input.ConfigureAwait(false);
                    if (line is null) return 0;
                    try
                    {
                        FmodRequest request = JsonSerializer.Deserialize<FmodRequest>(line) ?? throw new InvalidDataException("Invalid audio request.");
                        switch (request.Command)
                        {
                            case "open": player.Open(request.Path ?? throw new ArgumentException("No audio file selected.")); break;
                            case "play": player.Play(); break;
                            case "switch": player.Switch(request.Path ?? throw new ArgumentException("Select audio."), request.Volume); break;
                            case "pause": player.Pause(); break;
                            case "loop": player.SetLoop(request.Milliseconds, request.LoopEnd); break;
                            case "seek": player.Seek(request.Milliseconds); break;
                            case "stop": player.Stop(); break;
                            case "volume": player.SetVolume(request.Volume); break;
                            case "status": break;
                            case "quit": Write(player.Status()); return 0;
                            default: throw new ArgumentException("Unknown audio command.");
                        }
                        player.Update();
                        Write(player.Status());
                    }
                    catch (Exception exception) { Write(new FmodReply(false, exception.Message, player.Version)); }
                    input = reader.ReadLineAsync();
                }
                else player.Update();
            }
        }
        catch (Exception exception)
        {
            Write(new FmodReply(false, exception.Message));
            return 1;
        }
    }

    private static void Write(FmodReply reply)
    {
        Console.Out.WriteLine(JsonSerializer.Serialize(reply));
        Console.Out.Flush();
    }
}
