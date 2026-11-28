using System.Buffers.Binary;
using System.Diagnostics;
using Gizmo86.Core.Audio;
using Gizmo86.Core.Media;
using Gizmo86.Desktop.Audio;

sealed class AudioWaveformControl : Control
{
    float[] peaks = [];
    double position;

    public AudioWaveformControl()
    {
        DoubleBuffered = true;
        Height = 66;
        MinimumSize = new Size(140, 54);
        BackColor = Color.FromArgb(17, 20, 19);
        ForeColor = Color.FromArgb(226, 185, 94);
        Cursor = Cursors.Hand;
        AccessibleName = "Audio waveform; click to seek and play";
        AccessibleRole = AccessibleRole.Slider;
    }

    public event Action<double>? SeekRequested;

    public void SetPeaks(float[] values)
    {
        peaks = values;
        Invalidate();
    }

    public void SetPosition(double fraction)
    {
        double clamped = Math.Clamp(fraction, 0, 1);
        if (Math.Abs(position - clamped) < 0.001) return;
        position = clamped;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || ClientSize.Width <= 0) return;
        Focus();
        double fraction = Math.Clamp((double)e.X / Math.Max(1, ClientSize.Width - 1), 0, 1);
        SeekRequested?.Invoke(fraction);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics graphics = e.Graphics;
        int width = ClientSize.Width, height = ClientSize.Height;
        if (width < 2 || height < 2) return;
        int center = height / 2;
        using var baseline = new Pen(Color.FromArgb(73, 85, 76));
        using var idle = new Pen(Color.FromArgb(106, 161, 129));
        using var played = new Pen(ForeColor);
        graphics.DrawLine(baseline, 0, center, width, center);
        if (peaks.Length == 0)
        {
            TextRenderer.DrawText(graphics, "Waveform unavailable for this audio format", Font,
                new Rectangle(8, 3, Math.Max(0, width - 16), height - 6), Color.FromArgb(160, 174, 164),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            return;
        }

        int amplitude = Math.Max(2, center - 7);
        int playhead = (int)Math.Round(position * (width - 1));
        for (int x = 0; x < width; x++)
        {
            int sample = Math.Min(peaks.Length - 1, (int)((long)x * peaks.Length / width));
            int extent = Math.Max(1, (int)Math.Round(peaks[sample] * amplitude));
            graphics.DrawLine(x <= playhead ? played : idle, x, center - extent, x, center + extent);
        }
        using var head = new Pen(Color.White, 1);
        graphics.DrawLine(head, playhead, 2, playhead, height - 3);
    }
}

sealed class AssetMediaTransport : IDisposable
{
    readonly AudioPlayer player = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 35 };
    readonly Stopwatch playTime = new();
    readonly PictureBox preview;
    readonly Action<string> notify;
    readonly TrackBar seek;
    readonly Button play;
    BinkVideoFrames? video;
    GebAudio? audio;
    byte[]? pcm;
    CancellationTokenSource? frameWork;
    double duration;
    double start;
    int shownFrame = -1;
    bool frameBusy;

    readonly AudioWaveformControl waveform = new();

    public AssetMediaTransport(Control view, PictureBox preview, Func<string, Action, Button> button, int seekWidth,
        Action<string> notify)
    {
        this.preview = preview;
        this.notify = notify;
        Controls = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 1,
            RowCount = 2, Visible = false, Padding = new Padding(4, 2, 4, 2) };
        Controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        Controls.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        waveform.Dock = DockStyle.Fill;
        waveform.Margin = new Padding(2, 0, 2, 0);
        Controls.Controls.Add(waveform, 0, 0);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true,
            Margin = Padding.Empty, Padding = Padding.Empty };
        play = button("Play", Toggle);
        seek = new TrackBar { Minimum = 0, Maximum = 1000, Width = seekWidth,
            TickStyle = TickStyle.None, AccessibleName = "Media playback position" };
        buttons.Controls.AddRange([play, button("Stop", Stop), seek]);
        Controls.Controls.Add(buttons, 0, 1);
        waveform.SeekRequested += SeekAndPlay;
        seek.Scroll += (_, _) =>
        {
            bool resume = timer.Enabled;
            Pause();
            start = duration * seek.Value / seek.Maximum;
            waveform.SetPosition(duration > 0 ? start / duration : 0);
            _ = ShowFrameAsync(start);
            if (resume) Toggle();
        };
        timer.Tick += async (_, _) =>
        {
            if (frameBusy) return;
            frameBusy = true;
            try
            {
                double position = start + playTime.Elapsed.TotalSeconds;
                if (position >= duration) { Stop(); return; }
                seek.Value = Math.Clamp((int)(position / duration * seek.Maximum), 0, seek.Maximum);
                waveform.SetPosition(position / duration);
                await ShowFrameAsync(position);
            }
            finally { frameBusy = false; }
        };
    }

    public TableLayoutPanel Controls { get; }
    public string Info { get; private set; } = "";
    public bool HasVideo => video is not null;

    public async Task LoadAsync(byte[] bytes, CancellationToken token, string? videoExtension = null)
    {
        bool bink = BinkReader.Read(bytes) is { } header && header.FrameCount > 0;
        BinkVideoFrames? frames = bink ? await BinkVideoPreviewDecoder.DecodeAsync(bytes, token)
            : videoExtension is not null ? await BinkVideoPreviewDecoder.DecodeContainerAsync(bytes, videoExtension, token) : null;
        byte[]? decoded = bytes;
        string? audioWarning = null;
        if (frames is not null || GebReader.Read(bytes) is { Format.IsPcm: false })
        {
            try { decoded = await BinkAudioDecoder.DecodeAsync(bytes, token); }
            catch (Exception error) when (frames is not null && error is (IOException or InvalidDataException or InvalidOperationException or TimeoutException))
            { decoded = null; audioWarning = "Audio unavailable."; }
        }

        token.ThrowIfCancellationRequested();
        video = frames;
        GebAudio? decodedAudio = decoded is null ? null : GebReader.Read(decoded);
        audio = decodedAudio;
        pcm = decoded;
        float[] peaks = decodedAudio is { Format.IsPcm: true } audioFormat && decoded is not null
            ? await Task.Run(() => BuildWaveform(audioFormat, decoded, token), token)
            : [];
        token.ThrowIfCancellationRequested();
        waveform.SetPeaks(peaks);
        waveform.SetPosition(0);
        duration = frames is not null ? frames.Frames.Count / frames.FramesPerSecond : audio?.Duration?.TotalSeconds ?? 0;
        Info = frames is null ? $"Audio preview: {audio?.Format.LayoutName}, {duration:0.0} seconds" :
            $"Video preview: {frames.Width} x {frames.Height}, {duration:0.0} seconds. {(frames.ReachedFrameLimit ? "Preview limit reached. " : "")}{audioWarning}".TrimEnd();
        Controls.Visible = duration > 0;
        await ShowFrameAsync(0, token);
    }

    /// <summary>Loads a linked audio-only resource, including Bink Dee streams, without trying to decode video frames.</summary>
    public async Task LoadAudioAsync(byte[] bytes, CancellationToken token)
    {
        Pause();
        frameWork?.Cancel();
        video = null;
        shownFrame = -1;
        byte[] decoded = bytes;
        GebAudio? sourceAudio = GebReader.Read(bytes);
        if (BinkReader.IsBink(bytes) || sourceAudio is { Format.IsPcm: false })
            decoded = await BinkAudioDecoder.DecodeAsync(bytes, token);

        token.ThrowIfCancellationRequested();
        GebAudio decodedAudio = GebReader.Read(decoded) ?? throw new InvalidDataException("The linked audio resource did not decode to a readable WAV stream.");
        if (!decodedAudio.Format.IsPcm)
            throw new InvalidDataException("The linked audio resource did not decode to PCM audio.");
        audio = decodedAudio;
        pcm = decoded;
        float[] peaks = await Task.Run(() => BuildWaveform(decodedAudio, decoded, token), token);
        token.ThrowIfCancellationRequested();
        waveform.SetPeaks(peaks);
        waveform.SetPosition(0);
        start = 0;
        duration = audio.Duration?.TotalSeconds ?? 0;
        if (duration <= 0) throw new InvalidDataException("The linked audio resource contains no playable samples.");
        Info = $"Audio preview: {audio.Format.LayoutName}, {duration:0.0} seconds";
        seek.Value = 0;
        Controls.Visible = true;
    }

    void Toggle()
    {
        if (timer.Enabled) { Pause(); return; }
        if (duration <= 0) return;
        if (start >= duration) start = 0;
        if (audio is { Format.IsPcm: true } ready && pcm is not null)
        {
            try { player.Play(ready, pcm, TimeSpan.FromSeconds(start)); }
            catch (Exception error) when (error is InvalidOperationException or IOException or NotSupportedException or NAudio.MmException)
            { notify(error.Message); }
        }
        playTime.Restart();
        timer.Start();
        play.Text = "Pause";
    }

    void Pause()
    {
        if (timer.Enabled) start = Math.Min(duration, start + playTime.Elapsed.TotalSeconds);
        timer.Stop();
        playTime.Reset();
        player.Stop();
        play.Text = "Play";
        waveform.SetPosition(duration > 0 ? start / duration : 0);
    }

    void Stop()
    {
        Pause();
        start = 0;
        seek.Value = 0;
        waveform.SetPosition(0);
        _ = ShowFrameAsync(0);
    }

    void SeekAndPlay(double fraction)
    {
        if (duration <= 0) return;
        Pause();
        double playableFraction = Math.Clamp(fraction, 0, 0.999);
        start = duration * playableFraction;
        seek.Value = Math.Clamp((int)Math.Round(playableFraction * seek.Maximum), seek.Minimum, seek.Maximum);
        waveform.SetPosition(playableFraction);
        _ = ShowFrameAsync(start);
        Toggle();
    }

    static float[] BuildWaveform(GebAudio source, byte[] bytes, CancellationToken token)
    {
        var format = source.Format;
        int bytesPerSample = (format.BitsPerSample + 7) / 8;
        if (!format.IsPcm || format.Channels == 0 || format.BlockAlign == 0 || format.BitsPerSample is not (8 or 16 or 24 or 32) || bytesPerSample is < 1 or > 4 ||
            (long)bytesPerSample * format.Channels > format.BlockAlign || source.DataBytes <= 0 ||
            source.DataOffset < 0 || source.DataOffset > bytes.Length)
            return [];

        long availableBytes = bytes.Length - source.DataOffset;
        long dataBytes = Math.Min(source.DataBytes, availableBytes);
        long frameCount = dataBytes / format.BlockAlign;
        if (frameCount <= 0) return [];
        int bucketCount = checked((int)Math.Min(4096, frameCount));
        var result = new float[bucketCount];
        ReadOnlySpan<byte> samples = bytes;
        int dataOffset = checked((int)source.DataOffset);
        for (int bucket = 0; bucket < bucketCount; bucket++)
        {
            if ((bucket & 127) == 0) token.ThrowIfCancellationRequested();
            long firstFrame = (long)bucket * frameCount / bucketCount;
            long afterLastFrame = (long)(bucket + 1) * frameCount / bucketCount;
            float peak = 0;
            for (long frame = firstFrame; frame < afterLastFrame; frame++)
            {
                int frameOffset = checked(dataOffset + (int)(frame * format.BlockAlign));
                for (int channel = 0; channel < format.Channels; channel++)
                {
                    int offset = frameOffset + channel * bytesPerSample;
                    float magnitude = SampleMagnitude(samples.Slice(offset, bytesPerSample), format.BitsPerSample);
                    if (magnitude > peak) peak = magnitude;
                }
            }
            result[bucket] = peak;
        }
        return result;
    }

    static float SampleMagnitude(ReadOnlySpan<byte> sample, ushort bitsPerSample)
    {
        return bitsPerSample switch
        {
            8 => Math.Abs(sample[0] / 127.5f - 1f),
            16 => Math.Abs(BinaryPrimitives.ReadInt16LittleEndian(sample) / 32768f),
            24 => Magnitude24Bit(sample),
            32 => Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(sample) / 2147483648f),
            _ => 0
        };
    }

    static float Magnitude24Bit(ReadOnlySpan<byte> sample)
    {
        int value = sample[0] | sample[1] << 8 | sample[2] << 16;
        if ((value & 0x800000) != 0) value |= unchecked((int)0xFF000000);
        return Math.Abs(value / 8388608f);
    }

    public void PauseForNavigation()
    {
        if (timer.Enabled) Pause();
    }

    async Task ShowFrameAsync(double at, CancellationToken token = default)
    {
        if (video is not { } frames) return;
        int index = Math.Clamp((int)(at * frames.FramesPerSecond), 0, frames.Frames.Count - 1);
        if (index == shownFrame && preview.Image is not null) return;
        frameWork?.Cancel();
        var request = CancellationTokenSource.CreateLinkedTokenSource(token);
        frameWork = request;
        try
        {
            byte[] encoded = frames.Frames[index];
            var bitmap = await Task.Run(() =>
            {
                using var stream = new MemoryStream(encoded, writable: false);
                using var decoded = Image.FromStream(stream);
                request.Token.ThrowIfCancellationRequested();
                return new Bitmap(decoded);
            }, request.Token);
            if (request.IsCancellationRequested || preview.IsDisposed || !ReferenceEquals(frameWork, request))
            {
                bitmap.Dispose();
                return;
            }
            var previous = preview.Image;
            preview.Image = bitmap;
            previous?.Dispose();
            shownFrame = index;
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(frameWork, request)) frameWork = null;
            request.Dispose();
        }
    }

    public void Reset()
    {
        Pause();
        frameWork?.Cancel();
        start = duration = 0;
        seek.Value = 0;
        shownFrame = -1;
        video = null;
        audio = null;
        pcm = null;
        waveform.SetPeaks([]);
        waveform.SetPosition(0);
        Controls.Visible = false;
    }

    public void Dispose()
    {
        frameWork?.Cancel();
        timer.Dispose();
        player.Dispose();
    }
}
