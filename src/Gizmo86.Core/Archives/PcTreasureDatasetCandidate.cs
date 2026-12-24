using System.Buffers.Binary;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Archives;

/// <summary>Assembles a disposable PC dataset candidate for a separately keyed treasure model.</summary>
internal static class PcTreasureDatasetCandidate
{
    private const int BlockSize = 4096;

    internal static IReadOnlyList<string> Write(Stream source, Stream destination,
        uint originalModelKey, byte[] originalModel, uint cloneKey, byte[] cloneModel,
        uint levelKey, byte[] originalLevel, byte[] editedLevel)
    {
        if (ReferenceEquals(source, destination) || !destination.CanWrite || !destination.CanSeek || destination.Length != 0)
            throw new ArgumentException("Use a separate, empty candidate archive stream.", nameof(destination));
        if (cloneKey == originalModelKey || originalModel.Length == 0 || cloneModel.Length != originalModel.Length ||
            cloneModel.Length > ArcEntryEditor.MaxBytes || originalLevel.Length > ArcEntryEditor.MaxBytes ||
            originalLevel.Length != editedLevel.Length)
            throw new InvalidDataException("Expected a bounded, separately keyed model clone and fixed-size level edit.");
        ValidateLevelEdit(originalLevel, editedLevel, originalModelKey, cloneKey);

        var reader = new ArcArchiveReader(source, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads);
        ArcArchive archive = reader.Read();
        var writeEntries = archive.Entries.Select(e => new ArcWriteEntry(e.Name, e.Size, e.StoredCrc, e.StoredTimestamp)).ToArray();
        ValidateOriginalLayout(source, archive, writeEntries);

        var replacements = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long changedBytes = 0;
        foreach (ArcEntry entry in archive.Entries)
        {
            if (entry.Size is <= 0 or > ArcEntryEditor.MaxBytes)
                throw new InvalidDataException("Dataset exceeds candidate bounds: " + entry.Name);
            var bundle = new byte[(int)entry.Size];
            using (var input = reader.OpenEntry(entry)) input.ReadExactly(bundle);
            var sections = ReadComplete(bundle, entry.Name);
            var models = sections.FirstOrDefault(s => s.SectionName == "Models");
            var levels = sections.FirstOrDefault(s => s.SectionName == "Levels");
            if (models is not null && models.Items.Any(i => i.Key == cloneKey))
                throw new InvalidDataException("Clone model key already exists in dataset " + entry.Name);
            var level = levels?.Items.SingleOrDefault(i => i.Key == levelKey);
            if (level is null) continue;
            if (!bundle.AsSpan(level.PayloadOffset, level.PayloadLength).SequenceEqual(originalLevel))
                throw new InvalidDataException("Level key matches a different resource variant in dataset " + entry.Name);
            var model = models?.Items.SingleOrDefault(i => i.Key == originalModelKey);
            if (model is null || model.HeaderWord != 0 ||
                !bundle.AsSpan(model.PayloadOffset, model.PayloadLength).SequenceEqual(originalModel))
                throw new InvalidDataException("Matching level has no exact original treasure model in dataset " + entry.Name);
            if (models!.Items.Count == 65536 || bundle.Length > ArcEntryEditor.MaxBytes - 12 - cloneModel.Length ||
                changedBytes + bundle.Length + 12L + cloneModel.Length > ArcEntryEditor.MaxBytes)
                throw new InvalidDataException("Dataset insertion exceeds the candidate budget.");

            byte[] replacement = InsertModel(bundle, models, cloneKey, cloneModel, model.HeaderWord, level, editedLevel);
            ReadComplete(replacement, entry.Name);
            replacements.Add(entry.Name, replacement);
            changedBytes += replacement.Length;
        }
        if (replacements.Count == 0)
            throw new InvalidDataException("No exact matching level resource exists in the dataset archive.");

        var sourceEntries = archive.Entries.ToDictionary(e => e.Name, StringComparer.Ordinal);
        var outputEntries = writeEntries.Select(e => replacements.TryGetValue(e.Name, out var bytes) ? e with { Size = bytes.Length } : e).ToArray();
        destination.Position = 0;
        ArcArchiveWriter.Write(destination, outputEntries, BlockSize, name => replacements.TryGetValue(name, out var bytes)
            ? new MemoryStream(bytes, writable: false)
            : reader.OpenEntry(sourceEntries[name]));
        return replacements.Keys.ToArray();
    }

    private static void ValidateLevelEdit(byte[] original, byte[] edited, uint originalKey, uint cloneKey)
    {
        var selected = PcLevelPlacementReader.Read(original).Where(p => p.ModelCrc == originalKey && p.ModelOffset >= 0 &&
            BinaryPrimitives.ReadUInt32LittleEndian(edited.AsSpan(p.ModelOffset)) == cloneKey).ToArray();
        if (selected.Length != 1)
            throw new InvalidDataException("Expected exactly one recognized treasure model reference to change.");
        byte[] expected = original.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(expected.AsSpan(selected[0].ModelOffset), cloneKey);
        if (!expected.AsSpan().SequenceEqual(edited))
            throw new InvalidDataException("The candidate level changed outside the selected model reference.");
    }

    // The measured retail archive has 4096-byte alignment and zero padding. Refuse
    // unexpected gaps, trailers or metadata layout before rebuilding any payload.
    private static void ValidateOriginalLayout(Stream source, ArcArchive archive, ArcWriteEntry[] entries)
    {
        var layout = ArcArchiveLayout.Compute(entries, BlockSize);
        if (entries.Length == 0 || layout.TableOffset != archive.Header.TableOffset || layout.Length != source.Length)
            throw new InvalidDataException("Unexpected PC dataset archive layout.");
        var padding = new byte[BlockSize];
        long previousEnd = 4;
        for (int i = 0; i < entries.Length; i++)
        {
            var entry = archive.Entries[i];
            if (entry.Offset != layout.Entries[i].Offset)
                throw new InvalidDataException("Unexpected dataset payload alignment.");
            int gap = (int)(entry.Offset - previousEnd);
            source.Position = previousEnd;
            source.ReadExactly(padding.AsSpan(0, gap));
            if (padding.AsSpan(0, gap).ContainsAnyExcept((byte)0))
                throw new InvalidDataException("Unknown bytes in dataset archive padding.");
            previousEnd = entry.Offset + entry.Size;
        }
    }

    private static IReadOnlyList<PcDatasetFirstSection> ReadComplete(byte[] data, string name)
    {
        var sections = PcDatasetFirstSectionReader.ReadSupportedSections(data);
        if (data.Length < 15 || !data.AsSpan(0, 9).SequenceEqual(new byte[9]))
            throw new InvalidDataException("Unrecognized PC dataset header: " + name);
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(9));
        if (count == 0)
        {
            var bundleName = data.AsSpan(13, data.Length - 14);
            if (bundleName.Length == 0 || bundleName.Length > 255 || data[^1] != 0 ||
                bundleName.ContainsAnyExceptInRange((byte)32, (byte)126))
                throw new InvalidDataException("Unrecognized empty PC dataset: " + name);
            return sections;
        }
        if (count != sections.Count || sections[^1].NextOffset != data.Length ||
            sections.Select(s => s.SectionName).Distinct(StringComparer.Ordinal).Count() != sections.Count)
            throw new InvalidDataException("Incomplete or ambiguous dataset sections: " + name);
        foreach (var section in sections)
        {
            for (int i = 1; i < section.Items.Count; i++)
                if (section.Items[i - 1].Key >= section.Items[i].Key)
                    throw new InvalidDataException("Unordered or duplicate resource keys in dataset " + name);
        }
        return sections;
    }

    private static byte[] InsertModel(byte[] bundle, PcDatasetFirstSection models, uint cloneKey, byte[] cloneModel,
        uint headerWord, PcDatasetItem level, byte[] editedLevel)
    {
        int insertAt = models.Items.FirstOrDefault(i => i.Key > cloneKey)?.PayloadOffset - 12 ?? models.NextOffset;
        int countAt = models.Items[0].PayloadOffset - 16;
        int addedLength = 12 + cloneModel.Length;
        byte[] expanded = new byte[bundle.Length + addedLength];
        bundle.AsSpan(0, insertAt).CopyTo(expanded);
        bundle.AsSpan(insertAt).CopyTo(expanded.AsSpan(insertAt + addedLength));
        BinaryPrimitives.WriteUInt32LittleEndian(expanded.AsSpan(countAt), (uint)models.Items.Count + 1);
        BinaryPrimitives.WriteUInt32LittleEndian(expanded.AsSpan(insertAt), cloneKey);
        BinaryPrimitives.WriteUInt32LittleEndian(expanded.AsSpan(insertAt + 4), (uint)cloneModel.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(expanded.AsSpan(insertAt + 8), headerWord);
        cloneModel.CopyTo(expanded, insertAt + 12);
        editedLevel.CopyTo(expanded, level.PayloadOffset + (level.PayloadOffset >= insertAt ? addedLength : 0));
        return expanded;
    }
}
