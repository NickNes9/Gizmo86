using System.IO.MemoryMappedFiles;

sealed partial class Workspace
{
    const int InfiniteJumpMagic = 0x47384A32;

    Action AddInfiniteJumpControl(TableLayoutPanel table)
    {
        const int enabledField = sizeof(int);
        const int readyField = sizeof(int) * 2;
        const int countField = sizeof(int) * 3;
        MemoryMappedViewAccessor? view = null;
        int? mappedPid = null;
        bool refreshing = false;
        var toggle = new CheckBox
        {
            Text = "Infinite jumps",
            AutoSize = true,
            AutoCheck = false,
            Enabled = false,
            ForeColor = Ink,
            FlatStyle = FlatStyle.Flat, BackColor = PanelColor, UseVisualStyleBackColor = false,
            AccessibleName = "Infinite jumps"
        };
        var status = new Label
        {
            AutoSize = true,
            ForeColor = Muted,
            Margin = new(8, 8, 0, 8)
        };
        var rowContent = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        rowContent.Controls.Add(toggle);
        rowContent.Controls.Add(status);
        int row = table.RowCount++;
        table.Controls.Add(new Label
        {
            Text = "Gameplay",
            ForeColor = Muted,
            AutoSize = true,
            Margin = new(0, 7, 9, 7)
        }, 0, row);
        table.Controls.Add(rowContent, 1, row);

        void Disconnect()
        {
            view?.Dispose();
            view = null;
            mappedPid = null;
        }

        rowContent.Disposed += (_, _) => Disconnect();
        toggle.Click += (_, _) =>
        {
            if (refreshing || view is null || processId != mappedPid ||
                view.ReadInt32(0) != InfiniteJumpMagic || view.ReadInt32(readyField) != 1) return;
            int next = view.ReadInt32(enabledField) == 0 ? 1 : 0;
            view.Write(enabledField, next);
            LogPitfallEvent($"Infinite jumps requested · PID {mappedPid} · {(next == 1 ? "on" : "off")}");
            status.Text = next == 1 ? "On · hold Jump through the fall for an extra jump." : "Off.";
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
                        using var map = MemoryMappedFile.OpenExisting($@"Local\Gizmo86-InfiniteJump-v2-{pid}",
                            MemoryMappedFileRights.ReadWrite);
                        view = map.CreateViewAccessor(0, sizeof(int) * 4, MemoryMappedFileAccess.ReadWrite);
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
                bool ready = view?.ReadInt32(0) == InfiniteJumpMagic && view.ReadInt32(readyField) == 1;
                toggle.Enabled = ready;
                toggle.Checked = ready && view!.ReadInt32(enabledField) != 0;
                status.Text = !ready ? (processId is null ? "Launch Pitfall through Gizmo to check support." : "Hook not ready; unsupported builds stay disabled.") :
                    toggle.Checked ? $"On · extra jumps {view!.ReadInt32(countField)} · hold Jump through the fall." : "Off.";
            }
            finally { refreshing = false; }
        };
    }
}
