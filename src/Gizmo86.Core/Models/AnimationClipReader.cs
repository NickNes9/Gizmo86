using System.Numerics;
using System.Text;

namespace Gizmo86.Core.Models;

public sealed record AnimationBoneChannels(int First, int Second, int Third);

public sealed record AnimationEvent(Matrix4x4 RelativeTransform, int BoneIndex, int TimeIndex,
    uint ResourceId, uint Type);

/// <summary>Structural representation of a PC ERAnimation entry, including its packed channel stream.</summary>
public sealed record AnimationClip(
    string Name,
    uint UnknownHeaderValue,
    float UnknownHeaderFloat,
    IReadOnlyList<AnimationBoneChannels> BoneChannels,
    float DurationCandidateSeconds,
    IReadOnlyList<uint> FloatTableBits,
    int CompressedBitCount,
    IReadOnlyList<uint> CompressedWords,
    Vector3 InfoVector,
    bool InfoFlag1,
    Vector4 InfoVector4,
    bool InfoFlag2,
    bool InfoFlag3,
    IReadOnlyList<AnimationEvent> Events,
    int TrailingByteCount);

/// <summary>Compact facts for listing clips without loading their motion tables into the preview pane.</summary>
public sealed record AnimationClipSummary(
    string Name,
    float DurationCandidateSeconds,
    int BoneChannelCount,
    int CompressedBitCount,
    int EventCount,
    int TrailingByteCount)
{
    public string DisplayName => Name;
}

/// <summary>
/// Reads the PC animation entry envelope. Use <see cref="AnimationClipChannelDecoder"/> to decode
/// its per-bone channels after reading the envelope.
/// </summary>
public static class AnimationClipReader
{
    private const int MaxNameBytes = 256;
    private const int MaxBoneChannels = 1024;
    private const int MaxTableWords = 4_000_000;
    private const int MaxCompressedBits = 100_000_000;
    private const int MaxEvents = 100_000;
    private const int InfoBytes = 31;
    private const int EventBytes = 80;

    public static AnimationClipSummary ReadSummary(ReadOnlySpan<byte> bytes)
    {
        using var stream = new MemoryStream(bytes.ToArray(), writable: false);
        using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        string name = ReadString(reader, MaxNameBytes, "animation name");
        _ = reader.ReadUInt32();
        _ = reader.ReadSingle();
        int boneCount = ReadCount(reader, MaxBoneChannels, "bone channel");
        Skip(stream, checked(boneCount * 12), "bone channels");
        float duration = reader.ReadSingle();
        int tableCount = ReadCount(reader, MaxTableWords, "animation float-table");
        Skip(stream, checked(tableCount * sizeof(uint)), "animation float-table");
        int bitCount = ReadCount(reader, MaxCompressedBits, "compressed bit");
        int wordCount = checked((bitCount + 31) / 32);
        Skip(stream, checked(wordCount * sizeof(uint)), "compressed animation words");
        Skip(stream, InfoBytes, "animation info");
        int eventCount = ReadCount(reader, MaxEvents, "animation event");
        Skip(stream, checked(eventCount * EventBytes), "animation events");
        return new(name, duration, boneCount, bitCount, eventCount, checked((int)(stream.Length - stream.Position)));
    }

    public static AnimationClip Read(ReadOnlySpan<byte> bytes)
    {
        using var stream = new MemoryStream(bytes.ToArray(), writable: false);
        using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        string name = ReadString(reader, MaxNameBytes, "animation name");
        uint unknownHeaderValue = reader.ReadUInt32();
        float unknownHeaderFloat = reader.ReadSingle();
        int boneCount = ReadCount(reader, MaxBoneChannels, "bone channel");
        var channels = new AnimationBoneChannels[boneCount];
        for (int i = 0; i < channels.Length; i++)
            channels[i] = new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());

        float duration = reader.ReadSingle();
        int tableCount = ReadCount(reader, MaxTableWords, "animation float-table");
        var tableBits = new uint[tableCount];
        for (int i = 0; i < tableBits.Length; i++) tableBits[i] = reader.ReadUInt32();

        int bitCount = ReadCount(reader, MaxCompressedBits, "compressed bit");
        int wordCount = checked((bitCount + 31) / 32);
        var compressedWords = new uint[wordCount];
        for (int i = 0; i < compressedWords.Length; i++) compressedWords[i] = reader.ReadUInt32();

        Vector3 infoVector = new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        bool flag1 = reader.ReadBoolean();
        Vector4 infoVector4 = new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        bool flag2 = reader.ReadBoolean();
        bool flag3 = reader.ReadBoolean();

        int eventCount = ReadCount(reader, MaxEvents, "animation event");
        var events = new AnimationEvent[eventCount];
        for (int i = 0; i < events.Length; i++)
        {
            Matrix4x4 transform = new(
                reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
                reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
                reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
                reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            int bone = reader.ReadInt32();
            int time = reader.ReadInt32();
            uint resource = reader.ReadUInt32();
            uint type = reader.ReadUInt32();
            events[i] = new(transform, bone, time, resource, type);
        }

        return new(name, unknownHeaderValue, unknownHeaderFloat, channels, duration, tableBits,
            bitCount, compressedWords, infoVector, flag1, infoVector4, flag2, flag3, events,
            checked((int)(stream.Length - stream.Position)));
    }

    private static int ReadCount(BinaryReader reader, int maximum, string label)
    {
        int value = reader.ReadInt32();
        if (value < 0 || value > maximum) throw new InvalidDataException($"Invalid {label} count {value}.");
        return value;
    }

    private static string ReadString(BinaryReader reader, int maximumBytes, string label)
    {
        var value = new List<byte>();
        for (int i = 0; i <= maximumBytes; i++)
        {
            if (reader.BaseStream.Position >= reader.BaseStream.Length)
                throw new InvalidDataException($"Truncated {label}.");
            byte next = reader.ReadByte();
            if (next == 0) return Encoding.ASCII.GetString(value.ToArray());
            if (i == maximumBytes) throw new InvalidDataException($"The {label} is too long.");
            value.Add(next);
        }
        throw new InvalidDataException($"Invalid {label}.");
    }

    private static void Skip(Stream stream, int byteCount, string label)
    {
        if (byteCount < 0 || byteCount > stream.Length - stream.Position)
            throw new InvalidDataException($"Truncated {label}.");
        stream.Position += byteCount;
    }
}
