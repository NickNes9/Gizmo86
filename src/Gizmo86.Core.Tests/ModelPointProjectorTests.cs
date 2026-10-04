using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Tests;

// Rotation cannot be done with a rendered PNG - a drag redraws from the same vertices - so the
// projection lives in Core where it can be tested without a mouse.
public class ModelPointProjectorTests
{
    private static ModelPoint3D[] Cloud() =>
    [
        new(-10f, -10f, 0f, false),
        new(10f, 10f, 0f, true),
        new(10f, -10f, 0f, false),
        new(-10f, 10f, 0f, false),
    ];

    [Fact]
    public void ZeroRotationIsAPlainFrontProjection()
    {
        ModelProjection? projection = ModelPointProjector.Project(Cloud(), 64, 0f, 0f);

        Assert.NotNull(projection);
        Assert.Equal(4, projection.Points.Count);
        Assert.All(projection.Points, p =>
        {
            Assert.InRange(p.X, 1, 63);
            Assert.InRange(p.Y, 1, 63);
        });
    }

    [Fact]
    public void RotatingChangesTheProjection()
    {
        ModelProjection straight = ModelPointProjector.Project(Cloud(), 64, 0f, 0f)!;
        ModelProjection turned = ModelPointProjector.Project(Cloud(), 64, MathF.PI / 2, 0f)!;

        // A quarter turn about the vertical axis moves a flat quad into a shape whose image rows
        // differ. If this passes with identical output the rotation is not being applied.
        Assert.NotEqual(
            straight.Points.Select(p => (p.X, p.Y)),
            turned.Points.Select(p => (p.X, p.Y)));
    }

    [Fact]
    public void EveryStaysInsideTheImageAtEveryAngle()
    {
        ModelPoint3D[] cloud = Cloud();

        for (float yaw = 0f; yaw < MathF.Tau; yaw += MathF.PI / 8)
        {
            ModelProjection? projection = ModelPointProjector.Project(cloud, 64, yaw, yaw / 2);
            Assert.NotNull(projection);
            Assert.All(projection.Points, p =>
            {
                Assert.InRange(p.X, 1, 63);
                Assert.InRange(p.Y, 1, 63);
            });
        }
    }

    [Fact]
    public void RefusesBytesThatAreNotAModel()
    {
        Assert.Null(ModelPointProjector.Read("not a model at all, just text"u8));
    }

    [Fact]
    public void ReadsRealVerticesInThreeDimensions()
    {
        (ModelPoint3D[] Points, int ChunkCount, int UvChunks, bool Truncated)? read =
            ModelPointProjector.Read(ModelPointPreviewTests.Model(
                (1f, 2f, 3f, 0f, 0f), (4f, 5f, 6f, 1f, 1f)));

        Assert.NotNull(read);
        Assert.Equal(2, read!.Value.Points.Length);
        Assert.Equal(3f, read.Value.Points[0].Z, 3);
        // Depth is what makes a rotation look like a rotation; a flat cloud proves nothing.
        Assert.NotEqual(read.Value.Points[0].Z, read.Value.Points[1].Z, 3);
    }
}