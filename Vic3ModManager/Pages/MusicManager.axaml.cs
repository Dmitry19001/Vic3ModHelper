using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Vic3ModManager.Essentials;
using Vic3ModManager.Media;
using Vic3ModManager.Windows;

namespace Vic3ModManager;

public partial class MusicManager : UserControl
{
    private sealed record AlbumRow(MusicAlbum Album, string Title, string TrackCount, Lazy<ImagePreview?> Preview, Func<string> Hint)
    {
        public Bitmap? Cover => Preview.Value?.Image;
        public string CoverHint => Hint();
        public bool HasCover => Cover is not null;
    }
    private sealed record TrackRow(int Index, Song Song, string Title, string Duration, string Format, string Details);

    private static readonly FilePickerFileType AudioFiles = new("Audio and video files")
    {
        Patterns = new[] { "ogg", "oga", "opus", "mp3", "flac", "wav", "wave", "m4a", "aac", "alac", "aiff", "aif", "aifc",
            "wma", "ape", "wv", "mpc", "tta", "tak", "ac3", "eac3", "dts", "amr", "caf", "au", "dsf", "dff",
            "mp4", "m4v", "mov", "mkv", "webm", "avi", "wmv", "asf", "flv", "mpg", "mpeg", "ts", "mts", "m2ts", "3gp", "3g2", "mxf", "vob", "ogv" }
            .SelectMany(extension => new[] { $"*.{extension}", $"*.{extension.ToUpperInvariant()}" }).ToArray(),
        MimeTypes = ["audio/*", "video/*"]
    };

    private static readonly FilePickerFileType CoverFiles = new("Album cover images")
    {
        Patterns = ["*.png", "*.PNG", "*.jpg", "*.JPG", "*.jpeg", "*.JPEG", "*.dds", "*.DDS"],
        MimeTypes = ["image/png", "image/jpeg", "image/vnd-ms.dds"]
    };

    private Dictionary<string, ImagePreview> coverPreviews = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> coverErrors = new(StringComparer.Ordinal);
    private readonly MainWindow owner = null!;
    private readonly AppConfig config = null!;
    private Mod? project;
    private bool refreshing = true;
    internal MusicAlbum? SelectedAlbum { get; private set; }
    internal int SelectedTrackIndex { get; private set; } = -1;
    internal int VisibleTrackCount { get; private set; }
    internal Song? SelectedTrack => SelectedAlbum is { } album && SelectedTrackIndex >= 0 && SelectedTrackIndex < album.Songs.Count
        ? album.Songs[SelectedTrackIndex] : null;

    public MusicManager() => InitializeComponent();

    public MusicManager(MainWindow owner, AppConfig config) : this()
    {
        this.owner = owner;
        this.config = config;
        LoadProject(null);
    }

    private string Language => GameLanguages.GetProjectDefaultName(project);
    private string DisplayTitle(MusicAlbum album) => album.Title.ToStringByLanguage(Language);
    private string DisplayTitle(Song song)
    {
        string? title = song.Title?.ToStringByLanguage(Language);
        return string.IsNullOrWhiteSpace(title) ? "Untitled track" : title;
    }

    private bool HasPendingAlbumTitle => SelectedAlbum is { } album && (AlbumTitleInput.Text ?? string.Empty) != DisplayTitle(album);
    private bool HasPendingTrackTitle => SelectedTrack is { } song && (TrackTitleInput.Text ?? string.Empty) != DisplayTitle(song);
    internal bool HasPendingTitle => HasPendingAlbumTitle || HasPendingTrackTitle;

    internal void LoadProject(Mod? mod)
    {
        project = mod;
        NewAlbumTitle.Text = string.Empty;
        PresentAlbums(project?.MusicAlbums.FirstOrDefault(), 0);
    }

    internal void RefreshCurrentAlbum()
    {
        if (project?.MusicAlbums.Contains(SelectedAlbum!) != true) SelectedAlbum = project?.MusicAlbums.FirstOrDefault();
        PresentAlbums(SelectedAlbum);
    }

    internal void SyncLocalizationTitles()
    {
        refreshing = true;
        if (SelectedAlbum is { } album) AlbumTitleInput.Text = DisplayTitle(album);
        if (SelectedTrack is { } song) TrackTitleInput.Text = DisplayTitle(song);
        refreshing = false;
        UpdateTitleDraft();
    }

    private void PresentAlbums(MusicAlbum? selected, int? trackIndex = null, ImagePreview? loadedCover = null)
    {
        int requestedTrack = trackIndex ?? (selected == SelectedAlbum ? SelectedTrackIndex : 0);
        refreshing = true;
        SelectedAlbum = selected;
        Dictionary<string, ImagePreview> previousPreviews = coverPreviews;
        coverPreviews = new Dictionary<string, ImagePreview>(StringComparer.Ordinal);
        if (selected is not null && loadedCover is not null) coverPreviews.Add(selected.CoverImagePath, loadedCover);
        coverErrors.Clear();
        AlbumRow[] rows = project?.MusicAlbums.Select(album =>
        {
            string path = album.CoverImagePath ?? "";
            // ListBox creates the bindings for visible rows only. Reuse an existing preview
            // immediately, but defer new decodes until selection or first display.
            if (album == selected || previousPreviews.ContainsKey(path)) GetCoverPreview(path, previousPreviews);
            var preview = new Lazy<ImagePreview?>(() => GetCoverPreview(path, null));
            return new AlbumRow(album, DisplayTitle(album), $"{album.Songs.Count} track(s)", preview, () => CoverHint(album));
        }).ToArray() ?? [];
        AlbumsList.ItemsSource = rows;
        AlbumRow? selectedRow = rows.FirstOrDefault(row => row.Album == selected);
        AlbumsList.SelectedItem = selectedRow;
        if (selectedRow is not null) AlbumsList.ScrollIntoView(selectedRow);
        NoAlbums.IsVisible = rows.Length == 0;
        ProjectName.Text = project?.Name ?? "No project open";
        ProjectCounts.Text = $"{rows.Length} album(s) · {project?.MusicAlbums.Sum(album => album.Songs.Count) ?? 0} track(s)";
        CreateAlbumButton.IsEnabled = project is not null && !string.IsNullOrWhiteSpace(NewAlbumTitle.Text);
        PresentAlbumDetails(requestedTrack);
        foreach (ImagePreview unused in previousPreviews.Values) unused.Dispose();
        refreshing = false;
        UpdateTitleDraft();
    }

    private void PresentAlbumDetails(int requestedTrack)
    {
        AlbumEditor.IsVisible = SelectedAlbum is not null;
        NoSelectedAlbum.IsVisible = SelectedAlbum is null;
        if (SelectedAlbum is not { } album)
        {
            AlbumTitleInput.Text = string.Empty;
            CoverPreviewImage.Source = null;
            PresentTracks([], -1);
            return;
        }

        AlbumTitleLabel.Text = $"Album title ({Language})";
        AlbumTitleInput.Text = DisplayTitle(album);
        AlbumIdentifier.Text = $"Category ID: {album.Id} · Localization key: {album.Title.Key}";
        ToolTip.SetTip(AlbumIdentifier, AlbumIdentifier.Text);
        PresentCover(album);

        PresentTracks(album.Songs, requestedTrack);
    }

    private ImagePreview? GetCoverPreview(string? path, Dictionary<string, ImagePreview>? previous)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (coverPreviews.TryGetValue(path, out ImagePreview? current)) return current;
        if (coverErrors.ContainsKey(path)) return null;
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                coverErrors[path] = "Cover file is missing.";
                return null;
            }
            if (previous is not null && previous.TryGetValue(path, out ImagePreview? cached) && cached.Matches(file))
            {
                previous.Remove(path);
                coverPreviews.Add(path, cached);
                return cached;
            }
            ImagePreview loaded = ImagePreview.Load(file);
            coverPreviews.Add(path, loaded);
            return loaded;
        }
        catch (Exception exception)
        {
            // A missing, unsupported or corrupt cover must not prevent opening a saved project.
            coverErrors[path] = $"Could not preview cover. {exception.Message}";
            return null;
        }
    }

    private string CoverHint(MusicAlbum album)
    {
        string? path = album.CoverImagePath;
        if (string.IsNullOrWhiteSpace(path)) return "No cover selected";
        return coverErrors.TryGetValue(path, out string? error) ? $"{error}\n{path}" : path;
    }

    private void PresentCover(MusicAlbum album)
    {
        string path = album.CoverImagePath ?? string.Empty;
        coverPreviews.TryGetValue(path, out ImagePreview? preview);
        CoverPreviewImage.Source = preview?.Image;
        CoverPlaceholder.IsVisible = preview is null;
        CoverName.Text = string.IsNullOrWhiteSpace(path) ? "No cover selected" : Path.GetFileName(path.Replace('\\', '/'));
        CoverInfo.Text = preview is not null ? $"{preview.OriginalSize.Width} × {preview.OriginalSize.Height} px"
            : string.IsNullOrWhiteSpace(path) ? "Recommended 800 × 450 px"
            : File.Exists(path) ? "Preview unavailable" : "Missing cover file";
        RemoveCoverButton.IsEnabled = !string.IsNullOrWhiteSpace(path);
        ToolTip.SetTip(CoverPreviewImage, CoverHint(album));
        ToolTip.SetTip(CoverPlaceholder, CoverHint(album));
        ToolTip.SetTip(CoverName, CoverHint(album));
        ToolTip.SetTip(CoverInfo, CoverHint(album));
    }

    internal void SetSelectedCover(string path)
    {
        if (SelectedAlbum is not { } album) throw new InvalidOperationException("Select an album before choosing a cover.");
        var file = new FileInfo(path);
        ImagePreview validated = ImagePreview.Load(file);
        try
        {
            ApplyPendingEdits();
        }
        catch
        {
            validated.Dispose();
            throw;
        }
        bool changed = album.CoverImagePath != file.FullName;
        album.CoverImagePath = file.FullName;
        PresentAlbums(album, loadedCover: validated);
        if (changed) owner.MarkProjectChanged($"Updated cover for {DisplayTitle(album)}.");
        else owner.Report("The cover is already selected.");
    }

    internal void RemoveSelectedCover()
    {
        if (SelectedAlbum is not { } album || string.IsNullOrWhiteSpace(album.CoverImagePath)) return;
        ApplyPendingEdits();
        album.CoverImagePath = string.Empty;
        PresentAlbums(album);
        owner.MarkProjectChanged($"Removed cover for {DisplayTitle(album)}.");
    }

    private void PresentTracks(IReadOnlyList<Song> songs, int requestedTrack)
    {
        TrackRow[] rows = songs.Select((song, index) => new TrackRow(index, song, DisplayTitle(song),
            song.DurationToString(),
            File.Exists(song.OriginalPath) ? Path.GetExtension(song.OriginalPath)!.TrimStart('.').ToUpperInvariant() : "Missing",
            $"{song.Id ?? song.Title?.Key}\n{song.OriginalPath ?? "No source file"}")).ToArray();
        TracksList.ItemsSource = rows;
        VisibleTrackCount = rows.Length;
        TrackCountLabel.Text = $"{rows.Length} track(s)";
        NoTracks.IsVisible = rows.Length == 0;
        SelectedTrackIndex = rows.Length == 0 ? -1 : Math.Clamp(requestedTrack, 0, rows.Length - 1);
        TracksList.SelectedIndex = SelectedTrackIndex;
        if (SelectedTrackIndex >= 0) TracksList.ScrollIntoView(rows[SelectedTrackIndex]);
        PresentTrackDetails();
    }

    private void PresentTrackDetails()
    {
        TrackEditor.IsVisible = SelectedTrack is not null;
        if (SelectedTrack is not { } song)
        {
            TrackTitleInput.Text = string.Empty;
            return;
        }

        TrackTitleLabel.Text = $"Track title ({Language})";
        TrackTitleInput.Text = DisplayTitle(song);
        string source = song.OriginalPath ?? "No source file";
        TrackSourceLabel.Text = File.Exists(song.OriginalPath) ? Path.GetFileName(source) : $"Missing: {Path.GetFileName(source)}";
        ToolTip.SetTip(TrackSourceLabel, $"Definition: {song.Id ?? song.Title?.Key}\nSource: {source}");
    }

    internal MusicAlbum CreateAlbum(string title)
    {
        if (project is null) throw new InvalidOperationException("Open a project before creating an album.");
        ApplyPendingEdits();
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(project, title);
        NewAlbumTitle.Text = string.Empty;
        PresentAlbums(album, 0);
        owner.MarkProjectChanged($"Created album {DisplayTitle(album)}.");
        return album;
    }

    internal void SelectAlbum(MusicAlbum album)
    {
        if (album == SelectedAlbum) return;
        ApplyPendingEdits();
        PresentAlbums(album, 0);
    }

    internal void ApplyPendingEdits()
    {
        if (!HasPendingTitle || project is null || SelectedAlbum is not { } album) return;
        bool editAlbum = HasPendingAlbumTitle;
        bool editTrack = HasPendingTrackTitle;
        string albumTitle = AlbumTitleInput.Text?.Trim() ?? string.Empty;
        string trackTitle = TrackTitleInput.Text?.Trim() ?? string.Empty;
        Song? song = SelectedTrack;
        if (editAlbum && string.IsNullOrWhiteSpace(albumTitle)) throw new ArgumentException("Enter an album title.");
        if (editTrack && string.IsNullOrWhiteSpace(trackTitle)) throw new ArgumentException("Enter a track title.");
        if (editAlbum && editTrack && album.Title.Key == song?.Title?.Key && albumTitle != trackTitle)
        {
            throw new ArgumentException("This album and track share a localization key. Enter the same title for both.");
        }

        bool albumChanged = editAlbum && MusicAlbumEditor.RenameAlbum(project, album, albumTitle);
        bool trackChanged = editTrack && song is not null && MusicTrackEditor.RenameTrack(project, album, song, trackTitle);
        PresentAlbums(album);
        if (albumChanged || trackChanged)
        {
            owner.MarkProjectChanged(albumChanged && trackChanged ? "Updated album and track titles."
                : albumChanged ? $"Renamed album to {DisplayTitle(album)}." : $"Renamed track to {trackTitle}.");
        }
    }

    internal void DeleteSelectedAlbum()
    {
        if (project is null || SelectedAlbum is not { } album) return;
        int index = project.MusicAlbums.IndexOf(album);
        string name = DisplayTitle(album);
        MusicAlbumEditor.DeleteAlbum(project, album);
        MusicAlbum? next = project.MusicAlbums.Count == 0 ? null : project.MusicAlbums[Math.Min(index, project.MusicAlbums.Count - 1)];
        PresentAlbums(next, 0);
        owner.MarkProjectChanged($"Deleted album {name}.");
    }

    internal async Task<TrackImportResult> ImportTracksAsync(IEnumerable<string> paths)
    {
        if (project is not { } mod || SelectedAlbum is not { } album) throw new InvalidOperationException("Select an album before adding tracks.");
        ApplyPendingEdits();
        string[] sources = paths.ToArray();
        owner.Report($"Reading {sources.Length} audio file(s)…");
        TrackImportResult result = await Task.Run(() => MusicTrackEditor.ImportTracks(mod, album, sources, ffmpegDirectory: config.FfmpegDirectory));
        if (result.Tracks.Count > 0)
        {
            PresentAlbums(album, album.Songs.Count - 1);
            owner.MarkProjectChanged($"Added {result.Tracks.Count} track(s).");
        }
        else owner.Report("No tracks added.");
        return result;
    }

    internal async Task RelinkSelectedTrackAsync(string path)
    {
        if (project is not { } mod || SelectedAlbum is not { } album || SelectedTrack is not { } song) return;
        ApplyPendingEdits();
        if (await Task.Run(() => MusicTrackEditor.RelinkTrack(mod, album, song, path, config.FfmpegDirectory)))
        {
            PresentAlbums(album);
            owner.MarkProjectChanged($"Relinked {DisplayTitle(song)}.");
        }
        else owner.Report("The track already uses this audio source.");
    }

    internal void DeleteSelectedTrack()
    {
        if (project is null || SelectedAlbum is not { } album || SelectedTrack is not { } song) return;
        int index = SelectedTrackIndex;
        string title = DisplayTitle(song);
        if (HasPendingAlbumTitle && string.IsNullOrWhiteSpace(AlbumTitleInput.Text)) throw new ArgumentException("Enter an album title.");
        // Removing the selected track also discards its pending title edit.
        TrackTitleInput.Text = title;
        ApplyPendingEdits();
        MusicTrackEditor.DeleteTrack(project, album, index);
        PresentAlbums(album, Math.Min(index, album.Songs.Count - 1));
        owner.MarkProjectChanged($"Removed track {title}.");
    }

    private void NewAlbumTitle_Changed(object? sender, TextChangedEventArgs e)
    {
        if (refreshing) return;
        CreateAlbumButton.IsEnabled = project is not null && !string.IsNullOrWhiteSpace(NewAlbumTitle.Text);
    }

    private async void NewAlbumTitle_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !CreateAlbumButton.IsEnabled) return;
        e.Handled = true;
        await CreateAlbumAsync();
    }

    private async void CreateAlbum_Click(object? sender, RoutedEventArgs e) => await CreateAlbumAsync();

    private Task CreateAlbumAsync() => owner.RunOperationAsync(() =>
    {
        CreateAlbum(NewAlbumTitle.Text ?? string.Empty);
        return Task.CompletedTask;
    });

    private void AlbumSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (refreshing || AlbumsList.SelectedItem is not AlbumRow row) return;
        try
        {
            SelectAlbum(row.Album);
        }
        catch (ArgumentException exception)
        {
            refreshing = true;
            AlbumsList.SelectedItem = ((IEnumerable<AlbumRow>)AlbumsList.ItemsSource!).FirstOrDefault(item => item.Album == SelectedAlbum);
            refreshing = false;
            owner.Report(exception.Message);
        }
    }

    private void TrackSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (refreshing || TracksList.SelectedItem is not TrackRow row || row.Index == SelectedTrackIndex) return;
        try
        {
            ApplyPendingEdits();
            PresentAlbums(SelectedAlbum, row.Index);
        }
        catch (ArgumentException exception)
        {
            refreshing = true;
            TracksList.SelectedIndex = SelectedTrackIndex;
            refreshing = false;
            owner.Report(exception.Message);
        }
    }

    private void AlbumTitle_Changed(object? sender, TextChangedEventArgs e)
    {
        if (!refreshing) UpdateTitleDraft();
    }

    private void TrackTitle_Changed(object? sender, TextChangedEventArgs e)
    {
        if (!refreshing) UpdateTitleDraft();
    }

    private void UpdateTitleDraft()
    {
        RenameAlbumButton.IsEnabled = HasPendingAlbumTitle && !string.IsNullOrWhiteSpace(AlbumTitleInput.Text);
        TitleEditStatus.IsVisible = HasPendingAlbumTitle;
        TitleEditStatus.Text = string.IsNullOrWhiteSpace(AlbumTitleInput.Text) ? "Enter an album title." : "Apply the new title with Rename or Save.";
        RenameTrackButton.IsEnabled = HasPendingTrackTitle && !string.IsNullOrWhiteSpace(TrackTitleInput.Text);
        TrackEditStatus.IsVisible = HasPendingTrackTitle;
        TrackEditStatus.Text = string.IsNullOrWhiteSpace(TrackTitleInput.Text) ? "Enter a track title." : "Unsaved title";
        owner.UpdateSaveButton();
    }

    private async void AlbumTitle_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !RenameAlbumButton.IsEnabled) return;
        e.Handled = true;
        await RenameAsync();
    }

    private async void TrackTitle_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !RenameTrackButton.IsEnabled) return;
        e.Handled = true;
        await RenameAsync();
    }

    private async void RenameAlbum_Click(object? sender, RoutedEventArgs e) => await RenameAsync();
    private async void RenameTrack_Click(object? sender, RoutedEventArgs e) => await RenameAsync();

    private Task RenameAsync() => owner.RunOperationAsync(() =>
    {
        ApplyPendingEdits();
        return Task.CompletedTask;
    });

    private async void DeleteAlbum_Click(object? sender, RoutedEventArgs e)
    {
        if (SelectedAlbum is not { } album) return;
        await owner.RunOperationAsync(async () =>
        {
            DialogChoice choice = await CustomMessageBox.ShowAsync(owner, "Delete album?",
                $"Remove '{DisplayTitle(album)}' and its {album.Songs.Count} track(s) from the project?",
                new DialogOption("Delete album", DialogChoice.Confirm), new DialogOption("Cancel", DialogChoice.Cancel, true));
            if (choice == DialogChoice.Confirm) DeleteSelectedAlbum();
        });
    }

    private async void AddTracks_Click(object? sender, RoutedEventArgs e)
    {
        await owner.RunOperationAsync(async () =>
        {
            using IStorageFolder? suggested = await GetAudioPickerFolderAsync();
            IReadOnlyList<IStorageFile> files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Add audio tracks",
                SuggestedStartLocation = suggested,
                AllowMultiple = true,
                FileTypeFilter = [AudioFiles, FilePickerFileTypes.All]
            });
            if (files.Count == 0) return;

            var paths = new List<string>();
            var failures = new List<TrackImportFailure>();
            foreach (IStorageFile file in files)
            {
                using (file)
                {
                    string? path = file.TryGetLocalPath();
                    if (path is not null) paths.Add(path);
                    else failures.Add(new TrackImportFailure(file.Name, "The selected audio does not have a local filesystem path."));
                }
            }
            TrackImportResult result = await ImportTracksAsync(paths);
            failures.AddRange(result.Failures);
            if (failures.Count > 0)
            {
                string message = $"Added {result.Tracks.Count} track(s). Could not add {failures.Count} file(s).\n\n" +
                    string.Join("\n", failures.Take(15).Select(failure => $"{Path.GetFileName(failure.FilePath)}: {failure.Message}"));
                if (failures.Count > 15) message += $"\n… plus {failures.Count - 15} more.";
                await CustomMessageBox.ShowAsync(owner, "Audio import results", message, new DialogOption("OK", DialogChoice.Confirm, true));
            }
        });
    }

    private async void PreviewTrack_Click(object? sender, RoutedEventArgs e)
    {
        if (SelectedTrack is not { } song || SelectedAlbum is not { } album || project is null) return;
        await owner.RunOperationAsync(async () =>
        {
            ApplyPendingEdits();
            await new FmodPreviewWindow(owner, config, project, album, song).ShowDialog(owner);
            RefreshCurrentAlbum();
        });
    }

    private async void RelinkTrack_Click(object? sender, RoutedEventArgs e)
    {
        if (SelectedTrack is null) return;
        await owner.RunOperationAsync(async () =>
        {
            using IStorageFolder? suggested = await GetAudioPickerFolderAsync();
            var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose replacement audio source",
                SuggestedStartLocation = suggested,
                AllowMultiple = false,
                FileTypeFilter = [AudioFiles, FilePickerFileTypes.All]
            });
            if (files.Count == 0) return;
            using IStorageFile file = files[0];
            string path = file.TryGetLocalPath() ?? throw new IOException("The selected audio does not have a local filesystem path.");
            await RelinkSelectedTrackAsync(path);
        });
    }

    private async Task<IStorageFolder?> GetAudioPickerFolderAsync()
    {
        string? path = Path.GetDirectoryName(SelectedTrack?.OriginalPath);
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) path = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        return await owner.GetPickerFolderAsync(path);
    }

    private async void ChooseCover_Click(object? sender, RoutedEventArgs e)
    {
        if (SelectedAlbum is not { } album) return;
        await owner.RunOperationAsync(async () =>
        {
            string? directory = Path.GetDirectoryName(album.CoverImagePath);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                directory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            using IStorageFolder? suggested = await owner.GetPickerFolderAsync(directory);
            var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose an album cover",
                SuggestedStartLocation = suggested,
                AllowMultiple = false,
                FileTypeFilter = [CoverFiles]
            });
            if (files.Count == 0) return;
            using IStorageFile file = files[0];
            string path = file.TryGetLocalPath() ?? throw new IOException("The selected cover does not have a local filesystem path.");
            SetSelectedCover(path);
        });
    }

    private async void RemoveCover_Click(object? sender, RoutedEventArgs e)
    {
        await owner.RunOperationAsync(() =>
        {
            RemoveSelectedCover();
            return Task.CompletedTask;
        });
    }

    private async void RemoveTrack_Click(object? sender, RoutedEventArgs e)
    {
        if (SelectedTrack is not { } song) return;
        await owner.RunOperationAsync(async () =>
        {
            DialogChoice choice = await CustomMessageBox.ShowAsync(owner, "Remove track?",
                $"Remove '{DisplayTitle(song)}' from this album?",
                new DialogOption("Remove track", DialogChoice.Confirm), new DialogOption("Cancel", DialogChoice.Cancel, true));
            if (choice == DialogChoice.Confirm) DeleteSelectedTrack();
        });
    }
}
