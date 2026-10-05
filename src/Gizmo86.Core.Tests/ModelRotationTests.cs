using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;
using Gizmo86.Desktop;

namespace Gizmo86.Core.Tests;

// Rotation state, drag arithmetic and the honest wording - all of it outside the control that owns
// the mouse, so every claim here is provable with no pointer and no Avalonia application.
//
// Why the maths lives here and not in ModelSpinPreview: a drag is a mouse gesture, but "how many
// radians is 40 pixels", "how far may the model be tipped", "which vertices get drawn" and "what do
// we tell the user while it turns" are not gestures, and the moment they sit inside the control they
// can only be checked by dragging a real window. Gizmo86.Desktop holds this type deliberately free
// of Avalonia, the way CatalogViewModel is, so Gizmo86.Core.Tests can construct it - see
// DesktopReferenceTests, which is the fact that keeps that true.
//
// The projection itself is not re-implemented. ModelPointProjector in Core already owns yaw, pitch
// and the bounds of the rotated points, and is already tested; this type owns the state around it.
public class ModelRotationTests
{
    // A flat square in the XY plane plus two vertices off the plane. The depth matters: a cloud that
    // was symmetric in z would look identical from every angle and every "the drag changed
    // something" assertion below would pass on noise.
    private static byte[] LShape() =>
        ModelPointPreviewTests.Model(
            (-10f, -10f, 0f, 0f, 0f),
            (10f, 10f, 0f, 1f, 1f),
            (10f, -10f, 0f, 1f, 0f),
            (-10f, 10f, 0f, 0f, 1f),
            (-4f, -2f, -3f, 0f, 0f),
            (5f, 7f, 4f, 1f, 1f));

    // A walk rather than a formula, so every vertex is distinct and the count is the count.
    private static byte[] Cloud(int count) =>
        ModelPointPreviewTests.Model(
            [.. Enumerable.Range(0, count).Select(i => ((float)i, (float)(i % 101), (float)(i % 61), 0f, 0f))]);

    // Several chunks in one entry, because one chunk cannot carry enough vertices to reach the
    // reader's cap: ModelChunkReader refuses a declared count above 100,000 as a sign the offset it
    // found the count at is wrong, so 400,001 vertices have to arrive as five chunks. Each chunk is
    // the layout ModelChunkReader reads - a 01 00 00 00 bone-matrix marker, the 00 terminator, a
    // little-endian count, then the positions and then the UVs - laid out end to end, because the
    // reader resumes at exactly that offset after each one.
    //
    // The positions stay inside 0..100 so that no float in them can begin with the 0x01 the chunk
    // scan looks for. A value in [1, 128) encodes with a leading zero byte, so the scan walks
    // straight over the vertex block rather than mistaking a coordinate for a chunk header.
    private static byte[] ManyChunks(int perChunk, int chunks)
    {
        const int HeaderLength = 10;   // six zero bytes, "cap", a NUL
        var bytes = new byte[HeaderLength + chunks * (9 + perChunk * ModelChunkReader.VertexStride
                                                       + perChunk * ModelChunkReader.UvStride)];
        System.Text.Encoding.ASCII.GetBytes("cap").CopyTo(bytes.AsSpan(6));

        int at = HeaderLength;
        for (int c = 0; c < chunks; c++)
        {
            bytes[at + 0] = 0x01;
            bytes[at + 3] = 0x00;
            bytes[at + 4] = 0x00;
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at + 5), (uint)perChunk);
            at += 9;

            for (int i = 0; i < perChunk; i++)
            {
                BitConverter.GetBytes((float)(i % 101)).CopyTo(bytes, at);
                BitConverter.GetBytes((float)(c * 7 + i % 61)).CopyTo(bytes, at + 4);
                BitConverter.GetBytes((float)(i % 53)).CopyTo(bytes, at + 8);
                at += ModelChunkReader.VertexStride;
            }
            // UVs left as zeros, which are inside the unit square, so every chunk counts as textured.
            at += perChunk * ModelChunkReader.UvStride;
        }
        return bytes;
    }

    [Fact]
    public void RefusesBytesThatAreNotAModel()
    {
        // Not an exception: a control that is handed whatever the pane holds has to be able to ask
        // and get "no", and asking has to be the whole of the interaction.
        Assert.Null(ModelRotation.Read("not a model at all, just text"u8));
    }

    [Fact]
    public void ReadsRealVerticesAndReportsWhatTheReaderFound()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;

        Assert.Equal(6, rotation.VertexCount);
        Assert.Equal(1, rotation.ChunkCount);
        Assert.Equal(6, rotation.DrawnCount);
        // Nothing was dropped, so nothing needs saying about it.
        Assert.False(rotation.IsSampled);
        Assert.Equal(string.Empty, rotation.SamplingNote);
    }

    [Fact]
    public void StartsAtTheFrontViewWithNoAngle()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;

        Assert.Equal(0f, rotation.Yaw);
        Assert.Equal(0f, rotation.Pitch);
        Assert.True(rotation.IsFront);
    }

    [Fact]
    public void AZeroLengthDragChangesNothing()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;

        rotation.Drag(0, 0);

        Assert.True(rotation.IsFront);
    }

    [Fact]
    public void DraggingRightThenLeftReturnsToWhereItStarted()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;

        rotation.Drag(120, 0);
        float turned = rotation.Yaw;
        Assert.NotEqual(0f, turned);

        // The same distance back the other way. If this landed anywhere but the front view, the drag
        // was being applied as a set rather than as a delta - which is the arithmetic bug that would
        // make a turntable accelerate every time the pointer crossed back over the control.
        rotation.Drag(-120, 0);
        Assert.True(rotation.IsFront, $"expected the front view, yaw was {rotation.Yaw}");
    }

    [Fact]
    public void TheDragIsAProportionOfTheDistanceMoved()
    {
        ModelRotation one = ModelRotation.Read(LShape())!;
        ModelRotation two = ModelRotation.Read(LShape())!;

        one.Drag(50, 0);
        two.Drag(100, 0);

        // Twice the pixels is twice the angle, with nothing easing in between. An inertia that ramped
        // and decayed would make this untrue, which is the reason there is none: a turntable that
        // keeps turning after the mouse stops reads as the tool losing the pointer.
        Assert.Equal(2f * one.Yaw, two.Yaw, 5);
    }

    [Fact]
    public void DraggingDownTipsTheModelTheOppositeWayToDraggingUp()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;

        rotation.Drag(0, 80);
        float down = rotation.Pitch;

        rotation.Drag(0, -160);
        // 80 down then 160 up is 80 up, so the pitch lands on its mirror rather than on the front
        // view. That is what a non-inverting pitch means, and it is why the sign is worth a fact.
        Assert.Equal(-down, rotation.Pitch, 5);
    }

    [Fact]
    public void PitchStopsAtStraightUpAndStraightDown()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;

        rotation.Drag(0, 100_000);

        // An orthographic projection with no camera has no "above" or "below" that means anything, so
        // the model is tipped to the limit and held there rather than rolling through the poles and
        // flipping over, which reads as a glitch rather than as a limit.
        Assert.Equal(ModelRotation.MaxPitch, rotation.Pitch, 5);

        rotation.Drag(0, -200_000);
        Assert.Equal(-ModelRotation.MaxPitch, rotation.Pitch, 5);
    }

    [Fact]
    public void ResetReturnsToTheFrontView()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;
        rotation.Drag(300, 300);

        rotation.Reset();

        Assert.True(rotation.IsFront);
    }

    [Fact]
    public void AModelOverTheBudgetIsSampledFromRealVerticesAndSaysSo()
    {
        ModelRotation rotation = ModelRotation.Read(Cloud(ModelRotation.PointBudget * 2 + 200))!;

        Assert.Equal(ModelRotation.PointBudget * 2 + 200, rotation.VertexCount);
        Assert.True(rotation.IsSampled);
        Assert.True(rotation.DrawnCount <= ModelRotation.PointBudget);
        // Sampling takes every Nth real vertex rather than filling the budget with new ones, so the
        // drawn count lands near the budget instead of exactly on it, and never above it.
        Assert.True(rotation.DrawnCount >= ModelRotation.PointBudget / 2,
            $"sampling should keep roughly the budget, kept {rotation.DrawnCount}");
        // A caption that admits to nothing about its own omissions is how a partial picture passes
        // for the whole model.
        Assert.Contains($"of {rotation.VertexCount:N0}", rotation.SamplingNote, StringComparison.Ordinal);
    }

    [Fact]
    public void AModelUnderTheBudgetIsNotSampledAtAll()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;

        Assert.Equal(rotation.VertexCount, rotation.DrawnCount);
        Assert.False(rotation.IsSampled);
        Assert.Equal(string.Empty, rotation.SamplingNote);
    }

    [Fact]
    public void TheProjectionStaysInsideTheImageAtEveryAngleADragCanReach()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;

        for (int step = 0; step < 32; step++)
        {
            rotation.Drag(37, -23);
            ModelProjection? projection = rotation.Project(128);

            Assert.NotNull(projection);
            Assert.All(projection!.Points, p =>
            {
                Assert.InRange(p.X, 1, 127);
                Assert.InRange(p.Y, 1, 127);
            });
        }
    }

    [Fact]
    public void TurningTheModelActuallyChangesThePicture()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;
        ModelProjection front = rotation.Project(128)!;

        rotation.Drag(90, 0);
        ModelProjection turned = rotation.Project(128)!;

        Assert.NotEqual(front.Points.Select(p => (p.X, p.Y)), turned.Points.Select(p => (p.X, p.Y)));
    }

    [Fact]
    public void DepthSurvivesSoTheProjectionIsATurnAndNotAShear()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;

        rotation.Drag(60, 10);
        ModelProjection projection = rotation.Project(128)!;

        // Every vertex of this fixture sits at a different z, so a projection that dropped depth
        // would flatten to one silhouette that happens to move.
        Assert.True(projection.Points.Select(p => p.Depth).Distinct().Count() > 1);
    }

    [Fact]
    public void AnEdgeTooSmallToProjectIntoIsRefusedRatherThanDrawnNonsense()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;

        Assert.Null(rotation.Project(1));
    }

    [Fact]
    public void TheCaptionSaysItIsNotTheSurfaceAndKeepsSayingItWhileItTurns()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;

        string atRest = rotation.Caption;
        rotation.Drag(400, 400);
        string whileDragging = rotation.Caption;

        // The load-bearing fact of this change. A point cloud that stops admitting it is not the
        // surface the moment it starts moving is the one way this feature can mislead, because a
        // turning cloud reads as a solid far more readily than a still one does. The caption is
        // therefore not a function of the angle - it is built once and cannot be swapped out from
        // under a drag, which is a stronger guarantee than asking for the same words twice.
        Assert.Contains("Faces are not decoded", atRest, StringComparison.Ordinal);
        Assert.Equal(atRest, whileDragging);
    }

    [Fact]
    public void TheCaptionNamesWhatWasReadAndWhatWasNotDrawn()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;

        Assert.Contains("6", rotation.Caption, StringComparison.Ordinal);
        Assert.Contains("vertices", rotation.Caption, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("chunk", rotation.Caption, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Faces are not decoded", rotation.Caption, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCaptionAdmitsToDroppedVertices()
    {
        ModelRotation rotation = ModelRotation.Read(Cloud(ModelRotation.PointBudget * 2 + 200))!;

        Assert.Contains("Faces are not decoded", rotation.Caption, StringComparison.Ordinal);
        Assert.Contains(rotation.SamplingNote, rotation.Caption, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCaptionSaysSoWhenTheReaderItselfStoppedEarly()
    {
        // Past ModelPointProjector.MaxPoints of 400,000 the reader stops, which is a different fact
        // from this type's own sampling and cannot be folded into it - the model's own vertex count
        // is then higher than any number the caption can quote. Nothing in the installed game comes
        // near it: the largest of models.arc's 1,797 entries carries 177,705 vertices - so this is the
        // only proof that the sentence is there, and it costs 9.6 MB and about 0.3 s of parsing.
        ModelRotation rotation = ModelRotation.Read(ManyChunks(80_001, 5))!;

        Assert.True(rotation.ReaderTruncated);
        // The reader stopped at its own cap, and that capped count is what the caption quotes as the
        // vertices read - which is precisely why the caption has to say the model has more.
        Assert.Equal(ModelPointProjector.MaxPoints, rotation.VertexCount);
        Assert.True(rotation.DrawnCount <= ModelRotation.PointBudget);
        Assert.Contains("has more vertices than are shown", rotation.Caption, StringComparison.Ordinal);
        Assert.Contains("Faces are not decoded", rotation.Caption, StringComparison.Ordinal);
    }

    [Fact]
    public void TheHintSaysHowToTurnItAndHowToPutItBack()
    {
        ModelRotation rotation = ModelRotation.Read(LShape())!;

        // A drag has no affordance. Without this line the only way to find out that the pane turns
        // is to try it, and without the reset there is no way back to the front view at all.
        Assert.Contains("drag", ModelRotation.Hint, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("double-click", ModelRotation.Hint, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(rotation);
    }
}