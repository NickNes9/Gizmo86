using System.Collections.Immutable;
using System.Numerics;

namespace Gizmo86.Core.Gameplay;

/// <summary>
/// Named values copied from one drained native queue record. Not a C struct image, on-disk
/// format, or IPC contract. Times are session-relative 100 ns ticks assigned by one clock.
/// </summary>
public readonly record struct AnimatedGhostCaptureSample(
    uint Sequence,
    uint LevelCrc,
    uint VisitOrdinal,
    long VisitStartTicks,
    long RunTicks,
    AnimatedGhostRig Rig,
    Matrix4x4 WorldRoot,
    ImmutableArray<Matrix4x4> SkinPalette)
{
    public static AnimatedGhostCaptureSample FromComponents(uint sequence, uint levelCrc, uint visitOrdinal,
        long visitStartTicks, long runTicks, AnimatedGhostRig rig, ReadOnlySpan<float> worldRoot,
        ReadOnlySpan<float> skinPalette)
    {
        const int componentsPerMatrix = 16;
        if (rig.BoneCount is < 1 or > AnimatedGhostCodec.MaximumBones || worldRoot.Length != componentsPerMatrix ||
            skinPalette.Length != rig.BoneCount * componentsPerMatrix)
            throw new InvalidDataException("Native ghost sample has an invalid matrix shape.");

        var palette = ImmutableArray.CreateBuilder<Matrix4x4>(rig.BoneCount);
        for (int bone = 0; bone < rig.BoneCount; bone++)
            palette.Add(ToMatrix(skinPalette.Slice(bone * componentsPerMatrix, componentsPerMatrix)));
        return new(sequence, levelCrc, visitOrdinal, visitStartTicks, runTicks, rig, ToMatrix(worldRoot), palette.MoveToImmutable());
    }

    private static Matrix4x4 ToMatrix(ReadOnlySpan<float> p) => new(
        p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7],
        p[8], p[9], p[10], p[11], p[12], p[13], p[14], p[15]);
}

/// <summary>Trusted completion emitted only after the native capture owner quiesces the draw producer.</summary>
public readonly record struct AnimatedGhostCaptureCompletion(
    long StopTicks, uint ProducedFrames, ImmutableArray<byte> BuildDigest);

/// <summary>Terminal failure states supplied by the native owner, not an imported file.</summary>
public enum AnimatedGhostCaptureFailure { Unsupported, Discontinuity, QueueOverflow, RunLimit, TransportFailure }

/// <summary>
/// Assembles one finished native capture, consuming drained records synchronously. It does not
/// queue transport input, access live process state, or export a partial run after an abort.
/// The owner must drain the entire successful native queue before calling Finish.
/// </summary>
public sealed class AnimatedGhostCaptureAssembler
{
    private readonly byte[] _expectedBuildDigest;
    private readonly List<AnimatedGhostVisit> _visits = [];
    private readonly Dictionary<(uint Character, uint Model, uint Rig), int> _boneCounts = [];
    private List<AnimatedGhostFrame> _frames = [];
    private int _wireBytes = AnimatedGhostCodec.HeaderBytes;
    private uint _received, _level, _ordinal;
    private long _visitStart, _lastPose = -1;
    private string? _terminal;

    public AnimatedGhostCaptureAssembler(ReadOnlySpan<byte> expectedBuildDigest, ReadOnlySpan<byte> nativeBuildDigest)
    {
        if (expectedBuildDigest.Length != AnimatedGhostCodec.FingerprintBytes ||
            !expectedBuildDigest.ContainsAnyExcept((byte)0) ||
            !expectedBuildDigest.SequenceEqual(nativeBuildDigest))
            throw new InvalidDataException("Native ghost capture requires the independently verified game build/content digest.");
        _expectedBuildDigest = expectedBuildDigest.ToArray();
    }

    public void Append(AnimatedGhostCaptureSample sample)
    {
        RequireOpen();
        try
        {
            Admit(sample);
        }
        catch (InvalidDataException error)
        {
            Terminate($"Native ghost capture discarded: {error.Message}");
            throw;
        }
    }

    public void Abort(AnimatedGhostCaptureFailure failure)
    {
        RequireOpen();
        Terminate($"Native ghost capture discarded: {failure}.");
    }

    /// <summary>Consumes the clean stop record only after all accepted frame records were delivered.</summary>
    public AnimatedGhostRun Finish(AnimatedGhostCaptureCompletion completion)
    {
        RequireOpen();
        try
        {
            if (_received == 0 || completion.ProducedFrames != _received ||
                !_expectedBuildDigest.AsSpan().SequenceEqual(completion.BuildDigest.AsSpan()) ||
                completion.StopTicks <= _lastPose || completion.StopTicks > AnimatedGhostCodec.MaximumRunTicks)
                throw new InvalidDataException("Native ghost completion does not match the drained capture.");

            CloseVisit(completion.StopTicks);
            var result = new AnimatedGhostRun(Convert.ToHexString(_expectedBuildDigest), false, _visits.ToImmutableArray());
            AnimatedGhostCodec.Validate(result);
            Terminate("Native ghost capture has already finished.");
            return result;
        }
        catch (InvalidDataException error)
        {
            Terminate($"Native ghost capture discarded: {error.Message}");
            throw;
        }
    }

    private void Admit(AnimatedGhostCaptureSample sample)
    {
        if (_received >= AnimatedGhostCodec.MaximumFrames ||
            sample.VisitOrdinal > AnimatedGhostCodec.MaximumVisits || sample.RunTicks >= AnimatedGhostCodec.MaximumRunTicks)
            throw new InvalidDataException("Native ghost capture exceeds its run limits.");
        if (sample.Sequence != _received + 1 ||
            sample.LevelCrc == 0 || sample.VisitOrdinal == 0 ||
            sample.VisitOrdinal < _ordinal || sample.VisitOrdinal > _ordinal + 1 ||
            sample.VisitStartTicks < 0 || sample.VisitStartTicks > sample.RunTicks || sample.RunTicks <= _lastPose)
            throw new InvalidDataException("Native ghost capture sequence or clock is discontinuous.");

        bool newVisit = sample.VisitOrdinal != _ordinal;
        if ((!newVisit && (sample.LevelCrc != _level || sample.VisitStartTicks != _visitStart)) ||
            (newVisit && _received > 0 && (sample.VisitStartTicks < _lastPose || sample.VisitStartTicks <= _visitStart)))
            throw new InvalidDataException("Native ghost visit identity or clock changed unexpectedly.");

        AnimatedGhostRig rig = sample.Rig;
        AnimatedGhostCodec.ValidateRig(rig);
        var key = (rig.CharacterKey, rig.ModelKey, rig.RigKey);
        if (rig.CharacterKey != rig.ModelKey ||
            (_boneCounts.TryGetValue(key, out int earlierBoneCount) && earlierBoneCount != rig.BoneCount) ||
            sample.SkinPalette.IsDefault || sample.SkinPalette.Length != rig.BoneCount)
            throw new InvalidDataException("Native ghost pose does not match its verified final model and rig.");
        int wireBytes = _wireBytes + (newVisit ? AnimatedGhostCodec.VisitHeaderBytes : 0) +
            AnimatedGhostCodec.FrameHeaderBytes + rig.BoneCount * AnimatedGhostCodec.MatrixBytes;
        if (wireBytes > AnimatedGhostCodec.MaximumFileBytes)
            throw new InvalidDataException("Native ghost capture exceeds the GZGP size limit.");
        if (!AnimatedGhostCodec.IsFinite(sample.WorldRoot) || sample.SkinPalette.Any(bone => !AnimatedGhostCodec.IsFinite(bone)))
            throw new InvalidDataException("Native ghost pose contains nonfinite matrices.");

        if (newVisit)
        {
            // Stop the old pose coverage at its last accepted sample so a loading/empty
            // gap is preserved. A sample on the exact next visit boundary fits inclusive v1.
            if (_received > 0) CloseVisit(Math.Min(_lastPose + 1, sample.VisitStartTicks));
            _visitStart = sample.VisitStartTicks;
            _level = sample.LevelCrc;
            _ordinal = sample.VisitOrdinal;
        }
        _boneCounts.TryAdd(key, rig.BoneCount);
        _frames.Add(new AnimatedGhostFrame(sample.RunTicks - _visitStart, rig, sample.WorldRoot, sample.SkinPalette));
        _received = sample.Sequence;
        _lastPose = sample.RunTicks;
        _wireBytes = wireBytes;
    }

    private void CloseVisit(long endTicks)
    {
        _visits.Add(new AnimatedGhostVisit(_level, (int)_ordinal, _visitStart, endTicks - _visitStart,
            _frames.ToImmutableArray()));
        _frames = [];
    }

    private void RequireOpen()
    {
        if (_terminal is not null) throw new InvalidOperationException(_terminal);
    }

    private void Terminate(string reason)
    {
        _terminal = reason;
        _visits.Clear();
        _frames.Clear();
        _boneCounts.Clear();
    }
}
