namespace Gizmo86.Desktop.ViewModels;

/// <summary>A sourced, read-only summary of a PC script-VM function candidate.</summary>
public sealed record GameFunctionAtlasEntry(
    string Category,
    string Name,
    string Signature,
    string TableFunction,
    int? ScriptReferences,
    string GizmoRoute,
    string Evidence)
{
    public string IdText => $"Table/function {TableFunction}";
    public string ScriptReferencesText => ScriptReferences is int count
        ? $"{count:N0} script entries"
        : "reference count not aggregated";

    public string SearchText => string.Join(' ', Category, Name, Signature, TableFunction, GizmoRoute, Evidence);
}

/// <summary>
/// Curated high-value entries from the schema-19 PC function table and full-corpus audit.
/// This deliberately contains no invocation mechanism: table/function IDs are VM metadata,
/// not native addresses or a callable ABI.
/// </summary>
public static class GameFunctionAtlas
{
    public static IReadOnlyList<GameFunctionAtlasEntry> Entries { get; } = Array.AsReadOnly<GameFunctionAtlasEntry>(
    [
        new("Inventory", "HarryAddInventoryItem", "(resource)", "6 / 88", 13,
            "Gizmo has a separate guarded live add route; user-confirmed item grants work.",
            "Script call is used by reward flows. It is not the native entry point used by Gizmo."),
        new("Inventory", "HarryRemoveInventoryItem", "(resource)", "6 / 89", 5,
            "Gizmo has a separate guarded live remove route; user-confirmed removal works.",
            "Removal can leave the item wheel visible when the final item is gone; that HUD path is tracked separately."),
        new("Inventory", "HarryQueueInventoryItem", "(string)", "6 / 69", 24,
            "No direct Gizmo VM-call route.",
            "The generated caller index reports empty, none, items, pickaxe, raft, and sling. These per-call labels are provisional because their annotated lookup source is missing; they are queue-label candidates, not proof of ownership or equipment."),
        new("Inventory", "HarrySetQuickItem", "(int, resource)", "6 / 284", 5,
            "No direct Gizmo VM-call route.",
            "Quick-slot selection is distinct from inventory ownership and item-selector unlocking."),
        new("Abilities", "HarryAddHeroic", "(resource)", "6 / 275", 9,
            "Gizmo edits named ability flags; Rising Strike and Smash Strike were user-confirmed.",
            "The script function is not called by Gizmo; other move flags still need individual runtime checks."),
        new("Abilities", "HarryRemoveHeroic", "(resource)", "6 / 276", 5,
            "Gizmo edits named ability flags; this script function is not called directly.",
            "Keep ability ownership separate from idol spending and the regular action-block bitfield."),
        new("Abilities", "HarryBlockAction", "(string)", "6 / 332", 7,
            "Research only; no safe native call route.",
            "The generated caller index reports items, look, strike, superrun, crouch, and sneak in several scripts, but these per-call labels are provisional because their annotated lookup source is missing. They are not callable addresses."),
        new("Abilities", "HarryUnBlockAction", "(string)", "6 / 333", 10,
            "Research only; no safe native call route.",
            "The generated caller index reports item and action labels in level-transition scripts, but these per-call labels are provisional because their annotated lookup source is missing. They do not establish unlock criteria or a safe external call."),
        new("Abilities", "HarryTogglePowerGloves", "(int)", "6 / 363", 9,
            "Gizmo has a separate Power Gloves flag; live acceptance remains pending.",
            "The generated caller index reports 1 in a02-scene_74_turnongloves and 0 in a02-scene_74_startscript and a62-turn_off_powergloves. These labels are provisional because their annotated lookup source is missing; names alone would not prove polarity or a safe external call route."),
        new("Health", "SetHarryCurHealth", "(int)", "6 / 314", 14,
            "Gizmo's current-health edit is visible immediately in user testing.",
            "The VM function's callers include more than damage events; it cannot be used as a death counter."),
        new("Health", "HarrySetMaxLife", "(int)", "6 / 316", 2,
            "Max-health memory editing exists; the max-health HUD refresh/layout remains unresolved.",
            "The decoded a03 script pairs this with SetHarryCurHealth; that is a research lead, not a safe external call."),
        new("Health", "SetHarrySafeFromMe", "(resource, int) / (int)", "7 / 95-96", 30,
            "Research only; no named live Gizmo action.",
            "Script use suggests a protection setting, but the overloads and target scope must be resolved before exposing it."),
        new("Currency", "SetHarryIdolCount", "(int)", "6 / 340", 0,
            "Gizmo can edit and read the live count; Pitfall's HUD does not refresh immediately after a direct edit.",
            "The function exists in the VM catalog but has no decoded script callers in the PC corpus."),
        new("Currency", "IncHarryIdolCount", "()", "6 / 371", 1,
            "Gizmo observes idol changes; direct edits and game HUD refresh are separate concerns.",
            "The single decoded caller is the treasure pickup flow; this is not a safe external-call ABI."),
        new("Movement", "SetGameSpeed", "(float)", "6 / 349", 3,
            "Gizmo's speed control is separate from this VM function; 4× was user-confirmed.",
            "Values above the user's observed safe range can invert movement; this function is not called by Gizmo."),
        new("Level", "GetCurLevel", "() → resource", "2 / 34", 13,
            "Gizmo has separate read-only CurrentLevel telemetry.",
            "A script getter does not establish a safe way to load, redirect, or set a level from Gizmo."),
        new("Level", "LoadLevel", "(resource)", "6 / 91", 129,
            "Research only; no direct level-load action in Gizmo.",
            "Callers are level-flow scripts; requirements include resource and transition context."),
        new("Map", "SetMapIconState", "(string, int)", "6 / 155", 136,
            "Research only; no direct map-state write route.",
            "The generated caller index reports level-qualified marker keys (for example a01.harry, a202.sling, b15.gasmask) with 0/1 values. These per-call labels are provisional because their annotated lookup source is missing; they do not prove persistent semantics."),
        new("Map", "SetMapConnectionState", "(string, int)", "6 / 359", 50,
            "Research only; no direct map-state write route.",
            "The generated caller index reports connection keys such as A_a01-a100 and S_s58-s58a with state 1. These per-call labels are provisional because their annotated lookup source is missing; save persistence and a direct Gizmo write route remain unknown."),
        new("Hints", "QueueDialogHint", "(string) / (string, float)", "6 / 352, 368", 263,
            "Gizmo can display a custom message; matching the native prompt look remains unfinished.",
            "This is a candidate source path for native-style hints; runtime invocation is not established."),
        new("Hints", "DismissDialogHint", "(string) / (string, float)", "6 / 353, 369", 124,
            "Research only; no direct Gizmo route.",
            "Dismissal behavior and the lifetime key should be traced with a harmless hint."),
        new("Camera", "SetCameraPos", "(vector)", "6 / 183", 4,
            "No Gizmo camera-position write route.",
            "Script callers are camera-specific; they do not establish a general free-camera loop."),
        new("Camera", "CameraGetCurrentPosition", "() → vector", "6 / 262", 2,
            "No verified live camera-position reader in Gizmo.",
            "A script can query this value; an external native route and camera-object lifetime are still unknown."),
        new("Camera", "CameraTransitionToLookAround", "(float, resource)", "6 / 197", 0,
            "Research only; not a safe escape for the stuck Look mode.",
            "It exists in the function table but has no decoded PC script callers."),
        new("Actors", "FindInstance", "(resource) → pointer", "6 / 120", 0,
            "Research only; no direct Gizmo instance lookup.",
            "No decoded PC scripts reference it. The VM metadata does not establish an actor constructor or a safe external call."),
        new("Actors", "SetInstanceFlags", "(resource, int, int, int)", "2 / 24", 436,
            "Research only; a high-use instance-state lead, with no direct Gizmo action.",
            "2,086 static calls include b15_breakable_pillar_collision_on/off. The script reader resolves their inputs as (resource, 1, 1, 1) and (resource, 1, 0, 1); the changing field is a collision-script lead, not a proven flag meaning or safe external call."),
        new("Actors", "GetInstancePos", "(resource) → vector", "2 / 16", 11,
            "Research only; Gizmo reads Harry XYZ but has no general instance-position reader.",
            "Eleven decoded scripts query existing instance positions. This is read evidence, not a generic transform or spawn route."),
        new("Actors", "SetInstanceAlpha", "(resource, float) / (float)", "2 / 27-28", 3,
            "Research only; no direct Gizmo alpha control for game actors.",
            "Three scripts use the alpha setter on existing scene instances, including StClair cutscene fades; it does not create or move an actor."),
        new("Actors", "SetInstanceVisible", "(resource, int) / (int)", "2 / 18-19", 11,
            "Research only; no direct Gizmo visibility control for game instances.",
            "The generated caller index reports resource-specific 0/1 visibility values, but its per-call annotations are provisional because their source lookup is missing. Script references do not establish a global control or safe actor lookup."),
        new("Actors", "SetInstanceCollidable", "(resource, int) / (int)", "2 / 20-21", 13,
            "Research only; no direct Gizmo collision control for game instances.",
            "The generated caller index reports resource-specific 0/1 collision values, but its per-call annotations are provisional because their source lookup is missing. Object lifetime, flag meaning, and safe restoration remain unknown."),
        new("Actors", "SetInstanceUpdate", "(resource, int) / (int)", "2 / 22-23", 42,
            "Research only; no direct Gizmo update control for game instances.",
            "The generated caller index reports resource-specific 0/1 update values, but its per-call annotations are provisional because their source lookup is missing. This does not prove actor creation or safe teardown."),
        new("Actors", "SetBeastPosition", "(resource, vector) / (vector)", "7 / 56-57", 36,
            "Research only; no generic actor transform operation in Gizmo.",
            "Evil Harry story scripts use position/spline/state setup on an existing actor. That does not establish a generic constructor, delayed replay, or safe external call."),
        new("Actors", "SetBeastTarget", "(resource, resource) / (resource)", "7 / 48-49", 93,
            "Research only; no named target-control action.",
            "High script-reference count reflects AI scripts, not runtime call frequency or a generic targeting API."),
        new("Actors", "SetBeastBehavior", "(resource, int) / (int)", "7 / 87-88", 8,
            "Research only; no generic AI-state control.",
            "Behavior IDs and the required actor context remain unresolved."),
        new("Actors", "SetBeastDead", "(resource) / ()", "7 / 46-47", 2,
            "Research only; not a generic enemy-kill counter or safe kill command.",
            "Only two script entries reference it; many enemies use other defeat/despawn paths."),
        new("Effects", "SpawnEmitter", "(type, float) / (type, vector, float) / (type, vector, vector, float)", "4 / 2-4", 122,
            "No Gizmo world-spawn action.",
            "This spawns particle emitters; it is not proof of a pickup or actor constructor."),
        new("Effects", "ActivateEffector / DeactivateEffector", "(resource)", "6 / multiple", null,
            "Research only; no direct effector controls.",
            "Effectors are level-specific objects; their identifiers and cleanup behavior must be known before toggling.")
    ]);

    public static IReadOnlyList<GameFunctionAtlasEntry> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return Entries;

        string[] terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return Entries.Where(entry => terms.All(term => entry.SearchText.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }
}
