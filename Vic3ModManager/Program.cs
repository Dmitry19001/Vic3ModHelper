using Avalonia;
using Vic3ModManager.Audio;

namespace Vic3ModManager;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--mcp")
            return args.Length == 2 ? Assistant.McpBridge.RelayAsync(args[1], Console.OpenStandardInput(),
                Console.OpenStandardOutput(), default).GetAwaiter().GetResult() : 2;
        if (args.Length is 3 or 4 && args[0] == "--fmod-measure")
        {
            if (args.Length == 4) UiText.SetLanguage(args[3]);
            return FmodHost.MeasureAsync(args[1], args[2]).GetAwaiter().GetResult();
        }
        if (args.Length is 2 or 3 && args[0] == "--fmod-host")
        {
            if (args.Length == 3) UiText.SetLanguage(args[2]);
            return FmodHost.RunAsync(args[1]).GetAwaiter().GetResult();
        }
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>();
        if (OperatingSystem.IsLinux())
        {
            Console.WriteLine("Using the native Wayland backend");
            return builder.UseSkia().UseHarfBuzz().UseWayland();
        }

        return builder.UsePlatformDetect();
    }
}
