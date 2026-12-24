using System.Buffers.Binary;
using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Tests.Previews;

public sealed class RosterRuntimeRetargetAliasTests
{
    [Theory]
    [InlineData("chief", 0xEA2B4CFCu, 0xEA2B4CFCu)]
    [InlineData("bernard", 0x8874E1AEu, 0xA011CEFCu)]
    [InlineData("LeechModel", 0xE27FA508u, 0xE27FA508u)]
    [InlineData("bushninja", 0x8A0B3E7Au, 0x8A0B3E7Au)]
    [InlineData("Shaman", 0x4D0ADF40u, 0x70B7FB6Au)]
    [InlineData("SpinjaModel", 0xBF755D88u, 0xBF755D88u)]
    public void CopiedRosterRigAddsOnlyVerifiedAnatomicalLinks(string rigName, uint modelKey, uint rigKey)
    {
        string directory = FixtureDirectory();
        CharacterRig source = ReadRig(directory, 0x780BF795);
        CharacterRig target = ReadRig(directory, rigKey);
        Assert.Equal(rigName, target.Name);
        ModelSurface sourceModel = ReadModel(directory, 0xC9252A08);
        ModelSurface targetModel = ReadModel(directory, modelKey);
        float offset = AnimationRuntimeRetargetPacketBuilder.CalculateGroundContactOffsetZ(
            sourceModel, source, targetModel, target);
        byte[] Build(uint key) => AnimationRuntimeRetargetPacketBuilder.BuildForNativeRenderRig(
            modelKey, source, target, groundContactOffsetZ: offset,
            sourceContactModel: sourceModel, targetContactModel: targetModel,
            targetRigResourceKey: key, sourceFaceBoneIndex: 38);
        byte[] packet = Build(rigKey);
        byte[] baseline = Build(rigKey ^ 1); // Deliberately unrecognized rig identity.
        Dictionary<int, (int Source, float Scale)> links = ReadLinks(packet);
        Dictionary<int, (int Source, float Scale)> original = ReadLinks(baseline);

        // Exact target/source indices measured from the copied rig records, including
        // left/right distinctions and facial channels only where their names agree.
        (int Target, int Source)[] expected = rigName switch
        {
            "chief" => [(8, 8), (13, 13), (17, 39), (24, 45), (25, 49), (26, 46), (27, 50),
                (29, 43), (30, 44), (31, 48), (32, 52), (33, 54), (40, 27), (43, 30),
                (46, 33), (53, 61), (56, 64), (59, 67)],
            "bernard" => [(8, 8), (13, 13), (17, 39), (19, 46), (20, 50), (21, 45),
                (22, 49), (23, 40), (26, 43), (27, 44), (30, 54), (37, 27), (40, 30),
                (43, 33), (50, 61), (53, 64), (56, 67)],
            "LeechModel" => [(26, 30), (29, 33), (59, 64), (62, 67)],
            "bushninja" => [(7, 8), (12, 13), (21, 27), (24, 30), (27, 33),
                (30, 39), (59, 61), (62, 64), (65, 67)],
            "Shaman" => [(7, 8), (12, 13), (21, 27), (24, 30), (27, 33),
                (30, 39), (38, 61), (41, 64), (44, 67)],
            "SpinjaModel" => [(7, 8), (12, 13), (21, 27), (24, 30), (27, 33),
                (32, 39), (42, 61), (45, 64), (48, 67)],
            _ => throw new InvalidOperationException()
        };
        Assert.Equal(expected.Length, links.Count - original.Count);
        foreach (var (index, link) in original)
            Assert.Equal(link, links[index]);
        Assert.Equal(links.Count, links.Values.Select(link => link.Source).Distinct().Count());
        Assert.Equal((ushort)9, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)));
        Assert.Equal(rigKey, BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(packet.Length - 6)));
        Assert.Equal((ushort)38, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(packet.Length - 2)));
        int targetMetadata = AnimationRuntimeRetargetPacketBuilder.HeaderBytes +
            links.Count * AnimationRuntimeRetargetPacketBuilder.EntryBytes +
            source.Bones.Count * AnimationRuntimeRetargetPacketBuilder.NativeRigBoneBytes;
        foreach (var (targetIndex, sourceIndex) in expected)
        {
            Assert.False(original.ContainsKey(targetIndex));
            Assert.Equal(sourceIndex, links[targetIndex].Source);
            Assert.InRange(links[targetIndex].Scale, 0.000001f, 10f);
            int metadata = targetMetadata + targetIndex * AnimationRuntimeRetargetPacketBuilder.NativeRigBoneBytes;
            Assert.Equal(target.Bones[targetIndex].ParentIndex,
                BinaryPrimitives.ReadInt16LittleEndian(packet.AsSpan(metadata)));
            Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneDirectChannelFlag,
                BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(metadata + 2)));
            Assert.Equal(target.Bones[targetIndex].RestPosition.X,
                BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(metadata + 4)));
            Assert.Equal(target.Bones[targetIndex].RestPosition.Y,
                BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(metadata + 8)));
            Assert.Equal(target.Bones[targetIndex].RestPosition.Z,
                BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(metadata + 12)));
        }
        if (rigName == "bushninja")
            Assert.Equal(71, links[66].Source); // Original right-hand hold, not Harry's hand.
    }

    [Fact]
    public void CopiedChiefAliasesRejectWrongIdentityAndMismatchedParent()
    {
        string directory = FixtureDirectory();
        CharacterRig source = ReadRig(directory, 0x780BF795);
        CharacterRig target = ReadRig(directory, 0xEA2B4CFC);
        Dictionary<int, (int Source, float Scale)> Build(CharacterRig from, CharacterRig to, uint modelKey) =>
            ReadLinks(AnimationRuntimeRetargetPacketBuilder.BuildForNativeRenderRig(
                modelKey, from, to, targetRigResourceKey: 0xEA2B4CFC));
        var verified = Build(source, target, 0xEA2B4CFC);
        Assert.Equal(8, verified[8].Source);
        Assert.Equal(45, verified[24].Source);
        Assert.False(Build(source with { Name = "nichole_AS_HARRY" }, target, 0xEA2B4CFC).ContainsKey(8));
        Assert.False(Build(source, target with { Name = "Other" }, 0xEA2B4CFC).ContainsKey(8));
        Assert.False(Build(source, target, 0x8874E1AE).ContainsKey(8));

        CharacterBone[] changed = target.Bones.ToArray();
        changed[8] = changed[8] with { ParentIndex = 12 }; // Left endpoint attached to the right toe.
        changed[24] = changed[24] with { ParentIndex = 3 }; // Eye attached to the spine.
        var invalidHierarchy = Build(source, target with { Bones = changed }, 0xEA2B4CFC);
        Assert.False(invalidHierarchy.ContainsKey(8));
        Assert.False(invalidHierarchy.ContainsKey(24));
        Assert.Equal(13, invalidHierarchy[13].Source);
        Assert.Equal(49, invalidHierarchy[25].Source);

        changed = target.Bones.ToArray();
        changed[21] = changed[21] with { Name = "Dummy04" }; // Existing exact name takes precedence.
        var directName = Build(source, target with { Bones = changed }, 0xEA2B4CFC);
        Assert.False(directName.ContainsKey(8));
        Assert.Equal(8, directName[21].Source);
    }

    private static Dictionary<int, (int Source, float Scale)> ReadLinks(byte[] packet)
    {
        int count = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16));
        var links = new Dictionary<int, (int Source, float Scale)>();
        for (int index = 0; index < count; index++)
        {
            int offset = AnimationRuntimeRetargetPacketBuilder.HeaderBytes +
                index * AnimationRuntimeRetargetPacketBuilder.EntryBytes;
            links.Add(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset + 2)),
                (BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset)),
                    BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(offset + 4))));
        }
        return links;
    }

    private static string FixtureDirectory()
    {
        string? directory = Environment.GetEnvironmentVariable("GIZMO86_ROSTER_RETARGET_FIXTURE");
        if (directory is null)
            Assert.Skip("Supply the RC157 copied PC data directory containing characte.arc and models.arc.");
        using FileStream rigArchive = File.OpenRead(Path.Combine(directory, "characte.arc"));
        Assert.Equal("222E745EB4603B28BE3EAEB5A7BA228DF69EDD89A0448906ADAE13AB7DC4E669",
            Convert.ToHexString(SHA256.HashData(rigArchive)));
        return directory;
    }

    private static CharacterRig ReadRig(string directory, uint key) =>
        CharacterRigReader.Read(ReadEntry(Path.Combine(directory, "characte.arc"), key));

    private static ModelSurface ReadModel(string directory, uint key) =>
        ModelSurfaceReader.Read(ReadEntry(Path.Combine(directory, "models.arc"), key));

    private static byte[] ReadEntry(string path, uint key)
    {
        using FileStream file = File.OpenRead(path);
        var reader = new ArcArchiveReader(file);
        ArcEntry entry = Assert.Single(reader.Read().Entries, item => item.StoredCrc == key);
        using Stream payload = reader.OpenEntry(entry);
        using var bytes = new MemoryStream();
        payload.CopyTo(bytes);
        return bytes.ToArray();
    }
}
