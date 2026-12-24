using System.Drawing;
using System.Runtime.ExceptionServices;
using Gizmo86.Next;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class CompactUiKeyboardAcceptanceTests
{
    [Fact]
    public void InlineAssetExportWrapsAtCompactWidthAndReflowsWhenExpanded()
    {
        RunOnSta(() =>
        {
            using var host = NewOffscreenHost(new Size(420, 560));
            AssetExportOptionsControls export = CreateExportControls();
            export.Panel.Visible = true;
            host.Controls.Add(export.Panel);
            host.Show();
            PumpLayout(host);

            int compactRows = export.Formats.Select(control => control.Top).Distinct().Count();
            Assert.True(compactRows > 1, "Format checkboxes should wrap inside the compact main window.");
            Assert.True(export.FormatChoices.Width <= export.Panel.ClientSize.Width - export.Panel.Padding.Horizontal);
            Assert.All(export.Formats, control => Assert.InRange(control.Right, 1, export.FormatChoices.ClientSize.Width));
            Assert.All(export.Panel.Controls.Cast<Control>(), control =>
                Assert.True(control.Right <= export.Panel.ClientSize.Width - export.Panel.Padding.Right,
                    $"Export control extends beyond compact content width: {control.AccessibleName ?? control.Text}."));
            Assert.True(export.Panel.Right <= host.ClientSize.Width);

            host.ClientSize = new Size(780, 560);
            PumpLayout(host);
            int expandedRows = export.Formats.Select(control => control.Top).Distinct().Count();
            Assert.True(expandedRows < compactRows, "Format choices should use the additional width when expanded.");
            Assert.All(export.Formats, control => Assert.InRange(control.Right, 1, export.FormatChoices.ClientSize.Width));
            Assert.All(export.Panel.Controls.Cast<Control>(), control =>
                Assert.True(control.Right <= export.Panel.ClientSize.Width - export.Panel.Padding.Right,
                    $"Export control extends beyond expanded content width: {control.AccessibleName ?? control.Text}."));
        });
    }

    [Fact]
    public void InlineAssetExportTabOrderReachesEveryOptionAndAction()
    {
        RunOnSta(() =>
        {
            using var host = NewOffscreenHost(new Size(520, 650));
            AssetExportOptionsControls export = CreateExportControls();
            export.Panel.Visible = true;
            host.Controls.Add(export.Panel);
            host.Show();
            PumpLayout(host);

            Assert.True(export.Scope.Focus());
            var reached = new List<string> { export.Scope.AccessibleName! };
            Control current = export.Scope;
            int expectedCount = 1 + export.Formats.Length + 1 + 2;
            for (int index = 1; index < expectedCount; index++)
            {
                Assert.True(host.SelectNextControl(current, forward: true, tabStopOnly: true,
                    nested: true, wrap: false), $"Tab navigation stopped after {string.Join(", ", reached)}.");
                current = FindFocused(host) ?? throw new Xunit.Sdk.XunitException("Tab navigation moved without a focused control.");
                reached.Add(current.AccessibleName ?? current.Text);
            }

            Assert.Equal(new[]
            {
                "Export scope", "Original files", "PNG textures", "FBX models", "WAV audio", "JSON metadata",
                "Structured text", "DDS textures", "OBJ level geometry", "FBX animation companions",
                "Include export manifest", "Choose folder and export", "Close"
            }, reached);
        });
    }

    [Fact]
    public void SettingsNavigationKeepsTheFourTaskPagesInKeyboardOrder()
    {
        RunOnSta(() =>
        {
            using var host = NewOffscreenHost(new Size(168, 420));
            host.Font = new Font("Segoe UI", 10);
            var navigation = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(10),
                TabStop = false
            };
            string[] activeSettings = SettingsPageCatalog.NavigationOrder(
                new IEnumerable<string>[] { ["Overview", "Map"], SettingsPageCatalog.Pages, ["Install"] })
                .Where(page => SettingsPageCatalog.Pages.Contains(page)).ToArray();
            foreach (string page in SettingsPageCatalog.NavigationOrder(
                new IEnumerable<string>[] { ["Overview", "Map"], SettingsPageCatalog.Pages, ["Install"] }))
            {
                var button = new Button { Text = page, AccessibleName = page, TabIndex = navigation.Controls.Count,
                    Width = 144, Height = 34, Visible = activeSettings.Contains(page, StringComparer.Ordinal) };
                Assert.True(TextRenderer.MeasureText(button.Text, button.Font).Width + button.Padding.Horizontal <= button.Width,
                    $"Settings navigation label clips at the compact rail width: {page}.");
                navigation.Controls.Add(button);
            }
            host.Controls.Add(navigation);
            host.Show();
            PumpLayout(host);

            Control current = navigation.Controls.Cast<Control>().First(control => control.Visible);
            Assert.True(current.Focus());
            var reached = new List<string> { current.AccessibleName! };
            for (int index = 1; index < SettingsPageCatalog.Pages.Count; index++)
            {
                Assert.True(host.SelectNextControl(current, forward: true, tabStopOnly: true,
                    nested: true, wrap: false));
                current = FindFocused(host) ?? throw new Xunit.Sdk.XunitException("Tab navigation moved without a focused control.");
                reached.Add(current.AccessibleName ?? current.Text);
            }
            Assert.Equal(SettingsPageCatalog.Pages, reached);
        });
    }

    static AssetExportOptionsControls CreateExportControls() =>
        AssetExportOptionsLayout.Create((text, _, width) => new Button
        {
            Text = text,
            Width = width,
            Height = 34,
            AccessibleName = text == "Choose folder and export…" ? "Choose folder and export" : text
        }, size => size, Color.White, Color.Goldenrod, Color.FromArgb(33, 37, 36));

    static Form NewOffscreenHost(Size size) => new OffscreenForm
    {
        ClientSize = size,
        FormBorderStyle = FormBorderStyle.None,
        ShowInTaskbar = false,
        Opacity = 0,
        StartPosition = FormStartPosition.Manual,
        Location = new Point(-32000, -32000)
    };

    static void PumpLayout(Form host)
    {
        host.PerformLayout();
        foreach (Control control in host.Controls) control.PerformLayout();
        Application.DoEvents();
        host.PerformLayout();
        foreach (Control control in host.Controls) control.PerformLayout();
        Application.DoEvents();
    }

    static Control? FindFocused(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child.Focused) return child;
            Control? nested = FindFocused(child);
            if (nested is not null) return nested;
        }
        return parent.Focused ? parent : null;
    }

    static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    sealed class OffscreenForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }
}
