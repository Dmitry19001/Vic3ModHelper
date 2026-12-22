using Avalonia;

namespace Vic3ModManager;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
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
