using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;
using Gizmo86.Core.Mods;
using static Gizmo86.Core.Tests.ArcBytes;

namespace Gizmo86.Core.Tests;

public sealed class TreasureScaleSessionTests
{
    [Fact]
    public void TwoPlacementsSharingAModelReceiveIndependentScalesAndDatasetRoutes()
    {
        const uint modelKey = 0x816D97BF, levelKey = 0x23456789;
        string root = Directory.CreateTempSubdirectory("gizmo-multi-scale-").FullName;
        try
        {
            string source = Directory.CreateDirectory(Path.Combine(root, "source")).FullName;
            string output = Directory.CreateDirectory(Path.Combine(root, "candidate")).FullName;
            byte[] model = PcTreasureModelCloneTests.Model(), level = PcTreasureModelCloneTests.Level();
            var placements = Gizmo86.Core.Assets.PcLevelPlacementReader.Read(level);
            Assert.Equal(2, placements.Count);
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
            string package = Path.Combine(root, "multi.croc");
            using (var zip = ZipFile.Open(package, ZipArchiveMode.Create))
            {
                var manifest = new CrocModManifest(CrocModPackage.FormatId, 2, "multi", "multi", "1.0", "Local",
                    "Synthetic scale", "pitfall-pc", 0, null,
                    [new("treasure-scale", "scale", "levels.arc/a03", "levels/a03/treasure-scale-test.json", null,
                        Convert.ToHexString(SHA256.HashData(level)))]);
                var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
                using (var stream = zip.CreateEntry("manifest.json").Open()) JsonSerializer.Serialize(stream, manifest, options);
                using (var stream = zip.CreateEntry("README.md").Open()) { }
                using (var stream = zip.CreateEntry("levels/a03/treasure-scale-test.json").Open())
                {
                    string hash = Convert.ToHexString(SHA256.HashData(model));
                    JsonSerializer.Serialize(stream, new[] { new TreasureScale("12345678", 2, hash),
                        new TreasureScale("12345679", 0.5f, hash) }, options);
                }
            }
            ArcModSession.StageTreasureCandidate(source, output, [package]);
            byte[] edited = ArcEntryEditor.Read(Path.Combine(output, "levels.arc"), "a03");
            var sections = PcDatasetFirstSectionReader.ReadSupportedSections(
                ArcEntryEditor.Read(Path.Combine(output, "datasets.arc"), "Target"));
            byte[] embedded = ArcEntryEditor.Read(Path.Combine(output, "datasets.arc"), "Target");
            var embeddedLevel = sections.Single(s => s.SectionName == "Levels").Items.Single();
            Assert.Equal(edited, embedded.AsSpan(embeddedLevel.PayloadOffset, embeddedLevel.PayloadLength).ToArray());
            using var models = File.OpenRead(Path.Combine(output, "models.arc"));
            var reader = new ArcArchiveReader(models, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads);
            var entries = reader.Read().Entries;
            Assert.Equal(3, entries.Count);
            var keys = placements.Select(p => System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(edited.AsSpan(p.ModelOffset))).ToArray();
            Assert.NotEqual(keys[0], keys[1]);
            for (int i = 0; i < keys.Length; i++)
            {
                var entry = entries.Single(e => e.StoredCrc == keys[i]);
                byte[] bytes = new byte[(int)entry.Size];
                models.Position = entry.Offset;
                models.ReadExactly(bytes);
                Assert.Equal(i == 0 ? 2f : 0.5f, PcTreasureModelClone.ReadNativeUniformScale(bytes));
                var item = sections.Single(s => s.SectionName == "Models").Items.Single(m => m.Key == keys[i]);
                Assert.Equal(bytes, embedded.AsSpan(item.PayloadOffset, item.PayloadLength).ToArray());
            }
            foreach (var (path, bytes) in originals) Assert.Equal(bytes, File.ReadAllBytes(path));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void CandidateCoordinatesThreeArchivesAndKeepsFirstScaleWithoutChangingSources()
    {
        const uint modelKey = 0x816D97BF, levelKey = 0x23456789;
        string root = Directory.CreateTempSubdirectory("gizmo-treasure-session-").FullName;
        try
        {
            string source = Directory.CreateDirectory(Path.Combine(root, "source")).FullName;
            string output = Directory.CreateDirectory(Path.Combine(root, "candidate")).FullName;
            byte[] model = PcTreasureModelCloneTests.Model(), level = PcTreasureModelCloneTests.Level();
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
            string Package(string name, float scale, string modelHash, bool mixed = false)
            {
                string path = Path.Combine(root, name + ".croc");
                using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
                var parts = new List<CrocModContribution> { new("treasure-scale", "scale", "levels.arc/a03", "levels/a03/treasure-scale-test.json", null,
                        Convert.ToHexString(SHA256.HashData(level))) };
                if (mixed) parts.Add(new("placements", "move", "levels.arc/a03", "levels/a03/moves.json", null));
                var manifest = new CrocModManifest(CrocModPackage.FormatId, 2, name, name, "1.0", "Local",
                    "Synthetic scale", "pitfall-pc", 0, null,
                    parts);
                var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
                using (var stream = zip.CreateEntry("manifest.json").Open()) JsonSerializer.Serialize(stream, manifest, options);
                using (var stream = zip.CreateEntry("README.md").Open()) { }
                using (var stream = zip.CreateEntry("levels/a03/treasure-scale-test.json").Open())
                    JsonSerializer.Serialize(stream, new[] { new TreasureScale("12345678", scale, modelHash) }, options);
                if (mixed)
                    using (var stream = zip.CreateEntry("levels/a03/moves.json").Open())
                        JsonSerializer.Serialize(stream, new[] { new LevelObjectMove("12345678", 12, 34, 56) }, options);
                return path;
            }
            string hash = Convert.ToHexString(SHA256.HashData(model));
            string wide = Package("wide", 2, hash), narrow = Package("narrow", 0.5f, hash);
            ArcModSession.StageTreasureCandidate(source, output, [wide, narrow]);
            var newLevel = ArcEntryEditor.Read(Path.Combine(output, "levels.arc"), "a03");
            using var modelStream = File.OpenRead(Path.Combine(output, "models.arc"));
            var reader = new ArcArchiveReader(modelStream, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads);
            var clone = reader.Read().Entries.Single(e => e.StoredCrc != modelKey);
            byte[] cloneBytes = new byte[(int)clone.Size];
            modelStream.Position = clone.Offset;
            modelStream.ReadExactly(cloneBytes);
            Assert.Equal(2f, PcTreasureModelClone.ReadNativeUniformScale(cloneBytes));
            var embedded = ArcEntryEditor.Read(Path.Combine(output, "datasets.arc"), "Target");
            var sections = PcDatasetFirstSectionReader.ReadSupportedSections(embedded);
            var embeddedLevel = sections.Single(s => s.SectionName == "Levels").Items.Single();
            var embeddedClone = sections.Single(s => s.SectionName == "Models").Items.Single(i => i.Key == clone.StoredCrc);
            Assert.Equal(newLevel, embedded.AsSpan(embeddedLevel.PayloadOffset, embeddedLevel.PayloadLength).ToArray());
            Assert.Equal(cloneBytes, embedded.AsSpan(embeddedClone.PayloadOffset, embeddedClone.PayloadLength).ToArray());
            foreach (var (path, bytes) in originals) Assert.Equal(bytes, File.ReadAllBytes(path));
            ArcModSession.Prepare(source, [wide, narrow]);
            foreach (string name in new[] { "models.arc", "levels.arc", "datasets.arc" })
            {
                string arc = Path.Combine(source, name);
                Assert.True(File.Exists(arc + ".gizmo-pending"));
                Assert.Equal(originals[arc], File.ReadAllBytes(arc + ".gizmo-original"));
                Assert.Equal(File.ReadAllBytes(Path.Combine(output, name)), File.ReadAllBytes(arc));
            }
            ArcModSession.Recover(source);
            foreach (var (path, bytes) in originals) Assert.Equal(bytes, File.ReadAllBytes(path));
            foreach (string path in originals.Keys)
            {
                Assert.False(File.Exists(path + ".gizmo-pending"));
                Assert.False(File.Exists(path + ".gizmo-original"));
            }
            string rejected = Directory.CreateDirectory(Path.Combine(root, "rejected")).FullName;
            string wrong = Package("wrong", 1, new string('0', 64));
            Assert.Throws<InvalidDataException>(() => ArcModSession.StageTreasureCandidate(source, rejected, [wrong]));
            Assert.Empty(Directory.GetFileSystemEntries(rejected));
            Assert.Throws<IOException>(() => ArcModSession.Prepare(source, [wrong]));
            foreach (var (path, bytes) in originals)
            {
                Assert.Equal(bytes, File.ReadAllBytes(path));
                Assert.False(File.Exists(path + ".gizmo-pending"));
                Assert.False(File.Exists(path + ".gizmo-original"));
            }

            string mixed = Package("mixed", 1.5f, hash, true);
            var manifest = CrocModPackage.ReadManifest(mixed);
            Assert.Equal(new[] { "levels.arc" }, ArcModSession.Targets(manifest));
            Assert.True(ArcModSession.HasTreasureScales(manifest));
            string staged = Directory.CreateDirectory(Path.Combine(root, "staged")).FullName;
            File.Copy(Path.Combine(source, "models.arc"), Path.Combine(staged, "models.arc"));
            CrocArcDelta.Compose(Path.Combine(source, "levels.arc"), Path.Combine(staged, "levels.arc"), [mixed]);
            byte[] moved = ArcEntryEditor.Read(Path.Combine(staged, "levels.arc"), "a03");
            byte[] movedBundle = Concat(new byte[9], U32(2), AsciiZ("Target"),
                AsciiZ("Models"), U32(1), U32(modelKey), U32((uint)model.Length), U32(0), model,
                AsciiZ("Levels"), U32(1), U32(levelKey), U32((uint)moved.Length), U32(0), moved);
            using (var stream = File.Create(Path.Combine(staged, "datasets.arc")))
                ArcArchiveWriter.Write(stream, [new("Target", movedBundle.Length, 123, 123)], 4096,
                    _ => new MemoryStream(movedBundle, writable: false));
            string combined = Directory.CreateDirectory(Path.Combine(root, "combined")).FullName;
            ArcModSession.StageTreasureCandidate(staged, combined, [mixed], pristineDirectory: source);
            byte[] combinedLevel = ArcEntryEditor.Read(Path.Combine(combined, "levels.arc"), "a03");
            var beforeMove = Gizmo86.Core.Assets.PcLevelPlacementReader.Read(moved).Single(p => p.Id == 0x12345678);
            var afterMove = Gizmo86.Core.Assets.PcLevelPlacementReader.Read(combinedLevel);
            Assert.DoesNotContain(afterMove, p => p.Id == beforeMove.Id);
            Assert.Equal(new System.Numerics.Vector3(12, 34, 56), beforeMove.Position);
            ArcModSession.Prepare(source, [mixed]);
            foreach (string name in new[] { "models.arc", "levels.arc", "datasets.arc" })
                Assert.Equal(File.ReadAllBytes(Path.Combine(combined, name)), File.ReadAllBytes(Path.Combine(source, name)));
            ArcModSession.Recover(source);
            foreach (var (path, bytes) in originals) Assert.Equal(bytes, File.ReadAllBytes(path));
        }
        finally { Directory.Delete(root, true); }
    }
}
