using System.Numerics;
using System.Text;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Tests.Previews;

public sealed class AnimationClipReaderTests
{
    [Fact]
    public void ReadsClipEnvelopeAndRetainsCompressedWordsAndEvents()
    {
        byte[] bytes = ClipFixture();

        AnimationClip clip = AnimationClipReader.Read(bytes);
        AnimationClipSummary summary = AnimationClipReader.ReadSummary(bytes);

        Assert.Equal("HarryAnimIdle", clip.Name);
        Assert.Equal(81u, clip.UnknownHeaderValue);
        Assert.Equal(2, clip.BoneChannels.Count);
        Assert.Equal(new AnimationBoneChannels(-1, 0, -128), clip.BoneChannels[0]);
        Assert.Equal(3.75f, clip.DurationCandidateSeconds);
        Assert.Equal(5, clip.CompressedBitCount);
        Assert.Equal(new uint[] { 0xA5000005 }, clip.CompressedWords);
        Assert.Equal(Vector3.One, clip.InfoVector);
        Assert.Equal(new Vector4(1, 2, 3, 4), clip.InfoVector4);
        AnimationEvent animationEvent = Assert.Single(clip.Events);
        Assert.Equal(1.25f, animationEvent.Time);
        Assert.Equal(123u, animationEvent.ResourceId);
        Assert.Equal("HarryAnimIdle", summary.Name);
        Assert.Equal(2, summary.BoneChannelCount);
        Assert.Equal(1, summary.EventCount);
        Assert.Equal(2, summary.TrailingByteCount);
    }

    [Fact]
    public void RejectsBitCountsWhosePackedWordsAreMissing()
    {
        byte[] bytes = ClipFixture();
        BitConverter.GetBytes(1000).CopyTo(bytes, 58);

        Assert.ThrowsAny<IOException>(() => AnimationClipReader.Read(bytes));
    }

    [Fact]
    public void DecodesFloatTableChannelsAndPreservesAbsentChannels()
    {
        AnimationClip clip = ChannelClip(
            [new(1, 5, 8), new(0, 0, 0)],
            [99f, .1f, .2f, .3f, .4f, 1.1f, 1.2f, 1.3f, -2f, 3f, 4f],
            compressedBitCount: 8);

        AnimationClipChannelData decoded = AnimationClipChannelDecoder.Decode(clip);

        Assert.Equal(new Vector4(.1f, .2f, .3f, .4f), decoded.Bones[0].Rotation.StaticValue);
        Assert.Equal(new Vector3(1.1f, 1.2f, 1.3f), decoded.Bones[0].Scale.StaticValue);
        Assert.Equal(new Vector3(-2f, 3f, 4f), decoded.Bones[0].Translation.StaticValue);
        Assert.Equal(AnimationChannelStorage.Absent, decoded.Bones[1].Rotation.Storage);
        Assert.Null(decoded.Bones[1].Rotation.StaticValue);
        Assert.Equal(3, decoded.StaticChannelCount);
        Assert.Equal(0, decoded.CompressedChannelCount);
    }

    [Fact]
    public void DecodesSmallestThreeQuaternionTrackWithRuntimeKeyTimes()
    {
        const int offset = 1;
        const int header = offset + 35;
        const int stride = 2 + 3 + (3 * 4) + 1;
        var bits = new BitWriter(header + (2 * stride));
        bits.Write(offset, 2, 20);
        bits.Write(offset + 20, 2, 5);
        bits.Write(offset + 25, 3, 5);
        bits.Write(offset + 30, 4, 5);
        WriteQuaternionKey(bits, header, 2, 3, 4, 1, -3, 0, 0, 7, false);
        WriteQuaternionKey(bits, header + stride, 2, 3, 4, 2, 3, 2, -3, 4, true);
        AnimationClip clip = ChannelClip([new(-offset, 0, 0)], [], bits.BitCount, bits.Words);

        AnimationBoneChannelValues bone = Assert.Single(AnimationClipChannelDecoder.Decode(clip).Bones);
        var track = Assert.IsType<AnimationQuaternionTrack>(bone.Rotation.CompressedTrack);

        Assert.Equal(AnimationChannelStorage.CompressedBitstream, bone.Rotation.Storage);
        Assert.Equal(offset, track.BitOffset);
        Assert.Equal(2, track.KeyCount);
        Assert.Equal(2, track.TimeDeltaBitWidth);
        Assert.Equal(3, track.AuxiliaryValueBitWidth);
        Assert.Equal(4, track.ComponentBitWidth);
        Assert.Equal(stride, track.StrideBitCount);
        Assert.Equal(2, track.TotalTimeTicks);
        Assert.Equal(0, track.Keys[0].TimeTicks);
        Assert.Equal(-1f, track.Keys[0].AuxiliaryValue, 5);
        Assert.Equal(Quaternion.Identity, track.Keys[0].Rotation);
        Assert.Equal(2, track.Keys[1].TimeTicks);
        Assert.Equal(1f, track.Keys[1].AuxiliaryValue, 5);
        Assert.Equal(-MathF.Sqrt(20f) / 7f, track.Keys[1].Rotation.X, 5);
        Assert.Equal(2f / 7f, track.Keys[1].Rotation.Y, 5);
        Assert.Equal(-3f / 7f, track.Keys[1].Rotation.Z, 5);
        Assert.Equal(4f / 7f, track.Keys[1].Rotation.W, 5);
        Assert.Null(bone.Scale.CompressedTrack);
        Assert.Null(bone.Translation.CompressedTrack);
        Assert.Equal(1, AnimationClipChannelDecoder.Decode(clip).CompressedChannelCount);
    }

    [Fact]
    public void DecodesVectorTrackRangeScaleOffsetAndAuxiliaryValues()
    {
        const int offset = 3;
        const int header = offset + 35;
        const int body = header + (3 * 64);
        const int stride = 2 + 3 + (3 * 4);
        var bits = new BitWriter(body + (2 * stride));
        bits.Write(offset, 2, 20);
        bits.Write(offset + 20, 2, 5);
        bits.Write(offset + 25, 3, 5);
        bits.Write(offset + 30, 4, 5);
        float[] scales = [15f, 7.5f, 30f];
        float[] offsets = [-7.5f, 15f, 0f];
        for (int axis = 0; axis < 3; axis++)
        {
            bits.WriteFloat(header + (axis * 64), scales[axis]);
            bits.WriteFloat(header + (axis * 64) + 32, offsets[axis]);
        }
        WriteVectorKey(bits, body, 2, 3, 4, 1, -2, 0, -2, 1);
        WriteVectorKey(bits, body + stride, 2, 3, 4, 2, 1, 2, 3, -2);
        AnimationClip clip = ChannelClip([new(0, 0, -offset)], [], bits.BitCount, bits.Words);

        AnimationBoneChannelValues bone = Assert.Single(AnimationClipChannelDecoder.Decode(clip).Bones);
        var track = Assert.IsType<AnimationVectorTrack>(bone.Translation.CompressedTrack);

        Assert.Equal(offset, track.BitOffset);
        Assert.Equal(2, track.KeyCount);
        Assert.Equal(stride, track.StrideBitCount);
        Assert.Equal(2, track.TotalTimeTicks);
        Assert.Equal(new Vector3(1f, .5f, 2f), track.ComponentScales);
        Assert.Equal(new Vector3(-.5f, 1f, 0f), track.ComponentOffsets);
        Assert.Equal(0, track.Keys[0].TimeTicks);
        Assert.Equal(-2f / 3f, track.Keys[0].AuxiliaryValue, 5);
        Assert.Equal(new Vector3(-.5f, 0f, 2f), track.Keys[0].Value);
        Assert.Equal(2, track.Keys[1].TimeTicks);
        Assert.Equal(1f / 3f, track.Keys[1].AuxiliaryValue, 5);
        Assert.Equal(new Vector3(1.5f, 2.5f, -4f), track.Keys[1].Value);
        Assert.Null(bone.Rotation.CompressedTrack);
        Assert.Null(bone.Scale.CompressedTrack);
    }

    [Fact]
    public void RejectsCompressedTracksWhoseKeysExceedTheBitstream()
    {
        var bits = new BitWriter(36);
        bits.Write(1, 1, 20);
        bits.Write(21, 0, 5);
        bits.Write(26, 0, 5);
        bits.Write(31, 2, 5);
        AnimationClip clip = ChannelClip([new(-1, 0, 0)], [], bits.BitCount, bits.Words);

        Assert.Throws<InvalidDataException>(() => AnimationClipChannelDecoder.Decode(clip));
    }

    [Fact]
    public void RejectsFloatTableRangesOutsideTheTable()
    {
        AnimationClip clip = ChannelClip([new(2, 0, 0)], [0f, 1f, 2f, 3f], compressedBitCount: 0);

        Assert.Throws<InvalidDataException>(() => AnimationClipChannelDecoder.Decode(clip));
    }

    [Fact]
    public void RejectsCompressedOffsetsOutsideTheBitstream()
    {
        AnimationClip clip = ChannelClip([new(-9, 0, 0)], [], compressedBitCount: 8);

        Assert.Throws<InvalidDataException>(() => AnimationClipChannelDecoder.Decode(clip));
    }

    [Fact]
    public void RejectsNonFiniteFloatTableValues()
    {
        AnimationClip clip = ChannelClip([new(1, 0, 0)], [0f, float.NaN, 0f, 0f, 1f], compressedBitCount: 0);

        Assert.Throws<InvalidDataException>(() => AnimationClipChannelDecoder.Decode(clip));
    }

    private static void WriteQuaternionKey(BitWriter bits, int offset, int deltaWidth,
        int auxiliaryWidth, int componentWidth, int delta, int auxiliary,
        int x, int y, int z, bool negativeFirst)
    {
        bits.Write(offset, (uint)delta, deltaWidth);
        bits.WriteSigned(offset + deltaWidth, auxiliary, auxiliaryWidth);
        int components = offset + deltaWidth + auxiliaryWidth;
        bits.WriteSigned(components, x, componentWidth);
        bits.WriteSigned(components + componentWidth, y, componentWidth);
        bits.WriteSigned(components + (2 * componentWidth), z, componentWidth);
        bits.Write(components + (3 * componentWidth), negativeFirst ? 1u : 0u, 1);
    }

    private static void WriteVectorKey(BitWriter bits, int offset, int deltaWidth,
        int auxiliaryWidth, int componentWidth, int delta, int auxiliary,
        int x, int y, int z)
    {
        bits.Write(offset, (uint)delta, deltaWidth);
        bits.WriteSigned(offset + deltaWidth, auxiliary, auxiliaryWidth);
        int components = offset + deltaWidth + auxiliaryWidth;
        bits.WriteSigned(components, x, componentWidth);
        bits.WriteSigned(components + componentWidth, y, componentWidth);
        bits.WriteSigned(components + (2 * componentWidth), z, componentWidth);
    }

    private static AnimationClip ChannelClip(IReadOnlyList<AnimationBoneChannels> channels,
        IReadOnlyList<float> table, int compressedBitCount,
        IReadOnlyList<uint>? compressedWords = null) => new(
            "channel-fixture", 0, 0, channels, 0,
            table.Select(BitConverter.SingleToUInt32Bits).ToArray(), compressedBitCount,
            compressedWords ?? new uint[(compressedBitCount + 31) / 32], Vector3.Zero,
            false, Vector4.Zero, false, false, [], 0);

    private static byte[] ClipFixture()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes("HarryAnimIdle"));
        writer.Write((byte)0);
        writer.Write(81u);
        writer.Write(0f);
        writer.Write(2);
        writer.Write(-1); writer.Write(0); writer.Write(-128);
        writer.Write(15); writer.Write(0); writer.Write(0);
        writer.Write(3.75f);
        writer.Write(0); // table count
        writer.Write(5); // packed bit count
        writer.Write(0xA5000005u);
        writer.Write(1f); writer.Write(1f); writer.Write(1f);
        writer.Write(true);
        writer.Write(1f); writer.Write(2f); writer.Write(3f); writer.Write(4f);
        writer.Write(false); writer.Write(true);
        writer.Write(1);
        for (int i = 0; i < 16; i++) writer.Write(i == 0 || i == 5 || i == 10 || i == 15 ? 1f : 0f);
        writer.Write(3);
        writer.Write(1.25f);
        writer.Write(123u);
        writer.Write(0u);
        writer.Write(new byte[] { 0xDE, 0xAD });
        return stream.ToArray();
    }

    private sealed class BitWriter
    {
        private readonly int _bitCount;
        public uint[] Words { get; }
        public int BitCount => _bitCount;

        public BitWriter(int bitCount)
        {
            _bitCount = bitCount;
            Words = new uint[(bitCount + 31) / 32];
        }

        public void WriteFloat(int offset, float value) =>
            Write(offset, BitConverter.SingleToUInt32Bits(value), 32);

        public void WriteSigned(int offset, int value, int width)
        {
            uint raw = unchecked((uint)value);
            if (width < 32)
                raw &= (1u << width) - 1;
            Write(offset, raw, width);
        }

        public void Write(int offset, uint value, int width)
        {
            if (offset < 0 || width is < 0 or > 32 || offset > _bitCount - width)
                throw new ArgumentOutOfRangeException(nameof(offset));

            for (int bit = 0; bit < width; bit++)
            {
                if (((value >> bit) & 1) == 0)
                    continue;
                int absoluteBit = offset + bit;
                Words[absoluteBit >> 5] |= 1u << (absoluteBit & 31);
            }
        }
    }
}
