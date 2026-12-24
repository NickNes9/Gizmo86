using Gizmo86.Core.Mods;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;
using static Gizmo86.Core.Tests.ArcBytes;

namespace Gizmo86.Core.Tests;

public sealed class CrocProjectTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("croc-project-test-").FullName;
    public void Dispose() => Directory.Delete(root, true);
    string At(string name) => Path.Combine(root, name);
    static byte[] Pixels(byte r, byte g, byte b) => Enumerable.Range(0,16).SelectMany(_=>new byte[]{r,g,b,255}).ToArray();

    [Fact]
    public void ImportSaveReopenReplaceAndSaveRetainsIdentity()
    {
        byte[] raw = TxflCodec.EncodeDxt1(Pixels(255,0,0), 4,4,"test");
        byte[] archive = Concat(U32((uint)raw.Length+4), raw, U32(1), U32(123), U32(4), U32((uint)raw.Length), AsciiZ("test"), I64(777));
        File.WriteAllBytes(At("textures.arc"),archive);
        PngWriter.WritePng(At("test.png"),4,4,Pixels(0,0,255));
        File.WriteAllText(At("other.txt"),"unrelated");
        string id;
        using(var project=new CrocProject())
        {
            project.Import(At("test.png"),root);
            project.Import(At("other.txt"),root);
            Assert.Equal(2,project.Rows.Count);
            Assert.Single(project.Rows.Where(r=>r.ContributionId!=null));
            project.Save(At("my.croc"),root,"My mod","TestAuthor","A test","1.0",false);
            id=project.Manifest!.Id;
        }
        using(var project=CrocProject.Open(At("my.croc"),root))
        {
            Assert.Equal(id,project.Manifest!.Id);
            Assert.Equal("My mod",project.Manifest.Name);
            var row=Assert.Single(project.Rows);
            Assert.Equal("Ready",row.Status);
            project.Export(row,At("exported.png"));
            Assert.Equal(File.ReadAllBytes(At("test.png")),File.ReadAllBytes(At("exported.png")));
            PngWriter.WritePng(At("replacement.png"),4,4,Pixels(0,255,0));
            project.Import(At("replacement.png"),root,replace:row);
            project.Save(At("my.croc"),root,"Renamed","TestAuthor","Updated","1.1",true);
            Assert.Equal(id,project.Manifest!.Id);
            Assert.Equal(Pixels(0,255,0),TxflCodec.DecodeForView(CrocArcDelta.ReadMergedEntry(At("textures.arc"),"test",[At("my.croc")])));
        }
        Assert.Equal(archive,File.ReadAllBytes(At("textures.arc")));
    }

    [Fact]
    public void FailedReplacementPreservesMixedProjectAndLaunchPayload()
    {
        byte[] raw = TxflCodec.EncodeDxt1(Pixels(255,0,0), 4,4,"test");
        byte[] archive = Concat(U32((uint)raw.Length+4), raw, U32(1), U32(123), U32(4),
            U32((uint)raw.Length), AsciiZ("test"), I64(777));
        File.WriteAllBytes(At("textures.arc"), archive);
        PngWriter.WritePng(At("test.png"),4,4,Pixels(0,0,255));
        File.WriteAllText(At("bad.png"), "invalid");
        using (var project = new CrocProject())
        {
            project.Import(At("test.png"), root, "missing");
            var pending = Assert.Single(project.Rows);
            Assert.Null(pending.ContributionId);
            project.Import(At("test.png"), root, "test", pending);
            project.SetTriggerGraph(LevelTriggerGraph.Portal(1,2,3));
            var asset = Assert.Single(project.Rows.Where(r => r.Target == "textures.arc/test"));
            var graph = Assert.Single(project.Rows.Where(r => r.Target == "levels/00000001"));
            var before = project.ReadContribution(asset.ContributionId!);
            Assert.Throws<InvalidDataException>(() => project.Import(At("bad.png"), root, replace: asset));
            Assert.Throws<InvalidDataException>(() => project.Import(At("test.png"), root, replace: graph));
            Assert.Equal(2, project.Rows.Count);
            Assert.Equal(before, project.ReadContribution(asset.ContributionId!));
            project.Save(At("mixed.croc"), root, "Mixed", "Local", "Test", "1.0", false);
        }
        using var reopened = CrocProject.Open(At("mixed.croc"), root);
        Assert.Equal(2, reopened.Rows.Count);
        Assert.Equal(Pixels(0,0,255), TxflCodec.DecodeForView(CrocArcDelta.ReadMergedEntry(At("textures.arc"), "test", [At("mixed.croc")])));
        Assert.Equal(1u, PortalModPackage.Read(At("mixed.croc")).SourceLevel);
        Assert.Equal(archive, File.ReadAllBytes(At("textures.arc")));
    }

    [Fact]
    public void LegacyPortalCanReopenAndSaveAsV2()
    {
        var portal=new LevelPortalDefinition(1,2,1,1,2,3,3);
        PortalModPackage.Create(At("portal.croc"),portal);
        using var project=CrocProject.Open(At("portal.croc"),root);
        project.Save(At("portal.croc"),root,"Portal","TestAuthor","Portal","1.0",true);
        Assert.Equal(2,CrocModPackage.ReadManifest(At("portal.croc")).SchemaVersion);
        Assert.Equal(portal,PortalModPackage.Read(At("portal.croc")));
    }
}
