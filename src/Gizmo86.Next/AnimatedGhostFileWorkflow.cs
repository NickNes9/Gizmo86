using System.Diagnostics.CodeAnalysis;
using Gizmo86.Core.Gameplay;

/// <summary>The animated-file actions offered by the read-only timeline and practice editor.</summary>
internal static class AnimatedGhostFileWorkflow
{
    internal static AnimatedGhostFileTimeline Open(string filename)
    {
        using var source = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 64 * 1024, FileOptions.SequentialScan);
        return new(AnimatedGhostCodec.Read(source));
    }

    /// <summary>Exports a complete file or none at all. Never even replaces a pre-existing output.</summary>
    internal static void ExportNew(string filename, AnimatedGhostRun run)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filename);
        string destination = Path.GetFullPath(filename);
        if (File.Exists(destination))
            throw new IOException("That file already exists. Choose a new name to preserve the original.");

        string directory = Path.GetDirectoryName(destination)
            ?? throw new ArgumentException("Choose a file name.", nameof(filename));
        string temporary = Path.Combine(directory, $".ghost-{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                       bufferSize: 64 * 1024, FileOptions.SequentialScan))
            {
                created = true;
                AnimatedGhostCodec.Write(output, run);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, destination, overwrite: false);
            created = false;
        }
        finally
        {
            if (created) File.Delete(temporary);
        }
    }
}

internal sealed class AnimatedGhostFileTimeline(AnimatedGhostRun run)
{
    private readonly AnimatedGhostPlayback _playback = new(run);
    internal AnimatedGhostRun Run { get; } = run;

    /// <summary>Reads file data for inspection only. Neither a locally matched rig nor a game renderer is involved.</summary>
    internal bool TryPreview(int visitIndex, long elapsed, [NotNullWhen(true)] out AnimatedGhostFrame? frame)
    {
        frame = null;
        if ((uint)visitIndex >= (uint)Run.Visits.Length) return false;
        uint level = Run.Visits[visitIndex].LevelCrc;
        return _playback.TryGetRequiredRig(visitIndex, level, elapsed, Run.BuildFingerprint, out var rig) &&
            _playback.TrySample(visitIndex, level, elapsed, Run.BuildFingerprint, rig, out frame);
    }

    internal AnimatedGhostFileTimeline ReplaceVisit(int visitNumber, AnimatedGhostFileTimeline take, int takeVisitNumber) =>
        new(AnimatedGhostPracticeEditor.ReplaceVisit(Run, visitNumber, take.Run, takeVisitNumber));

    internal AnimatedGhostFileTimeline AppendVisit(AnimatedGhostFileTimeline take, int takeVisitNumber) =>
        new(AnimatedGhostPracticeEditor.AppendVisit(Run, take.Run, takeVisitNumber));
}
