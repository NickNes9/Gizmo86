using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Catalog;
using Gizmo86.Core.Export;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public sealed class LiveExportTests
{
    [GameFact]
    public void CatalogCoversAllSixteenArchiveCategoriesAndFourStandaloneImages()
    {
        // Valid standalone images are recognized without archive entries or error notes.
        var fixture = GameFixture.Discover();
        var dataDirectory = Path.Combine(fixture.Root!, "Game", "data");
        var discoveries = GameDataCatalog.Discover(dataDirectory);

        Assert.Equal(20, discoveries.Count);
        Assert.All(discoveries, discovery => Assert.Null(discovery.Note));
        var images = discoveries.Where(d => d.IsStandaloneImage).ToArray();
        Assert.Equal(new[] { "Splash.arc", "brush.arc", "damp.arc", "fade.arc" },
            images.Select(d => d.Archive).Order(StringComparer.Ordinal));
        Assert.All(images, image =>
        {
            Assert.Equal(AssetCategory.ImagesCategory, image.Category);
            Assert.Empty(image.Entries);
        });

        string[] expected = ["Levels", "QuickDatas", "Characters", "Models", "Animations", "Fonts",
                             "Movies", "ParticleTypes", "Shaders", "Textures", "Sounds", "Binaries",
                             "Samples", "AudioStreams", "Scripts", "Datasets"];
        Assert.Equal(expected.Order(StringComparer.Ordinal),
            discoveries.Where(d => !d.IsStandaloneImage).Select(d => d.Category!).Order(StringComparer.Ordinal));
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
                new ExportOptions(WritePng: true, false, WriteManifest: true), category: "Textures", cancellationToken: TestContext.Current.CancellationToken);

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

    [GameFact]
    public void TheFourNonArchiveImagesExportByteIdenticalToTheInstall()
    {
        // The data-loss case, against the real files. All four are copies, so SHA-256 against the
        // install is the whole check: any re-encode, any truncation, any decode on the way out
        // changes it. Read-only on the install throughout - the exporter is handed the data
        // directory and opens it for reading, and every byte it writes lands under the temp root.
        var fixture = GameFixture.Discover();
        var dataDirectory = Path.Combine(fixture.Root!, "Game", "data");
        string outDirectory = Path.Combine(Path.GetTempPath(), "gizmo-live-images-" + Guid.NewGuid().ToString("N"));
        string[] images = ["brush.arc", "Splash.arc", "damp.arc", "fade.arc"];
        try
        {
            var artifacts = AssetExporter.Export(dataDirectory, outDirectory,
                new ExportOptions(WritePng: false, WriteDds: false), category: AssetCategory.ImagesCategory, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(images.Length, artifacts.Count);
            Assert.All(artifacts, a => Assert.Equal(ExportConversions.FormatRaw, a.Format));
            Assert.All(artifacts, a => Assert.Null(a.Conversion));

            foreach (string image in images)
            {
                var artifact = Assert.Single(artifacts, a => a.Archive == image);
                string installed = Path.Combine(dataDirectory, image);
                byte[] source = File.ReadAllBytes(installed);
                byte[] written = File.ReadAllBytes(Path.Combine(outDirectory, artifact.RelativePath));

                Assert.Equal(source, written);
                Assert.Equal(source.Length, artifact.Size);
                Assert.Equal(Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant(), artifact.Sha256);
                // The file is filed under its own name, extension and all: nothing here decodes
                // it, so there is nothing that would rename it.
                Assert.Equal($"{AssetCategory.ImagesCategory}/{image}", artifact.RelativePath);
            }
        }
        finally
        {
            if (Directory.Exists(outDirectory)) Directory.Delete(outDirectory, recursive: true);
        }
    }
}
