using System.Text.Json;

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
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static ModBuildRecipe Load(string path)
    {
        ModBuildRecipe? recipe;
        try
        {
            recipe = JsonSerializer.Deserialize<ModBuildRecipe>(File.ReadAllText(path), Options);
        }
        catch (JsonException error)
        {
            throw new ModPackageException($"The build recipe '{path}' is not valid JSON.", error);
        }
        catch (IOException error)
        {
            throw new ModPackageException($"The build recipe '{path}' could not be read.", error);
        }

        if (recipe is null)
            throw new ModPackageException($"The build recipe '{path}' is empty.");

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
