using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Vic3ModManager.Audio;
using Vic3ModManager.Essentials;

namespace Vic3ModManager.Windows;

public partial class FmodPreviewWindow
{
    private readonly CancellationTokenSource lifetime = new();
    private bool scrubbing, updatingTime, onOutput, volumePending;
    private double lastVolume = 25;
    private int pendingSeeks;
    private uint loopStart, loopEnd;
    private string? pcm;
    private AudioAnalysis? analyzer;
    private float MonitorVolume => (float)(VolumeInput.Value / 100) *
        (Match.IsChecked == true ? current?.Review?.MonitorGain(onOutput) ?? 1 : 1);

    private async Task<AudioAnalysis> AnalyzerAsync(CancellationToken token) =>
        analyzer ??= new AudioAnalysis(await FfmpegTools.FindAsync(config.FfmpegDirectory, token));

    private void InitializePlayer()
    {
        VolumeInput.ValueChanged += Volume_Changed;
        Timeline.ValueChanged += Timeline_Changed;
        Loop.IsCheckedChanged += (_, _) => UpdateLoop();
        Timeline.AddHandler(PointerPressedEvent, (_, _) => scrubbing = true, RoutingStrategies.Tunnel, true);
        Timeline.AddHandler(PointerReleasedEvent, (_, _) => FinishDrag(), RoutingStrategies.Bubble, true);
        Timeline.AddHandler(PointerCaptureLostEvent, (_, _) => FinishDrag(), RoutingStrategies.Bubble, true);
        Wave.PointerPressed += (_, e) =>
        {
            if (Timeline.IsEnabled && Wave.Bounds.Width > 0)
                Timeline.Value = e.GetPosition(Wave).X / Wave.Bounds.Width * Timeline.Maximum;
        };
    }

    private static string Time(double ms)
    {
        TimeSpan t = TimeSpan.FromMilliseconds(ms);
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");
    }

    private void SetTime(uint at, uint duration)
    {
        updatingTime = true;
        Timeline.Maximum = Math.Max(1, duration);
        Timeline.Value = at;
        Elapsed.Text = Time(at);
        TotalTime.Text = Time(duration);
        Wave.Position(at / Timeline.Maximum);
        updatingTime = false;
    }

    private void Timeline_Changed(object? sender, RoutedEventArgs e)
    {
        if (updatingTime || !Timeline.IsEnabled) return;
        Elapsed.Text = Time(Timeline.Value);
        Wave.Position(Timeline.Value / Timeline.Maximum);
        if (!scrubbing) SeekToSlider();
    }

    private void FinishDrag()
    {
        if (!scrubbing) return;
        scrubbing = false;
        SeekToSlider();
    }

    private async void SeekToSlider()
    {
        uint at = (uint)Timeline.Value;
        pendingSeeks++;
        try { await RunAsync(() => RequestAsync(new("seek", Milliseconds: at))); }
        finally { pendingSeeks--; }
    }

    private Task PollAsync() => RequestAsync(new("status"));

    private async void UpdateLoop()
    {
        if (client is null || !Timeline.IsEnabled) return;
        bool enable = Loop.IsChecked == true && loopEnd > loopStart;
        var request = new FmodRequest("loop", Milliseconds: enable ? loopStart : 0, LoopEnd: enable ? loopEnd : 0);
        await RunAsync(() => RequestAsync(request));
    }

    private void SetStart_Click(object? sender, RoutedEventArgs e)
    {
        loopStart = (uint)Timeline.Value;
        LoopStart.Content = "In " + Time(loopStart);
        if (loopEnd <= loopStart) { loopEnd = 0; LoopEnd.Content = "Set end"; Loop.IsChecked = false; }
        else if (Loop.IsChecked == true) UpdateLoop();
    }

    private void SetEnd_Click(object? sender, RoutedEventArgs e)
    {
        if (Timeline.Value <= loopStart) { ReviewStatus.Text = "Choose an end after the loop start."; return; }
        loopEnd = (uint)Timeline.Value;
        LoopEnd.Content = "Out " + Time(loopEnd);
        if (Loop.IsChecked == true) UpdateLoop();
        else Loop.IsChecked = true;
        Timeline.Value = loopStart;
    }

    private void Loudest_Click(object? sender, RoutedEventArgs e) => JumpTo(current?.Review?.Result.LoudestAt);
    private void Peak_Click(object? sender, RoutedEventArgs e) => JumpTo(current?.Review?.Result.PeakAt);
    private void JumpTo(double? at)
    {
        if (at is null) return;
        Loop.IsChecked = false;
        Timeline.Value = Math.Max(0, at.Value * 1000 - 750);
    }

    private void Mute_Click(object? sender, RoutedEventArgs e)
    {
        if (VolumeInput.Value > 0) { lastVolume = VolumeInput.Value; VolumeInput.Value = 0; }
        else VolumeInput.Value = lastVolume;
    }

    private async void Volume_Changed(object? sender, RoutedEventArgs e)
    {
        if (VolumeInput is null || VolumeLabel is null) return;
        VolumeLabel.Text = $"{VolumeInput.Value:0}%";
        Mute.Content = VolumeInput.Value == 0 ? "Unmute" : "Mute";
        if (volumePending || client is null) return;
        volumePending = true;
        await RunAsync(async () =>
        {
            volumePending = false;
            await RequestAsync(new("volume", Volume: MonitorVolume));
        });
        volumePending = false;
    }

    private void ClearPcm()
    {
        if (pcm is null) return;
        try { File.Delete(pcm); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        pcm = null;
    }

    private async Task LoadStreamAsync(string path, bool switching)
    {
        string action = switching ? "switch" : "open";
        try { await RequestAsync(new(action, !onOutput && pcm is not null ? pcm : path, Volume: MonitorVolume)); }
        catch (IOException) when (!onOutput && File.Exists(path) && pcm is null && client?.IsRuntimeCurrent() == true)
        {
            PlaybackStatus.Text = "Preparing source audio…";
            var tools = await AnalyzerAsync(lifetime.Token);
            pcm = await tools.PreparePcmAsync(path, lifetime.Token);
            await RequestAsync(new(action, pcm, Volume: MonitorVolume));
        }
    }

    private async Task SwitchAsync(bool output)
    {
        if (current is null || onOutput == output) return;
        string? path = output ? current.Review?.Output : current.Song.OriginalPath;
        if (path is null) return;
        await RefreshRuntimeAsync();
        await CheckReviewAsync(output);
        onOutput = output;
        SelectAudioFile(path);
        await LoadStreamAsync(path, true);
        ShowReview();
    }

    private async Task CheckReviewAsync(bool useOutput)
    {
        if (current?.Review is not { } review) return;
        if (review.SourceModified == File.GetLastWriteTimeUtc(review.Source) &&
            (!useOutput || await analyzer!.Cache.FindAsync(review.Source, review.Plan, lifetime.Token) == review.Output)) return;
        current.Review = null;
        current.Error = "The audio or encoder changed. Render and analyze again.";
        Describe(current);
        onOutput = false;
        ClearPcm();
        ShowReview();
        await OpenAudioAsync(review.Source, checkRuntime: false);
        throw new IOException(current.Error);
    }

    private async void Source_Click(object? sender, RoutedEventArgs e) => await RunAsync(() => SwitchAsync(false));
    private async void Result_Click(object? sender, RoutedEventArgs e) => await RunAsync(() => SwitchAsync(true));
}
