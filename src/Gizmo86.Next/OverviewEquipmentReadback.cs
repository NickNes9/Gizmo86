using System.IO.MemoryMappedFiles;
using Gizmo86.Core.Gameplay;

internal sealed record OverviewEquipmentItem(string Id, string Name, string? IconResource);

internal static class OverviewEquipmentReadback
{
    const int SlotCount = 4;
    const int PogoMagic = 0x47385034;
    const int CrystalMagic = 0x47384349;
    const int CrystalVersion = 2;
    const int PuscaMagic = 0x47385041;
    const int PuscaVersion = 1;

    public static IReadOnlyDictionary<int, OverviewEquipmentItem> Read(int pid)
    {
        var found = new Dictionary<int, OverviewEquipmentItem>();
        var ambiguous = new HashSet<int>();

        void Add(int slot, OverviewEquipmentItem item)
        {
            if (slot < 0 || slot >= SlotCount || ambiguous.Contains(slot)) return;
            if (!found.TryAdd(slot, item))
            {
                found.Remove(slot);
                ambiguous.Add(slot);
            }
        }

        ReadPogo(pid, Add);
        ReadCrystal(pid, Add);
        ReadPusca(pid, Add);
        return found;
    }

    static void ReadPogo(int pid, Action<int, OverviewEquipmentItem> add)
    {
        try
        {
            using var map = MemoryMappedFile.OpenExisting($@"Local\Gizmo86-Pogo-v4-{pid}", MemoryMappedFileRights.Read);
            using var view = map.CreateViewAccessor(0, sizeof(int) * 8, MemoryMappedFileAccess.Read);
            if (view.ReadInt32(0) != PogoMagic || view.ReadInt32(sizeof(int) * 6) != 1) return;
            add(view.ReadInt32(sizeof(int) * 7), new("pogostilt", "PogoStilt", null));
        }
        catch (Exception error) when (IsUnavailable(error)) { }
    }

    static void ReadCrystal(int pid, Action<int, OverviewEquipmentItem> add)
    {
        try
        {
            using var map = MemoryMappedFile.OpenExisting($@"Local\Gizmo86-CrystalInventory-v2-{pid}", MemoryMappedFileRights.Read);
            using var view = map.CreateViewAccessor(0, sizeof(int) * 13, MemoryMappedFileAccess.Read);
            if (view.ReadInt32(0) != CrystalMagic || view.ReadInt32(sizeof(int)) != CrystalVersion ||
                view.ReadInt32(sizeof(int) * 7) != 1) return;
            add(view.ReadInt32(sizeof(int) * 10), new("magic-crystal", "Magic Crystal", "Gizmo86.Inventory.MagicCrystal"));
        }
        catch (Exception error) when (IsUnavailable(error)) { }
    }

    static void ReadPusca(int pid, Action<int, OverviewEquipmentItem> add)
    {
        const int count = 3;
        const int ownedBase = (2 + count * 4) * sizeof(int);
        const int quickSlotBase = (2 + count * 5) * sizeof(int);
        try
        {
            using var map = MemoryMappedFile.OpenExisting($@"Local\Gizmo86-PuscaInventory-v1-{pid}", MemoryMappedFileRights.Read);
            using var view = map.CreateViewAccessor(0, (2 + count * 6) * sizeof(int), MemoryMappedFileAccess.Read);
            if (view.ReadInt32(0) != PuscaMagic || view.ReadInt32(sizeof(int)) != PuscaVersion) return;
            foreach (var attack in PuscaAttackCatalog.Items)
            {
                int offset = attack.Slot * sizeof(int);
                if (attack.Slot < 0 || attack.Slot >= count || view.ReadInt32(ownedBase + offset) != 1) continue;
                add(view.ReadInt32(quickSlotBase + offset), new(attack.Id, attack.DisplayName, null));
            }
        }
        catch (Exception error) when (IsUnavailable(error)) { }
    }

    static bool IsUnavailable(Exception error) => error is IOException or UnauthorizedAccessException or ArgumentException;
}
