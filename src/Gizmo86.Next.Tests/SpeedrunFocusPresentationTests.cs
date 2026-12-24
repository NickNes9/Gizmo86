using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class SpeedrunFocusPresentationTests
{
    [Fact]
    public void FocusVisitsShowActualSegmentsInVisitOrderIncludingRepeatedLevels()
    {
        var first = SpeedrunFocusPresentation.CreateVisit("Visit 001", "Camp", false, true, 14, null, "qpc", null, null, n => $"{n}s");
        var second = SpeedrunFocusPresentation.CreateVisit("Visit 002", "Jungle", false, true, 9, null, "qpc", 11, "qpc", n => $"{n}s");
        var third = SpeedrunFocusPresentation.CreateVisit("Visit 003", "Camp", true, false, 16, 14, "qpc", null, null, n => $"{n}s");

        Assert.Equal("No benchmark", first.Benchmark);
        Assert.Equal("9s", second.Split);
        Assert.Equal("-2s", second.Delta);
        Assert.Equal(-1, second.Direction);
        Assert.Equal("16s", third.Split);
        Assert.Equal("14s (PB)", third.Benchmark);
        Assert.Equal("+2s", third.Delta);
        Assert.Equal(1, third.Direction);
        Assert.Equal("Current", third.State);
    }

    [Fact]
    public void UnknownAndMismatchedCsvBasesAndInterruptedAttemptsDoNotShowDelta()
    {
        var unknown = SpeedrunFocusPresentation.CreateVisit("Visit 001", "Camp", false, true, 14, null, "qpc", 12, null, n => $"{n}s");
        var mismatch = SpeedrunFocusPresentation.CreateVisit("Visit 002", "Camp", false, true, 14, null, "qpc", 12, "frames", n => $"{n}s");
        var interrupted = SpeedrunFocusPresentation.CreateVisit("Visit 003", "Camp", false, false, 14, 10, "qpc", 12, "qpc", n => $"{n}s");

        Assert.Equal("12s (CSV, basis unconfirmed)", unknown.Benchmark);
        Assert.Equal("12s (CSV, basis differs)", mismatch.Benchmark);
        Assert.Equal("-", unknown.Delta);
        Assert.Equal("-", mismatch.Delta);
        Assert.Equal("-", interrupted.Delta);
        Assert.Equal("Interrupted", interrupted.State);
    }

    [Fact]
    public void ExternalRankingSourceIsNamedWithoutCallingItCsv()
    {
        var visit = SpeedrunFocusPresentation.CreateVisit("Visit 004", "KaBOOM!", true, null,
            120, null, "qpc;loads:excluded;book:False;focus:False", 130,
            "qpc;loads:excluded;book:False;focus:False", n => $"{n} ticks", "SRC #1");

        Assert.Equal("130 ticks (SRC #1)", visit.Benchmark);
        Assert.Equal("-10 ticks", visit.Delta);
    }

    [Fact]
    public void PrecisionFocusUsesLoadlessQpcLabelAndConfiguredBookPause()
    {
        var view = SpeedrunFocusPresentation.Create(
            precisionMode: true,
            includeLoadingTime: false,
            timingSource: "Elapsed time · game memory sampled with a 1 ms target",
            globalTime: "00:00:12.3456789",
            timerState: "Global timer is running.",
            pauseInBook: true,
            activeVisit: null,
            activeLevel: null,
            activeSplitTime: null,
            activeSplitTicks: null,
            matchedReferenceTime: null,
            matchedReferenceTicks: null,
            referenceProvenance: null,
            formatDifference: (_, _) => throw new Xunit.Sdk.XunitException("No split comparison should be requested."));

        Assert.Equal("RTA · LOADLESS", view.ClockModeLabel);
        Assert.Contains("1 ms target", view.ClockDetails);
        Assert.Contains("book menu pauses", view.ClockDetails);
        Assert.Equal("00:00:12.3456789", view.GlobalTime);
        Assert.Equal("No active visit", view.SplitVisit);
    }

    [Fact]
    public void FrameFocusLabelsThePresentedFrameClockWithoutClaimingRta()
    {
        var view = SpeedrunFocusPresentation.Create(
            precisionMode: false,
            includeLoadingTime: false,
            timingSource: "Frame time · 1/60 second per presented frame",
            globalTime: "00:00:02.0000000",
            timerState: "Waiting for gameplay.",
            pauseInBook: false,
            activeVisit: null,
            activeLevel: null,
            activeSplitTime: null,
            activeSplitTicks: null,
            matchedReferenceTime: null,
            matchedReferenceTicks: null,
            referenceProvenance: null,
            formatDifference: (_, _) => throw new Xunit.Sdk.XunitException("No split comparison should be requested."));

        Assert.Equal("FRAME-BASED · LOADLESS", view.ClockModeLabel);
        Assert.Contains("1/60 second", view.ClockDetails);
        Assert.Contains("book menu does not pause", view.ClockDetails);
        Assert.DoesNotContain("RTA", view.ClockModeLabel, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CurrentSplitDeltaUsesOnlyTheActiveSplitAndMatchedImportedReference()
    {
        long? actualLocal = null;
        long? actualReference = null;
        var view = SpeedrunFocusPresentation.Create(
            precisionMode: true,
            includeLoadingTime: false,
            timingSource: "Elapsed time",
            globalTime: "01:02:03.4567890",
            timerState: "Current level split running.",
            pauseInBook: true,
            activeVisit: "Visit 004",
            activeLevel: "Native Jungle",
            activeSplitTime: "00:00:08.1234567 (42 frames)",
            activeSplitTicks: 81_234_567,
            matchedReferenceTime: "00:00:09.0000000",
            matchedReferenceTicks: 90_000_000,
            referenceProvenance: "practice.csv",
            formatDifference: (local, reference) =>
            {
                actualLocal = local;
                actualReference = reference;
                return "−00:00:00.8765433 faster";
            });

        Assert.Equal(81_234_567, actualLocal);
        Assert.Equal(90_000_000, actualReference);
        Assert.Equal("Visit 004", view.SplitVisit);
        Assert.Equal("Native Jungle", view.SplitLevel);
        Assert.Equal("00:00:08.1234567 (42 frames)", view.SplitTime);
        Assert.Equal("Imported comparison · practice.csv", view.ReferenceLabel);
        Assert.Equal("00:00:09.0000000", view.ReferenceTime);
        Assert.Equal("−00:00:00.8765433 faster", view.ComparableDelta);
    }

    [Fact]
    public void MissingMatchingReferenceDoesNotInventDeltaOrTarget()
    {
        var view = SpeedrunFocusPresentation.Create(
            precisionMode: true,
            includeLoadingTime: false,
            timingSource: "Elapsed time",
            globalTime: "00:00:10.0000000",
            timerState: "Current visit running.",
            pauseInBook: true,
            activeVisit: "Visit 001",
            activeLevel: "Altar of Huitaca",
            activeSplitTime: "00:00:10.0000000",
            activeSplitTicks: 100_000_000,
            matchedReferenceTime: null,
            matchedReferenceTicks: null,
            referenceProvenance: null,
            formatDifference: (_, _) => throw new Xunit.Sdk.XunitException("No matching reference should be compared."));

        Assert.Equal("No matching imported reference", view.ReferenceLabel);
        Assert.Equal("—", view.ReferenceTime);
        Assert.Equal("—", view.ComparableDelta);
    }

    [Fact]
    public void EqualImportedSplitIsShownAsNeutralDash()
    {
        var view = SpeedrunFocusPresentation.Create(
            precisionMode: false,
            includeLoadingTime: false,
            timingSource: "Frame time",
            globalTime: "00:00:05.0000000",
            timerState: "Current visit running.",
            pauseInBook: true,
            activeVisit: "Visit 002",
            activeLevel: "Ruins",
            activeSplitTime: "00:00:05.0000000",
            activeSplitTicks: 50_000_000,
            matchedReferenceTime: "00:00:05.0000000",
            matchedReferenceTicks: 50_000_000,
            referenceProvenance: "reference.csv",
            formatDifference: (local, reference) => local == reference ? "" : "different");

        Assert.Equal("—", view.ComparableDelta);
    }

    [Fact]
    public void FocusClockLabelTracksIncludedLoadingTime()
    {
        var view = SpeedrunFocusPresentation.Create(
            precisionMode: true,
            includeLoadingTime: true,
            timingSource: "Elapsed time",
            globalTime: "00:00:02.0000000",
            timerState: "Waiting for gameplay.",
            pauseInBook: false,
            activeVisit: null,
            activeLevel: null,
            activeSplitTime: null,
            activeSplitTicks: null,
            matchedReferenceTime: null,
            matchedReferenceTicks: null,
            referenceProvenance: null,
            formatDifference: (_, _) => throw new Xunit.Sdk.XunitException("No split comparison should be requested."));

        Assert.Equal("RTA · LOADS INCLUDED", view.ClockModeLabel);
        Assert.Contains("level loads included", view.ClockDetails);
    }
}
