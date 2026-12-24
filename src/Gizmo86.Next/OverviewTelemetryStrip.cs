namespace Gizmo86.Next;

// The readouts are indivisible groups at ordinary widths. Flow layout moves a
// group to a new row when the available space cannot fit its full preferred size.
internal sealed class OverviewTelemetryStrip : FlowLayoutPanel
{
    public OverviewTelemetryStrip(Color background)
    {
        Dock = DockStyle.Top;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FlowDirection = FlowDirection.LeftToRight;
        WrapContents = true;
        BackColor = background;
        Margin = Padding.Empty;
        Padding = new Padding(0, 2, 0, 12);
        SizeChanged += (_, _) => FitReadouts();
    }

    public void AddReadout(Label caption, Label value)
    {
        var cell = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = BackColor,
            Padding = new Padding(V3UiTheme.Dips(this, 10), V3UiTheme.Dips(this, 6),
                V3UiTheme.Dips(this, 5), V3UiTheme.Dips(this, 6)),
            Margin = new Padding(0, 0, V3UiTheme.Dips(this, 12), 0)
        };
        caption.Margin = new Padding(0, 0, V3UiTheme.Dips(this, 8), 0);
        caption.Anchor = AnchorStyles.Left;
        value.Margin = Padding.Empty;
        value.Anchor = AnchorStyles.Left;
        cell.Controls.Add(caption);
        cell.Controls.Add(value);
        Controls.Add(cell);
        FitReadouts();
    }

    void FitReadouts()
    {
        int width = ClientSize.Width - Padding.Horizontal;
        if (width <= 0) return;
        foreach (Control cell in Controls)
        {
            int maximum = Math.Max(1, width - cell.Margin.Horizontal);
            cell.MaximumSize = new Size(maximum, 0);
            // At exceptionally narrow sizes a label can wrap inside its group
            // before it reaches the next readout or the pane edge.
            foreach (Control label in cell.Controls)
                label.MaximumSize = new Size(Math.Max(1, maximum - cell.Padding.Horizontal - label.Margin.Horizontal), 0);
        }
    }
}
