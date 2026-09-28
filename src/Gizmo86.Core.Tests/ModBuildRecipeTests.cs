using System.Text.Json;
using Gizmo86.Core.Packages;

namespace Gizmo86.Core.Tests;

public class ModBuildRecipeTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"recipe_{Guid.NewGuid():N}.json");

    // The replacements have to be files that exist. Load refuses a recipe whose replacement
    // path is absent as well as one whose path is blank, and the two report differently, so a
    // documentation-style "C:/mods/..." path never reaches the assertions this fact is about:
    // it fails on the missing-file guard first. The fact is about reading a recipe, so the
    // fixture is a real recipe.
    private readonly string _replacementOne = Path.Combine(Path.GetTempPath(), $"replacement_{Guid.NewGuid():N}.txfl");
    private readonly string _replacementTwo = Path.Combine(Path.GetTempPath(), $"replacement_{Guid.NewGuid():N}.txfl");

    public void Dispose()
    {
        foreach (string path in new[] { _path, _replacementOne, _replacementTwo })
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [Fact]
    public void LoadsARecipe()
    {
        File.WriteAllText(_replacementOne, "not a real txfl");
        File.WriteAllText(_replacementTwo, "not a real txfl either");

        // Serialised rather than interpolated, because a Windows path carries backslashes that
        // are JSON escapes: an interpolated path would not parse.
        string one = JsonSerializer.Serialize(_replacementOne);
        string two = JsonSerializer.Serialize(_replacementTwo);

        File.WriteAllText(_path, $$"""
            {
              "title": "A mod",
              "author": "Someone",
              "version": "1.0.0",
              "assets": [
                { "category": "textures", "name": "quickclaw_body", "replacement": {{one}} },
                { "category": "textures", "name": "a name with spaces", "replacement": {{two}} }
              ]
            }
            """);

        ModBuildRecipe recipe = ModBuildRecipeJson.Load(_path);

        Assert.Equal("A mod", recipe.Title);
        Assert.Equal("Someone", recipe.Author);
        Assert.Equal("1.0.0", recipe.Version);
        Assert.Equal(2, recipe.Assets.Count);
        Assert.Equal("a name with spaces", recipe.Assets[1].Name);
        Assert.Equal(_replacementTwo, recipe.Assets[1].Replacement);
    }

    [Fact]
    public void RejectsAnAssetWithNoReplacementPath()
    {
        File.WriteAllText(_path, """
            {
              "title": "A", "author": "B", "version": "1",
              "assets": [ { "category": "textures", "name": "x", "replacement": "" } ]
            }
            """);

        var error = Assert.Throws<ModPackageException>(() => ModBuildRecipeJson.Load(_path));

        // The whole message, not the word "replacement". The next guard in Load - the one for a
        // replacement path that is present but absent from disk - also throws
        // ModPackageException and its message contains "replacement" too, so a substring that
        // loose passes whichever of the two fires and pins neither. This half pins the blank-path
        // guard, which is the one this fact is about.
        Assert.Contains("has no replacement path", error.Message);
    }

    [Fact]
    public void RejectsARecipeWithNoAssets()
    {
        File.WriteAllText(_path, """{ "title": "A", "author": "B", "version": "1", "assets": [] }""");
        Assert.Throws<ModPackageException>(() => ModBuildRecipeJson.Load(_path));
    }
}
