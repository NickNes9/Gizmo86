using NAudio.Wave;
using Gizmo86.Core.Audio;

namespace Gizmo86.Desktop.Audio;

/// <summary>Small PCM playback wrapper. The caller owns format detection and user-facing errors.</summary>
public sealed class AudioPlayer : IDisposable
{
    private WaveOutEvent? _waveOut;
    private WaveStream? _waveStream;
    private bool _disposed;
    private bool _paused;

    public TimeSpan Position => _waveStream?.CurrentTime ?? TimeSpan.Zero;
    public TimeSpan Duration => _waveStream?.TotalTime ?? TimeSpan.Zero;
    public bool IsPlaying => _waveOut?.PlaybackState == PlaybackState.Playing;
    public bool IsPaused => _paused && _waveOut is not null;

    public void Play(GebAudio audio, ReadOnlyMemory<byte> audioBytes, TimeSpan? startAt = null)
    {
        ArgumentNullException.ThrowIfNull(audio);
        ThrowIfDisposed();
        Stop();
        if (!audio.Format.IsPcm)
            throw new NotSupportedException($"{audio.Format.LayoutName} playback is not supported.");
        if (audio.DataOffset < 0 || audio.DataBytes <= 0 || audio.DataOffset > audioBytes.Length || audio.DataBytes > audioBytes.Length - audio.DataOffset)
            throw new InvalidDataException("The RIFF/WAVE audio data chunk is missing or incomplete.");
        if (audio.Format.Channels is 0 or > 2 || audio.Format.SampleRate == 0 || audio.Format.BitsPerSample is not (8 or 16 or 24 or 32))
            throw new NotSupportedException($"PCM format {audio.Format.Channels} channels, {audio.Format.SampleRate} Hz, {audio.Format.BitsPerSample}-bit is not supported.");

        var memory = new MemoryStream(audioBytes.Slice((int)audio.DataOffset, (int)audio.DataBytes).ToArray(), writable: false);
        try
        {
            var format = new NAudio.Wave.WaveFormat((int)audio.Format.SampleRate, audio.Format.BitsPerSample, audio.Format.Channels);
            _waveStream = new RawSourceWaveStream(memory, format);
            _waveOut = new WaveOutEvent();
            _waveOut.Init(_waveStream);
            if (startAt is { } initialPosition) Seek(initialPosition);
            _paused = false;
            _waveOut.Play();
        }
        catch
        {
            Stop();
            memory.Dispose();
            throw;
        }
    }

    public void PlayWav(ReadOnlyMemory<byte> wavBytes)
    {
        ThrowIfDisposed();
        if (GebReader.Read(wavBytes.Span) is not { } audio)
            throw new InvalidDataException("These bytes are not a readable RIFF/WAVE file.");
        Play(audio, wavBytes);
    }

    public void Pause()
    {
        if (_waveOut?.PlaybackState != PlaybackState.Playing) return;
        _waveOut.Pause();
        _paused = true;
    }

    public void Resume()
    {
        if (_waveOut is null || !_paused) return;
        if (Position >= Duration) _waveStream!.Position = 0;
        _paused = false;
        _waveOut.Play();
    }

    public void Seek(TimeSpan position)
    {
        if (_waveStream is null) return;
        var clamped = position < TimeSpan.Zero ? TimeSpan.Zero : position > Duration ? Duration : position;
        var align = Math.Max(1, (int)_waveStream.WaveFormat.BlockAlign);
        var requestedBytes = (long)(clamped.TotalSeconds * _waveStream.WaveFormat.AverageBytesPerSecond);
        var alignedBytes = requestedBytes / align * align;
        var lastAlignedByte = _waveStream.Length / align * align;
        _waveStream.Position = Math.Min(alignedBytes, lastAlignedByte);
    }

    public void Stop()
    {
        _paused = false;
        var output = _waveOut;
        var stream = _waveStream;
        _waveOut = null;
        _waveStream = null;
        try { output?.Stop(); }
        finally
        {
            output?.Dispose();
            stream?.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        Stop();
        _disposed = true;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
