using System.Numerics;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Tests.Previews;

public sealed class ModelSurfaceLightingTests
{
    [Fact]
    public void TexturedLightingCanBeToggledWhileShadedModeAlwaysUsesLighting()
    {
        ModelSurface model = WhiteTexturedTriangle();
        CancellationToken token = TestContext.Current.CancellationToken;

        byte[] texturedLit = Render(model, PreviewRenderMode.Textured, true, token);
        byte[] texturedUnlit = Render(model, PreviewRenderMode.Textured, false, token);
        byte[] shadedLit = Render(model, PreviewRenderMode.Shaded, true, token);
        byte[] shadedWithTexturedLightingDisabled = Render(model, PreviewRenderMode.Shaded, false, token);

        Assert.False(texturedLit.AsSpan().SequenceEqual(texturedUnlit));
        Assert.True(shadedLit.AsSpan().SequenceEqual(shadedWithTexturedLightingDisabled));
    }

    [Fact]
    public void UpperLeftLightStaysFixedAsModelRotates()
    {
        ModelSurface model = WhiteTexturedTriangle();
        CancellationToken token = TestContext.Current.CancellationToken;

        byte[] facingLight = Render(model, PreviewRenderMode.Textured, true, token, yaw: 0);
        byte[] rotatedAway = Render(model, PreviewRenderMode.Textured, true, token, yaw: .75f);

        double facingRed = AverageObjectRed(facingLight);
        double rotatedRed = AverageObjectRed(rotatedAway);
        Assert.True(facingRed > rotatedRed + 10, $"Expected upper-left lighting to change with the orbit; facing={facingRed:0.0}, rotated={rotatedRed:0.0}.");
    }

    private static ModelSurface WhiteTexturedTriangle() => new("lighting-test", [
        new SurfacePart(7,
            [new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(0, 0, 1)],
            [Vector2.Zero, Vector2.UnitX, Vector2.UnitY],
            [0, 1, 2])
    ], new Dictionary<uint, SurfaceTexture>
    {
        [7] = new SurfaceTexture("white", 1, 1, [255, 255, 255, 255])
    });

    private static byte[] Render(ModelSurface model, PreviewRenderMode mode, bool lighting,
        CancellationToken token, float yaw = 0) =>
        ModelSurfaceRasterizer.Render(model, 96, yaw, 0, 0, 0, 1, mode,
            showHelpers: false, helpersOnly: false, showSkeleton: false,
            texturedLightingEnabled: lighting, token: token);

    private static double AverageObjectRed(byte[] rgba)
    {
        long total = 0;
        int pixels = 0;
        for (int i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i] <= 60) continue;
            total += rgba[i];
            pixels++;
        }

        Assert.True(pixels > 0);
        return (double)total / pixels;
    }
}
