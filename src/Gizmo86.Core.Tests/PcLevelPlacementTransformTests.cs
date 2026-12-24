using System.Buffers.Binary;
using System.Numerics;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Mods;
using static Gizmo86.Core.Tests.ArcBytes;

namespace Gizmo86.Core.Tests;

public sealed class PcLevelPlacementTransformTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("placement-transform-").FullName;
    const uint Id = 0xC0FFEE01;
    static readonly Vector3 Position = new(2, 3, 4);
    static readonly Vector3 Scale = new(1, 2, 3);
    static readonly Quaternion Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);

    public void Dispose() => Directory.Delete(root, true);
    string At(string name) => Path.Combine(root, name);

    [Fact]
    public void NativeEffectorTransformChangesOnlyProvenFields()
    {
        byte[] original = EffectorLevel();
        var before = Assert.Single(PcLevelPlacementReader.Read(original));
        Assert.Equal(Quaternion.Identity, before.Rotation);
        Assert.Equal(Vector3.One, before.Scale);
        var edited = PcLevelPlacementEditor.Transform(original, Id, rotation: Rotation, scale: Scale);
        var after = Assert.Single(PcLevelPlacementReader.Read(edited));
        Assert.Equal(Rotation, after.Rotation);
        Assert.Equal(Scale, after.Scale);
        Assert.Equal(Position, after.Position);
        Assert.Equal(original, EffectorLevel());
        Assert.Equal(original.AsSpan(0, before.RotationOffset).ToArray(), edited.AsSpan(0, before.RotationOffset).ToArray());
        Assert.Equal(original.AsSpan(before.RotationOffset + 16, before.ScaleOffset - before.RotationOffset - 16).ToArray(),
            edited.AsSpan(before.RotationOffset + 16, before.ScaleOffset - before.RotationOffset - 16).ToArray());
        Assert.Equal(original.AsSpan(before.ScaleOffset + 12).ToArray(), edited.AsSpan(before.ScaleOffset + 12).ToArray());
        edited[before.Offset + 48] ^= 1;
        Assert.Throws<InvalidDataException>(() => PcLevelPlacementEditor.Validate(original, edited));
    }

    [Fact]
    public void UnsupportedOrInvalidNativeTransformsAreRefused()
    {
        byte[] original = EffectorLevel();
        Assert.Throws<InvalidDataException>(() => PcLevelPlacementEditor.Transform(original, Id, rotation: default(Quaternion)));
        Assert.Throws<InvalidDataException>(() => PcLevelPlacementEditor.Transform(original, Id, rotation: new Quaternion(1, 1, 1, 1)));
        Assert.Throws<InvalidDataException>(() => PcLevelPlacementEditor.Transform(original, Id, scale: new Vector3(0, 1, 1)));
        Assert.Throws<InvalidDataException>(() => PcLevelPlacementEditor.Transform(original, Id, scale: new Vector3(1, -1, 1)));
        Assert.Throws<InvalidDataException>(() => PcLevelPlacementEditor.Transform(original, Id, scale: new Vector3(100001, 1, 1)));
        var idol = TreasureLevel();
        Assert.NotNull(Assert.Single(PcLevelPlacementReader.Read(idol)).Rotation);
        Assert.Throws<InvalidDataException>(() => PcLevelPlacementEditor.Transform(idol, Id, scale: Vector3.One));
        Assert.Equal(Rotation, Assert.Single(PcLevelPlacementReader.Read(
            PcLevelPlacementEditor.Transform(idol, Id, rotation: Rotation))).Rotation);
        var old = EffectorLevel();
        var placement = Assert.Single(PcLevelPlacementReader.Read(old));
        Array.Clear(old, placement.RotationOffset, 16);
        Assert.Null(Assert.Single(PcLevelPlacementReader.Read(old)).Rotation);
        Assert.Throws<InvalidDataException>(() => PcLevelPlacementEditor.Transform(old, Id, rotation: Rotation));
        Assert.Equal(Vector3.Zero, Assert.Single(PcLevelPlacementReader.Read(PcLevelPlacementEditor.Move(old, Id, Vector3.Zero))).Position);
    }

    [Fact]
    public void StructuredTransformsComposeAndPersistWithLegacyMove()
    {
        byte[] raw = EffectorLevel();
        byte[] archive = Concat(U32((uint)raw.Length + 4), raw, U32(1), U32(123), U32(4),
            U32((uint)raw.Length), AsciiZ("test"), I64(777));
        File.WriteAllBytes(At("levels.arc"), archive);
        using (var project = new CrocProject())
        {
            var transform = new LevelObjectMove(Id.ToString("X8"), Position.X, Position.Y, Position.Z)
            {
                Rotation = new(Rotation.X, Rotation.Y, Rotation.Z, Rotation.W),
                Scale = new(Scale.X, Scale.Y, Scale.Z)
            };
            project.SetLevelMoves("test", [transform]);
            project.SaveLevelProject(At("transform.croc"), root, "Transforms", "Local", "Test", false);
            project.SetLevelMoves("test", [new(Id.ToString("X8"), 9, 10, 11)]);
            project.SaveLevelProject(At("move.croc"), root, "Move", "Local", "Test", false);
        }
        using (var project = CrocProject.Open(At("transform.croc"), root))
        {
            var contribution = Assert.Single(project.Rows);
            project.Export(contribution, At("export.json"));
            Assert.Contains("rotation", File.ReadAllText(At("export.json")));
            string invalid = """[{"id":"C0FFEE01","x":2,"y":3,"z":4,"rotation":{"x":0,"y":0,"w":1}}]""";
            Assert.Throws<System.Text.Json.JsonException>(() => project.UpdateStructured(contribution.ContributionId!, invalid));
        }
        var merged = CrocArcDelta.ReadMergedEntry(At("levels.arc"), "test", [At("transform.croc"), At("move.croc")]);
        PcLevelPlacementEditor.Validate(raw, merged);
        var after = Assert.Single(PcLevelPlacementReader.Read(merged));
        Assert.Equal(new Vector3(9, 10, 11), after.Position);
        Assert.Equal(Rotation, after.Rotation);
        Assert.Equal(Scale, after.Scale);
        Assert.Equal(archive, File.ReadAllBytes(At("levels.arc")));
    }

    static byte[] EffectorLevel()
    {
        byte[] record = new byte[64];
        WriteTransform(record);
        for (int i = 52; i < 64; i += 4) BinaryPrimitives.WriteSingleLittleEndian(record.AsSpan(i), 1);
        return Level("EIEffector", 5, Concat(record, AsciiZ("Fixture")));
    }

    static byte[] TreasureLevel()
    {
        byte[] record = new byte[48];
        WriteTransform(record);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(32), 2171443135u);
        return Level("EITreasureIdol", 3, record);
    }

    static void WriteTransform(byte[] record)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(record, Id);
        BinaryPrimitives.WriteSingleLittleEndian(record.AsSpan(4), Position.X);
        BinaryPrimitives.WriteSingleLittleEndian(record.AsSpan(8), Position.Y);
        BinaryPrimitives.WriteSingleLittleEndian(record.AsSpan(12), Position.Z);
        BinaryPrimitives.WriteSingleLittleEndian(record.AsSpan(28), 1);
    }

    static byte[] Level(string type, ushort version, byte[] record)
    {
        byte[] v = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(v, version);
        return Concat(U32(1), AsciiZ(type), v, U32(1), U32((uint)record.Length), record, U32(0x900DBEEF));
    }
}
