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
    private string statusKey = "ReadyToExport";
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

    internal void RefreshLanguage()
    {
        UpdateSummary();
        UpdateDestination();
        UpdateStatus(statusKey);
    }

    private void UpdateStatus(string key)
    {
        statusKey = key;
        ExportStatus.Text = key == "ExportComplete" && LastResult is { SkippedTracks: > 0 } result
            ? Tr("ExportWithSkips", result.SkippedTracks) : Tr(key);
    }

    private void DefaultsChanged(object? sender, RoutedEventArgs e)
    {
        if (loadingDefaults || project is null || VorbisQualityInput.Value is not decimal q || ConversionGainInput.Value is not decimal g) return;
        var defaults = new AudioDefaults(q, g);
        if (AudioDefaults.For(project, config) == defaults) return;
        project.AudioDefaults = defaults;
        owner.MarkProjectChanged(Tr("AudioDefaultsChanged"));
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
            ConversionInfo.Text = Tr("CheckingAudio");
            var size = await AudioTuning.SummarizeAsync(mod, AudioDefaults.For(mod, config), request.Token);
            if (request.IsCancellationRequested) return;
            ProjectCounts.Text = Tr("ProjectCounts", albums, size.References, languages);
            ConversionInfo.Text = size.References == 0 ? Tr("AddTracksBeforeExport") :
                Tr("ConversionCounts", size.Files, size.Conversions, size.Custom, covers) +
                Tr("AudioSize", size.Bytes / 1048576d) + (size.Unknown > 0 ? Tr("UnknownSize", size.Unknown) : "");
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
            OutputPath.Text = project is null ? Tr("ChooseProject") : ExportDestination.GetDirectory(ExportPathTextBox.Text ?? string.Empty, projectName);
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
                Title = Tr("ChooseModFolder"), SuggestedStartLocation = suggested, AllowMultiple = false
            });
            if (folders.Count == 0) return;
            using IStorageFolder folder = folders[0];
            ExportPathTextBox.Text = folder.TryGetLocalPath() ?? throw new IOException(Tr("SelectLocalDirectory"));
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
        ExportStatus.Text = Tr("CancelingExport");
        AppendLog(Tr("CancellationRequested"));
    }

    internal string Destination => ExportDestination.GetDirectory(ExportPathTextBox.Text ?? string.Empty, projectName);

    internal Task StartExportAsync() => StartExportAsync(default);

    internal async Task StartExportAsync(CancellationToken token)
    {
        if (IsExporting) return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        activeExport = cancellation;
        LastResult = null;
        ResetLog();
        SetControlsRunning(true);
        ExportStatus.Text = Tr("PreparingExport");
        owner.Report(Tr("PreparingModExport"));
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
                DialogChoice choice = await CustomMessageBox.ShowAsync(owner, Tr("ReplaceExport"),
                    Tr("ReplaceExportQuestion", destination),
                    new DialogOption(Tr("ReplaceFolder"), DialogChoice.Confirm), new DialogOption(Tr("Cancel"), DialogChoice.Cancel, true));
                if (choice != DialogChoice.Confirm) { FinishCanceled(); return; }
            }
            AppendLog(Tr("ExportDestination", snapshot.Name, destination));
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
                AppendLog(Tr("ConversionSettings", options.VorbisQuality, options.ConversionGainDb));
            ModExportResult result = await Task.Run(() => new ModExporter().ExportAsync(snapshot, destination,
                ffmpegDirectory: config.FfmpegDirectory, cancellationToken: cancellation.Token, options: options, stageProgress: reporter));
            LastResult = result;
            lastOutput = result.Destination;
            ExportProgressBar.IsIndeterminate = false;
            ExportProgressBar.Value = 100;
            ExportPercentage.Text = "100%";
            UpdateStatus("ExportComplete");
            AppendLog(Tr("ExportSummary", result.Albums, result.Tracks, result.CopiedAudioFiles, result.EncodedAudioFiles, result.ReusedAudioFiles, result.ConvertedCovers));
            if (result.RetainedBackupDirectory is not null)
                AppendLog(Tr("CleanupError", result.RetainedBackupDirectory));
            config.ExportDirectory = parent;
            config.VorbisQuality = options.VorbisQuality;
            config.ConversionGainDb = options.ConversionGainDb;
            SavePreferences();
            owner.Report(Tr("Exported", snapshot.Name));
        }
        catch (OperationCanceledException) { FinishCanceled(); }
        catch (Exception exception)
        {
            UpdateStatus("ExportFailed");
            AppendLog(exception.Message);
            owner.Report(Tr("SeeExportLog"));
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
        UpdateStatus("ExportCanceled");
        AppendLog(Tr("ExportCanceledLog"));
        owner.Report(Tr("ExportCanceledLog"));
    }

    private void SavePreferences()
    {
        try { config.Save(); }
        catch (Exception exception) { AppendLog(Tr("SaveExportError", exception.Message)); }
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
        UpdateStatus("ReadyToExport");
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
                throw new IOException(Tr("OpenError", path));
        });
    }
}
