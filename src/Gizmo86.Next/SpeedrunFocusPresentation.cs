/// <summary>
/// UI-only projection for the Speedrun Focus panel. The caller supplies values
/// from the existing clock and comparison table; this type never estimates a
/// pace or invents a reference.
/// </summary>
internal sealed record SpeedrunFocusPresentation(
    string ClockModeLabel,
    string ClockDetails,
    string GlobalTime,
    string TimerState,
    string SplitVisit,
    string SplitLevel,
    string SplitTime,
    string ReferenceLabel,
    string ReferenceTime,
    string ComparableDelta)
{
    internal sealed record Visit(string Number, string Level, string Split, string Benchmark,
        string Delta, string State, int Direction);

    internal static Visit CreateVisit(string number, string level, bool active, bool? completed,
        long elapsed, long? priorBest, string? timingBasis, long? imported, string? importedBasis,
        Func<long, string> formatTime, string referenceLabel = "CSV")
    {
        bool canCompare = (active || completed == true) && timingBasis is not null;
        bool importedMatch = canCompare && imported > 0 && timingBasis == importedBasis;
        long? benchmark = importedMatch ? imported : canCompare && priorBest > 0 ? priorBest : null;
        string benchmarkText = benchmark is long matched
            ? $"{formatTime(matched)} ({(importedMatch ? referenceLabel : "PB")})"
            : imported is long unmatched && unmatched > 0
                ? $"{formatTime(unmatched)} ({referenceLabel}, {(!active && completed != true ? "reference only" : importedBasis is null || timingBasis is null ? "basis unconfirmed" : "basis differs")})"
                : "No benchmark";
        int direction = benchmark is long target ? elapsed.CompareTo(target) : 0;
        string delta = benchmark is not long reference || direction == 0 ? "-" :
            (direction < 0 ? "-" : "+") + formatTime(Math.Abs(elapsed - reference));
        return new Visit(number, level, formatTime(elapsed), benchmarkText, delta,
            active ? "Current" : completed == true ? "Completed" : completed == false ? "Interrupted" : "Saved",
            direction);
    }

    internal static SpeedrunFocusPresentation Create(
        bool precisionMode,
        bool includeLoadingTime,
        string timingSource,
        string globalTime,
        string timerState,
        bool pauseInBook,
        string? activeVisit,
        string? activeLevel,
        string? activeSplitTime,
        long? activeSplitTicks,
        string? matchedReferenceTime,
        long? matchedReferenceTicks,
        string? referenceProvenance,
        Func<long, long, string> formatDifference)
    {
        ArgumentNullException.ThrowIfNull(formatDifference);

        bool hasActiveSplit = !string.IsNullOrWhiteSpace(activeVisit) &&
            !string.IsNullOrWhiteSpace(activeLevel) && activeSplitTicks is not null;
        bool hasMatchedReference = hasActiveSplit && matchedReferenceTicks is not null &&
            !string.IsNullOrWhiteSpace(matchedReferenceTime);

        string delta = hasMatchedReference
            ? formatDifference(activeSplitTicks!.Value, matchedReferenceTicks!.Value)
            : "";

        string clockMode = precisionMode ? "RTA" : "FRAME-BASED";
        string loadMode = includeLoadingTime ? "LOADS INCLUDED" : "LOADLESS";
        return new SpeedrunFocusPresentation(
            $"{clockMode} · {loadMode}",
            $"{timingSource} · level loads {(includeLoadingTime ? "included" : "excluded")} · " +
                $"book menu {(pauseInBook ? "pauses" : "does not pause")} the timer",
            globalTime,
            timerState,
            hasActiveSplit ? activeVisit! : "No active visit",
            hasActiveSplit ? activeLevel! : "Waiting for a loaded level",
            hasActiveSplit ? activeSplitTime ?? "—" : "—",
            hasMatchedReference
                ? $"Imported comparison · {referenceProvenance ?? "source not recorded"}"
                : "No matching imported reference",
            hasMatchedReference ? matchedReferenceTime! : "—",
            hasMatchedReference && delta.Length > 0 ? delta : "—");
    }
}
