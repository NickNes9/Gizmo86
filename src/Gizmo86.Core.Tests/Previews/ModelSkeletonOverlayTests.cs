using System.Numerics;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Tests.Previews;

public sealed class ModelSkeletonOverlayTests
{
    [Fact]
    public void SkeletonToggleDrawsOrangeBonesWithoutChangingTheUnderlyingMesh()
    {
        var rig = new CharacterRig("Test rig", [
            new CharacterBone(0, "root", -1, [1], new Vector3(-.5f, 0, 0)),
            new CharacterBone(1, "hand", 0, [], new Vector3(.5f, 0, 0))
        ], 0);
        var model = new ModelSurface("test", [
            new SurfacePart(1, [new(-1, -1, 0), new(1, -1, 0), new(0, 1, 0)], [], [0, 1, 2])
        ], new Dictionary<uint, SurfaceTexture>()) { Skeleton = rig };

        CancellationToken token = TestContext.Current.CancellationToken;
        byte[] withoutOverlay = ModelSurfaceRasterizer.Render(model, 128, 0, 0, 0, 0, 1,
            PreviewRenderMode.Shaded, showHelpers: false, helpersOnly: false, showSkeleton: false, token: token);
        byte[] withOverlay = ModelSurfaceRasterizer.Render(model, 128, 0, 0, 0, 0, 1,
            PreviewRenderMode.Shaded, showHelpers: false, helpersOnly: false, showSkeleton: true, token: token);

        Assert.False(ContainsOrange(withoutOverlay));
        Assert.True(ContainsOrange(withOverlay));
        for (int i = 0; i < withOverlay.Length; i += 4)
        {
            if (IsSkeletonColor(withOverlay, i)) continue;
            Assert.Equal(withoutOverlay.AsSpan(i, 4).ToArray(), withOverlay.AsSpan(i, 4).ToArray());
        }
    }

    private static bool ContainsOrange(byte[] rgba)
    {
        for (int i = 0; i < rgba.Length; i += 4)
            if (rgba[i] == 255 && rgba[i + 1] == 132 && rgba[i + 2] == 0)
                return true;
        return false;
    }

    private static bool IsSkeletonColor(byte[] rgba, int index) =>
        rgba[index] == 255 && (rgba[index + 1] == 132 && rgba[index + 2] == 0 ||
                               rgba[index + 1] == 178 && rgba[index + 2] == 32);
}
