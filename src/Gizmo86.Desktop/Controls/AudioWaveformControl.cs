using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Gizmo86.Desktop.Controls;

/// <summary>A compact PCM waveform that can seek and start the selected audio clip.</summary>
public sealed class AudioWaveformControl : Control
{
    public static readonly StyledProperty<IReadOnlyList<float>> AmplitudesProperty =
        AvaloniaProperty.Register<AudioWaveformControl, IReadOnlyList<float>>(
            nameof(Amplitudes), Array.Empty<float>());

    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<AudioWaveformControl, double>(nameof(Progress));

    public event Action<double>? SeekRequested;

    static AudioWaveformControl()
    {
        AmplitudesProperty.Changed.AddClassHandler<AudioWaveformControl>((control, _) => control.InvalidateVisual());
        ProgressProperty.Changed.AddClassHandler<AudioWaveformControl>((control, _) => control.InvalidateVisual());
    }

    public IReadOnlyList<float> Amplitudes
    {
        get => GetValue(AmplitudesProperty);
        set => SetValue(AmplitudesProperty, value);
    }

    /// <summary>Playback position as a fraction from zero to one.</summary>
    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        Rect bounds = new(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        context.DrawRectangle(new SolidColorBrush(Color.Parse("#171B1D")), null, bounds);
        double center = bounds.Height / 2;
        context.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#3B4448")), 1),
            new Point(0, center), new Point(bounds.Width, center));

        IReadOnlyList<float> values = Amplitudes;
        if (values.Count == 0) return;

        const double gap = 1;
        double barWidth = Math.Max(1, (bounds.Width - (values.Count - 1) * gap) / values.Count);
        double amplitudeHeight = Math.Max(1, center - 3);
        double playedUntil = Math.Clamp(double.IsFinite(Progress) ? Progress : 0, 0, 1) * values.Count;
        IBrush played = new SolidColorBrush(Color.Parse("#E8B458"));
        IBrush pending = new SolidColorBrush(Color.Parse("#738089"));

        for (int index = 0; index < values.Count; index++)
        {
            double amplitude = Math.Clamp(float.IsFinite(values[index]) ? values[index] : 0, 0, 1);
            double height = Math.Max(2, amplitude * amplitudeHeight);
            double x = index * (barWidth + gap);
            context.DrawRectangle(index < playedUntil ? played : pending, null,
                new Rect(x, center - height, barWidth, height * 2));
        }

        if (Progress > 0 && Progress < 1)
        {
            double x = bounds.Width * Math.Clamp(Progress, 0, 1);
            context.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#FFF0C5")), 1.5),
                new Point(x, 1), new Point(x, bounds.Height - 1));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsEnabled || Bounds.Width <= 0 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        double fraction = Math.Clamp(e.GetPosition(this).X / Bounds.Width, 0, 1);
        SeekRequested?.Invoke(fraction);
        e.Handled = true;
    }
}
