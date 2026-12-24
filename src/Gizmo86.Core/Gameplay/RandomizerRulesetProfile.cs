using System.Security.Cryptography;
using System.Text;

namespace Gizmo86.Core.Gameplay;

public enum RandomizerGameMode
{
    Vanilla,
    Modded
}

public enum RandomizerItemPolicy
{
    Grant,
    ShuffleOnly,
    GrantRequirementsOnly,
    NoItems
}

/// <summary>
/// Stable, serializable user choices for a future randomizer run. The profile
/// is recorded even where the current offline preview cannot apply its rules.
/// </summary>
public sealed record RandomizerRulesetProfile(
    RandomizerGameMode GameMode,
    RandomizerItemPolicy ItemPolicy)
{
    public const int ProfileVersion = 1;

    public static RandomizerRulesetProfile VanillaWithItems { get; } =
        new(RandomizerGameMode.Vanilla, RandomizerItemPolicy.Grant);

    public string CanonicalForm
    {
        get
        {
            string gameMode = GameMode switch
            {
                RandomizerGameMode.Vanilla => "vanilla",
                RandomizerGameMode.Modded => "modded",
                _ => throw new ArgumentOutOfRangeException(nameof(GameMode))
            };
            string itemPolicy = ItemPolicy switch
            {
                RandomizerItemPolicy.Grant => "grant",
                RandomizerItemPolicy.ShuffleOnly => "shuffle-only",
                RandomizerItemPolicy.GrantRequirementsOnly => "grant-requirements-only",
                RandomizerItemPolicy.NoItems => "no-items",
                _ => throw new ArgumentOutOfRangeException(nameof(ItemPolicy))
            };
            return $"rules-v{ProfileVersion}\ngame-mode={gameMode}\nitem-policy={itemPolicy}";
        }
    }

    public string Fingerprint => Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(CanonicalForm)));

    /// <summary>
    /// Creates a deterministic stream namespace for this profile. This keeps
    /// preview output reproducible per seed and profile without implying that
    /// the profile's gameplay rules are implemented.
    /// </summary>
    public string ScopeStream(string streamName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(streamName);
        return $"{streamName.Trim()}|profile-v{ProfileVersion}|{Fingerprint}";
    }

    public static bool TryParseGameMode(string? value, out RandomizerGameMode mode)
    {
        if (string.Equals(value, "vanilla", StringComparison.OrdinalIgnoreCase))
        {
            mode = RandomizerGameMode.Vanilla;
            return true;
        }

        if (string.Equals(value, "modded", StringComparison.OrdinalIgnoreCase))
        {
            mode = RandomizerGameMode.Modded;
            return true;
        }

        mode = default;
        return false;
    }

    public static bool TryParseItemPolicy(string? value, out RandomizerItemPolicy policy)
    {
        if (string.Equals(value, "grant", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "items", StringComparison.OrdinalIgnoreCase))
        {
            policy = RandomizerItemPolicy.Grant;
            return true;
        }

        if (string.Equals(value, "no-items", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "none", StringComparison.OrdinalIgnoreCase))
        {
            policy = RandomizerItemPolicy.NoItems;
            return true;
        }

        if (string.Equals(value, "shuffle-only", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "shuffle", StringComparison.OrdinalIgnoreCase))
        {
            policy = RandomizerItemPolicy.ShuffleOnly;
            return true;
        }

        if (string.Equals(value, "grant-requirements-only", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "requirements-only", StringComparison.OrdinalIgnoreCase))
        {
            policy = RandomizerItemPolicy.GrantRequirementsOnly;
            return true;
        }

        policy = default;
        return false;
    }
}
