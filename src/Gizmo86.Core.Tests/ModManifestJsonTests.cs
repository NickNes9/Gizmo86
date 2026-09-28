using System.Text;
using Gizmo86.Core.Packages;

namespace Gizmo86.Core.Tests;

public class ModManifestJsonTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static ModManifest Manifest(IReadOnlyList<ModAssetEntry>? assets = null) =>
        new(
            ModPackage.SchemaVersion,
            "A mod",
            "Someone",
            "1.0.0",
            new ModGameFingerprint(Hash, Hash, []),
            assets ?? [],
            [],
            [],
            null);

    [Fact]
    public void SerializedBytesHaveTheExactCanonicalShape()
    {
        var manifest = Manifest([new ModAssetEntry("textures", "quickclaw_body", Hash, Hash, ModPackage.PayloadEntryName(Hash))]);
        string json = Encoding.UTF8.GetString(ModManifestJson.Serialize(manifest));

        // The whole determinism argument for the manifest rests on this exact byte layout, so it
        // is asserted as a literal rather than compared against a re-serialisation.
        Assert.Equal(
            "{\"schemaVersion\":1,\"title\":\"A mod\",\"author\":\"Someone\",\"version\":\"1.0.0\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[]}," +
            "\"assets\":[{\"category\":\"textures\",\"name\":\"quickclaw_body\",\"originalSha256\":\"" + Hash + "\"," +
            "\"replacementSha256\":\"" + Hash + "\",\"payload\":\"payloads/" + Hash + "\"}]," +
            "\"dependencies\":[],\"conflicts\":[],\"runtimeSettings\":null}",
            json);
        Assert.DoesNotContain('\n', json);
        Assert.DoesNotContain('\r', json);
    }

    [Fact]
    public void RoundTripsEveryField()
    {
        var original = Manifest([new ModAssetEntry("textures", "a name with spaces", Hash, Hash, ModPackage.PayloadEntryName(Hash))])
            with
            {
                SupportedGame = new ModGameFingerprint(Hash, Hash, [new ModArchiveFingerprint("textures.arc", 42, Hash)]),
                Dependencies = ["another-mod"],
                Conflicts = ["rival-mod"],
                RuntimeSettings = "{\"gamma\":1.5}",
            };

        var restored = ModManifestJson.Deserialize(ModManifestJson.Serialize(original));

        Assert.Equal(original.SchemaVersion, restored.SchemaVersion);
        Assert.Equal(original.Title, restored.Title);
        Assert.Equal(original.Author, restored.Author);
        Assert.Equal(original.Version, restored.Version);
        Assert.Equal(original.SupportedGame.ExecutableSha256, restored.SupportedGame.ExecutableSha256);
        Assert.Equal(original.SupportedGame.IndexSha256, restored.SupportedGame.IndexSha256);
        ModArchiveFingerprint archive = Assert.Single(restored.SupportedGame.Archives);
        Assert.Equal("textures.arc", archive.Name);
        Assert.Equal(42, archive.Length);
        Assert.Equal(Hash, archive.Sha256);
        ModAssetEntry asset = Assert.Single(restored.Assets);
        Assert.Equal("a name with spaces", asset.Name);
        Assert.Equal(ModPackage.PayloadEntryName(Hash), asset.Payload);
        Assert.Equal(["another-mod"], restored.Dependencies);
        Assert.Equal(["rival-mod"], restored.Conflicts);
        Assert.Equal("{\"gamma\":1.5}", restored.RuntimeSettings);
    }

    [Fact]
    public void IgnoresUnknownProperties()
    {
        // Forward compatibility: a newer producer may add fields within a schema version this
        // reader does not know, and that must not make the package unreadable.
        const string json =
            "{\"schemaVersion\":1,\"title\":\"A\",\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[]}," +
            "\"assets\":[],\"dependencies\":[],\"conflicts\":[],\"somethingNew\":{\"a\":1}}";

        var manifest = ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(json));
        Assert.Equal("A", manifest.Title);
    }

    [Fact]
    public void RejectsMalformedJson()
    {
        var error = Assert.Throws<ModPackageException>(
            () => ModManifestJson.Deserialize(Encoding.UTF8.GetBytes("{ not json")));

        // "not valid JSON", not merely "manifest": that word appears in three sibling
        // Deserialize messages, so an assertion on it alone would be satisfied by the wrong guard -
        // which is the whole reason the format doc can claim every rejection is asserted on its
        // message rather than on its type.
        Assert.Contains("not valid JSON", error.Message);
    }

    [Fact]
    public void RejectsUnsupportedSchemaVersion()
    {
        const string json =
            "{\"schemaVersion\":99,\"title\":\"A\",\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[]}," +
            "\"assets\":[],\"dependencies\":[],\"conflicts\":[]}";

        var error = Assert.Throws<ModPackageException>(() => ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(json)));
        Assert.Contains("schemaVersion 99", error.Message);

        // The required half is interpolated rather than hardcoded, so a legitimate schema bump
        // does not fail this fact. 99 stays hardcoded above because it is the deliberately
        // unsupported value, not one the format can ever move to.
        Assert.Contains($"but this build requires {ModPackage.SchemaVersion}", error.Message);
    }

    [Fact]
    public void NormalisesNullCollectionsAndStringsInsteadOfThrowingNullReference()
    {
        // A JSON manifest can say "assets": null even though the record's parameters are
        // non-nullable. The boundary repairs that so every downstream guard sees a well-formed
        // value, and the spec's promise that every rejection is a ModPackageException holds.
        const string nullAssets =
            "{\"schemaVersion\":1,\"title\":\"A\",\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[]}," +
            "\"assets\":null,\"dependencies\":[],\"conflicts\":[]}";
        ModManifest fromNullAssets = ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(nullAssets));
        Assert.Empty(fromNullAssets.Assets);
        ModManifestValidator.Validate(fromNullAssets);

        // A null required string is normalised to empty. Deserialize does not validate fields -
        // that is the validator's job - so the fact pins the normalisation, then hands the
        // manifest to the validator and asserts the guard reports it by name. Asserting the exact
        // exception type is the point: NullReferenceException here would be the defect this fact
        // exists to prevent.
        const string nullTitle =
            "{\"schemaVersion\":1,\"title\":null,\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[]}," +
            "\"assets\":[],\"dependencies\":[],\"conflicts\":[]}";
        ModManifest fromNullTitle = ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(nullTitle));
        Assert.Equal(string.Empty, fromNullTitle.Title);
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(fromNullTitle));
        Assert.Contains("title", error.Message);
    }

    [Fact]
    public void NormalisesANullSupportedGameObject()
    {
        // "supportedGame": null is a null OBJECT, not a null member of one, and normalising only
        // the members would dereference it and throw NullReferenceException - the exact
        // stack-trace-on-hostile-input outcome the normalisation exists to prevent, and a .TNT is
        // a file a user can hand the app. It becomes an empty fingerprint, so the existing hash
        // guard rejects it by name.
        const string nullGame =
            "{\"schemaVersion\":1,\"title\":\"A\",\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":null,\"assets\":[],\"dependencies\":[],\"conflicts\":[]}";
        ModManifest fromNullGame = ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(nullGame));
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(fromNullGame));
        Assert.Contains("executableSha256", error.Message);
    }

    [Fact]
    public void RejectsANullElementInsideACollection()
    {
        // A null collection is leniency - "assets": null can mean "none". A null ELEMENT is a
        // different statement: [null] is not "no assets", it is "an asset that is null". These are
        // rejected at the boundary naming the shape, rather than substituted with an empty record
        // that would make the validator report the wrong problem.
        const string nullAsset =
            "{\"schemaVersion\":1,\"title\":\"A\",\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[]}," +
            "\"assets\":[null],\"dependencies\":[],\"conflicts\":[]}";
        var assetError = Assert.Throws<ModPackageException>(
            () => ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(nullAsset)));
        Assert.Contains("null entry", assetError.Message);
        Assert.Contains("assets", assetError.Message);

        const string nullArchive =
            "{\"schemaVersion\":1,\"title\":\"A\",\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[null]}," +
            "\"assets\":[],\"dependencies\":[],\"conflicts\":[]}";
        var archiveError = Assert.Throws<ModPackageException>(
            () => ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(nullArchive)));
        Assert.Contains("null entry", archiveError.Message);
        Assert.Contains("archives", archiveError.Message);
    }

    [Fact]
    public void RejectsANullHashInsideAnElement()
    {
        // A null hash inside a present element is normalised to empty and then rejected by the
        // existing hash guard, which names the field - the same treatment as a null top-level
        // string, and needing no new guard.
        const string nullHash =
            "{\"schemaVersion\":1,\"title\":\"A\",\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[]}," +
            "\"assets\":[{\"category\":\"textures\",\"name\":\"x\",\"originalSha256\":null," +
            "\"replacementSha256\":\"" + Hash + "\",\"payload\":\"payloads/" + Hash + "\"}]," +
            "\"dependencies\":[],\"conflicts\":[]}";
        var manifest = ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(nullHash));
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(manifest));
        Assert.Contains("originalSha256", error.Message);
    }

    [Fact]
    public void RejectsAManifestThatIsJsonNull()
    {
        // A document of literal null deserialises to a null ModManifest, which is not a manifest
        // at all. Asserting the whole message rather than the word "manifest", which the
        // malformed-JSON guard's message also contains, so this fact cannot pass because some
        // other guard fired.
        var error = Assert.Throws<ModPackageException>(
            () => ModManifestJson.Deserialize(Encoding.UTF8.GetBytes("null")));
        Assert.Contains("The manifest is empty", error.Message);
        Assert.Contains("needs a manifest object", error.Message);

        // The message names no file, and cannot: this boundary takes a byte span, so it has no
        // path to name. A user who points `package inspect` at the wrong file is told which by
        // the reader, which is the layer that has the path.
    }

    [Fact]
    public void EscapesHtmlSensitiveCharactersBecauseTheEncoderIsPartDeterminism()
    {
        // The sixth determinism control, and the only one with no fact that detects its removal.
        // JavaScriptEncoder.Default escapes & as &, so an asset named after the real
        // harryface&pack serialises to 634 bytes; under UnsafeRelaxedJsonEscaping the same
        // manifest is 629 bytes and every package containing a real ampersand name changes.
        // Nothing else in the suite notices, because every other canonical-bytes fact uses
        // quickclaw_body - no HTML-sensitive character - and the round-trip facts compare these
        // options against themselves rather than against a fixed expectation.
        byte[] bytes = ModManifestJson.Serialize(Manifest(assets:
        [
            new ModAssetEntry("textures", "harryface&pack", Hash, Hash, ModPackage.PayloadEntryName(Hash)),
        ]));

        string json = Encoding.UTF8.GetString(bytes);
        Assert.Contains("\\u0026", json);
        Assert.DoesNotContain("harryface&pack", json);

        // And the exact length, so the fact fails whichever way the encoder is changed. 648 is this
        // fixture's value, not a constant of the format - the two assertions above are what pin the
        // encoder, and this one would additionally catch a change to the surrounding shape.
        Assert.Equal(648, bytes.Length);
    }
}
