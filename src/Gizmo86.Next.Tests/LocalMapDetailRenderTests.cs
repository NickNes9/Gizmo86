using System.Numerics;
using Gizmo86.Core.Models;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class LocalMapDetailRenderTests
{
    [Fact]
    public void FlatMaterialModeIgnoresVertexTintAndLighting()
    {
        var bounds = new LocalMapBounds(new(-5, -5, -5), new(5, 5, 5));
        var info = new LocalMapSurfaceInfo(bounds, bounds, -5, 5, true);
        var part = new SurfacePart(1, [new(-3, -3, 0), new(3, -3, 0), new(0, 3, 2)],
            [Vector2.Zero, Vector2.UnitX, Vector2.UnitY], [0, 1, 2])
        {
            VertexColors = [Vector4.Zero, Vector4.Zero, Vector4.Zero]
        };
        var model = new ModelSurface("flat", [part],
            new Dictionary<uint, SurfaceTexture> { [1] = new("water", 1, 1, [48, 127, 180, 255]) });
        byte[] image = LocalLevelMapRenderer.Render(model, info, 5, false, 128,
            TestContext.Current.CancellationToken, flatMaterialColors: true);
        int matching = 0;
        for (int i = 0; i < image.Length; i += 4)
            if (image[i] == 48 && image[i + 1] == 127 && image[i + 2] == 180) matching++;
        Assert.True(matching > 100);
    }
    [Fact]
    public void FullMapAndPannedDetailPlaceGeometryAtTheMarkerAndApplyTheSameHeightCut()
    {
        const int edge = 256;
        var bounds = new LocalMapBounds(new(-50, -50, -10), new(70, 90, 10));
        var info = new LocalMapSurfaceInfo(bounds, bounds, -10, 10, true);
        var marker = new Vector2(31, -14);
        var pannedCenter = new Vector2(29, -19);
        const float detailRadius = 10;
        var part = new SurfacePart(7,
            [new(29, -16, 3), new(33, -16, 3), new(31, -10, 3)], [], [0, 1, 2]);
        var model = new ModelSurface("synthetic map", [part], new Dictionary<uint, SurfaceTexture>());
        var imageCenter = new PointF(edge / 2f, edge / 2f);
        CancellationToken token = TestContext.Current.CancellationToken;

        byte[] full = LocalLevelMapRenderer.Render(model, info, 10, true, edge, token);
        byte[] detail = LocalLevelMapRenderer.Render(model, info, 10, true, edge, token, pannedCenter, detailRadius);

        AssertCenter(full, new(bounds.Center.X, bounds.Center.Y), bounds.Radius);
        AssertCenter(detail, pannedCenter, detailRadius);
        Assert.True(GeometryPixels(detail).Count() > GeometryPixels(full).Count());
        byte[] cut = LocalLevelMapRenderer.Render(model, info, 2, true, edge, token, pannedCenter, detailRadius);
        Assert.Empty(GeometryPixels(cut));

        void AssertCenter(byte[] image, Vector2 worldCenter, float radius)
        {
            PointF projected = LocalMapRouteProjection.Project(marker, worldCenter, imageCenter, edge / (2 * radius));
            Vector2[] points = GeometryPixels(image).ToArray();
            Assert.NotEmpty(points);
            Assert.InRange(points.Average(p => p.X), projected.X - 1, projected.X + 1);
            Assert.InRange(points.Average(p => p.Y), projected.Y - 1, projected.Y + 1);
        }

        static IEnumerable<Vector2> GeometryPixels(byte[] image)
        {
            for (int index = 0; index < image.Length; index += 4)
                if (image[index] != 35 || image[index + 1] != 38 || image[index + 2] != 44)
                    yield return new(index / 4 % edge + .5f, index / 4 / edge + .5f);
        }
    }
}
