using System.IO.MemoryMappedFiles;

sealed partial class Workspace
{
    Action AddInfiniteOxygenControl(TableLayoutPanel table)
    {
        const int magic = 0x47384231;
        MemoryMappedViewAccessor? view = null;
        int? mappedPid = null;
        var toggle = new V3CheckBox
        {
            Text = "Infinite oxygen",
            AutoSize = false,
            Height = Dips(34), Dock = DockStyle.Top, Margin = new(0, Dips(4), 0, Dips(4)),
            AutoCheck = false, Enabled = false, ForeColor = Ink, BackColor = PanelColor,
            AccessibleName = "Infinite oxygen"
        };
        int row = table.RowCount++;
        table.Controls.Add(toggle, 0, row);
        table.SetColumnSpan(toggle, 2);

        void Disconnect()
        {
            view?.Dispose();
            view = null;
            mappedPid = null;
        }
        toggle.Disposed += (_, _) => Disconnect();
        toggle.Click += (_, _) =>
        {
            if (view is null || processId != mappedPid || view.ReadInt32(0) != magic) return;
            view.Write(sizeof(int), view.ReadInt32(sizeof(int)) == 0 ? 1 : 0);
        };

        return () =>
        {
            if (processId != mappedPid)
            {
                Disconnect();
                if (processId is int pid)
                {
                    try
                    {
                        using var map = MemoryMappedFile.OpenExisting($@"Local\Gizmo86-Breath-v1-{pid}",
                            MemoryMappedFileRights.ReadWrite);
                        view = map.CreateViewAccessor(0, sizeof(int) * 3, MemoryMappedFileAccess.ReadWrite);
                        mappedPid = pid;
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
                    {
                        Disconnect();
                    }
                }
            }
            bool connected = view is not null && view.ReadInt32(0) == magic;
            toggle.Enabled = connected;
            toggle.Checked = connected && view!.ReadInt32(sizeof(int)) != 0;
            int status = connected ? view!.ReadInt32(sizeof(int) * 2) : 0;
            string description = !connected ? "Game helper not connected." :
                toggle.Checked && status == 2 ? "Breath flag suppression observed. Check actual depletion in water." :
                toggle.Checked && status == 3 ? "Waiting for the game to set the breath flag." :
                toggle.Checked ? "Waiting for the game's breath state." :
                "Suppress the game's breath-depletion flag. Live behavior is experimental.";
            toggle.Text = toggle.Checked && status is 0 or 3 ? "Infinite oxygen · waiting" : "Infinite oxygen";
            toggle.AccessibleDescription = description;
            launchToolTip.SetToolTip(toggle, description);
        };
    }
}
