using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Mods;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;
using static Gizmo86.Core.Tests.ArcBytes;

namespace Gizmo86.Core.Tests;

public sealed class CrocAuthoringTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("croc-author-").FullName;
    public void Dispose() => Directory.Delete(root, true);

    [Fact]
    public void ExportEditPackAndUpdateWithoutChangingGame()
    {
        byte[] red = Enumerable.Range(0, 16).SelectMany(_ => new byte[] { 255, 0, 0, 255 }).ToArray();
        byte[] blue = Enumerable.Range(0, 16).SelectMany(_ => new byte[] { 0, 0, 255, 255 }).ToArray();
        byte[] original = TxflCodec.EncodeDxt1(red, 4, 4, "test");
        string arc = Path.Combine(root, "textures.arc");
        byte[] archive = Concat(U32((uint)original.Length + 4), original, U32(1), U32(123),
            U32(4), U32((uint)original.Length), AsciiZ("test"), I64(777));
        File.WriteAllBytes(arc, archive);
        string draft = Path.Combine(root, "My Mod");
        Directory.CreateDirectory(draft);
        string output = Path.Combine(root, "My Mod.croc");
        string source = CrocAuthoring.AddAsset(arc, "test", draft);
        var manifest = CrocModPackage.ReadManifest(draft);
        var edit = Assert.Single(manifest.Contributions);
        Assert.Equal("texture-png", edit.Type);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(original)), edit.OriginalSha256);
        Assert.Throws<InvalidDataException>(() => CrocAuthoring.AddAsset(arc, "test", draft));
        using (var input = File.OpenRead(source)) Assert.Equal(original, TexturePngEdit.Import(original, input));
        PngWriter.WritePng(source, 4, 4, blue);
        CrocAuthoring.PackValidated(draft, output, root);
        Assert.Equal(blue, TxflCodec.DecodeForView(CrocArcDelta.ReadMergedEntry(arc, "test", [output])));
        Assert.Throws<IOException>(() => CrocAuthoring.PackValidated(draft, output, root));
        byte[] existing = File.ReadAllBytes(output);
        PngWriter.WritePng(source, 8, 2, blue);
        Assert.Throws<InvalidDataException>(() => CrocAuthoring.PackValidated(draft, output, root, true));
        Assert.Equal(existing, File.ReadAllBytes(output));
        PngWriter.WritePng(source, 4, 4, red);
        CrocAuthoring.PackValidated(draft, output, root, true);
        Assert.Equal(original, CrocArcDelta.ReadMergedEntry(arc, "test", [output]));
        Assert.Equal(archive, File.ReadAllBytes(arc));
        Assert.Equal(manifest.Id, CrocModPackage.ReadManifest(output).Id);
    }
}

