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

    internal static FilePickerFileType AudioFiles => new(Tr("MediaFiles"))
    {
        Patterns = new[] { "ogg", "oga", "opus", "mp3", "flac", "wav", "wave", "m4a", "aac", "alac", "aiff", "aif", "aifc",
            "wma", "ape", "wv", "mpc", "tta", "tak", "ac3", "eac3", "dts", "amr", "caf", "au", "dsf", "dff",
            "mp4", "m4v", "mov", "mkv", "webm", "avi", "wmv", "asf", "flv", "mpg", "mpeg", "ts", "mts", "m2ts", "3gp", "3g2", "mxf", "vob", "ogv" }
            .SelectMany(extension => new[] { $"*.{extension}", $"*.{extension.ToUpperInvariant()}" }).ToArray(),
        MimeTypes = ["audio/*", "video/*"]
    };

    internal static FilePickerFileType CoverFiles => new(Tr("CoverFiles"))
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
    private string EditableTitle(Song song) => song.Title?.ToStringByLanguage(Language) ?? string.Empty;
    private string DisplayTitle(Song song)
    {
        string title = EditableTitle(song);
        return string.IsNullOrWhiteSpace(title) ? Tr("UntitledTrack") : title;
    }

    private bool HasPendingAlbumTitle => SelectedAlbum is { } album && (AlbumTitleInput.Text ?? string.Empty) != DisplayTitle(album);
    private bool HasPendingTrackTitle => SelectedTrack is { } song && (TrackTitleInput.Text ?? string.Empty) != EditableTitle(song);
    internal bool HasPendingTitle => HasPendingAlbumTitle || HasPendingTrackTitle;

    internal void LoadProject(Mod? mod)
    {
        project = mod;
        NewAlbumTitle.Text = string.Empty;
        PresentAlbums(project?.MusicAlbums.FirstOrDefault(), 0);
    }

    internal void RefreshLanguage()
    {
        // Refresh generated rows without committing or discarding an in-progress rename.
        string? pendingAlbum = HasPendingAlbumTitle ? AlbumTitleInput.Text ?? string.Empty : null;
        string? pendingTrack = HasPendingTrackTitle ? TrackTitleInput.Text ?? string.Empty : null;
        PresentAlbums(SelectedAlbum);
        if (pendingAlbum is not null) AlbumTitleInput.Text = pendingAlbum;
        if (pendingTrack is not null) TrackTitleInput.Text = pendingTrack;
    }

    internal void ShowAlbum(MusicAlbum album) => PresentAlbums(album, 0);

    internal void RefreshCurrentAlbum()
    {
        if (project?.MusicAlbums.Contains(SelectedAlbum!) != true) SelectedAlbum = project?.MusicAlbums.FirstOrDefault();
        PresentAlbums(SelectedAlbum);
    }

    internal void SyncLocalizationTitles()
    {
        refreshing = true;
        if (SelectedAlbum is { } album) AlbumTitleInput.Text = DisplayTitle(album);
        if (SelectedTrack is { } song) TrackTitleInput.Text = EditableTitle(song);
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
            return new AlbumRow(album, DisplayTitle(album), Tr("TrackCount", album.Songs.Count), preview, () => CoverHint(album));
        }).ToArray() ?? [];
        AlbumsList.ItemsSource = rows;
        AlbumRow? selectedRow = rows.FirstOrDefault(row => row.Album == selected);
        AlbumsList.SelectedItem = selectedRow;
        if (selectedRow is not null) AlbumsList.ScrollIntoView(selectedRow);
        NoAlbums.IsVisible = rows.Length == 0;
        ProjectName.Text = project?.Name ?? Tr("NoProject");
        ProjectCounts.Text = Tr("MusicCounts", rows.Length, project?.MusicAlbums.Sum(album => album.Songs.Count) ?? 0);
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

        AlbumTitleLabel.Text = Tr("AlbumTitleLanguage", GameLanguageOption.DisplayName(Language));
        AlbumTitleInput.Text = DisplayTitle(album);
        AlbumIdentifier.Text = Tr("AlbumIdentifiers", album.Id, album.Title.Key);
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
                coverErrors[path] = Tr("CoverMissing");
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
            coverErrors[path] = Tr("CoverPreviewError", exception.Message);
            return null;
        }
    }

    private string CoverHint(MusicAlbum album)
    {
        string? path = album.CoverImagePath;
        if (string.IsNullOrWhiteSpace(path)) return Tr("NoCover");
        return coverErrors.TryGetValue(path, out string? error) ? $"{error}\n{path}" : path;
    }

    private void PresentCover(MusicAlbum album)
    {
        string path = album.CoverImagePath ?? string.Empty;
        coverPreviews.TryGetValue(path, out ImagePreview? preview);
        CoverPreviewImage.Source = preview?.Image;
        CoverPlaceholder.IsVisible = preview is null;
        CoverName.Text = string.IsNullOrWhiteSpace(path) ? Tr("NoCover") : Path.GetFileName(path.Replace('\\', '/'));
        CoverInfo.Text = preview is not null ? $"{preview.OriginalSize.Width} × {preview.OriginalSize.Height} px"
            : string.IsNullOrWhiteSpace(path) ? Tr("CoverRecommendation")
            : File.Exists(path) ? Tr("PreviewUnavailable") : Tr("MissingCoverFile");
        RemoveCoverButton.IsEnabled = !string.IsNullOrWhiteSpace(path);
        ToolTip.SetTip(CoverPreviewImage, CoverHint(album));
        ToolTip.SetTip(CoverPlaceholder, CoverHint(album));
        ToolTip.SetTip(CoverName, CoverHint(album));
        ToolTip.SetTip(CoverInfo, CoverHint(album));
    }

    internal void SetSelectedCover(string path)
    {
        if (SelectedAlbum is not { } album) throw new InvalidOperationException(Tr("SelectAlbumForCover"));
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
        if (changed) owner.MarkProjectChanged(Tr("CoverUpdated", DisplayTitle(album)));
        else owner.Report(Tr("CoverSelected"));
    }

    internal void RemoveSelectedCover()
    {
        if (SelectedAlbum is not { } album || string.IsNullOrWhiteSpace(album.CoverImagePath)) return;
        ApplyPendingEdits();
        album.CoverImagePath = string.Empty;
        PresentAlbums(album);
        owner.MarkProjectChanged(Tr("CoverRemoved", DisplayTitle(album)));
    }

    private void PresentTracks(IReadOnlyList<Song> songs, int requestedTrack)
    {
        TrackRow[] rows = songs.Select((song, index) => new TrackRow(index, song, DisplayTitle(song),
            song.DurationToString(),
            File.Exists(song.OriginalPath) ? Path.GetExtension(song.OriginalPath)!.TrimStart('.').ToUpperInvariant() : Tr("Missing"),
            $"{song.Id ?? song.Title?.Key}\n{song.OriginalPath ?? Tr("NoSource")}")).ToArray();
        TracksList.ItemsSource = rows;
        VisibleTrackCount = rows.Length;
        TrackCountLabel.Text = Tr("TrackCount", rows.Length);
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

        TrackTitleLabel.Text = Tr("TrackTitleLanguage", GameLanguageOption.DisplayName(Language));
        TrackTitleInput.Text = EditableTitle(song);
        string source = song.OriginalPath ?? Tr("NoSource");
        TrackSourceLabel.Text = File.Exists(song.OriginalPath) ? Path.GetFileName(source) : Tr("MissingSource", Path.GetFileName(source));
        ToolTip.SetTip(TrackSourceLabel, Tr("TrackTooltip", song.Id ?? song.Title?.Key, source));
    }

    internal MusicAlbum CreateAlbum(string title)
    {
        if (project is null) throw new InvalidOperationException(Tr("SelectProjectForAlbum"));
        ApplyPendingEdits();
        MusicAlbum album = MusicAlbumEditor.CreateAlbum(project, title);
        NewAlbumTitle.Text = string.Empty;
        PresentAlbums(album, 0);
        owner.MarkProjectChanged(Tr("AlbumCreated", DisplayTitle(album)));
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
        if (editAlbum && string.IsNullOrWhiteSpace(albumTitle)) throw new ArgumentException(Tr("EnterAlbumTitle"));
        if (editTrack && string.IsNullOrWhiteSpace(trackTitle)) throw new ArgumentException(Tr("EnterTrackTitle"));
        if (editAlbum && editTrack && album.Title.Key == song?.Title?.Key && albumTitle != trackTitle)
        {
            throw new ArgumentException(Tr("SharedKey"));
        }

        bool albumChanged = editAlbum && MusicAlbumEditor.RenameAlbum(project, album, albumTitle);
        bool trackChanged = editTrack && song is not null && MusicTrackEditor.RenameTrack(project, album, song, trackTitle);
        PresentAlbums(album);
        if (albumChanged || trackChanged)
        {
            owner.MarkProjectChanged(albumChanged && trackChanged ? Tr("TitlesChanged")
                : albumChanged ? Tr("AlbumRenamed", DisplayTitle(album)) : Tr("TrackRenamed", trackTitle));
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
        owner.MarkProjectChanged(Tr("AlbumDeleted", name));
    }

    internal async Task<TrackImportResult> ImportTracksAsync(IEnumerable<string> paths)
    {
        if (project is not { } mod || SelectedAlbum is not { } album) throw new InvalidOperationException(Tr("SelectAlbumForTracks"));
        ApplyPendingEdits();
        string[] sources = paths.ToArray();
        owner.Report(Tr("ReadingAudio", sources.Length));
        TrackImportResult result = await Task.Run(() => MusicTrackEditor.ImportTracks(mod, album, sources, ffmpegDirectory: config.FfmpegDirectory));
        if (result.Tracks.Count > 0)
        {
            PresentAlbums(album, album.Songs.Count - 1);
            owner.MarkProjectChanged(Tr("TracksAdded", result.Tracks.Count));
        }
        else owner.Report(Tr("NoTracksAdded"));
        return result;
    }

    internal async Task RelinkSelectedTrackAsync(string path)
    {
        if (project is not { } mod || SelectedAlbum is not { } album || SelectedTrack is not { } song) return;
        ApplyPendingEdits();
        if (await Task.Run(() => MusicTrackEditor.RelinkTrack(mod, album, song, path, config.FfmpegDirectory)))
        {
            PresentAlbums(album);
            owner.MarkProjectChanged(Tr("Relinked", DisplayTitle(song)));
        }
        else owner.Report(Tr("AlreadyLinked"));
    }

    internal void DeleteSelectedTrack()
    {
        if (project is null || SelectedAlbum is not { } album || SelectedTrack is not { } song) return;
        int index = SelectedTrackIndex;
        string title = DisplayTitle(song);
        if (HasPendingAlbumTitle && string.IsNullOrWhiteSpace(AlbumTitleInput.Text)) throw new ArgumentException(Tr("EnterAlbumTitle"));
        // Removing the selected track also discards its pending title edit.
        TrackTitleInput.Text = EditableTitle(song);
        ApplyPendingEdits();
        MusicTrackEditor.DeleteTrack(project, album, index);
        PresentAlbums(album, Math.Min(index, album.Songs.Count - 1));
        owner.MarkProjectChanged(Tr("TrackRemoved", title));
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
        TitleEditStatus.Text = string.IsNullOrWhiteSpace(AlbumTitleInput.Text) ? Tr("EnterAlbumTitle") : Tr("ApplyNameHint");
        RenameTrackButton.IsEnabled = HasPendingTrackTitle && !string.IsNullOrWhiteSpace(TrackTitleInput.Text);
        TrackEditStatus.IsVisible = HasPendingTrackTitle;
        TrackEditStatus.Text = string.IsNullOrWhiteSpace(TrackTitleInput.Text) ? Tr("EnterTrackTitle") : Tr("UnsavedTitle");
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
            DialogChoice choice = await CustomMessageBox.ShowAsync(owner, Tr("DeleteAlbumQuestion"),
                Tr("DeleteAlbumPrompt", DisplayTitle(album), album.Songs.Count),
                new DialogOption(Tr("DeleteAlbum"), DialogChoice.Confirm), new DialogOption(Tr("Cancel"), DialogChoice.Cancel, true));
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
                Title = Tr("AddAudioTracks"),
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
                    else failures.Add(new TrackImportFailure(file.Name, Tr("AudioPathError")));
                }
            }
            TrackImportResult result = await ImportTracksAsync(paths);
            failures.AddRange(result.Failures);
            if (failures.Count > 0)
            {
                string message = Tr("ImportCounts", result.Tracks.Count, failures.Count) +
                    string.Join("\n", failures.Take(15).Select(failure => $"{Path.GetFileName(failure.FilePath)}: {failure.Message}"));
                if (failures.Count > 15) message += Tr("MoreItems", failures.Count - 15);
                await CustomMessageBox.ShowAsync(owner, Tr("AudioImportResults"), message, new DialogOption(Tr("OK"), DialogChoice.Confirm, true));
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
                Title = Tr("ReplaceAudio"),
                SuggestedStartLocation = suggested,
                AllowMultiple = false,
                FileTypeFilter = [AudioFiles, FilePickerFileTypes.All]
            });
            if (files.Count == 0) return;
            using IStorageFile file = files[0];
            string path = file.TryGetLocalPath() ?? throw new IOException(Tr("AudioPathError"));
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
                Title = Tr("ChooseCover"),
                SuggestedStartLocation = suggested,
                AllowMultiple = false,
                FileTypeFilter = [CoverFiles]
            });
            if (files.Count == 0) return;
            using IStorageFile file = files[0];
            string path = file.TryGetLocalPath() ?? throw new IOException(Tr("CoverPathError"));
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
            DialogChoice choice = await CustomMessageBox.ShowAsync(owner, Tr("RemoveTrackQuestion"),
                Tr("RemoveTrackPrompt", DisplayTitle(song)),
                new DialogOption(Tr("RemoveTrack"), DialogChoice.Confirm), new DialogOption(Tr("Cancel"), DialogChoice.Cancel, true));
            if (choice == DialogChoice.Confirm) DeleteSelectedTrack();
        });
    }
}
