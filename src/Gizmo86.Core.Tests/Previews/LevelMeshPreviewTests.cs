using System.Numerics;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Tests.Previews;

public sealed class LevelMeshPreviewTests
{
    static SurfacePart Triangle(float x, uint id) => new(7,
        [new(x-1,0,-1),new(x+1,0,-1),new(x,0,1)],[],[0,1,2]) { PlacementId=id };

    static byte[] Render(ModelSurface model, IReadOnlySet<int>? selection = null, IReadOnlyDictionary<uint,Matrix4x4>? transforms = null) =>
        ModelSurfaceRasterizer.Render(model,128,80,0,0,0,0,1,PreviewRenderMode.Solid,false,false,false,false,
            selectedParts:selection,placementTransforms:transforms);

    [Fact]
    public void SelectingOnePartDoesNotHighlightAnotherPartWithTheSameMaterial()
    {
        var scene = new ModelSurface("two", [Triangle(-4,1),Triangle(4,2)],new Dictionary<uint,SurfaceTexture>());
        var frame = Render(scene,new HashSet<int>{0});
        Assert.True(Orange(frame,0,64)>0);
        Assert.Equal(0,Orange(frame,64,128));
    }

    [Fact]
    public void TransformMovesOnlyTheSelectedPlacementAndKeepsSceneFraming()
    {
        var scene = new ModelSurface("two",[Triangle(-4,1),Triangle(4,2)],new Dictionary<uint,SurfaceTexture>());
        var original = Render(scene);
        var actual = Render(scene,transforms:new Dictionary<uint,Matrix4x4>{{1,Matrix4x4.CreateTranslation(1.5f,0,2)}});
        Assert.False(original.SequenceEqual(actual));
        for (int y=0;y<80;y++)
            Assert.Equal(original.AsSpan((y*128+80)*4,48*4).ToArray(),actual.AsSpan((y*128+80)*4,48*4).ToArray());
    }

    static int Orange(byte[] frame,int left,int right)
    {
        int count=0;
        for(int y=0;y<80;y++)
        for(int x=left;x<right;x++)
        {
            int offset=(y*128+x)*4;
            if(frame[offset]==255 && frame[offset+1]==132 && frame[offset+2]==30) count++;
        }
        return count;
    }
}
