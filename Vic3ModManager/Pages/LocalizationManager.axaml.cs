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
    private const double RowHeight = 41;
    private readonly Dictionary<int, List<Control>> visibleRows = [];
    private LocalizationIndex? index;
    private const double KeyWidth = 250;
    private const double LanguageWidth = 310;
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
        RowsScroll.ScrollChanged += (_, _) => PresentRows();
        RowsScroll.SizeChanged += (_, _) => PresentRows();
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
        visibleRows.Clear();
        index = project is null ? null : new LocalizationIndex(project);
        Languages = index?.Languages ?? [];
        VisibleKeyCount = index?.Keys.Count ?? 0;
        TranslationGrid.Height = RowHeight * VisibleKeyCount;
        ProjectName.Text = project?.Name ?? Tr("NoProject");
        LocalizationCounts.Text = Tr("TranslationCounts", VisibleKeyCount, Languages.Count);
        LocalizationFileName.Text = project is null ? Tr("MusicLocalization") : $"{StringHelpers.FormatString(project.Name)}_Music";
        DefaultLanguageLabel.Text = Tr("DefaultLanguageLabel", GameLanguageOption.DisplayName(GameLanguages.GetProjectDefaultName(project)));
        AddLanguageButton.IsEnabled = project is not null;
        EmptyTable.IsVisible = VisibleKeyCount == 0 || Languages.Count == 0;
        EmptyTable.Text = Languages.Count == 0 ? Tr("AddLanguageHint") : Tr("AddTranslationKeysHint");

        // Shared column widths keep headers aligned while the rows scroll vertically.
        ColumnHeaders.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(KeyWidth)));
        TranslationGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(KeyWidth)));
        AddHeader(Tr("TranslationKey"), 0, null);
        for (int column = 0; column < Languages.Count; column++)
        {
            ColumnHeaders.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(LanguageWidth)));
            TranslationGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(LanguageWidth)));
            string language = Languages[column];
            AddHeader(string.IsNullOrEmpty(language) ? Tr("UnnamedLanguage") : GameLanguageOption.DisplayName(language), column + 1, language);
        }

        UpdateColumnWidths();
        refreshing = false;
        PresentRows();
    }

    private void PresentRows()
    {
        if (refreshing || index is null) return;
        // A fixed-height scroll surface keeps the scrollbar stable without constructing offscreen editors.
        int capacity = Math.Max(1, (int)Math.Ceiling(RowsScroll.Bounds.Height / RowHeight));
        int top = Math.Clamp((int)(RowsScroll.Offset.Y / RowHeight), 0, Math.Max(0, VisibleKeyCount - capacity));
        int start = Math.Max(0, top - 3);
        int end = Math.Min(VisibleKeyCount, top + capacity + 4);
        foreach (var rowNumber in visibleRows.Keys.Where(i => i < start || i >= end).ToArray())
        {
            foreach (var cell in visibleRows[rowNumber]) TranslationGrid.Children.Remove(cell);
            visibleRows.Remove(rowNumber);
        }
        for (int i = start; i < end; i++)
        {
            if (visibleRows.ContainsKey(i)) continue;
            var row = index.Row(i);
            var key = new SelectableTextBlock
            {
                Text = row.Key, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 6)
            };
            ToolTip.SetTip(key, row.Key);
            var keyCell = new Border { Child = key, BorderBrush = CellBorder, BorderThickness = new Thickness(0, 0, 1, 1) };
            keyCell.VerticalAlignment = VerticalAlignment.Top;
            keyCell.Height = RowHeight;
            keyCell.Margin = new Thickness(0, i * RowHeight, 0, 0);
            TranslationGrid.Children.Add(keyCell);
            var cells = visibleRows[i] = [keyCell];
            for (int column = 0; column < Languages.Count; column++)
                cells.Add(AddCell(row, Languages[column], i, column + 1));
        }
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
            var rename = new Button { Content = Tr("Rename"), Tag = language, Padding = new Thickness(6, 4), FontSize = 12 };
            rename.Click += async (_, _) => await RenameLanguageAsync(language);
            Grid.SetColumn(rename, 1);
            content.Children.Add(rename);
            var delete = new Button { Content = Tr("Delete"), Tag = language, Padding = new Thickness(6, 4), FontSize = 12 };
            delete.Click += async (_, _) => await DeleteLanguageAsync(language);
            Grid.SetColumn(delete, 2);
            content.Children.Add(delete);
        }
        var header = new Border { Child = content, Background = HeaderBackground, BorderBrush = CellBorder,
            BorderThickness = new Thickness(0, 0, 1, 1), Padding = new Thickness(8, 6), MinHeight = 42 };
        Grid.SetColumn(header, column);
        ColumnHeaders.Children.Add(header);
    }

    private TextBox AddCell(LocalizationRow row, string language, int rowIndex, int column)
    {
        string[] values = row.Translations.TryGetValue(language, out string[]? translations) ? translations : [];
        bool conflict = values.Length > 1;
        var input = new TextBox
        {
            Text = values.Length == 1 ? values[0] : string.Empty,
            PlaceholderText = conflict ? Tr("ConflictingTranslations") : values.Length == 0 ? row.Key : Tr("EmptyTranslation"),
            Tag = (row.Key, language), AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap,
            FontSize = 13, Height = 37, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(2, rowIndex * RowHeight + 2, 2, 2), Padding = new Thickness(7, 5)
        };
        if (conflict)
        {
            input.BorderBrush = ConflictBorder;
            ToolTip.SetTip(input, Tr("TranslationConflictHint") + string.Join("\n", values));
        }
        else ToolTip.SetTip(input, values.Length == 0 ? Tr("MissingTranslation", row.Key) : values[0]);

        var displayed = index!;
        string previousInput = input.Text ?? string.Empty;
        input.TextChanged += (_, _) =>
        {
            if (refreshing || project is null || displayed != index) return;
            string text = input.Text ?? string.Empty;
            if (text == previousInput) return;
            try
            {
                if (displayed.SetTranslation(row.Key, language, text))
                {
                    input.ClearValue(BorderBrushProperty);
                    input.PlaceholderText = Tr("EmptyTranslation");
                    ToolTip.SetTip(input, string.IsNullOrEmpty(text) ? Tr("EmptyTranslation") : text);
                    owner.MarkLocalizationChanged(Tr("TranslationUpdated", GameLanguageOption.DisplayName(language), row.Key));
                }
                previousInput = text;
            }
            catch (ArgumentException exception)
            {
                input.Text = previousInput;
                owner.Report(exception.Message);
            }
        };
        Grid.SetColumn(input, column);
        TranslationGrid.Children.Add(input);
        return input;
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
            owner.MarkLocalizationChanged(Tr("LanguageAdded", GameLanguageOption.DisplayName(language)), languageStructureChanged: true);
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
            owner.MarkLocalizationChanged(Tr("LanguageRenamed", GameLanguageOption.DisplayName(language), GameLanguageOption.DisplayName(renamed)), languageStructureChanged: true);
        });
    }

    private async Task DeleteLanguageAsync(string language)
    {
        if (project is not { } current) return;
        await owner.RunOperationAsync(async () =>
        {
            DialogChoice choice = await CustomMessageBox.ShowAsync(owner, Tr("DeleteLanguageQuestion"),
                Tr("DeleteTranslations", GameLanguageOption.DisplayName(language)),
                new DialogOption(Tr("DeleteLanguage"), DialogChoice.Confirm), new DialogOption(Tr("Cancel"), DialogChoice.Cancel, true));
            if (choice != DialogChoice.Confirm) return;
            LocalizationEditor.DeleteLanguage(current, language);
            RefreshTable();
            owner.MarkLocalizationChanged(Tr("LanguageDeleted", GameLanguageOption.DisplayName(language)), languageStructureChanged: true);
        });
    }
}
