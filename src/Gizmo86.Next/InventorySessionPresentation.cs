internal enum InventorySessionAvailability
{
    Checking,
    Offline,
    Unknown,
    Verified
}

/// <summary>Consistent display and edit gating for inventory values tied to a live Pitfall session.</summary>
internal static class InventorySessionPresentation
{
    public static InventorySessionAvailability ForSelectedInstall(
        InventorySessionAvailability availability, string? verifiedPath, string selectedPath) =>
        availability == InventorySessionAvailability.Verified &&
        !string.Equals(verifiedPath, selectedPath, StringComparison.OrdinalIgnoreCase)
            ? InventorySessionAvailability.Unknown : availability;

    public static string OwnershipText(InventorySessionAvailability availability, bool? owned) =>
        availability != InventorySessionAvailability.Verified ? "Unknown" :
        owned switch { true => "Owned", false => "Not owned", null => "Unknown" };

    public static bool CanEdit(InventorySessionAvailability availability,
        bool ownershipReadbackAvailable, bool busy, bool preparingLaunch) =>
        availability == InventorySessionAvailability.Verified && ownershipReadbackAvailable && !busy && !preparingLaunch;

    public static bool? AbilityState(InventorySessionAvailability availability, bool readSucceeded,
        IReadOnlyDictionary<string, bool?>? moves, string moveId) =>
        availability == InventorySessionAvailability.Verified && readSucceeded && moves is not null &&
        moves.TryGetValue(moveId, out bool? unlocked) ? unlocked : null;

    public static string AbilityText(bool? unlocked) => unlocked switch
    {
        true => "Unlocked",
        false => "Locked",
        _ => "Unknown"
    };

    public static string UnavailableMessage(InventorySessionAvailability availability) => availability switch
    {
        InventorySessionAvailability.Offline => "Pitfall is not running from the selected game folder. Launch it to read or edit inventory.",
        InventorySessionAvailability.Checking => "Checking whether the Pitfall session matches the selected game folder…",
        InventorySessionAvailability.Unknown => "Unknown · the running Pitfall session could not be matched to the selected install; inventory edits are disabled.",
        _ => string.Empty
    };

    public static string HelperUnavailableMessage(InventorySessionAvailability availability) =>
        availability == InventorySessionAvailability.Verified
            ? "Waiting for the Gizmo helper inventory channel…"
            : UnavailableMessage(availability);
}
