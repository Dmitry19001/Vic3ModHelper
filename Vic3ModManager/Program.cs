using Avalonia;
using Vic3ModManager.Audio;

namespace Vic3ModManager;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--fmod-measure")
            return FmodHost.MeasureAsync(args[1], args[2]).GetAwaiter().GetResult();
        if (args.Length == 2 && args[0] == "--fmod-host")
            return FmodHost.RunAsync(args[1]).GetAwaiter().GetResult();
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
