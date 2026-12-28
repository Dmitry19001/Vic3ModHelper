using Newtonsoft.Json;
using System.Text;
using Vic3ModManager.Essentials;

namespace Vic3ModManager;

public sealed class AppConfig
{
    private const string AppConfigVersion = "0.3";
    private static readonly Lazy<AppConfig> Default = new(() => Load(ApplicationPaths.ForCurrentUser().ConfigurationFile,
        Path.Combine(Environment.CurrentDirectory, "config.json")));

    private string configPath = ApplicationPaths.ForCurrentUser().ConfigurationFile;

    public string ConfigVersion { get; set; } = AppConfigVersion;
    public string InterfaceLanguage { get; set; } = UiText.ResolveLanguage(System.Globalization.CultureInfo.CurrentUICulture.Name);
    public bool AskForConversionConfirm { get; set; } = true;
    public bool ParallelAudio { get; set; } = true;
    [JsonIgnore] public int AudioWorkers => ParallelAudio ? 2 : 1;
    public bool AutoSaveIsEnabled { get; set; } = true;
    public string FfmpegDirectory { get; set; } = string.Empty;
    public string ExportDirectory { get; set; } = string.Empty;
    public string GameDirectory { get; set; } = string.Empty;
    public decimal VorbisQuality { get; set; } = AudioConverter.DefaultQuality;
    public decimal ConversionGainDb { get; set; } = AudioConverter.DefaultGainDb;
    public GameLanguages.DefaultLanguages ModDefaultLanguage { get; set; } = GameLanguages.DefaultLanguages.English;
    public static AppConfig Instance => Default.Value;

    public static AppConfig CreateDefault(string configurationFile) => new() { configPath = Path.GetFullPath(configurationFile) };

    public static AppConfig Load(string configurationFile, string? legacyFile = null)
    {
        string path = Path.GetFullPath(configurationFile);
        string? source = File.Exists(path) ? path : legacyFile;
        if (source is null || !File.Exists(source)) return CreateDefault(path);

        AppConfig config = JsonConvert.DeserializeObject<AppConfig>(File.ReadAllText(source))
            ?? throw new InvalidDataException(Tr("InvalidConfig", source));
        config.configPath = path;
        config.InterfaceLanguage = UiText.ResolveLanguage(config.InterfaceLanguage);
        config.VorbisQuality = Math.Clamp(config.VorbisQuality, -1, 10);
        config.ConversionGainDb = Math.Clamp(config.ConversionGainDb, -12, 0);

        if (!File.Exists(path) || config.ConfigVersion != AppConfigVersion)
        {
            config.ConfigVersion = AppConfigVersion;
            config.Save();
        }

        return config;
    }

    public void Save()
    {
        string json = JsonConvert.SerializeObject(this, Formatting.None);
        AtomicFile.WriteAllText(configPath, json, new UTF8Encoding(false));
    }
}
