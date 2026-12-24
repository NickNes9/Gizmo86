using System.Numerics;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Tests;

public sealed class ModelPositionEditorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PatchesOnlyPositionComponents(bool fixedPoint)
    {
        byte[] source = Fixture(fixedPoint);
        var blocks = ModelPositionEditor.Read(source);
        Assert.Single(blocks);
        Assert.Equal(new Vector3(1, 2, 3), blocks[0].Positions[0]);
        Assert.Equal(source, ModelPositionEditor.Patch(source, blocks));
        blocks[0].Positions[0] = new Vector3(4, -2, 0.5f);
        byte[] result = ModelPositionEditor.Patch(source, blocks);
        Assert.Equal(new Vector3(4, -2, 0.5f), ModelPositionEditor.Read(result)[0].Positions[0]);
        int position = PositionOffset(fixedPoint);
        int size = fixedPoint ? 6 : 12;
        Assert.Equal(source[..position], result[..position]);
        Assert.Equal(source[(position + size)..], result[(position + size)..]);
        Assert.Equal(Fixture(fixedPoint), source);
    }

    [Fact]
    public void RejectsInvalidEditsAndTruncation()
    {
        byte[] source = Fixture(true);
        var blocks = ModelPositionEditor.Read(source);
        blocks[0].Positions[0] = new Vector3(8, 0, 0);
        Assert.Throws<InvalidDataException>(() => ModelPositionEditor.Patch(source, blocks));
        blocks[0].Positions[0] = new Vector3(float.NaN, 0, 0);
        Assert.Throws<InvalidDataException>(() => ModelPositionEditor.Patch(source, blocks));
        Assert.Throws<InvalidDataException>(() => ModelPositionEditor.Patch(source, []));
        Assert.Throws<InvalidDataException>(() => ModelPositionEditor.Read(source[..^22]));
    }

    private static int PositionOffset(bool fixedPoint) => 6 + 2 + 1 + 4 + 4 + 8 + 12 + 4 + 1 + 4;

    private static byte[] Fixture(bool fixedPoint)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(new byte[6]);
        w.Write((byte)'x'); w.Write((byte)0); w.Write((byte)0);
        w.Write(1f); w.Write(1);
        w.Write(123); w.Write(1);
        w.Write(99u); w.Write((uint)(2 | 4 | 8 | (fixedPoint ? 16 : 0))); w.Write(1u);
        w.Write((byte)1); w.Write((ushort)9); w.Write((byte)77);
        w.Write((byte)0); w.Write(1);
        if (fixedPoint)
        {
            w.Write((short)4096); w.Write((short)8192); w.Write((short)12288); w.Write((short)123);
            w.Write((short)1); w.Write((short)2);
        }
        else
        {
            w.Write(1f); w.Write(2f); w.Write(3f); w.Write(123f);
            w.Write(0.5f); w.Write(0.25f);
        }
        w.Write(0x12345678); w.Write(0x23456789);
        w.Write((byte)6);
        w.Write(new byte[16]);
        return stream.ToArray();
    }
}
