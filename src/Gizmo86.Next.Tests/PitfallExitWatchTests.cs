using System.Diagnostics;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class PitfallExitWatchTests
{
    [Fact]
    public void FirstClickConfirms_OnlyFinalClickCanPost_AndCancelConsumesNoRequest()
    {
        var state = new PitfallCloseRequest();
        long now = Stopwatch.GetTimestamp();
        Assert.False(state.CanPost(now));
        Assert.Equal(PitfallCloseProgress.Confirm, state.GetProgress(now));
        Assert.True(state.CancelConfirmation(now));
        Assert.Equal(PitfallCloseProgress.Idle, state.GetProgress(now));
        Assert.False(state.CanPost(now));
        Assert.True(state.CanPost(now));
        Assert.Equal(PitfallCloseProgress.Idle, state.GetProgress(now));
        state.MarkQueued(now);
        Assert.Equal(PitfallCloseProgress.Queued, state.GetProgress(now));
        Assert.False(state.CanPost(now));
        Assert.False(state.CancelConfirmation(now));
    }

    [Fact]
    public void ConfirmationExpires_WhileQueueTimeoutNeverPermitsRetry()
    {
        var state = new PitfallCloseRequest();
        long now = Stopwatch.GetTimestamp();
        long later = now + 25 * Stopwatch.Frequency;
        Assert.False(state.CanPost(now));
        Assert.Equal(PitfallCloseProgress.Idle, state.GetProgress(later));
        Assert.False(state.CanPost(later));
        Assert.True(state.CanPost(later));
        state.MarkQueued(later);
        Assert.Equal(PitfallCloseProgress.StillRunning, state.GetProgress(later + 12 * Stopwatch.Frequency));
        Assert.False(state.CanPost(later + 13 * Stopwatch.Frequency));
        Assert.Equal(later, state.QueuedAt);
    }

    [Fact]
    public void KnownUnresponsiveOwnedWindow_DoesNotQueueClose()
    {
        using var fixture = new CloseFixtureWindow();
        fixture.CreateHandle(new System.Windows.Forms.CreateParams());
        using PitfallExitWatch watch = Assert.IsType<PitfallExitWatch>(
            PitfallExitWatch.TryOpen(Environment.ProcessId, Environment.ProcessPath!));
        int checks = 0;
        bool ReportHung(IntPtr window)
        {
            Assert.Equal(fixture.Handle, window);
            checks++;
            return true;
        }

        long now = Stopwatch.GetTimestamp();
        Assert.Equal(PitfallExitAction.Confirm, watch.RequestClose(now, () => fixture.Handle, ReportHung).Action);
        Assert.Equal(0, checks);
        Assert.Equal(PitfallExitAction.WindowNotResponding, watch.RequestClose(now, () => fixture.Handle, ReportHung).Action);
        Assert.Equal(1, checks);
        Assert.Null(watch.QueuedAt);
        Assert.Equal(PitfallCloseProgress.Idle, watch.GetProgress(now));
    }

    [Fact]
    public void ResponsivenessObservationRequiresAnOwnedWindowAndDoesNotQueueExit()
    {
        using var fixture = new CloseFixtureWindow();
        fixture.CreateHandle(new System.Windows.Forms.CreateParams());
        using var watch = Assert.IsType<PitfallExitWatch>(
            PitfallExitWatch.TryOpen(Environment.ProcessId, Environment.ProcessPath!));

        Assert.False(watch.IsWindowNotResponding(IntPtr.Zero, _ => throw new InvalidOperationException()));
        Assert.False(watch.IsWindowNotResponding(fixture.Handle, _ => false));
        Assert.True(watch.IsWindowNotResponding(fixture.Handle, _ => true));
        Assert.Null(watch.QueuedAt);
        Assert.Equal(PitfallProcessState.Running, watch.Observe().State);
    }

    sealed class CloseFixtureWindow : System.Windows.Forms.NativeWindow, IDisposable
    {
        public void Dispose() => DestroyHandle();
    }

    [Fact]
    public void VerifiedHandleIsRestrictedToActualExecutable_AndObservesRunningProcess()
    {
        string expected = Environment.ProcessPath!;
        Assert.Null(PitfallExitWatch.TryOpen(Environment.ProcessId, expected + ".unrelated"));
        using PitfallExitWatch watch = Assert.IsType<PitfallExitWatch>(
            PitfallExitWatch.TryOpen(Environment.ProcessId, expected));
        Assert.Equal(Environment.ProcessId, watch.ProcessId);
        Assert.Equal(PitfallProcessState.Running, watch.Observe().State);
        Assert.Equal(PitfallExitAction.Confirm, watch.RequestClose(Stopwatch.GetTimestamp(), () => IntPtr.Zero).Action);
        Assert.Equal(PitfallExitAction.NoWindow, watch.RequestClose(Stopwatch.GetTimestamp(), () => IntPtr.Zero).Action);
        Assert.Equal(PitfallCloseProgress.Idle, watch.GetProgress(Stopwatch.GetTimestamp()));
    }
}
