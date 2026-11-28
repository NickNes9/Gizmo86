using System.IO.MemoryMappedFiles;

sealed partial class Workspace
{
    Action? refreshMagicCrystal;

    Action AddMagicCrystalControl(TableLayoutPanel table)
    {
        const int Magic = 0x47384349;
        const int Version = 2;
        const int Command = 2 * sizeof(int);
        const int Status = 5 * sizeof(int);
        const int Result = 6 * sizeof(int);
        const int ThrowResult = 12 * sizeof(int);
        const int ThrowSequence = 9 * sizeof(int);
        const int CompletedThrowSequence = 11 * sizeof(int);
        const int Sequence = 3 * sizeof(int);
        const int Completed = 4 * sizeof(int);
        const int Owned = 7 * sizeof(int);
        const int Equipped = 8 * sizeof(int);
        const int QuickSlot = 10 * sizeof(int);
        const int Grant = 1, Remove = 2;
        MemoryMappedViewAccessor? view = null;
        int? attachedPid = null;

        var icon = new PictureBox { Width = Dips(30), Height = Dips(30), SizeMode = PictureBoxSizeMode.Zoom,
            AccessibleName = "Magic Crystal icon" };
        using (Stream? data = typeof(Workspace).Assembly.GetManifestResourceStream("Gizmo86.Inventory.MagicCrystal"))
        {
            if (data is not null)
            {
                using var decoded = new Bitmap(data);
                icon.Image = new Bitmap(decoded);
            }
        }

        unsafe void Send(int command)
        {
            if (view is null || processId != attachedPid || view.ReadInt32(0) != Magic || view.ReadInt32(sizeof(int)) != Version) return;
            byte* memory = null;
            view.SafeMemoryMappedViewHandle.AcquirePointer(ref memory);
            try
            {
                int* fields = (int*)(memory + view.PointerOffset);
                ref int slot = ref fields[Command / sizeof(int)];
                if (Interlocked.CompareExchange(ref slot, 0x7ffffffe, 0) != 0) return;
                fields[Sequence / sizeof(int)] = unchecked(fields[Sequence / sizeof(int)] + 1);
                Volatile.Write(ref slot, command);
            }
            finally { view.SafeMemoryMappedViewHandle.ReleasePointer(); }
        }

        var ownership = new CheckBox { Text = "Owned", AutoSize = true, AutoCheck = false, ThreeState = true,
            ForeColor = Ink, AccessibleName = "Magic Crystal ownership" };
        ownership.Click += (_, _) =>
        {
            if (view is null) return;
            Send(view.ReadInt32(Owned) == 1 ? Remove : Grant);
            refreshMagicCrystal?.Invoke();
        };
        var status = new Label { AutoSize = true, ForeColor = Muted, Margin = new(8, 8, 0, 0) };
        var controls = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        controls.Controls.AddRange([icon, ownership, status]);
        int row = table.RowCount++;
        table.Controls.Add(new Label { Text = "Magic Crystal", ForeColor = Muted, AutoSize = true,
            Margin = new(0, 7, 9, 7) }, 0, row);
        table.Controls.Add(controls, 1, row);
        controls.Disposed += (_, _) =>
        {
            view?.Dispose();
            icon.Image?.Dispose();
        };

        return () =>
        {
            if (processId != attachedPid)
            {
                view?.Dispose();
                view = null;
                attachedPid = null;
                if (processId is int pid)
                {
                    try
                    {
                        using var map = MemoryMappedFile.OpenExisting($@"Local\Gizmo86-CrystalInventory-v2-{pid}",
                            MemoryMappedFileRights.ReadWrite);
                        view = map.CreateViewAccessor(0, sizeof(int) * 13);
                        attachedPid = pid;
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
                    {
                        // The map can appear after process launch. Retry on refresh.
                    }
                }
            }

            bool ready = view?.ReadInt32(0) == Magic && view.ReadInt32(sizeof(int)) == Version;
            bool pending = ready && view!.ReadInt32(Sequence) != view.ReadInt32(Completed);
            bool owned = ready && view!.ReadInt32(Owned) == 1;
            bool equipped = owned && view!.ReadInt32(Equipped) == 1;
            int quickSlot = owned ? view!.ReadInt32(QuickSlot) : -1;
            ownership.CheckState = !ready ? CheckState.Indeterminate : owned ? CheckState.Checked : CheckState.Unchecked;
            ownership.Enabled = ready && !pending;
            int flight = ready ? view!.ReadInt32(Status) : 0;
            int commandResult = ready ? view!.ReadInt32(Result) : 0;
            int throwResult = ready ? view!.ReadInt32(ThrowResult) : 0;
            bool aimPending = owned && view!.ReadInt32(ThrowSequence) != view.ReadInt32(CompletedThrowSequence);
            status.Text = !ready ? processId is null ? "Launch Pitfall" : "Waiting for Pitfall helper…" :
                pending ? "Waiting for Pitfall…" :
                aimPending ? "Aiming · waiting for Pitfall to release the projectile" :
                flight == 3 ? "In flight" :
                throwResult == 6 ? "Projectile unavailable" : throwResult == 7 ? "Crystal timed out" :
                commandResult == 6 ? "Action failed · see helper log" :
                equipped ? "Selected · aim and throw with Pitfall's item controls" :
                owned && quickSlot >= 0 ? $"Assigned to wheel slot {quickSlot + 1}" :
                owned && quickSlot == -1 ? "Owned · open Pitfall's item selector to assign a wheel slot" :
                owned ? "Owned · waiting for gameplay state" : "Not owned";
        };
    }
}
