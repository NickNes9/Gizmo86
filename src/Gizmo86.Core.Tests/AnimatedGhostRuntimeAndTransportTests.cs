using System.Collections.Immutable;
using System.Diagnostics;
using System.IO.Pipes;
using System.Numerics;
using Gizmo86.Core.Gameplay;
using Xunit;

namespace Gizmo86.Core.Tests;

public sealed class AnimatedGhostRuntimeAndTransportTests
{
    private static readonly byte[] Build = Enumerable.Repeat((byte)0xA5, 32).ToArray();
    private static readonly byte[] OtherBuild = Enumerable.Repeat((byte)0xB6, 32).ToArray();
    private static readonly AnimatedGhostRig Harry = new(11, 11, 21, 1);
    private static readonly AnimatedGhostRig Nicole = new(12, 12, 22, 2);

    [Fact]
    public void RuntimeMatchesNaturalRepeatedVisitsAndNonHarryRigWithoutChangingGameState()
    {
        var playback = new AnimatedGhostRuntimePlayback(Run());
        playback.Play();
        Assert.Equal(AnimatedGhostPlaybackState.WaitingForLevel, playback.State);
        Assert.False(playback.TryGetPose(0xAA, 1, 100, Fingerprint, Nicole, out _));

        Assert.True(playback.OnNaturalLevelArrival(0xAA, 1, 100));
        Assert.False(playback.OnNaturalLevelArrival(0xAA, 1, 101));
        Assert.True(playback.TryGetRequiredRig(0xAA, 1, 100, Fingerprint, out AnimatedGhostRig required));
        Assert.Equal(Nicole, required);
        Assert.False(playback.TryGetRequiredRig(0xAA, 1, 100, Convert.ToHexString(OtherBuild), out _));
        Assert.Equal(AnimatedGhostPlaybackState.UnsupportedBuild, playback.State);
        Assert.False(playback.TryGetPose(0xAA, 1, 99, Fingerprint, Nicole, out _));
        Assert.True(playback.TryGetPose(0xAA, 1, 110, Fingerprint, Nicole, out AnimatedGhostFrame? first));
        Assert.Equal(Nicole, first!.Rig);
        Assert.Equal(1f, first.RootTransform.M41);
        Assert.Equal(Matrix4x4.CreateScale(1), first.SkinPalette[1]);
        Assert.False(playback.TryGetPose(0xAA, 1, 110, Fingerprint, Harry, out _));
        Assert.Equal(AnimatedGhostPlaybackState.UnsupportedRig, playback.State);
        Assert.False(playback.TryGetPose(0xAA, 1, 110, Convert.ToHexString(OtherBuild), Nicole, out _));
        Assert.Equal(AnimatedGhostPlaybackState.UnsupportedBuild, playback.State);

        Assert.True(playback.OnNaturalLevelArrival(0xBB, 2, 200));
        Assert.Equal(1, playback.CurrentVisitIndex);
        Assert.False(playback.TryGetPose(0xAA, 2, 210, Fingerprint, Harry, out _));
        Assert.True(playback.OnNaturalLevelArrival(0xAA, 3, 300));
        Assert.Equal(2, playback.CurrentVisitIndex);
        Assert.True(playback.TryGetPose(0xAA, 3, 310, Fingerprint, Harry, out AnimatedGhostFrame? repeated));
        Assert.Equal(Harry, repeated!.Rig);
        Assert.Equal(AnimatedGhostPlaybackState.Playing, playback.State);
    }

    [Fact]
    public void PlaybackPauseResumeSeekAndSignedOffsetUseOneMonotonicClock()
    {
        var playback = new AnimatedGhostRuntimePlayback(Run());
        playback.Play();
        Assert.True(playback.OnNaturalLevelArrival(0xAA, 1, 1000));
        playback.SetSignedOffset(-5);
        Assert.True(playback.TryGetPose(0xAA, 1, 1015, Fingerprint, Nicole, out AnimatedGhostFrame? beforePause));
        Assert.Equal(1f, beforePause!.RootTransform.M41);

        playback.Pause(1020);
        Assert.True(playback.TryGetPose(0xAA, 1, 9000, Fingerprint, Nicole, out AnimatedGhostFrame? paused));
        Assert.Equal(1f, paused!.RootTransform.M41);
        playback.Resume(9000);
        Assert.True(playback.TryGetPose(0xAA, 1, 9005, Fingerprint, Nicole, out AnimatedGhostFrame? resumed));
        Assert.Equal(2f, resumed!.RootTransform.M41);

        playback.Seek(10, 9100);
        Assert.True(playback.TryGetPose(0xAA, 1, 9100, Fingerprint, Nicole, out AnimatedGhostFrame? sought));
        Assert.Equal(1f, sought!.RootTransform.M41); // signed offset remains -5, so elapsed pose time is 5.
        playback.Pause(9200);
        Assert.Throws<ArgumentOutOfRangeException>(() => playback.Resume(9199));
        playback.Stop();
        Assert.Equal(AnimatedGhostPlaybackState.Stopped, playback.State);
        Assert.False(playback.TryGetPose(0xAA, 1, 9100, Fingerprint, Nicole, out _));
        playback.Play();
        Assert.False(playback.OnNaturalLevelArrival(0xAA, 1, 9200)); // stale pre-stop event
        Assert.True(playback.OnNaturalLevelArrival(0xAA, 2, 9300));
    }

    [Fact]
    public void WireTransportConvertsOneQpcEpochAndReturnsOnlyCleanCompleteRuns()
    {
        Guid session = Guid.NewGuid();
        const long origin = 2_000_000;
        using var wire = new MemoryStream();
        AnimatedGhostCaptureWireProtocol.WriteStart(wire, session, 10_000_000, origin, Build);
        AnimatedGhostCaptureWireProtocol.WriteFrame(wire, session, WireFrame(1, 0xAA, 1, origin, origin, Nicole, 1));
        AnimatedGhostCaptureWireProtocol.WriteFrame(wire, session, WireFrame(2, 0xBB, 2, origin + 20, origin + 30, Nicole, 2));
        AnimatedGhostCaptureWireProtocol.WriteFinish(wire, session, origin + 40, 2, Build);
        wire.Position = 0;

        AnimatedGhostRun run = AnimatedGhostCaptureWireProtocol.Receive(wire, session, Build);
        Assert.Equal(Convert.ToHexString(Build), run.BuildFingerprint);
        Assert.Equal(new uint[] { 0xAA, 0xBB }, run.Visits.Select(visit => visit.LevelCrc));
        Assert.Equal(new long[] { 0, 20 }, run.Visits.Select(visit => visit.StartTicks));
        Assert.Equal(new long[] { 1, 20 }, run.Visits.Select(visit => visit.DurationTicks));
        Assert.Equal(Nicole, run.Visits[1].Frames[0].Rig);
        Assert.Equal(2f, run.Visits[1].Frames[0].RootTransform.M41);
        Assert.Equal(40, run.DurationTicks);
    }

    [Fact]
    public void WireTransportRejectsWrongSessionDigestAbortTruncationSequenceAndTrailingPacket()
    {
        Guid session = Guid.NewGuid();
        byte[] complete = WireCapture(session, includeFinish: true);
        Assert.Throws<InvalidDataException>(() => AnimatedGhostCaptureWireProtocol.Receive(
            new MemoryStream(complete), Guid.NewGuid(), Build));
        Assert.Throws<InvalidDataException>(() => AnimatedGhostCaptureWireProtocol.Receive(
            new MemoryStream(complete), session, OtherBuild));
        Assert.Throws<InvalidDataException>(() => AnimatedGhostCaptureWireProtocol.Receive(
            new MemoryStream(WireCapture(session, includeFinish: false)), session, Build));

        using var aborted = new MemoryStream();
        AnimatedGhostCaptureWireProtocol.WriteStart(aborted, session, 10_000_000, 100, Build);
        AnimatedGhostCaptureWireProtocol.WriteFrame(aborted, session, WireFrame(1, 0xAA, 1, 100, 101, Nicole, 1));
        AnimatedGhostCaptureWireProtocol.WriteAbort(aborted, session, AnimatedGhostCaptureFailure.QueueOverflow);
        Assert.Throws<InvalidDataException>(() => AnimatedGhostCaptureWireProtocol.Receive(
            new MemoryStream(aborted.ToArray()), session, Build));

        using var trailing = new MemoryStream(complete.Concat(new byte[] { 0 }).ToArray());
        Assert.Throws<InvalidDataException>(() => AnimatedGhostCaptureWireProtocol.Receive(trailing, session, Build));

        using var outOfOrder = new MemoryStream();
        AnimatedGhostCaptureWireProtocol.WriteStart(outOfOrder, session, 10_000_000, 100, Build);
        AnimatedGhostCaptureWireProtocol.WriteFrame(outOfOrder, session, WireFrame(2, 0xAA, 1, 100, 101, Nicole, 1));
        AnimatedGhostCaptureWireProtocol.WriteFinish(outOfOrder, session, 105, 1, Build);
        Assert.Throws<InvalidDataException>(() => AnimatedGhostCaptureWireProtocol.Receive(
            new MemoryStream(outOfOrder.ToArray()), session, Build));
    }

    [Fact]
    public void ProfileRecordingsAreSeparateImmutableFilesAndRejectCorruptImport()
    {
        string root = Path.Combine(Path.GetTempPath(), "gizmo86-animated-profile-tests", Guid.NewGuid().ToString("N"));
        string firstProfile = Guid.NewGuid().ToString("N"), secondProfile = Guid.NewGuid().ToString("N");
        Guid id = Guid.NewGuid();
        var store = new Gizmo86.Core.GameProfiles.AnimatedGhostProfileStore(root);
        try
        {
            var first = Run();
            var second = Run() with { Visits = [.. Run().Visits.Select(v => v with
            {
                Frames = [.. v.Frames.Select(f => f with { Rig = Harry, SkinPalette = [f.SkinPalette[0]] })]
            })] };
            Assert.Equal(3, store.SaveNew(firstProfile, id, first).VisitCount);
            Assert.Equal(3, store.SaveNew(secondProfile, id, second).VisitCount);
            Assert.Equal(Nicole, store.Open(firstProfile, id).Visits[0].Frames[0].Rig);
            Assert.Equal(Harry, store.Open(secondProfile, id).Visits[0].Frames[0].Rig);
            Assert.Single(store.List(firstProfile));
            Assert.Single(store.List(secondProfile));
            AnimatedGhostRuntimePlayback receivingProfile = store.OpenPlayback(secondProfile, id);
            receivingProfile.Play();
            Assert.True(receivingProfile.OnNaturalLevelArrival(0xAA, 1, 10));
            Assert.True(receivingProfile.TryGetRequiredRig(0xAA, 1, 10, Fingerprint, out AnimatedGhostRig receivingRig));
            Assert.Equal(Harry, receivingRig);
            Assert.True(receivingProfile.TryGetPose(0xAA, 1, 10, Fingerprint, receivingRig, out _));
            Assert.Throws<FileNotFoundException>(() => store.Open(Guid.NewGuid().ToString("N"), id));
            Assert.Throws<IOException>(() => store.SaveNew(firstProfile, id, second));
            Assert.Equal(Nicole, store.Open(firstProfile, id).Visits[0].Frames[0].Rig);

            using var corrupt = new MemoryStream(new byte[] { 1, 2, 3 });
            Assert.Throws<InvalidDataException>(() => store.ImportNew(firstProfile, Guid.NewGuid(), corrupt));
            Assert.Single(store.List(firstProfile));
            Assert.Throws<ArgumentException>(() => store.List("../../other-profile"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void PipeNamesAreSessionScopedAndNotCallerChosen()
    {
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        Assert.NotEqual(AnimatedGhostLocalCapturePipe.PipeName(first), AnimatedGhostLocalCapturePipe.PipeName(second));
        Assert.StartsWith("gizmo86-ghost-", AnimatedGhostLocalCapturePipe.PipeName(first));
        Assert.Throws<ArgumentException>(() => AnimatedGhostLocalCapturePipe.PipeName(Guid.Empty));
    }

    [Fact]
    public void NativeBoundedSenderFixtureIsAcceptedByTheManagedProtocolReader()
    {
        string? fixturePath = Environment.GetEnvironmentVariable("GIZMO86_NATIVE_GHOST_WIRE_FIXTURE");
        if (string.IsNullOrWhiteSpace(fixturePath) || !File.Exists(fixturePath))
            Assert.Skip("Set GIZMO86_NATIVE_GHOST_WIRE_FIXTURE to the output of portable_ghost_capture_test --emit-wire.");

        using var fixture = new FileStream(fixturePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        AnimatedGhostRun run = AnimatedGhostCaptureWireProtocol.Receive(fixture,
            Guid.Parse("00010203-0405-0607-0809-0a0b0c0d0e0f"), Build);

        Assert.Equal(Convert.ToHexString(Build), run.BuildFingerprint);
        Assert.Equal(new uint[] { 0xAA, 0xBB, 0xAA }, run.Visits.Select(visit => visit.LevelCrc));
        Assert.Equal(new[] { 1, 2, 3 }, run.Visits.Select(visit => visit.VisitNumber));
        Assert.Equal(new uint[] { 12, 12, 12 }, run.Visits.Select(visit => visit.Frames[0].Rig.CharacterKey));
        Assert.Equal(new uint[] { 22, 22, 22 }, run.Visits.Select(visit => visit.Frames[0].Rig.RigKey));
        Assert.Equal(new[] { 90L, 50L, 50L }, run.Visits.Select(visit => visit.Frames[0].ElapsedTicks));
        Assert.Equal(8f, run.Visits[0].Frames[0].RootTransform.M41);
    }

    [Fact]
    public async Task CurrentUserPipeStoresOnlyCleanFinishedCaptures()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("The local named-pipe acceptance check requires Windows.");
        string root = Path.Combine(Path.GetTempPath(), "gizmo86-animated-pipe-tests", Guid.NewGuid().ToString("N"));
        string profile = Guid.NewGuid().ToString("N");
        var store = new Gizmo86.Core.GameProfiles.AnimatedGhostProfileStore(root);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        Task<Gizmo86.Core.GameProfiles.AnimatedGhostProfileRecording>? activeCapture = null;
        try
        {
            Guid goodSession = Guid.NewGuid(), goodId = Guid.NewGuid();
            activeCapture = AnimatedGhostLocalCapturePipe.CaptureToProfileAsync(
                goodSession, Build, store, profile, goodId, timeout.Token);
            await SendLocalPipe(goodSession, (pipe, session) =>
            {
                const long origin = 10_000;
                AnimatedGhostCaptureWireProtocol.WriteStart(pipe, session, 10_000_000, origin, Build);
                AnimatedGhostCaptureWireProtocol.WriteFrame(pipe, session, WireFrame(1, 0xAA, 1, origin, origin, Nicole, 1));
                AnimatedGhostCaptureWireProtocol.WriteFrame(pipe, session, WireFrame(2, 0xAA, 1, origin, origin + 10, Nicole, 2));
                AnimatedGhostCaptureWireProtocol.WriteFinish(pipe, session, origin + 20, 2, Build);
            }, timeout.Token);
            Assert.Equal(goodId, (await activeCapture.WaitAsync(timeout.Token)).Id);
            activeCapture = null;
            Assert.Single(store.List(profile));
            Assert.Equal(Nicole, store.Open(profile, goodId).Visits[0].Frames[0].Rig);

            Guid cutSession = Guid.NewGuid();
            activeCapture = AnimatedGhostLocalCapturePipe.CaptureToProfileAsync(
                cutSession, Build, store, profile, Guid.NewGuid(), timeout.Token);
            await SendLocalPipe(cutSession, (pipe, session) =>
            {
                const long origin = 20_000;
                AnimatedGhostCaptureWireProtocol.WriteStart(pipe, session, 10_000_000, origin, Build);
                AnimatedGhostCaptureWireProtocol.WriteFrame(pipe, session, WireFrame(1, 0xAA, 1, origin, origin + 1, Nicole, 3));
                // Disposing the client without Finish simulates a lost or interrupted producer.
            }, timeout.Token);
            await Assert.ThrowsAsync<InvalidDataException>(() => activeCapture.WaitAsync(timeout.Token));
            activeCapture = null;
            Assert.Single(store.List(profile));
        }
        catch (UnauthorizedAccessException)
        {
            timeout.Cancel();
            if (activeCapture is not null)
            {
                try { await activeCapture.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken); }
                catch (Exception) { }
            }
            Assert.Skip("The current test execution policy denies same-user named-pipe connections; permissions were not changed.");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task NativePipeWorkerTransfersThreeVisitsIntoManagedProfile()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("The native Windows pipe fixture requires Windows.");
        string? fixture = Environment.GetEnvironmentVariable("GIZMO86_NATIVE_GHOST_PIPE_FIXTURE");
        if (string.IsNullOrWhiteSpace(fixture) || !File.Exists(fixture))
            Assert.Skip("Set GIZMO86_NATIVE_GHOST_PIPE_FIXTURE to portable_ghost_capture_test.exe to run the native pipe integration fixture.");
        if (!await SameUserPipeIsAvailable())
            Assert.Skip("The execution policy denied same-user named-pipe visibility; no alternate path or permission change was attempted.");

        string root = Path.Combine(Path.GetTempPath(), "gizmo86-ghost-native-pipe", Guid.NewGuid().ToString("N"));
        string profile = Guid.NewGuid().ToString("N");
        var store = new Gizmo86.Core.GameProfiles.AnimatedGhostProfileStore(root);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        Task<Gizmo86.Core.GameProfiles.AnimatedGhostProfileRecording>? capture = null;
        try
        {
            Guid session = Guid.NewGuid(), recordingId = Guid.NewGuid();
            capture = AnimatedGhostLocalCapturePipe.CaptureToProfileAsync(session, Build, store,
                profile, recordingId, timeout.Token);
            using var client = StartNativePipeFixture(fixture, "--send-pipe", session);
            string stdout = await client.StandardOutput.ReadToEndAsync(timeout.Token);
            string stderr = await client.StandardError.ReadToEndAsync(timeout.Token);
            await client.WaitForExitAsync(timeout.Token);
            if (client.ExitCode == 25 || stderr.Contains("connect-error=5", StringComparison.Ordinal))
            {
                timeout.Cancel();
                await IgnoreCapture(capture);
                capture = null;
                Assert.Skip("The execution policy denied the native same-user named-pipe client; permissions were left unchanged.");
            }
            Assert.True(client.ExitCode == 0, $"Native sender failed ({client.ExitCode}). stdout: {stdout}; stderr: {stderr}");
            var saved = await capture.WaitAsync(timeout.Token);
            capture = null;
            Assert.Equal(recordingId, saved.Id);
            var run = store.Open(profile, recordingId);
            Assert.Equal(new uint[] { 0xAA, 0xBB, 0xAA }, run.Visits.Select(visit => visit.LevelCrc));
            Assert.All(run.Visits.SelectMany(visit => visit.Frames), frame => Assert.Equal(Nicole, frame.Rig));
            Assert.Equal(3, run.Visits.Sum(visit => visit.Frames.Length));
        }
        catch (UnauthorizedAccessException)
        {
            timeout.Cancel();
            await IgnoreCapture(capture);
            capture = null;
            Assert.Skip("The execution policy denied same-user named-pipe setup; permissions were left unchanged.");
        }
        finally
        {
            timeout.Cancel();
            await IgnoreCapture(capture);
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task NativePipeCancellationIsRejectedWithoutSavingAPartialRun()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("The native Windows pipe fixture requires Windows.");
        string? fixture = Environment.GetEnvironmentVariable("GIZMO86_NATIVE_GHOST_PIPE_FIXTURE");
        if (string.IsNullOrWhiteSpace(fixture) || !File.Exists(fixture))
            Assert.Skip("Set GIZMO86_NATIVE_GHOST_PIPE_FIXTURE to portable_ghost_capture_test.exe to run the native pipe integration fixture.");
        if (!await SameUserPipeIsAvailable())
            Assert.Skip("The execution policy denied same-user named-pipe visibility; no alternate path or permission change was attempted.");

        string root = Path.Combine(Path.GetTempPath(), "gizmo86-ghost-cancel-pipe", Guid.NewGuid().ToString("N"));
        string profile = Guid.NewGuid().ToString("N");
        var store = new Gizmo86.Core.GameProfiles.AnimatedGhostProfileStore(root);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        Task<Gizmo86.Core.GameProfiles.AnimatedGhostProfileRecording>? capture = null;
        try
        {
            Guid session = Guid.NewGuid();
            capture = AnimatedGhostLocalCapturePipe.CaptureToProfileAsync(session, Build, store,
                profile, Guid.NewGuid(), timeout.Token);
            using var client = StartNativePipeFixture(fixture, "--cancel-pipe", session);
            string stdout = await client.StandardOutput.ReadToEndAsync(timeout.Token);
            string stderr = await client.StandardError.ReadToEndAsync(timeout.Token);
            await client.WaitForExitAsync(timeout.Token);
            if (client.ExitCode == 25 || stderr.Contains("connect-error=5", StringComparison.Ordinal))
            {
                timeout.Cancel();
                await IgnoreCapture(capture);
                capture = null;
                Assert.Skip("The execution policy denied the native same-user named-pipe client; permissions were left unchanged.");
            }
            Assert.True(client.ExitCode == 0, $"Native cancellation fixture failed ({client.ExitCode}). stdout: {stdout}; stderr: {stderr}");
            await Assert.ThrowsAsync<InvalidDataException>(() => capture.WaitAsync(timeout.Token));
            capture = null;
            Assert.Empty(store.List(profile));
        }
        catch (UnauthorizedAccessException)
        {
            timeout.Cancel();
            await IgnoreCapture(capture);
            capture = null;
            Assert.Skip("The execution policy denied same-user named-pipe setup; permissions were left unchanged.");
        }
        finally
        {
            timeout.Cancel();
            await IgnoreCapture(capture);
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static Process StartNativePipeFixture(string fixture, string mode, Guid session)
    {
        var start = new ProcessStartInfo(fixture)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add(mode);
        start.ArgumentList.Add(session.ToString("N"));
        start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return Process.Start(start) ?? throw new InvalidOperationException("Could not start the native ghost pipe fixture.");
    }

    private static async Task<bool> SameUserPipeIsAvailable()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        Guid session = Guid.NewGuid();
        Task<AnimatedGhostRun>? listener = null;
        try
        {
            listener = AnimatedGhostLocalCapturePipe.ReceiveOnceAsync(session, Build, timeout.Token);
            using var client = new NamedPipeClientStream(".", AnimatedGhostLocalCapturePipe.PipeName(session),
                PipeDirection.Out, PipeOptions.Asynchronous);
            await client.ConnectAsync(timeout.Token);
            client.Dispose();
            try
            {
                await listener.WaitAsync(timeout.Token);
                return false;
            }
            catch (InvalidDataException)
            {
                return true; // The connection itself succeeded; EOF correctly rejected the empty stream.
            }
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException or OperationCanceledException)
        {
            return false;
        }
        finally
        {
            timeout.Cancel();
            await IgnoreCapture(listener);
        }
    }

    private static async Task IgnoreCapture(Task? capture)
    {
        if (capture is null) return;
        try { await capture.WaitAsync(TimeSpan.FromSeconds(1)); }
        catch (Exception) { }
    }

    private static AnimatedGhostRun Run()
    {
        ImmutableArray<AnimatedGhostFrame> Frames(AnimatedGhostRig rig, float x) =>
        [
            new(0, rig, Matrix4x4.CreateTranslation(x, 0, 0), Enumerable.Repeat(Matrix4x4.CreateScale(x), rig.BoneCount).ToImmutableArray()),
            new(10, rig, Matrix4x4.CreateTranslation(x + 1, 0, 0), Enumerable.Repeat(Matrix4x4.CreateScale(x + 1), rig.BoneCount).ToImmutableArray()),
            new(20, rig, Matrix4x4.CreateTranslation(x + 2, 0, 0), Enumerable.Repeat(Matrix4x4.CreateScale(x + 2), rig.BoneCount).ToImmutableArray())
        ];
        return new(Convert.ToHexString(Build), false,
        [
            new(0xAA, 1, 0, 20, Frames(Nicole, 0)),
            new(0xBB, 2, 20, 20, Frames(Nicole, 3)),
            new(0xAA, 3, 40, 20, Frames(Harry, 4))
        ]);
    }

    private static string Fingerprint => Convert.ToHexString(Build);

    private static AnimatedGhostWireFrame WireFrame(uint sequence, uint level, uint visit, long visitStart,
        long run, AnimatedGhostRig rig, float value) => new(sequence, level, visit, visitStart, run, rig,
        Matrix4x4.CreateTranslation(value, 0, 0), Enumerable.Repeat(Matrix4x4.CreateScale(value), rig.BoneCount).ToImmutableArray());

    private static byte[] WireCapture(Guid session, bool includeFinish)
    {
        const long origin = 500;
        using var wire = new MemoryStream();
        AnimatedGhostCaptureWireProtocol.WriteStart(wire, session, 10_000_000, origin, Build);
        AnimatedGhostCaptureWireProtocol.WriteFrame(wire, session, WireFrame(1, 0xAA, 1, origin, origin + 1, Nicole, 1));
        if (includeFinish)
            AnimatedGhostCaptureWireProtocol.WriteFinish(wire, session, origin + 2, 1, Build);
        return wire.ToArray();
    }

    private static async Task SendLocalPipe(Guid session, Action<Stream, Guid> write,
        CancellationToken cancellationToken)
    {
        using var client = new NamedPipeClientStream(".", AnimatedGhostLocalCapturePipe.PipeName(session),
            PipeDirection.Out, PipeOptions.Asynchronous);
        await client.ConnectAsync(cancellationToken);
        write(client, session);
        await client.FlushAsync(cancellationToken);
    }
}
