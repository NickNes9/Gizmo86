using Gizmo86.Next;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class PitfallProcessLookupTests
{
    private const string Expected = @"C:\Games\Pitfall\Game\PITFALL The Lost Expedition.exe";
    private const string Name = "PITFALL The Lost Expedition";

    [Fact]
    public void EmptyCompleteEnumerationIsProvenIdle()
    {
        PitfallProcessLookup result = PitfallProcessLookup.Classify(Expected, []);

        Assert.Equal(PitfallProcessLookupState.NotRunning, result.State);
        Assert.False(result.MayBeRunning);
        Assert.Contains("No matching Pitfall process", result.Message);
    }

    [Fact]
    public void ExactExecutableIsReportedRunning()
    {
        PitfallProcessLookup result = PitfallProcessLookup.Classify(Expected,
        [new(123, Name, Expected, "PitFall - The Lost Expedition", false, null)]);

        Assert.Equal(PitfallProcessLookupState.Running, result.State);
        Assert.Equal(123, result.ProcessId);
        Assert.True(result.MayBeRunning);
    }

    [Fact]
    public void VisiblePitfallWindowWithDeniedPathInspectionIsUnknownAndBlocksActions()
    {
        PitfallProcessLookup result = PitfallProcessLookup.Classify(Expected,
        [new(456, Name, null, "PitFall - The Lost Expedition", false, "Access is denied")]);

        Assert.Equal(PitfallProcessLookupState.Unknown, result.State);
        Assert.Equal(456, result.ProcessId);
        Assert.True(result.MayBeRunning);
        Assert.Contains("window titled", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("blocked launch", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("exit requests", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UninspectableSameNameProcessWithoutWindowIsStillNotTreatedAsIdle()
    {
        PitfallProcessLookup result = PitfallProcessLookup.Classify(Expected,
        [new(789, Name, null, null, false, "Access is denied")]);

        Assert.Equal(PitfallProcessLookupState.Unknown, result.State);
        Assert.True(result.MayBeRunning);
    }

    [Fact]
    public void EnumerationFailureIsNotReportedAsIdle()
    {
        PitfallProcessLookup result = PitfallProcessLookup.Classify(Expected, [], "Access denied");

        Assert.Equal(PitfallProcessLookupState.Unknown, result.State);
        Assert.True(result.MayBeRunning);
    }

    [Fact]
    public void ReadableDifferentExecutableAndExitedCandidatesDoNotBlock()
    {
        PitfallProcessLookup result = PitfallProcessLookup.Classify(Expected,
        [
            new(12, Name, @"C:\Other\unrelated.exe", "Other game", false, null),
            new(13, Name, null, "PitFall - The Lost Expedition", true, "Process exited")
        ]);

        Assert.Equal(PitfallProcessLookupState.NotRunning, result.State);
    }

    [Fact]
    public void ASecondInstallationBlocksLaunchBeforeItHasAWindow()
    {
        PitfallProcessLookup result = PitfallProcessLookup.Classify(Expected,
        [new(654, Name, @"D:\OtherInstall\PITFALL The Lost Expedition.exe", null, false, null)]);

        Assert.Equal(PitfallProcessLookupState.Unknown, result.State);
        Assert.Equal(654, result.ProcessId);
        Assert.True(result.MayBeRunning);
        Assert.Contains("different Pitfall installation", result.Message);
    }

    [Fact]
    public void ExactPitfallWindowFromDifferentInstallationIsNotReportedIdle()
    {
        PitfallProcessLookup result = PitfallProcessLookup.Classify(Expected,
        [new(321, Name, @"D:\OtherInstall\PITFALL The Lost Expedition.exe",
            "PitFall - The Lost Expedition", false, null)]);

        Assert.Equal(PitfallProcessLookupState.Unknown, result.State);
        Assert.Equal(321, result.ProcessId);
        Assert.Contains("different Pitfall installation", result.Message);
        Assert.True(result.MayBeRunning);
    }
}
