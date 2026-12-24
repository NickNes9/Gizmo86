using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json;
using Gizmo86.Core.Gameplay;
using Xunit;

namespace Gizmo86.Core.Tests;

public sealed class AnimatedGhostCaptureAssemblerTests
{
    static readonly byte[] Build = Enumerable.Repeat((byte)0xA3, 32).ToArray();
    static readonly byte[] OtherBuild = Enumerable.Repeat((byte)0xB4, 32).ToArray();
    static readonly AnimatedGhostRig Harry = new(11, 11, 21, 2);
    static readonly AnimatedGhostRig Nicole = new(12, 12, 22, 3);

    [Fact]
    public void DrainedNativeSamplesKeepExactVisitStartGapsRigsAndFinalTime()
    {
        var assembler = Open();
        assembler.Append(Frame(1, 0xAA, 1, 10, 12, Harry, 1));
        assembler.Append(Frame(2, 0xAA, 1, 10, 18, Nicole, 2));
        assembler.Append(Frame(3, 0xBB, 2, 30, 32, Nicole, 3));
        assembler.Append(Frame(4, 0xAA, 3, 50, 51, Harry, 4));
        AnimatedGhostRun run = assembler.Finish(Stop(4, 64));

        using var file = new MemoryStream();
        AnimatedGhostCodec.Write(file, run);
        file.Position = 0;
        AnimatedGhostRun imported = AnimatedGhostCodec.Read(file);
        Assert.Equal(Convert.ToHexString(Build), imported.BuildFingerprint);
        Assert.False(imported.IsPracticeCopy);
        Assert.Equal(new uint[] { 0xAA, 0xBB, 0xAA }, imported.Visits.Select(v => v.LevelCrc));
        Assert.Equal(new long[] { 10, 30, 50 }, imported.Visits.Select(v => v.StartTicks));
        Assert.Equal(new long[] { 9, 3, 14 }, imported.Visits.Select(v => v.DurationTicks));
        Assert.Equal(new long[] { 2, 8 }, imported.Visits[0].Frames.Select(f => f.ElapsedTicks));
        Assert.Equal(Nicole, imported.Visits[0].Frames[1].Rig);
        Assert.Equal(2f, imported.Visits[0].Frames[1].RootTransform.M41);
        Assert.Equal(Matrix4x4.CreateScale(3), imported.Visits[0].Frames[1].SkinPalette[2]);
        Assert.Equal(64, imported.DurationTicks);
        Assert.Throws<InvalidOperationException>(() => assembler.Finish(Stop(4, 65)));
    }

    [Fact]
    public void ExactNextVisitBoundaryDoesNotExtendThePreviousVisit()
    {
        var assembler = Open();
        assembler.Append(Frame(1, 0xAA, 1, 0, 1, Harry, 1));
        assembler.Append(Frame(2, 0xAA, 1, 0, 100, Harry, 2));
        assembler.Append(Frame(3, 0xBB, 2, 100, 101, Nicole, 3));
        AnimatedGhostRun run = assembler.Finish(Stop(3, 105));
        Assert.Equal(100, run.Visits[0].EndTicks);
        Assert.Equal(100, run.Visits[1].StartTicks);
    }

    [Fact]
    public void QueueFailureCannotBeTurnedIntoAPartialRun()
    {
        var assembler = Open();
        assembler.Append(Frame(1, 0xAA, 1, 0, 1, Harry, 1));
        assembler.Abort(AnimatedGhostCaptureFailure.QueueOverflow);
        var error = Assert.Throws<InvalidOperationException>(() => assembler.Finish(Stop(1, 5)));
        Assert.Contains("QueueOverflow", error.Message);
        Assert.Throws<InvalidOperationException>(() => assembler.Append(Frame(2, 0xAA, 1, 0, 5, Harry, 2)));
    }

    [Fact]
    public void LostSequenceCannotBeRecoveredByLaterSamplesOrAClaimedFinish()
    {
        var assembler = Open();
        assembler.Append(Frame(1, 0xAA, 1, 0, 1, Harry, 1));
        Assert.Throws<InvalidDataException>(() => assembler.Append(Frame(3, 0xAA, 1, 0, 2, Harry, 2)));
        Assert.Throws<InvalidOperationException>(() => assembler.Append(Frame(2, 0xAA, 1, 0, 3, Harry, 3)));
        Assert.Throws<InvalidOperationException>(() => assembler.Finish(Stop(1, 5)));
    }

    [Fact]
    public void RejectsInvalidBuildCountsAndStopTicks()
    {
        Assert.Throws<InvalidDataException>(() => new AnimatedGhostCaptureAssembler(Build, OtherBuild));
        Assert.Throws<InvalidDataException>(() => new AnimatedGhostCaptureAssembler(new byte[32], new byte[32]));
        Assert.Throws<InvalidDataException>(() => Open().Finish(Stop(0, 15)));
        Assert.Throws<InvalidDataException>(() => Open().Finish(Stop(1, 15)));
        foreach (var stop in new[]
        {
            Stop(2, 15),
            Stop(1, 3),
            Stop(1, AnimatedGhostCodec.MaximumRunTicks + 1),
            Stop(1, 15) with { BuildDigest = [.. OtherBuild] }
        })
        {
            var assembler = Open();
            assembler.Append(Frame(1, 0xAA, 1, 0, 3, Harry, 1));
            Assert.Throws<InvalidDataException>(() => assembler.Finish(stop));
            Assert.Throws<InvalidOperationException>(() => assembler.Finish(Stop(1, 15)));
        }
    }

    [Fact]
    public void RejectsIllegalVisitClocksAndEffectiveRigIdentity()
    {
        AnimatedGhostCaptureSample[] invalid =
        [
            Frame(2, 0xBB, 1, 10, 15, Harry, 2), // Changed CRC in an existing visit.
            Frame(2, 0xAA, 1, 11, 15, Harry, 2), // Moved the trusted visit start.
            Frame(2, 0xAA, 1, 10, 11, Harry, 2), // Repeated pose timestamp.
            Frame(2, 0xBB, 3, 15, 20, Harry, 2), // Skipped a level visit.
            Frame(2, 0xBB, 2, 10, 20, Harry, 2), // Next start before earlier capture.
            Frame(2, 0xBB, 2, 20, 19, Harry, 2), // Pose before its visit.
            Frame(2, 0xBB, 2, 15, 20, Harry with { ModelKey = 13 }, 2),
            Frame(2, 0xBB, 2, 15, 20, Harry with { BoneCount = 3 }, 2), // Existing identity changes size.
            Frame(2, 0xBB, 2, 15, 20, Harry, 2) with { SkinPalette = [Matrix4x4.Identity] },
            Frame(2, 0xBB, 2, 15, 20, Harry, float.NaN),
        ];
        foreach (var sample in invalid)
        {
            var assembler = Open();
            assembler.Append(Frame(1, 0xAA, 1, 10, 11, Harry, 1));
            Assert.Throws<InvalidDataException>(() => assembler.Append(sample));
        }
    }

    [Fact]
    public void FloatPacketBridgeCopiesExactlyTheOwnedRowMajorMatrices()
    {
        float[] root = Enumerable.Range(1, 16).Select(i => (float)i).ToArray();
        float[] palette = Enumerable.Range(17, 32).Select(i => (float)i).ToArray();
        AnimatedGhostCaptureSample record = AnimatedGhostCaptureSample.FromComponents(
            1, 0xAA, 1, 2, 3, Harry, root, palette);
        root[12] = 0;
        palette[31] = 0;
        var assembler = Open();
        assembler.Append(record);
        AnimatedGhostFrame captured = assembler.Finish(Stop(1, 5)).Visits[0].Frames[0];
        Assert.Equal(13, captured.RootTransform.M41);
        Assert.Equal(48, captured.SkinPalette[1].M44);
        Assert.Throws<InvalidDataException>(() => AnimatedGhostCaptureSample.FromComponents(
            1, 0xAA, 1, 2, 3, Harry, root, palette[..31]));
    }

    [Fact]
    public void StopsAtExactFileBudgetEvenWhenRecordsReuseOneSmallPalette()
    {
        // 44 file header bytes + 28 visit bytes + 32,419 * (88 + 128 * 64)
        // fits 256 MiB; one more full frame does not.
        const uint fits = 32_419;
        var rig = Harry with { BoneCount = 128 };
        var template = Frame(1, 0xAA, 1, 0, 1, rig, 1);
        var assembler = Open();
        for (uint i = 1; i <= fits; i++)
            assembler.Append(template with { Sequence = i, RunTicks = i });
        Assert.Throws<InvalidDataException>(() => assembler.Append(template with { Sequence = fits + 1, RunTicks = fits + 1 }));
        Assert.Throws<InvalidOperationException>(() => assembler.Finish(Stop(fits, fits + 2)));
    }

    [Fact]
    public void StandaloneI686QueueFixtureRoundTripsThroughActualManagedAssembler()
    {
        // This is test-only JSON emitted by the standalone native fixture, not a runtime
        // transport or a new recording format. The expected digest is independent.
        string? path = Environment.GetEnvironmentVariable("GIZMO86_NATIVE_GHOST_FIXTURE");
        if (string.IsNullOrEmpty(path))
            Assert.Skip("Set GIZMO86_NATIVE_GHOST_FIXTURE to the standalone native queue fixture output.");
        Assert.InRange(new FileInfo(path).Length, 1, 16 * 1024);
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        JsonElement completion = json.RootElement.GetProperty("completion");
        byte[] emittedDigest = Convert.FromHexString(completion.GetProperty("buildDigest").GetString()!);
        byte[] expectedDigest = new byte[32];
        expectedDigest[0] = 1;
        var assembler = new AnimatedGhostCaptureAssembler(expectedDigest, emittedDigest);
        foreach (JsonElement sample in json.RootElement.GetProperty("samples").EnumerateArray())
        {
            var rig = new AnimatedGhostRig(U32("actorCharacterKey"), U32("modelKey"), U32("rigKey"),
                sample.GetProperty("boneCount").GetInt32());
            assembler.Append(AnimatedGhostCaptureSample.FromComponents(U32("sequence"), U32("levelCrc"),
                U32("visitOrdinal"), I64("visitStartTicks"), I64("runTicks"), rig,
                Floats("worldRoot"), Floats("skinPalette")));

            uint U32(string name) => sample.GetProperty(name).GetUInt32();
            long I64(string name) => sample.GetProperty(name).GetInt64();
            float[] Floats(string name) => sample.GetProperty(name).EnumerateArray().Select(value => value.GetSingle()).ToArray();
        }

        AnimatedGhostRun built = assembler.Finish(new(completion.GetProperty("stopTicks").GetInt64(),
            completion.GetProperty("producedFrames").GetUInt32(), [.. emittedDigest]));
        using var stream = new MemoryStream();
        AnimatedGhostCodec.Write(stream, built);
        stream.Position = 0;
        AnimatedGhostRun imported = AnimatedGhostCodec.Read(stream);
        Assert.Equal(2500, imported.DurationTicks);
        Assert.Equal(new uint[] { 8, 9, 8 }, imported.Visits.Select(v => v.LevelCrc));
        Assert.Equal(new long[] { 100, 1000, 2000 }, imported.Visits.Select(v => v.StartTicks));
        Assert.Equal(new long[] { 301, 201, 500 }, imported.Visits.Select(v => v.DurationTicks));
        Assert.Equal(new long[] { 300, 200, 200 }, imported.Visits.Select(v => v.Frames[0].ElapsedTicks));
        var retargeted = imported.Visits[1].Frames[0];
        Assert.Equal(new AnimatedGhostRig(21, 21, 27, 3), retargeted.Rig);
        Assert.Equal(new Vector3(8, 9, 10), retargeted.RootTransform.Translation);
        Assert.Equal(4.5f, retargeted.SkinPalette[2].M44);
    }

    static AnimatedGhostCaptureAssembler Open() => new(Build, Build);
    static AnimatedGhostCaptureCompletion Stop(uint count, long ticks) => new(ticks, count, [.. Build]);
    static AnimatedGhostCaptureSample Frame(uint seq, uint crc, uint ordinal, long start, long time,
        AnimatedGhostRig rig, float value) => new(seq, crc, ordinal, start, time, rig,
            Matrix4x4.CreateTranslation(value, 0, 0),
            Enumerable.Range(1, rig.BoneCount).Select(i => Matrix4x4.CreateScale(i)).ToImmutableArray());
}
