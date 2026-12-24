using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;

namespace Gizmo86.Next;

internal sealed record AnimationAssetModelMatch(ArcEntry ModelEntry, ModelSurface Surface, CharacterRig Rig);
internal sealed record AnimationAssetModelSearch(AnimationAssetModelMatch? Match, string Message);

/// <summary>Finds a real skinned model for a standalone clip only after clip, rig, and skin-palette agreement.</summary>
internal static class AnimationAssetModelResolver
{
    private const int MaxClipBytes = 16 * 1024 * 1024;
    private const int MaxModelBytes = 32 * 1024 * 1024;
    private const int MaxCandidates = 96;
    private const long MaxCandidateBytes = 256L * 1024 * 1024;

    public static AnimationAssetModelSearch Find(string dataDirectory, string animationArchivePath,
        ArcEntry animationEntry, CancellationToken token = default)
    {
        string rigPath = Path.Combine(dataDirectory, "characte.arc");
        string modelPath = Path.Combine(dataDirectory, "models.arc");
        if (!File.Exists(rigPath) || !File.Exists(modelPath) || !File.Exists(animationArchivePath))
            return new(null, "Standalone animation preview needs the PC character, model, and animation archives.");
        if (animationEntry.Size is <= 0 or > MaxClipBytes)
            return new(null, "This clip exceeds the 16 MiB safe preview limit; metadata remains available.");

        AnimationClipSummary summary;
        using (var archiveFile = File.OpenRead(animationArchivePath))
        {
            var archive = new ArcArchiveReader(archiveFile);
            _ = archive.Read();
            using Stream clipStream = archive.OpenEntry(animationEntry);
            byte[] clipBytes = new byte[checked((int)animationEntry.Size)];
            clipStream.ReadExactly(clipBytes);
            token.ThrowIfCancellationRequested();
            summary = AnimationClipReader.ReadSummary(clipBytes);
        }

        List<CharacterRig> rigs = ReadRigs(rigPath, token);
        AnimationRigAssociationResult clipAssociation = AnimationRigAssociationResolver.ResolveDetailed(
            animationEntry.Name, summary.BoneChannelCount, rigs);
        CharacterRig? resolvedRig = ResolveClipRig(animationEntry.Name, summary.BoneChannelCount, rigs);
        if (resolvedRig is not { } rig)
            return new(null, clipAssociation.Candidates.Count > 0
                ? "The clip's rig is ambiguous for its decoded channel count. Showing metadata only; no skeleton preview was guessed."
                : "No supported rig matches this clip's decoded channel count. Showing metadata only.");

        using var modelFile = File.OpenRead(modelPath);
        var modelArchive = new ArcArchiveReader(modelFile);
        ArcEntry[] candidates = FindModelCandidates(modelArchive.Read().Entries, rigs, rig, token);
        if (candidates.Length == 0)
            return new(null, $"Clip rig {rig.Name} is known, but no model entry has a direct supported association. Showing metadata only.");
        if (candidates.Length > MaxCandidates)
            return new(null, $"More than {MaxCandidates} model candidates match {rig.Name}; narrow the model list before previewing.");

        long inspectedBytes = 0;
        foreach (ArcEntry candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (inspectedBytes + candidate.Size > MaxCandidateBytes)
                return new(null, $"The safe search budget was reached while checking models for {rig.Name}; showing metadata only.");
            inspectedBytes += candidate.Size;
            try
            {
                using Stream modelStream = modelArchive.OpenEntry(candidate);
                byte[] modelBytes = new byte[checked((int)candidate.Size)];
                modelStream.ReadExactly(modelBytes);
                ModelSurface surface = ModelSurfaceReader.Load(modelBytes, dataDirectory, token);
                int[] palette = surface.Parts.SelectMany(part => part.Skinning?.BonePalette ?? [])
                    .Where(index => index >= 0).Distinct().ToArray();
                if (MatchesSkinPalette(candidate.Name, rigs, palette, rig))
                    return new(new(candidate, surface, rig),
                        $"Verified {animationEntry.Name} against {candidate.Name} and the {rig.Name} skin palette.");
            }
            catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException or ArgumentException or
                OverflowException or UnauthorizedAccessException)
            {
                // A bad or unrelated candidate must not prevent checking the rest of the bounded set.
            }
        }
        return new(null, $"Clip rig {rig.Name} was identified, but no candidate model's decoded skin palette matched it. Showing metadata only.");
    }

    internal static ArcEntry[] FindModelCandidates(IEnumerable<ArcEntry> entries, IReadOnlyList<CharacterRig> rigs,
        CharacterRig expectedRig, CancellationToken token = default) =>
        entries.Where(entry => entry.Size is > 0 and <= MaxModelBytes)
            .Select(entry =>
            {
                token.ThrowIfCancellationRequested();
                return (Entry: entry, Association: CharacterRigAssociationResolver.Resolve(entry.Name, rigs));
            })
            // Compare the association's actual rig, not the wrapper that describes how it matched.
            .Where(candidate => ReferenceEquals(candidate.Association?.Rig, expectedRig))
            .OrderBy(candidate => candidate.Association!.Kind switch
            {
                CharacterRigAssociationKind.ModelName => 0,
                CharacterRigAssociationKind.KnownAlias => 1,
                _ => 2
            })
            .ThenBy(candidate => candidate.Entry.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(candidate => candidate.Entry.Offset)
            .Take(MaxCandidates + 1)
            .Select(candidate => candidate.Entry)
            .ToArray();

    internal static CharacterRig? ResolveClipRig(string entryName, int boneChannelCount,
        IReadOnlyList<CharacterRig> rigs)
    {
        AnimationRigAssociationResult result = AnimationRigAssociationResolver.ResolveDetailed(
            entryName, boneChannelCount, rigs);
        return result.Rig is { } rig && rig.Bones.Count == boneChannelCount ? rig : null;
    }

    internal static bool MatchesSkinPalette(string modelEntryName, IReadOnlyList<CharacterRig> rigs,
        IReadOnlyList<int> palette, CharacterRig expectedRig) =>
        palette.Any(index => index >= 0) &&
        CharacterRigAssociationResolver.Resolve(modelEntryName, rigs, palette) is { } association &&
        ReferenceEquals(association.Rig, expectedRig);

    static List<CharacterRig> ReadRigs(string archivePath, CancellationToken token)
    {
        var rigs = new List<CharacterRig>();
        using var file = File.OpenRead(archivePath);
        var archive = new ArcArchiveReader(file);
        foreach (ArcEntry entry in archive.Read().Entries)
        {
            token.ThrowIfCancellationRequested();
            if (entry.Size is <= 0 or > 2 * 1024 * 1024) continue;
            try
            {
                using Stream stream = archive.OpenEntry(entry);
                byte[] bytes = new byte[checked((int)entry.Size)];
                stream.ReadExactly(bytes);
                rigs.Add(CharacterRigReader.Read(bytes));
            }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException or NotSupportedException or ArgumentException or OverflowException)
            {
                // Invalid rig resources are ignored; they cannot be used as preview evidence.
            }
        }
        return rigs;
    }
}
