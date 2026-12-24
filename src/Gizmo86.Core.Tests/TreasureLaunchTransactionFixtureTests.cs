using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Mods;

namespace Gizmo86.Core.Tests;

public sealed class TreasureLaunchTransactionFixtureTests
{
    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static byte[] ReadEntry(Stream stream, ArcEntry entry)
    {
        byte[] bytes = new byte[checked((int)entry.Size)];
        stream.Position = entry.Offset;
        stream.ReadExactly(bytes);
        return bytes;
    }

    [Fact]
    public void CopiedArchivesStageAndRecoverTreasureWithoutChangingOriginalModel()
    {
        string? fixture = Environment.GetEnvironmentVariable("GIZMO86_TREASURE_LAUNCH_FIXTURE");
        if (string.IsNullOrWhiteSpace(fixture))
            Assert.Skip("Supply a read-only PC data directory for the copied-archive transaction.");
        string root = Directory.CreateTempSubdirectory("gizmo-treasure-transaction-").FullName;
        try
        {
            string copy = Directory.CreateDirectory(Path.Combine(root, "data")).FullName;
            string[] names = ["models.arc", "levels.arc", "datasets.arc"];
            var hashes = names.ToDictionary(n => n, n => Hash(Path.Combine(fixture!, n)));
            foreach (string name in names)
            {
                string dest = Path.Combine(copy, name);
                File.Copy(Path.Combine(fixture!, name), dest);
                File.SetAttributes(dest, File.GetAttributes(dest) & ~FileAttributes.ReadOnly);
                Assert.Equal(hashes[name], Hash(dest));
            }

            byte[] model, level;
            string levelName;
            PcLevelPlacement selected;
            using (var models = File.OpenRead(Path.Combine(copy, "models.arc")))
            using (var levels = File.OpenRead(Path.Combine(copy, "levels.arc")))
            {
                var modelEntries = new ArcArchiveReader(models, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads).Read().Entries;
                var idol = modelEntries.Single(e => e.StoredCrc == 0x816D97BF);
                model = ReadEntry(models, idol);
                var levelEntries = new ArcArchiveReader(levels, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads).Read().Entries;
                byte[]? foundLevel = null;
                string? foundName = null;
                PcLevelPlacement? found = null;
                foreach (var entry in levelEntries.Where(e => e.Size is > 0 and <= 128 * 1024 * 1024))
                {
                    byte[] bytes = ReadEntry(levels, entry);
                    IReadOnlyList<PcLevelPlacement> placements;
                    try { placements = PcLevelPlacementReader.Read(bytes); }
                    catch (InvalidDataException) { continue; }
                    var match = placements.FirstOrDefault(p => p.ModelCrc == idol.StoredCrc && p.ModelOffset >= 0);
                    if (match is null) continue;
                    foundLevel = bytes;
                    foundName = entry.Name;
                    found = match;
                    break;
                }
                Assert.NotNull(found);
                level = foundLevel!;
                levelName = foundName!;
                selected = found!;
            }
            string package = Path.Combine(root, "scale.croc");
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            using (var zip = ZipFile.Open(package, ZipArchiveMode.Create))
            {
                var manifest = new CrocModManifest(CrocModPackage.FormatId, 2, "scale", "Scale", "1.0", "Local",
                    "Copied archive test", "pitfall-pc", 0, null,
                    [new("treasure-scale", "scale", "levels.arc/" + levelName, $"levels/{levelName}/treasure-scale-test.json",
                        null, Convert.ToHexString(SHA256.HashData(level)))]);
                using (var stream = zip.CreateEntry("manifest.json").Open()) JsonSerializer.Serialize(stream, manifest, options);
                using (var stream = zip.CreateEntry("README.md").Open()) { }
                using (var stream = zip.CreateEntry($"levels/{levelName}/treasure-scale-test.json").Open())
                    JsonSerializer.Serialize(stream, new[] {
                        new TreasureScale(selected.Id.ToString("X8"), 1.5f, Convert.ToHexString(SHA256.HashData(model)))
                    }, options);
            }

            ArcModSession.Prepare(copy, [package]);
            byte[] changed = ArcEntryEditor.Read(Path.Combine(copy, "levels.arc"), levelName);
            uint cloneKey = BinaryPrimitives.ReadUInt32LittleEndian(changed.AsSpan(selected.ModelOffset));
            Assert.NotEqual(selected.ModelCrc!.Value, cloneKey);
            byte[] expected = level.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(expected.AsSpan(selected.ModelOffset), cloneKey);
            Assert.Equal(expected, changed);
            using (var models = File.OpenRead(Path.Combine(copy, "models.arc")))
            {
                var entries = new ArcArchiveReader(models, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads).Read().Entries;
                Assert.Equal(model, ReadEntry(models, entries.Single(e => e.StoredCrc == selected.ModelCrc)));
                byte[] clone = ReadEntry(models, entries.Single(e => e.StoredCrc == cloneKey));
                Assert.Equal(1.5f, Gizmo86.Core.Models.PcTreasureModelClone.ReadNativeUniformScale(clone));
            }
            foreach (string name in names)
            {
                Assert.True(File.Exists(Path.Combine(copy, name + ".gizmo-pending")));
                Assert.Equal(hashes[name], Hash(Path.Combine(fixture!, name)));
            }
            ArcModSession.Recover(copy);
            foreach (string name in names)
            {
                Assert.Equal(hashes[name], Hash(Path.Combine(copy, name)));
                Assert.False(File.Exists(Path.Combine(copy, name + ".gizmo-pending")));
                Assert.False(File.Exists(Path.Combine(copy, name + ".gizmo-original")));
                Assert.Equal(hashes[name], Hash(Path.Combine(fixture!, name)));
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
