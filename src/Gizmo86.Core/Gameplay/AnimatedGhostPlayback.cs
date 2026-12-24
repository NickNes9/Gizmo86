using System.Diagnostics.CodeAnalysis;

namespace Gizmo86.Core.Gameplay;

/// <summary>Chooses recorded draw poses within the current visit, without loading levels or changing gameplay.</summary>
public sealed class AnimatedGhostPlayback
{
    private readonly AnimatedGhostRun _run;

    public AnimatedGhostPlayback(AnimatedGhostRun run)
    {
        AnimatedGhostCodec.Validate(run);
        _run = run;
    }

    /// <summary>
    /// Advances from the last selected visit to the next matching level in capture order.
    /// Call only for a newly observed normal level arrival, not for each render frame.
    /// </summary>
    public int FindNextVisit(uint observedLevelCrc, int afterIndex = -1)
    {
        if (afterIndex < -1) throw new ArgumentOutOfRangeException(nameof(afterIndex));
        if (afterIndex >= _run.Visits.Length || observedLevelCrc == 0) return -1;
        for (int index = afterIndex + 1; index < _run.Visits.Length; index++)
            if (_run.Visits[index].LevelCrc == observedLevelCrc)
                return index;
        return -1;
    }

    /// <summary>Get the exact stable resource identity the renderer must resolve before asking for a pose.</summary>
    public bool TryGetRequiredRig(int visitIndex, uint observedLevelCrc, long elapsedTicks, string? runtimeBuild,
        out AnimatedGhostRig rig)
    {
        rig = default;
        if (!TryFindFrame(visitIndex, observedLevelCrc, elapsedTicks, runtimeBuild, out AnimatedGhostFrame? frame))
            return false;
        rig = frame.Rig;
        return true;
    }

    /// <summary>
    /// Samples the last captured pose at or before an elapsed visit time. The palette is never
    /// blended across samples or applied to a different model, build, or rig. The renderer
    /// should resolve the recorded character independently, not assume the active player is that character.
    /// </summary>
    public bool TrySample(int visitIndex, uint observedLevelCrc, long elapsedTicks, string? runtimeBuild,
        AnimatedGhostRig resolvedRenderRig, [NotNullWhen(true)] out AnimatedGhostFrame? pose)
    {
        if (TryFindFrame(visitIndex, observedLevelCrc, elapsedTicks, runtimeBuild, out AnimatedGhostFrame? frame) &&
            frame.Rig == resolvedRenderRig)
        {
            pose = frame;
            return true;
        }
        pose = null;
        return false;
    }

    private bool TryFindFrame(int visitIndex, uint observedLevelCrc, long elapsedTicks, string? runtimeBuild,
        [NotNullWhen(true)] out AnimatedGhostFrame? pose)
    {
        pose = null;
        if ((uint)visitIndex >= (uint)_run.Visits.Length ||
            !string.Equals(_run.BuildFingerprint, runtimeBuild, StringComparison.OrdinalIgnoreCase))
            return false;
        AnimatedGhostVisit visit = _run.Visits[visitIndex];
        if (observedLevelCrc != visit.LevelCrc || elapsedTicks < visit.Frames[0].ElapsedTicks ||
            elapsedTicks > visit.DurationTicks)
            return false;

        int lower = 0, upper = visit.Frames.Length - 1;
        while (lower < upper)
        {
            int middle = lower + (upper - lower + 1) / 2;
            if (visit.Frames[middle].ElapsedTicks <= elapsedTicks)
                lower = middle;
            else
                upper = middle - 1;
        }
        pose = visit.Frames[lower];
        return true;
    }
}
