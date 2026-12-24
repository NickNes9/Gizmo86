namespace Gizmo86.Core.Gameplay;

/// <summary>
/// Stable desktop-side descriptions for the three experimental Pusca chooser items.
/// Slot order is part of the current native shared-memory bridge contract.
/// </summary>
public sealed record PuscaAttackDefinition(
    int Slot,
    string Id,
    string DisplayName,
    string UseText,
    uint ProjectileTypeId,
    string ProjectileProfile,
    string? HeldModelAsset,
    bool RequiresTargetContext);

public static class PuscaAttackCatalog
{
    public const uint RapidShotProjectileType = 0x3496F0BE;
    public const uint FireballProjectileType = 0x53E3A6F3;
    public const uint HeatSeekerProjectileType = 0x43172012;

    public static IReadOnlyList<PuscaAttackDefinition> Items { get; } = Array.AsReadOnly(new[]
    {
        new PuscaAttackDefinition(0, "pusca.rapid-shot", "Pusca Rapid Shot",
            "Experimental · rapid-shot profile", RapidShotProjectileType, "PUSCARAPIDSHOT", null, false),
        new PuscaAttackDefinition(1, "pusca.fireball", "Pusca Fireball",
            "Experimental · fireball profile", FireballProjectileType, "PUSCAFIREBALLBOMB", "Harry_Fireball", false),
        new PuscaAttackDefinition(2, "pusca.heat-seeker", "Pusca Heat Seeker",
            "Experimental · heat-seeker profile", HeatSeekerProjectileType, "HEATSEEK", null, true)
    });

    public static PuscaAttackDefinition? FindByProjectileType(uint projectileType) =>
        Items.FirstOrDefault(item => item.ProjectileTypeId == projectileType);
}
