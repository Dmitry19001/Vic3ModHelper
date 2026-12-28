using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Vic3ModManager.Windows;

namespace Vic3ModManager;

public partial class MainWindow
{
    // The smoke test saves a renamed copy in the temporary project store.
    private async Task RunTuningSmokeAsync(string path)
    {
        Mod test = Projects.Load(path, isExternalFile: true, persistMigration: false);
        var album = test.MusicAlbums.First(a => a.Id == "Blitzkrieg");
        var song = album.Songs[0];
        test.Name = "Stage 8 smoke project";
        test.AudioDefaults = new(9, -2);
        album.Songs[1].Tuning = new(5, 0);
        ActivateProject(test);
        Navigate("Music Manager");
        musicManager.FindControl<ListBox>("AlbumsList")!.SelectedIndex = test.MusicAlbums.IndexOf(album);
        musicManager.FindControl<ListBox>("TracksList")!.SelectedIndex = 0;
        musicManager.FindControl<Button>("TuneButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for (int attempt = 0; !OwnedWindows.OfType<FmodPreviewWindow>().Any() && attempt < 100; attempt++) await Task.Delay(50);
        var window = OwnedWindows.OfType<FmodPreviewWindow>().Single();
        T Find<T>(string name) where T : Control => window.FindControl<T>(name)!;
        void Click(string name) => Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Wait(Func<bool> ready, string message, int attempts = 300)
        {
            for (int i = 0; i < attempts && !ready(); i++) await Task.Delay(50);
            if (!ready()) throw new InvalidOperationException($"{message}: {Find<TextBlock>("ErrorStatus").Text} / {Find<TextBlock>("ReviewStatus").Text}");
            Check(true, message);
        }

        try
        {
            await Wait(() => Find<Button>("PlayButton").IsEnabled, "Open a FLAC source in Audio tuning");
            var volume = Find<Slider>("VolumeInput");
            await Task.Delay(150);
            DragThumb(volume, 0.3);
            Check(volume.Value > 40 && Find<TextBlock>("VolumeLabel").Text == $"{volume.Value:0}%", "Drag monitor volume");
            volume.Value = 42;
            Click("Mute");
            Check(volume.Value == 0, "Monitor mute");
            Click("Mute");
            Check(volume.Value == 42, "Monitor restores last level");
            volume.Value = 0;
            var slider = Find<Slider>("Timeline");
            DragThumb(slider, 0.4);
            await Wait(() => slider.Value > slider.Maximum * 0.3 && Find<TextBlock>("PlaybackStatus").Text!.StartsWith("Paused"), "Drag timeline thumb to seek");
            Click("StopButton");
            await Wait(() => slider.Value == 0, "Reset after dragging");
            Find<CheckBox>("CustomQuality").IsChecked = true;
            await Wait(() => song.Tuning?.Quality != null, "Enable track-specific quality");
            Find<NumericUpDown>("Quality").Value = 5;
            await Wait(() => song.Tuning?.Quality == 5, "Quality change");
            Find<CheckBox>("CustomGain").IsChecked = true;
            await Wait(() => song.Tuning?.GainDb != null, "Enable track-specific gain");
            Find<NumericUpDown>("Gain").Value = 0;
            await Wait(() => song.Tuning?.GainDb == 0, "Gain change");
            Click("RenderButton");
            await Wait(() => Find<Button>("RenderButton").IsEnabled && Find<StackPanel>("Measurements").IsVisible, "Analyze real source and game output", 900);
            Check(Find<Button>("ApplyGain").IsVisible, "Detect true peak overshoot in the older export settings");
            Find<CheckBox>("Match").IsChecked = true;
            slider.Value = 30000;
            Click("PlayButton");
            await Wait(() => slider.Value > 30100, "Seek and play A");
            Click("ResultButton");
            await Wait(() => Find<TextBlock>("PlaybackStatus").Text!.Contains("B   Game output") && slider.Value > 30200,
                "Synchronized switch to rendered Ogg while playing");
            Click("PauseButton");
            await Wait(() => Find<TextBlock>("PlaybackStatus").Text!.StartsWith("Paused"), "Pause B");
            double at = slider.Value;
            Click("SourceButton");
            await Wait(() => Find<TextBlock>("PlaybackStatus").Text!.Contains("A   Source") && Math.Abs(slider.Value - at) < 250, "Paused A/B preserves position");
            Click("StopButton");
            await Wait(() => slider.Value == 0, "Stop A/B");
            slider.Value = 5000;
            Click("LoopStart");
            slider.Value = 5500;
            Click("LoopEnd");
            Click("PlayButton");
            await Wait(() => Find<TextBlock>("PlaybackStatus").Text!.StartsWith("Playing"), "Start short native loop");
            await Task.Delay(1300);
            Check(slider.Value is >= 5000 and < 5500 && !Find<TextBlock>("ErrorStatus").IsVisible, "FMOD repeats inside the selected range");
            Find<CheckBox>("Loop").IsChecked = false;
            await Wait(() => slider.Value > 5600, "Exit loop without stopping playback");
            Click("StopButton");
            await Wait(() => slider.Value == 0, "Stop after loop");
            Click("ApplyGain");
            await Wait(() => song.Tuning?.GainDb < 0 && Find<Button>("RenderButton").IsEnabled && Find<StackPanel>("Measurements").IsVisible,
                "Apply suggested gain and reanalyze", 900);
            Check(Find<TextBlock>("FmodStats").Text!.Contains("0 full-scale") &&
                Find<TextBlock>("ReviewStatus").Text!.Contains("meets"), "Verify corrected FMOD output and true peak");
            Click("ResultButton");
            await Wait(() => Find<TextBlock>("PlaybackStatus").Text!.Contains("B   Game output"), "Reopen verified output");
            if (Environment.GetEnvironmentVariable("VIC3_UI_TEST_TUNING_SCREENSHOT") is { Length: > 0 } screenshot)
            {
                await Task.Delay(250);
                var size = new PixelSize((int)Math.Ceiling(window.Bounds.Width * window.RenderScaling),
                    (int)Math.Ceiling(window.Bounds.Height * window.RenderScaling));
                using var bitmap = new RenderTargetBitmap(size, new Vector(96 * window.RenderScaling, 96 * window.RenderScaling));
                bitmap.Render(window);
                bitmap.Save(screenshot, PngBitmapEncoderOptions.Default);
            }
            Click("AnalyzeAlbum");
            await Wait(() => Find<Button>("AnalyzeAlbum").IsEnabled, "Album analysis completes", 2400);
            Check(Find<TextBlock>("ReviewStatus").Text!.Contains("7 of 7"), "All seven FLAC tracks measured");
            var queue = Find<ListBox>("Queue");
            var row = (StackPanel)queue.Items[queue.SelectedIndex + 1]!;
            var select = row.Children.OfType<CheckBox>().Single();
            Check(select.IsVisible, "Batch analysis offers a gain for the second track");
            var unselected = album.Songs.Where(s => s != album.Songs[1]).Select(s => (Song: s, Before: s.Tuning)).ToArray();
            select.IsChecked = true;
            Click("ApplyBatch");
            Check(album.Songs[1].Tuning?.GainDb == 0, "Batch protects custom gain");
            Find<CheckBox>("ReplaceCustom").IsChecked = true;
            Click("ApplyBatch");
            await Wait(() => album.Songs[1].Tuning?.GainDb < 0 && Find<Button>("AnalyzeAlbum").IsEnabled, "Apply and verify only selected suggestions", 800);
            Check(unselected.All(item => item.Song.Tuning == item.Before), "Unselected tracks unchanged");
            Find<ListBox>("Queue").SelectedIndex = 0;
            await Wait(() => Find<CheckBox>("Reencode").IsVisible && Find<Button>("PlayButton").IsEnabled, "Navigate to original Vorbis");
            Find<CheckBox>("Reencode").IsChecked = true;
            await Wait(() => test.MusicAlbums[0].Songs[0].Tuning?.ReencodeVorbis == true, "Explicit re-encoding");
            Click("AnalyzeAll");
            Click("CancelWork");
            await Wait(() => Find<Button>("AnalyzeAll").IsEnabled && Find<TextBlock>("ReviewStatus").Text!.StartsWith("Canceled"), "Cancel project analysis");
        }
        finally { window.Close(); }
        await Wait(() => !busy && HasUnsavedChanges, "Closing tuning returns unsaved edits to Music Manager");
        await SaveProjectAsync();
        var saved = Projects.Load(Projects.GetPath(test.Name), isExternalFile: true);
        Check(saved.MusicAlbums.Last().Songs[0].Tuning == song.Tuning && saved.AudioDefaults == test.AudioDefaults,
            "Project Save preserves tuning and defaults");
        Navigate("Export");
        exportPage.FindControl<NumericUpDown>("ConversionGainInput")!.Value = -4;
        Check(test.AudioDefaults?.GainDb == -4 && HasUnsavedChanges, "Export defaults are project edits");
        DiscardProjectChanges();
        Check(ModManager.CurrentMod?.AudioDefaults?.GainDb == -2 && !HasUnsavedChanges, "Discard restores project defaults");
    }

    private static void DragThumb(Slider slider, double fraction)
    {
        var thumb = slider.GetVisualDescendants().OfType<Thumb>().Single();
        var root = (Window)TopLevel.GetTopLevel(slider)!;
        var start = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), root)!.Value;
        var end = start.WithX(start.X + (slider.Bounds.Width - thumb.Bounds.Width) * fraction);
        using var pointer = new Pointer(51, PointerType.Mouse, true);
        thumb.RaiseEvent(new PointerPressedEventArgs(thumb, pointer, root, start, 1,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        thumb.RaiseEvent(new PointerEventArgs(PointerMovedEvent, thumb, pointer, root, end, 2,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.None));
        thumb.RaiseEvent(new PointerReleasedEventArgs(thumb, pointer, root, end, 3,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
    }
}
