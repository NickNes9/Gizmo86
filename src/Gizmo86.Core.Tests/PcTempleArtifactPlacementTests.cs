using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Tests;

public sealed class PcTempleArtifactPlacementTests
{
    [Theory]
    [InlineData(0x1EB77F70u, "artifact01")]
    [InlineData(0x87BE2ECAu, "artifact02")]
    [InlineData(0xF0B91E5Cu, "artifact03")]
    [InlineData(0x6EDD8BFFu, "artifact04")]
    public void ReadsKnownArtifactModelsAtTheirPlacedCoordinates(uint modelCrc, string name)
    {
        IReadOnlyList<PcLevelPlacement> placements = PcLevelPlacementReader.Read(BuildTreasureIdolLevel(modelCrc));

        PcLevelPlacement artifact = Assert.Single(placements);
        Assert.Equal(PcPlacementKind.Artifact, artifact.Kind);
        Assert.Equal($"Temple artifact · {name}", artifact.Name);
        Assert.Equal(new Vector3(12.5f, -8.25f, 3.75f), artifact.Position);
        Assert.Equal(0xA1B2C3D4u, artifact.Id);
    }

    [Fact]
    public void DoesNotClassifyAnUnknownTreasureModelAsAnArtifact()
    {
        IReadOnlyList<PcLevelPlacement> placements = PcLevelPlacementReader.Read(BuildTreasureIdolLevel(0x12345678));

        Assert.Empty(placements);
    }

    [Fact]
    public void MovePreservesObjectIdentityAndRejectsNonPositionChanges()
    {
        var original = BuildTreasureIdolLevel(0x1EB77F70);
        var placement = Assert.Single(PcLevelPlacementReader.Read(original));
        var moved = PcLevelPlacementEditor.Move(original, placement.Id, new Vector3(14, -6, 3));
        var after = Assert.Single(PcLevelPlacementReader.Read(moved));
        Assert.Equal(new Vector3(14, -6, 3), after.Position);
        Assert.Equal(placement.Id, after.Id);
        Assert.Equal(placement.PositionOffset, after.PositionOffset);
        Assert.Throws<InvalidDataException>(() => PcLevelPlacementEditor.Move(original, placement.Id, new Vector3(float.NaN, 0, 0)));
        Assert.Throws<InvalidDataException>(() => PcLevelPlacementEditor.Move(original, 1, Vector3.Zero));
        moved[placement.Offset + 47] ^= 1;
        Assert.Throws<InvalidDataException>(() => PcLevelPlacementEditor.Validate(original, moved));
    }

    static byte[] BuildTreasureIdolLevel(uint modelCrc)
    {
        byte[] type = Encoding.ASCII.GetBytes("EITreasureIdol\0");
        const int groupHeaderSize = 10;
        const int recordSize = 48;
        byte[] bytes = new byte[4 + type.Length + groupHeaderSize + recordSize + 4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 1);
        type.CopyTo(bytes, 4);
        int header = 4 + type.Length;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(header), 3);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(header + 2), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(header + 6), recordSize);
        int record = header + groupHeaderSize;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(record), 0xA1B2C3D4);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(record + 4), BitConverter.SingleToInt32Bits(12.5f));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(record + 8), BitConverter.SingleToInt32Bits(-8.25f));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(record + 12), BitConverter.SingleToInt32Bits(3.75f));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(record + 32), modelCrc);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(bytes.Length - 4), 0x900DBEEF);
        return bytes;
    }
}
