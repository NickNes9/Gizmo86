using Gizmo86.Core.Previews;

namespace Gizmo86.Desktop;

// The state behind a click-drag turn of a model preview: the vertices, the two angles a drag has
// reached, and the sentence the pane shows about what is on screen.
//
// Why this is not inside the control that owns the mouse: a drag is a mouse gesture, but "how many
// radians is forty pixels", "how far may the model be tipped", "which vertices get drawn" and "what
// does the user get told" are not gestures. Inside a Control they could only be checked by opening a
// window and moving a pointer; here Gizmo86.Core.Tests constructs them directly, which is how
// ModelRotationTests can assert that a turn changes the picture, that the pitch stops at the poles
// and that the caption still says the model is not the surface while it turns.
//
// Gizmo86.Desktop keeps its view models free of Avalonia for the same reason DesktopReferenceTests
// exists, and this type is in that set: it has no Avalonia type on it and no Avalonia using. It is
// worth saying that it is NOT in Gizmo86.Core, which is where a rotation state of this kind belongs
// by the project's own rule, and where ModelPointProjector and the rest of the model maths already
// live. It sits here because Gizmo86.Core is being edited by other work at the time this was
// written and Core is meant to stay free of the desktop's drag-and-drop vocabulary. Moving this file
// and nothing else is the whole of that debt.
//
// The projection is not re-implemented. ModelPointProjector in Core owns the rotation, the bounds of
// the rotated points and the depth; this type owns the angles a drag produces and which of the
// reader's vertices are handed to it.
public sealed class ModelRotation
{
    // How far a drag turns the model, in radians per pixel. Chosen so that a drag across the preview
    // pane - which is around 300 logical pixels wide at this window size - is a bit over a half
    // turn: enough that the shape is unmistakably seen from the side and from behind, and slow
    // enough that the far side of a model is reachable without losing the pointer off the control.
    // 0.01 rad is 0.573 degrees, so a 314-pixel drag is 180 degrees.
    public const double RadiansPerPixel = 0.01;

    // How far the model may be tipped, in radians. An orthographic projection with no camera has no
    // "above" and no "below" that mean anything - no camera has been found in the format, which is
    // why ModelPointCloud calls its own output a front projection rather than a view - so the model
    // is stopped at the poles and held there. Rolling on past them would put the projection through
    // a singularity and flip the picture over, which reads as a fault rather than as a limit.
    public const float MaxPitch = MathF.PI / 2;

    // How many of the reader's vertices are drawn.
    //
    // Sized by measurement rather than by taste. Across all 1,797 model entries in models.arc on the
    // installed game the vertex counts run from 3 to 177,705, with a median of 99 and a mean of
    // 3,665: 1,729 entries are under 20,000 and only 68 are over it, the largest 19 over 100,000, and
    // none reaches ModelPointProjector.MaxPoints of 400,000. ModelPointProjector.Project over the
    // largest of them, 177,705 points at a 256 edge, measured 23.3 ms per call - so a turn of the
    // biggest model in the game would cost a quarter of a second of work per sixtieth of a second
    // of drag if every vertex were projected, and would allocate four arrays of it each time.
    //
    // 16,384 is therefore both the per-frame budget and the whole of the budget: a projected edge of
    // 256 has 65,536 pixels, so 16,384 points already over-sample the picture by four to one and no
    // further vertex can change what is on screen. It keeps 1,729 of the game's 1,797 models whole
    // and subsamples the 68 heavy ones, and the projection over 16,384 points is about 2.1 ms.
    public const int PointBudget = 16_384;

    // The square the interactive view projects into. Not the pane's size: the pane is whatever the
    // user leaves the splitter at, and the pane already scales what it is given to fit, so
    // projecting at the pane's size would re-allocate the projection on every resize for no gain.
    public const int ProjectedEdge = 256;

    // The sentence about faces, kept as a named constant because it is the one piece of wording in
    // this feature that must not be lost. It is ModelPointPreviewProvider's own, and a turning point
    // cloud reads as a solid far more readily than a still one does - which is exactly the reading
    // this project cannot support, because the index block sits in 1 chunk in a50 and the ordering
    // bound that would tie a block to its chunk fails against the installed game.
    public const string FacesCaveat = "Faces are not decoded, so this is not the model's surface.";

    // How the pane says the picture turns. A drag has no affordance at all: without this line the
    // only way to find out that the pane turns is to try it, and without the reset there is no way
    // back to the front view once it has been turned.
    public const string Hint = "Drag to turn the model; double-click to put it back to the front.";

    private readonly ModelPoint3D[] _points;

    private ModelRotation(
        ModelPoint3D[] points, int vertexCount, int chunkCount, int uvChunks, int stride, bool readerTruncated)
    {
        _points = points;
        VertexCount = vertexCount;
        ChunkCount = chunkCount;
        UvChunks = uvChunks;
        Stride = stride;
        ReaderTruncated = readerTruncated;
    }

    /// <summary>How many vertices the reader read, before any of this type's own capping.</summary>
    public int VertexCount { get; }

    public int ChunkCount { get; }

    /// <summary>Chunks whose UV block is inside the unit square, so the file really textures them.</summary>
    public int UvChunks { get; }

    /// <summary>How many of those vertices are handed to the projector, and therefore drawn.</summary>
    public int DrawnCount => _points.Length;

    /// <summary>Every Nth vertex is drawn when this is above one. One means nothing was dropped.</summary>
    public int Stride { get; }

    public bool IsSampled => Stride > 1;

    /// <summary>
    /// Whether the reader itself stopped early at ModelPointProjector.MaxPoints, which is a
    /// different fact from this type's own sampling and has to be said separately: the model's own
    /// vertex count is then higher than any number this caption can quote.
    /// </summary>
    public bool ReaderTruncated { get; }

    /// <summary>Radians about the vertical axis. Unbounded, because the sine takes care of itself.</summary>
    public float Yaw { get; private set; }

    /// <summary>Radians about the horizontal axis, held inside +/- MaxPitch.</summary>
    public float Pitch { get; private set; }

    /// <summary>
    /// Whether the model is square-on to the viewer, within a tolerance rather than exactly.
    ///
    /// RadiansPerPixel is not a representable binary fraction, so a drag of 120 pixels right and 240
    /// back does not leave zero: it leaves about 2e-7 radians. That is five thousandths of a
    /// hundredth of a degree, far below a pixel at any preview size, and a pane that reported "not the
    /// front view" over it would be making a claim it cannot see. Reset, by contrast, sets exactly
    /// zero, so a reset is exactly the front view.
    /// </summary>
    public bool IsFront => MathF.Abs(Yaw) <= FrontEpsilon && MathF.Abs(Pitch) <= FrontEpsilon;

    private const float FrontEpsilon = 1e-4f;

    /// <summary>
    /// Reads the model's vertices once. Null when the bytes are not a model, which is the answer
    /// rather than an exception: a control handed whatever the pane holds has to be able to ask
    /// without having to catch.
    /// </summary>
    public static ModelRotation? Read(ReadOnlySpan<byte> entry)
    {
        var read = ModelPointProjector.Read(entry);
        if (read is null)
        {
            return null;
        }

        var (source, chunkCount, uvChunks, truncatedByReader) = read.Value;
        int stride = source.Length <= PointBudget ? 1 : (source.Length + PointBudget - 1) / PointBudget;

        // Every Nth vertex, and that is all. A stride drops the reader's own vertices and never adds
        // one that was not there, so a sampled picture is a subset of the real model rather than a
        // plausible-looking stand-in for it. The first is always taken, which keeps the run starting
        // at the model's own first vertex.
        if (stride == 1)
        {
            return new ModelRotation(source, source.Length, chunkCount, uvChunks, 1, truncatedByReader);
        }

        var kept = new ModelPoint3D[(source.Length + stride - 1) / stride];
        int count = 0;
        for (int i = 0; i < source.Length; i += stride)
        {
            kept[count++] = source[i];
        }
        return new ModelRotation([.. kept.AsSpan(0, count)], source.Length, chunkCount, uvChunks, stride, truncatedByReader);
    }

    /// <summary>
    /// Turns the model by the pointer's movement since the last move, in pixels. Yaw and pitch are
    /// in radians, so they go straight into the projector with no conversion at the far end.
    /// </summary>
    public void Drag(double deltaX, double deltaY)
    {
        if (!double.IsFinite(deltaX) || !double.IsFinite(deltaY))
        {
            return;
        }

        Yaw += (float)(deltaX * RadiansPerPixel);
        Pitch = Math.Clamp(Pitch + (float)(deltaY * RadiansPerPixel), -MaxPitch, MaxPitch);

        // A yaw that has been dragged through many turns is left where it is rather than wrapped. It
        // is fed to MathF.Cos and MathF.Sin, which are exact enough over this range, and wrapping it
        // would only hide a number the user might want to see in a readout.
    }

    public void Reset()
    {
        Yaw = 0f;
        Pitch = 0f;
    }

    /// <summary>
    /// Projects at the current angles. Null when the edge is too small to project into, which is
    /// ModelPointProjector's own refusal passed on rather than answered differently here.
    /// </summary>
    public ModelProjection? Project(int edge) => ModelPointProjector.Project(_points, edge, Yaw, Pitch);

    /// <summary>
    /// What the pane says about the picture. Built once at the read and not a function of the
    /// angles, so a drag cannot swap it out from under the user: the sentence is the same one at rest
    /// and at every angle of the turn, which is a stronger guarantee than asking twice for the same
    /// words. The provider's PNG carries the same counts and the same faces caveat for the cases
    /// this type is not asked about - the thumbnail grid, which has no pointer.
    /// </summary>
    public string Caption =>
        $"{VertexCount:N0} vertices in {ChunkCount:N0} chunks, drawn as points. " +
        $"{UvChunks:N0} chunks have usable UVs. " +
        (ReaderTruncated
            ? $"Reading stopped at {VertexCount:N0}, so this model has more vertices than are shown. "
            : "") +
        (SamplingNote.Length == 0 ? "" : SamplingNote + " ") +
        FacesCaveat;

    /// <summary>
    /// What was dropped, or empty when nothing was. Empty rather than "nothing was dropped" so a
    /// caption for a small model does not carry a sentence about an absence.
    /// </summary>
    public string SamplingNote => IsSampled
        ? $"Every {Stride:N0} vertex is drawn ({DrawnCount:N0} of {VertexCount:N0}), so a turn stays responsive."
        : string.Empty;
}