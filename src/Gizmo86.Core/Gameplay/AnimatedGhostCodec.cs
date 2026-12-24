using System.Collections.Immutable;
using System.Numerics;

namespace Gizmo86.Core.Gameplay;

/// <summary>Versioned, little-endian save format for rendered character performances.</summary>
public static class AnimatedGhostCodec
{
    public const ushort CurrentVersion = 1;
    public const int MaximumFileBytes = 256 * 1024 * 1024;
    public const int MaximumVisits = 8192;
    public const int MaximumFrames = 250_000;
    public const int MaximumBones = 128;
    public const long MaximumRunTicks = TimeSpan.TicksPerDay;

    private const uint Magic = 0x50475A47; // GZGP
    private const ushort PracticeFlag = 1;
    internal const int FingerprintBytes = 32;
    internal const int HeaderBytes = 44;
    internal const int VisitHeaderBytes = 28;
    internal const int FrameHeaderBytes = 88; // elapsed ticks, resource keys, bone count, root matrix
    internal const int MatrixBytes = 64;

    /// <summary>Reads from the current position to the end of a bounded, seekable source.</summary>
    public static AnimatedGhostRun Read(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
            throw new ArgumentException("Ghost input must be readable and seekable.", nameof(source));

        long end = source.Length;
        if (end - source.Position > MaximumFileBytes)
            throw new InvalidDataException("Ghost file exceeds the position-independent size limit.");

        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            EnsureRemaining(source, end, sizeof(uint));
            uint magic = reader.ReadUInt32();
            if (magic != Magic)
                throw new InvalidDataException("Not an animated ghost recording. JSON route files are position-only.");
            EnsureRemaining(source, end, HeaderBytes - sizeof(uint));
            ushort version = reader.ReadUInt16();
            if (version != CurrentVersion)
                throw new InvalidDataException($"Animated ghost version {version} is not supported.");
            ushort flags = reader.ReadUInt16();
            if ((flags & ~PracticeFlag) != 0)
                throw new InvalidDataException("Animated ghost contains unknown flags.");
            string fingerprint = Convert.ToHexString(reader.ReadBytes(FingerprintBytes));
            int visitCount = reader.ReadInt32();
            if (visitCount is < 1 or > MaximumVisits)
                throw new InvalidDataException("Animated ghost visit count is invalid.");
            EnsureRemaining(source, end, (long)visitCount * (VisitHeaderBytes + FrameHeaderBytes + MatrixBytes));

            var visits = ImmutableArray.CreateBuilder<AnimatedGhostVisit>(visitCount);
            int framesRemaining = MaximumFrames;
            for (int visitIndex = 0; visitIndex < visitCount; visitIndex++)
            {
                EnsureRemaining(source, end, VisitHeaderBytes);
                uint levelCrc = reader.ReadUInt32();
                int visitNumber = reader.ReadInt32();
                long startTicks = reader.ReadInt64();
                long durationTicks = reader.ReadInt64();
                int frameCount = reader.ReadInt32();
                if (frameCount < 1 || frameCount > framesRemaining)
                    throw new InvalidDataException("Animated ghost frame count is invalid.");
                framesRemaining -= frameCount;
                EnsureRemaining(source, end, (long)frameCount * (FrameHeaderBytes + MatrixBytes));

                var frames = ImmutableArray.CreateBuilder<AnimatedGhostFrame>(frameCount);
                for (int frameIndex = 0; frameIndex < frameCount; frameIndex++)
                {
                    EnsureRemaining(source, end, FrameHeaderBytes);
                    long elapsedTicks = reader.ReadInt64();
                    var rig = new AnimatedGhostRig(reader.ReadUInt32(), reader.ReadUInt32(),
                        reader.ReadUInt32(), reader.ReadInt32());
                    ValidateRig(rig);
                    EnsureRemaining(source, end, (rig.BoneCount + 1) * MatrixBytes);
                    Matrix4x4 root = ReadMatrix(reader);
                    var palette = ImmutableArray.CreateBuilder<Matrix4x4>(rig.BoneCount);
                    for (int bone = 0; bone < rig.BoneCount; bone++)
                        palette.Add(ReadMatrix(reader));
                    frames.Add(new AnimatedGhostFrame(elapsedTicks, rig, root, palette.MoveToImmutable()));
                }
                visits.Add(new AnimatedGhostVisit(levelCrc, visitNumber, startTicks, durationTicks, frames.MoveToImmutable()));
            }

            if (source.Position != end || source.Length != end)
                throw new InvalidDataException("Animated ghost contains extra data or changed while it was read.");
            var run = new AnimatedGhostRun(fingerprint, (flags & PracticeFlag) != 0, visits.MoveToImmutable());
            Validate(run);
            return run;
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Animated ghost is truncated.", error);
        }
    }

    /// <summary>Validates the entire performance before writing to the provided stream.</summary>
    public static void Write(Stream destination, AnimatedGhostRun run)
    {
        ArgumentNullException.ThrowIfNull(destination);
        Validate(run);
        using var writer = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(Magic);
        writer.Write(CurrentVersion);
        writer.Write(run.IsPracticeCopy ? PracticeFlag : (ushort)0);
        writer.Write(Convert.FromHexString(run.BuildFingerprint));
        writer.Write(run.Visits.Length);
        foreach (AnimatedGhostVisit visit in run.Visits)
        {
            writer.Write(visit.LevelCrc);
            writer.Write(visit.VisitNumber);
            writer.Write(visit.StartTicks);
            writer.Write(visit.DurationTicks);
            writer.Write(visit.Frames.Length);
            foreach (AnimatedGhostFrame frame in visit.Frames)
            {
                writer.Write(frame.ElapsedTicks);
                writer.Write(frame.Rig.CharacterKey);
                writer.Write(frame.Rig.ModelKey);
                writer.Write(frame.Rig.RigKey);
                writer.Write(frame.Rig.BoneCount);
                WriteMatrix(writer, frame.RootTransform);
                foreach (Matrix4x4 bone in frame.SkinPalette)
                    WriteMatrix(writer, bone);
            }
        }
    }

    internal static bool BuildMatches(string? recorded, string? actual) =>
        IsFingerprint(recorded) && string.Equals(recorded, actual, StringComparison.OrdinalIgnoreCase);

    internal static void Validate(AnimatedGhostRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (!IsFingerprint(run.BuildFingerprint))
            throw new InvalidDataException("A SHA-256 game build/content fingerprint is required.");
        if (run.Visits.IsDefaultOrEmpty || run.Visits.Length > MaximumVisits)
            throw new InvalidDataException("Animated ghost visit count is invalid.");

        long bytes = HeaderBytes;
        long endTicks = 0;
        int lastVisit = 0;
        int framesRemaining = MaximumFrames;
        var boneCounts = new Dictionary<(uint Character, uint Model, uint Rig), int>();
        foreach (AnimatedGhostVisit visit in run.Visits)
        {
            if (visit is null || visit.LevelCrc == 0 || visit.VisitNumber <= lastVisit ||
                visit.StartTicks < endTicks || visit.StartTicks >= MaximumRunTicks ||
                visit.DurationTicks <= 0 || visit.DurationTicks > MaximumRunTicks - visit.StartTicks)
                throw new InvalidDataException("Animated ghost visits are invalid or out of order.");
            lastVisit = visit.VisitNumber;
            endTicks = visit.EndTicks;
            bytes += VisitHeaderBytes;

            if (visit.Frames.IsDefaultOrEmpty || visit.Frames.Length > framesRemaining)
                throw new InvalidDataException("Animated ghost frame count is invalid.");
            framesRemaining -= visit.Frames.Length;
            long lastFrame = -1;
            foreach (AnimatedGhostFrame frame in visit.Frames)
            {
                if (frame is null || frame.ElapsedTicks <= lastFrame || frame.ElapsedTicks > visit.DurationTicks)
                    throw new InvalidDataException("Animated ghost frames are outside their visit or out of order.");
                lastFrame = frame.ElapsedTicks;
                ValidateRig(frame.Rig);
                var key = (frame.Rig.CharacterKey, frame.Rig.ModelKey, frame.Rig.RigKey);
                if (!boneCounts.TryAdd(key, frame.Rig.BoneCount) && boneCounts[key] != frame.Rig.BoneCount)
                    throw new InvalidDataException("Animated ghost changes the bone count of a stable rig identity.");
                if (frame.SkinPalette.IsDefault || frame.SkinPalette.Length != frame.Rig.BoneCount)
                    throw new InvalidDataException("Animated ghost palette does not match its rig.");
                bytes += FrameHeaderBytes + MatrixBytes * frame.Rig.BoneCount;
                if (bytes > MaximumFileBytes)
                    throw new InvalidDataException("Animated ghost exceeds the file size limit.");
                if (!IsFinite(frame.RootTransform) || frame.SkinPalette.Any(bone => !IsFinite(bone)))
                    throw new InvalidDataException("Animated ghost matrices contain nonfinite values.");
            }
        }
    }

    private static bool IsFingerprint(string? hash) =>
        hash is { Length: FingerprintBytes * 2 } &&
        hash.Any(c => c != '0') && hash.All(char.IsAsciiHexDigit);

    internal static void ValidateRig(AnimatedGhostRig rig)
    {
        if (rig.CharacterKey == 0 || rig.ModelKey == 0 || rig.RigKey == 0 || rig.BoneCount is < 1 or > MaximumBones)
            throw new InvalidDataException("Animated ghost rig identity or bone count is invalid.");
    }

    private static void EnsureRemaining(Stream source, long end, long required)
    {
        if (required > end - source.Position)
            throw new InvalidDataException("Animated ghost is truncated or has impossible counts.");
    }

    private static Matrix4x4 ReadMatrix(BinaryReader reader) => new(
        reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
        reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
        reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
        reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    private static void WriteMatrix(BinaryWriter writer, Matrix4x4 matrix)
    {
        writer.Write(matrix.M11); writer.Write(matrix.M12); writer.Write(matrix.M13); writer.Write(matrix.M14);
        writer.Write(matrix.M21); writer.Write(matrix.M22); writer.Write(matrix.M23); writer.Write(matrix.M24);
        writer.Write(matrix.M31); writer.Write(matrix.M32); writer.Write(matrix.M33); writer.Write(matrix.M34);
        writer.Write(matrix.M41); writer.Write(matrix.M42); writer.Write(matrix.M43); writer.Write(matrix.M44);
    }

    internal static bool IsFinite(Matrix4x4 m) =>
        float.IsFinite(m.M11) && float.IsFinite(m.M12) && float.IsFinite(m.M13) && float.IsFinite(m.M14) &&
        float.IsFinite(m.M21) && float.IsFinite(m.M22) && float.IsFinite(m.M23) && float.IsFinite(m.M24) &&
        float.IsFinite(m.M31) && float.IsFinite(m.M32) && float.IsFinite(m.M33) && float.IsFinite(m.M34) &&
        float.IsFinite(m.M41) && float.IsFinite(m.M42) && float.IsFinite(m.M43) && float.IsFinite(m.M44);
}
