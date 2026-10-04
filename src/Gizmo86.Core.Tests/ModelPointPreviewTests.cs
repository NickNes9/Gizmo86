using System.Text;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Tests;

// The point cloud is the only model preview that can be honest today. Faces are unavailable - the
// index block sits in 1 chunk in 1,601 and the ordering bound that would tie it to a chunk fails -
// so every point here is a vertex the reader read out of the file, and no triangle is invented.
//
// The fixture is built from a50's real 64-byte header, the same way ModelGeometryReaderTests does.
// A first attempt at this file used the datasets.arc bundle layout instead - thirteen zeros, a name,
// a section name, a count - and the reader correctly refused it. Model entries have no section name.
public class ModelPointPreviewTests
{
    private const int RealRunOffset = 35;
    private const int NameOffset = 6;
    private const int HeaderLength = RealRunOffset + 9;

    private static ReadOnlySpan<byte> RealHeader =>
    [
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x61, 0x35, 0x30, 0x00, 0x00, 0x00,
        0x00, 0x80, 0x3F, 0x8E, 0x04, 0x00, 0x00, 0x92, 0x00, 0x00, 0x00, 0x01,
        0x00, 0x00, 0x00, 0xD0, 0x98, 0x79, 0xFC, 0x26, 0x00, 0x00, 0x00, 0x01,
        0x00, 0x00, 0x00, 0x00, 0x12, 0x00, 0x00, 0x00, 0x93, 0x9F, 0x59, 0xC3,
        0x48, 0x63, 0xA7, 0x43, 0xDF, 0x64, 0x83, 0x41, 0x00, 0x00, 0x00, 0x00,
        0x2F, 0xBD, 0x4A, 0xC3,
    ];

    internal static byte[] Model(params (float x, float y, float z, float u, float v)[] vertices)
    {
        var bytes = new byte[HeaderLength + vertices.Length * ModelChunkReader.VertexStride +
                             vertices.Length * ModelChunkReader.UvStride];
        RealHeader.CopyTo(bytes);
        Encoding.ASCII.GetBytes("a50").CopyTo(bytes.AsSpan(NameOffset));

        BitConverter.GetBytes(1u).CopyTo(bytes, RealRunOffset);
        bytes[RealRunOffset + 4] = 0;
        BitConverter.GetBytes((uint)vertices.Length).CopyTo(bytes, RealRunOffset + 5);

        int at = HeaderLength;
        foreach (var v in vertices)
        {
            BitConverter.GetBytes(v.x).CopyTo(bytes, at);
            BitConverter.GetBytes(v.y).CopyTo(bytes, at + 4);
            BitConverter.GetBytes(v.z).CopyTo(bytes, at + 8);
            BitConverter.GetBytes(0f).CopyTo(bytes, at + 12);
            at += ModelChunkReader.VertexStride;
        }
        foreach (var v in vertices)
        {
            BitConverter.GetBytes(v.u).CopyTo(bytes, at);
            BitConverter.GetBytes(v.v).CopyTo(bytes, at + 4);
            at += ModelChunkReader.UvStride;
        }
        return bytes;
    }

    private static byte[] UnitSquare => Model(
        (-10f, -10f, 0f, 0f, 0f),
        (10f, 10f, 0f, 1f, 1f),
        (10f, -10f, 0f, 1f, 0f),
        (-10f, 10f, 0f, 0f, 1f));

    [Fact]
    public void ProjectsEveryVertexInsideTheImage()
    {
        ModelPointCloudData? cloud = ModelPointCloud.From(UnitSquare, 64);

        Assert.NotNull(cloud);
        Assert.Equal(4, cloud.Points.Count);
        Assert.Equal(4, cloud.VertexCount);
        Assert.Equal(64, cloud.Width);
        Assert.All(cloud.Points, p =>
        {
            Assert.InRange(p.X, 0, 63);
            Assert.InRange(p.Y, 0, 63);
        });
    }

    [Fact]
    public void PutsTheLargestYAtTheTopOfTheImage()
    {
        ModelPointCloudData cloud = ModelPointCloud.From(UnitSquare, 64)!;

        // Y is negated: image rows run down, model Y runs up. Without the negation the model is
        // published upside down, so the vertex with the largest model Y must land at the SMALLEST
        // image Y - the top of the picture.
        ModelPoint top = cloud.Points.OrderBy(p => p.Y).First();
        ModelPoint bottom = cloud.Points.OrderByDescending(p => p.Y).First();
        Assert.True(top.Y < 32, $"largest model Y should land near the top, was row {top.Y}");
        Assert.True(bottom.Y > 32, $"smallest model Y should land near the bottom, was row {bottom.Y}");
    }

    [Fact]
    public void RefusesBytesThatAreNotAModel()
    {
        Assert.Null(ModelPointCloud.From("not a model at all, just text"u8, 64));
        Assert.Null(ModelPointCloud.From(UnitSquare, 0));
    }

    [Fact]
    public void ProducesAReadyPreviewPng()
    {
        PreviewResult result = ModelPointPreviewProvider.Render(UnitSquare, 64);

        Assert.Equal(PreviewResultKind.Ready, result.Kind);
        Assert.Equal(64, result.Width);
        Assert.NotNull(result.Png);
        Assert.NotEmpty(result.Png!);
    }

    [Fact]
    public void TheDetailLineSaysItIsNotTheSurface()
    {
        PreviewResult result = ModelPointPreviewProvider.Render(UnitSquare, 64);

        // A point cloud that does not admit it is not the surface is a rumour, not a preview.
        Assert.NotNull(result.Detail);
        Assert.Contains("points", result.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not", result.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ClaimsModelsAndNothingElse()
    {
        ModelPointPreviewProvider provider = new(64);

        Assert.True(provider.CanPreview(new AssetFormat(AssetKind.Model, "Gizmo 86 model", null)));
        // Data is what an archive entry such as a bundle reports, and claiming it would claim the
        // whole game. AssetKind has no Archive member.
        Assert.False(provider.CanPreview(new AssetFormat(AssetKind.Data, "arc entry", null)));
        Assert.False(provider.CanPreview(new AssetFormat(AssetKind.Texture, "TXFL texture", null)));
    }

    [Fact]
    public void RoutesModelsToThePointPreview()
    {
        IPreviewProvider provider = PreviewProviderRouter.Select(
            new AssetFormat(AssetKind.Model, "Gizmo 86 model", null));

        Assert.IsType<ModelPointPreviewProvider>(provider);
    }

    [Fact]
    public void RoutesTexturesWhereTheyAlreadyWent()
    {
        // Adding models must not disturb anything else.
        Assert.IsType<TexturePreviewProvider>(
            PreviewProviderRouter.Select(new AssetFormat(AssetKind.Texture, "TXFL texture", null)));
    }
}