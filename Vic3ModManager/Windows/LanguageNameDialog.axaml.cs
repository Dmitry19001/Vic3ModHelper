using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Vic3ModManager.Essentials;

namespace Vic3ModManager.Windows;

public partial class LanguageNameDialog : Window
{
    private Mod? project;
    private string? previous;

    public LanguageNameDialog() => InitializeComponent();

    public LanguageNameDialog(Mod project, string? previous = null) : this()
    {
        this.project = project;
        this.previous = previous;
        Title = previous is null ? Tr("AddLanguage") : Tr("RenameLanguage");
        ConfirmButton.Content = previous is null ? Tr("Add") : Tr("Rename");
        GameLanguageOption[] options = GameLanguageOption.GetAll();
        LanguageSelector.ItemsSource = options;
        GameLanguages.DefaultLanguages selected = previous is null
            ? options.FirstOrDefault(option => option.Value != GameLanguages.DefaultLanguages.Custom &&
                !LocalizationEditor.GetLanguages(project).Any(language => GameLanguages.SameLanguage(language, option.ProjectName)))?.Value
                ?? GameLanguages.DefaultLanguages.Custom
            : GameLanguages.ToDefaultLanguage(previous);
        LanguageSelector.SelectedItem = options.First(option => option.Value == selected);
        if (previous is not null && selected == GameLanguages.DefaultLanguages.Custom) CustomLanguageInput.Text = previous;
    }

    private void LanguageChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (project is null) return;
        CustomLanguagePanel.IsVisible = (LanguageSelector.SelectedItem as GameLanguageOption)?.Value == GameLanguages.DefaultLanguages.Custom;
        ValidationError.IsVisible = false;
    }

    private void Confirm_Click(object? sender, RoutedEventArgs e)
    {
        if (project is null || LanguageSelector.SelectedItem is not GameLanguageOption option) return;
        string name = option.Value == GameLanguages.DefaultLanguages.Custom ? CustomLanguageInput.Text ?? string.Empty : option.ProjectName;
        try { Close(LocalizationEditor.ValidateLanguageName(project, name, previous)); }
        catch (ArgumentException exception)
        {
            ValidationError.Text = exception.Message;
            ValidationError.IsVisible = true;
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);
    private void Dialog_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close(null);
    }
}
