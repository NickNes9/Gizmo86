using System.IO.MemoryMappedFiles;

sealed partial class Workspace
{
    Action AddPogoControl(TableLayoutPanel table)
    {
        const int magic = 0x47385034;
        const int statusField = sizeof(int) * 2;
        const int tierField = sizeof(int) * 3;
        const int commandField = sizeof(int) * 4;
        const int resultField = sizeof(int) * 5;
        const int ownedField = sizeof(int) * 6;
        const int quickSlotField = sizeof(int) * 7;
        MemoryMappedViewAccessor? view = null;
        int? mappedPid = null;
        var status = new Label { AutoSize = true, ForeColor = Muted, Margin = new(8, 8, 0, 0) };
        var ownership = new CheckBox { Text = "Owned", AutoSize = true, AutoCheck = false, ThreeState = true,
            ForeColor = Ink, AccessibleName = "PogoStilt ownership" };
        ownership.Click += (_, _) =>
        {
            if (view is null || processId != mappedPid || view.ReadInt32(0) != magic ||
                view.ReadInt32(commandField) != 0) return;
            view.Write(commandField, view.ReadInt32(ownedField) == 0 ? 1 : 2);
            ownership.Enabled = false;
        };
        var controls = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        controls.Controls.Add(ownership);
        controls.Controls.Add(status);
        int row = table.RowCount++;
        table.Controls.Add(new Label
        {
            Text = "PogoStilt",
            ForeColor = Muted,
            AutoSize = true,
            Margin = new(0, 7, 9, 7)
        }, 0, row);
        table.Controls.Add(controls, 1, row);

        void Disconnect()
        {
            view?.Dispose();
            view = null;
            mappedPid = null;
        }

        controls.Disposed += (_, _) => Disconnect();
        return () =>
        {
            if (processId != mappedPid)
            {
                Disconnect();
                if (processId is int pid)
                {
                    try
                    {
                        using var map = MemoryMappedFile.OpenExisting($@"Local\Gizmo86-Pogo-v4-{pid}",
                            MemoryMappedFileRights.ReadWrite);
                        view = map.CreateViewAccessor(0, sizeof(int) * 8, MemoryMappedFileAccess.ReadWrite);
                        mappedPid = pid;
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
                    {
                        Disconnect();
                    }
                }
            }

            bool ready = view?.ReadInt32(0) == magic;
            bool owned = ready && view!.ReadInt32(ownedField) != 0;
            bool pending = ready && view!.ReadInt32(commandField) != 0;
            bool failed = ready && view!.ReadInt32(resultField) < 0;
            int state = ready ? view!.ReadInt32(statusField) : -1;
            int tier = ready ? view!.ReadInt32(tierField) : 0;
            int quickSlot = owned ? view!.ReadInt32(quickSlotField) : -1;
            ownership.Enabled = ready && !pending;
            ownership.CheckState = !ready ? CheckState.Indeterminate : owned ? CheckState.Checked : CheckState.Unchecked;
            status.Text = pending ? "Waiting for Pitfall…" : failed ? "Inventory change failed. Load into gameplay and try again." : state switch
            {
                -1 => "Launch Pitfall with the current Gizmo game helper.",
                1 => "Stand on the ground to mount.",
                2 => $"Boost {tier}/4. Tap Jump as the stilt compresses.",
                3 => "PogoStilt needs Harry’s stock rig and both matching bounce animations.",
                4 => owned ? "Dismounted. Select the stilt again to mount." : "Not owned.",
                _ => !owned ? "Not owned." : quickSlot >= 0
                    ? $"Assigned to wheel slot {quickSlot + 1}. Select it with Pitfall’s item controls."
                    : quickSlot == -1
                        ? "Owned · open Pitfall’s item selector to assign a wheel slot."
                        : "Owned · waiting for gameplay state."
            };
        };
    }
}
