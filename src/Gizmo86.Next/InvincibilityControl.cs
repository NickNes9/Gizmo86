using System.IO.MemoryMappedFiles;

sealed partial class Workspace
{
    const int InvincibilityMagic = 0x47384931;

    Action AddInvincibilityControl(TableLayoutPanel table)
    {
        var mode = new ComboBox
        {
            AccessibleName = "Invincibility",
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = Dips(260),
            BackColor = PanelColor,
            ForeColor = Ink,
            Enabled = false
        };
        mode.Items.AddRange(["Off", "Ignore hits", "Take hits without losing health"]);
        mode.SelectedIndex = 0;
        int row = table.RowCount++;
        table.Controls.Add(new Label
        {
            Text = "Invincibility (experimental)",
            ForeColor = Muted,
            AutoSize = true,
            Margin = new(0, 7, 9, 7)
        }, 0, row);
        table.Controls.Add(mode, 1, row);

        int? mappedPid = null;
        MemoryMappedViewAccessor? view = null;
        bool refreshing = false;
        void Disconnect()
        {
            view?.Dispose();
            view = null;
            mappedPid = null;
        }

        mode.Disposed += (_, _) => Disconnect();
        mode.SelectedIndexChanged += (_, _) =>
        {
            if (refreshing || view is null || mappedPid != processId || mode.SelectedIndex < 0) return;
            view.Write(sizeof(int), mode.SelectedIndex);
            LogPitfallEvent($"Invincibility requested · PID {mappedPid} · {mode.SelectedItem}");
            Set("Edit status", mode.SelectedIndex == 0 ? "Invincibility off." : $"Invincibility: {mode.SelectedItem}.");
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
                        using var map = MemoryMappedFile.OpenExisting($@"Local\Gizmo86-Invincibility-v1-{pid}",
                            MemoryMappedFileRights.ReadWrite);
                        view = map.CreateViewAccessor(0, sizeof(int) * 2, MemoryMappedFileAccess.ReadWrite);
                        mappedPid = pid;
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
                    {
                        Disconnect();
                    }
                }
            }

            refreshing = true;
            try
            {
                mode.Enabled = view?.ReadInt32(0) == InvincibilityMagic;
                int selected = mode.Enabled ? view!.ReadInt32(sizeof(int)) : 0;
                mode.SelectedIndex = (uint)selected < (uint)mode.Items.Count ? selected : 0;
            }
            finally { refreshing = false; }
        };
    }
}
