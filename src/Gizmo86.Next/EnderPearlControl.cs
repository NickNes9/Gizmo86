using System.IO.MemoryMappedFiles;

sealed partial class Workspace
{
    const int EnderPearlMagic = 0x47384531;

    Action AddEnderPearlControl(TableLayoutPanel table)
    {
        var enabled = new V3CheckBox
        {
            Text = "Teleport (Harry moves to where his TNT lands)",
            AccessibleName = "Teleport: move Harry to the point where his TNT hits",
            AutoSize = true,
            ForeColor = Ink,
            BackColor = PanelColor,
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            Enabled = false,
            Margin = new Padding(0, 6, 4, 6)
        };
        int row = table.RowCount++;
        table.Controls.Add(new Label
        {
            Text = "Projectile mode",
            ForeColor = Muted,
            AutoSize = true,
            Margin = new Padding(0, 7, 9, 7)
        }, 0, row);
        table.Controls.Add(enabled, 1, row);

        int? mappedPid = null;
        MemoryMappedViewAccessor? view = null;
        bool refreshing = false;
        void Disconnect()
        {
            view?.Dispose();
            view = null;
            mappedPid = null;
        }

        enabled.Disposed += (_, _) => Disconnect();
        enabled.CheckedChanged += (_, _) =>
        {
            if (refreshing || view is null || mappedPid != processId) return;
            view.Write(sizeof(int), enabled.Checked ? 1 : 0);
            LogPitfallEvent($"Teleport requested · PID {mappedPid} · {(enabled.Checked ? "on" : "off")}");
            Set("Edit status", enabled.Checked
                ? "Teleport on: Harry moves to the first impact point of his TNT."
                : "Teleport off.");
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
                        using var map = MemoryMappedFile.OpenExisting($@"Local\Gizmo86-Teleport-v1-{pid}",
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
                enabled.Enabled = view?.ReadInt32(0) == EnderPearlMagic;
                enabled.Checked = enabled.Enabled && view!.ReadInt32(sizeof(int)) != 0;
            }
            finally { refreshing = false; }
        };
    }
}
