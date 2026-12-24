using System.Globalization;
using System.Text;

namespace Gizmo86.Core.Control;

public sealed record GizmoInventoryItem(string Id, string Name, uint Hash, int TableIndex);
public sealed record GizmoInventoryResult(string Status, uint Hash, bool Owned, int QuickSlotMask,
    bool? ItemSelectorUnlocked = null);

/// <summary>One-shot requests for the fingerprinted PC helper; item hashes are not memory addresses.</summary>
public static class GizmoInventoryProtocol
{
    public const string Header = "GIZMO86ITEM1";
    public static IReadOnlyList<GizmoInventoryItem> Items { get; } = Array.AsReadOnly(new[]
    {
        new GizmoInventoryItem("canteen", "Canteen", 0xE51C8F72, 7),
        new GizmoInventoryItem("sling", "Sling", 0x915AA574, 0),
        new GizmoInventoryItem("torch", "Torch", 0x04ADF9C7, 1),
        new GizmoInventoryItem("shield", "Shield", 0xEE6B156E, 4),
        new GizmoInventoryItem("gas-mask", "Gas Mask", 0xCFC909C3, 6),
        new GizmoInventoryItem("raft", "Raft", 0xFB3D82AC, 5),
        new GizmoInventoryItem("pickaxes", "Pickaxes", 0xC024157C, 2),
        new GizmoInventoryItem("tnt", "TNT", 0x9608A818, 3),
        new GizmoInventoryItem("stink-bomb", "Stink Bomb", 0x55A51DAB, 8),
    });

    public static GizmoInventoryItem? FindItem(string id) => Items.FirstOrDefault(item =>
        string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));

    public static byte[] EncodeRequest(Guid id, long processCreationFileTime, long expiryFileTime,
        string itemId, bool grant)
    {
        GizmoInventoryItem item = FindItem(itemId) ?? throw new ArgumentException("Unknown PC inventory item.", nameof(itemId));
        return EncodeFrame(id, processCreationFileTime, expiryFileTime, grant ? 'A' : 'R', item.Hash);
    }

    public static byte[] EncodeSelectorRequest(Guid id, long processCreationFileTime, long expiryFileTime,
        bool unlockImmediately) => EncodeFrame(id, processCreationFileTime, expiryFileTime,
            unlockImmediately ? 'U' : 'P', 0);

    public static bool ConfirmsOwnership(GizmoInventoryResult result, bool requestedOwned) =>
        result.Status == "APPLIED" && result.Owned == requestedOwned;

    private static byte[] EncodeFrame(Guid id, long processCreationFileTime, long expiryFileTime,
        char operation, uint hash)
    {
        if (processCreationFileTime <= 0 || expiryFileTime <= processCreationFileTime)
            throw new ArgumentOutOfRangeException(nameof(expiryFileTime));
        return Encoding.ASCII.GetBytes($"{Header}\n{id:N}\n{processCreationFileTime:X16}\n{expiryFileTime:X16}\n{operation}\n{hash:X8}\n");
    }

    public static bool TryDecodeResult(string text, Guid id, uint expectedHash, out GizmoInventoryResult? result)
    {
        result = null;
        string[] lines = text.Split('\n');
        if (lines.Length != 8 || lines[7].Length != 0 || lines[0] != Header ||
            !Guid.TryParseExact(lines[1], "N", out Guid actualId) || actualId != id ||
            lines[2] is not ("APPLIED" or "OWNED_NO_SLOT" or "STINK_CHEAT_REQUIRED" or "REJECTED" or "EXPIRED" or "VERIFY_FAILED") ||
            lines[3].Length != 8 || !uint.TryParse(lines[3], NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture, out uint hash) || hash != expectedHash ||
            lines[4] is not ("0" or "1") || lines[5].Length != 1 ||
            !int.TryParse(lines[5], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int mask) || mask > 15 ||
            lines[6] != "END") return false;
        result = new(lines[2], hash, lines[4] == "1", mask,
            expectedHash == 0 ? lines[4] == "1" : null);
        return true;
    }
}
