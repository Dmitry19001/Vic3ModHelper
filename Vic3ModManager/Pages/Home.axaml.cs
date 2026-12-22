using Avalonia.Controls;
using Avalonia.Interactivity;
using Vic3ModManager.Essentials;

namespace Vic3ModManager;

internal sealed record ProjectDraft(string Name, string Description, string Version, GameLanguages.DefaultLanguages DefaultLanguage);

public partial class Home : UserControl
{
    private readonly MainWindow owner = null!;
    private readonly AppConfig config = null!;
    private GameLanguageOption[] languages = GameLanguageOption.GetAll();
    private bool refreshing = true;
    private ProjectDraft baseline = new(string.Empty, string.Empty, "1.0", GameLanguages.DefaultLanguages.English);

    // The XAML loader also needs a parameterless constructor for design-time construction.
    public Home() => InitializeComponent();

    public Home(MainWindow owner, AppConfig config) : this()
    {
        this.owner = owner;
        this.config = config;
        DefaultLanguageSelector.ItemsSource = languages;
        ShowProject(ModManager.CurrentMod);
    }

    internal bool IsCreating { get; private set; }
    internal bool HasPendingChanges => ReadDraft() != baseline;
    internal IReadOnlyList<InstalledMusicMod> InstalledMods { get; private set; } = [];

    internal ProjectDraft ReadDraft()
    {
        return new ProjectDraft(ModName.Text?.Trim() ?? string.Empty, ModDescription.Text ?? string.Empty,
            string.IsNullOrWhiteSpace(ModVersion.Text) ? "1.0" : ModVersion.Text.Trim(),
            (DefaultLanguageSelector.SelectedItem as GameLanguageOption)?.Value ?? config.ModDefaultLanguage);
    }

    internal void SetDraft(ProjectDraft draft)
    {
        ModName.Text = draft.Name;
        ModDescription.Text = draft.Description;
        ModVersion.Text = draft.Version;
        DefaultLanguageSelector.SelectedItem = languages.FirstOrDefault(language => language.Value == draft.DefaultLanguage) ?? languages[1];
    }

    internal void ShowProject(Mod? mod)
    {
        refreshing = true;
        IsCreating = mod is null;
        SetLanguageOptions(mod);
        SetDraft(mod is null ? NewDraft() : new ProjectDraft(mod.Name, mod.Description, mod.Version, mod.DefaultLanguage));
        baseline = ReadDraft();
        UpdateFormMode();
        RefreshSummary();
        refreshing = false;
        OnFormChanged();
    }

    internal void BeginNew()
    {
        refreshing = true;
        IsCreating = true;
        SetLanguageOptions(null);
        SetDraft(NewDraft());
        baseline = ReadDraft();
        UpdateFormMode();
        refreshing = false;
        OnFormChanged();
    }

    private void SetLanguageOptions(Mod? mod)
    {
        languages = GameLanguageOption.GetAll(mod?.DefaultLanguage == GameLanguages.DefaultLanguages.Custom ? mod.CustomDefaultLanguage : null);
        DefaultLanguageSelector.ItemsSource = languages;
    }

    internal void SyncLocalizationDefault(Mod mod)
    {
        if (IsCreating) return;
        GameLanguages.DefaultLanguages selected = ReadDraft().DefaultLanguage;
        if (selected == baseline.DefaultLanguage) selected = mod.DefaultLanguage;
        refreshing = true;
        baseline = baseline with { DefaultLanguage = mod.DefaultLanguage };
        SetLanguageOptions(mod);
        DefaultLanguageSelector.SelectedItem = languages.First(option => option.Value == selected);
        refreshing = false;
        OnFormChanged();
    }

    private ProjectDraft NewDraft() => new(string.Empty, string.Empty, "1.0", config.ModDefaultLanguage);

    private void UpdateFormMode()
    {
        FormTitle.Text = IsCreating ? "New mod" : "Mod metadata";
        CreateModButton.IsVisible = IsCreating;
        UpdateModButton.IsVisible = !IsCreating;
        CancelNewButton.IsVisible = IsCreating && ModManager.CurrentMod is not null;
        NewProjectButton.IsEnabled = !IsCreating || HasPendingChanges;
    }

    internal void MarkSaved()
    {
        refreshing = true;
        if (ModManager.CurrentMod is { } mod)
        {
            SetLanguageOptions(mod);
            DefaultLanguageSelector.SelectedItem = languages.First(option => option.Value == mod.DefaultLanguage);
        }
        baseline = ReadDraft();
        refreshing = false;
        RefreshSummary();
        OnFormChanged();
    }

    internal void RefreshSavedProjects()
    {
        string? selected = PreviousModsList.SelectedItem as string;
        string[] names = owner.Projects.GetAvailableMods();
        PreviousModsList.ItemsSource = names;
        if (selected is not null && names.Contains(selected)) PreviousModsList.SelectedItem = selected;
        else if (ModManager.CurrentMod is { } current)
        {
            PreviousModsList.SelectedItem = names.FirstOrDefault(name => name == StringHelpers.FormatString(current.Name));
        }
        NoSavedProjects.IsVisible = names.Length == 0;
        LoadProjectButton.IsEnabled = PreviousModsList.SelectedItem is string;
    }

    internal void RefreshInstalledMods()
    {
        string? selected = (InstalledModsList.SelectedItem as InstalledMusicMod)?.DirectoryPath;
        InstalledMods = InstalledModDiscovery.Find(ApplicationPaths.GetInstalledModSearchDirectories());
        InstalledModsList.ItemsSource = InstalledMods;
        InstalledModsList.PlaceholderText = InstalledMods.Count == 0 ? "No installed music mod found" : "Select installed music mod";
        if (selected is not null)
        {
            InstalledModsList.SelectedItem = InstalledMods.FirstOrDefault(mod => mod.DirectoryPath == selected);
        }
        if (InstalledModsList.SelectedItem is null && InstalledMods.Count == 1) InstalledModsList.SelectedIndex = 0;
        ImportSelectedButton.IsEnabled = InstalledModsList.SelectedItem is InstalledMusicMod;
    }

    internal void RefreshSummary()
    {
        Mod? mod = ModManager.CurrentMod;
        ProjectSummary.IsVisible = mod is not null;
        if (mod is null) return;

        int tracks = mod.MusicAlbums.Sum(album => album.Songs.Count);
        int languagesCount = LocalizationEditor.GetLanguages(mod).Count;
        SummaryCounts.Text = $"{mod.MusicAlbums.Count} album(s) · {tracks} track(s) · {languagesCount} language(s)";
        SummaryAlbums.Text = mod.MusicAlbums.Count == 0 ? "No albums yet" : string.Join("  ·  ", mod.MusicAlbums.Select(album =>
            $"{album.Title.ToStringByLanguage(GameLanguages.GetProjectDefaultName(mod))} ({album.Songs.Count})"));
        SummarySource.IsVisible = !string.IsNullOrWhiteSpace(mod.SourceModDirectory);
        SummarySource.Text = mod.SourceModDirectory is null ? string.Empty : $"Imported from {mod.SourceModDirectory}";
        ToolTip.SetTip(SummarySource, mod.SourceModDirectory);
    }

    private void FormChanged(object? sender, TextChangedEventArgs e) => OnFormChanged();
    private void LanguageChanged(object? sender, SelectionChangedEventArgs e) => OnFormChanged();

    private void OnFormChanged()
    {
        if (refreshing) return;
        DraftStatus.IsVisible = HasPendingChanges;
        DraftStatus.Text = IsCreating ? "New project draft" : "Unsaved metadata changes";
        UpdateModButton.IsEnabled = !IsCreating && HasPendingChanges;
        NewProjectButton.IsEnabled = !IsCreating || HasPendingChanges;
        owner.UpdateSaveButton();
    }

    private void SavedSelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        LoadProjectButton.IsEnabled = PreviousModsList.SelectedItem is string;

    private void InstalledSelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        ImportSelectedButton.IsEnabled = InstalledModsList.SelectedItem is InstalledMusicMod;

    private async void NewProject_Click(object? sender, RoutedEventArgs e) => await owner.RunOperationAsync(owner.BeginNewProjectAsync);
    private void CancelNew_Click(object? sender, RoutedEventArgs e) => ShowProject(ModManager.CurrentMod);
    private async void CreateMod_Click(object? sender, RoutedEventArgs e) => await owner.RunOperationAsync(() => owner.CreateProjectAsync(ReadDraft()));
    private async void UpdateMod_Click(object? sender, RoutedEventArgs e) => await owner.RunOperationAsync(owner.SaveProjectAsync);

    private async void LoadProject_Click(object? sender, RoutedEventArgs e)
    {
        if (PreviousModsList.SelectedItem is string project) await owner.RunOperationAsync(() => owner.OpenSavedProjectAsync(project));
    }

    private async void BrowseProject_Click(object? sender, RoutedEventArgs e) => await owner.RunOperationAsync(owner.BrowseProjectAsync);

    private async void ImportSelected_Click(object? sender, RoutedEventArgs e)
    {
        if (InstalledModsList.SelectedItem is InstalledMusicMod mod) await owner.RunOperationAsync(() => owner.ImportModAsync(mod.DirectoryPath));
    }

    private async void BrowseMod_Click(object? sender, RoutedEventArgs e) => await owner.RunOperationAsync(owner.BrowseModAsync);

    private async void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        await owner.RunOperationAsync(() =>
        {
            RefreshSavedProjects();
            RefreshInstalledMods();
            owner.Report("Project list refreshed.");
            return Task.CompletedTask;
        });
    }
}
