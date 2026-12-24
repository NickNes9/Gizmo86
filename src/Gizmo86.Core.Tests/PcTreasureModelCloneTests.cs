using System.Buffers.Binary;
using System.Numerics;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Models;
using static Gizmo86.Core.Tests.ArcBytes;

namespace Gizmo86.Core.Tests;

public sealed class PcTreasureModelCloneTests
{
    const string ModelName = "KH_Collect_Idol";
    const uint ModelKey = 0x816D97BF;
    const string CloneName = "GZ12345678_____";
    const uint SelectedId = 0x12345678;

    [Theory]
    [InlineData("KH_Collect_Idol", 0x816D97BFu)]
    [InlineData("kh_collect_idol_gold", 0xFC8E375Fu)]
    [InlineData("Artifact01", 0x1EB77F70u)]
    [InlineData("artifact04", 0x6EDD8BFFu)]
    public void CanonicalNameKeysAgreeWithRetailEntries(string name, uint key) =>
        Assert.Equal(key, PcTreasureModelClone.CanonicalModelKey(name));

    [Fact]
    public void VisualCandidateAddsOneModelAndChangesOnlyOneOfTwoPlacementReferences()
    {
        using var source = SourceArchive();
        byte[] archiveBytes = source.ToArray();
        byte[] level = Level();
        byte[] levelBytes = level.ToArray();
        var placements = PcLevelPlacementReader.Read(level);
        var selected = Assert.Single(placements.Where(p => p.Id == SelectedId));
        Assert.Equal(ModelKey, selected.ModelCrc);
        using var destination = new MemoryStream();

        var candidate = PcTreasureModelClone.WriteVisualCandidate(source, destination, level, SelectedId, CloneName, 2);
        var reader = new ArcArchiveReader(destination, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads);
        var entries = reader.Read().Entries;
        Assert.Equal(3, entries.Count);
        Assert.Equal(entries.OrderBy(e => e.StoredCrc), entries);
        var original = Assert.Single(entries.Where(e => e.StoredCrc == ModelKey));
        var clone = Assert.Single(entries.Where(e => e.StoredCrc == candidate.ModelCrc));
        Assert.Equal(CloneName, clone.Name);
        Assert.Equal(original.StoredTimestamp, clone.StoredTimestamp);
        Assert.Equal(Model(), Read(reader, original));
        Assert.Equal(new byte[] { 0x89, 0xAB }, Read(reader, Assert.Single(entries.Where(e => e.Name == "Other"))));
        Assert.Equal(candidate.ModelPayload, Read(reader, clone));
        Assert.Equal(ModelKey, candidate.OriginalModelCrc);
        Assert.Equal(Model(), candidate.OriginalModelPayload);
        byte[] expectedModel = Model();
        System.Text.Encoding.ASCII.GetBytes(CloneName).CopyTo(expectedModel, 6);
        BinaryPrimitives.WriteSingleLittleEndian(expectedModel.AsSpan(8 + ModelName.Length), 2f);
        Assert.Equal(expectedModel, candidate.ModelPayload);
        Assert.Equal(CloneName, ModelSurfaceReader.Read(candidate.ModelPayload).Name);
        Assert.Equal(2f, PcTreasureModelClone.ReadNativeUniformScale(candidate.ModelPayload));
        Assert.Equal(new[] { Vector3.Zero, Vector3.UnitX, Vector3.UnitY },
            Assert.Single(ModelPositionEditor.Read(candidate.ModelPayload)).Positions);

        byte[] expectedLevel = level.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(expectedLevel.AsSpan(selected.ModelOffset), candidate.ModelCrc);
        Assert.Equal(expectedLevel, candidate.LevelPayload);
        Assert.Equal(level.AsSpan(selected.Offset + 44, 4).ToArray(), candidate.LevelPayload.AsSpan(selected.Offset + 44, 4).ToArray());
        var remaining = Assert.Single(PcLevelPlacementReader.Read(candidate.LevelPayload));
        Assert.Equal(SelectedId + 1, remaining.Id);
        Assert.Equal(ModelKey, remaining.ModelCrc);
        // The authored transform path continues to reject model reference changes.
        Assert.Throws<InvalidDataException>(() => PcLevelPlacementEditor.Validate(level, candidate.LevelPayload));
        Assert.Equal(archiveBytes, source.ToArray());
        Assert.Equal(levelBytes, level);
    }

    [Fact]
    public void NativeCandidateRejectsUnknownLocalBoundsAndNonUnitSourceScale()
    {
        byte[] model = Model();
        int tail = (int)ModelSurfaceReader.Read(model).ParsedByteCount;
        BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(tail + 12), 0.1f);
        Assert.Throws<InvalidDataException>(() => PcTreasureModelClone.CreateNativeScaleCandidate(model, Level(), SelectedId, CloneName, 2));
        model = Model();
        BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(tail + 40), float.NaN);
        Assert.Throws<InvalidDataException>(() => PcTreasureModelClone.CreateNativeScaleCandidate(model, Level(), SelectedId, CloneName, 2));
        model = Model();
        BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(8 + ModelName.Length), 0.5f);
        Assert.Throws<InvalidDataException>(() => PcTreasureModelClone.CreateNativeScaleCandidate(model, Level(), SelectedId, CloneName, 2));
        Assert.Throws<InvalidDataException>(() => PcTreasureModelClone.CreateNativeScaleCandidate(Model()[..(tail + 63)], Level(), SelectedId, CloneName, 2));
    }

    [Fact]
    public void VisualCandidateRefusesUnboundedIdentityAndExistingKey()
    {
        using var source = SourceArchive();
        using var destination = new MemoryStream();
        Assert.Throws<InvalidDataException>(() => PcTreasureModelClone.CanonicalModelKey("not-canonical"));
        Assert.Throws<InvalidDataException>(() => PcTreasureModelClone.WriteVisualCandidate(source, destination, Level(), SelectedId, ModelName, 2));
        Assert.Throws<InvalidDataException>(() => PcTreasureModelClone.WriteVisualCandidate(source, destination, Level(), 9, CloneName, 2));
        Assert.Throws<InvalidDataException>(() => PcTreasureModelClone.WriteVisualCandidate(source, destination, Level(), SelectedId, "GZ", 2));
        Assert.Throws<InvalidDataException>(() => PcTreasureModelClone.WriteVisualCandidate(source, destination, Level(), SelectedId, CloneName, float.PositiveInfinity));
        Assert.Equal(0, destination.Length);
    }

    [Fact]
    public void RetailTreasureCandidateRoundTripsCopiedLevelAndModel()
    {
        string? modelPath = Environment.GetEnvironmentVariable("GIZMO86_TREASURE_MODEL_ARCHIVE_FIXTURE");
        string? levelPath = Environment.GetEnvironmentVariable("GIZMO86_TREASURE_LEVEL_FIXTURE");
        if (modelPath is null || levelPath is null)
            Assert.Skip("Supply the read-only model archive and copied PC level fixtures.");
        byte[] level = File.ReadAllBytes(levelPath!);
        var selected = PcLevelPlacementReader.Read(level).First(p => p.ModelCrc == ModelKey);
        using var retail = File.OpenRead(modelPath!);
        var retailReader = new ArcArchiveReader(retail, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads);
        var entry = Assert.Single(retailReader.Read().Entries.Where(e => e.StoredCrc == ModelKey));
        byte[] original = Read(retailReader, entry);
        // Only the selected retail model payload is copied into the candidate fixture.
        // The source archive is never rewritten and the candidate stays in memory.
        using var source = new MemoryStream();
        ArcArchiveWriter.Write(source, [new(entry.Name, entry.Size, entry.StoredCrc, entry.StoredTimestamp)], 1,
            _ => new MemoryStream(original, writable: false));
        using var destination = new MemoryStream();
        var candidate = PcTreasureModelClone.WriteVisualCandidate(source, destination, level, selected.Id, CloneName, 1.5f);
        var reader = new ArcArchiveReader(destination, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads);
        var entries = reader.Read().Entries;
        Assert.Equal(original, Read(reader, Assert.Single(entries.Where(e => e.StoredCrc == ModelKey))));
        Assert.Equal(candidate.ModelPayload, Read(reader, Assert.Single(entries.Where(e => e.StoredCrc == candidate.ModelCrc))));
        var before = ModelSurfaceReader.Read(original);
        var after = ModelSurfaceReader.Read(candidate.ModelPayload);
        Assert.Equal(before.TriangleCount, after.TriangleCount);
        Assert.Equal(before.Parts.SelectMany(p => p.Positions), after.Parts.SelectMany(p => p.Positions));
        Assert.Equal(1.5f, PcTreasureModelClone.ReadNativeUniformScale(candidate.ModelPayload));
        Assert.Equal(original.AsSpan(12 + before.Name.Length).ToArray(), candidate.ModelPayload.AsSpan(12 + before.Name.Length).ToArray());
        Assert.Equal(original[(int)before.ParsedByteCount..], candidate.ModelPayload[(int)after.ParsedByteCount..]);
        byte[] expected = level.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(expected.AsSpan(selected.ModelOffset), candidate.ModelCrc);
        Assert.Equal(expected, candidate.LevelPayload);
        Assert.Equal(level.AsSpan(selected.Offset + 44, 4).ToArray(), candidate.LevelPayload.AsSpan(selected.Offset + 44, 4).ToArray());
        Assert.DoesNotContain(PcLevelPlacementReader.Read(candidate.LevelPayload), p => p.Id == selected.Id);
    }

    [Theory]
    [InlineData(0x816D97BFu)]
    [InlineData(0xFC8E375Fu)]
    [InlineData(0x1EB77F70u)]
    [InlineData(0x87BE2ECAu)]
    [InlineData(0xF0B91E5Cu)]
    [InlineData(0x6EDD8BFFu)]
    public void EveryRetailTreasurePreservesLocalGeometryAndBounds(uint key)
    {
        string? path = Environment.GetEnvironmentVariable("GIZMO86_TREASURE_MODEL_ARCHIVE_FIXTURE");
        if (path is null) Assert.Skip("Supply the read-only model archive fixture.");
        using var source = File.OpenRead(path!);
        var reader = new ArcArchiveReader(source, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads);
        var entry = Assert.Single(reader.Read().Entries.Where(e => e.StoredCrc == key));
        byte[] original = Read(reader, entry);
        Assert.Equal(1f, PcTreasureModelClone.ReadNativeUniformScale(original));
        string clone = new('G', entry.Name.Length);
        var candidate = PcTreasureModelClone.CreateNativeScaleCandidate(original, Level(key), SelectedId, clone, 2.5f);
        Assert.Equal(2.5f, PcTreasureModelClone.ReadNativeUniformScale(candidate.ModelPayload));
        byte[] expected = original.ToArray();
        System.Text.Encoding.ASCII.GetBytes(clone).CopyTo(expected, 6);
        BinaryPrimitives.WriteSingleLittleEndian(expected.AsSpan(8 + entry.Name.Length), 2.5f);
        Assert.Equal(expected, candidate.ModelPayload);
        Assert.Equal(original, candidate.OriginalModelPayload);
    }

    static byte[] Read(ArcArchiveReader reader, ArcEntry entry)
    {
        using var input = reader.OpenEntry(entry);
        using var copy = new MemoryStream();
        input.CopyTo(copy);
        return copy.ToArray();
    }

    static MemoryStream SourceArchive()
    {
        var source = new MemoryStream();
        byte[] model = Model(), other = [0x89, 0xAB];
        var entries = new[] { new ArcWriteEntry(ModelName, model.Length, ModelKey, 123),
            new ArcWriteEntry("Other", other.Length, 42, 456) }.OrderBy(e => e.StoredCrc).ToArray();
        ArcArchiveWriter.Write(source, entries, 1, name => new MemoryStream(name == ModelName ? model : other));
        return source;
    }

    internal static byte[] Model()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[6]); writer.Write(AsciiZ(ModelName)); writer.Write((byte)0);
        writer.Write(1f); writer.Write(1); writer.Write(123); writer.Write(1);
        writer.Write(99u); writer.Write(0u); writer.Write(3u);
        writer.Write((byte)0); writer.Write(3);
        foreach (var position in new[] { Vector3.Zero, Vector3.UnitX, Vector3.UnitY })
        {
            writer.Write(position.X); writer.Write(position.Y); writer.Write(position.Z); writer.Write(1f);
        }
        writer.Write((byte)6);
        // The validated treasure tail begins with local sphere and two matching AABBs.
        writer.Write(.5f); writer.Write(.5f); writer.Write(0f); writer.Write(MathF.Sqrt(.5f));
        for (int i = 0; i < 2; i++)
        {
            writer.Write(0f); writer.Write(0f); writer.Write(0f);
            writer.Write(1f); writer.Write(1f); writer.Write(0f);
        }
        writer.Write(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }); // opaque tail deliberately preserved
        return stream.ToArray();
    }

    internal static byte[] Level(uint key = ModelKey)
    {
        byte[] rows = new byte[96];
        BinaryPrimitives.WriteUInt32LittleEndian(rows, SelectedId);
        BinaryPrimitives.WriteUInt32LittleEndian(rows.AsSpan(48), SelectedId + 1);
        for (int offset = 0; offset < rows.Length; offset += 48)
        {
            BinaryPrimitives.WriteSingleLittleEndian(rows.AsSpan(offset + 28), 1);
            BinaryPrimitives.WriteUInt32LittleEndian(rows.AsSpan(offset + 32), key);
            BinaryPrimitives.WriteUInt32LittleEndian(rows.AsSpan(offset + 44), 0x10203040);
        }
        return Concat(U32(2), AsciiZ("EITreasureIdol"), [3, 0], U32(2), U32((uint)rows.Length), rows, U32(0x900DBEEF));
    }
}
