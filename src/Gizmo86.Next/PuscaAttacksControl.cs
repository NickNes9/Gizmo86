using System.IO.MemoryMappedFiles;
using Gizmo86.Core.Gameplay;

sealed partial class Workspace
{
    Action? refreshPuscaAttacks;

    Action AddPuscaAttacksControl(TableLayoutPanel table)
    {
        const int Magic = 0x47385041;
        const int Version = 1;
        const int count = 3; // Native bridge shared-memory ABI is currently fixed at three Pusca slots.
        IReadOnlyList<PuscaAttackDefinition> definitions = PuscaAttackCatalog.Items;
        if (definitions.Count != count)
            throw new InvalidOperationException("Pusca catalog size must match the native inventory bridge slot count.");
        const int CommandBase = 2 * sizeof(int);
        int sequenceBase = (2 + count) * sizeof(int);
        int resultBase = (2 + count * 3) * sizeof(int);
        int ownedBase = (2 + count * 4) * sizeof(int);
        int quickSlotBase = (2 + count * 5) * sizeof(int);
        const int Grant = 1, Remove = 2;
        MemoryMappedViewAccessor? view = null;
        int? attachedPid = null;
        var controls = new List<(CheckBox Owned, Label Status)>();

        for (int index = 0; index < definitions.Count; ++index)
        {
            int itemIndex = index;
            var ownership = new V3CheckBox
            {
                Text = string.Empty,
                AutoSize = true,
                AutoCheck = false,
                ThreeState = true,
                ForeColor = Ink,
                BackColor = PanelColor,
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                AccessibleName = $"{definitions[itemIndex].DisplayName} session ownership"
            };
            var status = new Label { AutoSize = true, ForeColor = Muted, Margin = new(8, 8, 0, 0) };
            var rowControls = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
            rowControls.Controls.AddRange([ownership, status]);
            AddModdedOwnership(table, definitions[itemIndex].DisplayName, rowControls);
            controls.Add((ownership, status));

            ownership.Click += (_, _) =>
            {
                if (CurrentInventorySessionAvailability != InventorySessionAvailability.Verified ||
                    view is null || processId != attachedPid ||
                    view.ReadInt32(0) != Magic || view.ReadInt32(sizeof(int)) != Version) return;
                int commandOffset = CommandBase + itemIndex * sizeof(int);
                if (view.ReadInt32(commandOffset) != 0) return;
                view.Write(commandOffset, 0x7ffffffe);
                int sequenceOffset = sequenceBase + itemIndex * sizeof(int);
                view.Write(sequenceOffset, unchecked(view.ReadInt32(sequenceOffset) + 1));
                view.Write(commandOffset, view.ReadInt32(ownedBase + itemIndex * sizeof(int)) == 1 ? Remove : Grant);
            };
        }

        void Disconnect()
        {
            view?.Dispose();
            view = null;
            attachedPid = null;
        }

        table.Disposed += (_, _) => Disconnect();
        return () =>
        {
            if (processId != attachedPid)
            {
                Disconnect();
                if (processId is int pid)
                {
                    try
                    {
                        using var map = MemoryMappedFile.OpenExisting($@"Local\Gizmo86-PuscaInventory-v1-{pid}",
                            MemoryMappedFileRights.ReadWrite);
                        view = map.CreateViewAccessor(0, (2 + count * 6) * sizeof(int),
                            MemoryMappedFileAccess.ReadWrite);
                        attachedPid = pid;
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
                    {
                        // Retry after the helper creates the channel.
                    }
                }
            }

            InventorySessionAvailability availability = CurrentInventorySessionAvailability;
            bool ready = availability == InventorySessionAvailability.Verified &&
                view?.ReadInt32(0) == Magic && view.ReadInt32(sizeof(int)) == Version;
            for (int index = 0; index < controls.Count; ++index)
            {
                var (ownership, status) = controls[index];
                int offset = index * sizeof(int);
                bool owned = ready && view!.ReadInt32(ownedBase + offset) == 1;
                bool pending = ready && view!.ReadInt32(CommandBase + offset) != 0;
                int quickSlot = owned ? view!.ReadInt32(quickSlotBase + offset) : -1;
                int result = ready ? view!.ReadInt32(resultBase + offset) : 0;
                ownership.CheckState = !ready ? CheckState.Unchecked : owned ? CheckState.Checked : CheckState.Unchecked;
                ownership.Text = string.Empty;
                ownership.AccessibleDescription = !ready
                    ? "Ownership is unknown until a verified Pitfall session and helper channel are available."
                    : owned ? $"{definitions[index].DisplayName} is owned. Activate to remove it."
                    : $"{definitions[index].DisplayName} is not owned. Activate to add it.";
                ownership.Enabled = InventorySessionPresentation.CanEdit(availability, ready,
                    pending || changingCheats, preparingLaunch);
                string statusDetail = availability != InventorySessionAvailability.Verified
                    ? InventorySessionPresentation.UnavailableMessage(availability)
                    : !ready ? InventorySessionPresentation.HelperUnavailableMessage(availability) :
                    pending ? "Waiting for Pitfall…" : result == 6 ? "Action failed · see helper log" :
                    !owned ? definitions[index].UseText + " · not owned" :
                    quickSlot >= 0 ? $"Wheel slot {quickSlot + 1} · select and use Pitfall’s normal aim/throw controls" :
                    quickSlot == -1 ? "Owned · assign a slot in Pitfall’s item chooser" : "Owned · waiting for gameplay";
                SetInventoryStatus(status, statusDetail);
            }
        };

    }
}
