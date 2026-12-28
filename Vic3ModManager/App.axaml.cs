using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Vic3ModManager;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            bool smokeTest = desktop.Args?.Contains("--smoke-test") == true;
            string? smokeDirectory = smokeTest ? Path.Combine(Path.GetTempPath(), $"vic3-ui-test-{Guid.NewGuid():N}") : null;
            ApplicationPaths paths = smokeDirectory is null
                ? ApplicationPaths.ForCurrentUser()
                : new ApplicationPaths(Path.Combine(smokeDirectory, "config"), Path.Combine(smokeDirectory, "data"), Path.Combine(smokeDirectory, "cache"));
            UiText.SetLanguage(smokeTest ? "en" : System.Globalization.CultureInfo.CurrentUICulture.Name);
            var projects = new ProjectStore(paths.ProjectsDirectory, smokeTest ? null : Path.Combine(Environment.CurrentDirectory, "Mods"));
            AppConfig config;
            string? startupWarning = null;
            try
            {
                config = AppConfig.Load(paths.ConfigurationFile, smokeTest ? null : Path.Combine(Environment.CurrentDirectory, "config.json"));
            }
            catch (Exception exception)
            {
                if (smokeTest) throw;
                config = AppConfig.CreateDefault(paths.ConfigurationFile);
                startupWarning = Tr("LoadPreferencesError", exception.Message);
                if (File.Exists(paths.ConfigurationFile))
                {
                    try
                    {
                        File.Copy(paths.ConfigurationFile, paths.ConfigurationFile + $".backup-{Guid.NewGuid():N}");
                    }
                    catch (Exception backupError)
                    {
                        startupWarning += Tr("BackupPreferencesError", backupError.Message);
                    }
                }
            }

            // Keep the existing English smoke checks deterministic under any desktop locale.
            if (smokeTest) config.InterfaceLanguage = "en";
            InterfaceLanguage.Apply(config.InterfaceLanguage);
            var window = new MainWindow(projects, config, startupWarning);
            desktop.MainWindow = window;
            if (smokeTest)
            {
                window.Opened += async (_, _) =>
                {
                    int exitCode = await window.RunSmokeTestAsync();
                    if (smokeDirectory is not null && Directory.Exists(smokeDirectory)) Directory.Delete(smokeDirectory, recursive: true);
                    window.AllowSmokeTestClose();
                    desktop.Shutdown(exitCode);
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
