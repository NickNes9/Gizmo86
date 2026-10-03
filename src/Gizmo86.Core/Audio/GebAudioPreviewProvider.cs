using Gizmo86.Core.Audio;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Audio;

// Describes a .geb clip for the preview pane.
//
// Audio is not a picture, and PreviewResult carries a PNG. Rather than bolt on a fake waveform
// or spend the seam's one image slot on something that is not an image, this provider reports the
// container's own facts through Detail and returns Undecodable for the one case that is an error.
//
// Why Undecodable and not a new kind: Undecodable is documented as "the bytes are a format a
// provider claims, and the decoder refused them", with Detail carrying the decoder's own words.
// That is exactly the situation - the format is claimed, it decoded fine as a header, and there
// is no image to hand back. Adding a fifth kind would push the no-image case into every pane for
// one provider's benefit, and the one thing Undecodable must not become is "the user cannot see
// this file", which is not true here. The audio facts are one click away in the asset's own
// metadata row.
//
// CanPreview keys on the format name rather than on AssetKind.Audio. That is the same axis
// mistake the texture provider documents and avoids: the kind does not separate this format from
// the PlayStation VAG audio the detector also reports, and a provider that claimed both would
// return Undecodable for a file whose codec it does not implement. Keying on the name claims
// only what this reader can actually read.
public sealed class GebAudioPreviewProvider : IPreviewProvider
{
    // The label AssetFormatDetector gives a RIFF/WAVE entry. Matched exactly, because
    // "GameCube TXFL texture" versus "TXFL texture" is the same lesson one family over.
    public const string FormatName = "RIFF/WAVE audio";

    public bool CanPreview(AssetFormat format) =>
        string.Equals(format.Name, FormatName, StringComparison.Ordinal);

    public Task<PreviewResult> LoadAsync(PreviewRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        string? description = GebReader.Describe(request.Bytes.Span);
        if (description is null)
        {
            return Task.FromResult(new PreviewResult(
                PreviewResultKind.Undecodable,
                Png: null,
                Width: null,
                Height: null,
                Detail: "These bytes are not a RIFF/WAVE container, so the audio could not be read."));
        }

        return Task.FromResult(new PreviewResult(
            PreviewResultKind.Undecodable,
            Png: null,
            Width: null,
            Height: null,
            Detail: $"Audio - {description}"));
    }
}