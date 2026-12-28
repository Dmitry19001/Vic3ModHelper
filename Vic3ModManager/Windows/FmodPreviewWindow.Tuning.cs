using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Vic3ModManager.Audio;
using Vic3ModManager.Essentials;

namespace Vic3ModManager.Windows;

public partial class FmodPreviewWindow
{
    private sealed class Entry(MusicAlbum album, Song song, string title)
    {
        public MusicAlbum Album { get; } = album;
        public Song Song { get; } = song;
        public string Title { get; } = title;
        public string Output { get; } = AudioTuning.Output(album, song);
        public AudioReview? Review { get; set; }
        public string? Error { get; set; }
        public TextBlock Details { get; } = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse("#B9BBBB") };
        public CheckBox Select { get; } = new() { IsVisible = false, Content = "Apply gain", FontSize = 12 };
    }

    private readonly List<Entry> tracks = [];
    private ILookup<string, Entry> byOutput = null!;
    private Entry? current;
    private Mod mod = null!;
    private MainWindow owner = null!;
    private CancellationTokenSource? work;
    private bool loading;
    private AudioDefaults Defaults => AudioDefaults.For(mod, config);

    internal FmodPreviewWindow(MainWindow owner, AppConfig preferences, Mod mod, MusicAlbum selectedAlbum, Song selected)
        : this(preferences, selected.OriginalPath)
    {
        this.owner = owner;
        this.mod = mod;
        Title = Heading.Text = "Audio tuning";
        Width = 1080;
        MinWidth = 940;
        Height = 820;
        MinHeight = 600;
        ShowGame.IsChecked = false;
        ChooseAudio.IsVisible = false;
        ReviewSidebar.IsVisible = TuningOptions.IsVisible = CompareBar.IsVisible = true;
        Footnote.Text = "Track changes use project Save and Discard. Volume and loudness matching only affect playback.";
        loading = true;
        string language = GameLanguages.GetProjectDefaultName(mod);
        foreach (var album in mod.MusicAlbums)
        foreach (var song in album.Songs)
        {
            var entry = new Entry(album, song, song.Title?.ToStringByLanguage(language) ?? song.Id ?? "Untitled");
            tracks.Add(entry);
            var heading = new TextBlock { Text = entry.Title, TextTrimming = TextTrimming.CharacterEllipsis };
            ToolTip.SetTip(heading, entry.Title);
            Queue.Items.Add(new StackPanel { Spacing = 2, Children = { heading, entry.Details, entry.Select } });
            if (song == selected && album == selectedAlbum) current = entry;
            Describe(entry);
        }
        byOutput = tracks.ToLookup(t => t.Output, StringComparer.OrdinalIgnoreCase);
        Queue.SelectedIndex = tracks.IndexOf(current!);
        Opened += (_, _) => RevealTrack();
        loading = false;
        UpdateFields();
    }

    private void RevealTrack()
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (closed || Queue.SelectedIndex < 0) return;
            Queue.ScrollIntoView(Math.Min(Queue.SelectedIndex + 2, tracks.Count - 1));
            Queue.ScrollIntoView(Queue.SelectedIndex);
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void InvalidateDecoderResults(string identity)
    {
        foreach (var row in tracks)
        {
            if (row.Review?.Decoder is not { } decoder || decoder.LibraryHash == identity) continue;
            row.Review = row.Review with { Decoder = null, DecoderError = "Game audio runtime changed. Analyze again for new FMOD counts." };
            Describe(row);
        }
        ShowReview();
    }

    private void Describe(Entry item)
    {
        var song = item.Song;
        var summary = item.Review is { } r
            ? $"{r.Result.TruePeak:0.0} dBTP · {r.Result.Loudness:0.0} LUFS" +
              (r.Decoder is null ? "" : $" · {r.Decoder.FullScale} full-scale")
            : item.Error is not null ? "Failed · select for details" : song.Tuning is null ? "Inherited" : "Custom";
        item.Details.Text = $"{item.Album.Title.ToStringByLanguage(GameLanguages.GetProjectDefaultName(mod))} · {summary}";
        item.Select.IsVisible = item.Review?.SuggestedGain is not null;
        if (item.Review?.SuggestedGain is decimal value)
            item.Select.Content = $"Apply {value:0.0} dB" + (item.Review.Plan.Convert ? "" : " · re-encode");
        else item.Select.IsChecked = false;
    }

    private void UpdateFields()
    {
        if (current is null) return;
        loading = true;
        Song s = current.Song;
        Heading.Text = $"Audio tuning  ·  {current.Title}";
        var p = AudioTuning.Resolve(s, Defaults);
        bool originalVorbis = !AudioMetadata.RequiresConversion(s.OriginalPath);
        TrackCount.Text = $"{Queue.SelectedIndex + 1} / {tracks.Count}";
        OutputInfo.Text = $"{s.DurationToString()}   ·   {current.Output}";
        CustomQuality.IsChecked = s.Tuning?.Quality is not null;
        CustomGain.IsChecked = s.Tuning?.GainDb is not null;
        Quality.Value = p.Quality;
        Gain.Value = p.GainDb;
        Reencode.IsVisible = originalVorbis;
        Reencode.IsChecked = s.Tuning?.ReencodeVorbis == true;
        ConversionFields.IsEnabled = p.Convert;
        Quality.IsEnabled = CustomQuality.IsChecked == true;
        Gain.IsEnabled = CustomGain.IsChecked == true;
        RenderButton.Content = p.Convert ? "Render and analyze" : "Analyze original";
        Effective.Text = p.Convert ? $"Output quality {p.Quality:0.0}  ·  {p.GainDb:0.0} dB\nProject defaults {Defaults.Quality:0.0}  ·  {Defaults.GainDb:0.0} dB"
            : "Original Vorbis will be copied unchanged.";
        loading = false;
        ShowReview();
    }

    private void ShowReview()
    {
        if (current is null) return;
        var review = current.Review;
        Measurements.IsVisible = LoopPanel.IsVisible = review is not null;
        Match.IsEnabled = review is not null;
        ReviewStatus.Text = current.Error ?? (review is null ? "Analyze to see levels and compare the game output." :
            review.Result.TruePeak <= AudioAnalysis.Target ? "True peak meets the −1 dBTP target." :
            review.SuggestedGain is null ? "Above target at the minimum gain." : "Above −1 dBTP. Review the suggested gain below.");
        Wave.Show(onOutput ? review?.Result : review?.Original, onOutput ? review?.Decoder : null);
        UpdateControls();
        if (review is null) return;
        static string Stats(AudioLevels a) => $"{a.Codec.ToUpperInvariant()} · {a.Rate} Hz · {a.Channels} ch · {a.Kbps:0} kbps · {a.Bytes / 1048576d:0.00} MiB\n" +
            $"{a.SamplePeak:0.0} dBFS sample peak   ·   {a.TruePeak:0.0} dBTP   ·   {a.Loudness:0.0} LUFS";
        SourceStats.Text = "A   " + Stats(review.Original);
        ResultStats.Text = "B   " + Stats(review.Result);
        FmodStats.Text = review.Decoder is { } d ?
            $"FMOD {d.Version}   ·   {d.FullScale:N0} full-scale samples   ·   Orange above −1 dBFS, red at full scale in B" :
            review.DecoderError ?? "Connect the game and analyze again for FMOD sample counts.";
        ApplyGain.IsVisible = review.SuggestedGain is not null;
        ApplyGain.Content = (review.Plan.Convert ? "Apply " : "Re-encode at ") + $"{review.SuggestedGain:0.0} dB and verify";
    }

    private void Previous_Click(object? sender, RoutedEventArgs e) => Queue.SelectedIndex = Math.Max(0, Queue.SelectedIndex - 1);
    private void Next_Click(object? sender, RoutedEventArgs e) => Queue.SelectedIndex = Math.Min(tracks.Count - 1, Queue.SelectedIndex + 1);

    private async void Track_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (loading || Queue.SelectedIndex < 0) return;
        work?.Cancel();
        var next = tracks[Queue.SelectedIndex];
        await RunAsync(async () =>
        {
            if (Queue.SelectedIndex < 0 || next != tracks[Queue.SelectedIndex]) return;
            RevealTrack();
            current = next;
            if (next.Review is { } saved && saved.SourceModified != File.GetLastWriteTimeUtc(saved.Source))
            {
                next.Review = null;
                Describe(next);
            }
            onOutput = false;
            loopStart = loopEnd = 0;
            Loop.IsChecked = false;
            LoopStart.Content = "Set start";
            LoopEnd.Content = "Set end";
            UpdateFields();
            ClearPcm();
            await OpenAudioAsync(next.Song.OriginalPath ?? string.Empty);
        });
    }

    private void SetTuning(Entry target, TrackTuning settings)
    {
        if (!AudioTuning.Apply(mod, target.Album, target.Song, settings)) return;
        mod.AudioDefaults ??= Defaults;
        foreach (var row in byOutput[target.Output])
        {
            row.Review = null;
            row.Error = null;
            Describe(row);
        }
        owner.MarkProjectChanged($"Updated audio settings for {target.Title}.");
    }

    private async Task EditAsync(TrackTuning settings)
    {
        if (current is null) return;
        work?.Cancel();
        var entry = current;
        await RunAsync(async () =>
        {
            if (entry != current) return;
            if (onOutput) await SwitchAsync(false);
            SetTuning(entry, settings);
            UpdateFields();
            if (client is not null) await RequestAsync(new("volume", Volume: MonitorVolume));
        });
    }

    private async void Tuning_Changed(object? sender, RoutedEventArgs e)
    {
        if (loading || current is null) return;
        await EditAsync(new(CustomQuality.IsChecked == true ? Quality.Value : null,
            CustomGain.IsChecked == true ? Gain.Value : null, Reencode.IsChecked == true));
    }

    private async void Reset_Click(object? sender, RoutedEventArgs e) => await EditAsync(new());
    private void CancelWork_Click(object? sender, RoutedEventArgs e) => work?.Cancel();
    private async void Render_Click(object? sender, RoutedEventArgs e) => await AnalyzeAsync([current!]);
    private async void Album_Click(object? sender, RoutedEventArgs e) => await AnalyzeAsync(tracks.Where(t => t.Album == current!.Album));
    private async void All_Click(object? sender, RoutedEventArgs e) => await AnalyzeAsync(tracks);

    private async void ApplyGain_Click(object? sender, RoutedEventArgs e)
    {
        if (current is { Review.SuggestedGain: not null } row) await ApplySuggestionsAsync([row]);
    }

    private async void BatchApply_Click(object? sender, RoutedEventArgs e)
    {
        var selected = tracks.Where(t => t.Select.IsChecked == true && t.Review?.SuggestedGain is not null &&
            (ReplaceCustom.IsChecked == true || t.Song.Tuning?.GainDb is null) &&
            (AllowReencode.IsChecked == true || t.Review.Plan.Convert))
            .DistinctBy(t => t.Output, StringComparer.OrdinalIgnoreCase).ToArray();
        if (selected.Length == 0) { ReviewStatus.Text = "Select suggested gains and allow any required replacements or re-encoding."; return; }
        await ApplySuggestionsAsync(selected);
    }

    private async Task ApplySuggestionsAsync(Entry[] selected)
    {
        if (work is not null || closed) return;
        bool applied = false;
        var pending = selected.Select(row => (Row: row, Review: row.Review)).ToArray();
        await RunAsync(async () =>
        {
            if (work is not null) return;
            if (onOutput) await SwitchAsync(false);
            var changes = new Dictionary<string, TrackTuning>(StringComparer.OrdinalIgnoreCase);
            foreach (var (row, review) in pending)
            {
                if (review?.SuggestedGain is not decimal gain || review != row.Review ||
                    !await review.IsCurrentAsync(lifetime.Token) || review.Plan != AudioTuning.Resolve(row.Song, Defaults))
                    throw new IOException($"The review for {row.Title} is stale. Analyze again before applying gains.");
                changes[row.Output] = (row.Song.Tuning ?? new TrackTuning()) with
                {
                    GainDb = gain, ReencodeVorbis = !AudioMetadata.RequiresConversion(row.Song.OriginalPath)
                };
            }
            if (closed || work is not null || pending.Any(x => x.Row.Review != x.Review)) return;
            if (!AudioTuning.ApplyMany(mod, changes)) return;
            foreach (var row in selected.SelectMany(entry => byOutput[entry.Output]))
            {
                row.Review = null;
                row.Error = null;
                Describe(row);
            }
            owner.MarkProjectChanged($"Updated gain for {selected.Length} audio file(s).");
            UpdateFields();
            applied = true;
        });
        if (applied) await AnalyzeAsync(selected);
    }

    private async Task AnalyzeAsync(IEnumerable<Entry> items)
    {
        if (work is not null || closed) return;
        var list = items.DistinctBy(t => t.Output, StringComparer.OrdinalIgnoreCase).ToArray();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        work = cts;
        RenderButton.IsEnabled = AnalyzeAlbum.IsEnabled = AnalyzeAll.IsEnabled = ApplyBatch.IsEnabled = ApplyGain.IsEnabled = false;
        CancelWork.IsVisible = true;
        int failed = 0, completed = 0;
        try
        {
            var engine = await AnalyzerAsync(cts.Token);
            var game = config.GameDirectory;
            var defaults = Defaults;
            var jobs = list.Select(entry => (Entry: entry, Source: entry.Song.OriginalPath ?? "", entry.Song.Tuning)).ToArray();
            var parallel = new ParallelOptions { MaxDegreeOfParallelism = config.AudioWorkers, CancellationToken = cts.Token };
            ReviewStatus.Text = $"Analyzing {list.Length} audio file(s)…";
            await Parallel.ForEachAsync(jobs, parallel, async (job, token) =>
            {
                string? error = null;
                AudioReview? result = null;
                try
                {
                    var plan = AudioTuning.Resolve(job.Source, job.Tuning, defaults);
                    result = await engine.ReviewAsync(job.Source, plan, game, token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { error = ex.Message; }
                token.ThrowIfCancellationRequested();
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (closed || token.IsCancellationRequested || job.Entry.Song.Tuning != job.Tuning ||
                        config.GameDirectory != game || (job.Entry.Song.OriginalPath ?? "") != job.Source) return;
                    if (error is not null) failed++;
                    completed++;
                    ReviewStatus.Text = $"Analyzed {completed} of {list.Length}   ·   {job.Entry.Title}";
                    foreach (var row in byOutput[job.Entry.Output])
                    {
                        row.Error = error;
                        row.Review = result;
                        row.Select.IsChecked = false;
                        if (result is not null) AudioTuning.RememberSize(row.Song, result);
                        Describe(row);
                        if (row == current) ShowReview();
                    }
                });
            });
            cts.Token.ThrowIfCancellationRequested();
            if (list.Length > 1)
                ReviewStatus.Text = $"Analyzed {completed - failed} of {list.Length}   ·   {failed} failed   ·   {list.Count(t => t.Review?.SuggestedGain != null)} gain suggestions";
            RevealTrack();
            if (Match.IsChecked == true) Volume_Changed(null, new RoutedEventArgs());
        }
        catch (OperationCanceledException) { if (!closed) ReviewStatus.Text = $"Canceled after {completed} of {list.Length}."; }
        catch (Exception ex) { ReviewStatus.Text = ex.Message; }
        finally
        {
            work = null;
            CancelWork.IsVisible = false;
            RenderButton.IsEnabled = AnalyzeAlbum.IsEnabled = AnalyzeAll.IsEnabled = ApplyBatch.IsEnabled = ApplyGain.IsEnabled = true;
        }
    }
}
