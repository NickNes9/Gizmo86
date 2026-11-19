using System.Diagnostics;
using Gizmo86.Core.Audio;
using Gizmo86.Core.Media;
using Gizmo86.Desktop.Audio;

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

    public AssetMediaTransport(Control view, PictureBox preview, Func<string, Action, Button> button, int seekWidth,
        Action<string> notify)
    {
        this.preview = preview;
        this.notify = notify;
        Controls = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true, Visible = false };
        play = button("Play", Toggle);
        seek = new TrackBar { Minimum = 0, Maximum = 1000, Width = seekWidth,
            TickStyle = TickStyle.None, AccessibleName = "Media playback position" };
        Controls.Controls.AddRange([play, button("Stop", Stop), seek]);
        seek.Scroll += (_, _) =>
        {
            bool resume = timer.Enabled;
            Pause();
            start = duration * seek.Value / seek.Maximum;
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
                await ShowFrameAsync(position);
            }
            finally { frameBusy = false; }
        };
    }

    public FlowLayoutPanel Controls { get; }
    public string Info { get; private set; } = "";
    public bool HasVideo => video is not null;

    public async Task LoadAsync(byte[] bytes, CancellationToken token)
    {
        bool bink = BinkReader.Read(bytes) is { } header && header.FrameCount > 0;
        BinkVideoFrames? frames = bink ? await BinkVideoPreviewDecoder.DecodeAsync(bytes, token) : null;
        byte[]? decoded = bytes;
        string? audioWarning = null;
        if (bink || GebReader.Read(bytes) is { Format.IsPcm: false })
        {
            try { decoded = await BinkAudioDecoder.DecodeAsync(bytes, token); }
            catch (Exception error) when (bink && error is (IOException or InvalidDataException or InvalidOperationException or TimeoutException))
            { decoded = null; audioWarning = "Audio unavailable."; }
        }

        token.ThrowIfCancellationRequested();
        video = frames;
        audio = decoded is null ? null : GebReader.Read(decoded);
        pcm = decoded;
        duration = frames is not null ? frames.Frames.Count / frames.FramesPerSecond : audio?.Duration?.TotalSeconds ?? 0;
        Info = frames is null ? $"Audio preview: {audio?.Format.LayoutName}, {duration:0.0} seconds" :
            $"Video preview: {frames.Width} x {frames.Height}, {duration:0.0} seconds. {audioWarning}".TrimEnd();
        Controls.Visible = duration > 0;
        await ShowFrameAsync(0, token);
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
    }

    void Stop()
    {
        Pause();
        start = 0;
        seek.Value = 0;
        _ = ShowFrameAsync(0);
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
        Controls.Visible = false;
    }

    public void Dispose()
    {
        frameWork?.Cancel();
        timer.Dispose();
        player.Dispose();
    }
}
