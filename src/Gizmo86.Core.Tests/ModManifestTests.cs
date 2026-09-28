using Gizmo86.Core.Packages;

namespace Gizmo86.Core.Tests;

public class ModManifestTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string OtherHash = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

    private static ModAssetEntry Asset(string category = "textures", string name = "quickclaw_body") =>
        new(category, name, Hash, OtherHash, ModPackage.PayloadEntryName(OtherHash));

    private static ModManifest Manifest(
        int schemaVersion = ModPackage.SchemaVersion,
        string title = "A mod",
        string author = "Someone",
        string version = "1.0.0",
        IReadOnlyList<ModAssetEntry>? assets = null) =>
        new(
            schemaVersion,
            title,
            author,
            version,
            new ModGameFingerprint(Hash, OtherHash, [new ModArchiveFingerprint("textures.arc", 10, Hash)]),
            assets ?? [Asset()],
            [],
            [],
            null);

    [Fact]
    public void ValidManifestPasses()
    {
        var manifest = Manifest();
        ModManifestValidator.Validate(manifest);
    }

    [Fact]
    public void RejectsUnsupportedSchemaVersion()
    {
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(Manifest(schemaVersion: 2)));
        Assert.Contains("schemaVersion 2", error.Message);
        Assert.Contains("this build requires 1", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void RejectsBlankTitleAuthorOrVersion(string blank)
    {
        Assert.Contains("title", Assert.Throws<ModPackageException>(
            () => ModManifestValidator.Validate(Manifest(title: blank))).Message);
        Assert.Contains("author", Assert.Throws<ModPackageException>(
            () => ModManifestValidator.Validate(Manifest(author: blank))).Message);
        Assert.Contains("version", Assert.Throws<ModPackageException>(
            () => ModManifestValidator.Validate(Manifest(version: blank))).Message);
    }

    [Theory]
    [InlineData("0123")]                                              // too short
    [InlineData("0123456789ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef")]  // uppercase
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdeg")]  // not hex
    public void RejectsMalformedHashes(string malformed)
    {
        // The malformed value goes INTO the manifest, so the throw comes from the guard under
        // test. Building a manifest of valid hashes and asserting a throw would fail for the
        // wrong reason.
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(
            Manifest(assets: [new ModAssetEntry("textures", "quickclaw_body", malformed, OtherHash, ModPackage.PayloadEntryName(OtherHash))])));
        Assert.Contains("originalSha256", error.Message);
        Assert.Contains(malformed, error.Message);

        // And directly against the shared predicate, which every guard uses.
        Assert.False(ModManifestValidator.IsSha256Hex(malformed));
        Assert.True(ModManifestValidator.IsSha256Hex(Hash));
    }

    [Fact]
    public void RejectsBlankCategoryOrName()
    {
        Assert.Contains("category", Assert.Throws<ModPackageException>(
            () => ModManifestValidator.Validate(Manifest(assets: [Asset(category: "")]))).Message);
        Assert.Contains("name", Assert.Throws<ModPackageException>(
            () => ModManifestValidator.Validate(Manifest(assets: [Asset(name: "")]))).Message);
    }

    [Fact]
    public void RejectsDuplicateAssetIdentity()
    {
        var error = Assert.Throws<ModPackageException>(
            () => ModManifestValidator.Validate(Manifest(assets: [Asset(), Asset()])));
        Assert.Contains("textures/quickclaw_body", error.Message);
    }

    [Fact]
    public void RejectsPayloadNotMatchingItsOwnReplacementHash()
    {
        var wrong = Asset() with { Payload = ModPackage.PayloadEntryName(Hash) };
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(Manifest(assets: [wrong])));
        Assert.Contains("payload", error.Message);
        Assert.Contains("replacementSha256", error.Message);
    }
}
