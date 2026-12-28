using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Vic3ModManager.Audio;

namespace Vic3ModManager.Windows;

// The playhead moves independently of the retained waveform drawing.
public sealed class AudioWaveform : Grid
{
    private readonly WaveformBars bars = new();
    private readonly TranslateTransform position = new();
    private double fraction;

    public AudioWaveform()
    {
        Children.Add(bars);
        Children.Add(new Border
        {
            Width = 1, Background = Brushes.White, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            RenderTransform = position, IsHitTestVisible = false
        });
        SizeChanged += (_, _) => Position(fraction);
    }

    public void Show(AudioLevels? data, FmodMeasurement? decoder)
    {
        IsVisible = data is not null;
        bars.Show(data, decoder);
    }

    public void Position(double progress)
    {
        fraction = Math.Clamp(progress, 0, 1);
        position.X = fraction * Math.Max(0, Bounds.Width - 1);
    }
}

internal sealed class WaveformBars : Control
{
    private static readonly Pen Normal = new(Brush.Parse("#7EBDB2"), 2);
    private static readonly Pen High = new(Brush.Parse("#F2BB73"), 2);
    private static readonly Pen Clipped = new(Brush.Parse("#F48776"), 2);
    private static readonly IBrush BackgroundBrush = Brush.Parse("#222426");
    private AudioLevels? levels;
    private HashSet<int> clipped = [];

    public void Show(AudioLevels? data, FmodMeasurement? decoder)
    {
        levels = data;
        clipped = data is null || decoder is null ? [] :
            decoder.ClippedFrames.Select(frame => (int)(frame / (data.Rate / 20))).ToHashSet();
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(BackgroundBrush, new Rect(Bounds.Size));
        if (levels is null || levels.Waveform.Length == 0 || Bounds.Height < 2) return;
        double mid = Bounds.Height / 2;
        var points = levels.Waveform;
        int bars = Math.Max(1, (int)Bounds.Width / 3);
        for (int i = 0; i < bars; i++)
        {
            int from = (int)((long)i * points.Length / bars);
            int to = Math.Max(from + 1, (int)((long)(i + 1) * points.Length / bars));
            float peak = 0;
            bool clip = false;
            for (int j = from; j < to; j++)
            {
                peak = Math.Max(peak, points[j]);
                clip |= clipped.Contains(j);
            }
            double y = Math.Clamp(peak * mid, 1, mid);
            context.DrawLine(clip ? Clipped : peak >= 0.89125 ? High : Normal, new Point(i * 3 + 1, mid - y), new Point(i * 3 + 1, mid + y));
        }
    }
}
