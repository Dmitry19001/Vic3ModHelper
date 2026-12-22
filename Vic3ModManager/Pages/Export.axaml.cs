using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Vic3ModManager.Essentials;
using Vic3ModManager.Windows;

namespace Vic3ModManager;

public partial class Export : UserControl
{
    private readonly MainWindow owner = null!;
    private readonly AppConfig config = null!;
    private readonly StringBuilder log = new();
    private Mod? project;
    private string projectName = string.Empty;
    private CancellationTokenSource? activeExport;
    private string? lastOutput;
    internal bool IsExporting => activeExport is not null;
    internal ModExportResult? LastResult { get; private set; }

    public Export() => InitializeComponent();

    public Export(MainWindow owner, AppConfig config) : this()
    {
        this.owner = owner;
        this.config = config;
        ExportPathTextBox.Text = string.IsNullOrWhiteSpace(config.ExportDirectory)
            ? ApplicationPaths.GetDefaultGameModDirectory() : config.ExportDirectory;
        UpdateDestination();
    }

    internal void LoadProject(Mod? mod, string? draftName = null)
    {
        if (project != mod)
        {
            project = mod;
            lastOutput = null;
            LastResult = null;
            ResetLog();
        }
        projectName = draftName ?? project?.Name ?? string.Empty;
        ProjectName.Text = projectName;
        int albums = project?.MusicAlbums.Count ?? 0;
        int tracks = project?.MusicAlbums.Sum(album => album.Songs.Count) ?? 0;
        int mp3 = project?.MusicAlbums.Sum(album => album.Songs.Count(IsMp3)) ?? 0;
        int coverConversions = project?.MusicAlbums.Count(album => Path.GetExtension(album.CoverImagePath)?.ToLowerInvariant() is ".png" or ".jpg" or ".jpeg") ?? 0;
        ProjectCounts.Text = $"{albums} album(s) · {tracks} track(s) · {(project is null ? 0 : LocalizationEditor.GetLanguages(project).Count)} language(s)";
        ConversionInfo.Text = tracks == 0 ? "Add audio tracks in Music Manager before exporting."
            : $"{mp3} MP3 track reference(s) · {coverConversions} cover conversion(s)";
        UpdateDestination();
    }

    private static bool IsMp3(Song song) => string.Equals(Path.GetExtension(song.OriginalPath), ".mp3", StringComparison.OrdinalIgnoreCase);

    private void ExportPathChanged(object? sender, TextChangedEventArgs e) => UpdateDestination();

    private void UpdateDestination()
    {
        if (OutputPath is null || BeginExportButton is null || OpenOutputButton is null) return;
        try
        {
            OutputPath.Text = project is null ? "Choose a project first." : ExportDestination.GetDirectory(ExportPathTextBox.Text ?? string.Empty, projectName);
            BeginExportButton.IsEnabled = !IsExporting && project?.MusicAlbums.Any(album => album.Songs.Count > 0) == true;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or InvalidDataException or NotSupportedException)
        {
            OutputPath.Text = exception.Message;
            BeginExportButton.IsEnabled = false;
        }
        OpenOutputButton.IsEnabled = !IsExporting && lastOutput is not null && Directory.Exists(lastOutput);
    }

    private async void BrowseDirectory_Click(object? sender, RoutedEventArgs e)
    {
        await owner.RunOperationAsync(async () =>
        {
            using IStorageFolder? suggested = await owner.GetPickerFolderAsync(ExportPathTextBox.Text ?? string.Empty);
            var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Choose the Victoria 3 mod directory", SuggestedStartLocation = suggested, AllowMultiple = false
            });
            if (folders.Count == 0) return;
            using IStorageFolder folder = folders[0];
            ExportPathTextBox.Text = folder.TryGetLocalPath() ?? throw new IOException("Select a local directory.");
        });
    }

    private void DefaultDirectory_Click(object? sender, RoutedEventArgs e) => ExportPathTextBox.Text = ApplicationPaths.GetDefaultGameModDirectory();

    private async void BeginExport_Click(object? sender, RoutedEventArgs e) =>
        await owner.RunOperationAsync(StartExportAsync, keepPageEnabled: true);

    private void CancelExport_Click(object? sender, RoutedEventArgs e)
    {
        if (activeExport is null || activeExport.IsCancellationRequested) return;
        activeExport.Cancel();
        CancelExportButton.IsEnabled = false;
        ExportStatus.Text = "Canceling export…";
        AppendLog("Cancellation requested.");
    }

    private async Task StartExportAsync()
    {
        if (IsExporting) return;
        using var cancellation = new CancellationTokenSource();
        activeExport = cancellation;
        LastResult = null;
        ResetLog();
        SetControlsRunning(true);
        ExportStatus.Text = "Preparing export…";
        owner.Report("Preparing mod export…");
        try
        {
            Mod snapshot = owner.CreateExportSnapshot();
            string destination = ExportDestination.GetDirectory(ExportPathTextBox.Text ?? string.Empty, snapshot.Name);
            string parent = Path.GetDirectoryName(destination)!;
            bool skipMp3 = false;
            bool replace = Directory.Exists(destination);
            ExportDestination.Validate(snapshot, destination, replace);
            int mp3 = snapshot.MusicAlbums.Sum(album => album.Songs.Count(IsMp3));
            if (mp3 > 0 && config.AskForConversionConfirm)
            {
                DialogChoice choice = await CustomMessageBox.ShowConversionAsync(owner, mp3);
                if (choice == DialogChoice.Cancel) { FinishCanceled(); return; }
                skipMp3 = choice == DialogChoice.SkipConversion;
                if (choice == DialogChoice.ConvertDontAsk)
                {
                    config.AskForConversionConfirm = false;
                    SavePreferences();
                }
            }
            if (replace)
            {
                DialogChoice choice = await CustomMessageBox.ShowAsync(owner, "Replace existing export?",
                    $"Replace the entire folder below with the new mod export? Files from the previous export will be removed after the new mod is ready.\n\n{destination}",
                    new DialogOption("Replace folder", DialogChoice.Confirm), new DialogOption("Cancel", DialogChoice.Cancel, true));
                if (choice != DialogChoice.Confirm) { FinishCanceled(); return; }
            }
            AppendLog($"Exporting {snapshot.Name} to {destination}");
            var reporter = new Progress<ExportStageProgress>(update =>
            {
                if (activeExport != cancellation || cancellation.IsCancellationRequested) return;
                ExportStatus.Text = update.Message;
                ExportProgressBar.IsIndeterminate = update.TotalSteps == 0;
                if (update.TotalSteps > 0)
                {
                    int percent = (int)(100L * update.CompletedSteps / update.TotalSteps);
                    ExportProgressBar.Value = percent;
                    ExportPercentage.Text = $"{percent}%";
                }
                AppendLog(update.Message);
            });
            ModExportOptions options = new(skipMp3, replace, RequireTracks: true);
            ModExportResult result = await Task.Run(() => new ModExporter().ExportAsync(snapshot, destination,
                ffmpegDirectory: config.FfmpegDirectory, cancellationToken: cancellation.Token, options: options, stageProgress: reporter));
            LastResult = result;
            lastOutput = result.Destination;
            ExportProgressBar.IsIndeterminate = false;
            ExportProgressBar.Value = 100;
            ExportPercentage.Text = "100%";
            ExportStatus.Text = result.SkippedTracks == 0 ? "Export complete" : $"Export complete · {result.SkippedTracks} MP3 track reference(s) skipped";
            AppendLog($"Export complete. {result.Albums} album(s), {result.Tracks} track(s), {result.ConvertedAudioFiles} converted audio file(s), {result.ConvertedCovers} converted cover(s).");
            if (result.RetainedBackupDirectory is not null)
                AppendLog($"Previous export cleanup was incomplete. Remaining files are at {result.RetainedBackupDirectory}.");
            config.ExportDirectory = parent;
            SavePreferences();
            owner.Report($"Exported {snapshot.Name}.");
        }
        catch (OperationCanceledException) { FinishCanceled(); }
        catch (Exception exception)
        {
            ExportStatus.Text = "Export failed";
            AppendLog(exception.Message);
            owner.Report("Export failed. See the export log.");
        }
        finally
        {
            activeExport = null;
            ExportProgressBar.IsIndeterminate = false;
            SetControlsRunning(false);
        }
    }

    private void FinishCanceled()
    {
        ExportStatus.Text = "Export canceled";
        AppendLog("Export canceled.");
        owner.Report("Export canceled.");
    }

    private void SavePreferences()
    {
        try { config.Save(); }
        catch (Exception exception) { AppendLog($"Could not save export preferences: {exception.Message}"); }
    }

    private void SetControlsRunning(bool running)
    {
        ExportPathTextBox.IsEnabled = !running;
        BrowseDirectoryButton.IsEnabled = !running;
        DefaultDirectoryButton.IsEnabled = !running;
        CancelExportButton.IsEnabled = running;
        UpdateDestination();
    }

    private void ResetLog()
    {
        log.Clear();
        ExportLogTextBlock.Text = string.Empty;
        ExportProgressBar.IsIndeterminate = false;
        ExportProgressBar.Value = 0;
        ExportPercentage.Text = "0%";
        ExportStatus.Text = "Ready to export";
    }

    private void AppendLog(string message)
    {
        log.AppendLine(message);
        ExportLogTextBlock.Text = log.ToString();
        Dispatcher.UIThread.Post(() => ExportLogScrollView.ScrollToEnd(), DispatcherPriority.Background);
    }

    private async void OpenOutput_Click(object? sender, RoutedEventArgs e)
    {
        if (lastOutput is not { } path) return;
        await owner.RunOperationAsync(async () =>
        {
            if (!await owner.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path)))
                throw new IOException($"Could not open '{path}'.");
        });
    }
}
