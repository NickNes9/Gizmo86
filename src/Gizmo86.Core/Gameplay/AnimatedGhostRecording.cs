using System.Collections.Immutable;
using System.Numerics;

namespace Gizmo86.Core.Gameplay;

/// <summary>Stable game resource keys, never pointers or a character label.</summary>
public readonly record struct AnimatedGhostRig(uint CharacterKey, uint ModelKey, uint RigKey, int BoneCount);

/// <summary>
/// A rendered pose, timed from the start of its visit. The skin palette is the sequence
/// of native 64-byte matrices as captured; the recorded world-space root is stored separately.
/// Playback must not assume it should multiply the root into the palette again.
/// </summary>
public sealed record AnimatedGhostFrame(
    long ElapsedTicks,
    AnimatedGhostRig Rig,
    Matrix4x4 RootTransform,
    ImmutableArray<Matrix4x4> SkinPalette);

/// <summary>A distinct, naturally observed level visit. All time values use 100 ns .NET ticks.</summary>
public sealed record AnimatedGhostVisit(
    uint LevelCrc,
    int VisitNumber,
    long StartTicks,
    long DurationTicks,
    ImmutableArray<AnimatedGhostFrame> Frames)
{
    public long EndTicks => StartTicks + DurationTicks;
}

/// <summary>A portable rendered performance, not a legacy position-route document.</summary>
public sealed record AnimatedGhostRun(
    string BuildFingerprint,
    bool IsPracticeCopy,
    ImmutableArray<AnimatedGhostVisit> Visits)
{
    public long DurationTicks => Visits.IsDefaultOrEmpty ? 0 : Visits[^1].EndTicks;
}
