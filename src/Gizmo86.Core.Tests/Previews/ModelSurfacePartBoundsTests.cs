using System.Numerics;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Tests.Previews;

public sealed class ModelSurfacePartBoundsTests
{
    [Fact]
    public void PartBoundsAreRedAndOptIn()
    {
        ModelSurface model = Surface(Triangle(7, Vector3.Zero));

        byte[] withoutBounds = Render(model, showPartBounds: false);
        byte[] withBounds = Render(model, showPartBounds: true);

        Assert.Equal(0, CountRed(withoutBounds));
        Assert.True(CountRed(withBounds) > 0, "The enabled bounds overlay should draw red box edges.");
    }

    [Fact]
    public void BoundsFollowTheSameHelperVisibilityRulesAsTheMesh()
    {
        SurfacePart visible = Triangle(7, Vector3.Zero);
        SurfacePart helper = Triangle(9, new Vector3(100, 0, 100));
        ModelSurface withHiddenHelper = Surface(visible, helper) with
        {
            HiddenMaterialIds = new HashSet<uint> { 9 }
        };
        ModelSurface visibleOnly = Surface(visible);

        byte[] hiddenHelperFrame = Render(withHiddenHelper, showPartBounds: true);
        byte[] visibleOnlyFrame = Render(visibleOnly, showPartBounds: true);
        byte[] helperOnlyFrame = Render(withHiddenHelper, showPartBounds: true, helpersOnly: true);

        Assert.Equal(visibleOnlyFrame, hiddenHelperFrame);
        Assert.True(CountRed(helperOnlyFrame) > 0, "Helpers-only mode should include helper mesh bounds.");
    }

    private static ModelSurface Surface(params SurfacePart[] parts) =>
        new("part-bounds-test", parts, new Dictionary<uint, SurfaceTexture>());

    private static SurfacePart Triangle(uint materialId, Vector3 offset) => new(materialId,
        [offset + new Vector3(-1, 0, -1), offset + new Vector3(1, 0, -1), offset + new Vector3(0, 0, 1)],
        [], [0, 1, 2]);

    private static byte[] Render(ModelSurface model, bool showPartBounds, bool helpersOnly = false) =>
        ModelSurfaceRasterizer.Render(model, edge: 96, yaw: 0, pitch: 0, offsetX: 0, offsetY: 0, zoom: 1,
            mode: PreviewRenderMode.Shaded, showHelpers: false, helpersOnly: helpersOnly,
            showSkeleton: false, texturedLightingEnabled: false, token: CancellationToken.None,
            showPartBounds: showPartBounds);

    private static int CountRed(byte[] rgba)
    {
        int count = 0;
        for (int i = 0; i < rgba.Length; i += 4)
            if (rgba[i] == 255 && rgba[i + 1] == 72 && rgba[i + 2] == 56)
                count++;
        return count;
    }
}
