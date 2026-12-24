using System.Drawing;
using System.Runtime.ExceptionServices;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class ProfileLaunchPlanCompactLayoutTests
{
    [Fact]
    public void LaunchSummaryIsTheSinglePlaceThatExplainsProfileApplyTiming()
    {
        string summary = ProfileLaunchPlanPresentation.Describe(
            @"C:\TestGame\PITFALL The Lost Expedition.exe",
            "Selected save will be staged for launch.",
            applyDisplayDraft: true,
            applyControlDraft: true,
            selectedLaunchCheats: 1);
        Assert.Contains("profile settings apply for this launch", summary);
        Assert.Contains("profile bindings apply for this launch", summary);
        Assert.Contains("Startup cheats: 1", summary);
    }

    [Fact]
    public void LaunchPlanLabelWrapsInsideCompactGameAndProfilesContent()
    {
        RunOffscreenSta(host =>
        {
            host.ClientSize = new Size(572, 420);
            using var pageHost = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Padding = new Padding(24, 18, 24, 18),
                BackColor = Color.FromArgb(24, 28, 27)
            };
            host.Controls.Add(pageHost);

            int pageContentWidth = pageHost.ClientSize.Width - pageHost.Padding.Horizontal -
                SystemInformation.VerticalScrollBarWidth;
            int tableWidth = Math.Max(400, pageContentWidth);
            int fieldWidth = ProfileLaunchPlanPresentation.CalculateFieldWidth(
                pageHost.ClientSize.Width,
                pageHost.Padding.Horizontal,
                SystemInformation.VerticalScrollBarWidth,
                labelColumnAndGapWidth: 124,
                minimumWidth: 240,
                maximumWidth: 620);
            int wrapWidth = Math.Min(900, fieldWidth);

            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0),
                MinimumSize = new Size(tableWidth, 0)
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            pageHost.Controls.Add(table);

            var rowTitle = new Label { Text = "At launch", AutoSize = true, Margin = new Padding(0, 7, 10, 7) };
            var summary = ProfileLaunchPlanPresentation.CreateLaunchPlanLabel(Color.Gainsboro, 900);
            summary.Text = ProfileLaunchPlanPresentation.Describe(
                @"C:\TestGame\PITFALL The Lost Expedition.exe",
                "Profile save â€˜Weekend practiceâ€™ will be staged for launch, with the current game-folder save backed up.",
                applyDisplayDraft: true,
                applyControlDraft: true,
                selectedLaunchCheats: 2);
            summary.Margin = new Padding(0, 3, 0, 3);
            ProfileLaunchPlanPresentation.SetLabelMaximumWidth(summary, wrapWidth);
            table.Controls.Add(rowTitle, 0, 0);
            table.Controls.Add(summary, 1, 0);
            host.Show();
            PumpLayout(host, pageHost, table);

            Assert.Equal("What will apply when Pitfall launches", summary.AccessibleName);
            Assert.True(summary.PreferredSize.Width <= wrapWidth,
                $"Launch summary preferred width {summary.PreferredSize.Width}px exceeds {wrapWidth}px.");
            Assert.True(summary.Height > TextRenderer.MeasureText("At launch", summary.Font).Height,
                "The long launch summary should wrap vertically instead of extending across the page.");
            Assert.Contains("Display: profile settings apply for this launch", summary.Text);
            Assert.Contains("Controls: profile bindings apply for this launch", summary.Text);
            Assert.Contains("Profile save â€˜Weekend practiceâ€™", summary.Text);
            Assert.Contains("Startup cheats: 2", summary.Text);
            Assert.True(summary.Right + table.Left <= pageHost.ClientSize.Width - pageHost.Padding.Right,
                "The launch summary extends beyond the compact page content.");
        });
    }

    static void PumpLayout(Form host, Control pageHost, Control table)
    {
        host.PerformLayout();
        pageHost.PerformLayout();
        table.PerformLayout();
        Application.DoEvents();
        host.PerformLayout();
        pageHost.PerformLayout();
        table.PerformLayout();
        Application.DoEvents();
    }

    static void RunOffscreenSta(Action<Form> test)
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
        }) { IsBackground = true, Name = "Gizmo86 profile-summary layout test" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!ready.Wait(TimeSpan.FromSeconds(5)))
            throw new TimeoutException("The offscreen profile-summary host did not initialize within five seconds.");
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
                throw new TimeoutException("The offscreen profile-summary host did not stop after close was requested.");
            throw new TimeoutException("The profile-summary layout check exceeded its 15-second limit and was closed.");
        }
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    static void RunOffscreenSta(Func<Form, Task> test) => RunOffscreenSta(host => test(host).GetAwaiter().GetResult());

    sealed class TestForm : Form
    {
        readonly Action<Form> test;

        public TestForm(Action<Form> run)
        {
            test = run;
            ClientSize = new Size(572, 420);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            Opacity = 0;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32_000, -32_000);
        }

        public Exception? Failure { get; private set; }

        protected override bool ShowWithoutActivation => true;

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { test(this); }
            catch (Exception error) { Failure = error; }
            finally { Close(); }
        }
    }
}
