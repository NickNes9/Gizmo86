using Gizmo86.Core.Assets;
using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Tests.Previews;

// Why this file exists: the user reported that model thumbnails render and the main preview pane
// does not, and the difference between those two paths is exactly this number.
//
// CatalogViewModel.MaxEdge is int.MaxValue in the Details pane - TexturePreviewProvider.FullSizeEdge -
// and ThumbnailEdge is 128 in the Thumbnails pane. maxEdge means different things to the two
// providers: a texture has its own size and maxEdge is a ceiling on it, while a model has no
// intrinsic image size and the provider has to invent one, so it treats maxEdge AS the edge.
// int.MaxValue therefore reaches ModelPointPreviewProvider as a square image 2.1 billion pixels
// on a side. ModelPointPreviewTests only ever renders at edge 64, so nothing covered this.
//
// The arithmetic overflows before it allocates: Width * Height * 4 for two int.MaxValues wraps to 4,
// so a four-byte buffer is allocated and the first point written lands at an index around
// 2^62. Thumbnails never hit it because 128 is a real edge.
public class ModelPreviewEdgeTests
{
    private static byte[] UnitSquare => ModelPointPreviewTests.Model(
        (-10f, -10f, 0f, 0f, 0f),
        (10f, 10f, 0f, 1f, 1f),
        (10f, -10f, 0f, 1f, 0f),
        (-10f, 10f, 0f, 0f, 1f));

    [Fact]
    public void TheDetailsPaneBoundIsNotAUsableEdgeForAModel()
    {
        // Stated first so the arithmetic below has a named cause. These are the two numbers the
        // catalog browser holds: the details pane runs at FullSizeEdge, the grid at ThumbnailEdge.
        Assert.Equal(int.MaxValue, TexturePreviewProvider.FullSizeEdge);
        Assert.Equal(128, TexturePreviewProvider.ThumbnailEdge);

        // The whole of the bug in one multiplication, stated as the fact it is rather than as a
        // crash. CatalogViewModel used to hand MaxEdge to the router unchanged, and MaxEdge means two
        // incompatible things. A texture has a size of its own and the bound is a ceiling on it, so
        // int.MaxValue is how the details pane asks for pass-through. A model has no size of its own -
        // a point cloud is an orthographic projection of vertices, so there is no image for it to
        // have - so ModelPointCloud.From treats the number as the image's edge.
        int edge = TexturePreviewProvider.FullSizeEdge;
        Assert.Equal(4, unchecked(edge * edge * 4));

        // Four is a legal buffer length and the picture it describes is not. The first point then
        // lands at an index near 2^62: IndexOutOfRangeException, which is not one of
        // CatalogViewModel.IsPayloadFailure's four types, so it escaped a discarded SelectEntryAsync
        // task and the pane stayed cleared with its status line still reading "Reading…". The grid
        // never hit it because 128 is a real edge - which is exactly the reported asymmetry.
    }

    [Fact]
    public void ABoundedEdgeRendersAModelWhereAnUnboundedOneCannot()
    {
        // What the fix guarantees: the router is handed an edge a model can actually be drawn at.
        // CatalogViewModel.ModelPreviewEdge is written out here rather than reached for by
        // reflection, so that changing the constant has to be made here too - the number is a
        // decision about how large a model preview may be, not an implementation detail.
        const int bounded = 512;

        Assert.True((long)bounded * bounded * 4 <= 8L * 1024 * 1024);
        PreviewResult result = ModelPointPreviewProvider.Render(UnitSquare, bounded);

        Assert.Equal(PreviewResultKind.Ready, result.Kind);
        Assert.Equal(bounded, result.Width);
        Assert.Equal(bounded, result.Height);
    }

    [Fact]
    public void AReadyModelPreviewIsSquareAndItsSizeIsTheEdgeItWasGiven()
    {
        PreviewResult result = ModelPointPreviewProvider.Render(UnitSquare, 96);

        Assert.Equal(PreviewResultKind.Ready, result.Kind);
        Assert.Equal(96, result.Width);
        Assert.Equal(96, result.Height);
    }

    // What the routing fix has to preserve: the pane asks for the provider at the bound it holds,
    // and for a model that bound is not an image size, so something has to bound it. This asserts
    // the shape of the answer the router is given rather than the answer itself, so it states the
    // contract the Desktop-side clamp has to keep.
    [Fact]
    public void TheRouterTakesAnEdgeAndTheModelProviderTreatsItAsOne()
    {
        IPreviewProvider provider = PreviewProviderRouter.Select(
            new AssetFormat(AssetKind.Model, "Gizmo 86 model", null), 96);

        Assert.IsType<ModelPointPreviewProvider>(provider);
        Assert.Equal(PreviewResultKind.Ready,
            ModelPointPreviewProvider.Render(UnitSquare, 96).Kind);
    }
}