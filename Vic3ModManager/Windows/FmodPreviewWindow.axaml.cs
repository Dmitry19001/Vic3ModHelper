using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Vic3ModManager.Audio;
using Vic3ModManager.Essentials;

namespace Vic3ModManager.Windows;

public partial class FmodPreviewWindow : Window
{
    private readonly AppConfig config = null!;
    private FmodPreviewClient? client;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(125) };
    private readonly SemaphoreSlim operations = new(1, 1);
    private bool closed;
    private string? audioPath;
    private FmodReply? status;

    public FmodPreviewWindow() => InitializeComponent();

    public FmodPreviewWindow(AppConfig config, string? audioPath = null) : this()
    {
        this.config = config;
        SelectAudioFile(audioPath);
        InitializePlayer();
        Opened += async (_, _) => await RunAsync(() => DiscoverAsync(config.GameDirectory));
        Closed += async (_, _) =>
        {
            closed = true;
            lifetime.Cancel();
            work?.Cancel();
            timer.Stop();
            await operations.WaitAsync();
            try
            {
                await ReleaseClientAsync();
                ClearPcm();
                analyzer?.Cache.Trim();
            }
            finally { operations.Release(); }
        };
        timer.Tick += async (_, _) =>
        {
            if (operations.CurrentCount != 0 && client is not null && status?.State == "Playing")
                await RunAsync(PollAsync, polling: true);
        };
    }

    private async Task RunAsync(Func<Task> operation, bool polling = false)
    {
        // A transport click may arrive during a status or volume request. Keep it in order.
        await operations.WaitAsync();
        try
        {
            if (closed) return;
            if (!polling) ErrorStatus.IsVisible = false;
            await operation();
        }
        catch (Exception exception)
        {
            if (polling) timer.Stop();
            if (!closed)
            {
                ErrorStatus.Text = exception.Message;
                ErrorStatus.IsVisible = true;
            }
        }
        finally
        {
            operations.Release();
            if (!closed) UpdateControls();
        }
    }

    private async Task DiscoverAsync(string? remembered = null)
    {
        await ReleaseClientAsync();
        GameStatus.Text = "Searching Steam libraries…";
        IReadOnlyList<VictoriaGameInstallation> found = await Task.Run(() => VictoriaGameDiscovery.Find(remembered));
        if (closed) return;
        GameSelector.ItemsSource = found;
        GameSelector.SelectedItem = found.Count == 1 ? found[0] : null;
        GameStatus.Text = found.Count switch
        {
            0 => "Game not found. Browse to the Victoria 3 installation root.",
            1 => "Game found. Connecting to FMOD…",
            _ => "Select the Victoria 3 installation to use."
        };
        RuntimeSummary.Text = GameStatus.Text;
        if (found.Count == 1) await ConnectAsync(found[0]);
        else ShowGame.IsChecked = true;
    }

    private async Task ConnectAsync(VictoriaGameInstallation installation, bool loadSelection = true)
    {
        await ReleaseClientAsync();
        GameStatus.Text = "Loading the game's FMOD library…";
        try
        {
            client = await FmodPreviewClient.StartAsync(installation.RootDirectory);
            if (closed) return;
            GameStatus.Text = $"FMOD {client.InitialStatus.Version} · {installation.FmodLibrary}";
            RuntimeSummary.Text = $"Victoria 3  ·  FMOD {client.InitialStatus.Version}";
            status = client.InitialStatus;
            InvalidateDecoderResults(client.LibraryHash);
            if (config.GameDirectory != installation.RootDirectory)
            {
                config.GameDirectory = installation.RootDirectory;
                config.Save();
            }
            if (loadSelection && !string.IsNullOrWhiteSpace(audioPath)) await OpenAudioAsync(audioPath, checkRuntime: false);
            timer.Start();
        }
        catch
        {
            if (client is null)
            {
                RuntimeSummary.Text = GameStatus.Text = "FMOD unavailable. Analysis and export are still available.";
                ShowGame.IsChecked = true;
            }
            throw;
        }
    }

    private void SelectAudioFile(string? path)
    {
        audioPath = path;
        AudioFile.Text = current is null ? Path.GetFileName(path) : Path.GetFileName(current.Song.OriginalPath);
        ToolTip.SetTip(AudioFile, path);
    }

    private async Task OpenAudioAsync(string path, bool checkRuntime = true)
    {
        if (checkRuntime) await RefreshRuntimeAsync(loadSelection: false);
        SelectAudioFile(path);
        if (client is null) return;
        status = null;
        PlaybackStatus.Text = "No audio loaded.";
        SetTime(0, 0);
        await LoadStreamAsync(path, false);
        if (Loop.IsChecked == true && loopEnd > loopStart)
            await RequestAsync(new("loop", Milliseconds: loopStart, LoopEnd: loopEnd));
        timer.Start();
    }

    private async Task RefreshRuntimeAsync(bool loadSelection = true)
    {
        if (client is null) return;
        if (await Task.Run(client.IsRuntimeCurrent)) return;
        await ReleaseClientAsync();
        await ConnectAsync(VictoriaGameDiscovery.Validate(config.GameDirectory), loadSelection);
    }

    private async Task RequestAsync(FmodRequest request)
    {
        if (client is null) return;
        status = await client.SendAsync(request);
        if (closed) return;
        PlaybackStatus.Text = status.State == "Empty" ? "Choose an audio file." :
            $"{status.State}  ·  {(onOutput ? "B   Game output" : current is null ? "Preview" : "A   Source")}";
        if (!scrubbing && pendingSeeks == 0) SetTime(status.PositionMilliseconds, status.LengthMilliseconds);
    }

    private void UpdateControls()
    {
        bool loaded = client is not null && status is { State: not "Empty" };
        PlayButton.IsEnabled = loaded && status?.State != "Playing";
        PauseButton.IsEnabled = loaded && status?.State == "Playing";
        StopButton.IsEnabled = loaded;
        Timeline.IsEnabled = loaded;
        SourceButton.IsEnabled = client is not null;
        ResultButton.IsEnabled = client is not null && current?.Review is not null;
        SourceButton.Classes.Set("primary", !onOutput);
        ResultButton.Classes.Set("primary", onOutput);
        ConnectButton.IsEnabled = GameSelector.SelectedItem is VictoriaGameInstallation;
    }

    private async Task ReleaseClientAsync()
    {
        timer.Stop();
        FmodPreviewClient? previous = client;
        client = null;
        status = null;
        PlaybackStatus.Text = "Choose an audio file.";
        SetTime(0, 0);
        if (previous is not null) await previous.DisposeAsync();
    }

    private void GameSelection_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (ConnectButton is not null) ConnectButton.IsEnabled = GameSelector.SelectedItem is VictoriaGameInstallation;
    }

    private async void FindGame_Click(object? sender, RoutedEventArgs e) => await RunAsync(() => DiscoverAsync());

    private async void BrowseGame_Click(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose Victoria 3 game root" });
        if (folders.Count == 0) return;
        using IStorageFolder folder = folders[0];
        await SelectGameDirectoryAsync(folder.TryGetLocalPath() ?? throw new IOException("Select a local game folder."));
    });

    internal async Task SelectGameDirectoryAsync(string path)
    {
        VictoriaGameInstallation installation = VictoriaGameDiscovery.Validate(path);
        GameSelector.ItemsSource = new[] { installation };
        GameSelector.SelectedItem = installation;
        await ConnectAsync(installation);
    }

    private async void Connect_Click(object? sender, RoutedEventArgs e)
    {
        if (GameSelector.SelectedItem is VictoriaGameInstallation installation) await RunAsync(() => ConnectAsync(installation));
    }

    private async void BrowseAudio_Click(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose audio to preview", FileTypeFilter = [new FilePickerFileType("Audio files") { Patterns = ["*.ogg", "*.flac", "*.mp3", "*.wav", "*.OGG", "*.FLAC", "*.MP3", "*.WAV"] }, FilePickerFileTypes.All]
        });
        if (files.Count == 0) return;
        using IStorageFile file = files[0];
        ClearPcm();
        await OpenAudioAsync(file.TryGetLocalPath() ?? throw new IOException("Select a local audio file."));
    });

    private async void Play_Click(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        await RefreshRuntimeAsync();
        await CheckReviewAsync(onOutput);
        await RequestAsync(new("volume", Volume: MonitorVolume));
        await RequestAsync(new("play"));
        if (!closed) timer.Start();
    });
    private async void Pause_Click(object? sender, RoutedEventArgs e) => await RunAsync(() => RequestAsync(new("pause")));
    private async void Stop_Click(object? sender, RoutedEventArgs e) => await RunAsync(() => RequestAsync(new("stop")));
    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
