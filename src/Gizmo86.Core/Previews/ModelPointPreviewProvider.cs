using Gizmo86.Core.Assets;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Previews;

// Renders a model entry as a point cloud.
//
// Claims AssetKind.Model and nothing else. It deliberately does not claim AssetKind.Data, which is
// what an archive entry such as a datasets.arc bundle reports, because that kind covers every
// archive entry in the game and claiming it would make this the preview for all of them.
//
// The detail line states what was drawn and what was not. A model preview that quietly omitted faces
// would read as "this is the shape of the model", which is false - the surface is exactly the part
// that could not be read.
public sealed class ModelPointPreviewProvider : IPreviewProvider
{
    private readonly int _maxEdge;

    public ModelPointPreviewProvider(int maxEdge) => _maxEdge = maxEdge;

    public bool CanPreview(AssetFormat format) => format.Kind is AssetKind.Model;

    public Task<PreviewResult> LoadAsync(PreviewRequest request, CancellationToken cancellationToken) =>
        Task.Run(() => Render(request.Bytes.Span, _maxEdge), cancellationToken);

    internal static PreviewResult Render(ReadOnlySpan<byte> entry, int maxEdge)
    {
        ModelPointCloudData? cloud = ModelPointCloud.From(entry, maxEdge);
        if (cloud is null)
        {
            return new PreviewResult(
                PreviewResultKind.Undecodable, null, null, null, "model vertices");
        }

        // White page, dark points. A point cloud has no alpha story worth telling.
        byte[] rgba = new byte[cloud.Width * cloud.Height * 4];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = 255;
            rgba[i + 1] = 255;
            rgba[i + 2] = 255;
            rgba[i + 3] = 255;
        }
        foreach (ModelPoint p in cloud.Points)
        {
            int at = ((cloud.Height - 1 - p.Y) * cloud.Width + p.X) * 4;
            rgba[at] = 32;
            rgba[at + 1] = 36;
            rgba[at + 2] = 48;
            rgba[at + 3] = 255;
        }

        byte[] png = PngWriter.Encode(cloud.Width, cloud.Height, rgba);
        string detail =
            $"{cloud.VertexCount:N0} vertices in {cloud.ChunkCount:N0} chunks, drawn as points. " +
            $"{cloud.UvChunks:N0} chunks have usable UVs. " +
            (cloud.PointsTruncated
                ? $"First {cloud.Points.Count:N0} points shown; this model has more. "
                : "") +
            "Faces are not decoded, so this is not the model's surface.";
        return new PreviewResult(PreviewResultKind.Ready, png, cloud.Width, cloud.Height, detail);
    }
}