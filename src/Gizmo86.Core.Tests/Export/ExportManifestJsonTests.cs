using System.Text;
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
            new ExportArtifact("Fonts", "fonts.arc", "systemfont", ExportConversions.FormatJpeg,
                "Fonts/systemfont.jpg", 200, Sha64, "87764092", ExportConversions.Jpeg, true),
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
        "{\"category\":\"Fonts\",\"archive\":\"fonts.arc\",\"entryName\":\"systemfont\"," +
        "\"format\":\"jpeg\",\"relativePath\":\"Fonts/systemfont.jpg\",\"size\":200,\"sha256\":\"" + Sha64 + "\"," +
        "\"storedCrc\":\"87764092\",\"conversion\":\"gizmo86-jpeg-1\",\"alphaDropped\":true}]}";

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
}
