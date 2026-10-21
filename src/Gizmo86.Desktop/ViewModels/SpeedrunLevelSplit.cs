using System.ComponentModel;

namespace Gizmo86.Desktop.ViewModels;

public sealed class SpeedrunLevelSplit(int visitNumber, uint levelCrc, string levelName, long elapsedTicks = 0)
    : INotifyPropertyChanged
{
    private long _elapsedTicks = Math.Max(0, elapsedTicks);
    private bool _isActive;

    public int VisitNumber { get; } = visitNumber;
    public uint LevelCrc { get; } = levelCrc;
    public string LevelName { get; } = levelName;
    public string VisitLabel => $"Visit {VisitNumber:000}";
    public string CrcLabel => $"0x{LevelCrc:X8}";
    public long ElapsedTicks => _elapsedTicks;
    public string ElapsedText => Format(_elapsedTicks);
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

    internal void AddElapsed(long ticks)
    {
        if (ticks <= 0) return;
        _elapsedTicks = _elapsedTicks > long.MaxValue - ticks ? long.MaxValue : _elapsedTicks + ticks;
        PropertyChanged?.Invoke(this, new(nameof(ElapsedTicks)));
        PropertyChanged?.Invoke(this, new(nameof(ElapsedText)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    internal static string Format(long ticks)
    {
        TimeSpan elapsed = TimeSpan.FromTicks(Math.Max(0, ticks));
        long totalHours = (long)Math.Floor(elapsed.TotalHours);
        return $"{totalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}.{elapsed.Milliseconds / 10:00}";
    }
}
