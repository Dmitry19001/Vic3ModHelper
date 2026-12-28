using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Vic3ModManager.Essentials;
using Vic3ModManager.Windows;
using Vic3ModManager.Audio;

namespace Vic3ModManager;

public partial class Export : UserControl
{
    private readonly MainWindow owner = null!;
    private readonly AppConfig config = null!;
    private readonly Queue<string> log = new();
    private bool flushPending;
    private Mod? project;
    private bool loadingDefaults;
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
        VorbisQualityInput.Value = config.VorbisQuality;
        ConversionGainInput.Value = config.ConversionGainDb;
        VorbisQualityInput.ValueChanged += DefaultsChanged;
        ConversionGainInput.ValueChanged += DefaultsChanged;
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
        if (project is not null)
        {
            loadingDefaults = true;
            AudioDefaults settings = AudioDefaults.For(project, config);
            VorbisQualityInput.Value = settings.Quality;
            ConversionGainInput.Value = settings.GainDb;
            loadingDefaults = false;
        }
        UpdateSummary();
        UpdateDestination();
    }

    private void DefaultsChanged(object? sender, RoutedEventArgs e)
    {
        if (loadingDefaults || project is null || VorbisQualityInput.Value is not decimal q || ConversionGainInput.Value is not decimal g) return;
        var defaults = new AudioDefaults(q, g);
        if (AudioDefaults.For(project, config) == defaults) return;
        project.AudioDefaults = defaults;
        owner.MarkProjectChanged("Changed project audio defaults.");
        UpdateSummary();
    }

    private CancellationTokenSource? summaryWork;

    private async void UpdateSummary()
    {
        summaryWork?.Cancel();
        var mod = project;
        if (mod is null) { ProjectCounts.Text = ConversionInfo.Text = ""; return; }
        using var request = new CancellationTokenSource();
        summaryWork = request;
        try
        {
            int albums = mod.MusicAlbums.Count;
            int languages = LocalizationEditor.GetLanguages(mod).Count;
            int covers = mod.MusicAlbums.Count(album => Path.GetExtension(album.CoverImagePath)?.ToLowerInvariant() is ".png" or ".jpg" or ".jpeg");
            ConversionInfo.Text = "Checking audio…";
            var size = await AudioTuning.SummarizeAsync(mod, AudioDefaults.For(mod, config), request.Token);
            if (request.IsCancellationRequested) return;
            ProjectCounts.Text = $"{albums} album(s) · {size.References} track(s) · {languages} language(s)";
            ConversionInfo.Text = size.References == 0 ? "Add audio tracks in Music Manager before exporting." :
                $"{size.Files} audio file(s) · {size.Conversions} to convert · {size.Custom} custom · {covers} cover conversion(s)\n" +
                $"Audio size ≈ {size.Bytes / 1048576d:0.0} MiB" + (size.Unknown > 0 ? $" + {size.Unknown} unmeasured" : "");
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) { if (!request.IsCancellationRequested) ConversionInfo.Text = ex.Message; }
        finally { if (summaryWork == request) summaryWork = null; }
    }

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
            bool skipAudio = false;
            bool replace = Directory.Exists(destination);
            int audioConversions = await Task.Run(() =>
            {
                ExportDestination.Validate(snapshot, destination, replace);
                return ModExporter.CountConversions(snapshot, cancellation.Token);
            }, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (audioConversions > 0 && config.AskForConversionConfirm)
            {
                DialogChoice choice = await CustomMessageBox.ShowConversionAsync(owner, audioConversions);
                if (choice == DialogChoice.Cancel) { FinishCanceled(); return; }
                skipAudio = choice == DialogChoice.SkipConversion;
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
            ModExportOptions options = new(skipAudio, replace, RequireTracks: true,
                VorbisQuality: VorbisQualityInput.Value ?? config.VorbisQuality,
                ConversionGainDb: ConversionGainInput.Value ?? config.ConversionGainDb, Workers: config.AudioWorkers);
            if (audioConversions > 0 && !skipAudio)
                AppendLog($"Audio conversion: Vorbis quality {options.VorbisQuality:0.#}, gain {options.ConversionGainDb:0.#} dB.");
            ModExportResult result = await Task.Run(() => new ModExporter().ExportAsync(snapshot, destination,
                ffmpegDirectory: config.FfmpegDirectory, cancellationToken: cancellation.Token, options: options, stageProgress: reporter));
            LastResult = result;
            lastOutput = result.Destination;
            ExportProgressBar.IsIndeterminate = false;
            ExportProgressBar.Value = 100;
            ExportPercentage.Text = "100%";
            ExportStatus.Text = result.SkippedTracks == 0 ? "Export complete" : $"Export complete · {result.SkippedTracks} track reference(s) skipped";
            AppendLog($"Export complete. {result.Albums} album(s), {result.Tracks} track(s), {result.CopiedAudioFiles} copied, {result.EncodedAudioFiles} newly encoded, {result.ReusedAudioFiles} reused audio file(s), {result.ConvertedCovers} converted cover(s).");
            if (result.RetainedBackupDirectory is not null)
                AppendLog($"Previous export cleanup was incomplete. Remaining files are at {result.RetainedBackupDirectory}.");
            config.ExportDirectory = parent;
            config.VorbisQuality = options.VorbisQuality;
            config.ConversionGainDb = options.ConversionGainDb;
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
        AudioConversionSettings.IsEnabled = !running;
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
        log.Enqueue(message);
        while (log.Count > 250) log.Dequeue();
        if (flushPending) return;
        flushPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            flushPending = false;
            ExportLogTextBlock.Text = string.Join(Environment.NewLine, log);
            ExportLogScrollView.ScrollToEnd();
        }, DispatcherPriority.Background);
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
