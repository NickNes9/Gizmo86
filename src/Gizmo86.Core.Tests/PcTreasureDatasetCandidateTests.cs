using System.Buffers.Binary;
using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Models;
using static Gizmo86.Core.Tests.ArcBytes;

namespace Gizmo86.Core.Tests;

public sealed class PcTreasureDatasetCandidateTests
{
    const uint ModelKey = 0x816D97BF, CloneKey = 0x99887766, LevelKey = 0x23456789;
    const uint SelectedId = 0x12345678;
    static readonly byte[] Model = [4, 5, 6, 7], Clone = [4, 5, 6, 8];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InsertsInKeyOrderAndPreservesEveryUnchangedByte(bool levelsFirst)
    {
        var level = Level();
        var edited = Edited(level, SelectedId, CloneKey);
        byte[] matching = Bundle("Target", level, levelsFirst);
        byte[] unrelated = Bundle("Other", level, false, levelKey: 0x1234, model: [1, 2, 3, 4]);
        byte[] secondMatch = Bundle("AlsoTarget", level, !levelsFirst);
        using var source = Archive(("Other", unrelated), ("Target", matching), ("AlsoTarget", secondMatch));
        byte[] before = source.ToArray();
        using var target = new MemoryStream();

        var changed = PcTreasureDatasetCandidate.Write(source, target, ModelKey, Model, CloneKey, Clone, LevelKey, level, edited);
        Assert.Equal(new[] { "Target", "AlsoTarget" }, changed);
        var originalReader = new ArcArchiveReader(source);
        var reader = new ArcArchiveReader(target);
        var inputEntries = originalReader.Read().Entries;
        var entries = reader.Read().Entries;
        Assert.Equal(inputEntries.Select(e => (e.Name, e.StoredCrc, e.StoredTimestamp)),
            entries.Select(e => (e.Name, e.StoredCrc, e.StoredTimestamp)));
        Assert.All(entries, e => Assert.Equal(0, e.Offset % 4096));
        Assert.Equal(unrelated, Read(reader, entries[0]));
        Assert.Equal(Bundle("Target", edited, levelsFirst, insert: true), Read(reader, entries[1]));
        Assert.Equal(Bundle("AlsoTarget", edited, !levelsFirst, insert: true), Read(reader, entries[2]));
        Assert.Equal(before, source.ToArray());
        Assert.Equal(Level(), level);

        // A second distinct clone on the other original placement operates on current bytes,
        // preserving the first insertion and the original shared model.
        const uint secondKey = CloneKey + 1;
        var editedAgain = Edited(edited, SelectedId + 1, secondKey);
        using var second = new MemoryStream();
        PcTreasureDatasetCandidate.Write(target, second, ModelKey, Model, secondKey, Clone, LevelKey, edited, editedAgain);
        var secondReader = new ArcArchiveReader(second);
        byte[] result = Read(secondReader, secondReader.Read().Entries[1]);
        var sections = PcDatasetFirstSectionReader.ReadSupportedSections(result);
        var models = sections.Single(s => s.SectionName == "Models");
        Assert.Equal(new[] { 0x100u, ModelKey, CloneKey, secondKey, 0xFFFF0000u }, models.Items.Select(i => i.Key));
        Assert.Equal(Model, Payload(result, models, ModelKey));
        Assert.Equal(Clone, Payload(result, models, CloneKey));
        Assert.Equal(Clone, Payload(result, models, secondKey));
        Assert.Equal(editedAgain, Payload(result, sections.Single(s => s.SectionName == "Levels"), LevelKey));
    }

    [Theory]
    [InlineData("unknown section")]
    [InlineData("existing key")]
    [InlineData("level variant")]
    [InlineData("model variant")]
    [InlineData("missing level")]
    [InlineData("nonzero padding")]
    [InlineData("changed award")]
    public void RefusesInvalidOrAmbiguousInputsBeforeWriting(string failure)
    {
        byte[] original = Level(), edited = Edited(original, SelectedId, CloneKey);
        byte[] bundle = failure switch
        {
            "unknown section" => Concat(new byte[9], U32(1), AsciiZ("Target"), AsciiZ("Unknown"), U32(0)),
            "existing key" => Bundle("Target", original, false, insert: true),
            "level variant" => Bundle("Target", edited, false),
            "model variant" => Bundle("Target", original, false, model: [1, 2, 3, 4]),
            "missing level" => Bundle("Target", original, false, levelKey: LevelKey + 1),
            _ => Bundle("Target", original, false)
        };
        using var source = Archive(("Target", bundle));
        if (failure == "nonzero padding") { source.Position = 4; source.WriteByte(1); }
        if (failure == "changed award") edited[^5] ^= 1;
        byte[] before = source.ToArray();
        using var output = new MemoryStream();
        Assert.Throws<InvalidDataException>(() => PcTreasureDatasetCandidate.Write(source, output, ModelKey, Model,
            CloneKey, Clone, LevelKey, original, edited));
        Assert.Equal(0, output.Length);
        Assert.Equal(before, source.ToArray());
    }

    [Fact]
    public void RetailCandidateRoundTripsCopiedPcArchives()
    {
        string? path = Environment.GetEnvironmentVariable("GIZMO86_TREASURE_DATASET_FIXTURE");
        if (path is null) Assert.Skip("Supply the directory of copied PC datasets.arc, models.arc and levels.arc fixtures.");
        using var source = File.OpenRead(Path.Combine(path!, "datasets.arc"));
        using var flatModels = File.OpenRead(Path.Combine(path!, "models.arc"));
        using var flatLevels = File.OpenRead(Path.Combine(path!, "levels.arc"));
        var modelReader = new ArcArchiveReader(flatModels);
        var model = modelReader.Read().Entries.Single(e => e.StoredCrc == ModelKey);
        byte[] originalModel = Read(modelReader, model);
        var levelReader = new ArcArchiveReader(flatLevels);
        var level = levelReader.Read().Entries.Single(e => e.Name == "a03");
        byte[] originalLevel = Read(levelReader, level);
        var placement = PcLevelPlacementReader.Read(originalLevel).First(p => p.ModelCrc == ModelKey);

        // The model candidate is built from one copied retail resource. The original
        // large archives stay open read-only, and the expanded dataset is temporary.
        using var sourceModel = new MemoryStream();
        ArcArchiveWriter.Write(sourceModel, [new(model.Name, model.Size, model.StoredCrc, model.StoredTimestamp)], 1,
            _ => new MemoryStream(originalModel, writable: false));
        using var newModels = new MemoryStream();
        var candidate = PcTreasureModelClone.WriteVisualCandidate(sourceModel, newModels, originalLevel, placement.Id, "GZ12345678_____", 1.5f);
        byte[] hashBefore = SHA256.HashData(source);
        string temp = Path.Combine(Path.GetTempPath(), $"gizmo86-dataset-candidate-{Guid.NewGuid():N}.arc");
        using var target = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose);
        var changed = PcTreasureDatasetCandidate.Write(source, target, ModelKey, originalModel, candidate.ModelCrc,
            candidate.ModelPayload, level.StoredCrc, originalLevel, candidate.LevelPayload);
        Assert.Equal(new[] { "a03" }, changed);

        var inputReader = new ArcArchiveReader(source);
        var reader = new ArcArchiveReader(target);
        var inputEntries = inputReader.Read().Entries;
        var entries = reader.Read().Entries;
        Assert.Equal(266, entries.Count);
        Assert.Equal(inputEntries.Select(e => (e.Name, e.StoredCrc, e.StoredTimestamp)),
            entries.Select(e => (e.Name, e.StoredCrc, e.StoredTimestamp)));
        foreach (var (before, after) in inputEntries.Zip(entries))
        {
            Assert.Equal(0, after.Offset % 4096);
            byte[] original = Read(inputReader, before), reopened = Read(reader, after);
            if (before.Name != "a03")
            {
                Assert.True(original.AsSpan().SequenceEqual(reopened), before.Name + " changed");
                continue;
            }
            Assert.Equal(before.Size + 12 + candidate.ModelPayload.Length, after.Size);
            var oldSections = PcDatasetFirstSectionReader.ReadSupportedSections(original);
            var newSections = PcDatasetFirstSectionReader.ReadSupportedSections(reopened);
            Assert.Equal(oldSections.Select(s => s.SectionName), newSections.Select(s => s.SectionName));
            Assert.Equal(reopened.Length, newSections[^1].NextOffset);
            foreach (var (oldSection, newSection) in oldSections.Zip(newSections))
            {
                Assert.Equal(oldSection.Items.Count + (oldSection.SectionName == "Models" ? 1 : 0), newSection.Items.Count);
                foreach (var oldItem in oldSection.Items)
                {
                    var newItem = Assert.Single(newSection.Items.Where(i => i.Key == oldItem.Key));
                    Assert.Equal(oldItem.HeaderWord, newItem.HeaderWord);
                    Assert.Equal(oldItem.PayloadLength, newItem.PayloadLength);
                    byte[] expected = oldSection.SectionName == "Levels" && oldItem.Key == level.StoredCrc
                        ? candidate.LevelPayload
                        : original.AsSpan(oldItem.PayloadOffset, oldItem.PayloadLength).ToArray();
                    Assert.Equal(expected, reopened.AsSpan(newItem.PayloadOffset, newItem.PayloadLength).ToArray());
                }
                if (oldSection.SectionName == "Models")
                    Assert.Equal(candidate.ModelPayload, Payload(reopened, newSection, candidate.ModelCrc));
            }
        }
        source.Position = 0;
        Assert.Equal(hashBefore, SHA256.HashData(source));
    }

    private static byte[] Payload(byte[] bytes, PcDatasetFirstSection section, uint key)
    {
        var item = section.Items.Single(i => i.Key == key);
        return bytes.AsSpan(item.PayloadOffset, item.PayloadLength).ToArray();
    }

    private static byte[] Read(ArcArchiveReader reader, ArcEntry entry)
    {
        var bytes = new byte[(int)entry.Size];
        using var stream = reader.OpenEntry(entry);
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static MemoryStream Archive(params (string Name, byte[] Bytes)[] bundles)
    {
        var archive = new MemoryStream();
        ArcArchiveWriter.Write(archive, bundles.Select((b, i) => new ArcWriteEntry(b.Name, b.Bytes.Length, (uint)i + 1, 987 + i)).ToArray(),
            4096, name => new MemoryStream(bundles.Single(b => b.Name == name).Bytes));
        return archive;
    }

    private static byte[] Bundle(string name, byte[] level, bool levelsFirst, bool insert = false,
        uint levelKey = LevelKey, byte[]? model = null)
    {
        byte[] models = Concat(AsciiZ("Models"), U32(insert ? 4u : 3u),
            Record(0x100, [0x12, 0x34], 3), Record(ModelKey, model ?? Model),
            insert ? Record(CloneKey, Clone) : [], Record(0xFFFF0000, [0x56], 8));
        byte[] levels = Concat(AsciiZ("Levels"), U32(1), Record(levelKey, level));
        byte[] samples = Concat(AsciiZ("Samples"), U32(1), U32(123), U32(2), U32(3), [0, 0, 0, 0xAB, 0xCD]);
        return Concat(new byte[9], U32(3), AsciiZ(name), levelsFirst ? levels : models, samples, levelsFirst ? models : levels);
    }

    private static byte[] Record(uint key, byte[] bytes, uint word = 0) => Concat(U32(key), U32((uint)bytes.Length), U32(word), bytes);

    private static byte[] Edited(byte[] level, uint selected, uint cloneKey)
    {
        int offset = PcLevelPlacementReader.Read(level).Single(p => p.Id == selected).ModelOffset;
        byte[] changed = level.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(changed.AsSpan(offset), cloneKey);
        return changed;
    }

    private static byte[] Level()
    {
        byte[] rows = new byte[96];
        BinaryPrimitives.WriteUInt32LittleEndian(rows, SelectedId);
        BinaryPrimitives.WriteUInt32LittleEndian(rows.AsSpan(48), SelectedId + 1);
        for (int at = 0; at < rows.Length; at += 48)
        {
            BinaryPrimitives.WriteSingleLittleEndian(rows.AsSpan(at + 28), 1);
            BinaryPrimitives.WriteUInt32LittleEndian(rows.AsSpan(at + 32), ModelKey);
            BinaryPrimitives.WriteUInt32LittleEndian(rows.AsSpan(at + 44), 0x12344321);
        }
        return Concat(U32(2), AsciiZ("EITreasureIdol"), [3, 0], U32(2), U32((uint)rows.Length), rows, U32(0x900DBEEF));
    }
}
