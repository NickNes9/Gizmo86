namespace Gizmo86.Core.Gameplay;

/// <summary>Edits performances into immutable practice copies. Never writes to either input recording.</summary>
public static class AnimatedGhostPracticeEditor
{
    /// <summary>
    /// Replaces the selected occurrence of a level with a retake on the same build and
    /// same ordered character/rig sequence, preserving other visits and their intervening gaps.
    /// </summary>
    public static AnimatedGhostRun ReplaceVisit(AnimatedGhostRun original, int visitNumber,
        AnimatedGhostRun retake, int retakeVisitNumber)
    {
        ValidatePair(original, retake);
        int targetIndex = FindVisit(original, visitNumber);
        AnimatedGhostVisit target = original.Visits[targetIndex];
        AnimatedGhostVisit incoming = retake.Visits[FindVisit(retake, retakeVisitNumber)];
        if (target.LevelCrc != incoming.LevelCrc || !RigSequence(target).SequenceEqual(RigSequence(incoming)))
            throw new InvalidDataException("A retake must match the selected level and its character/model/rig sequence.");

        long delta = incoming.DurationTicks - target.DurationTicks;
        var visits = original.Visits.ToBuilder();
        visits[targetIndex] = target with { DurationTicks = incoming.DurationTicks, Frames = incoming.Frames };
        for (int index = targetIndex + 1; index < visits.Count; index++)
            visits[index] = visits[index] with { StartTicks = visits[index].StartTicks + delta };
        return PracticeCopy(original, visits.ToImmutable());
    }

    /// <summary>Appends a selected visit of a take recorded on the matching build to make a combined practice run.</summary>
    public static AnimatedGhostRun AppendVisit(AnimatedGhostRun original, AnimatedGhostRun take, int takeVisitNumber)
    {
        ValidatePair(original, take);
        AnimatedGhostVisit last = original.Visits[^1];
        if (last.VisitNumber == int.MaxValue)
            throw new InvalidDataException("The combined animated ghost has no remaining visit numbers.");
        AnimatedGhostVisit incoming = take.Visits[FindVisit(take, takeVisitNumber)] with
        {
            StartTicks = last.EndTicks,
            VisitNumber = last.VisitNumber + 1
        };
        return PracticeCopy(original, original.Visits.Add(incoming));
    }

    private static AnimatedGhostRun PracticeCopy(AnimatedGhostRun original,
        System.Collections.Immutable.ImmutableArray<AnimatedGhostVisit> visits)
    {
        var copy = original with { IsPracticeCopy = true, Visits = visits };
        AnimatedGhostCodec.Validate(copy);
        return copy;
    }

    private static IEnumerable<AnimatedGhostRig> RigSequence(AnimatedGhostVisit visit)
    {
        AnimatedGhostRig? last = null;
        foreach (AnimatedGhostFrame frame in visit.Frames)
        {
            if (frame.Rig == last) continue;
            last = frame.Rig;
            yield return frame.Rig;
        }
    }

    private static void ValidatePair(AnimatedGhostRun first, AnimatedGhostRun second)
    {
        AnimatedGhostCodec.Validate(first);
        AnimatedGhostCodec.Validate(second);
        if (!AnimatedGhostCodec.BuildMatches(first.BuildFingerprint, second.BuildFingerprint))
            throw new InvalidDataException("Practice takes must have a matching game build/content fingerprint.");
    }

    private static int FindVisit(AnimatedGhostRun run, int ordinal)
    {
        for (int index = 0; index < run.Visits.Length; index++)
            if (run.Visits[index].VisitNumber == ordinal)
                return index;
        throw new InvalidDataException($"Animated ghost visit {ordinal} was not found.");
    }
}
