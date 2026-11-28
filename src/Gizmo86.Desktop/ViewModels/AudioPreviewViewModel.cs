using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Threading;
using Gizmo86.Core.Audio;
using Gizmo86.Core.Media;
using Gizmo86.Desktop.Audio;

namespace Gizmo86.Desktop.ViewModels;

/// <summary>Selection-scoped audio preview state and transport commands.</summary>
public sealed class AudioPreviewViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly AudioPlayer _player = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(1000d / 15) };
    private byte[]? _bytes;
    private string _name = string.Empty;
    private string _status = "Select an audio file to preview it.";
    private TimeSpan _position;
    private TimeSpan _duration;
    private TimeSpan _requestedPosition;
    private IReadOnlyList<float> _waveform = Array.Empty<float>();
    private bool _hasAudio;
    private bool _canPlay;
    private bool _isPlaying;
    private bool _disposed;
    private CancellationTokenSource? _loadCancellation;
    private int _loadGeneration;

    public AudioPreviewViewModel()
    {
        PlayPauseCommand = new RelayCommand(TogglePlayback, () => CanPlay);
        StopCommand = new RelayCommand(Stop, () => HasAudio && (IsPlaying || _player.IsPaused || PositionSeconds > 0));
        _timer.Tick += (_, _) => RefreshPlaybackState();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ICommand PlayPauseCommand { get; }
    public ICommand StopCommand { get; }
    public bool HasAudio { get => _hasAudio; private set { if (Set(ref _hasAudio, value)) RefreshCommands(); } }
    public bool CanPlay { get => _canPlay; private set { if (Set(ref _canPlay, value)) RefreshCommands(); } }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public double PositionSeconds { get => _position.TotalSeconds; set => Seek(value); }
    public double DurationSeconds => _duration.TotalSeconds;
    public double Progress => _duration <= TimeSpan.Zero ? 0 : Math.Clamp(_position.TotalSeconds / _duration.TotalSeconds, 0, 1);
    public IReadOnlyList<float> Waveform { get => _waveform; private set => Set(ref _waveform, value); }
    public bool IsPlaying { get => _isPlaying; private set { if (Set(ref _isPlaying, value)) { OnPropertyChanged(nameof(PlayPauseLabel)); RefreshCommands(); } } }
    public string PlayPauseLabel => IsPlaying ? "Pause" : "Play";
    public string PositionLabel => FormatTime(_position);
    public string DurationLabel => FormatTime(_duration);
    public string TimeLabel => $"{PositionLabel} / {DurationLabel}";

    /// <summary>Loads a selection. Supports PCM RIFF/WAVE, whether wrapped as .geb or loose WAV.</summary>
    public void Load(ReadOnlyMemory<byte> bytes, string name)
    {
        ThrowIfDisposed();
        Clear();
        _name = name ?? string.Empty;
        HasAudio = true;
        GebAudio? parsed;
        try { parsed = GebReader.Read(bytes.Span); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        {
            Status = $"Could not read audio: {ex.Message}";
            return;
        }
        if (parsed is null)
        {
            Status = $"{_name}: audio preview is unavailable for this format (including Bink audio).";
            return;
        }
        _duration = parsed.Duration ?? TimeSpan.Zero;
        OnPropertyChanged(nameof(DurationSeconds));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(DurationLabel));
        OnPropertyChanged(nameof(TimeLabel));
        if (!parsed.Format.IsPcm)
        {
            Status = $"{_name}: {parsed.Format.LayoutName} is recognized, but this build cannot play it.";
            return;
        }
        if (parsed.DataOffset < 0 || parsed.DataBytes <= 0 || parsed.DataOffset > bytes.Length || parsed.DataBytes > bytes.Length - parsed.DataOffset)
        {
            Status = $"{_name}: the RIFF/WAVE audio data is missing or incomplete.";
            return;
        }
        Waveform = BuildWaveform(bytes.Span, parsed);
        _bytes = bytes.ToArray();
        CanPlay = true;
        Status = $"{_name} · {parsed.Format.LayoutName} · {parsed.Format.SampleRate:N0} Hz · {parsed.Format.Channels} ch";
    }

    /// <summary>Loads PCM directly or decodes a Bink selection's first audio stream through FFmpeg.</summary>
    public async Task LoadAsync(ReadOnlyMemory<byte> bytes, string name, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        int generation = BeginLoad(name, cancellationToken, out CancellationToken token);
        bool requiresCodec = BinkReader.IsBink(bytes.Span) || GebReader.Read(bytes.Span) is { Format.IsPcm: false };
        if (!requiresCodec)
        {
            if (generation == _loadGeneration && !token.IsCancellationRequested) Load(bytes, name);
            return;
        }

        HasAudio = true;
        Status = $"Decoding audio from {name}…";
        try
        {
            byte[] decoded = await BinkAudioDecoder.DecodeAsync(bytes, token);
            if (generation != _loadGeneration || token.IsCancellationRequested || _disposed) return;
            Load(decoded, $"{name} · decoded PCM");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (generation == _loadGeneration && !_disposed)
            {
                ClearLoadCancellation();
                HasAudio = true;
                CanPlay = false;
                Status = $"Audio decoding was cancelled for {name}.";
            }
        }
        catch (Exception ex)
        {
            if (generation != _loadGeneration || _disposed) return;
            ClearLoadCancellation();
            HasAudio = true;
            CanPlay = false;
            Status = $"Could not decode audio from {name}: {ex.Message}";
        }
    }

    private int BeginLoad(string name, CancellationToken externalToken, out CancellationToken token)
    {
        CancelLoad();
        StopPlayer();
        int generation = ++_loadGeneration;
        _name = name ?? string.Empty;
        _loadCancellation = CancellationTokenSource.CreateLinkedTokenSource(externalToken);
        token = _loadCancellation.Token;
        _bytes = null;
        Waveform = Array.Empty<float>();
        _requestedPosition = TimeSpan.Zero;
        _duration = TimeSpan.Zero;
        SetPosition(TimeSpan.Zero);
        OnPropertyChanged(nameof(DurationSeconds));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(DurationLabel));
        OnPropertyChanged(nameof(TimeLabel));
        HasAudio = false;
        CanPlay = false;
        IsPlaying = false;
        Status = "Select an audio file to preview it.";
        return generation;
    }

    private void CancelLoad()
    {
        var old = _loadCancellation;
        _loadCancellation = null;
        if (old is null) return;
        try { old.Cancel(); } finally { old.Dispose(); }
    }

    private void ClearLoadCancellation()
    {
        var current = _loadCancellation;
        _loadCancellation = null;
        current?.Dispose();
    }

    public void Clear()
    {
        ++_loadGeneration;
        CancelLoad();
        StopPlayer();
        _bytes = null;
        _name = string.Empty;
        _requestedPosition = TimeSpan.Zero;
        _duration = TimeSpan.Zero;
        Waveform = Array.Empty<float>();
        SetPosition(TimeSpan.Zero);
        OnPropertyChanged(nameof(DurationSeconds));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(DurationLabel));
        OnPropertyChanged(nameof(TimeLabel));
        HasAudio = false;
        CanPlay = false;
        Status = "Select an audio file to preview it.";
        IsPlaying = false;
    }

    /// <summary>Seek from a slider, clamped to the clip bounds and held until playback starts.</summary>
    public void Seek(double seconds)
    {
        if (!CanPlay || !double.IsFinite(seconds)) return;
        if (Math.Abs(seconds - PositionSeconds) < .01) return;
        try
        {
            _requestedPosition = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, DurationSeconds));
            if (_player.Duration > TimeSpan.Zero) _player.Seek(_requestedPosition);
            SetPosition(_requestedPosition);
        }
        catch (Exception ex) { Status = $"Could not seek audio: {ex.Message}"; }
    }

    /// <summary>Seeks to a waveform click and starts playback if the clip was stopped or paused.</summary>
    public void SeekAndPlay(double seconds)
    {
        if (!CanPlay) return;
        Seek(seconds);
        if (!IsPlaying) TogglePlayback();
    }

    private void TogglePlayback()
    {
        if (!CanPlay || _bytes is null) return;
        try
        {
            if (IsPlaying) _player.Pause();
            else if (_player.IsPaused) _player.Resume();
            else
            {
                var parsed = GebReader.Read(_bytes);
                if (parsed is null) throw new InvalidDataException("The RIFF/WAVE header could not be read.");
                _player.Play(parsed, _bytes, _requestedPosition);
            }
            _timer.Start();
            RefreshPlaybackState();
        }
        catch (Exception ex)
        {
            _timer.Stop();
            IsPlaying = false;
            Status = $"Could not play {_name}: {ex.Message}";
        }
    }

    private void Stop()
    {
        StopPlayer();
        _requestedPosition = TimeSpan.Zero;
        SetPosition(TimeSpan.Zero);
        IsPlaying = false;
        if (CanPlay) Status = $"Ready to play {_name}.";
    }

    private void StopPlayer()
    {
        _timer.Stop();
        try { _player.Stop(); }
        catch (Exception ex) { Status = $"Could not stop audio: {ex.Message}"; }
    }

    private void RefreshPlaybackState()
    {
        try
        {
            SetPosition(_player.Position);
            var playing = _player.IsPlaying;
            IsPlaying = playing;
            if (!playing && !_player.IsPaused)
            {
                if (_duration > TimeSpan.Zero && _position >= _duration - TimeSpan.FromMilliseconds(100))
                {
                    _player.Stop();
                    _requestedPosition = TimeSpan.Zero;
                    SetPosition(TimeSpan.Zero);
                }
                _timer.Stop();
                if (CanPlay) Status = $"Ready to play {_name}.";
            }
            RefreshCommands();
        }
        catch (Exception ex)
        {
            _timer.Stop(); IsPlaying = false; Status = $"Audio playback stopped: {ex.Message}";
        }
    }

    private void SetPosition(TimeSpan value)
    {
        if (_position == value) return;
        _position = value;
        OnPropertyChanged(nameof(PositionSeconds));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(PositionLabel));
        OnPropertyChanged(nameof(TimeLabel));
        RefreshCommands();
    }

    private void RefreshCommands()
    {
        (PlayPauseCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (StopCommand as RelayCommand)?.RaiseCanExecuteChanged();
    }
    private static string FormatTime(TimeSpan value) => $"{(int)value.TotalMinutes:00}:{value.Seconds:00}";

    private static IReadOnlyList<float> BuildWaveform(ReadOnlySpan<byte> bytes, GebAudio audio)
    {
        const int maximumBars = 160;
        WaveFormat format = audio.Format;
        if (!format.IsPcm || format.Channels == 0 || format.BlockAlign == 0 ||
            format.BitsPerSample is not (8 or 16 or 24 or 32) ||
            audio.DataOffset < 0 || audio.DataBytes <= 0 || audio.DataBytes > int.MaxValue ||
            audio.DataOffset > bytes.Length || audio.DataBytes > bytes.Length - audio.DataOffset)
            return Array.Empty<float>();

        int bytesPerSample = format.BitsPerSample / 8;
        long frameCount = audio.DataBytes / format.BlockAlign;
        if (frameCount <= 0) return Array.Empty<float>();
        int barCount = (int)Math.Min(maximumBars, frameCount);
        int dataOffset = checked((int)audio.DataOffset);
        var peaks = new float[barCount];

        for (int bar = 0; bar < barCount; bar++)
        {
            long firstFrame = bar * frameCount / barCount;
            long endFrame = Math.Max(firstFrame + 1, (bar + 1L) * frameCount / barCount);
            float peak = 0;
            for (long frame = firstFrame; frame < endFrame; frame++)
            {
                int frameOffset = checked(dataOffset + (int)(frame * format.BlockAlign));
                for (int channel = 0; channel < format.Channels; channel++)
                {
                    int sampleOffset = frameOffset + channel * bytesPerSample;
                    float sample = format.BitsPerSample switch
                    {
                        8 => (bytes[sampleOffset] - 128) / 128f,
                        16 => BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(sampleOffset, 2)) / 32768f,
                        24 => ReadPcm24(bytes.Slice(sampleOffset, 3)),
                        32 => BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(sampleOffset, 4)) / 2147483648f,
                        _ => 0,
                    };
                    peak = Math.Max(peak, Math.Abs(sample));
                }
            }
            peaks[bar] = Math.Clamp(peak, 0, 1);
        }
        return peaks;
    }

    private static float ReadPcm24(ReadOnlySpan<byte> sample)
    {
        int value = sample[0] | sample[1] << 8 | sample[2] << 16;
        if ((value & 0x800000) != 0) value |= unchecked((int)0xFF000000);
        return value / 8388608f;
    }
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value; OnPropertyChanged(propertyName); return true;
    }
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
    public void Dispose()
    {
        if (_disposed) return;
        Clear(); _player.Dispose(); _disposed = true;
    }

    private sealed class RelayCommand(Action execute, Func<bool> canExecute) : ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => canExecute();
        public void Execute(object? parameter) { if (CanExecute(parameter)) execute(); }
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
