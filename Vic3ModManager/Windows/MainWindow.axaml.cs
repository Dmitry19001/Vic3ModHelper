using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Vic3ModManager.Essentials;
using Vic3ModManager.Windows;

namespace Vic3ModManager;

public partial class MainWindow : Window
{
    private readonly AppConfig config = null!;
    private readonly Home home = null!;
    private readonly MusicManager musicManager = null!;
    private readonly LocalizationManager localizationManager = null!;
    private readonly Export exportPage = null!;
    private Mod? savedSnapshot;
    private bool modelDirty;
    private bool busy;
    private bool exportOperation;
    private bool refreshingChooser;
    private bool closeApproved;
    private bool closePromptPending;
    private string currentPage = "Home";

    public MainWindow() => InitializeComponent();

    public MainWindow(ProjectStore projects, AppConfig config, string? startupWarning = null) : this()
    {
        Title = $"Vic3ModHelper {typeof(MainWindow).Assembly.GetName().Version!.ToString(2)}";
        Projects = projects;
        this.config = config;
        home = new Home(this, config);
        musicManager = new MusicManager(this, config);
        localizationManager = new LocalizationManager(this);
        exportPage = new Export(this, config);
        PageHost.Content = home;
        Assistant.Attach(this, config);
        SizeChanged += (_, _) => LayoutAssistant();
        ModManager.OnModSwitched += ProjectSwitched;
        Closing += MainWindow_Closing;
        Closed += (_, _) =>
        {
            ModManager.OnModSwitched -= ProjectSwitched;
            Assistant.Shutdown();
            home.DisposePreviews();
        };
        Opened += (_, _) => Console.WriteLine($"Main window opened at {RenderScaling:P0} scale.");

        try
        {
            home.RefreshSavedProjects();
            home.RefreshInstalledMods();
        }
        catch (Exception exception)
        {
            startupWarning = Tr("ProjectListError", exception.Message);
        }

        RefreshProjectChooser();
        if (startupWarning is not null) Report(startupWarning);
    }

    internal ProjectStore Projects { get; } = null!;
    internal bool HasUnsavedChanges => modelDirty || home.HasPendingChanges || musicManager.HasPendingTitle;

    internal void MarkProjectChanged(string message, int? knownLanguages = null)
    {
        assistantUndo = null;
        Assistant.UpdateUndo(false);
        Assistant.RefreshProject();
        modelDirty = true;
        home.RefreshSummary(knownLanguages);
        UpdateSaveButton();
        Report(Tr("UnsavedChanges", message));
    }

    internal void MarkLocalizationChanged(string message, bool languageStructureChanged = false)
    {
        if (languageStructureChanged && ModManager.CurrentMod is { } mod) home.SyncLocalizationDefault(mod);
        // Refresh the hidden title editors so saving cannot reapply stale default-language text.
        musicManager.SyncLocalizationTitles();
        MarkProjectChanged(message, localizationManager.Languages.Count);
    }

    internal void Report(string message)
    {
        StatusText.Text = message;
        Console.WriteLine(message);
    }

    internal async Task RunOperationAsync(Func<Task> operation, bool keepPageEnabled = false)
    {
        if (busy) return;
        busy = true;
        exportOperation = keepPageEnabled;
        if (keepPageEnabled)
        {
            Navigation.IsEnabled = false;
            ProjectChooser.IsEnabled = false;
            SettingsButton.IsEnabled = false;
            UpdateSaveButton();
        }
        else MainChrome.IsEnabled = false;
        try
        {
            await operation();
        }
        catch (Exception exception)
        {
            Report(exception.Message);
            await CustomMessageBox.ShowAsync(this, Tr("OperationFailed"), exception.Message,
                new DialogOption(Tr("OK"), DialogChoice.Confirm, true));
        }
        finally
        {
            busy = false;
            exportOperation = false;
            Navigation.IsEnabled = true;
            SettingsButton.IsEnabled = true;
            ProjectChooser.IsEnabled = ModManager.AllMods.Count > 0;
            MainChrome.IsEnabled = !Settings.IsVisible;
            UpdateSaveButton();
        }
    }

    internal void UpdateSaveButton()
    {
        bool hasProject = ModManager.CurrentMod is not null;
        bool editing = hasProject && home is not null && !home.IsCreating;
        AssistantButton.IsEnabled = editing && !exportOperation;
        SaveProjectButton.IsEnabled = editing && !exportOperation;
        SaveProjectButton.Content = editing && musicManager is not null && HasUnsavedChanges ? Tr("SaveDirty") : Tr("Save");
        MusicNavigation.IsEnabled = editing;
        LocalizationNavigation.IsEnabled = editing;
        ExportNavigation.IsEnabled = editing;
    }

    private void RefreshProjectChooser()
    {
        refreshingChooser = true;
        ProjectChooser.ItemsSource = ModManager.AllMods.ToArray();
        ProjectChooser.SelectedItem = ModManager.CurrentMod;
        ProjectChooser.IsEnabled = ModManager.AllMods.Count > 0 && !exportOperation;
        refreshingChooser = false;
        UpdateSaveButton();
    }

    private void ProjectSwitched(object? sender, EventArgs e)
    {
        assistantUndo = null;
        Assistant.ResetProject();
        LayoutAssistant();
        // Freeze inherited defaults for this project before the first Save or Discard.
        if (ModManager.CurrentMod is { } opened)
            opened.AudioDefaults ??= new Audio.AudioDefaults(config.VorbisQuality, config.ConversionGainDb);
        savedSnapshot = ModManager.CurrentMod is { } mod ? ProjectStore.Copy(mod) : null;
        modelDirty = false;
        home.ShowProject(ModManager.CurrentMod);
        musicManager.LoadProject(ModManager.CurrentMod);
        if (currentPage != "Localization Manager") localizationManager.LoadProject(null);
        RefreshProjectChooser();
        Navigate(currentPage);
    }

    private async void ProjectChooser_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (refreshingChooser || busy || ProjectChooser.SelectedItem is not Mod selected || selected == ModManager.CurrentMod) return;
        await RunOperationAsync(async () =>
        {
            try
            {
                if (await ConfirmLeavingDraftAsync())
                {
                    ModManager.SwitchMod(selected);
                    Report(Tr("Opened", selected.Name));
                }
            }
            finally { RefreshProjectChooser(); }
        });
    }

    private async void Navigation_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string page } || currentPage == page) return;
        await RunOperationAsync(() =>
        {
            if (currentPage == "Music Manager") musicManager.ApplyPendingEdits();
            Navigate(page);
            return Task.CompletedTask;
        });
    }

    private void Navigate(string page)
    {
        currentPage = ModManager.CurrentMod is null ? "Home" : page;
        foreach (Button button in Navigation.Children.OfType<Button>())
        {
            button.Classes.Set("selected", Equals(button.Tag, currentPage));
        }

        if (currentPage == "Home")
        {
            PageHost.Content = home;
            return;
        }

        if (currentPage == "Music Manager")
        {
            musicManager.RefreshCurrentAlbum();
            PageHost.Content = musicManager;
            return;
        }

        if (currentPage == "Localization Manager")
        {
            localizationManager.LoadProject(ModManager.CurrentMod);
            PageHost.Content = localizationManager;
            return;
        }

        if (currentPage == "Export")
        {
            exportPage.LoadProject(ModManager.CurrentMod, home.ReadDraft().Name);
            PageHost.Content = exportPage;
        }
    }

    internal Mod CreateExportSnapshot()
    {
        if (ModManager.CurrentMod is not { } mod || home.IsCreating) throw new InvalidOperationException(Tr("OpenBeforeExport"));
        ProjectDraft draft = home.ReadDraft();
        ValidateDraft(draft);
        musicManager.ApplyPendingEdits();
        Mod snapshot = ProjectStore.Copy(mod);
        snapshot.Name = draft.Name;
        snapshot.Description = draft.Description;
        snapshot.Version = draft.Version;
        snapshot.DefaultLanguage = draft.DefaultLanguage;
        if (snapshot.DefaultLanguage != GameLanguages.DefaultLanguages.Custom) snapshot.CustomDefaultLanguage = null;
        return snapshot;
    }

    internal async Task BeginNewProjectAsync()
    {
        if (!await ConfirmLeavingDraftAsync()) return;
        Navigate("Home");
        Assistant.ResetProject();
        LayoutAssistant();
        home.BeginNew();
        Report(Tr("NewDraft"));
    }

    private static void ValidateDraft(ProjectDraft draft)
    {
        if (draft.Name.Length < 3 || string.IsNullOrWhiteSpace(StringHelpers.FormatString(draft.Name)))
        {
            throw new ArgumentException(Tr("InvalidModName"));
        }
    }

    internal async Task CreateProjectAsync(ProjectDraft draft)
    {
        ValidateDraft(draft);
        var mod = new Mod(draft.Name, draft.Description, draft.Version, defaultLanguage: draft.DefaultLanguage);
        if (await SaveNewProjectAsync(mod)) Report(Tr("CreatedSaved", mod.Name));
    }

    private async Task<bool> SaveNewProjectAsync(Mod mod)
    {
        string path = Projects.GetPath(mod.Name);
        Mod[] matching = ModManager.AllMods.Where(open => SamePath(Projects.GetPath(open.Name), path)).ToArray();
        if (File.Exists(path) || matching.Length > 0)
        {
            DialogChoice choice = await CustomMessageBox.ShowAsync(this, Tr("ReplaceProject"),
                Tr("ReplaceProjectQuestion", mod.Name),
                new DialogOption(Tr("Replace"), DialogChoice.Confirm, true), new DialogOption(Tr("Cancel"), DialogChoice.Cancel));
            if (choice != DialogChoice.Confirm) return false;
        }

        Vic3ModManager.Assistant.Conversation.MoveProject(Projects, null, mod.Name);
        Projects.Save(mod);
        foreach (Mod open in matching) ModManager.RemoveMod(open);
        ActivateProject(mod);
        home.RefreshSavedProjects();
        return true;
    }

    private static bool SamePath(string first, string second) => string.Equals(first, second,
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private void ActivateProject(Mod mod)
    {
        if (!ModManager.AllMods.Contains(mod)) ModManager.AddMod(mod);
        ModManager.SwitchMod(mod);
        Navigate("Home");
    }

    internal Task SaveProjectAsync()
    {
        if (ModManager.CurrentMod is not { } mod || home.IsCreating) return Task.CompletedTask;
        ProjectDraft draft = home.ReadDraft();
        ValidateDraft(draft);
        if (ModManager.AllMods.Any(open => open != mod && SamePath(Projects.GetPath(open.Name), Projects.GetPath(draft.Name))))
        {
            throw new IOException(Tr("ProjectAlreadyOpen", draft.Name));
        }

        musicManager.ApplyPendingEdits();
        string previousName = mod.Name;
        Projects.UpdateMetadata(mod, draft.Name, draft.Description, draft.Version, draft.DefaultLanguage);
        if (previousName != mod.Name)
        {
            Assistant.ResetProject();
            LayoutAssistant();
            Vic3ModManager.Assistant.Conversation.MoveProject(Projects, previousName, mod.Name);
        }
        savedSnapshot = ProjectStore.Copy(mod);
        modelDirty = false;
        home.MarkSaved();
        musicManager.RefreshCurrentAlbum();
        home.RefreshSavedProjects();
        RefreshProjectChooser();
        if (currentPage != "Home") Navigate(currentPage);
        Report(Tr("Saved", mod.Name));
        return Task.CompletedTask;
    }

    private async void SaveProject_Click(object? sender, RoutedEventArgs e) => await RunOperationAsync(SaveProjectAsync);

    private async Task<bool> ConfirmLeavingDraftAsync()
    {
        if (!HasUnsavedChanges) return true;
        if (home.IsCreating)
        {
            DialogChoice draftChoice = await CustomMessageBox.ShowAsync(this, Tr("DiscardDraftQuestion"), Tr("ProjectNotCreated"),
                new DialogOption(Tr("DiscardDraft"), DialogChoice.Discard), new DialogOption(Tr("Cancel"), DialogChoice.Cancel, true));
            return draftChoice == DialogChoice.Discard;
        }

        DialogChoice choice = await CustomMessageBox.ShowAsync(this, Tr("UnsavedProject"), Tr("SaveProjectQuestion"),
            new DialogOption(Tr("Save"), DialogChoice.Save, true), new DialogOption(Tr("Discard"), DialogChoice.Discard), new DialogOption(Tr("Cancel"), DialogChoice.Cancel));
        if (choice == DialogChoice.Cancel) return false;
        if (choice == DialogChoice.Save) await SaveProjectAsync();
        else DiscardProjectChanges();
        return true;
    }

    internal void DiscardProjectChanges()
    {
        if (modelDirty && savedSnapshot is not null)
        {
            ModManager.ReplaceCurrentMod(savedSnapshot);
        }
        else
        {
            home.ShowProject(ModManager.CurrentMod);
            musicManager.RefreshCurrentAlbum();
            localizationManager.LoadProject(ModManager.CurrentMod);
        }
        modelDirty = false;
        UpdateSaveButton();
        Report(Tr("DiscardedChanges"));
    }

    internal async Task OpenSavedProjectAsync(string name)
    {
        if (!await ConfirmLeavingDraftAsync()) return;
        Mod? open = ModManager.AllMods.FirstOrDefault(mod => SamePath(Projects.GetPath(mod.Name), Path.Combine(Projects.DirectoryPath, name + ".json")));
        Mod mod = open ?? Projects.Load(name);
        ActivateProject(mod);
        Report(Tr("Opened", mod.Name));
    }

    internal async Task BrowseProjectAsync(bool restoreBackup = false)
    {
        using IStorageFolder? suggested = await GetPickerFolderAsync(Projects.DirectoryPath);
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = restoreBackup ? Tr("RestoreProject") : Tr("OpenProject"),
            SuggestedStartLocation = suggested,
            AllowMultiple = false,
            FileTypeFilter = restoreBackup
                ? [new FilePickerFileType(Tr("MigrationBackups")) { Patterns = ["*_backup_*.json"] }]
                : [new FilePickerFileType(Tr("ProjectFiles")) { Patterns = ["*.json"] }]
        });
        if (files.Count == 0) return;
        using IStorageFile file = files[0];
        string path = file.TryGetLocalPath() ?? throw new IOException(Tr("LocalProject"));
        if (restoreBackup && !ProjectStore.IsBackup(path)) throw new InvalidDataException(Tr("SelectBackup"));
        await OpenExternalProjectAsync(path);
    }

    internal async Task OpenExternalProjectAsync(string path)
    {
        if (!await ConfirmLeavingDraftAsync()) return;
        Mod mod = Projects.Load(path, isExternalFile: true, persistMigration: false);
        if (SamePath(Path.GetFullPath(path), Projects.GetPath(mod.Name)))
        {
            Mod? open = ModManager.AllMods.FirstOrDefault(project => SamePath(Projects.GetPath(project.Name), Projects.GetPath(mod.Name)));
            ActivateProject(open ?? Projects.Load(path, isExternalFile: true));
            Report(Tr("Opened", mod.Name));
        }
        else if (await SaveNewProjectAsync(mod))
        {
            Report(Tr("OpenedSaved", mod.Name));
        }
    }

    internal async Task BrowseModAsync()
    {
        string start = home.InstalledMods.Count > 0
            ? Path.GetDirectoryName(home.InstalledMods[0].DirectoryPath)!
            : ApplicationPaths.GetDefaultGameModDirectory();
        using IStorageFolder? suggested = await GetPickerFolderAsync(start);
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Tr("SelectModFolder"),
            SuggestedStartLocation = suggested,
            AllowMultiple = false
        });
        if (folders.Count == 0) return;
        using IStorageFolder folder = folders[0];
        string path = folder.TryGetLocalPath() ?? throw new IOException(Tr("LocalMod"));
        await ImportModAsync(path);
    }

    internal async Task<IStorageFolder?> GetPickerFolderAsync(string path)
    {
        return Directory.Exists(path) ? await StorageProvider.TryGetFolderFromPathAsync(new Uri(Path.GetFullPath(path))) : null;
    }

    internal async Task ImportModAsync(string directory)
    {
        if (!await ConfirmLeavingDraftAsync()) return;
        Report(Tr("Importing", Path.GetFileName(directory)));
        ModImportResult result = await Task.Run(() => new ModImporter().Import(directory));
        if (result.Warnings.Count > 0)
        {
            string warnings = string.Join(Environment.NewLine, result.Warnings.Take(15));
            if (result.Warnings.Count > 15) warnings += Tr("MoreWarnings", result.Warnings.Count - 15);
            DialogChoice choice = await CustomMessageBox.ShowAsync(this, Tr("ImportWarnings"), warnings,
                new DialogOption(Tr("ContinueImport"), DialogChoice.Confirm, true), new DialogOption(Tr("Cancel"), DialogChoice.Cancel));
            if (choice != DialogChoice.Confirm) { Report(Tr("ImportCanceled")); return; }
        }

        if (await SaveNewProjectAsync(result.Project))
        {
            Report(Tr("ImportedSaved", result.Project.Name, result.Project.MusicAlbums.Count, result.Project.MusicAlbums.Sum(album => album.Songs.Count)));
        }
    }

    private void Settings_Click(object? sender, RoutedEventArgs e) => OpenSettings();

    internal void OpenSettings()
    {
        MainChrome.IsEnabled = false;
        Settings.Open(this, config);
    }

    internal void RefreshLanguage()
    {
        home.RefreshLanguage();
        musicManager.RefreshLanguage();
        if (currentPage == "Localization Manager") localizationManager.RefreshTable();
        if (currentPage == "Export") exportPage.RefreshLanguage();
        Assistant.RefreshLanguage();
        UpdateSaveButton();
    }

    internal void OnSettingsClosed()
    {
        MainChrome.IsEnabled = !busy;
        if (home.IsCreating && !home.HasPendingChanges) home.BeginNew();
    }

    private async void MainWindow_Closing(object? sender, WindowClosingEventArgs e)
    {
        if (closeApproved || (!busy && !Settings.IsVisible && !HasUnsavedChanges)) return;
        e.Cancel = true;
        if (busy || closePromptPending) return;
        closePromptPending = true;
        try
        {
            if (Settings.IsVisible && !await Settings.TryCloseAsync()) return;
            if (!await ConfirmLeavingDraftAsync()) return;
            closeApproved = true;
            Close();
        }
        catch (Exception exception)
        {
            Report(exception.Message);
            await CustomMessageBox.ShowAsync(this, Tr("UnableToSave"), exception.Message,
                new DialogOption(Tr("OK"), DialogChoice.Confirm, true));
        }
        finally
        {
            closePromptPending = false;
        }
    }

    internal void AllowSmokeTestClose() => closeApproved = true;
}
