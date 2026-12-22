using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Vic3ModManager.Essentials;
using Vic3ModManager.Windows;

namespace Vic3ModManager;

public partial class LocalizationManager : UserControl
{
    private const double KeyWidth = 250;
    private const double LanguageWidth = 245;
    private static readonly IBrush HeaderBackground = new SolidColorBrush(Color.Parse("#292B2D"));
    private static readonly IBrush CellBorder = new SolidColorBrush(Color.Parse("#4C4E50"));
    private static readonly IBrush ConflictBorder = new SolidColorBrush(Color.Parse("#DEA25D"));

    private readonly MainWindow owner = null!;
    private Mod? project;
    private bool refreshing = true;
    internal IReadOnlyList<string> Languages { get; private set; } = [];
    internal int VisibleKeyCount { get; private set; }

    public LocalizationManager()
    {
        InitializeComponent();
        TableScroll.SizeChanged += (_, _) => UpdateColumnWidths();
    }
    public LocalizationManager(MainWindow owner) : this() => this.owner = owner;

    internal void LoadProject(Mod? mod)
    {
        project = mod;
        RefreshTable();
    }

    internal void RefreshTable()
    {
        refreshing = true;
        ColumnHeaders.Children.Clear();
        ColumnHeaders.ColumnDefinitions.Clear();
        TranslationGrid.Children.Clear();
        TranslationGrid.RowDefinitions.Clear();
        TranslationGrid.ColumnDefinitions.Clear();
        Languages = project is not null ? LocalizationEditor.GetLanguages(project) : [];
        IReadOnlyList<LocalizationRow> rows = project is not null ? LocalizationEditor.GetRows(project) : [];
        VisibleKeyCount = rows.Count;
        ProjectName.Text = project?.Name ?? "No project open";
        LocalizationCounts.Text = $"{rows.Count} key(s) · {Languages.Count} language(s)";
        LocalizationFileName.Text = project is null ? "Music localization" : $"{StringHelpers.FormatString(project.Name)}_Music";
        DefaultLanguageLabel.Text = $"Default language: {GameLanguages.GetProjectDefaultName(project)}";
        AddLanguageButton.IsEnabled = project is not null;
        EmptyTable.IsVisible = rows.Count == 0 || Languages.Count == 0;
        EmptyTable.Text = Languages.Count == 0 ? "Add a language to begin editing localization." : "Create albums or tracks in Music Manager to add localization keys.";

        // Shared column widths keep headers aligned while the rows scroll vertically.
        ColumnHeaders.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(KeyWidth)));
        TranslationGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(KeyWidth)));
        AddHeader("Localization key", 0, null);
        for (int column = 0; column < Languages.Count; column++)
        {
            ColumnHeaders.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(LanguageWidth)));
            TranslationGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(LanguageWidth)));
            string language = Languages[column];
            AddHeader(string.IsNullOrEmpty(language) ? "Unnamed language" : language, column + 1, language);
        }

        for (int index = 0; index < rows.Count; index++)
        {
            LocalizationRow row = rows[index];
            TranslationGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var key = new SelectableTextBlock
            {
                Text = row.Key, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 6)
            };
            ToolTip.SetTip(key, row.Key);
            var keyCell = new Border { Child = key, BorderBrush = CellBorder, BorderThickness = new Thickness(0, 0, 1, 1) };
            Grid.SetRow(keyCell, index);
            TranslationGrid.Children.Add(keyCell);
            for (int column = 0; column < Languages.Count; column++) AddCell(row, Languages[column], index, column + 1);
        }
        UpdateColumnWidths();
        refreshing = false;
    }

    private void UpdateColumnWidths()
    {
        double width = Math.Max(KeyWidth + Languages.Count * LanguageWidth, TableScroll.Bounds.Width);
        TableLayout.Width = width;
        if (Languages.Count == 0) return;
        double languageWidth = (width - KeyWidth) / Languages.Count;
        for (int column = 1; column < ColumnHeaders.ColumnDefinitions.Count; column++)
        {
            var size = new GridLength(languageWidth);
            ColumnHeaders.ColumnDefinitions[column].Width = size;
            TranslationGrid.ColumnDefinitions[column].Width = size;
        }
    }

    private void AddHeader(string title, int column, string? language)
    {
        var label = new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(label, language is null ? title : $"{title} ({GameLanguages.ToIngameId(language)})");
        var content = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 4 };
        content.Children.Add(label);
        if (language is not null)
        {
            var rename = new Button { Content = "Rename", Tag = language, Padding = new Thickness(6, 4), FontSize = 12 };
            rename.Click += async (_, _) => await RenameLanguageAsync(language);
            Grid.SetColumn(rename, 1);
            content.Children.Add(rename);
            var delete = new Button { Content = "Delete", Tag = language, Padding = new Thickness(6, 4), FontSize = 12 };
            delete.Click += async (_, _) => await DeleteLanguageAsync(language);
            Grid.SetColumn(delete, 2);
            content.Children.Add(delete);
        }
        var header = new Border { Child = content, Background = HeaderBackground, BorderBrush = CellBorder,
            BorderThickness = new Thickness(0, 0, 1, 1), Padding = new Thickness(8, 6), MinHeight = 42 };
        Grid.SetColumn(header, column);
        ColumnHeaders.Children.Add(header);
    }

    private void AddCell(LocalizationRow row, string language, int rowIndex, int column)
    {
        string[] values = row.Translations.TryGetValue(language, out string[]? translations) ? translations : [];
        bool conflict = values.Length > 1;
        var input = new TextBox
        {
            Text = values.Length == 1 ? values[0] : string.Empty,
            PlaceholderText = conflict ? "Conflicting translations" : values.Length == 0 ? row.Key : "Empty translation",
            Tag = (row.Key, language), AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap,
            FontSize = 13, Height = 37, Margin = new Thickness(2), Padding = new Thickness(7, 5)
        };
        if (conflict)
        {
            input.BorderBrush = ConflictBorder;
            ToolTip.SetTip(input, "Conflicting values. Enter the translation to use for all references.\n" + string.Join("\n", values));
        }
        else ToolTip.SetTip(input, values.Length == 0 ? $"Missing translation. Export uses '{row.Key}'." : values[0]);

        Mod? displayedProject = project;
        string previousInput = input.Text ?? string.Empty;
        input.TextChanged += (_, _) =>
        {
            if (refreshing || project is null || displayedProject != project) return;
            string text = input.Text ?? string.Empty;
            if (text == previousInput) return;
            try
            {
                if (LocalizationEditor.SetTranslation(project, row.Key, language, text))
                {
                    input.ClearValue(BorderBrushProperty);
                    input.PlaceholderText = "Empty translation";
                    ToolTip.SetTip(input, string.IsNullOrEmpty(text) ? "Empty translation" : text);
                    owner.MarkLocalizationChanged($"Updated {language} translation for {row.Key}.");
                }
                previousInput = text;
            }
            catch (ArgumentException exception)
            {
                input.Text = previousInput;
                owner.Report(exception.Message);
            }
        };
        Grid.SetRow(input, rowIndex);
        Grid.SetColumn(input, column);
        TranslationGrid.Children.Add(input);
    }

    private async void AddLanguage_Click(object? sender, RoutedEventArgs e)
    {
        if (project is not { } current) return;
        await owner.RunOperationAsync(async () =>
        {
            string? name = await new LanguageNameDialog(current).ShowDialog<string?>(owner);
            if (name is null) return;
            string language = LocalizationEditor.AddLanguage(current, name);
            RefreshTable();
            owner.MarkLocalizationChanged($"Added {language} localization.", languageStructureChanged: true);
        });
    }

    private async Task RenameLanguageAsync(string language)
    {
        if (project is not { } current) return;
        await owner.RunOperationAsync(async () =>
        {
            string? name = await new LanguageNameDialog(current, language).ShowDialog<string?>(owner);
            if (name is null) return;
            string renamed = LocalizationEditor.RenameLanguage(current, language, name);
            if (renamed == language) return;
            RefreshTable();
            owner.MarkLocalizationChanged($"Renamed {language} to {renamed}.", languageStructureChanged: true);
        });
    }

    private async Task DeleteLanguageAsync(string language)
    {
        if (project is not { } current) return;
        await owner.RunOperationAsync(async () =>
        {
            DialogChoice choice = await CustomMessageBox.ShowAsync(owner, "Delete language?",
                $"Remove all {language} translations from this project?",
                new DialogOption("Delete language", DialogChoice.Confirm), new DialogOption("Cancel", DialogChoice.Cancel, true));
            if (choice != DialogChoice.Confirm) return;
            LocalizationEditor.DeleteLanguage(current, language);
            RefreshTable();
            owner.MarkLocalizationChanged($"Deleted {language} localization.", languageStructureChanged: true);
        });
    }
}
