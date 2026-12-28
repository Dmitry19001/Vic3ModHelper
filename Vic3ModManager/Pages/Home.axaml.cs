using Avalonia.Controls;
using Avalonia.Interactivity;
using Vic3ModManager.Essentials;
using Vic3ModManager.Media;

namespace Vic3ModManager;

internal sealed record ProjectDraft(string Name, string Description, string Version, GameLanguages.DefaultLanguages DefaultLanguage);

public partial class Home : UserControl
{
    private readonly MainWindow owner = null!;
    private readonly AppConfig config = null!;
    private GameLanguageOption[] languages = GameLanguageOption.GetAll();
    private bool refreshing = true;
    private ImagePreview? projectThumbnail;
    private ImagePreview? installedThumbnail;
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
        RefreshProjectThumbnail();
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
        RefreshSummary();
        RefreshProjectThumbnail();
        refreshing = false;
        OnFormChanged();
    }

    private void SetLanguageOptions(Mod? mod)
    {
        languages = GameLanguageOption.GetAll(mod?.DefaultLanguage == GameLanguages.DefaultLanguages.Custom ? mod.CustomDefaultLanguage : null);
        DefaultLanguageSelector.ItemsSource = languages;
    }

    internal void RefreshLanguage()
    {
        var selected = ReadDraft().DefaultLanguage;
        refreshing = true;
        SetLanguageOptions(IsCreating ? null : ModManager.CurrentMod);
        DefaultLanguageSelector.SelectedItem = languages.First(item => item.Value == selected);
        refreshing = false;
        UpdateFormMode();
        RefreshSummary();
        RefreshProjectThumbnail();
        RefreshInstalledThumbnail();
        UpdateModPlaceholder();
        OnFormChanged();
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
        FormTitle.Text = IsCreating ? Tr("NewMod") : Tr("ModMetadata");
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
        RestoreBackup.IsVisible = Directory.Exists(owner.Projects.DirectoryPath) &&
            Directory.EnumerateFiles(owner.Projects.DirectoryPath, "*_backup_*.json").Any(ProjectStore.IsBackup);
        PreviousModsList.ItemsSource = names;
        if (selected is not null && names.Contains(selected)) PreviousModsList.SelectedItem = selected;
        else if (ModManager.CurrentMod is { } current)
        {
            PreviousModsList.SelectedItem = names.FirstOrDefault(name => name == StringHelpers.FormatString(current.Name));
        }
        NoSavedProjects.IsVisible = names.Length == 0;
        LoadProjectButton.IsEnabled = PreviousModsList.SelectedItem is string;
    }

    private void UpdateModPlaceholder() =>
        InstalledModsList.PlaceholderText = InstalledMods.Count == 0 ? Tr("NoInstalledMod") : Tr("ChooseInstalledMod");

    internal void RefreshInstalledMods()
    {
        string? selected = (InstalledModsList.SelectedItem as InstalledMusicMod)?.DirectoryPath;
        InstalledMods = InstalledModDiscovery.Find(ApplicationPaths.GetInstalledModSearchDirectories());
        InstalledModsList.ItemsSource = InstalledMods;
        UpdateModPlaceholder();
        if (selected is not null)
        {
            InstalledModsList.SelectedItem = InstalledMods.FirstOrDefault(mod => mod.DirectoryPath == selected);
        }
        if (InstalledModsList.SelectedItem is null && InstalledMods.Count == 1) InstalledModsList.SelectedIndex = 0;
        RefreshInstalledThumbnail();
    }

    internal void RefreshSummary(int? knownLanguages = null)
    {
        Mod? mod = ModManager.CurrentMod;
        ProjectSummary.IsVisible = mod is not null && !IsCreating;
        if (mod is null || IsCreating) return;

        int tracks = mod.MusicAlbums.Sum(album => album.Songs.Count);
        int languagesCount = knownLanguages ?? LocalizationEditor.GetLanguages(mod).Count;
        SummaryCounts.Text = Tr("ProjectCounts", mod.MusicAlbums.Count, tracks, languagesCount);
        SummaryAlbums.Text = mod.MusicAlbums.Count == 0 ? Tr("NoAlbumsYet") : string.Join("  ·  ", mod.MusicAlbums.Select(album =>
            $"{album.Title.ToStringByLanguage(GameLanguages.GetProjectDefaultName(mod))} ({album.Songs.Count})"));
        SummarySource.IsVisible = !string.IsNullOrWhiteSpace(mod.SourceModDirectory);
        SummarySource.Text = mod.SourceModDirectory is null ? string.Empty : Tr("ImportedFrom", mod.SourceModDirectory);
        ToolTip.SetTip(SummarySource, mod.SourceModDirectory);
    }

    private void RefreshProjectThumbnail()
    {
        string? path = IsCreating ? null : ModThumbnail.GetProjectPath(ModManager.CurrentMod);
        ProjectThumbnailPanel.IsVisible = SetThumbnail(ProjectThumbnailImage, ref projectThumbnail, path, out string status);
        ProjectThumbnailStatus.Text = status;
        ProjectThumbnailStatus.IsVisible = path is not null && projectThumbnail is null;
    }

    private void RefreshInstalledThumbnail()
    {
        if (InstalledThumbnailPanel is null || ImportSelectedButton is null) return;
        var selected = InstalledModsList.SelectedItem as InstalledMusicMod;
        ImportSelectedButton.IsEnabled = selected is not null;
        InstalledThumbnailPanel.IsVisible = selected is not null;
        string? path = selected is null ? null : ModThumbnail.FindInDirectory(selected.DirectoryPath);
        InstalledThumbnailFrame.IsVisible = SetThumbnail(InstalledThumbnailImage, ref installedThumbnail, path, out string status);
        InstalledThumbnailStatus.Text = status;
    }

    private static bool SetThumbnail(Image control, ref ImagePreview? preview, string? path, out string status)
    {
        if (path is not null && preview is not null && preview.Matches(new FileInfo(path)))
        {
            status = $"{preview.OriginalSize.Width} × {preview.OriginalSize.Height} px";
            return true;
        }
        control.Source = null;
        preview?.Dispose();
        preview = null;
        ToolTip.SetTip(control, null);
        if (path is null)
        {
            status = Tr("NoPreviewImage");
            return false;
        }
        try
        {
            preview = ImagePreview.Load(new FileInfo(path));
            control.Source = preview.Image;
            status = $"{preview.OriginalSize.Width} × {preview.OriginalSize.Height} px";
            ToolTip.SetTip(control, path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or
            ArgumentException or NotSupportedException or InvalidOperationException)
        {
            status = Tr("ImageUnavailable");
            ToolTip.SetTip(control, exception.Message);
            return false;
        }
    }

    internal void DisposePreviews()
    {
        ProjectThumbnailImage.Source = null;
        InstalledThumbnailImage.Source = null;
        projectThumbnail?.Dispose();
        installedThumbnail?.Dispose();
        projectThumbnail = null;
        installedThumbnail = null;
    }

    private void FormChanged(object? sender, TextChangedEventArgs e) => OnFormChanged();
    private void LanguageChanged(object? sender, SelectionChangedEventArgs e) => OnFormChanged();

    private void OnFormChanged()
    {
        if (refreshing) return;
        DraftStatus.IsVisible = HasPendingChanges;
        DraftStatus.Text = IsCreating ? Tr("Draft") : Tr("UnsavedMetadata");
        UpdateModButton.IsEnabled = !IsCreating && HasPendingChanges;
        NewProjectButton.IsEnabled = !IsCreating || HasPendingChanges;
        owner.UpdateSaveButton();
    }

    private void SavedSelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        LoadProjectButton.IsEnabled = PreviousModsList.SelectedItem is string;

    private void InstalledSelectionChanged(object? sender, SelectionChangedEventArgs e) => RefreshInstalledThumbnail();

    private async void NewProject_Click(object? sender, RoutedEventArgs e) => await owner.RunOperationAsync(owner.BeginNewProjectAsync);
    private void CancelNew_Click(object? sender, RoutedEventArgs e) => ShowProject(ModManager.CurrentMod);
    private async void CreateMod_Click(object? sender, RoutedEventArgs e) => await owner.RunOperationAsync(() => owner.CreateProjectAsync(ReadDraft()));
    private async void UpdateMod_Click(object? sender, RoutedEventArgs e) => await owner.RunOperationAsync(owner.SaveProjectAsync);

    private async void LoadProject_Click(object? sender, RoutedEventArgs e)
    {
        if (PreviousModsList.SelectedItem is string project) await owner.RunOperationAsync(() => owner.OpenSavedProjectAsync(project));
    }

    private async void BrowseProject_Click(object? sender, RoutedEventArgs e) => await owner.RunOperationAsync(() => owner.BrowseProjectAsync());

    private async void RestoreBackup_Click(object? sender, RoutedEventArgs e) =>
        await owner.RunOperationAsync(() => owner.BrowseProjectAsync(restoreBackup: true));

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
            RefreshProjectThumbnail();
            owner.Report(Tr("ProjectsRefreshed"));
            return Task.CompletedTask;
        });
    }
}
