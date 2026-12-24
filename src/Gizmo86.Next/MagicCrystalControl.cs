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

        unsafe void Send(int command)
        {
            if (CurrentInventorySessionAvailability != InventorySessionAvailability.Verified ||
                view is null || processId != attachedPid || view.ReadInt32(0) != Magic ||
                view.ReadInt32(sizeof(int)) != Version) return;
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

        var ownership = new V3CheckBox { Text = string.Empty, AutoSize = true, AutoCheck = false, ThreeState = true,
            ForeColor = Ink, BackColor = PanelColor, FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false, AccessibleName = "Magic Crystal ownership" };
        ownership.Click += (_, _) =>
        {
            if (CurrentInventorySessionAvailability != InventorySessionAvailability.Verified || view is null) return;
            Send(view.ReadInt32(Owned) == 1 ? Remove : Grant);
            refreshMagicCrystal?.Invoke();
        };
        var status = new Label { AutoSize = true, ForeColor = Muted, Margin = new(8, 8, 0, 0) };
        var controls = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        controls.Controls.AddRange([ownership, status]);
        AddModdedOwnership(table, "Magic Crystal", controls);
        controls.Disposed += (_, _) => view?.Dispose();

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

            InventorySessionAvailability availability = CurrentInventorySessionAvailability;
            bool ready = availability == InventorySessionAvailability.Verified &&
                view?.ReadInt32(0) == Magic && view.ReadInt32(sizeof(int)) == Version;
            bool pending = ready && view!.ReadInt32(Sequence) != view.ReadInt32(Completed);
            bool owned = ready && view!.ReadInt32(Owned) == 1;
            bool equipped = owned && view!.ReadInt32(Equipped) == 1;
            int quickSlot = owned ? view!.ReadInt32(QuickSlot) : -1;
            ownership.CheckState = !ready ? CheckState.Unchecked : owned ? CheckState.Checked : CheckState.Unchecked;
            ownership.Text = string.Empty;
            ownership.AccessibleDescription = !ready
                ? "Ownership is unknown until a verified Pitfall session and helper channel are available."
                : owned ? "Magic Crystal is owned. Activate to remove it." : "Magic Crystal is not owned. Activate to add it.";
            ownership.Enabled = InventorySessionPresentation.CanEdit(availability, ready, pending || changingCheats, preparingLaunch);
            int flight = ready ? view!.ReadInt32(Status) : 0;
            int commandResult = ready ? view!.ReadInt32(Result) : 0;
            int throwResult = ready ? view!.ReadInt32(ThrowResult) : 0;
            bool aimPending = owned && view!.ReadInt32(ThrowSequence) != view.ReadInt32(CompletedThrowSequence);
            string statusDetail = availability != InventorySessionAvailability.Verified
                ? InventorySessionPresentation.UnavailableMessage(availability)
                : !ready ? InventorySessionPresentation.HelperUnavailableMessage(availability) :
                pending ? "Waiting for Pitfall…" :
                aimPending ? "Aiming · waiting for Pitfall to release the projectile" :
                flight == 3 ? "In flight" :
                throwResult == 6 ? "Projectile unavailable" : throwResult == 7 ? "Crystal timed out" :
                commandResult == 6 ? "Action failed · see helper log" :
                equipped ? "Selected · aim and throw with Pitfall's item controls" :
                owned && quickSlot >= 0 ? $"Assigned to wheel slot {quickSlot + 1}" :
                owned && quickSlot == -1 ? "Owned · open Pitfall's item selector to assign a wheel slot" :
                owned ? "Owned · waiting for gameplay state" : "Not owned";
            SetInventoryStatus(status, statusDetail);
        };
    }
}
