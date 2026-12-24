using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class AssetMediaTransportUiTests
{
    [Fact]
    public void FilesAudioReadoutTracksSilentScrubStopAndClipSwitchAtCompactWidth()
    {
        RunOffscreenSta(async host =>
        {
            Assert.Equal(0, host.Opacity);
            Assert.False(host.ShowInTaskbar);
            Assert.Equal(new Point(-32_000, -32_000), host.Location);
            host.ClientSize = new Size(380, 260);
            using var preview = new PictureBox();
            using var media = new AssetMediaTransport(preview,
                (text, action) =>
                {
                    var button = new Button { Text = text, Width = 72, Height = 30 };
                    button.Click += (_, _) => action();
                    return button;
                },
                _ => throw new InvalidOperationException("The silent UI fixture must not attempt audio output."));

            var shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
                Margin = Padding.Empty, Padding = Padding.Empty };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var waveformHost = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            media.Controls.Dock = DockStyle.Fill;
            shell.Controls.Add(waveformHost, 0, 0);
            shell.Controls.Add(media.Controls, 0, 1);
            host.Controls.Add(shell);
            media.CenterWaveformIn(waveformHost);

            host.Show();
            Application.DoEvents();
            await media.LoadAudioAsync(CreateSilentPcmWave(TimeSpan.FromSeconds(4)), CancellationToken.None);
            Application.DoEvents();
            shell.PerformLayout();
            media.Controls.PerformLayout();

            Label readout = FindControl<Label>(media.Controls, control => control.AccessibleName == "Audio elapsed and total time");
            Assert.True(readout.Visible);
            Assert.Equal("00:00 / 00:04", readout.Text);

            FlowLayoutPanel buttons = FindControl<FlowLayoutPanel>(media.Controls,
                control => control.AccessibleName == "Audio playback controls");
            buttons.PerformLayout();
            Assert.InRange(buttons.ClientSize.Width, 1, host.ClientSize.Width);
            foreach (Control child in buttons.Controls)
            {
                Assert.True(child.Left >= 0, $"{child.AccessibleName ?? child.Text} starts outside the compact row.");
                Assert.True(child.Right <= buttons.ClientSize.Width,
                    $"{child.AccessibleName ?? child.Text} is clipped by the compact row.");
                Assert.True(child.Bottom <= buttons.ClientSize.Height,
                    $"{child.AccessibleName ?? child.Text} is clipped vertically by the compact row.");
            }

            AudioWaveformControl waveform = Assert.IsType<AudioWaveformControl>(waveformHost.Controls[0]);
            Assert.True(waveform.ClientSize.Width > 100);
            waveform.PreviewSeekToFraction(0.25); // same preview callback as mouse drag; does not capture global input
            Assert.False(waveform.Capture);
            Assert.Equal("00:01 / 00:04", readout.Text);
            Assert.Equal("▶", FindControl<Button>(buttons, control => control.AccessibleName == "Play asset preview").Text);

            FindControl<Button>(buttons, control => control.AccessibleName == "Stop asset preview").PerformClick();
            Assert.Equal("00:00 / 00:04", readout.Text);

            await media.LoadAudioAsync(CreateSilentPcmWave(TimeSpan.FromSeconds(5)), CancellationToken.None);
            Assert.Equal("00:00 / 00:05", readout.Text);
            Assert.True(readout.Visible);
            host.Hide();
        });
    }

    static T FindControl<T>(Control root, Predicate<T> match) where T : Control
    {
        foreach (Control child in root.Controls)
        {
            if (child is T candidate && match(candidate)) return candidate;
            try { return FindControl(child, match); }
            catch (InvalidOperationException) { }
        }
        throw new InvalidOperationException($"Could not find the expected {typeof(T).Name} in the media controls.");
    }

    static byte[] CreateSilentPcmWave(TimeSpan duration)
    {
        const ushort channels = 1;
        const ushort bitsPerSample = 16;
        const uint sampleRate = 8_000;
        ushort blockAlign = (ushort)(channels * bitsPerSample / 8);
        uint byteRate = sampleRate * blockAlign;
        int dataBytes = checked((int)(duration.TotalSeconds * byteRate));
        using var stream = new MemoryStream(44 + dataBytes);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((ushort)1);
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(byteRate);
        writer.Write(blockAlign);
        writer.Write(bitsPerSample);
        writer.Write("data"u8);
        writer.Write(dataBytes);
        writer.Write(new byte[dataBytes]);
        return stream.ToArray();
    }

    static void RunOffscreenSta(Func<Form, Task> test)
    {
        Exception? failure = null;
        TestForm? host = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            using var localHost = new TestForm(test);
            host = localHost;
            ready.Set();
            Application.Run(localHost);
            failure = localHost.Failure;
        }) { IsBackground = true, Name = "Gizmo86 offscreen audio UI test" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!ready.Wait(TimeSpan.FromSeconds(5)))
            throw new TimeoutException("The offscreen WinForms test host did not initialize within five seconds.");
        if (!thread.Join(TimeSpan.FromSeconds(15)))
        {
            try
            {
                if (host is { IsDisposed: false, IsHandleCreated: true } activeHost)
                    activeHost.BeginInvoke((Action)activeHost.Close);
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }

            if (!thread.Join(TimeSpan.FromSeconds(2)))
                throw new TimeoutException("The offscreen WinForms test did not stop after its close request.");
            throw new TimeoutException("The offscreen WinForms test exceeded its 15-second limit and was closed.");
        }
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    sealed class TestForm : Form
    {
        readonly Func<Form, Task> test;

        public TestForm(Func<Form, Task> run)
        {
            test = run;
            ClientSize = new Size(380, 260);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            Opacity = 0;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32_000, -32_000);
        }

        public Exception? Failure { get; private set; }

        protected override bool ShowWithoutActivation => true;

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { await test(this); }
            catch (Exception error) { Failure = error; }
            finally { Close(); }
        }
    }
}
