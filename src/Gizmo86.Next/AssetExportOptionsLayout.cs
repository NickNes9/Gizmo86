using System.Drawing;
using System.Windows.Forms;

namespace Gizmo86.Next;

internal sealed record AssetExportOptionsControls(
    FlowLayoutPanel Panel,
    ComboBox Scope,
    FlowLayoutPanel FormatChoices,
    CheckBox[] Formats,
    CheckBox Manifest,
    Button Export,
    Button Close);

/// <summary>Builds the inline export controls so compact layout and keyboard order stay testable.</summary>
internal static class AssetExportOptionsLayout
{
    public static AssetExportOptionsControls Create(
        Func<string, Action?, int, Button> makeButton,
        Func<int, int> dips,
        Color ink,
        Color accent,
        Color surface)
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new(dips(8)),
            Margin = Padding.Empty,
            BackColor = surface,
            AccessibleName = "Asset export options",
            TabStop = false
        };
        var scope = new V3ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = dips(250),
            AccessibleName = "Export scope",
            TabIndex = 1
        };
        scope.Items.AddRange(["Selected asset", "Current archive", "Entire PC catalog"]);
        scope.SelectedIndex = 0;

        string[] formatLabels = ["Original files", "PNG textures", "FBX models", "WAV audio",
            "JSON metadata", "Structured text", "DDS textures", "OBJ level geometry", "FBX animation companions"];
        var formats = new CheckBox[formatLabels.Length];
        var formatChoices = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Dock = DockStyle.Top,
            Margin = Padding.Empty,
            AccessibleName = "Select asset export formats",
            TabStop = false,
            TabIndex = 2
        };
        for (int index = 0; index < formats.Length; index++)
        {
            formats[index] = new V3CheckBox
            {
                Text = formatLabels[index],
                AutoSize = true,
                ForeColor = ink,
                BackColor = surface,
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                AccessibleName = formatLabels[index],
                TabIndex = index
            };
            formatChoices.Controls.Add(formats[index]);
        }

        var manifest = new V3CheckBox
        {
            Text = "Write an export manifest",
            AutoSize = true,
            ForeColor = ink,
            BackColor = surface,
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            AccessibleName = "Include export manifest",
            TabIndex = 3
        };
        var export = makeButton("Choose folder and export…", null, dips(194));
        export.AccessibleName = "Choose folder and export";
        export.TabIndex = 4;
        var close = makeButton("Close", null, dips(76));
        close.TabIndex = 5;

        var title = new Label
        {
            Text = "Export options",
            AutoSize = true,
            ForeColor = accent,
            Font = V3UiTheme.CreateFont(10, FontStyle.Bold, clean: true),
            Margin = new(0, dips(6), dips(8), dips(6)),
            TabStop = false,
            TabIndex = 0
        };
        panel.Controls.Add(title);
        panel.Controls.Add(scope);
        panel.Controls.Add(formatChoices);
        panel.Controls.Add(manifest);
        panel.Controls.Add(export);
        panel.Controls.Add(close);

        // A FlowLayoutPanel otherwise gives its auto-sized format child the width of all
        // checkboxes on one line. Constrain it to the available row width so formats wrap
        // inside the main page instead of extending past the window's right edge.
        void FitFormatChoices()
        {
            int available = Math.Max(1, panel.ClientSize.Width - panel.Padding.Horizontal);
            formatChoices.MaximumSize = new Size(available, 0);
            formatChoices.Width = available;
        }
        panel.SizeChanged += (_, _) => FitFormatChoices();
        panel.Layout += (_, _) => FitFormatChoices();
        return new(panel, scope, formatChoices, formats, manifest, export, close);
    }
}
