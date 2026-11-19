using System.Numerics;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Tests.Previews;

public sealed class ModelSurfacePreviewVisibilityTests
{
    [Fact]
    public void HiddenHelperBoundsDoNotShrinkTheVisibleModel()
    {
        ModelSurface model = ModelWithDistantHelper();

        byte[] rendered = Render(model, showHelpers: false, helpersOnly: false);

        Assert.True(CountObjectPixels(rendered) > 1_000,
            "Visible model should be framed independently of hidden helper or collision geometry.");
    }

    [Fact]
    public void HelpersOnlyFramesTheHelperGeometryItActuallyDraws()
    {
        ModelSurface model = ModelWithDistantHelper();

        byte[] rendered = Render(model, showHelpers: false, helpersOnly: true);

        Assert.True(CountObjectPixels(rendered) > 1_000,
            "Helpers-only view should frame the helper mesh rather than the unrelated main model.");
    }

    [Fact]
    public void UnreferencedFarVertexDoesNotShrinkTheRenderedMesh()
    {
        ModelSurface model = ModelWithUnreferencedFarVertex();

        byte[] rendered = Render(model, showHelpers: false, helpersOnly: false);

        Assert.True(CountObjectPixels(rendered) > 1_000,
            "The visible triangle should fill the preview even when its vertex buffer contains an unused outlier.");
    }

    [Fact]
    public void PartBoundsFollowVerticesUsedByTriangles()
    {
        SurfacePart part = ModelWithUnreferencedFarVertex().Parts[0];

        bool hasBounds = ModelSurfacePreviewVisibility.TryGetPartBounds(part, part.Positions,
            out Vector3 min, out Vector3 max);

        Assert.True(hasBounds);
        Assert.Equal(new Vector3(-1, 0, -1), min);
        Assert.Equal(new Vector3(1, 0, 1), max);
    }

    private static ModelSurface ModelWithDistantHelper() => new("bounds-test", [
        Triangle(1, Vector3.Zero),
        Triangle(2, new Vector3(10_000, 0, 10_000))
    ], new Dictionary<uint, SurfaceTexture>())
    {
        HiddenMaterialIds = new HashSet<uint> { 2 }
    };

    private static ModelSurface ModelWithUnreferencedFarVertex() => new("unused-vertex-test", [
        new SurfacePart(1,
            [new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(0, 0, 1), new Vector3(10_000, 0, 10_000)],
            [], [0, 1, 2])
    ], new Dictionary<uint, SurfaceTexture>());

    private static SurfacePart Triangle(uint materialId, Vector3 offset) => new(materialId,
        [offset + new Vector3(-1, 0, -1), offset + new Vector3(1, 0, -1), offset + new Vector3(0, 0, 1)],
        [], [0, 1, 2]);

    private static byte[] Render(ModelSurface model, bool showHelpers, bool helpersOnly) =>
        ModelSurfaceRasterizer.Render(model, 128, 0, 0, 0, 0, 1, PreviewRenderMode.Shaded,
            showHelpers: showHelpers, helpersOnly: helpersOnly, showSkeleton: false,
            token: TestContext.Current.CancellationToken);

    private static int CountObjectPixels(byte[] rgba)
    {
        int count = 0;
        for (int i = 0; i < rgba.Length; i += 4)
            if (rgba[i] != 35 || rgba[i + 1] != 38 || rgba[i + 2] != 44)
                count++;
        return count;
    }
}
