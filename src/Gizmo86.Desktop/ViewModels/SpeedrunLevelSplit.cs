using System.ComponentModel;

namespace Gizmo86.Desktop.ViewModels;

public sealed class SpeedrunLevelSplit(int visitNumber, uint levelCrc, string levelName,
    long elapsedTicks = 0, long? framesInSecond = null, long? totalFrames = null) : INotifyPropertyChanged
{
    private long _elapsedTicks = Math.Max(0, elapsedTicks);
    private long? _framesInSecond = framesInSecond is long frames ? Math.Max(0, frames) : null;
    private long? _totalFrames = totalFrames is long total ? Math.Max(0, total) : null;
    private bool _isActive;

    public int VisitNumber { get; } = visitNumber;
    public uint LevelCrc { get; } = levelCrc;
    public string LevelName { get; } = levelName;
    public string VisitLabel => $"Visit {VisitNumber:000}";
    public string CrcLabel => $"0x{LevelCrc:X8}";
    public long ElapsedTicks => _elapsedTicks;
    public long? FramesInSecond => _framesInSecond;
    public long? TotalFrames => _totalFrames;
    internal string? TimingBasis { get; set; }
    internal long? PriorBestTicks { get; set; }
    internal bool? CompletedVisit { get; set; }
    public string ElapsedText => Format(_elapsedTicks);
    public string FramesInSecondText => FormatFrames(_framesInSecond);
    public string ElapsedWithFramesText => $"{ElapsedText} {FramesInSecondText}";
    public bool IsActive
    {
        get => _isActive;
        internal set
        {
            if (_isActive == value) return;
            _isActive = value;
            PropertyChanged?.Invoke(this, new(nameof(IsActive)));
            PropertyChanged?.Invoke(this, new(nameof(StateText)));
        }
    }
    public string StateText => IsActive ? "Current visit" : "Saved";

    internal void AddElapsed(long ticks, long? framesInSecond) =>
        AddElapsed(ticks, framesInSecond, _totalFrames);

    internal void AddElapsed(long ticks, long? framesInSecond, long? totalFrames)
    {
        bool ticksChanged = ticks > 0;
        if (ticksChanged)
            _elapsedTicks = _elapsedTicks > long.MaxValue - ticks ? long.MaxValue : _elapsedTicks + ticks;
        bool framesChanged = framesInSecond is long frames && (_framesInSecond != frames || _framesInSecond is null);
        if (framesInSecond is long value) _framesInSecond = Math.Max(0, value);
        bool totalFramesChanged = _totalFrames != totalFrames;
        _totalFrames = totalFrames is long count ? Math.Max(0, count) : null;
        if (ticksChanged)
        {
            PropertyChanged?.Invoke(this, new(nameof(ElapsedTicks)));
            PropertyChanged?.Invoke(this, new(nameof(ElapsedText)));
            PropertyChanged?.Invoke(this, new(nameof(ElapsedWithFramesText)));
        }
        if (framesChanged)
        {
            PropertyChanged?.Invoke(this, new(nameof(FramesInSecond)));
            PropertyChanged?.Invoke(this, new(nameof(FramesInSecondText)));
            PropertyChanged?.Invoke(this, new(nameof(ElapsedWithFramesText)));
        }
        if (totalFramesChanged) PropertyChanged?.Invoke(this, new(nameof(TotalFrames)));
    }

    internal void MarkFramesAvailable()
    {
        if (_framesInSecond is not null) return;
        _framesInSecond = 0;
        PropertyChanged?.Invoke(this, new(nameof(FramesInSecond)));
        PropertyChanged?.Invoke(this, new(nameof(FramesInSecondText)));
        PropertyChanged?.Invoke(this, new(nameof(ElapsedWithFramesText)));
    }

    internal bool MarkTotalFramesAvailable()
    {
        if (_totalFrames is not null || _elapsedTicks != 0) return false;
        _totalFrames = 0;
        PropertyChanged?.Invoke(this, new(nameof(TotalFrames)));
        return true;
    }

    internal bool MarkFramesUnavailable()
    {
        bool changed = _framesInSecond is not null || _totalFrames is not null;
        if (!changed) return false;
        _framesInSecond = null;
        _totalFrames = null;
        PropertyChanged?.Invoke(this, new(nameof(FramesInSecond)));
        PropertyChanged?.Invoke(this, new(nameof(FramesInSecondText)));
        PropertyChanged?.Invoke(this, new(nameof(ElapsedWithFramesText)));
        PropertyChanged?.Invoke(this, new(nameof(TotalFrames)));
        return true;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    internal static string Format(long ticks)
    {
        TimeSpan elapsed = TimeSpan.FromTicks(Math.Max(0, ticks));
        long totalHours = (long)Math.Floor(elapsed.TotalHours);
        return $"{totalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}:{elapsed.Milliseconds:000}";
    }

    internal static string FormatFrames(long? frames) => frames is long count
        ? $"({count:N0} frames)"
        : "(frame count unavailable)";
}
