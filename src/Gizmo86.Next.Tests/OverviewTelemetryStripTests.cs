using System.Drawing;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using Gizmo86.Next;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class OverviewTelemetryStripTests
{
    [Fact]
    public void PositionRemainsVisibleWhenOverviewNarrows()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                // Hidden layout only. The host never takes focus or shows a window.
                using var host = new Form { ClientSize = new Size(1100, 500), ShowInTaskbar = false };
                using var body = new TableLayoutPanel
                {
                    Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    ColumnCount = 1, RowCount = 1
                };
                body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                host.Controls.Add(body);
                using var strip = new OverviewTelemetryStrip(Color.FromArgb(24, 26, 29));
                body.Controls.Add(strip, 0, 0);
                Label Add(string caption, string value)
                {
                    var label = new Label { AutoSize = true, Text = value, Font = V3UiTheme.CreateFont(10, clean:true) };
                    strip.AddReadout(new Label { AutoSize = true, Text = caption, Font = V3UiTheme.CreateFont(9, FontStyle.Bold) }, label);
                    return label;
                }
                var position = Add("POSITION:", "54.48　53.50　-30.67");
                var heading = Add("HEADING", "-168.1°");
                var state = Add("PLAYER STATE:", "Idle");
                var idols = Add("IDOLS:", "1");
                foreach (int width in new[] { 1100, 475, 380, 900 })
                {
                    host.ClientSize = new Size(width, 500);
                    host.PerformLayout();
                    body.PerformLayout();
                    strip.PerformLayout();
                    foreach (Control cell in strip.Controls)
                    {
                        cell.PerformLayout();
                        Assert.True(cell.Right <= strip.ClientSize.Width, $"Group {cell.Right} outside {strip.ClientSize.Width} at {width}.");
                        foreach (Control label in cell.Controls)
                            Assert.True(label.Right <= cell.ClientSize.Width, $"Readout {label.Text} clipped at {width}.");
                    }
                    Assert.True(position.Width >= position.GetPreferredSize(Size.Empty).Width);
                    Assert.True(heading.Width >= heading.GetPreferredSize(Size.Empty).Width);
                    Assert.True(state.Width >= state.GetPreferredSize(Size.Empty).Width);
                    Assert.True(idols.Width >= idols.GetPreferredSize(Size.Empty).Width);
                }
            }
            catch (Exception failure) { error = failure; }
        }) { IsBackground = true, Name = "Overview telemetry layout test" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(10))) throw new TimeoutException("Overview layout test did not complete.");
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}
