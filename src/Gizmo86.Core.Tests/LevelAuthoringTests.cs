using System.Numerics;
using System.Text;
using System.Text.Json;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Mods;
using static Gizmo86.Core.Tests.ArcBytes;

namespace Gizmo86.Core.Tests;

public sealed class LevelAuthoringTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("level-authoring-test-").FullName;
    string At(string p) => Path.Combine(root, p);
    public void Dispose() => Directory.Delete(root, true);

    static byte[] Level()
    {
        byte[] type = Encoding.ASCII.GetBytes("EITreasureIdol\0");
        byte[] data = new byte[4 + type.Length + 10 + 48 + 4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data, 1);
        type.CopyTo(data, 4);
        int header = 4 + type.Length, record = header + 10;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(header), 3);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(header+2), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(header+6), 48);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(record), 0xA1B2C3D4);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(record+32), 0x1EB77F70);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(data.Length-4), 0x900DBEEF);
        return data;
    }

    [Fact]
    public void MovesAndGraphRoundTripThroughCrocAndCompose()
    {
        byte[] level = Level();
        byte[] archive = Concat(U32((uint)level.Length+4),level,U32(1),U32(123),U32(4),
            U32((uint)level.Length),AsciiZ("a04"),I64(777));
        File.WriteAllBytes(At("levels.arc"), archive);
        var graph = LevelTriggerGraph.Portal(1,2,3,4,5,6,7);
        using (var p = new CrocProject())
        {
            p.SetLevelMoves("a04", [new("A1B2C3D4", 11,12,13)]);
            p.SetTriggerGraph(graph);
            p.Save(At("level.croc"),root,"Level edits","Local","Test","1.0",false);
        }
        using (var p = CrocProject.Open(At("level.croc"),root))
        {
            var row = Assert.Single(p.Rows.Where(r => r.Target == "levels/00000001"));
            var portal = JsonSerializer.Deserialize<LevelPortalDefinition>(p.ReadContribution(row.ContributionId!),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            Assert.Equal(graph.Compile(), portal!.Graph!.Compile());
            p.SetTriggerGraph(graph with { Nodes = [graph.Nodes[0] with { X = 9 }, graph.Nodes[1]] },row.ContributionId);
            p.Save(At("level.croc"),root,"Level edits","Local","Test","1.0",true);
        }
        var edited = CrocArcDelta.ReadMergedEntry(At("levels.arc"),"a04",[At("level.croc")]);
        Assert.Equal(new Vector3(11,12,13), Assert.Single(PcLevelPlacementReader.Read(edited)).Position);
        Assert.Equal(9, PortalModPackage.Read(At("level.croc")).X);
        Assert.Equal(archive,File.ReadAllBytes(At("levels.arc")));
    }

    [Fact]
    public void GraphRejectsDisconnectedOrMismatchedCompiledData()
    {
        var graph = LevelTriggerGraph.Portal(1,2,3);
        Assert.Throws<InvalidDataException>(() => (graph with { Links = [] }).Compile());
        var portal = graph.Compile() with { Graph = graph, X = 123 };
        Assert.Throws<InvalidDataException>(() => portal.MakeTrigger());
        Assert.Throws<InvalidDataException>(() => (graph with { Nodes = [graph.Nodes[0],graph.Nodes[0] ] }).Compile());
    }

    [Fact]
    public void ProjectFilesReopenEditAndPreserveFolderWithoutBecomingGameEdits()
    {
        File.WriteAllText(At("source.json"), "{\"value\":1}");
        using (var p = new CrocProject())
        {
            p.AddProjectFile(At("source.json"),"notes/source.json");
            p.Save(At("project.croc"),root,"Project","Local","Test","1.0",false);
        }
        using (var p = CrocProject.Open(At("project.croc")))
        {
            var row = Assert.Single(p.Rows);
            Assert.True(row.IsProjectFile);
            Assert.Equal("project/notes/source.json",row.File);
            p.UpdateProjectText(row,"{\"value\":2}");
            Assert.ThrowsAny<JsonException>(() => p.UpdateProjectText(row,"{"));
            p.Save(At("project.croc"),root,"Project","Local","Test","1.0",true);
        }
        using var reopened = CrocProject.Open(At("project.croc"));
        Assert.Equal("{\"value\":2}",Encoding.UTF8.GetString(reopened.ReadProjectFile(Assert.Single(reopened.Rows))).TrimStart('\uFEFF'));
        Assert.Empty(ArcModSession.Targets(reopened.Manifest!));
    }
}
