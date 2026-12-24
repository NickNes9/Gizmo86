using System.IO.Compression;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Mods;
using static Gizmo86.Core.Tests.ArcBytes;

namespace Gizmo86.Core.Tests;

public sealed class TreasureScaleLaunchPlannerTests
{
    [Fact]
    public void MixedPackageStagesOrdinaryMoveBeforeCloneAndCleansOnlyScratch()
    {
        string root = Directory.CreateTempSubdirectory("gizmo-plan-test-").FullName;
        try
        {
            string source = Directory.CreateDirectory(Path.Combine(root, "source")).FullName;
            string scratch = Directory.CreateDirectory(Path.Combine(root, "scratch")).FullName;
            byte[] model = PcTreasureModelCloneTests.Model(), level = PcTreasureModelCloneTests.Level();
            const uint modelKey = 0x816D97BF, levelKey = 0x23456789;
            byte[] bundle = Concat(new byte[9], U32(2), AsciiZ("Target"),
                AsciiZ("Models"), U32(1), U32(modelKey), U32((uint)model.Length), U32(0), model,
                AsciiZ("Levels"), U32(1), U32(levelKey), U32((uint)level.Length), U32(0), level);
            void Archive(string name, string entry, uint key, byte[] data, int alignment)
            {
                using var stream = File.Create(Path.Combine(source, name));
                ArcArchiveWriter.Write(stream, [new(entry, data.Length, key, 123)], alignment,
                    _ => new MemoryStream(data, writable: false));
            }
            Archive("models.arc", "KH_Collect_Idol", modelKey, model, 1);
            Archive("levels.arc", "a03", levelKey, level, 1);
            Archive("datasets.arc", "Target", 123, bundle, 4096);
            var originals = Directory.GetFiles(source).ToDictionary(p => p, File.ReadAllBytes);
            string package = Path.Combine(root, "mixed.croc");
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            using (var zip = ZipFile.Open(package, ZipArchiveMode.Create))
            {
                var manifest = new CrocModManifest(CrocModPackage.FormatId, 2, "mixed", "Mixed", "1.0", "Local",
                    "Synthetic", "pitfall-pc", 0, null, [
                        new("treasure-scale", "scale", "levels.arc/a03", "levels/a03/treasure-scale-test.json", null,
                            Convert.ToHexString(SHA256.HashData(level))),
                        new("placements", "move", "levels.arc/a03", "levels/a03/moves.json", null)
                    ]);
                using (var stream = zip.CreateEntry("manifest.json").Open()) JsonSerializer.Serialize(stream, manifest, options);
                using (var stream = zip.CreateEntry("README.md").Open()) { }
                using (var stream = zip.CreateEntry("levels/a03/treasure-scale-test.json").Open())
                    JsonSerializer.Serialize(stream, new[] { new TreasureScale("12345678", 2, Convert.ToHexString(SHA256.HashData(model))) }, options);
                using (var stream = zip.CreateEntry("levels/a03/moves.json").Open())
                    JsonSerializer.Serialize(stream, new[] { new LevelObjectMove("12345679", 9, 10, 11) }, options);
            }
            string stagedPath;
            using (var plan = TreasureScaleLaunchPlanner.Stage(source, scratch, [package]))
            {
                Assert.Equal(3, plan.Files.Count);
                foreach (var (name, hash) in plan.OriginalHashes)
                    Assert.Equal(Convert.ToHexString(SHA256.HashData(originals[Path.Combine(source, name)])), hash);
                stagedPath = plan.Files["levels.arc"];
                byte[] staged = ArcEntryEditor.Read(stagedPath, "a03");
                var moved = Assert.Single(PcLevelPlacementReader.Read(staged));
                Assert.Equal(0x12345679u, moved.Id);
                Assert.Equal(new Vector3(9, 10, 11), moved.Position);
                Assert.NotEqual(level, staged);
                Assert.True(File.Exists(plan.Files["models.arc"]));
                Assert.True(File.Exists(plan.Files["datasets.arc"]));
            }
            Assert.False(File.Exists(stagedPath));
            Assert.Empty(Directory.GetFileSystemEntries(scratch));
            foreach (var (path, bytes) in originals) Assert.Equal(bytes, File.ReadAllBytes(path));
            ArcModSession.Prepare(source, [package]);
            byte[] launched = ArcEntryEditor.Read(Path.Combine(source, "levels.arc"), "a03");
            Assert.Equal(new Vector3(9, 10, 11), Assert.Single(PcLevelPlacementReader.Read(launched)).Position);
            ArcModSession.Recover(source);
            foreach (var (path, bytes) in originals) Assert.Equal(bytes, File.ReadAllBytes(path));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
