using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Mods;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;
using static Gizmo86.Core.Tests.ArcBytes;

namespace Gizmo86.Core.Tests;

public sealed class CrocDirectAssetTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("croc-direct-").FullName;
    public void Dispose() => Directory.Delete(root, true);

    static byte[] Image(byte red, byte green, byte blue)
    {
        var data = new byte[4 * 4 * 4];
        for (int i = 0; i < data.Length; i += 4)
        {
            data[i] = red; data[i + 1] = green; data[i + 2] = blue; data[i + 3] = 255;
        }
        return data;
    }

    string MakePackage(string name, byte[] png, string hash)
    {
        string folder = Path.Combine(root, name);
        Directory.CreateDirectory(Path.Combine(folder, "textures/test"));
        File.WriteAllBytes(Path.Combine(folder, "textures/test/edited.png"), png);
        File.WriteAllText(Path.Combine(folder, "README.md"), "Test");
        var manifest = new CrocModManifest(CrocModPackage.FormatId, 2, name, name, "1", "Test",
            "Test", "pitfall-pc", 0, null,
            [new("texture-png", "color", "textures.arc/test", "textures/test/edited.png", null, hash)]);
        File.WriteAllText(Path.Combine(folder, "manifest.json"), JsonSerializer.Serialize(manifest,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        string output = Path.Combine(root, name + ".croc");
        CrocBundle.Pack(folder, output);
        return output;
    }

    [Fact]
    public void PngLaunchComposesWithLegacyDeltaAndRestores()
    {
        byte[] original = TxflCodec.EncodeDxt1(Image(255, 0, 0), 4, 4, "test");
        string arc = Path.Combine(root, "textures.arc");
        byte[] archive = Concat(U32((uint)original.Length + 4), original, U32(1), U32(123),
            U32(4), U32((uint)original.Length), AsciiZ("test"), I64(777));
        File.WriteAllBytes(arc, archive);
        byte[] green = Image(0, 255, 0), blue = Image(0, 0, 255);
        var direct = MakePackage("green", PngWriter.Encode(4, 4, green), Convert.ToHexString(SHA256.HashData(original)));
        string legacy = Path.Combine(root, "blue.croc");
        CrocArcDelta.Create(legacy, arc, "test", original, TxflWriteback.ReplaceDxt1(original, blue), "rgba");
        foreach (var (paths, expected) in new[] { (new[] { direct, legacy }, green), (new[] { legacy, direct }, blue) })
        {
            try
            {
                ArcModSession.Prepare(root, paths);
                Assert.Equal(expected, TxflCodec.DecodeForView(ArcEntryEditor.Read(arc, "test")));
            }
            finally { ArcModSession.Recover(root); }
            Assert.Equal(archive, File.ReadAllBytes(arc));
        }
        var mismatch = MakePackage("wrong", PngWriter.Encode(4, 4, green), new string('0', 64));
        Assert.Throws<IOException>(() => ArcModSession.Prepare(root, [mismatch]));
        Assert.Equal(archive, File.ReadAllBytes(arc));
    }

    [Fact]
    public void PngRoundTripAndDimensions()
    {
        byte[] original = TxflCodec.EncodeDxt1(Image(123, 45, 67), 4, 4, "test");
        var png = PngWriter.Encode(4, 4, TxflCodec.DecodeForView(original));
        Assert.Equal(original, TexturePngEdit.Import(original, new MemoryStream(png)));
        Assert.Throws<InvalidDataException>(() => TexturePngEdit.Import(original, new MemoryStream(PngWriter.Encode(8, 2, Image(1, 2, 3)))));
        Assert.Throws<InvalidDataException>(() => TexturePngEdit.Import(original, new MemoryStream([1, 2, 3])));
    }
}
