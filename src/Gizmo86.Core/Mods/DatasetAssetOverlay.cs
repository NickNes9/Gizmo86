using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Mods;

internal sealed record ArcAssetReplacement(string Section, ArcEntry Entry, byte[] Original, byte[] Modified);

/// <summary>Propagate edits into structurally identified, byte-identical embedded resources.</summary>
internal static class DatasetAssetOverlay
{
    internal static bool Stage(string archive, string output, IReadOnlyList<ArcAssetReplacement> assets,
        Action<string>? report)
    {
        if (assets.Count == 0 || !File.Exists(archive)) return false;
        using var source = File.OpenRead(archive);
        var bundles = new ArcArchiveReader(source, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads).Read();
        var lookup = assets.GroupBy(asset => (asset.Section, asset.Entry.StoredCrc))
            .ToDictionary(group => group.Key, group => group.ToArray());
        var edits = new Dictionary<ArcEntry, byte[]>();
        var counts = new Dictionary<ArcAssetReplacement, int>();
        int variants = 0;
        foreach (ArcEntry bundle in bundles.Entries)
        {
            if (bundle.Size == 0) continue;
            if (bundle.Size > ArcEntryEditor.MaxBytes)
                throw new InvalidDataException("Dataset exceeds edit budget: " + bundle.Name);
            var payload = new byte[(int)bundle.Size];
            source.Position = bundle.Offset;
            source.ReadExactly(payload);
            var sections = PcDatasetFirstSectionReader.ReadSupportedSections(payload);
            if (sections.Count == 0)
            {
                // Empty PC bundles contain only the zero section count and a name.
                if (payload.Length >= 13 && payload.AsSpan(0, 13).SequenceEqual(new byte[13])) continue;
                throw new InvalidDataException("Unrecognized dataset: " + bundle.Name);
            }
            if (sections.Count != System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(9,4)) ||
                sections[^1].NextOffset != payload.Length)
                throw new InvalidDataException("Incomplete dataset layout: " + bundle.Name);
            foreach (var section in sections)
            foreach (var item in section.Items)
            {
                if (!lookup.TryGetValue((section.SectionName, item.Key), out var candidates)) continue;
                var identical = candidates.Where(asset => asset.Original.AsSpan().SequenceEqual(
                    payload.AsSpan(item.PayloadOffset, item.PayloadLength))).ToArray();
                if (identical.Length == 0) { variants++; continue; }
                if (identical.Length > 1 && identical.Skip(1).Any(asset =>
                    !asset.Modified.AsSpan().SequenceEqual(identical[0].Modified)))
                    throw new InvalidDataException("Conflicting identical embedded resource targets.");
                var match = identical[0];
                var span = new ArcEntry(bundle.Name + "/" + section.SectionName + "/" + item.PayloadOffset,
                    bundle.Offset + item.PayloadOffset, item.PayloadLength, item.Key, bundle.StoredTimestamp);
                edits.Add(span, match.Modified);
                counts[match] = counts.GetValueOrDefault(match) + 1;
            }
        }
        foreach (var asset in assets)
            report?.Invoke($"{asset.Entry.Name}: {counts.GetValueOrDefault(asset)} exact embedded dataset copies.");
        if (variants > 0) report?.Invoke($"{variants} embedded resources shared a key but differed in bytes. Their variants were preserved.");
        if (edits.Count == 0) return false;
        ArcEntryEditor.Stage(source, output, edits);
        return true;
    }
}
