using System.Numerics;

namespace Gizmo86.Core.Models;

public enum AnimationChannelStorage
{
    Absent,
    FloatTable,
    CompressedBitstream
}

public sealed record AnimationChannelValue<T>(
    AnimationChannelStorage Storage,
    int Reference,
    int? CompressedBitOffset,
    T? StaticValue,
    AnimationCompressedTrack? CompressedTrack = null) where T : struct;

public abstract record AnimationCompressedTrack(
    int BitOffset,
    int KeyCount,
    int TimeDeltaBitWidth,
    int AuxiliaryValueBitWidth,
    int ComponentBitWidth,
    int StrideBitCount,
    long TotalTimeTicks);

public sealed record AnimationQuaternionKey(long TimeTicks, float AuxiliaryValue, Quaternion Rotation);

public sealed record AnimationQuaternionTrack : AnimationCompressedTrack
{
    public IReadOnlyList<AnimationQuaternionKey> Keys { get; }

    public AnimationQuaternionTrack(int bitOffset, int keyCount, int timeDeltaBitWidth,
        int auxiliaryValueBitWidth, int componentBitWidth, int strideBitCount,
        long totalTimeTicks, IReadOnlyList<AnimationQuaternionKey> keys)
        : base(bitOffset, keyCount, timeDeltaBitWidth, auxiliaryValueBitWidth,
            componentBitWidth, strideBitCount, totalTimeTicks) => Keys = keys;
}

public sealed record AnimationVectorKey(long TimeTicks, float AuxiliaryValue, Vector3 Value);

public sealed record AnimationVectorTrack : AnimationCompressedTrack
{
    public Vector3 ComponentScales { get; }
    public Vector3 ComponentOffsets { get; }
    public IReadOnlyList<AnimationVectorKey> Keys { get; }

    public AnimationVectorTrack(int bitOffset, int keyCount, int timeDeltaBitWidth,
        int auxiliaryValueBitWidth, int componentBitWidth, int strideBitCount,
        long totalTimeTicks, Vector3 componentScales, Vector3 componentOffsets,
        IReadOnlyList<AnimationVectorKey> keys)
        : base(bitOffset, keyCount, timeDeltaBitWidth, auxiliaryValueBitWidth,
            componentBitWidth, strideBitCount, totalTimeTicks)
    {
        ComponentScales = componentScales;
        ComponentOffsets = componentOffsets;
        Keys = keys;
    }
}

public sealed record AnimationBoneChannelValues(
    AnimationChannelValue<Vector4> Rotation,
    AnimationChannelValue<Vector3> Scale,
    AnimationChannelValue<Vector3> Translation);

public sealed record AnimationClipChannelData(IReadOnlyList<AnimationBoneChannelValues> Bones)
{
    public int StaticChannelCount => Bones.Sum(bone =>
        Count(bone.Rotation) + Count(bone.Scale) + Count(bone.Translation));

    public int CompressedChannelCount => Bones.Sum(bone =>
        CountCompressed(bone.Rotation) + CountCompressed(bone.Scale) + CountCompressed(bone.Translation));

    private static int Count<T>(AnimationChannelValue<T> value) where T : struct =>
        value.Storage == AnimationChannelStorage.FloatTable ? 1 : 0;

    private static int CountCompressed<T>(AnimationChannelValue<T> value) where T : struct =>
        value.Storage == AnimationChannelStorage.CompressedBitstream ? 1 : 0;
}

/// <summary>
/// Decodes PC ERAnimation channel tracks. Negative references point to a per-track header in the
/// LSB-first compressed word stream. The first channel stores quaternion keys with the first
/// component reconstructed and the remaining three components packed; the second and third
/// channels store quantized Vector3 keys.
/// </summary>
public static class AnimationClipChannelDecoder
{
    private const int MaximumTrackKeys = 1_000_000;
    private const int ChannelHeaderBitCount = 35;
    private const int VectorRangeHeaderBitCount = 3 * 2 * sizeof(uint) * 8;

    public static AnimationClipChannelData Decode(AnimationClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        var reader = new AnimationBitReader(clip);
        var bones = new AnimationBoneChannelValues[clip.BoneChannels.Count];
        for (int i = 0; i < bones.Length; i++)
        {
            AnimationBoneChannels channels = clip.BoneChannels[i];
            bones[i] = new(
                DecodeValue(clip, channels.First, 4,
                    values => new Vector4(values[0], values[1], values[2], values[3]),
                    offset => DecodeQuaternionTrack(reader, clip, offset)),
                DecodeValue(clip, channels.Second, 3,
                    values => new Vector3(values[0], values[1], values[2]),
                    offset => DecodeVectorTrack(reader, clip, offset)),
                DecodeValue(clip, channels.Third, 3,
                    values => new Vector3(values[0], values[1], values[2]),
                    offset => DecodeVectorTrack(reader, clip, offset)));
        }

        return new(bones);
    }

    private static AnimationChannelValue<T> DecodeValue<T>(AnimationClip clip, int reference, int width,
        Func<float[], T> createValue, Func<int, AnimationCompressedTrack> decodeTrack) where T : struct
    {
        if (reference == 0)
            return new(AnimationChannelStorage.Absent, reference, null, null);

        if (reference < 0)
        {
            long offset = -(long)reference;
            if (offset >= clip.CompressedBitCount)
                throw new InvalidDataException(
                    $"Compressed channel offset {offset} is outside the {clip.CompressedBitCount}-bit stream in '{clip.Name}'.");
            AnimationCompressedTrack track = decodeTrack(checked((int)offset));
            return new(AnimationChannelStorage.CompressedBitstream, reference, (int)offset, null, track);
        }

        int start = reference;
        if (start > clip.FloatTableBits.Count - width)
            throw new InvalidDataException(
                $"Float-table channel range [{start}, {start + width}) is outside the {clip.FloatTableBits.Count}-value table in '{clip.Name}'.");

        var values = new float[width];
        for (int i = 0; i < width; i++)
        {
            values[i] = BitConverter.UInt32BitsToSingle(clip.FloatTableBits[start + i]);
            if (!float.IsFinite(values[i]))
                throw new InvalidDataException(
                    $"Float-table channel value {start + i} is not finite in '{clip.Name}'.");
        }

        return new(AnimationChannelStorage.FloatTable, reference, null, createValue(values));
    }

    private static AnimationQuaternionTrack DecodeQuaternionTrack(AnimationBitReader reader,
        AnimationClip clip, int bitOffset)
    {
        long cursor = bitOffset;
        int keyCount = ReadKeyCount(reader, clip, ref cursor);
        int timeDeltaWidth = ReadWidth(reader, ref cursor);
        int auxiliaryWidth = ReadWidth(reader, ref cursor);
        int componentWidth = ReadWidth(reader, ref cursor);
        if (componentWidth == 0)
            componentWidth = 32;

        float auxiliaryScale = SignedScale(auxiliaryWidth, clip, bitOffset, "quaternion auxiliary");
        float componentScale = SignedScale(componentWidth, clip, bitOffset, "quaternion component");
        int stride = checked(timeDeltaWidth + auxiliaryWidth + (3 * componentWidth) + 1);
        long bodyOffset = cursor;
        ValidateTrackRange(reader, clip, bitOffset, bodyOffset, keyCount, stride);

        var keys = new AnimationQuaternionKey[keyCount];
        long totalTime = 0;
        for (int i = 0; i < keys.Length; i++)
        {
            long keyOffset = checked(bodyOffset + ((long)i * stride));
            uint delta = reader.ReadUnsigned(keyOffset, timeDeltaWidth);
            // The runtime anchors key zero at tick zero; its stored delta is a sentinel
            // used by the fast final-key path, not an offset for the first key.
            if (i > 0)
                totalTime = checked(totalTime + delta);
            keyOffset += timeDeltaWidth;

            int auxiliary = reader.ReadSigned(keyOffset, auxiliaryWidth);
            keyOffset += auxiliaryWidth;
            float auxiliaryValue = auxiliary * auxiliaryScale;

            float y = reader.ReadSigned(keyOffset, componentWidth) * componentScale;
            keyOffset += componentWidth;
            float z = reader.ReadSigned(keyOffset, componentWidth) * componentScale;
            keyOffset += componentWidth;
            float w = reader.ReadSigned(keyOffset, componentWidth) * componentScale;
            keyOffset += componentWidth;
            uint negativeFirstComponent = reader.ReadUnsigned(keyOffset, 1);

            // The packed fields are y/z/w; the signed first component x is reconstructed.
            // The stream's first component maps to Quaternion.X, not Quaternion.W.
            float xSquared = 1f - ((y * y) + (z * z) + (w * w));
            float x = MathF.Sqrt(MathF.Max(0f, xSquared));
            if (negativeFirstComponent != 0)
                x = -x;

            var rotation = new Quaternion(x, y, z, w);
            if (!IsFinite(new Vector4(rotation.X, rotation.Y, rotation.Z, rotation.W)) ||
                !float.IsFinite(auxiliaryValue))
                throw new InvalidDataException(
                    $"Decoded quaternion key {i} is not finite in '{clip.Name}' at bit {bitOffset}.");
            keys[i] = new(totalTime, auxiliaryValue, rotation);
        }

        return new AnimationQuaternionTrack(bitOffset, keyCount, timeDeltaWidth,
            auxiliaryWidth, componentWidth, stride, totalTime, keys);
    }

    private static AnimationVectorTrack DecodeVectorTrack(AnimationBitReader reader,
        AnimationClip clip, int bitOffset)
    {
        long cursor = bitOffset;
        int keyCount = ReadKeyCount(reader, clip, ref cursor);
        int timeDeltaWidth = ReadWidth(reader, ref cursor);
        int auxiliaryWidth = ReadWidth(reader, ref cursor);
        int componentWidth = ReadWidth(reader, ref cursor);
        if (componentWidth == 0)
            componentWidth = 32;

        float auxiliaryScale = SignedScale(auxiliaryWidth, clip, bitOffset, "vector auxiliary");
        float componentScaleFactor = UnsignedScale(componentWidth);
        var scales = new float[3];
        var offsets = new float[3];
        for (int axis = 0; axis < 3; axis++)
        {
            long axisHeader = cursor + (axis * 64L);
            float rawScale = BitConverter.UInt32BitsToSingle(reader.ReadUnsigned(axisHeader, 32));
            float rawOffset = BitConverter.UInt32BitsToSingle(reader.ReadUnsigned(axisHeader + 32, 32));
            scales[axis] = rawScale * componentScaleFactor;
            offsets[axis] = rawOffset * componentScaleFactor;
            if (!float.IsFinite(scales[axis]) || !float.IsFinite(offsets[axis]))
                throw new InvalidDataException(
                    $"Vector range metadata is not finite in '{clip.Name}' at bit {bitOffset}.");
        }

        cursor = checked(cursor + VectorRangeHeaderBitCount);
        int stride = checked(timeDeltaWidth + auxiliaryWidth + (3 * componentWidth));
        long bodyOffset = cursor;
        ValidateTrackRange(reader, clip, bitOffset, bodyOffset, keyCount, stride);

        var keys = new AnimationVectorKey[keyCount];
        long totalTime = 0;
        for (int i = 0; i < keys.Length; i++)
        {
            long keyOffset = checked(bodyOffset + ((long)i * stride));
            uint delta = reader.ReadUnsigned(keyOffset, timeDeltaWidth);
            if (i > 0)
                totalTime = checked(totalTime + delta);
            keyOffset += timeDeltaWidth;

            int auxiliary = reader.ReadSigned(keyOffset, auxiliaryWidth);
            keyOffset += auxiliaryWidth;
            float auxiliaryValue = auxiliary * auxiliaryScale;

            float x = (reader.ReadSigned(keyOffset, componentWidth) * scales[0]) + offsets[0];
            keyOffset += componentWidth;
            float y = (reader.ReadSigned(keyOffset, componentWidth) * scales[1]) + offsets[1];
            keyOffset += componentWidth;
            float z = (reader.ReadSigned(keyOffset, componentWidth) * scales[2]) + offsets[2];
            var value = new Vector3(x, y, z);
            if (!IsFinite(value) || !float.IsFinite(auxiliaryValue))
                throw new InvalidDataException(
                    $"Decoded vector key {i} is not finite in '{clip.Name}' at bit {bitOffset}.");
            keys[i] = new(totalTime, auxiliaryValue, value);
        }

        return new AnimationVectorTrack(bitOffset, keyCount, timeDeltaWidth,
            auxiliaryWidth, componentWidth, stride, totalTime,
            new Vector3(scales[0], scales[1], scales[2]),
            new Vector3(offsets[0], offsets[1], offsets[2]), keys);
    }

    private static int ReadKeyCount(AnimationBitReader reader, AnimationClip clip, ref long cursor)
    {
        int keyCount = checked((int)reader.ReadUnsigned(cursor, 20));
        cursor += 20;
        if (keyCount is <= 0 or > MaximumTrackKeys)
            throw new InvalidDataException(
                $"Invalid compressed key count {keyCount} in '{clip.Name}' at bit {cursor - 20}.");
        return keyCount;
    }

    private static int ReadWidth(AnimationBitReader reader, ref long cursor)
    {
        int width = checked((int)reader.ReadUnsigned(cursor, 5));
        cursor += 5;
        return width;
    }

    private static void ValidateTrackRange(AnimationBitReader reader, AnimationClip clip,
        int bitOffset, long bodyOffset, int keyCount, int stride)
    {
        long end = checked(bodyOffset + ((long)keyCount * stride));
        if (end > reader.BitCount)
            throw new InvalidDataException(
                $"Compressed track at bit {bitOffset} in '{clip.Name}' ends at bit {end}, beyond the {reader.BitCount}-bit stream.");
    }

    private static float SignedScale(int width, AnimationClip clip, int bitOffset, string label)
    {
        if (width == 0)
            return 0f;
        if (width == 1)
            throw new InvalidDataException(
                $"Invalid {label} width 1 in '{clip.Name}' at bit {bitOffset}.");

        long maximum = (1L << (width - 1)) - 1;
        return (float)(1d / maximum);
    }

    private static float UnsignedScale(int width)
    {
        long maximum = width == 32 ? uint.MaxValue : (1L << width) - 1;
        return (float)(1d / maximum);
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static bool IsFinite(Vector4 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) &&
        float.IsFinite(value.Z) && float.IsFinite(value.W);

    private sealed class AnimationBitReader
    {
        private readonly IReadOnlyList<uint> _words;
        private readonly int _bitCount;

        public int BitCount => _bitCount;

        public AnimationBitReader(AnimationClip clip)
        {
            if (clip.CompressedBitCount < 0)
                throw new InvalidDataException($"Invalid compressed bit count in '{clip.Name}'.");
            long requiredWords = ((long)clip.CompressedBitCount + 31) / 32;
            if (requiredWords > clip.CompressedWords.Count)
                throw new InvalidDataException(
                    $"Compressed words are truncated in '{clip.Name}': {clip.CompressedBitCount} bits require {requiredWords} words, found {clip.CompressedWords.Count}.");
            _words = clip.CompressedWords;
            _bitCount = clip.CompressedBitCount;
        }

        public uint ReadUnsigned(long bitOffset, int width)
        {
            if (width is < 0 or > 32 || bitOffset < 0 || bitOffset > (long)_bitCount - width)
                throw new InvalidDataException(
                    $"Compressed bit range [{bitOffset}, {bitOffset + width}) is outside the {_bitCount}-bit stream.");
            if (width == 0)
                return 0;

            int wordIndex = checked((int)(bitOffset >> 5));
            int bitInWord = (int)(bitOffset & 31);
            ulong value = _words[wordIndex] >> bitInWord;
            if (bitInWord + width > 32)
                value |= (ulong)_words[wordIndex + 1] << (32 - bitInWord);
            uint mask = width == 32 ? uint.MaxValue : (1u << width) - 1;
            return (uint)value & mask;
        }

        public int ReadSigned(long bitOffset, int width)
        {
            if (width == 0)
                return 0;
            uint value = ReadUnsigned(bitOffset, width);
            if (width == 32)
                return unchecked((int)value);
            uint sign = 1u << (width - 1);
            return (int)(value ^ sign) - (int)sign;
        }
    }
}
