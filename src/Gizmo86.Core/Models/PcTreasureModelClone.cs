using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Models;

/// <summary>Offline candidate bytes for a separately keyed treasure model.</summary>
internal sealed record PcTreasureModelCloneCandidate(uint ModelCrc, byte[] LevelPayload, byte[] ModelPayload,
    uint OriginalModelCrc, byte[] OriginalModelPayload);

/// <summary>
/// Assembles candidate bytes using the native ERModel uniform-scale scalar. The engine
/// applies this scalar to the instance basis before transforming the local model bounds.
/// Mesh, bounds, and all remaining payload bytes are preserved in the clone. Dataset
/// routing and live behavior require separate validation.
/// </summary>
internal static class PcTreasureModelClone
{
    // Verified against 1,429 canonical-name records in the retail PC models.arc.
    // Other names (including punctuation and leading digits) are outside this contract.
    internal static uint CanonicalModelKey(string name)
    {
        if (string.IsNullOrEmpty(name) || !char.IsAsciiLetter(name[0]) || name.Length > 96 ||
            name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            throw new InvalidDataException("Expected a canonical ASCII model identifier.");
        uint crc = uint.MaxValue;
        foreach (char c in name)
        {
            crc ^= char.ToUpperInvariant(c);
            for (int bit = 0; bit < 8; bit++)
                crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xEDB88320u);
        }
        return ~crc;
    }

    internal static PcTreasureModelCloneCandidate WriteVisualCandidate(Stream source, Stream destination,
        byte[] level, uint placementId, string cloneName, float scale)
    {
        if (ReferenceEquals(source, destination) || !destination.CanWrite || !destination.CanSeek || destination.Length != 0)
            throw new ArgumentException("Use a separate, empty candidate archive stream.", nameof(destination));

        uint cloneKey = CanonicalModelKey(cloneName);
        uint modelKey = FindPlacement(level, placementId).ModelCrc!.Value;

        var reader = new ArcArchiveReader(source, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads);
        var entries = reader.Read().Entries;
        if (entries.Any(e => e.StoredCrc == cloneKey || e.Name.Equals(cloneName, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Clone name or model key already exists in the source archive.");
        var matches = entries.Where(e => e.StoredCrc == modelKey).ToArray();
        if (matches.Length != 1 || matches[0].Size is <= 0 or > ArcEntryEditor.MaxBytes)
            throw new InvalidDataException("Expected exactly one bounded source model for this placement.");
        ArcEntry original = matches[0];
        if (CanonicalModelKey(original.Name) != modelKey)
            throw new InvalidDataException("Original model identity does not match its canonical name.");

        using var input = reader.OpenEntry(original);
        byte[] payload = new byte[(int)original.Size];
        input.ReadExactly(payload);
        if (!ModelSurfaceReader.Read(payload).Name.Equals(original.Name, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Embedded model name does not match its archive entry.");
        var candidate = CreateNativeScaleCandidate(payload, level, placementId, cloneName, scale);

        // Retail models.arc is byte-tight and ordered by stored key. Keep every existing
        // payload and its metadata, insert one separately named resource in that order.
        var outputEntries = entries.Select(e => new ArcWriteEntry(e.Name, e.Size, e.StoredCrc, e.StoredTimestamp))
            .Append(new(cloneName, candidate.ModelPayload.Length, cloneKey, original.StoredTimestamp))
            .OrderBy(e => e.StoredCrc).ToArray();
        var existing = entries.ToDictionary(e => e.Name, StringComparer.Ordinal);
        using var clone = new MemoryStream(candidate.ModelPayload, writable: false);
        destination.Position = 0;
        ArcArchiveWriter.Write(destination, outputEntries, 1, name =>
            name == cloneName ? clone : reader.OpenEntry(existing[name]));
        return candidate;
    }

    internal static PcTreasureModelCloneCandidate CreateNativeScaleCandidate(byte[] originalModel,
        byte[] level, uint placementId, string cloneName, float uniformScale)
    {
        if (!PcLevelPlacementEditor.IsValidScale(new Vector3(uniformScale)))
            throw new InvalidDataException("Treasure clone requires a finite positive uniform scale.");
        PcLevelPlacement placement = FindPlacement(level, placementId);
        uint modelKey = placement.ModelCrc!.Value;
        uint cloneKey = CanonicalModelKey(cloneName);
        if (cloneKey == modelKey)
            throw new InvalidDataException("Clone name must have a distinct model key.");
        ModelSurface surface = ModelSurfaceReader.Read(originalModel);
        if (CanonicalModelKey(surface.Name) != modelKey || cloneName.Length != surface.Name.Length)
            throw new InvalidDataException("Use a new model name with the same length as the matching original embedded name.");
        if (ReadNativeUniformScale(originalModel, surface) != 1f)
            throw new InvalidDataException("Expected the original treasure model's unit scale.");
        ValidateLocalBounds(originalModel, surface);

        byte[] model = originalModel.ToArray();
        Encoding.ASCII.GetBytes(cloneName).CopyTo(model, 6);
        BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(8 + surface.Name.Length), uniformScale);
        ModelSurface clonedSurface = ModelSurfaceReader.Read(model);
        if (clonedSurface.Name != cloneName || ReadNativeUniformScale(model, clonedSurface) != uniformScale)
            throw new InvalidDataException("Cloned model header did not round-trip.");

        byte[] editedLevel = level.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(editedLevel.AsSpan(placement.ModelOffset), cloneKey);
        return new(cloneKey, editedLevel, model, modelKey, originalModel.ToArray());
    }

    private static PcLevelPlacement FindPlacement(byte[] level, uint placementId)
    {
        PcLevelPlacement[] placements = PcLevelPlacementReader.Read(level)
            .Where(p => p.Id == placementId && p.ModelOffset >= 0).ToArray();
        if (placements.Length != 1 || placements[0].ModelCrc is null ||
            placements[0].Kind is not (PcPlacementKind.Idol or PcPlacementKind.GoldIdol or PcPlacementKind.Artifact))
            throw new InvalidDataException("Expected one recognized treasure placement with a model key.");
        return placements[0];
    }

    internal static uint TreasureModelKey(byte[] level, uint placementId) => FindPlacement(level, placementId).ModelCrc!.Value;

    internal static void ValidateScaleSource(byte[] originalModel, uint modelKey, string archiveName)
    {
        var surface = ModelSurfaceReader.Read(originalModel);
        if (!surface.Name.Equals(archiveName, StringComparison.OrdinalIgnoreCase) ||
            CanonicalModelKey(surface.Name) != modelKey || ReadNativeUniformScale(originalModel, surface) != 1f)
            throw new InvalidDataException("Expected a matching unit-scale canonical treasure model.");
        ValidateLocalBounds(originalModel, surface);
    }

    internal static float ReadNativeUniformScale(byte[] model) =>
        ReadNativeUniformScale(model, ModelSurfaceReader.Read(model));

    private static float ReadNativeUniformScale(byte[] model, ModelSurface surface)
    {
        float scale = BinaryPrimitives.ReadSingleLittleEndian(model.AsSpan(8 + surface.Name.Length));
        if (!PcLevelPlacementEditor.IsValidScale(new Vector3(scale)))
            throw new InvalidDataException("The model scale is outside the supported positive finite range.");
        return scale;
    }

    // ERModel_Read reads a 16-byte center/radius sphere followed by two 24-byte AABBs
    // after geometry. All six retail treasure resources have identical boxes equal to the
    // decoded vertex extent, and a sphere radius matching the farthest vertex. Bound the
    // clone operation to that measured local-coordinate layout and preserve it byte-for-byte.
    private static void ValidateLocalBounds(byte[] model, ModelSurface surface)
    {
        if (surface.TriangleCount == 0 || surface.Parts.Any(p => p.Skinning is not null) ||
            model.Length - surface.ParsedByteCount < 64)
            throw new InvalidDataException("Expected decoded non-skinned geometry and the treasure local bounds.");
        int offset = checked((int)surface.ParsedByteCount);
        Vector3 ReadVector(int relativeOffset) => new(
            BinaryPrimitives.ReadSingleLittleEndian(model.AsSpan(offset + relativeOffset)),
            BinaryPrimitives.ReadSingleLittleEndian(model.AsSpan(offset + relativeOffset + 4)),
            BinaryPrimitives.ReadSingleLittleEndian(model.AsSpan(offset + relativeOffset + 8)));
        Vector3 center = ReadVector(0);
        float radius = BinaryPrimitives.ReadSingleLittleEndian(model.AsSpan(offset + 12));
        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        float farthest = 0;
        foreach (var vertex in surface.Parts.SelectMany(part => part.Positions))
        {
            min = Vector3.Min(min, vertex);
            max = Vector3.Max(max, vertex);
            farthest = Math.Max(farthest, Vector3.Distance(center, vertex));
        }
        if (!float.IsFinite(radius) || radius <= 0 || !float.IsFinite(farthest) ||
            Math.Abs(radius - farthest) > Math.Max(1e-6f, radius * 1e-5f) ||
            ReadVector(16) != min || ReadVector(28) != max || ReadVector(40) != min || ReadVector(52) != max)
            throw new InvalidDataException("Treasure local bounds do not match the validated vertex extent.");
    }
}
