using System.Numerics;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Tests.Previews;

public sealed class LinearPreviewSamplingTests
{
    [Fact]
    public void SamplesTexelCentersAndInterpolatesAcrossRepeatingSeam()
    {
        var texture = new SurfaceTexture("test", 2, 1, [0, 0, 0, 255, 200, 100, 50, 255]);
        Assert.Equal(new Vector4(0, 0, 0, 255), ModelSurfaceRasterizer.SampleLinear(texture, .25f, .5f));
        Assert.Equal(new Vector4(100, 50, 25, 255), ModelSurfaceRasterizer.SampleLinear(texture, .5f, .5f));
        Assert.Equal(new Vector4(100, 50, 25, 255), ModelSurfaceRasterizer.SampleLinear(texture, 0, .5f));
        Assert.Equal(ModelSurfaceRasterizer.SampleLinear(texture, .125f, .5f),
            ModelSurfaceRasterizer.SampleLinear(texture, 1.125f, .5f));
    }
}
