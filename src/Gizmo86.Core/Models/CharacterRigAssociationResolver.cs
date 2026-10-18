namespace Gizmo86.Core.Models;

public enum CharacterRigAssociationKind
{
    Manual,
    ModelName,
    KnownAlias,
    InferredAlias
}

public sealed record CharacterRigAssociation(CharacterRig Rig, CharacterRigAssociationKind Kind);

/// <summary>Associates full-quality model entries with their character archive rigs.</summary>
public static class CharacterRigAssociationResolver
{
    private sealed record AliasRule(string RigName, CharacterRigAssociationKind Kind);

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
            ["nicholestage6"] = new("nichole", CharacterRigAssociationKind.InferredAlias)
        };

    public static CharacterRigAssociation? Resolve(string modelEntryName, IReadOnlyList<CharacterRig> rigs)
    {
        ArgumentNullException.ThrowIfNull(modelEntryName);
        ArgumentNullException.ThrowIfNull(rigs);

        string modelKey = NormalizeName(modelEntryName);
        CharacterRig[] directMatches = rigs
            .Where(rig => NormalizeName(rig.Name) == modelKey)
            .ToArray();
        if (directMatches.Length == 1)
            return new(directMatches[0], CharacterRigAssociationKind.ModelName);

        if (!Aliases.TryGetValue(modelKey, out AliasRule? alias)) return null;
        string rigKey = NormalizeName(alias.RigName);
        CharacterRig[] aliasMatches = rigs
            .Where(rig => NormalizeName(rig.Name) == rigKey)
            .ToArray();
        return aliasMatches.Length == 1
            ? new(aliasMatches[0], alias.Kind)
            : null;
    }

    private static string NormalizeName(string name) =>
        new string(name.Where(char.IsLetterOrDigit).ToArray())
            .ToLowerInvariant()
            .Replace("model", "", StringComparison.Ordinal);
}
