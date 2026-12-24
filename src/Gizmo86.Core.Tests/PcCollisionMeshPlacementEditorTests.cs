using System.Buffers.Binary;
using System.Numerics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Mods;
using static Gizmo86.Core.Tests.ArcBytes;

namespace Gizmo86.Core.Tests;

public sealed class PcCollisionMeshPlacementEditorTests
{
    internal static byte[] Fixture()
    {
        byte[] rows = new byte[2 * 0x72];
        void Fill(int row, int transform, int keyOffset, uint key)
        {
            int start = row * 0x72;
            for (int i = 0; i < 3; i++) BinaryPrimitives.WriteSingleLittleEndian(rows.AsSpan(start + transform + 12 + i * 4), 1);
            BinaryPrimitives.WriteSingleLittleEndian(rows.AsSpan(start + transform + 36), 1);
            BinaryPrimitives.WriteUInt32LittleEndian(rows.AsSpan(start + keyOffset), key);
        }
        Fill(0, 4, 0x37, 0xAEECCB79);
        Fill(1, 0x1A, 0x4D, 0xC81DD933);
        byte[] header = new byte[10];
        BinaryPrimitives.WriteUInt16LittleEndian(header, 5);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(2), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(6), (uint)(rows.Length + 3));
        return Concat(U32(2), AsciiZ("EIGamePlatform"), header, new byte[] { 7, 8, 9 }, rows, U32(0x900DBEEF));
    }

    [Fact]
    public void ScalesTwoMeasuredLayoutsWithoutChangingOtherBytes()
    {
        byte[] original = Fixture(), snapshot = original.ToArray();
        var placements = PcCollisionMeshPlacementReader.Read(original);
        Assert.Equal(2, placements.Count);
        var edits = placements.Select((p, i) => new PcCollisionMeshPlacementEditor.ScaleEdit(
            p.GroupOffset, p.RowIndex, p.ModelCrc, i == 0 ? new Vector3(2, 3, 4) : new Vector3(0.5f))).ToArray();
        byte[] result = PcCollisionMeshPlacementEditor.Scale(original, edits);
        Assert.Equal(snapshot, original);
        byte[] expected = original.ToArray();
        int firstRow = 4 + "EIGamePlatform".Length + 1 + 10 + 3;
        foreach (var (offset, value) in new[] { (firstRow + 4 + 12, new Vector3(2, 3, 4)),
                     (firstRow + 0x72 + 0x1A + 12, new Vector3(0.5f)) })
        {
            BinaryPrimitives.WriteSingleLittleEndian(expected.AsSpan(offset), value.X);
            BinaryPrimitives.WriteSingleLittleEndian(expected.AsSpan(offset + 4), value.Y);
            BinaryPrimitives.WriteSingleLittleEndian(expected.AsSpan(offset + 8), value.Z);
        }
        Assert.Equal(expected, result);
        Assert.Equal(edits.Select(e => e.Scale), PcCollisionMeshPlacementReader.Read(result).Select(p => p.Scale));
    }

    [Fact]
    public void RejectsDuplicateWrongIdentityAndInvalidScale()
    {
        byte[] original = Fixture();
        var p = PcCollisionMeshPlacementReader.Read(original)[0];
        var edit = new PcCollisionMeshPlacementEditor.ScaleEdit(p.GroupOffset, p.RowIndex, p.ModelCrc, Vector3.One);
        Assert.Throws<InvalidDataException>(() => PcCollisionMeshPlacementEditor.Scale(original, [edit, edit]));
        Assert.Throws<InvalidDataException>(() => PcCollisionMeshPlacementEditor.Scale(original, [edit with { ModelCrc = 0 }]));
        Assert.Throws<InvalidDataException>(() => PcCollisionMeshPlacementEditor.Scale(original, [edit with { Scale = new(float.NaN) }]));
        Assert.Throws<InvalidDataException>(() => PcCollisionMeshPlacementEditor.Scale(original, [edit with { Scale = Vector3.Zero }]));
    }

    [Fact]
    public void PackageStagesLevelAndExactEmbeddedCopyWithHashGuard()
    {
        string root = Directory.CreateTempSubdirectory("gizmo-platform-scale-").FullName;
        try
        {
            byte[] original = Fixture();
            var row = PcCollisionMeshPlacementReader.Read(original)[0];
            var scale = new PlatformScale(row.GroupOffset, row.RowIndex, row.ModelCrc, new(2, 3, 4));
            string levelArc = Path.Combine(root, "levels.arc"), datasetArc = Path.Combine(root, "datasets.arc");
            const uint key = 0x12345678;
            using (var stream = File.Create(levelArc))
                ArcArchiveWriter.Write(stream, [new("a03", original.Length, key, 0)], 1, _ => new MemoryStream(original));
            byte[] bundle = Concat(new byte[9], U32(1), AsciiZ("Target"), AsciiZ("Levels"), U32(1),
                U32(key), U32((uint)original.Length), U32(0), original);
            using (var stream = File.Create(datasetArc))
                ArcArchiveWriter.Write(stream, [new("Target", bundle.Length, 123, 0)], 4096, _ => new MemoryStream(bundle));
            string Package(string name, string hash)
            {
                string path = Path.Combine(root, name + ".croc");
                using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
                var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
                var manifest = new CrocModManifest(CrocModPackage.FormatId, 2, name, name, "1.0", "Local", "Scale",
                    "pitfall-pc", 0, null, [new("platform-scale", "platform", "levels.arc/a03",
                        "levels/a03/platform-scale-test.json", null, hash)]);
                using (var stream = zip.CreateEntry("manifest.json").Open()) JsonSerializer.Serialize(stream, manifest, options);
                using (zip.CreateEntry("README.md").Open()) { }
                using (var stream = zip.CreateEntry("levels/a03/platform-scale-test.json").Open())
                    JsonSerializer.Serialize(stream, new[] { scale }, options);
                return path;
            }
            string package = Package("valid", Convert.ToHexString(SHA256.HashData(original)));
            string stagedLevel = Path.Combine(root, "staged-level.arc"), stagedDataset = Path.Combine(root, "staged-dataset.arc");
            var replacements = CrocArcDelta.ComposeForLaunch(levelArc, stagedLevel, [package], null);
            Assert.True(DatasetAssetOverlay.Stage(datasetArc, stagedDataset, replacements, null));
            byte[] edited = ArcEntryEditor.Read(stagedLevel, "a03");
            Assert.Equal(new Vector3(2, 3, 4), PcCollisionMeshPlacementReader.Read(edited)[0].Scale);
            byte[] embedded = ArcEntryEditor.Read(stagedDataset, "Target");
            var item = PcDatasetFirstSectionReader.ReadSupportedSections(embedded).Single().Items.Single();
            Assert.Equal(edited, embedded.AsSpan(item.PayloadOffset, item.PayloadLength).ToArray());
            string wrong = Package("wrong", new string('0', 64));
            Assert.Throws<InvalidDataException>(() => CrocArcDelta.ComposeForLaunch(levelArc, Path.Combine(root, "bad.arc"), [wrong], null));
            Assert.Equal(original, ArcEntryEditor.Read(levelArc, "a03"));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
