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

    // Never written by anything, which is the whole point: this is the path the missing-file
    // guard is about. The name is unique per instance, so it cannot be absent for any other
    // reason than its own absence.
    private readonly string _absent = Path.Combine(Path.GetTempPath(), $"absent_{Guid.NewGuid():N}.txfl");

    public void Dispose()
    {
        foreach (string path in new[] { _path, _replacementOne, _replacementTwo, _absent })
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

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
    public void RejectsAnAssetWhoseReplacementFileIsMissing()
    {
        // A replacement path that is present in the recipe but absent from disk is a different
        // user error from a blank path, with a different fix, so it gets its own guard and its
        // own fact rather than sharing the one above.
        string replacement = JsonSerializer.Serialize(_absent);
        File.WriteAllText(_path, $$"""
            {
              "title": "A", "author": "B", "version": "1",
              "assets": [ { "category": "textures", "name": "quickclaw_body", "replacement": {{replacement}} } ]
            }
            """);

        var error = Assert.Throws<ModPackageException>(() => ModBuildRecipeJson.Load(_path));

        // "does not exist", not "replacement": the blank-path guard's message contains that word
        // too, so a loose substring would pass whichever of the two fired and pin neither. The
        // path is asserted because "the file is missing" is useless to an author with twenty
        // assets listed, and the asset identity says which line to look at.
        Assert.Contains("does not exist", error.Message);
        Assert.Contains(_absent, error.Message);
        Assert.Contains("textures/quickclaw_body", error.Message);
    }

    [Fact]
    public void RejectsARecipeWithNoAssets()
    {
        File.WriteAllText(_path, """{ "title": "A", "author": "B", "version": "1", "assets": [] }""");

        var error = Assert.Throws<ModPackageException>(() => ModBuildRecipeJson.Load(_path));

        Assert.Contains("lists no assets", error.Message);
    }

    [Fact]
    public void RejectsARecipeWhoseAssetsArrayIsNull()
    {
        File.WriteAllText(_path, """{ "title": "A", "author": "B", "version": "1", "assets": null }""");

        var error = Assert.Throws<ModPackageException>(() => ModBuildRecipeJson.Load(_path));

        // "assets": null is leniency, not an error: System.Text.Json hands the record's positional
        // constructor a null, and the boundary normalises it to an empty collection exactly as
        // ModManifestJson.Deserialize does for a manifest. The empty-collection guard then reports
        // it. What this fact pins is that the shape is a ModPackageException naming the field
        // rather than a NullReferenceException, which is what recipe.Assets.Count threw before.
        Assert.Contains("lists no assets", error.Message);
    }

    [Fact]
    public void RejectsARecipeWithANullAssetEntry()
    {
        File.WriteAllText(_path, """{ "title": "A", "author": "B", "version": "1", "assets": [null] }""");

        var error = Assert.Throws<ModPackageException>(() => ModBuildRecipeJson.Load(_path));

        // A null ELEMENT is a different statement from a null collection and is refused rather
        // than normalised, because substituting an empty record would report a blank category for
        // an asset the author never wrote. Both halves are asserted: "null entry" is what
        // distinguishes this from the leniency above, and the index is what tells the author
        // which entry to delete.
        Assert.Contains("null entry at index 0", error.Message);
    }

    [Fact]
    public void RejectsAnUnknownAssetProperty()
    {
        File.WriteAllText(_replacementOne, "not a real txfl");
        string replacement = JsonSerializer.Serialize(_replacementOne);

        File.WriteAllText(_path, $$"""
            {
              "title": "A", "author": "B", "version": "1",
              "assets": [ { "category": "textures", "name": "x", "replacements": {{replacement}} } ]
            }
            """);

        var error = Assert.Throws<ModPackageException>(() => ModBuildRecipeJson.Load(_path));

        // The typo is "replacements", which differs from "replacement" by more than case, so no
        // amount of case-insensitive matching can make this property a known one - the fact is
        // not satisfiable by the case-insensitivity the neighbouring fact pins. Naming the
        // property is the whole content of the message: unrecognised, this recipe loaded
        // cleanly and produced a package with no assets in it.
        Assert.Contains("replacements", error.Message);
    }

    [Fact]
    public void RejectsAnUnknownRecipeProperty()
    {
        File.WriteAllText(_replacementOne, "not a real txfl");
        string replacement = JsonSerializer.Serialize(_replacementOne);

        File.WriteAllText(_path, $$"""
            {
              "title": "A", "author": "B", "version": "1",
              "assets": [ { "category": "textures", "name": "x", "replacement": {{replacement}} } ],
              "notes": "a comment I forgot to delete"
            }
            """);

        var error = Assert.Throws<ModPackageException>(() => ModBuildRecipeJson.Load(_path));

        // The same rule at the outer object, which is a different type in the framework's mapper
        // and so a separate path through the same option. The rest of the recipe is valid on
        // purpose: with the rejection removed this loads successfully and the fact fails on no
        // exception at all, rather than passing against some other guard's message by accident.
        Assert.Contains("notes", error.Message);
    }

    [Fact]
    public void AcceptsRecipePropertiesInAnyCasing()
    {
        File.WriteAllText(_replacementOne, "not a real txfl");
        string replacement = JsonSerializer.Serialize(_replacementOne);

        File.WriteAllText(_path, $$"""
            {
              "Title": "A mod", "AUTHOR": "Someone", "Version": "1.0.0",
              "Assets": [ { "Category": "textures", "Name": "x", "Replacement": {{replacement}} } ]
            }
            """);

        ModBuildRecipe recipe = ModBuildRecipeJson.Load(_path);

        // The deliberate half of the unknown-property decision. A recipe is a local file the
        // modder just typed, so "Title" for "title" is a person being consistent with themselves
        // rather than a hazard, and refusing it would buy nothing. Together with the two facts
        // above this pins both halves: unknown names are refused, differently-cased known names
        // are not.
        Assert.Equal("A mod", recipe.Title);
        Assert.Equal("Someone", recipe.Author);
        Assert.Equal("1.0.0", recipe.Version);
        Assert.Equal(_replacementOne, Assert.Single(recipe.Assets).Replacement);
    }
}
