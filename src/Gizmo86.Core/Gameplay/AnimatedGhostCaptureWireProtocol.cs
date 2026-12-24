using System.Collections.Immutable;
using System.IO.Pipes;
using System.Numerics;
using System.Buffers.Binary;
using Gizmo86.Core.GameProfiles;

namespace Gizmo86.Core.Gameplay;

public readonly record struct AnimatedGhostWireFrame(uint Sequence, uint LevelCrc, uint VisitOrdinal,
    long VisitStartQpc, long RunQpc, AnimatedGhostRig Rig, Matrix4x4 WorldRoot,
    ImmutableArray<Matrix4x4> SkinPalette);

/// <summary>
/// Bounded local capture protocol. Timestamps are raw QPC values from one epoch; the start
/// packet supplies the independent QPC frequency/origin. No run is returned without a clean
/// finish packet, a full sequence drain, matching digests, and pipe EOF.
/// </summary>
public static class AnimatedGhostCaptureWireProtocol
{
    public const int MaximumPacketBytes = 16 * 1024;
    public const long ManagedTicksPerSecond = TimeSpan.TicksPerSecond;
    private const uint Magic = 0x43475A47; // GZGC
    private const ushort Version = 1;
    private const int HeaderBytes = 24;
    private const byte Start = 1, Frame = 2, Finish = 3, Abort = 4;

    public static void WriteStart(Stream destination, Guid sessionId, long qpcFrequency, long originQpc,
        ReadOnlySpan<byte> nativeBuildDigest)
    {
        if (qpcFrequency <= 0 || originQpc < 0 || nativeBuildDigest.Length != 32)
            throw new ArgumentOutOfRangeException(nameof(qpcFrequency));
        byte[] digest = nativeBuildDigest.ToArray();
        WritePacket(destination, sessionId, Start, writer =>
        {
            writer.Write(qpcFrequency);
            writer.Write(originQpc);
            writer.Write(digest);
        });
    }

    public static void WriteFrame(Stream destination, Guid sessionId, AnimatedGhostWireFrame frame) =>
        WritePacket(destination, sessionId, Frame, writer =>
        {
            AnimatedGhostCodec.ValidateRig(frame.Rig);
            if (frame.SkinPalette.IsDefault || frame.SkinPalette.Length != frame.Rig.BoneCount)
                throw new InvalidDataException("Wire frame palette does not match its rig.");
            writer.Write(frame.Sequence);
            writer.Write(frame.LevelCrc);
            writer.Write(frame.VisitOrdinal);
            writer.Write(frame.VisitStartQpc);
            writer.Write(frame.RunQpc);
            writer.Write(frame.Rig.CharacterKey);
            writer.Write(frame.Rig.ModelKey);
            writer.Write(frame.Rig.RigKey);
            writer.Write(frame.Rig.BoneCount);
            WriteMatrix(writer, frame.WorldRoot);
            foreach (Matrix4x4 bone in frame.SkinPalette) WriteMatrix(writer, bone);
        });

    public static void WriteFinish(Stream destination, Guid sessionId, long stopQpc, uint producedFrames,
        ReadOnlySpan<byte> nativeBuildDigest)
    {
        if (stopQpc < 0 || nativeBuildDigest.Length != 32)
            throw new ArgumentOutOfRangeException(nameof(stopQpc));
        byte[] digest = nativeBuildDigest.ToArray();
        WritePacket(destination, sessionId, Finish, writer =>
        {
            writer.Write(stopQpc);
            writer.Write(producedFrames);
            writer.Write(digest);
        });
    }

    public static void WriteAbort(Stream destination, Guid sessionId, AnimatedGhostCaptureFailure failure) =>
        WritePacket(destination, sessionId, Abort, writer => writer.Write((byte)failure));

    public static AnimatedGhostRun Receive(Stream source, Guid expectedSessionId,
        ReadOnlySpan<byte> independentlyVerifiedBuildDigest) =>
        ReceiveAsync(source, expectedSessionId, independentlyVerifiedBuildDigest.ToArray())
            .GetAwaiter().GetResult();

    public static async Task<AnimatedGhostRun> ReceiveAsync(Stream source, Guid expectedSessionId,
        byte[] independentlyVerifiedBuildDigest, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead) throw new ArgumentException("Capture transport must be readable.", nameof(source));
        if (expectedSessionId == Guid.Empty) throw new ArgumentException("A capture session ID is required.", nameof(expectedSessionId));
        ArgumentNullException.ThrowIfNull(independentlyVerifiedBuildDigest);
        if (independentlyVerifiedBuildDigest.Length != 32 || !independentlyVerifiedBuildDigest.AsSpan().ContainsAnyExcept((byte)0))
            throw new ArgumentException("An independently verified build digest is required.", nameof(independentlyVerifiedBuildDigest));

        AnimatedGhostCaptureAssembler? assembler = null;
        long qpcFrequency = 0, originQpc = 0;
        bool started = false;
        try
        {
            int messages = 0;
            while (++messages <= AnimatedGhostCodec.MaximumFrames + 2)
            {
                byte[] packet = await ReadPacketAsync(source, cancellationToken).ConfigureAwait(false);
                using var input = new MemoryStream(packet, writable: false);
                using var reader = new BinaryReader(input);
                ValidateHeader(reader, expectedSessionId);
                byte type = packet[6];
                switch (type)
                {
                    case Start:
                        if (started) throw new InvalidDataException("Capture transport sent more than one start packet.");
                        qpcFrequency = reader.ReadInt64();
                        originQpc = reader.ReadInt64();
                        byte[] nativeDigest = ReadExact(reader, 32);
                        if (input.Position != input.Length || qpcFrequency <= 0 || originQpc < 0)
                            throw new InvalidDataException("Capture start packet is malformed.");
                        assembler = new AnimatedGhostCaptureAssembler(independentlyVerifiedBuildDigest, nativeDigest);
                        started = true;
                        break;
                    case Frame:
                        if (!started || assembler is null) throw new InvalidDataException("Capture frame arrived before its start packet.");
                        AnimatedGhostCaptureSample sample = ReadFrame(reader, input, qpcFrequency, originQpc);
                        assembler.Append(sample);
                        break;
                    case Finish:
                        if (!started || assembler is null) throw new InvalidDataException("Capture finish arrived before its start packet.");
                        long stopQpc = reader.ReadInt64();
                        uint produced = reader.ReadUInt32();
                        byte[] finishDigest = ReadExact(reader, 32);
                        if (input.Position != input.Length) throw new InvalidDataException("Capture finish packet has trailing data.");
                        long stopTicks = ToManagedTicks(stopQpc, originQpc, qpcFrequency);
                        AnimatedGhostRun completed = assembler.Finish(new AnimatedGhostCaptureCompletion(
                            stopTicks, produced, [.. finishDigest]));
                        byte[] trailing = new byte[1];
                        if (await source.ReadAsync(trailing, cancellationToken).ConfigureAwait(false) != 0)
                            throw new InvalidDataException("Capture transport sent data after its clean finish packet.");
                        return completed;
                    case Abort:
                        if (!started || assembler is null) throw new InvalidDataException("Capture aborted before its start packet.");
                        byte reason = reader.ReadByte();
                        if (input.Position != input.Length || !Enum.IsDefined(typeof(AnimatedGhostCaptureFailure), (int)reason))
                            throw new InvalidDataException("Capture abort packet is malformed.");
                        assembler.Abort((AnimatedGhostCaptureFailure)reason);
                        throw new InvalidDataException($"Native capture aborted: {(AnimatedGhostCaptureFailure)reason}.");
                    default:
                        throw new InvalidDataException("Capture transport message type is unsupported.");
                }
            }
            throw new InvalidDataException("Capture transport exceeded its message limit.");
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Capture transport ended before a clean finish; no recording was produced.", error);
        }
    }

    private static AnimatedGhostCaptureSample ReadFrame(BinaryReader reader, MemoryStream input,
        long qpcFrequency, long originQpc)
    {
        uint sequence = reader.ReadUInt32(), levelCrc = reader.ReadUInt32(), ordinal = reader.ReadUInt32();
        long visitStartQpc = reader.ReadInt64(), runQpc = reader.ReadInt64();
        var rig = new AnimatedGhostRig(reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadInt32());
        AnimatedGhostCodec.ValidateRig(rig);
        Matrix4x4 root = ReadMatrix(reader);
        var palette = ImmutableArray.CreateBuilder<Matrix4x4>(rig.BoneCount);
        for (int i = 0; i < rig.BoneCount; i++) palette.Add(ReadMatrix(reader));
        if (input.Position != input.Length) throw new InvalidDataException("Capture frame packet has trailing data.");
        long visitStart = ToManagedTicks(visitStartQpc, originQpc, qpcFrequency);
        long run = ToManagedTicks(runQpc, originQpc, qpcFrequency);
        return new AnimatedGhostCaptureSample(sequence, levelCrc, ordinal, visitStart, run, rig, root, palette.MoveToImmutable());
    }

    private static void WritePacket(Stream destination, Guid sessionId, byte type, Action<BinaryWriter> writeBody)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite || sessionId == Guid.Empty) throw new ArgumentException("Capture output or session ID is invalid.");
        using var payload = new MemoryStream();
        using (var writer = new BinaryWriter(payload, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(Magic); writer.Write(Version); writer.Write(type); writer.Write((byte)0);
            writer.Write(Convert.FromHexString(sessionId.ToString("N")));
            writeBody(writer);
        }
        if (payload.Length is < HeaderBytes or > MaximumPacketBytes)
            throw new InvalidDataException("Capture packet exceeds its bounded size.");
        using var output = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        output.Write((int)payload.Length);
        payload.Position = 0;
        payload.CopyTo(destination);
    }

    private static async Task<byte[]> ReadPacketAsync(Stream source, CancellationToken cancellationToken)
    {
        byte[] lengthBytes = new byte[sizeof(int)];
        await source.ReadExactlyAsync(lengthBytes, cancellationToken).ConfigureAwait(false);
        int length = BinaryPrimitives.ReadInt32LittleEndian(lengthBytes);
        if (length is < HeaderBytes or > MaximumPacketBytes)
            throw new InvalidDataException("Capture packet length is outside its limit.");
        var packet = new byte[length];
        await source.ReadExactlyAsync(packet, cancellationToken).ConfigureAwait(false);
        return packet;
    }

    private static void ValidateHeader(BinaryReader reader, Guid sessionId)
    {
        if (reader.ReadUInt32() != Magic || reader.ReadUInt16() != Version)
            throw new InvalidDataException("Capture transport magic or version is unsupported.");
        _ = reader.ReadByte();
        byte reserved = reader.ReadByte();
        byte[] sessionBytes = ReadExact(reader, 16);
        if (reserved != 0 || !string.Equals(Convert.ToHexString(sessionBytes), sessionId.ToString("N"), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Capture transport session or reserved header is invalid.");
    }

    private static byte[] ReadExact(BinaryReader reader, int count)
    {
        byte[] result = reader.ReadBytes(count);
        if (result.Length != count) throw new EndOfStreamException();
        return result;
    }

    private static long ToManagedTicks(long qpc, long originQpc, long frequency)
    {
        if (qpc < originQpc || frequency <= 0)
            throw new InvalidDataException("Capture QPC value precedes its session origin.");
        Int128 converted = (Int128)(qpc - originQpc) * ManagedTicksPerSecond / frequency;
        if (converted < 0 || converted > AnimatedGhostCodec.MaximumRunTicks)
            throw new InvalidDataException("Capture QPC time exceeds the animated-run limit.");
        return (long)converted;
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
}

/// <summary>One-shot same-user named-pipe receiver; the native producer is not yet bound.</summary>
public static class AnimatedGhostLocalCapturePipe
{
    public static string PipeName(Guid sessionId) => sessionId == Guid.Empty
        ? throw new ArgumentException("A capture session ID is required.", nameof(sessionId))
        : "gizmo86-ghost-" + sessionId.ToString("N");

    public static async Task<AnimatedGhostRun> ReceiveOnceAsync(Guid sessionId, byte[] buildDigest,
        CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Animated ghost capture pipe is Windows-only.");
        using var pipe = new NamedPipeServerStream(PipeName(sessionId), PipeDirection.In, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly,
            inBufferSize: MaximumBufferBytes, outBufferSize: 0);
        await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await AnimatedGhostCaptureWireProtocol.ReceiveAsync(pipe, sessionId, buildDigest, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Stores only a fully drained, cleanly finished session in the selected profile.</summary>
    public static async Task<AnimatedGhostProfileRecording> CaptureToProfileAsync(Guid sessionId,
        byte[] independentlyVerifiedBuildDigest, AnimatedGhostProfileStore profileStore, string profileId,
        Guid recordingId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profileStore);
        AnimatedGhostRun run = await ReceiveOnceAsync(sessionId, independentlyVerifiedBuildDigest, cancellationToken)
            .ConfigureAwait(false);
        return profileStore.SaveNew(profileId, recordingId, run);
    }

    private const int MaximumBufferBytes = AnimatedGhostCaptureWireProtocol.MaximumPacketBytes;
}
