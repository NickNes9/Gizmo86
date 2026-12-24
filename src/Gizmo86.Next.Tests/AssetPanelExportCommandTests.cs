using System.Security.Cryptography;
using Gizmo86.Core.Export;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class AssetPanelExportCommandTests
{
    [Fact]
    public void SelectedArchiveAndCatalogScopesWriteOnlySelectedFormatsAndManifestTracksTheRun()
    {
        string? dataDirectory = Environment.GetEnvironmentVariable("GIZMO86_ASSET_COMMAND_DATA");
        string? outputRoot = Environment.GetEnvironmentVariable("GIZMO86_ASSET_COMMAND_OUTPUT");
        if (string.IsNullOrWhiteSpace(dataDirectory) || !Directory.Exists(dataDirectory))
            Assert.Skip("Set GIZMO86_ASSET_COMMAND_DATA to an isolated fixture's data folder.");
        if (string.IsNullOrWhiteSpace(outputRoot))
            Assert.Skip("Set GIZMO86_ASSET_COMMAND_OUTPUT to a new disposable output folder.");

        dataDirectory = Path.GetFullPath(dataDirectory);
        outputRoot = Path.GetFullPath(outputRoot);
        Assert.True(Directory.Exists(dataDirectory));
        Assert.False(Directory.Exists(outputRoot), "The test output root must be new; this test will not clear old output.");
        Directory.CreateDirectory(outputRoot);
        try
        {
            string[] expectedNames = ["Splash.arc", "brush.arc", "damp.arc", "fade.arc"];
            Func<IReadOnlyList<string>, bool> noPrompt = _ =>
                throw new InvalidOperationException("A new output should not prompt.");

            Assert.Throws<ArgumentException>(() => AssetPanelExportCommand.CreateOptions(_ => false));

            // A selected standalone file can be exported as original bytes only.
            string selectedRaw = Path.Combine(outputRoot, "selected-raw");
            var selectedScope = AssetPanelExportCommand.ResolveScope(0, "Images", "Splash.arc");
            var rawOnly = AssetPanelExportCommand.CreateOptions(index => index == 0, writeManifest: true);
            var selectedProgress = new List<ExportProgress>();
            IReadOnlyList<ExportArtifact> raw = AssetPanelExportCommand.Execute(dataDirectory, selectedRaw, rawOnly,
                selectedScope.Category, selectedScope.EntryName, null, null, noPrompt, TestContext.Current.CancellationToken,
                selectedProgress.Add);
            Assert.Collection(selectedProgress,
                progress => Assert.Equal((0, 1), (progress.Completed, progress.Total)),
                progress => Assert.Equal((1, 1), (progress.Completed, progress.Total)));
            ExportArtifact rawArtifact = Assert.Single(raw);
            Assert.Equal(ExportConversions.FormatRaw, rawArtifact.Format);
            string selectedRawPath = Path.Combine(selectedRaw, "Images", "Splash.arc");
            string selectedManifestPath = Path.Combine(selectedRaw, "manifest.json");
            Assert.True(File.Exists(selectedRawPath));
            ExportManifest selectedManifest = ExportManifestJson.Deserialize(File.ReadAllBytes(selectedManifestPath));
            Assert.Single(selectedManifest.Artifacts);
            File.WriteAllText(selectedRawPath, "selected-source-preserved-until-confirmed");
            File.WriteAllText(selectedManifestPath, "selected-manifest-preserved-until-confirmed");
            IReadOnlyList<string>? selectedConflicts = null;
            Assert.Throws<OperationCanceledException>(() => AssetPanelExportCommand.Execute(dataDirectory, selectedRaw, rawOnly,
                selectedScope.Category, selectedScope.EntryName, null, null,
                files => { selectedConflicts = files; return false; }, TestContext.Current.CancellationToken));
            Assert.Contains("Images/Splash.arc", selectedConflicts ?? [], StringComparer.Ordinal);
            Assert.Contains("manifest.json", selectedConflicts ?? [], StringComparer.Ordinal);
            Assert.Equal("selected-source-preserved-until-confirmed", File.ReadAllText(selectedRawPath));
            Assert.Equal("selected-manifest-preserved-until-confirmed", File.ReadAllText(selectedManifestPath));
            AssetPanelExportCommand.Execute(dataDirectory, selectedRaw, rawOnly, selectedScope.Category, selectedScope.EntryName,
                null, null, _ => true, TestContext.Current.CancellationToken);
            Assert.Equal(SHA256.HashData(File.ReadAllBytes(Path.Combine(dataDirectory, "Splash.arc"))),
                SHA256.HashData(File.ReadAllBytes(selectedRawPath)));
            Assert.Single(ExportManifestJson.Deserialize(File.ReadAllBytes(selectedManifestPath)).Artifacts);

            // A conversion-only request must not silently add the raw source as a fallback.
            string selectedPng = Path.Combine(outputRoot, "selected-png");
            var pngOnly = AssetPanelExportCommand.CreateOptions(index => index == 1);
            IReadOnlyList<ExportArtifact> converted = AssetPanelExportCommand.Execute(dataDirectory, selectedPng, pngOnly,
                selectedScope.Category, selectedScope.EntryName, null, null, noPrompt, TestContext.Current.CancellationToken);
            Assert.Equal(ExportConversions.FormatPng, Assert.Single(converted).Format);
            Assert.True(File.Exists(Path.Combine(selectedPng, "Images", "Splash.png")));
            Assert.False(File.Exists(Path.Combine(selectedPng, "Images", "Splash.arc")));

            // Current archive scope (the standalone Images archive group) emits only raw for all four files.
            string archiveOutput = Path.Combine(outputRoot, "archive-raw");
            var archiveScope = AssetPanelExportCommand.ResolveScope(1, "Images", "Splash.arc");
            IReadOnlyList<ExportArtifact> archive = AssetPanelExportCommand.Execute(dataDirectory, archiveOutput, rawOnly,
                archiveScope.Category, archiveScope.EntryName, null, null, noPrompt, TestContext.Current.CancellationToken);
            Assert.Equal(4, archive.Count);
            Assert.All(archive, artifact => Assert.Equal(ExportConversions.FormatRaw, artifact.Format));
            ExportManifest archiveManifest = ExportManifestJson.Deserialize(File.ReadAllBytes(Path.Combine(archiveOutput, "manifest.json")));
            Assert.Equal(4, archiveManifest.Artifacts.Count);
            string archiveRawPath = Path.Combine(archiveOutput, "Images", "Splash.arc");
            string archiveManifestPath = Path.Combine(archiveOutput, "manifest.json");
            File.WriteAllText(archiveRawPath, "archive-source-preserved-until-confirmed");
            File.WriteAllText(archiveManifestPath, "archive-manifest-preserved-until-confirmed");
            IReadOnlyList<string>? archiveConflicts = null;
            Assert.Throws<OperationCanceledException>(() => AssetPanelExportCommand.Execute(dataDirectory, archiveOutput, rawOnly,
                archiveScope.Category, archiveScope.EntryName, null, null,
                files => { archiveConflicts = files; return false; }, TestContext.Current.CancellationToken));
            Assert.Contains("Images/Splash.arc", archiveConflicts ?? [], StringComparer.Ordinal);
            Assert.Contains("manifest.json", archiveConflicts ?? [], StringComparer.Ordinal);
            Assert.Equal("archive-source-preserved-until-confirmed", File.ReadAllText(archiveRawPath));
            Assert.Equal("archive-manifest-preserved-until-confirmed", File.ReadAllText(archiveManifestPath));
            AssetPanelExportCommand.Execute(dataDirectory, archiveOutput, rawOnly, archiveScope.Category, archiveScope.EntryName,
                null, null, _ => true, TestContext.Current.CancellationToken);
            Assert.Equal(SHA256.HashData(File.ReadAllBytes(Path.Combine(dataDirectory, "Splash.arc"))),
                SHA256.HashData(File.ReadAllBytes(archiveRawPath)));
            Assert.Equal(4, ExportManifestJson.Deserialize(File.ReadAllBytes(archiveManifestPath)).Artifacts.Count);

            // Catalog scope writes only the requested mixed formats and records exact output hashes.
            string catalogOutput = Path.Combine(outputRoot, "catalog-mixed");
            var mixedWithManifest = AssetPanelExportCommand.CreateOptions(index => index is 0 or 1, writeManifest: true);
            var catalogScope = AssetPanelExportCommand.ResolveScope(2, "Images", "Splash.arc");
            IReadOnlyList<ExportArtifact> catalog = AssetPanelExportCommand.Execute(dataDirectory, catalogOutput,
                mixedWithManifest, catalogScope.Category, catalogScope.EntryName, null, null, noPrompt,
                TestContext.Current.CancellationToken);
            Assert.Equal(8, catalog.Count);
            Assert.Equal(expectedNames.Order(StringComparer.OrdinalIgnoreCase),
                Directory.EnumerateFiles(Path.Combine(catalogOutput, "Images"), "*.arc")
                    .Select(Path.GetFileName).Order(StringComparer.OrdinalIgnoreCase));
            Assert.Equal(expectedNames.Order(StringComparer.OrdinalIgnoreCase),
                Directory.EnumerateFiles(Path.Combine(catalogOutput, "Images"), "*.png")
                    .Select(path => Path.GetFileNameWithoutExtension(path) + ".arc").Order(StringComparer.OrdinalIgnoreCase));
            ExportManifest manifest = ExportManifestJson.Deserialize(File.ReadAllBytes(Path.Combine(catalogOutput, "manifest.json")));
            Assert.Equal(catalog.Count, manifest.Artifacts.Count);
            foreach (ExportArtifact artifact in catalog)
            {
                string path = Path.Combine(catalogOutput, artifact.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                Assert.True(File.Exists(path));
                Assert.Equal(artifact.Sha256, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant());
            }

            // Overwrite detection includes both asset paths and the manifest; cancellation preserves both.
            string sourceCollision = Path.Combine(catalogOutput, "Images", "Splash.arc");
            File.WriteAllText(sourceCollision, "preserve-source-until-confirmed");
            string manifestCollision = Path.Combine(catalogOutput, "manifest.json");
            File.WriteAllText(manifestCollision, "preserve-manifest-until-confirmed");
            IReadOnlyList<string>? prompted = null;
            Assert.Throws<OperationCanceledException>(() => AssetPanelExportCommand.Execute(dataDirectory, catalogOutput,
                mixedWithManifest, catalogScope.Category, catalogScope.EntryName, null, null,
                files => { prompted = files; return false; }, TestContext.Current.CancellationToken));
            Assert.Contains("Images/Splash.arc", prompted ?? [], StringComparer.Ordinal);
            Assert.Contains("manifest.json", prompted ?? [], StringComparer.Ordinal);
            Assert.Equal("preserve-source-until-confirmed", File.ReadAllText(sourceCollision));
            Assert.Equal("preserve-manifest-until-confirmed", File.ReadAllText(manifestCollision));

            IReadOnlyList<ExportArtifact> replaced = AssetPanelExportCommand.Execute(dataDirectory, catalogOutput,
                mixedWithManifest, catalogScope.Category, catalogScope.EntryName, null, null,
                files => files.Contains("Images/Splash.arc", StringComparer.Ordinal) &&
                    files.Contains("manifest.json", StringComparer.Ordinal), TestContext.Current.CancellationToken);
            Assert.Equal(8, replaced.Count);
            Assert.Equal(SHA256.HashData(File.ReadAllBytes(Path.Combine(dataDirectory, "Splash.arc"))),
                SHA256.HashData(File.ReadAllBytes(sourceCollision)));
            ExportManifest updated = ExportManifestJson.Deserialize(File.ReadAllBytes(manifestCollision));
            Assert.Equal(replaced.Count, updated.Artifacts.Count);
        }
        finally
        {
            Directory.Delete(outputRoot, recursive: true);
        }
    }
}
