using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Vic3ModManager.Essentials;
using Vic3ModManager.Windows;

namespace Vic3ModManager;

public partial class SettingsOverlay : UserControl
{
    private MainWindow? owner;
    private AppConfig? config;
    private bool loading;
    private GameLanguageOption[] languages = GameLanguageOption.GetAll();

    public SettingsOverlay()
    {
        InitializeComponent();
        InterfaceLanguageSelector.ItemsSource = InterfaceLanguage.Options;
        LanguageComboBox.ItemsSource = languages;
    }

    internal void Open(MainWindow window, AppConfig preferences)
    {
        owner = window;
        config = preferences;
        loading = true;
        InterfaceLanguageSelector.SelectedItem = InterfaceLanguage.Options.First(item => item.Code == config.InterfaceLanguage);
        AskForConversionConfirm.IsChecked = config.AskForConversionConfirm;
        ParallelAudio.IsChecked = config.ParallelAudio;
        AutoSaveSettings.IsChecked = config.AutoSaveIsEnabled;
        FfmpegDirectoryInput.Text = config.FfmpegDirectory ?? string.Empty;
        FfmpegStatus.IsVisible = false;
        LanguageComboBox.SelectedItem = languages.FirstOrDefault(language => language.Value == config.ModDefaultLanguage) ?? languages[1];
        SettingsStatus.IsVisible = false;
        loading = false;
        SaveButton.IsEnabled = false;
        IsVisible = true;
    }

    private GameLanguages.DefaultLanguages SelectedLanguage =>
        (LanguageComboBox.SelectedItem as GameLanguageOption)?.Value ?? GameLanguages.DefaultLanguages.English;

    private string SelectedInterfaceLanguage =>
        (InterfaceLanguageSelector.SelectedItem as InterfaceLanguage)?.Code ?? UiText.Language;

    private string FfmpegDirectory => FfmpegDirectoryInput.Text?.Trim() ?? string.Empty;

    internal bool HasChanges => config is not null &&
        (config.AskForConversionConfirm != (AskForConversionConfirm.IsChecked == true) ||
         config.ParallelAudio != (ParallelAudio.IsChecked == true) ||
         config.AutoSaveIsEnabled != (AutoSaveSettings.IsChecked == true) ||
         config.InterfaceLanguage != SelectedInterfaceLanguage ||
         config.ModDefaultLanguage != SelectedLanguage ||
         (config.FfmpegDirectory ?? string.Empty) != FfmpegDirectory);

    private void PreferenceChanged(object? sender, RoutedEventArgs e) => OnPreferencesChanged();
    private void LanguageChanged(object? sender, SelectionChangedEventArgs e) => OnPreferencesChanged();
    private void FfmpegDirectoryChanged(object? sender, TextChangedEventArgs e)
    {
        if (loading || config is null) return;
        FfmpegStatus.IsVisible = false;
        OnPreferencesChanged();
    }

    private void OnPreferencesChanged()
    {
        if (loading || config is null) return;
        SaveButton.IsEnabled = HasChanges;
        if (HasChanges && (config.AutoSaveIsEnabled || AutoSaveSettings.IsChecked == true)) SavePreferences();
        else SettingsStatus.IsVisible = false;
    }

    internal bool SavePreferences()
    {
        if (config is null) return false;
        var previous = (config.AskForConversionConfirm, config.AutoSaveIsEnabled, config.ModDefaultLanguage, config.FfmpegDirectory, config.ParallelAudio, config.InterfaceLanguage);
        config.AskForConversionConfirm = AskForConversionConfirm.IsChecked == true;
        config.ParallelAudio = ParallelAudio.IsChecked == true;
        config.AutoSaveIsEnabled = AutoSaveSettings.IsChecked == true;
        config.InterfaceLanguage = SelectedInterfaceLanguage;
        config.ModDefaultLanguage = SelectedLanguage;
        config.FfmpegDirectory = FfmpegDirectory;
        try
        {
            config.Save();
        }
        catch (Exception exception)
        {
            (config.AskForConversionConfirm, config.AutoSaveIsEnabled, config.ModDefaultLanguage, config.FfmpegDirectory, config.ParallelAudio, config.InterfaceLanguage) = previous;
            SettingsStatus.Text = Tr("SaveSettingsError", exception.Message);
            SettingsStatus.IsVisible = true;
            SaveButton.IsEnabled = true;
            return false;
        }

        if (UiText.Language != config.InterfaceLanguage)
        {
            loading = true;
            try
            {
                InterfaceLanguage.Apply(config.InterfaceLanguage);
                languages = GameLanguageOption.GetAll();
                LanguageComboBox.ItemsSource = languages;
                LanguageComboBox.SelectedItem = languages.FirstOrDefault(item => item.Value == config.ModDefaultLanguage) ?? languages[1];
                FfmpegStatus.IsVisible = false;
                owner?.RefreshLanguage();
            }
            finally { loading = false; }
        }
        SettingsStatus.Text = Tr("SettingsSaved");
        SettingsStatus.IsVisible = true;
        SaveButton.IsEnabled = false;
        owner?.Report(Tr("SettingsSaved"));
        return true;
    }

    private async void BrowseFfmpeg_Click(object? sender, RoutedEventArgs e)
    {
        if (owner is not { } window) return;
        await window.RunOperationAsync(async () =>
        {
            using IStorageFolder? suggested = await window.GetPickerFolderAsync(FfmpegDirectory);
            var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = Tr("ChooseFfmpegDirectory"),
                SuggestedStartLocation = suggested,
                AllowMultiple = false
            });
            if (folders.Count == 0) return;
            using IStorageFolder folder = folders[0];
            FfmpegDirectoryInput.Text = folder.TryGetLocalPath() ?? throw new IOException(Tr("SelectLocalDirectory"));
        });
    }

    private async void CheckFfmpeg_Click(object? sender, RoutedEventArgs e) => await CheckFfmpegAsync();

    internal async Task<bool> CheckFfmpegAsync()
    {
        string directory = FfmpegDirectory;
        CheckFfmpegButton.IsEnabled = false;
        FfmpegStatus.Text = Tr("CheckingFfmpeg");
        FfmpegStatus.IsVisible = true;
        try
        {
            FfmpegInstallation installation = await FfmpegTools.FindAsync(directory);
            FfmpegStatus.Text = Tr("FfmpegReady", installation.FfmpegPath);
            return true;
        }
        catch (Exception exception)
        {
            FfmpegStatus.Text = exception.Message;
            return false;
        }
        finally
        {
            FfmpegStatus.IsVisible = directory == FfmpegDirectory && IsVisible;
            CheckFfmpegButton.IsEnabled = true;
        }
    }

    private async void FmodPreview_Click(object? sender, RoutedEventArgs e)
    {
        if (owner is not null && config is not null) await new FmodPreviewWindow(config).ShowDialog(owner);
    }

    private void Save_Click(object? sender, RoutedEventArgs e) => SavePreferences();

    private async void Close_Click(object? sender, RoutedEventArgs e) => await TryCloseAsync();

    internal async Task<bool> TryCloseAsync()
    {
        if (owner is null) return true;
        if (HasChanges)
        {
            DialogChoice choice = await CustomMessageBox.ShowAsync(owner, Tr("UnsavedSettings"), Tr("SaveSettingsQuestion"),
                new DialogOption(Tr("Save"), DialogChoice.Save, true), new DialogOption(Tr("Discard"), DialogChoice.Discard),
                new DialogOption(Tr("Cancel"), DialogChoice.Cancel));
            if (choice == DialogChoice.Cancel) return false;
            if (choice == DialogChoice.Save && !SavePreferences()) return false;
        }

        IsVisible = false;
        owner.OnSettingsClosed();
        return true;
    }
}
