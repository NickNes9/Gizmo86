using System.Buffers.Binary;
using System.Diagnostics;
using Gizmo86.Core.Audio;
using Gizmo86.Core.Media;
using Gizmo86.Desktop.Audio;
using Gizmo86.Next;

sealed class AudioWaveformControl : Control
{
    float[] peaks = [];
    double position;
    double dragPosition;
    bool dragging;
    bool videoTimeline;

    public AudioWaveformControl()
    {
        DoubleBuffered = true;
        Height = 66;
        MinimumSize = new Size(140, 54);
        BackColor = V3UiTheme.Input;
        ForeColor = V3UiTheme.Accent;
        Cursor = Cursors.Hand;
        AccessibleName = "Audio waveform; click or drag to seek and play";
        AccessibleDescription = "Click to seek and play, or drag to scrub and start playback at the release point. Use the left and right arrow keys to move through the audio; Home and End jump to either end.";
        AccessibleRole = AccessibleRole.Slider;
    }

    public event Action<double>? SeekRequested;
    public event Action<double>? SeekPreviewRequested;

    public void SetPeaks(float[] values)
    {
        peaks = values;
        Invalidate();
    }

    public void SetVideoTimeline(bool enabled)
    {
        videoTimeline = enabled;
        AccessibleName = enabled ? "Video timeline; click or drag to seek" : "Audio waveform; click or drag to seek and play";
        AccessibleDescription = enabled
            ? "Click to seek the movie. Drag to scrub; left and right arrows move through the preview, and Home and End jump to either end."
            : "Click to seek and play, or drag to scrub and start playback at the release point. Use the left and right arrow keys to move through the audio; Home and End jump to either end.";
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
        if (e.Button != MouseButtons.Left || ClientSize.Width <= 0 || (peaks.Length == 0 && !videoTimeline)) return;
        Focus();
        dragging = true;
        Capture = true;
        PreviewSeekToFraction((double)e.X / Math.Max(1, ClientSize.Width - 1));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging) return;
        PreviewSeekToFraction((double)e.X / Math.Max(1, ClientSize.Width - 1));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || !dragging) return;
        UpdateDragPosition(e.X);
        dragging = false;
        Capture = false;
        SeekRequested?.Invoke(dragPosition);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (Capture || !dragging) return;
        // Losing capture before MouseUp (for example, when the user switches
        // windows mid-drag) cancels the scrub rather than unexpectedly starting audio.
        dragging = false;
    }

    internal void PreviewSeekToFraction(double fraction)
    {
        dragPosition = double.IsFinite(fraction) ? Math.Clamp(fraction, 0, 1) : 0;
        SeekPreviewRequested?.Invoke(dragPosition);
    }

    void UpdateDragPosition(int x) =>
        dragPosition = Math.Clamp((double)x / Math.Max(1, ClientSize.Width - 1), 0, 1);

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (peaks.Length == 0 && !videoTimeline) return;

        double next = e.KeyCode switch
        {
            Keys.Left => Math.Max(0, position - 0.01),
            Keys.Right => Math.Min(1, position + 0.01),
            Keys.Home => 0,
            Keys.End => 1,
            _ => double.NaN
        };
        if (double.IsNaN(next)) return;

        e.Handled = true;
        e.SuppressKeyPress = true;
        SeekRequested?.Invoke(next);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics graphics = e.Graphics;
        int width = ClientSize.Width, height = ClientSize.Height;
        if (width < 2 || height < 2) return;
        int center = height / 2;
        using var baseline = new Pen(V3UiTheme.BorderStrong);
        using var idle = new Pen(V3UiTheme.Muted);
        using var played = new Pen(ForeColor);
        graphics.DrawLine(baseline, 0, center, width, center);
        if (peaks.Length == 0)
        {
            if (videoTimeline)
            {
                int timelinePlayhead = (int)Math.Round(position * (width - 1));
                using var progress = new Pen(ForeColor, Math.Max(2f, DeviceDpi / 48f));
                graphics.DrawLine(baseline, 0, center, width - 1, center);
                graphics.DrawLine(progress, 0, center, Math.Max(0, timelinePlayhead), center);
                using var videoHead = new Pen(V3UiTheme.Text, 1);
                graphics.DrawLine(videoHead, timelinePlayhead, 2, timelinePlayhead, height - 3);
                return;
            }
            TextRenderer.DrawText(graphics, "Waveform unavailable for this audio format", Font,
                new Rectangle(8, 3, Math.Max(0, width - 16), height - 6), V3UiTheme.Muted,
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
        using var head = new Pen(V3UiTheme.Accent, 1);
        graphics.DrawLine(head, playhead, 2, playhead, height - 3);
    }
}

sealed class AssetMediaTransport : IDisposable
{
    readonly AudioPlayer player = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    readonly AudioPreviewTimeline timeline = new();
    readonly PictureBox preview;
    readonly Action<string> notify;
    readonly Button play;
    BinkVideoFrames? video;
    GebAudio? audio;
    byte[]? pcm;
    CancellationTokenSource? frameWork;
    int shownFrame = -1;
    bool frameBusy;

    readonly AudioWaveformControl waveform = new();

    public AssetMediaTransport(PictureBox preview, Func<string, Action, Button> button, Action<string> notify)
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
        var controlsCenter = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1,
            Margin = Padding.Empty, Padding = Padding.Empty, AccessibleName = "Centered audio controls" };
        controlsCenter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        controlsCenter.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        controlsCenter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        controlsCenter.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var buttons = new FlowLayoutPanel { Dock = DockStyle.None, AutoSize = true, WrapContents = false,
            Anchor = AnchorStyles.None, Margin = Padding.Empty, Padding = Padding.Empty,
            AccessibleName = "Audio playback controls" };
        play = button("▶", Toggle);
        play.Font = new Font("Segoe UI Symbol", 12f, FontStyle.Regular);
        UpdatePlayButton(false);
        var stop = button("■", Stop);
        stop.Font = new Font("Segoe UI Symbol", 11f, FontStyle.Regular);
        stop.AccessibleName = "Stop asset preview";
        stop.AccessibleDescription = "Stops playback and returns the preview to the beginning.";
        var positionText = new Label { AutoSize = true, ForeColor = V3UiTheme.Text,
            Text = AudioPreviewTimeline.FormatLabel(0, 0), Visible = false, Margin = new Padding(10, 8, 4, 0),
            AccessibleName = "Audio elapsed and total time" };
        buttons.Controls.AddRange([play, stop, positionText]);
        this.positionText = positionText;
        controlsCenter.Controls.Add(buttons, 1, 0);
        Controls.Controls.Add(controlsCenter, 0, 1);
        waveform.SeekRequested += SeekAndPlay;
        waveform.SeekPreviewRequested += PreviewSeek;
        timer.Tick += async (_, _) =>
        {
            if (frameBusy) return;
            frameBusy = true;
            try
            {
                double position = timeline.PositionAt(Stopwatch.GetTimestamp());
                if (position >= duration) { Stop(); return; }
                waveform.SetPosition(position / duration);
                UpdatePositionText(position);
                await ShowFrameAsync(position);
            }
            finally { frameBusy = false; }
        };
    }

    public TableLayoutPanel Controls { get; }
    public string Info { get; private set; } = "";
    public bool HasVideo => video is not null;
    readonly Label positionText;
    double duration => timeline.DurationSeconds;

    void UpdatePlayButton(bool playing)
    {
        play.Text = playing ? "Ⅱ" : "▶";
        play.AccessibleName = playing ? "Pause asset preview" : "Play asset preview";
        play.AccessibleDescription = playing
            ? "Pauses the selected audio or sampled video preview."
            : "Starts the selected audio or sampled video preview.";
    }

    /// <summary>Moves the sound waveform into a centered audio-preview surface.</summary>
    public void CenterWaveformIn(Control? host)
    {
        if (ReferenceEquals(waveform.Parent, host))
        {
            SetTransportWaveformVisible(duration > 0);
            return;
        }
        waveform.Parent?.Controls.Remove(waveform);
        if (host is null)
        {
            Controls.RowStyles[0].SizeType = SizeType.Absolute;
            Controls.RowStyles[0].Height = 70;
            waveform.Margin = new Padding(2, 0, 2, 0);
            waveform.Visible = true;
            Controls.Controls.Add(waveform, 0, 0);
        }
        else
        {
            Controls.RowStyles[0].SizeType = SizeType.Absolute;
            Controls.RowStyles[0].Height = 0;
            waveform.Margin = Padding.Empty;
            waveform.Visible = true;
            host.Controls.Add(waveform);
            waveform.BringToFront();
        }
        Controls.PerformLayout();
        // Keep the seek surface below the movie preview when video is active.
        SetTransportWaveformVisible(duration > 0);
    }

    void SetTransportWaveformVisible(bool visible)
    {
        waveform.Visible = visible;
        if (ReferenceEquals(waveform.Parent, Controls))
        {
            Controls.RowStyles[0].SizeType = SizeType.Absolute;
            Controls.RowStyles[0].Height = visible ? 70 : 0;
            Controls.PerformLayout();
        }
    }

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
        waveform.SetVideoTimeline(frames is not null);
        double loadedDuration = frames is not null ? frames.Frames.Count / frames.FramesPerSecond : audio?.Duration?.TotalSeconds ?? 0;
        timeline.Load(loadedDuration);
        positionText.Visible = duration > 0;
        SetTransportWaveformVisible(duration > 0);
        UpdatePositionText(0);
        Info = frames is null ? audio?.Format.LayoutName ?? "Audio" :
            frames.ReachedFrameLimit
                ? $"Video preview: {frames.Width} x {frames.Height}, first {duration:0.0} seconds of decoded preview samples; full source duration is not known. {audioWarning}".TrimEnd()
                : $"Video preview: {frames.Width} x {frames.Height}, {duration:0.0} seconds. {audioWarning}".TrimEnd();
        Controls.Visible = duration > 0;
        await ShowFrameAsync(0, token);
    }

    /// <summary>Loads a linked audio-only resource, including Bink Dee streams, without trying to decode video frames.</summary>
    public async Task LoadAudioAsync(byte[] bytes, CancellationToken token)
    {
        Pause();
        frameWork?.Cancel();
        video = null;
        SetTransportWaveformVisible(true);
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
        waveform.SetVideoTimeline(false);
        timeline.Load(audio.Duration?.TotalSeconds ?? 0);
        positionText.Visible = true;
        UpdatePositionText(0);
        if (duration <= 0) throw new InvalidDataException("The linked audio resource contains no playable samples.");
        Info = audio.Format.LayoutName;
        Controls.Visible = true;
    }

    void Toggle()
    {
        if (timer.Enabled) { Pause(); return; }
        if (duration <= 0) return;
        double position = timeline.Play(Stopwatch.GetTimestamp());
        if (audio is { Format.IsPcm: true } ready && pcm is not null)
        {
            try { player.Play(ready, pcm, TimeSpan.FromSeconds(position)); }
            catch (Exception error) when (error is InvalidOperationException or IOException or NotSupportedException or NAudio.MmException)
            { notify(error.Message); }
        }
        timer.Start();
        UpdatePlayButton(true);
        UpdatePositionText(position);
    }

    void Pause()
    {
        double position = timeline.Pause(Stopwatch.GetTimestamp());
        timer.Stop();
        player.Stop();
        UpdatePlayButton(false);
        waveform.SetPosition(duration > 0 ? position / duration : 0);
        UpdatePositionText(position);
    }

    void Stop()
    {
        timer.Stop();
        timeline.Stop();
        player.Stop();
        UpdatePlayButton(false);
        waveform.SetPosition(0);
        UpdatePositionText(0);
        _ = ShowFrameAsync(0);
    }

    void SeekAndPlay(double fraction)
    {
        if (duration <= 0) return;
        Pause();
        double playableFraction = Math.Clamp(fraction, 0, 0.999);
        double position = timeline.Seek(playableFraction, Stopwatch.GetTimestamp());
        waveform.SetPosition(playableFraction);
        UpdatePositionText(position);
        _ = ShowFrameAsync(position);
        Toggle();
    }

    void PreviewSeek(double fraction)
    {
        if (duration <= 0) return;
        if (timer.Enabled) Pause();
        double playableFraction = Math.Clamp(fraction, 0, 0.999);
        double position = timeline.Seek(playableFraction, Stopwatch.GetTimestamp());
        waveform.SetPosition(playableFraction);
        UpdatePositionText(position);
        _ = ShowFrameAsync(position);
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

    void UpdatePositionText(double position) =>
        positionText.Text = AudioPreviewTimeline.FormatLabel(position, duration);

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
        int index = AssetPreviewTimeline.FrameIndexAt(at, frames.FramesPerSecond, frames.Frames.Count);
        if (index < 0) return;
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
        CenterWaveformIn(null);
        SetTransportWaveformVisible(true);
        frameWork?.Cancel();
        timeline.Load(0);
        shownFrame = -1;
        video = null;
        audio = null;
        pcm = null;
        waveform.SetPeaks([]);
        waveform.SetPosition(0);
        waveform.SetVideoTimeline(false);
        positionText.Text = AudioPreviewTimeline.FormatLabel(0, 0);
        positionText.Visible = false;
        Controls.Visible = false;
    }

    public void Dispose()
    {
        frameWork?.Cancel();
        timer.Dispose();
        player.Dispose();
    }
}
