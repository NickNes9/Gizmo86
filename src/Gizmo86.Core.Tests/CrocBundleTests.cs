using Gizmo86.Core.Mods;
using System.IO.Compression;

namespace Gizmo86.Core.Tests;

public sealed class CrocBundleTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("croc2-").FullName;
    string FileAt(string name) => Path.Combine(root, name);
    public void Dispose() => Directory.Delete(root, true);

    const string Manifest = """
        {"format":"gizmo86.pitfall-mod","schemaVersion":2,"id":"ab","name":"Test","version":"1",
         "author":"Test","game":"pitfall-pc","description":"Test","priority":0,"contributions":[
         {"id":"one","type":"level-portal","target":"levels/00000001","file":"levels/one.json"},
         {"id":"two","type":"placements","target":"levels.arc/a04","file":"levels/a04/move.json"}]}
        """;

    public CrocBundleTests()
    {
        Directory.CreateDirectory(FileAt("levels/a04"));
        File.WriteAllText(FileAt("manifest.json"), Manifest);
        File.WriteAllText(FileAt("README.md"), "Test");
        File.WriteAllText(FileAt("levels/one.json"), """
            {"sourceLevel":1,"destinationLevel":2,"entranceSelector":1,"x":3,"y":4,"z":5,"radius":3}
            """);
        File.WriteAllText(FileAt("levels/a04/move.json"), """[{"id":"00000001","x":1,"y":2,"z":3}]""");
    }

    [Fact]
    public void MixedBundlePacksOnlyDeclaredFiles()
    {
        File.WriteAllText(FileAt("private.txt"), "omit");
        var output = FileAt("test.croc");
        CrocBundle.Pack(root, output);
        Assert.Equal(2u, PortalModPackage.Read(output).DestinationLevel);
        Assert.Equal("levels.arc", Assert.Single(ArcModSession.Targets(CrocModPackage.ReadManifest(output))));
        using var zip = ZipFile.OpenRead(output);
        Assert.Equal(4, zip.Entries.Count);
        Assert.Null(zip.GetEntry("private.txt"));
        Assert.Throws<IOException>(() => CrocBundle.Pack(root, output));
    }

    [Theory]
    [InlineData("placements", "unknown")]
    [InlineData("levels/one.json", "../one.json")]
    [InlineData("levels/a04/move.json", "levels/a04/missing.json")]
    public void RejectsEntireInvalidBundle(string from, string to)
    {
        File.WriteAllText(FileAt("manifest.json"), Manifest.Replace(from,to));
        Assert.Throws<CrocModPackageException>(() => CrocBundle.Pack(root, FileAt("bad.croc")));
        Assert.Empty(Directory.GetFiles(root, "*.croc"));
    }

    [Fact]
    public void InvalidCoordinatesLeaveNoPackage()
    {
        File.WriteAllText(FileAt("levels/a04/move.json"), """[{"id":"00000001","x":1,"y":2}]""");
        Assert.Throws<InvalidDataException>(() => CrocBundle.Pack(root, FileAt("bad.croc")));
        Assert.Empty(Directory.GetFiles(root, "*.croc"));
    }
}
