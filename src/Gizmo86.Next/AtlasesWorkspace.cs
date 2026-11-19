using Gizmo86.Core.Scripts;
using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    void OpenAtlases(TableLayoutPanel table)
    {
        var scope = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(218),
            AccessibleName = "PC atlas source" };
        scope.Items.AddRange(["Curated research", "Complete PC function table"]);
        scope.SelectedIndex = 0;
        var search = new TextBox { PlaceholderText = "Search PC script functions", Width = Dips(275),
            AccessibleName = "Search PC script functions" };
        var entries = new ListBox { Dock = DockStyle.Fill, BackColor = PanelColor, ForeColor = Ink,
            AccessibleName = "Matching functions", DisplayMember = nameof(GameFunctionAtlasEntry.Name), IntegralHeight = false };
        var details = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BackColor = PanelColor,
            ForeColor = Ink, AccessibleName = "Function details" };
        var pane = new SplitContainer { Dock = DockStyle.Top, Width = Dips(430), Height = Dips(335) };
        pane.SplitterDistance = Dips(190);
        pane.Panel1.Controls.Add(entries);
        pane.Panel2.Controls.Add(details);
        Add(scope);
        Add(search);
        Add(pane);
        scope.SelectedIndexChanged += (_, _) => Search();
        search.TextChanged += (_, _) => Search();
        entries.SelectedIndexChanged += (_, _) =>
        {
            details.Text = entries.SelectedItem switch
            {
                GameFunctionAtlasEntry entry => $"{entry.Category} / {entry.Name}\n{entry.Signature}\n{entry.IdText}\n{entry.ScriptReferencesText}\n\n{entry.GizmoRoute}\n\n{entry.Evidence}",
                ScriptFunctionCatalogEntry entry => $"{entry.Name}\n{entry.Signature}\n{entry.IdText}\n{entry.StaticUsageText}\n\n{GameScriptDisassembler.FunctionUsageSummaryStatusText}",
                _ => ""
            };
        };
        Search();
        void Search()
        {
            entries.BeginUpdate();
            entries.Items.Clear();
            string query = search.Text.Trim();
            var matches = scope.SelectedIndex == 0 ? GameFunctionAtlas.Search(query).Cast<object>()
                : GameScriptDisassembler.FunctionCatalogEntries.Where(entry =>
                    entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    entry.Signature.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    entry.IdText.Contains(query, StringComparison.OrdinalIgnoreCase)).Cast<object>();
            entries.Items.AddRange(matches.ToArray());
            if (entries.Items.Count > 0) entries.SelectedIndex = 0;
            entries.EndUpdate();
        }
        void Add(Control control)
        {
            table.Controls.Add(control, 0, table.RowCount++);
            table.SetColumnSpan(control, 2);
        }
    }
}
