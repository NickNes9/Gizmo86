using System.IO.MemoryMappedFiles;

sealed partial class Workspace
{
    Action AddPogoControl(TableLayoutPanel table)
    {
        const int magic = 0x47385034;
        const int commandField = sizeof(int) * 4;
        const int resultField = sizeof(int) * 5;
        const int ownedField = sizeof(int) * 6;
        MemoryMappedViewAccessor? view = null;
        int? mappedPid = null;
        var status = new Label { AutoSize = true, ForeColor = Muted, Margin = new(8, 8, 0, 0) };
        var ownership = new V3CheckBox { Text = string.Empty, AutoSize = true, AutoCheck = false, ThreeState = true,
            ForeColor = Ink, BackColor = PanelColor, FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false, AccessibleName = "PogoStilt ownership" };
        void TogglePogo()
        {
            if (CurrentInventorySessionAvailability != InventorySessionAvailability.Verified ||
                view is null || processId != mappedPid || view.ReadInt32(0) != magic ||
                view.ReadInt32(commandField) != 0) return;
            view.Write(commandField, view.ReadInt32(ownedField) == 0 ? 1 : 2);
            ownership.Enabled = false;
        }
        ownership.Click += (_, _) => TogglePogo();
        var controls = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        controls.Controls.Add(ownership);
        controls.Controls.Add(status);
        AddModdedOwnership(table, "PogoStilt", controls, TogglePogo, "icon_inv_pogostilt.png");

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

            InventorySessionAvailability availability = CurrentInventorySessionAvailability;
            bool ready = availability == InventorySessionAvailability.Verified && view?.ReadInt32(0) == magic;
            bool owned = ready && view!.ReadInt32(ownedField) != 0;
            bool pending = ready && view!.ReadInt32(commandField) != 0;
            bool failed = ready && view!.ReadInt32(resultField) < 0;
            ownership.Enabled = InventorySessionPresentation.CanEdit(availability, ready,
                pending || changingCheats, preparingLaunch);
            ownership.CheckState = !ready ? CheckState.Unchecked : owned ? CheckState.Checked : CheckState.Unchecked;
            ownership.Text = string.Empty;
            ownership.AccessibleDescription = !ready
                ? "Ownership is unknown until a verified Pitfall session and helper channel are available."
                : owned ? "PogoStilt is active. Click to deactivate it." : "PogoStilt is inactive. Click to activate it.";
            string statusDetail = availability != InventorySessionAvailability.Verified
                ? InventorySessionPresentation.UnavailableMessage(availability)
                : !ready ? InventorySessionPresentation.HelperUnavailableMessage(availability)
                : pending ? "Waiting for Pitfall…" : failed ? "Inventory change failed. Load into gameplay and try again."
                : "";
            SetInventoryStatus(status, statusDetail);
        };
    }
}
