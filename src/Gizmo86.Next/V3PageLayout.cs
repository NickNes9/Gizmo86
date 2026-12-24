sealed partial class Workspace
{
    Label CreateV3SectionHeader(string title, DockStyle dock = DockStyle.None)
    {
        bool fill = dock != DockStyle.None;
        return new Label
        {
            Text = title.ToUpperInvariant(),
            AutoSize = !fill,
            Dock = dock,
            ForeColor = V3UiTheme.Muted,
            Font = V3UiTheme.CreateFont(9.75f, clean: true),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = fill ? Padding.Empty : new Padding(0, 0, 0, Dips(9))
        };
    }

    Label CreateV3FieldLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = V3UiTheme.Muted,
        Font = V3UiTheme.CreateFont(9.5f, clean: true),
        TextAlign = ContentAlignment.MiddleLeft,
        Margin = new Padding(0, Dips(7), Dips(14), Dips(7)),
        Anchor = AnchorStyles.Left
    };

    void AddV3Field(TableLayoutPanel table, string label, Control control)
    {
        int row = table.RowCount++;
        if (string.IsNullOrEmpty(control.AccessibleName)) control.AccessibleName = label;
        control.Margin = new Padding(0, Dips(3), 0, Dips(3));
        table.Controls.Add(CreateV3FieldLabel(label), 0, row);
        table.Controls.Add(control, 1, row);
    }

    TableLayoutPanel CreateV3SectionContent()
    {
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 0,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = V3UiTheme.Surface
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return table;
    }

    void AddV3Section(TableLayoutPanel page, string title, Control content, bool showBottomRule = true)
    {
        var card = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0, 0, 0, Dips(12)),
            Padding = new Padding(0, Dips(5), 0, Dips(5)),
            BackColor = V3UiTheme.Surface,
            AccessibleName = title
        };
        if (showBottomRule)
            card.Paint += (_, e) =>
            {
                using var rule = new Pen(V3UiTheme.Border);
                e.Graphics.DrawLine(rule, 0, card.Height - 1, card.Width, card.Height - 1);
            };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        if (title.Length > 0) card.Controls.Add(CreateV3SectionHeader(title), 0, 0);
        content.Dock = DockStyle.Top;
        content.BackColor = V3UiTheme.Surface;
        card.Controls.Add(content, 0, 1);
        int row = page.RowCount++;
        page.Controls.Add(card, 0, row);
        page.SetColumnSpan(card, 2);
    }
}
