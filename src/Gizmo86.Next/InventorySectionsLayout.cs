using System.Drawing;
using System.Windows.Forms;

/// <summary>Stacks inventory provenance groups with a visible horizontal divider.</summary>
internal static class InventorySectionsLayout
{
    const int MinimumCardWidth = 210;

    sealed class ResponsiveGridState(Control? heading)
    {
        public Control? Heading { get; } = heading;
        public List<Control> Cards { get; } = [];
        public int Columns { get; set; }
        public bool Updating { get; set; }
    }

    // Stink Bomb is an original item in Gizmo, even though the native catalog
    // marks its access as a candidate. This decision affects presentation only.
    public static bool IsCustomItem(string itemId, bool isCandidate) =>
        isCandidate && !string.Equals(itemId, "stink-bomb", StringComparison.OrdinalIgnoreCase);

    public static TableLayoutPanel Create(Control originalItems, Control customItems,
        Color dividerColor, int dividerThickness, int verticalPadding)
    {
        ArgumentNullException.ThrowIfNull(originalItems);
        ArgumentNullException.ThrowIfNull(customItems);
        if (dividerThickness < 1) throw new ArgumentOutOfRangeException(nameof(dividerThickness));
        if (verticalPadding < 0) throw new ArgumentOutOfRangeException(nameof(verticalPadding));

        var groups = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 3,
            Dock = DockStyle.Top,
            Margin = new Padding(0)
        };
        groups.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        groups.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        groups.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        groups.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var divider = new Panel
        {
            Dock = DockStyle.Top,
            Height = dividerThickness,
            MinimumSize = new Size(0, dividerThickness),
            BackColor = dividerColor,
            Margin = new Padding(0, verticalPadding, 0, verticalPadding),
            AccessibleName = "Divider between original and custom items"
        };

        groups.Controls.Add(originalItems, 0, 0);
        groups.Controls.Add(divider, 0, 1);
        groups.Controls.Add(customItems, 0, 2);
        return groups;
    }

    public static TableLayoutPanel CreateItemGrid(string title, Color surface, Color ink, Font titleFont)
    {
        var grid = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 1,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 8, 0),
            Padding = Padding.Empty,
            BackColor = surface,
            AccessibleName = title
        };
        Control? heading = null;
        if (!string.IsNullOrWhiteSpace(title))
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            heading = new Label
            {
                Text = title,
                ForeColor = ink,
                Font = titleFont,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 6)
            };
            grid.Controls.Add(heading, 0, 0);
        }
        grid.Tag = new ResponsiveGridState(heading);
        grid.SizeChanged += (_, _) => Reflow(grid);
        return grid;
    }

    public static void AddItemCard(TableLayoutPanel grid, Control card)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(card);
        if (grid.Tag is not ResponsiveGridState state)
            throw new InvalidOperationException("Inventory grid was not created by CreateItemGrid.");
        card.Dock = DockStyle.Fill;
        state.Cards.Add(card);
        grid.Controls.Add(card, 0, state.Heading is null ? 0 : 1);
        Reflow(grid);
    }

    static void Reflow(TableLayoutPanel grid)
    {
        if (grid.Tag is not ResponsiveGridState state || state.Updating) return;
        int minWidth = Math.Max(grid.DeviceDpi > 0
            ? (int)Math.Ceiling(MinimumCardWidth * grid.DeviceDpi / 96d)
            : MinimumCardWidth, grid.Controls.Cast<Control>().FirstOrDefault(control => control is not Label)?.MinimumSize.Width ?? 1);
        int available = Math.Max(minWidth, grid.ClientSize.Width - grid.Padding.Horizontal);
        int columns = Math.Clamp(available / minWidth, 1, Math.Max(1, state.Cards.Count));
        int headerRows = state.Heading is null ? 0 : 1;
        int rows = Math.Max(1, headerRows + (state.Cards.Count + columns - 1) / columns);
        if (state.Columns == columns && grid.RowCount == rows) return;

        state.Updating = true;
        try
        {
            state.Columns = columns;
            grid.SuspendLayout();
            grid.ColumnCount = columns;
            grid.RowCount = rows;
            grid.ColumnStyles.Clear();
            grid.RowStyles.Clear();
            for (int i = 0; i < columns; i++)
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
            for (int i = 0; i < rows; i++)
                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            if (state.Heading is { } heading)
            {
                grid.SetCellPosition(heading, new TableLayoutPanelCellPosition(0, 0));
                grid.SetColumnSpan(heading, columns);
            }
            for (int index = 0; index < state.Cards.Count; index++)
                grid.SetCellPosition(state.Cards[index], new TableLayoutPanelCellPosition(index % columns, headerRows + index / columns));
            grid.ResumeLayout(true);
        }
        finally { state.Updating = false; }
    }
}
