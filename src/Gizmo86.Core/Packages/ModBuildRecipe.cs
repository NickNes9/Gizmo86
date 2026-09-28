using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gizmo86.Core.Packages;

public sealed record ModBuildRecipeAsset(string Category, string Name, string Replacement);

public sealed record ModBuildRecipe(
    string Title,
    string Author,
    string Version,
    IReadOnlyList<ModBuildRecipeAsset> Assets);

// The CLI's build input is a file rather than per-asset flags, because the real asset names
// contain spaces, dots, commas and ampersands. No flag grammar stays unambiguous in the presence
// of those, and a structured file can also be reviewed and reproduced.
public static class ModBuildRecipeJson
{
    // Case-insensitive matching stays, because a recipe is a local file the modder just typed and
    // refusing "Title" for "title" would be hostile for no safety gain. Unknown properties are
    // refused for the opposite reason: "replacements" for "replacement" loaded cleanly and
    // produced a package silently missing an asset, which is the failure mode this whole path
    // exists to prevent. UnmappedMemberHandling applies under the same case-insensitive match,
    // so "REPLACEMENT" is still accepted and only a genuinely unknown name is not.
    //
    // This is the opposite of ModManifestJson, which deliberately ignores unknown properties, and
    // the difference is intentional rather than an oversight. A manifest is a versioned
    // distributed format gated by schemaVersion: a producer may add fields for a later Gizmo86,
    // and refusing them here would break a package the user has no way to rebuild. A recipe has no
    // version field and never leaves the machine, so an unknown member there cannot be forward
    // compatibility - it can only be a typo. Same JSON, opposite trust model, opposite answer.
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static ModBuildRecipe Load(string path)
    {
        ModBuildRecipe? recipe;
        try
        {
            recipe = JsonSerializer.Deserialize<ModBuildRecipe>(File.ReadAllText(path), Options);
        }
        catch (JsonException error)
        {
            // The framework's own message is carried into ours rather than discarded. For an
            // unknown property it is the only thing that says WHICH property was wrong, and
            // "is not valid JSON" would send the author hunting for a syntax error that is not
            // there - the document parsed perfectly.
            throw new ModPackageException($"The build recipe '{path}' could not be read as a recipe. {error.Message}", error);
        }
        catch (IOException error)
        {
            throw new ModPackageException($"The build recipe '{path}' could not be read.", error);
        }

        if (recipe is null)
            throw new ModPackageException($"The build recipe '{path}' is empty.");

        // A recipe is user-supplied input and System.Text.Json hands the record's positional
        // constructor whatever the file says, so "assets": null reaches recipe.Assets as null
        // and every guard below, and every caller, would dereference it. Repaired at this
        // boundary rather than by widening the record, exactly as ModManifestJson.Deserialize
        // repairs a manifest, so the rejection is a ModPackageException naming the field
        // instead of a NullReferenceException stack trace.
        IReadOnlyList<ModBuildRecipeAsset> assets = recipe.Assets ?? [];

        // A null ELEMENT is a different statement from a null collection. "assets": null
        // plausibly means "none", but [null] means "an entry that is null", and substituting an
        // empty record would report a blank category for an asset the author never wrote. So
        // the boundary names the array instead, in the same words the manifest boundary uses,
        // plus the index - which the manifest has no way to be more precise about and a recipe
        // author can act on.
        for (int index = 0; index < assets.Count; index++)
        {
            if (assets[index] is null)
                throw new ModPackageException($"The build recipe's assets array contains a null entry at index {index}; every asset must be an object.");
        }

        recipe = recipe with { Assets = assets };

        if (string.IsNullOrWhiteSpace(recipe.Title))
            throw new ModPackageException("The build recipe needs a non-empty title.");
        if (string.IsNullOrWhiteSpace(recipe.Author))
            throw new ModPackageException("The build recipe needs a non-empty author.");
        if (string.IsNullOrWhiteSpace(recipe.Version))
            throw new ModPackageException("The build recipe needs a non-empty version.");
        if (recipe.Assets.Count == 0)
            throw new ModPackageException("The build recipe lists no assets, so there is nothing to package.");

        foreach (ModBuildRecipeAsset asset in recipe.Assets)
        {
            if (string.IsNullOrWhiteSpace(asset.Category))
                throw new ModPackageException($"A recipe asset needs a non-empty category (offending name '{asset.Name}').");
            if (string.IsNullOrWhiteSpace(asset.Name))
                throw new ModPackageException("A recipe asset needs a non-empty name.");
            if (string.IsNullOrWhiteSpace(asset.Replacement))
                throw new ModPackageException($"The recipe asset '{asset.Category}/{asset.Name}' has no replacement path.");
            if (!File.Exists(asset.Replacement))
                throw new ModPackageException($"The replacement file '{asset.Replacement}' for '{asset.Category}/{asset.Name}' does not exist.");
        }

        return recipe;
    }
}
