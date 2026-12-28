using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Vic3ModManager.Windows;

namespace Vic3ModManager;

public partial class MainWindow
{
    private async Task TestInterfaceLanguagesAsync()
    {
        var title = musicManager.FindControl<TextBox>("AlbumTitleInput")!;
        string? original = title.Text;
        title.Text = "Черновик – keskeneräinen";
        var project = ModManager.CurrentMod!;
        var draft = home.ReadDraft();
        OpenSettings();
        var picker = Settings.FindControl<ComboBox>("InterfaceLanguageSelector")!;
        var autosave = Settings.FindControl<CheckBox>("AutoSaveSettings")!;
        void Select(string code) => picker.SelectedItem = InterfaceLanguage.Options.Single(item => item.Code == code);
        Select("ru");
        await Task.Delay(50);
        Check(config.InterfaceLanguage == "ru" && Equals(HomeNavigation.Content, "Главная") &&
            Equals(Settings.FindControl<Button>("SaveButton")!.Content, "Сохранить настройки"), "Russian interface and autosave");
        Check(Equals(musicManager.FindControl<Button>("DeleteAlbumButton")!.Content, "Удалить альбом") &&
            title.Text == "Черновик – keskeneräinen" && home.ReadDraft() == draft, "Language change preserves pending edits");
        CaptureLanguagePreview(Settings);
        autosave.IsChecked = false;
        Select("fi");
        Check(Settings.HasChanges && config.InterfaceLanguage == "ru" && UiText.Language == "ru", "Manual save holds the interface choice");
        var close = Settings.TryCloseAsync();
        await CompleteDialogAsync(DialogChoice.Discard);
        Check(await close && UiText.Language == "ru", "Discarding language choice leaves Russian active");
        OpenSettings();
        Select("fi");
        Check(Settings.SavePreferences(), "Save Finnish interface");
        await Task.Delay(50);
        Check(Equals(HomeNavigation.Content, "Aloitus") && Equals(MusicNavigation.Content, "Musiikki") &&
            Equals(SaveProjectButton.Content, "Tallenna *") && await Settings.TryCloseAsync(), "Finnish interface");
        Check(project.DefaultLanguage == GameLanguages.DefaultLanguages.English && title.Text == "Черновик – keskeneräinen",
            "Project language is independent of the interface");
        await Task.Delay(50);
        CaptureLanguagePreview(MainChrome);
        title.Text = original;
        var dialog = new LanguageNameDialog(project);
        Task<string?> result = dialog.ShowDialog<string?>(this);
        await CompleteLanguageDialogAsync("Russian", duplicate: "English");
        Check(await result == "Russian", "Finnish language picker returns canonical Russian identifier");
        var finnishDialog = new LanguageNameDialog(project);
        var finnish = finnishDialog.ShowDialog<string?>(this);
        await CompleteLanguageDialogAsync("Finnish");
        Check(await finnish == "Finnish", "Finnish picker uses the canonical Finnish identifier");
        OpenSettings();
        Select("en");
        autosave.IsChecked = true;
        await Task.Delay(50);
        Check(await Settings.TryCloseAsync() && Equals(HomeNavigation.Content, "Home") && UiText.Language == "en",
            "Restore English and autosave");
    }

    private void CaptureLanguagePreview(Control control)
    {
        if (Environment.GetEnvironmentVariable("VIC3_UI_TEST_LANGUAGE_SCREENSHOTS") is not { Length: > 0 } directory) return;
        Directory.CreateDirectory(directory);
        var size = new PixelSize((int)Math.Ceiling(control.Bounds.Width * RenderScaling),
            (int)Math.Ceiling(control.Bounds.Height * RenderScaling));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96 * RenderScaling, 96 * RenderScaling));
        bitmap.Render(control);
        bitmap.Save(Path.Combine(directory, control == Assistant ? "assistant.png" : $"{UiText.Language}.png"), PngBitmapEncoderOptions.Default);
    }
}
