using Gizmo86.Core.Packages;

namespace Gizmo86.Core.Tests;

public class ModManifestTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string OtherHash = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

    private static ModAssetEntry Asset(string category = "textures", string name = "quickclaw_body") =>
        new(category, name, Hash, OtherHash, ModPackage.PayloadEntryName(OtherHash));

    // The optional parameters below exist so a fact aimed at one guard can vary exactly that
    // field. A fixture malformed in two ways at once cannot prove which guard fired, so every
    // shape fact supplies a good value for everything it is not about.
    private static ModManifest Manifest(
        int schemaVersion = ModPackage.SchemaVersion,
        string title = "A mod",
        string author = "Someone",
        string version = "1.0.0",
        IReadOnlyList<ModAssetEntry>? assets = null,
        ModGameFingerprint? supportedGame = null,
        IReadOnlyList<string>? dependencies = null,
        IReadOnlyList<string>? conflicts = null) =>
        new(
            schemaVersion,
            title,
            author,
            version,
            supportedGame ?? new ModGameFingerprint(Hash, OtherHash, [new ModArchiveFingerprint("textures.arc", 10, Hash)]),
            assets ?? [Asset()],
            dependencies ?? [],
            conflicts ?? [],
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
        Assert.Contains($"this build requires {ModPackage.SchemaVersion}", error.Message);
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
    public void RejectsAMalformedExecutableHash()
    {
        // The malformed value goes into the fingerprint and the archives stay valid, so the only
        // guard that can fire is the executable hash's. The whole field path is asserted with its
        // quotes because that is what RequireHash was given, and the neighbouring index hash
        // guard produces the same sentence about a different field.
        var game = new ModGameFingerprint("abc", OtherHash, [new ModArchiveFingerprint("textures.arc", 10, Hash)]);
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(Manifest(supportedGame: game)));
        Assert.Contains("'supportedGame.executableSha256'", error.Message);
        Assert.Contains("must be 64 lowercase hex characters", error.Message);
    }

    [Fact]
    public void RejectsAMalformedIndexHash()
    {
        var game = new ModGameFingerprint(Hash, "abc", [new ModArchiveFingerprint("textures.arc", 10, Hash)]);
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(Manifest(supportedGame: game)));
        Assert.Contains("'supportedGame.indexSha256'", error.Message);
        Assert.Contains("must be 64 lowercase hex characters", error.Message);
    }

    [Fact]
    public void RejectsABlankArchiveName()
    {
        // The blank text guard is shared with title, author, version, assets[].category and
        // assets[].name, and the only thing that tells those cases apart is the field name in the
        // message. So the assertion is the archive's own field path - "archives" alone would also
        // be satisfied by the archive hash guard that follows it in the validator.
        var game = new ModGameFingerprint(Hash, OtherHash, [new ModArchiveFingerprint(" ", 10, Hash)]);
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(Manifest(supportedGame: game)));
        Assert.Contains("'supportedGame.archives[].name'", error.Message);
        Assert.Contains("cannot be blank", error.Message);
    }

    [Fact]
    public void RejectsANegativeArchiveLength()
    {
        var game = new ModGameFingerprint(Hash, OtherHash, [new ModArchiveFingerprint("textures.arc", -1, Hash)]);
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(Manifest(supportedGame: game)));
        Assert.Contains("negative length -1", error.Message);
        Assert.Contains("'textures.arc'", error.Message);
    }

    [Fact]
    public void RejectsAMalformedArchiveHash()
    {
        // The label names the archive rather than just the array, because with twenty archives
        // "archives[].sha256" does not say which one is malformed. The assertion pins the name
        // in place, so a label that dropped it turns this fact red - which is the only thing
        // keeping the two archive guards telling the user the same thing about their archives.
        var game = new ModGameFingerprint(Hash, OtherHash, [new ModArchiveFingerprint("textures.arc", 10, "abc")]);
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(Manifest(supportedGame: game)));
        Assert.Contains("'supportedGame.archives['textures.arc'].sha256'", error.Message);
        Assert.Contains("must be 64 lowercase hex characters", error.Message);
    }

    [Fact]
    public void RejectsAMalformedReplacementHash()
    {
        // The payload is derived from the malformed hash too, so the validator's payload-mismatch
        // guard cannot fire on this fixture even if the hash guard were removed. Asserting the
        // word "replacementSha256" would not do: that guard's message names the field as well.
        var asset = new ModAssetEntry("textures", "quickclaw_body", Hash, "abc", ModPackage.PayloadEntryName("abc"));
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(Manifest(assets: [asset])));
        Assert.Contains("'assets[].replacementSha256'", error.Message);
        Assert.Contains("must be 64 lowercase hex characters", error.Message);
    }

    [Fact]
    public void RejectsABlankDependencyOrConflict()
    {
        Assert.Contains("'dependencies[]'", Assert.Throws<ModPackageException>(
            () => ModManifestValidator.Validate(Manifest(dependencies: [" "]))).Message);
        Assert.Contains("'conflicts[]'", Assert.Throws<ModPackageException>(
            () => ModManifestValidator.Validate(Manifest(conflicts: [" "]))).Message);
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

    [Fact]
    public void AcceptsAManifestWithNoAssets()
    {
        // A mod that ships a runtime tweak and replaces no texture is a legal package, so a
        // "you must replace at least one asset" rule would break a real mod. Nothing forbids it
        // today; only a fact like this one notices if that is added, which is why a positive
        // permission needs coverage as much as a rejection does.
        ModManifestValidator.Validate(Manifest(assets: []));
    }

    [Fact]
    public void AcceptsAManifestWithNoArchives()
    {
        // Same reasoning, for the archive fingerprint: a package built against a game whose
        // archives are not fingerprinted is still readable, and refusing it would be a stricter
        // format than the spec promises.
        ModManifestValidator.Validate(Manifest(supportedGame: new ModGameFingerprint(Hash, OtherHash, [])));
    }

    [Fact]
    public void AnAssetNameMayCarrySpacesDotsCommasAndAmpersands()
    {
        // These four names are real, taken from the installed game's loose texture tree. A
        // character whitelist on assets[].name - an easy thing to add while tidying up - would
        // break every real package built from them, and no rejection fact would notice, because
        // a whitelist is tested by the thing it wrongly refuses. If a name is ever needed that is
        // not from the tree, it must be obviously synthetic rather than a plausible invention: a
        // made-up name is indistinguishable from a real one to every later reader, which is how a
        // non-existent filename reached the format doc once already.
        string[] names = ["b_kg_dirt overlay", "a_aj_trench_edge.no_alpha", "objects, dirigible, balloon", "harryface&pack"];
        ModManifest manifest = Manifest(assets: [.. names.Select(name => Asset(name: name))]);

        ModManifestValidator.Validate(manifest);

        // Byte for byte, not by field. A name is the one field the payload path does not hash, so
        // a serialiser that escaped, normalised or trimmed it would still pass validation - the
        // round trip is the only thing that shows the exact name survives.
        ModManifest restored = ModManifestJson.Deserialize(ModManifestJson.Serialize(manifest));
        Assert.Equal(names, restored.Assets.Select(asset => asset.Name).ToList());
        Assert.Equal(ModManifestJson.Serialize(manifest), ModManifestJson.Serialize(restored));
    }
}
