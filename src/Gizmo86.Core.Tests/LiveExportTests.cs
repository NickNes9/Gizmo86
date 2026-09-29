using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Catalog;
using Gizmo86.Core.Export;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public sealed class LiveExportTests
{
    [GameFact]
    public void CatalogCoversAllSixteenCategoriesAndSkipsTheImages()
    {
        var fixture = GameFixture.Discover();
        var dataDirectory = Path.Combine(fixture.Root!, "Game", "data");
        var discoveries = GameDataCatalog.Discover(dataDirectory);

        Assert.Equal(20, discoveries.Count);
        Assert.Equal(16, discoveries.Count(d => d.Note is null));
        Assert.Equal(4, discoveries.Count(d => d.Note is not null));

        string[] expected = ["Levels", "QuickDatas", "Characters", "Models", "Animations", "Fonts",
                             "Movies", "ParticleTypes", "Shaders", "Textures", "Sounds", "Binaries",
                             "Samples", "AudioStreams", "Scripts", "Datasets"];
        Assert.Equal(expected.Order(StringComparer.Ordinal).ToArray(),
                     discoveries.Where(d => d.Category is not null).Select(d => d.Category!).Order(StringComparer.Ordinal).ToArray());

        // Real names, so the total is the archive-entry census: 16,322 (Movies ships 0 entries on PC).
        Assert.Equal(16_322, discoveries.Sum(d => d.Entries.Count));
        Assert.DoesNotContain(discoveries.SelectMany(d => d.Entries), e =>
            e.EntryName.Length == 8 && e.EntryName.All(Uri.IsHexDigit) && e.EntryName == e.StoredCrc.ToString("X8"));
    }

    [GameFact]
    public void WholeTexturesCategoryExportsRawAndPng()
    {
        var fixture = GameFixture.Discover();
        var dataDirectory = Path.Combine(fixture.Root!, "Game", "data");
        string outDirectory = Path.Combine(Path.GetTempPath(), "gizmo-live-export-" + Guid.NewGuid().ToString("N"));
        try
        {
            var artifacts = AssetExporter.Export(dataDirectory, outDirectory,
                new ExportOptions(WritePng: true, false, false, false), category: "Textures");

            int raw = artifacts.Count(a => a.Format == ExportConversions.FormatRaw);
            int png = artifacts.Count(a => a.Format == ExportConversions.FormatPng);
            Assert.Equal(1_703, raw);
            Assert.Equal(1_703, png);
            Assert.Equal(raw + png, artifacts.Count);

            var manifest = ExportManifestJson.Deserialize(File.ReadAllBytes(Path.Combine(outDirectory, "manifest.json")));
            Assert.Equal(artifacts.Count, manifest.Artifacts.Count);
            Assert.All(artifacts, a => Assert.True(File.Exists(Path.Combine(outDirectory, a.RelativePath))));

            var body = artifacts.Single(a => a.EntryName == "quickclaw_body" && a.Format == ExportConversions.FormatRaw);
            byte[] rawBytes = File.ReadAllBytes(Path.Combine(outDirectory, body.RelativePath));
            Assert.Equal(Convert.ToHexString(SHA256.HashData(rawBytes)).ToLowerInvariant(), body.Sha256);

            // The PNG preview is checked against the archive's own decoded pixels: PNG is lossless,
            // decode is deterministic (already pinned by TxflCodec parity tests), so equality proves
            // the exported preview shows exactly what the game would.
            var pngArtifact = artifacts.Single(a => a.EntryName == "quickclaw_body" && a.Format == ExportConversions.FormatPng);
            var (w, h, decoded) = TestPngReader.Read(Path.Combine(outDirectory, pngArtifact.RelativePath));
            var texture = TxflCodec.Decode(rawBytes);
            Assert.Equal((texture.Header.Width, texture.Header.Height), (w, h));
            Assert.Equal(texture.Rgba32, decoded);
        }
        finally
        {
            if (Directory.Exists(outDirectory)) Directory.Delete(outDirectory, recursive: true);
        }
    }
}
