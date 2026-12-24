using Gizmo86.Core.Gameplay;
using Xunit;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Numerics;
using System.Text;

namespace Gizmo86.Core.Tests;

public sealed class AnimatedGhostRecordingTests
{
    const string Build = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    const string OtherBuild = "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB";
    static readonly AnimatedGhostRig Harry = new(1, 11, 21, 2);
    static readonly AnimatedGhostRig Nicole = new(2, 12, 22, 3);

    [Fact]
    public void PerformanceRoundTripsRevisitedLevelsAndCharacterSwaps()
    {
        var source = Run(
            Visit(0xAA, 1, 0, 40, Frame(0, Harry, 10), Frame(24, Nicole, 20)),
            Visit(0xBB, 2, 70, 40, Frame(0, Nicole, 30)),
            Visit(0xAA, 3, 124, 20, Frame(0, Harry, 50)));

        byte[] wire = Encode(source);
        Assert.Equal("GZGP", Encoding.ASCII.GetString(wire, 0, 4));
        AnimatedGhostRun imported = Decode(wire);
        Assert.Equal(Build, imported.BuildFingerprint);
        Assert.False(imported.IsPracticeCopy);
        Assert.Equal(new[] { (0xAAu, 1), (0xBBu, 2), (0xAAu, 3) },
            imported.Visits.Select(v => (v.LevelCrc, v.VisitNumber)));
        var switched = imported.Visits[0].Frames[1];
        Assert.Equal(24, switched.ElapsedTicks);
        Assert.Equal(Nicole, switched.Rig);
        Assert.Equal(Matrix4x4.CreateTranslation(20, 5, 10), switched.RootTransform);
        Assert.Equal(Matrix4x4.CreateRotationX(21), switched.SkinPalette[1]);
        Assert.Equal(wire, Encode(imported));
    }

    [Fact]
    public void ArrivalAndSamplingNeverUseAnotherLevelBuildOrRig()
    {
        var player = new AnimatedGhostPlayback(Run(
            Visit(0xAA, 1, 0, 40, Frame(0, Harry, 10), Frame(20, Nicole, 20)),
            Visit(0xBB, 2, 70, 20, Frame(0, Nicole, 30)),
            Visit(0xAA, 3, 115, 20, Frame(0, Harry, 50))));
        Assert.Equal(0, player.FindNextVisit(0xAA));
        Assert.Equal(1, player.FindNextVisit(0xBB, 0));
        Assert.Equal(2, player.FindNextVisit(0xAA, 1));
        Assert.Equal(-1, player.FindNextVisit(0xAA, 2));
        Assert.False(player.TrySample(0, 0xBB, 19, Build, Harry, out _));
        Assert.False(player.TrySample(0, 0xAA, 19, OtherBuild, Harry, out _));
        Assert.False(player.TrySample(0, 0xAA, 19, Build, Harry with { RigKey = 24 }, out _));
        Assert.False(player.TrySample(0, 0xAA, -1, Build, Harry, out _));
        Assert.True(player.TrySample(0, 0xAA, 19, Build, Harry, out var before));
        Assert.Equal(10, before!.RootTransform.M41);
        Assert.False(player.TrySample(0, 0xAA, 20, Build, Harry, out _));
        Assert.True(player.TrySample(0, 0xAA, 20, Build, Nicole, out var after));
        Assert.Equal(20, after!.RootTransform.M41);
        Assert.False(player.TrySample(0, 0xAA, 41, Build, Nicole, out _));
    }

    [Fact]
    public void PracticeRedoReplacesOnlyChosenVisitAndRetimesSuffix()
    {
        var source = Run(
            Visit(0xAA, 1, 0, 20, Frame(0, Harry, 10)),
            Visit(0xBB, 2, 30, 30, Frame(0, Nicole, 20)),
            Visit(0xAA, 3, 70, 40, Frame(0, Harry, 30)),
            Visit(0xBB, 4, 115, 20, Frame(0, Nicole, 40)));
        var redo = Run(Visit(0xAA, 9, 55, 10, Frame(0, Harry, 50), Frame(8, Harry, 60)));
        var edited = AnimatedGhostPracticeEditor.ReplaceVisit(source, 3, redo, 9);
        Assert.True(Decode(Encode(edited)).IsPracticeCopy);
        Assert.Equal(new long[] { 0, 30, 70, 85 }, edited.Visits.Select(v => v.StartTicks));
        Assert.Equal(new int[] { 1, 2, 3, 4 }, edited.Visits.Select(v => v.VisitNumber));
        Assert.Equal(105, edited.DurationTicks);
        Assert.Equal(60, edited.Visits[2].Frames[1].RootTransform.M41);
        Assert.Equal(40, edited.Visits[3].Frames[0].RootTransform.M41);
        Assert.False(source.IsPracticeCopy);
        Assert.Equal(115, source.Visits[3].StartTicks);
        Assert.Equal(55, redo.Visits[0].StartTicks);
    }

    [Fact]
    public void PracticeAppendCopiesCompatibleVisitAndMarksEdit()
    {
        var source = Run(Visit(0xAA, 2, 0, 20, Frame(0, Harry, 10)));
        var addition = Run(Visit(0xBB, 4, 55, 10, Frame(0, Nicole, 50)));
        var appended = AnimatedGhostPracticeEditor.AppendVisit(source, addition, 4);
        Assert.True(appended.IsPracticeCopy);
        Assert.Equal(3, appended.Visits[1].VisitNumber);
        Assert.Equal(20, appended.Visits[1].StartTicks);
        Assert.Equal(Nicole, appended.Visits[1].Frames[0].Rig);
        Assert.Single(source.Visits);
    }

    [Fact]
    public void PracticeEditingRejectsWrongBuildLevelOrRig()
    {
        var original = Run(Visit(0xAA, 1, 0, 20, Frame(0, Harry, 10)));
        var wrongBuild = original with { BuildFingerprint = OtherBuild };
        var wrongLevel = Run(Visit(0xBB, 1, 0, 20, Frame(0, Harry, 10)));
        var wrongRig = Run(Visit(0xAA, 1, 0, 20, Frame(0, Nicole, 10)));
        Assert.Throws<InvalidDataException>(() => AnimatedGhostPracticeEditor.ReplaceVisit(original, 1, wrongBuild, 1));
        Assert.Throws<InvalidDataException>(() => AnimatedGhostPracticeEditor.ReplaceVisit(original, 1, wrongLevel, 1));
        Assert.Throws<InvalidDataException>(() => AnimatedGhostPracticeEditor.ReplaceVisit(original, 1, wrongRig, 1));
        Assert.Throws<InvalidDataException>(() => AnimatedGhostPracticeEditor.AppendVisit(original, wrongBuild, 1));
    }

    [Fact]
    public void RejectsEmptyRouteJsonVersionFlagCountsTruncationAndExtraBytes()
    {
        byte[] valid = Encode(Run(Visit(0xAA, 1, 0, 20, Frame(0, Harry, 10))));
        Assert.Throws<InvalidDataException>(() => Decode([]));
        Assert.Contains("position-only", Assert.Throws<InvalidDataException>(() =>
            Decode("{ \"SchemaVersion\": 4 }"u8.ToArray())).Message);
        foreach ((int offset, byte value) in new (int, byte)[]
            {
                (4, 99), // schema
                (6, 0x80), // unknown capabilities
                (43, 0x7F), // too many visits
                (71, 0x7F), // too many frames
                (95, 0x7F), // too many bones
            })
        {
            byte[] corrupt = (byte[])valid.Clone();
            corrupt[offset] = value;
            Assert.Throws<InvalidDataException>(() => Decode(corrupt));
        }
        Assert.Throws<InvalidDataException>(() => Decode(valid[..^1]));
        Assert.Throws<InvalidDataException>(() => Decode([.. valid, 0]));
    }

    [Fact]
    public void RejectsMismatchedPaletteNonfiniteMatricesAndInvalidTimeline()
    {
        var good = Frame(0, Harry, 1);
        var missingBone = good with { SkinPalette = [Matrix4x4.Identity] };
        var badRoot = Matrix4x4.Identity;
        badRoot.M11 = float.NaN;
        var badBone = Matrix4x4.Identity;
        badBone.M44 = float.PositiveInfinity;
        foreach (AnimatedGhostFrame bad in new[]
            {
                missingBone,
                good with { RootTransform = badRoot },
                good with { SkinPalette = [Matrix4x4.Identity, badBone] },
                good with { Rig = Harry with { ModelKey = 0 } },
                good with { ElapsedTicks = 25 },
            })
            Assert.Throws<InvalidDataException>(() => Encode(Run(Visit(0xAA, 1, 0, 20, bad))));
        Assert.Throws<InvalidDataException>(() => Encode(Run(
            Visit(0xAA, 1, 0, 20, Frame(3, Harry, 1), Frame(2, Harry, 2)))));
        Assert.Throws<InvalidDataException>(() => Encode(Run(
            Visit(0xAA, 1, 0, 20, good), Visit(0xBB, 2, 19, 3, good))));
        Assert.Throws<InvalidDataException>(() => Encode(Run(
            Visit(0xAA, 1, 0, 20, good), Visit(0xBB, 1, 20, 3, good))));
        Assert.Throws<InvalidDataException>(() => Encode(Run(
            Visit(0xAA, 1, 0, 20, good, Frame(10, Harry with { BoneCount = 3 }, 2)))));
    }

    [Fact]
    public void DeclaredOversizeRejectedBeforePayloadReads()
    {
        using var sizeOnly = new SizeOnlyStream((long)AnimatedGhostCodec.MaximumFileBytes + 1);
        Assert.Throws<InvalidDataException>(() => AnimatedGhostCodec.Read(sizeOnly));
        Assert.False(sizeOnly.WasRead);
    }

    [Fact]
    public void NativeWireLayoutUsesLittleEndianAndRejectsPoisonedMatrix()
    {
        const int firstVisit = 44;
        const int firstFrame = firstVisit + 28;
        byte[] bytes = Encode(Run(Visit(0x111111AA, 9, 10, 20, Frame(5, Harry, 10))));
        Assert.Equal(firstFrame + 88 + 2 * 64, bytes.Length);
        Assert.Equal(new byte[] { 0xAA, 0x11, 0x11, 0x11 }, bytes[firstVisit..(firstVisit + 4)]);
        Assert.Equal(9, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(firstVisit + 4)));
        Assert.Equal(10, BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(firstVisit + 8)));
        Assert.Equal(5, BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(firstFrame)));
        Assert.Equal(21u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(firstFrame + 16)));
        Assert.Equal(2, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(firstFrame + 20)));
        Assert.Equal(10f, BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(firstFrame + 24 + 12 * 4)));

        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(firstFrame + 88), float.NaN);
        Assert.Throws<InvalidDataException>(() => Decode(bytes));
    }

    [Fact]
    public void PlaybackResolvesTheRecordedResourceOnlyAfterFirstCapturedFrame()
    {
        var player = new AnimatedGhostPlayback(Run(Visit(0xAA, 1, 0, 20, Frame(5, Nicole, 30))));
        Assert.False(player.TryGetRequiredRig(0, 0xAA, 4, Build, out _));
        Assert.False(player.TryGetRequiredRig(0, 0xAA, 5, OtherBuild, out _));
        Assert.True(player.TryGetRequiredRig(0, 0xAA, 5, Build.ToLowerInvariant(), out var required));
        Assert.Equal(Nicole, required);
        Assert.False(player.TrySample(0, 0xAA, 5, Build, Nicole with { BoneCount = 2 }, out _));
        Assert.True(player.TrySample(0, 0xAA, 5, Build, required, out var pose));
        Assert.Equal(30f, pose.RootTransform.M41);
    }

    [Fact]
    public void InvalidRunDoesNotWriteAnyPartialHeader()
    {
        AnimatedGhostRun invalid = Run(Visit(0xAA, 1, 0, 20, Frame(0, Harry, 1))) with
            { BuildFingerprint = new string('0', 64) };
        using var file = new MemoryStream();
        Assert.Throws<InvalidDataException>(() => AnimatedGhostCodec.Write(file, invalid));
        Assert.Equal(0, file.Length);
    }

    static AnimatedGhostRun Run(params AnimatedGhostVisit[] visits) => new(Build, false, visits.ToImmutableArray());
    static AnimatedGhostVisit Visit(uint level, int number, long start, long duration, params AnimatedGhostFrame[] frames) =>
        new(level, number, start, duration, frames.ToImmutableArray());
    static AnimatedGhostFrame Frame(long time, AnimatedGhostRig rig, float value) => new(time, rig,
        Matrix4x4.CreateTranslation(value, 5, 10),
        Enumerable.Range(0, rig.BoneCount).Select(i => Matrix4x4.CreateRotationX(value + i)).ToImmutableArray());
    static byte[] Encode(AnimatedGhostRun run)
    {
        using var buffer = new MemoryStream();
        AnimatedGhostCodec.Write(buffer, run);
        return buffer.ToArray();
    }
    static AnimatedGhostRun Decode(byte[] bytes)
    {
        using var buffer = new MemoryStream(bytes);
        return AnimatedGhostCodec.Read(buffer);
    }

    sealed class SizeOnlyStream(long bytes) : MemoryStream
    {
        public bool WasRead { get; private set; }
        public override long Length => bytes;
        public override int Read(byte[] buffer, int offset, int count)
        {
            WasRead = true;
            return base.Read(buffer, offset, count);
        }
        public override int Read(Span<byte> buffer)
        {
            WasRead = true;
            return base.Read(buffer);
        }
    }
}
