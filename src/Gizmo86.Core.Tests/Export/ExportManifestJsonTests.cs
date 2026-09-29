using System.Text;
using System.Text.Json;
using Gizmo86.Core.Export;

namespace Gizmo86.Core.Tests.Export;

public sealed class ExportManifestJsonTests
{
    private const string Sha64 = "abc123def456abc123def456abc123def456abc123def456abc123def456abcd";

    private static ExportManifest Sample() => new(
        ExportManifestJson.SchemaVersion,
        ExportManifestJson.ExportVersion,
        new ExportSource("C:/Game/data"),
        [
            new ExportArtifact("Textures", "textures.arc", "quickclaw_body", ExportConversions.FormatRaw,
                "Textures/quickclaw_body", 123, Sha64, "5BD8A6CC", null, false),
            new ExportArtifact("Textures", "textures.arc", "quickclaw_body", ExportConversions.FormatPng,
                "Textures/quickclaw_body.png", 456, Sha64, "5BD8A6CC", ExportConversions.Raster, false),
            new ExportArtifact("Textures", "textures.arc", "quickclaw_body", ExportConversions.FormatDds,
                "Textures/quickclaw_body.dds", 200, Sha64, "5BD8A6CC", ExportConversions.Dds, false),
        ]);

    private const string ExpectedBytes =
        "{\"schemaVersion\":1,\"exportVersion\":\"gizmo86-export-1\"," +
        "\"source\":{\"dataDirectory\":\"C:/Game/data\"}," +
        "\"artifacts\":[" +
        "{\"category\":\"Textures\",\"archive\":\"textures.arc\",\"entryName\":\"quickclaw_body\"," +
        "\"format\":\"raw\",\"relativePath\":\"Textures/quickclaw_body\",\"size\":123,\"sha256\":\"" + Sha64 + "\"," +
        "\"storedCrc\":\"5BD8A6CC\",\"conversion\":null,\"alphaDropped\":false}," +
        "{\"category\":\"Textures\",\"archive\":\"textures.arc\",\"entryName\":\"quickclaw_body\"," +
        "\"format\":\"png\",\"relativePath\":\"Textures/quickclaw_body.png\",\"size\":456,\"sha256\":\"" + Sha64 + "\"," +
        "\"storedCrc\":\"5BD8A6CC\",\"conversion\":\"gizmo86-image-1\",\"alphaDropped\":false}," +
        "{\"category\":\"Textures\",\"archive\":\"textures.arc\",\"entryName\":\"quickclaw_body\"," +
        "\"format\":\"dds\",\"relativePath\":\"Textures/quickclaw_body.dds\",\"size\":200,\"sha256\":\"" + Sha64 + "\"," +
        "\"storedCrc\":\"5BD8A6CC\",\"conversion\":\"gizmo86-dds-1\",\"alphaDropped\":false}]}";

    [Fact]
    public void SerializesToTheCanonicalLiteral()
    {
        byte[] bytes = ExportManifestJson.Serialize(Sample());
        Assert.Equal(ExpectedBytes, Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void SerializationIsDeterministic()
    {
        Assert.Equal(ExportManifestJson.Serialize(Sample()), ExportManifestJson.Serialize(Sample()));
    }

    [Fact]
    public void RoundTripsThroughDeserialize()
    {
        // Not Assert.Equal(Sample(), restored): record equality on ExportManifest.Artifacts
        // compares the IReadOnlyList BY REFERENCE, and deserialisation always produces a fresh
        // list, so that assert fails on correct code. Compare field by field, and the artifacts
        // element-wise - ExportArtifact is a record too, so its elements do compare by value.
        ExportManifest sample = Sample();
        ExportManifest restored = ExportManifestJson.Deserialize(ExportManifestJson.Serialize(sample));
        Assert.Equal(sample.SchemaVersion, restored.SchemaVersion);
        Assert.Equal(sample.ExportVersion, restored.ExportVersion);
        Assert.Equal(sample.Source, restored.Source);
        Assert.Equal(sample.Artifacts.ToArray(), restored.Artifacts.ToArray());
    }

    [Fact]
    public void FieldOrderIsDeclarationOrderNotAlphabetical()
    {
        // The canonical literal is the contract; a serializer that reorders (e.g. sorts by name,
        // or writes "source" last) fails SerializesToTheCanonicalLiteral. This test pins the
        // record field order directly so the failure message names the field.
        const string prefix = "{\"schemaVersion\":1,\"exportVersion\":\"gizmo86-export-1\",\"source\":";
        string json = Encoding.UTF8.GetString(ExportManifestJson.Serialize(Sample()));
        Assert.StartsWith(prefix, json);
    }

    // The read boundary ------------------------------------------------------------
    //
    // A manifest is read back off disk, and a consumer joins relativePath onto an output
    // directory and re-hashes the file it finds there, so every field below is a claim the
    // reader acts on rather than a value it merely reports. Each test here is a shape the
    // serializer can never produce, and each message has to name the value that was rejected:
    // "invalid manifest" tells the reader nothing about which of a hundred fields is wrong.

    // One artifact with the canonical shape, so a test below varies exactly one field and the
    // difference between a rejected manifest and a valid one is the value in the failure.
    private static string ArtifactJson(
        string relativePath = "Textures/quickclaw_body", string sha256 = Sha64,
        string storedCrc = "5BD8A6CC", long size = 123)
        => "{\"category\":\"Textures\",\"archive\":\"textures.arc\",\"entryName\":\"quickclaw_body\"," +
           "\"format\":\"raw\",\"relativePath\":\"" + relativePath + "\",\"size\":" + size +
           ",\"sha256\":\"" + sha256 + "\",\"storedCrc\":\"" + storedCrc +
           "\",\"conversion\":null,\"alphaDropped\":false}";

    private static byte[] ManifestJson(string artifacts, int schemaVersion = ExportManifestJson.SchemaVersion)
        => Encoding.UTF8.GetBytes(
            "{\"schemaVersion\":" + schemaVersion +
            ",\"exportVersion\":\"" + ExportManifestJson.ExportVersion + "\"" +
            ",\"source\":{\"dataDirectory\":\"C:/Game/data\"}" +
            ",\"artifacts\":" + artifacts + "}");

    private static byte[] ValidManifestJson => ManifestJson("[" + ArtifactJson() + "]");

    [Fact]
    public void AcceptsAManifestThisBuildCanInterpret()
    {
        // The mirror of every test below: the gate must reject what it cannot read without
        // rejecting what it wrote. This is the same document Serialize produced.
        var manifest = ExportManifestJson.Deserialize(ValidManifestJson);
        var artifact = Assert.Single(manifest.Artifacts);
        Assert.Equal("Textures/quickclaw_body", artifact.RelativePath);
    }

    [Fact]
    public void RejectsMalformedJson()
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            ExportManifestJson.Deserialize(Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"artifacts\":[")));

        Assert.Contains("not valid JSON", error.Message);
        Assert.IsType<JsonException>(error.InnerException);   // the parser's own account of where
    }

    [Fact]
    public void RejectsAForeignSchemaVersion()
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            ExportManifestJson.Deserialize(ManifestJson("[]", schemaVersion: 99)));

        Assert.Contains("99", error.Message);                 // what the file declared...
        Assert.Contains(ExportManifestJson.SchemaVersion.ToString(), error.Message);   // ...and what is required
    }

    [Fact]
    public void RejectsANullSource()
    {
        // "source": null satisfies the compiler's non-nullable record and still nulls the
        // property at runtime, which a consumer then dereferences.
        var error = Assert.Throws<InvalidDataException>(() => ExportManifestJson.Deserialize(
            Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"exportVersion\":\"gizmo86-export-1\"," +
                                   "\"source\":null,\"artifacts\":[]}")));

        Assert.Contains("source", error.Message);
    }

    [Fact]
    public void RejectsNullArtifacts()
    {
        var error = Assert.Throws<InvalidDataException>(() => ExportManifestJson.Deserialize(
            Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"exportVersion\":\"gizmo86-export-1\"," +
                                   "\"source\":{\"dataDirectory\":\"C:/Game/data\"},\"artifacts\":null}")));

        Assert.Contains("artifacts", error.Message);
    }

    [Fact]
    public void RejectsANullArtifactEntry()
    {
        // A null ELEMENT is a different statement from a null collection: "artifacts": null could
        // mean "none", but [null] means "an artifact that is null", and reporting the wrong one
        // sends the reader looking for a missing field instead of a malformed entry.
        var error = Assert.Throws<InvalidDataException>(() =>
            ExportManifestJson.Deserialize(ManifestJson("[null]")));

        Assert.Contains("null entry", error.Message);
    }

    [Fact]
    public void RejectsAnEmptyRelativePath()
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            ExportManifestJson.Deserialize(ManifestJson("[" + ArtifactJson(relativePath: "") + "]")));

        Assert.Contains("relativePath", error.Message);
    }

    [Fact]
    public void RejectsARootedRelativePath()
    {
        // Path.Combine(outputDirectory, "C:/elsewhere") IS "C:/elsewhere": a rooted second
        // argument discards the first, so this is the one field a consumer cannot sanity-check
        // after the fact - it has to be refused here or not at all.
        var error = Assert.Throws<InvalidDataException>(() =>
            ExportManifestJson.Deserialize(ManifestJson("[" + ArtifactJson(relativePath: "C:/elsewhere") + "]")));

        Assert.Contains("C:/elsewhere", error.Message);
    }

    [Fact]
    public void RejectsARelativePathThatClimbsOutOfTheExportDirectory()
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            ExportManifestJson.Deserialize(ManifestJson("[" + ArtifactJson(relativePath: "../elsewhere") + "]")));

        Assert.Contains("../elsewhere", error.Message);
    }

    [Fact]
    public void RejectsATruncatedSha256()
    {
        // The producer writes 64 lowercase hex digits; a 63-character hash is the shape a
        // truncation or a wrong slicing produces, and it is what a consumer would then compare
        // a re-hashed file against and never match.
        var error = Assert.Throws<InvalidDataException>(() =>
            ExportManifestJson.Deserialize(ManifestJson("[" + ArtifactJson(sha256: Sha64[..63]) + "]")));

        Assert.Contains(Sha64[..63], error.Message);
    }

    [Fact]
    public void RejectsAnUppercaseSha256()
    {
        // Same value, other case. The comparison a consumer makes is a case-sensitive one against
        // the lowercase hex its own hash library produces, so this fails at the first artifact.
        var error = Assert.Throws<InvalidDataException>(() =>
            ExportManifestJson.Deserialize(ManifestJson("[" + ArtifactJson(sha256: Sha64.ToUpperInvariant()) + "]")));

        Assert.Contains(Sha64.ToUpperInvariant(), error.Message);
    }

    [Fact]
    public void RejectsALowercaseStoredCrc()
    {
        // The stored CRC is 8 uppercase hex, which is how the archive table spells it
        // (entry.StoredCrc.ToString("X8")). Lowercase is the same number in another spelling, so
        // the reader refuses it rather than quietly accepting two spellings of one field.
        var error = Assert.Throws<InvalidDataException>(() =>
            ExportManifestJson.Deserialize(ManifestJson("[" + ArtifactJson(storedCrc: "5bd8a6cc") + "]")));

        Assert.Contains("5bd8a6cc", error.Message);
    }

    [Fact]
    public void RejectsANegativeSize()
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            ExportManifestJson.Deserialize(ManifestJson("[" + ArtifactJson(size: -5) + "]")));

        Assert.Contains("-5", error.Message);
    }
}
