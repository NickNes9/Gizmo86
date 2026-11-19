namespace Gizmo86.Core.Models;

public enum CharacterRigAssociationKind
{
    Manual,
    ModelName,
    KnownAlias,
    InferredAlias
}

public sealed record CharacterRigAssociation(CharacterRig Rig, CharacterRigAssociationKind Kind,
    int SkinPaletteOffset = 0);

public sealed record CharacterRigAssociationResult(CharacterRigAssociation? Association,
    IReadOnlyList<CharacterRig> Candidates, string? ResolutionMethod = null)
{
    public string Status => Association?.Kind.ToString() ?? ResolutionMethod switch
    {
        "skin-palette-out-of-range" => "Unmatched",
        "skin-palette-range-ambiguous" => "Ambiguous",
        _ => Candidates.Count > 1 ? "Ambiguous" : "Unmatched"
    };
}

/// <summary>Associates full-quality model entries with their character archive rigs.</summary>
public static class CharacterRigAssociationResolver
{
    private sealed record AliasRule(string RigName, CharacterRigAssociationKind Kind, int SkinPaletteOffset = 0);

    // These names are supported by the character/model archive inventory and the U09/U11
    // retarget records. Keys and values use NormalizeName's canonical form.
    private static readonly IReadOnlyDictionary<string, AliasRule> Aliases =
        new Dictionary<string, AliasRule>(StringComparer.Ordinal)
        {
            ["explorertype2"] = new("explorer2", CharacterRigAssociationKind.KnownAlias),
            ["explorertype3"] = new("explorer3", CharacterRigAssociationKind.KnownAlias),
            ["genericnative"] = new("nativegen", CharacterRigAssociationKind.KnownAlias),
            ["harrysnowgear"] = new("harry", CharacterRigAssociationKind.KnownAlias),
            ["nicholesnowgear"] = new("nichole", CharacterRigAssociationKind.KnownAlias),
            // These clothing meshes have no dedicated character-archive entry. U11's
            // retarget table used the base Nichole rig for each of these variants.
            ["nicholestage3"] = new("nichole", CharacterRigAssociationKind.InferredAlias),
            ["nicolestage5"] = new("nichole", CharacterRigAssociationKind.InferredAlias),
            ["nicholestage6"] = new("nichole", CharacterRigAssociationKind.InferredAlias),
            // These archive-name and skin-palette correlations are documented in ASSET-FUNCTION-LOOKUP.md.
            ["porcu"] = new("porcupine", CharacterRigAssociationKind.InferredAlias),
            ["croc"] = new("crocadile", CharacterRigAssociationKind.InferredAlias),
            ["levermetal"] = new("Lever", CharacterRigAssociationKind.InferredAlias),
            ["leverwood"] = new("Lever", CharacterRigAssociationKind.InferredAlias),
            ["eyeballco2mod"] = new("eyeball", CharacterRigAssociationKind.InferredAlias),
            ["cratefragilebroken"] = new("crate_fragile", CharacterRigAssociationKind.InferredAlias),
            ["vinehavoc25"] = new("VineHavoc", CharacterRigAssociationKind.InferredAlias),
            ["vinehavoc25rope"] = new("VineHavoc", CharacterRigAssociationKind.InferredAlias),
            ["vinehavoc25cable"] = new("VineHavoc", CharacterRigAssociationKind.InferredAlias),
            ["penguinnestunbroken"] = new("penguin_nest", CharacterRigAssociationKind.InferredAlias),
            ["bookpagesoverlay"] = new("book_pages", CharacterRigAssociationKind.InferredAlias),
            ["harryshadow"] = new("harry", CharacterRigAssociationKind.InferredAlias),
            ["guardnopelt"] = new("guardmodel", CharacterRigAssociationKind.InferredAlias),
            ["weaponssling"] = new("sling", CharacterRigAssociationKind.InferredAlias),
            ["minipusca"] = new("Pusca", CharacterRigAssociationKind.InferredAlias),
            ["breakabletorchspiderwebskeleton"] = new("breakabletorchspiderweb_burning", CharacterRigAssociationKind.InferredAlias),
            // These additional archive pairs are supported by exact palette bounds and
            // matching bone-family structure; evidence and remaining limits are in the
            // schema-12 section of docs/ASSET-FUNCTION-LOOKUP.md.
            ["pogon"] = new("PogoStickN", CharacterRigAssociationKind.InferredAlias),
            ["hidingbush"] = new("ninjabush", CharacterRigAssociationKind.InferredAlias),
            ["jmgysier"] = new("geyser", CharacterRigAssociationKind.InferredAlias),
            ["jungleagroundcover01"] = new("__junglea__type2_groundcover", CharacterRigAssociationKind.InferredAlias),
            // These broad foliage meshes fit the branched type2 rig much better than
            // the chain-shaped type1 rig; exact asset data and the diagnostic fit table
            // are recorded in the schema-16 section of ASSET-FUNCTION-LOOKUP.md.
            ["jungleafigleaf01"] = new("__junglea__type2", CharacterRigAssociationKind.InferredAlias),
            ["jungleapalmbush01"] = new("__junglea__type2", CharacterRigAssociationKind.InferredAlias),
            ["jungleaplant01"] = new("__junglea__type2", CharacterRigAssociationKind.InferredAlias),
            ["a03bbreakabletreeidle"] = new("a03b_breakable_tree_falling", CharacterRigAssociationKind.InferredAlias),
            // This variant's complete skin palette is shifted by four relative to the matching
            // monkeyvinemodel; the model and animation archives support mapping it back to the
            // unique 77-joint monkeyvine rig. Preserve the verified offset with the association.
            ["monkeyanimvineswingyoyo"] = new("monkeyvine", CharacterRigAssociationKind.InferredAlias, -4)
        };

    public static CharacterRigAssociation? Resolve(string modelEntryName, IReadOnlyList<CharacterRig> rigs)
        => ResolveDetailed(modelEntryName, rigs).Association;

    public static CharacterRigAssociation? Resolve(string modelEntryName, IReadOnlyList<CharacterRig> rigs,
        IEnumerable<int> skinPaletteBoneIndices)
        => ResolveDetailed(modelEntryName, rigs, skinPaletteBoneIndices).Association;

    public static CharacterRigAssociationResult ResolveDetailed(string modelEntryName,
        IReadOnlyList<CharacterRig> rigs) => ResolveDetailed(modelEntryName, rigs, null);

    public static CharacterRigAssociationResult ResolveDetailed(string modelEntryName,
        IReadOnlyList<CharacterRig> rigs, IEnumerable<int>? skinPaletteBoneIndices)
    {
        ArgumentNullException.ThrowIfNull(modelEntryName);
        ArgumentNullException.ThrowIfNull(rigs);

        int[] paletteIndices = skinPaletteBoneIndices?.Where(index => index >= 0).Distinct().ToArray() ?? [];
        return ResolveDetailedCore(modelEntryName, rigs, paletteIndices);
    }

    private static CharacterRigAssociationResult ResolveDetailedCore(string modelEntryName,
        IReadOnlyList<CharacterRig> rigs, int[] paletteIndices)
    {
        string modelKey = NormalizeName(modelEntryName);
        CharacterRig[] directMatches = rigs
            .Where(rig => NormalizeName(rig.Name) == modelKey)
            .ToArray();
        if (directMatches.Length == 1)
            return AssociateIfPaletteFits(directMatches[0], CharacterRigAssociationKind.ModelName,
                directMatches, paletteIndices);
        if (directMatches.Length > 1)
            return DisambiguateBySkinPalette(directMatches, CharacterRigAssociationKind.ModelName, paletteIndices);

        if (!Aliases.TryGetValue(modelKey, out AliasRule? alias))
        {
            if (!TryStripLodSuffix(modelEntryName, out string baseModelName)) return new(null, []);
            CharacterRigAssociationResult baseResult = ResolveDetailedCore(baseModelName, rigs, paletteIndices);
            return baseResult.Association is { } baseAssociation
                ? new(new(baseAssociation.Rig, CharacterRigAssociationKind.InferredAlias),
                    baseResult.Candidates, baseResult.ResolutionMethod)
                : new(null, baseResult.Candidates, baseResult.ResolutionMethod);
        }
        string rigKey = NormalizeName(alias.RigName);
        CharacterRig[] aliasMatches = rigs
            .Where(rig => NormalizeName(rig.Name) == rigKey)
            .ToArray();
        int[] aliasPaletteIndices = alias.SkinPaletteOffset == 0
            ? paletteIndices
            : paletteIndices.Select(index => checked(index + alias.SkinPaletteOffset)).ToArray();
        if (aliasPaletteIndices.Any(index => index < 0))
            return new(null, aliasMatches, "skin-palette-offset-out-of-range");
        if (aliasMatches.Length == 1)
            return AssociateIfPaletteFits(aliasMatches[0], alias.Kind, aliasMatches, aliasPaletteIndices,
                alias.SkinPaletteOffset == 0 ? null : "known-skin-palette-offset", alias.SkinPaletteOffset);
        return aliasMatches.Length > 1
            ? DisambiguateBySkinPalette(aliasMatches, alias.Kind, aliasPaletteIndices, alias.SkinPaletteOffset)
            : new(null, aliasMatches);
    }

    private static CharacterRigAssociationResult DisambiguateBySkinPalette(CharacterRig[] candidates,
        CharacterRigAssociationKind kind, int[] paletteIndices, int skinPaletteOffset = 0)
    {
        if (paletteIndices.Length == 0) return new(null, candidates);
        CharacterRig[] compatible = candidates
            .Where(candidate => paletteIndices.All(index => index < candidate.Bones.Count))
            .ToArray();
        return compatible.Length == 1
            ? AssociateIfPaletteFits(compatible[0], kind, candidates, paletteIndices,
                "unique-skin-palette-range", skinPaletteOffset)
            : new(null, candidates, compatible.Length == 0
                ? "skin-palette-out-of-range"
                : "skin-palette-range-ambiguous");
    }

    private static CharacterRigAssociationResult AssociateIfPaletteFits(CharacterRig rig,
        CharacterRigAssociationKind kind, CharacterRig[] candidates, int[] paletteIndices,
        string? resolutionMethod = null, int skinPaletteOffset = 0)
    {
        if (paletteIndices.Any(index => index >= rig.Bones.Count))
            return new(null, candidates, "skin-palette-out-of-range");
        return new(new(rig, kind, skinPaletteOffset), candidates, resolutionMethod);
    }

    private static bool TryStripLodSuffix(string modelEntryName, out string baseModelName)
    {
        int marker = modelEntryName.LastIndexOf("_lod", StringComparison.OrdinalIgnoreCase);
        if (marker <= 0)
        {
            baseModelName = string.Empty;
            return false;
        }

        string suffix = modelEntryName[(marker + 4)..];
        if (suffix.StartsWith('_'))
        {
            if (suffix.Length == 1)
            {
                baseModelName = string.Empty;
                return false;
            }
            suffix = suffix[1..];
        }
        if (suffix.Any(character => !char.IsDigit(character)))
        {
            baseModelName = string.Empty;
            return false;
        }

        baseModelName = modelEntryName[..marker];
        return true;
    }

    private static string NormalizeName(string name) =>
        new string(name.Where(char.IsLetterOrDigit).ToArray())
            .ToLowerInvariant()
            .Replace("model", "", StringComparison.Ordinal);
}
