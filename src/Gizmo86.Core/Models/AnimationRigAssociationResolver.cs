namespace Gizmo86.Core.Models;

/// <summary>Matches an animation clip's leading character name to its character archive rig.</summary>
public static class AnimationRigAssociationResolver
{
    public static CharacterRig? Resolve(string animationName, IReadOnlyList<CharacterRig> rigs)
    {
        ArgumentNullException.ThrowIfNull(animationName);
        ArgumentNullException.ThrowIfNull(rigs);

        string animationKey = Normalize(animationName, removeModelSuffix: false);
        if (animationKey.Length == 0) return null;

        var candidates = rigs
            .Select(rig => (Rig: rig, Key: Normalize(rig.Name, removeModelSuffix: true)))
            .Where(candidate => candidate.Key.Length > 0 &&
                                animationKey.StartsWith(candidate.Key, StringComparison.Ordinal))
            .ToArray();
        if (candidates.Length == 0) return null;

        int longest = candidates.Max(candidate => candidate.Key.Length);
        CharacterRig[] best = candidates
            .Where(candidate => candidate.Key.Length == longest)
            .Select(candidate => candidate.Rig)
            .ToArray();
        return best.Length == 1 ? best[0] : null;
    }

    private static string Normalize(string name, bool removeModelSuffix)
    {
        string key = new(name.Where(char.IsLetterOrDigit).ToArray());
        key = key.ToLowerInvariant();
        return removeModelSuffix ? key.Replace("model", "", StringComparison.Ordinal) : key;
    }
}
