namespace Gizmo86.Core.Models;

public sealed record AnimationRigAssociationResult(CharacterRig? Rig,
    IReadOnlyList<CharacterRig> Candidates, string? ResolutionMethod = null)
{
    public string Status => Rig is not null
        ? ResolutionMethod ?? "unique-prefix"
        : ResolutionMethod ?? (Candidates.Count == 0 ? "unmatched" : "ambiguous-prefix");
}

/// <summary>Matches an animation clip's leading character name to its character archive rig.</summary>
public static class AnimationRigAssociationResolver
{
    private const int MinimumContainedNameLength = 5;

    // A few animation families use shortened PC resource stems rather than the rig's full
    // archive name. These aliases are only considered alongside an exact bone-channel count.
    private static readonly (string Token, string RigName, bool PrefixOnly)[] NameAliases =
    [
        ("croc", "crocadile", true),
        ("porcu", "porcupine", true),
        // Cutscene and loop clips omit the B suffix used by the three-bone butterfly rig.
        // Exact channel-count agreement excludes the distinct four-bone Butterfly A rigs.
        ("butterfly", "butterflyb", false),
        // The PC archive spells the rig Nichole while cutscene clip stems use Nicole.
        // Keep this alias exact to the 68-bone Nichole rig and require channel-count agreement.
        ("nicole", "nichole", false),
        // One scene-71 cutscene stem spells StClair as "stcaire". It carries 64 bone
        // channels, and StClair is the only 64-bone rig in the archive catalog. Keep this
        // typo alias gated by the exact rig channel count like the other cutscene aliases.
        ("stcaire", "StClair", false),
        ("gennative", "nativegen", true),
        ("genericnative", "nativegen", false),
        // Vine-swing animation stems insert "anim" between the character and rig tokens.
        // The exact 77-channel check matches only the 77-bone monkeyvine rig; the separate
        // yoyo mesh uses its own explicit model palette offset in the skin association resolver.
        ("monkeyanimvine", "monkeyvine", true),
        // The six base PogoAnim clips have 19 channels, matching the 19-bone PogoStick rig.
        // The separate PogoStickN rig has 21 bones and its 22-channel N clips stay unresolved.
        ("pogoanim", "PogoStick", true),
        // HidingBush's seven clips have 15 channels. Its model's leaf palettes identify
        // the 15-bone ninjabush branches (see the schema-12 association evidence).
        ("hidingbush", "ninjabush", true),
        // These object clips share their model names and exact channel counts with the
        // named C07 rigs; matching aliases keep them out of character-rig guesses.
        ("c07modelcollapsingsegment", "C07_Model_CollapsingSegment", true),
        ("c07modelstompingsegment", "C07_Model_StompingSegment", true),
        ("c07modelhangingsegment", "C07_Model_HangingSegment", true),
        ("c07modelrotatingsegments", "C07_Model_RotatingSegments", true),
        ("c07modelpendulumsegment", "C07_Model_PendulumSegment", true),
        // The idle model has identical per-part palette layouts to the falling variant.
        ("a03bbreakabletreeidle", "a03b_breakable_tree_falling", true)
    ];

    // These resource names have a strong, exact model/actor cross-reference but do not
    // contain the rig's full name. Keep each alias restricted to its exact normalized
    // clip key and expected channel count.
    private static readonly (string AnimationKey, string RigName, int BoneChannelCount)[] ExactAnimationAliases =
    [
        ("b03animtopplingtotemidle", "b03_anim_toppling_totem_fall", 12),
        // Scene 18 shortens Quickclaw to qclaw. The exact 54-channel clip matches
        // the 54-bone quickclaw model/rig; the same-sized MonkeyBabyModel is excluded
        // by the scene clip's actor name.
        ("scene18qclawfinal", "quickclaw", 54),
        // Scene 59 calls this actor "mole" while the skinned PC model and 60-bone
        // rig are named "themole". Keep this exact clip gated to that rig's 60 channels.
        ("scene591mole", "themole", 60)
    ];

    public static CharacterRig? Resolve(string animationName, IReadOnlyList<CharacterRig> rigs)
        => ResolveDetailed(animationName, rigs).Rig;

    public static CharacterRig? Resolve(string animationName, int boneChannelCount,
        IReadOnlyList<CharacterRig> rigs) => ResolveDetailed(animationName, boneChannelCount, rigs).Rig;

    public static AnimationRigAssociationResult ResolveDetailed(string animationName, int boneChannelCount,
        IReadOnlyList<CharacterRig> rigs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(boneChannelCount);
        AnimationRigAssociationResult named = ResolveDetailed(animationName, rigs);
        if (named.Rig is not null) return named;
        if (named.Candidates.Count >= 2)
        {
            CharacterRig[] channelMatches = named.Candidates
                .Where(candidate => candidate.Bones.Count == boneChannelCount)
                .ToArray();
            if (channelMatches.Length == 1)
                return new(channelMatches[0], named.Candidates, "unique-channel-count");
            if (channelMatches.Length > 1)
                return new(null, channelMatches, "ambiguous-prefix-channel-count");
            // If none of the name-prefix candidates has the channel count, allow the
            // evidence-gated contained-name/alias resolver below to try a distinct rig.
        }

        return ResolveContainedName(animationName, boneChannelCount, rigs);
    }

    public static AnimationRigAssociationResult ResolveDetailed(string animationName,
        IReadOnlyList<CharacterRig> rigs)
    {
        ArgumentNullException.ThrowIfNull(animationName);
        ArgumentNullException.ThrowIfNull(rigs);

        string animationKey = Normalize(animationName, removeModelSuffix: false);
        if (animationKey.Length == 0) return new(null, []);

        var candidates = rigs
            .Select(rig => (Rig: rig, Key: Normalize(rig.Name, removeModelSuffix: true)))
            .Where(candidate => candidate.Key.Length > 0 &&
                                animationKey.StartsWith(candidate.Key, StringComparison.Ordinal))
            .ToArray();
        if (candidates.Length == 0) return new(null, []);

        int longest = candidates.Max(candidate => candidate.Key.Length);
        CharacterRig[] best = candidates
            .Where(candidate => candidate.Key.Length == longest)
            .Select(candidate => candidate.Rig)
            .ToArray();
        return new(best.Length == 1 ? best[0] : null, best);
    }

    /// <summary>
    /// Returns whether a clip name contains a rig name or a documented alias that can only be
    /// resolved after checking the clip's bone-channel count. This lets archive consumers avoid
    /// decoding unrelated clips while still considering channel-count-gated aliases.
    /// </summary>
    public static bool MayResolveByBoneChannelCount(string animationName, IReadOnlyList<CharacterRig> rigs)
    {
        ArgumentNullException.ThrowIfNull(animationName);
        ArgumentNullException.ThrowIfNull(rigs);

        string animationKey = Normalize(animationName, removeModelSuffix: false);
        if (animationKey.Length == 0) return false;

        if (rigs.Any(rig =>
            {
                string rigKey = Normalize(rig.Name, removeModelSuffix: true);
                return rigKey.Length >= MinimumContainedNameLength &&
                       animationKey.Contains(rigKey, StringComparison.Ordinal);
            }))
            return true;

        return ExactAnimationAliases.Any(alias => animationKey == alias.AnimationKey) ||
               NameAliases.Any(alias => alias.PrefixOnly
            ? animationKey.StartsWith(alias.Token, StringComparison.Ordinal)
            : animationKey.Contains(alias.Token, StringComparison.Ordinal));
    }

    private static string Normalize(string name, bool removeModelSuffix)
    {
        string key = new(name.Where(char.IsLetterOrDigit).ToArray());
        key = key.ToLowerInvariant();
        return removeModelSuffix ? key.Replace("model", "", StringComparison.Ordinal) : key;
    }

    private static AnimationRigAssociationResult ResolveContainedName(string animationName,
        int boneChannelCount, IReadOnlyList<CharacterRig> rigs)
    {
        string animationKey = Normalize(animationName, removeModelSuffix: false);
        if (animationKey.Length == 0) return new(null, []);

        var candidates = new HashSet<CharacterRig>();
        foreach (CharacterRig rig in rigs)
        {
            string rigKey = Normalize(rig.Name, removeModelSuffix: true);
            if (rigKey.Length >= MinimumContainedNameLength &&
                animationKey.Contains(rigKey, StringComparison.Ordinal))
                candidates.Add(rig);
        }

        foreach ((string animationAlias, string rigName, int expectedChannelCount) in ExactAnimationAliases)
        {
            if (animationKey != animationAlias || boneChannelCount != expectedChannelCount) continue;
            string rigKey = Normalize(rigName, removeModelSuffix: true);
            foreach (CharacterRig rig in rigs.Where(candidate =>
                         Normalize(candidate.Name, removeModelSuffix: true) == rigKey))
                candidates.Add(rig);
        }

        foreach ((string token, string rigName, bool prefixOnly) in NameAliases)
        {
            bool nameMatches = prefixOnly
                ? animationKey.StartsWith(token, StringComparison.Ordinal)
                : animationKey.Contains(token, StringComparison.Ordinal);
            if (!nameMatches) continue;
            string rigKey = Normalize(rigName, removeModelSuffix: true);
            foreach (CharacterRig rig in rigs.Where(candidate =>
                         Normalize(candidate.Name, removeModelSuffix: true) == rigKey))
                candidates.Add(rig);
        }

        CharacterRig[] channelMatches = candidates
            .Where(candidate => candidate.Bones.Count == boneChannelCount)
            .ToArray();
        return channelMatches.Length switch
        {
            1 => new(channelMatches[0], channelMatches, "unique-contained-name-channel-count"),
            > 1 => new(null, channelMatches, "ambiguous-contained-name-channel-count"),
            _ => new(null, [])
        };
    }
}
