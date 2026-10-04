using Gizmo86.Core.Audio;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Previews;

// Chooses the provider for a format.
//
// The browser holds one provider at a time - CatalogViewModel builds it once and reuses it - so
// routing has to happen per call rather than at construction, or audio would never be previewable
// while a texture happened to be selected.
//
// The fallback is TexturePreviewProvider rather than a "nothing claims this" value, because that
// provider already claims every non-audio kind the detector can report and already answers
// Unsupported for what it cannot decode. Routing to it therefore preserves the existing wording
// for every format that behaves as it did before this existed, which is the point: adding audio
// must not change what a model entry says.
//
// Audio is keyed on the format name, not on AssetKind.Audio, for the reason
// GebAudioPreviewProvider states - the kind also covers the PlayStation VAG format, whose codec
// this project does not have.
public static class PreviewProviderRouter
{
    public static IPreviewProvider Select(AssetFormat format, int maxEdge = TexturePreviewProvider.FullSizeEdge)
    {
        ArgumentNullException.ThrowIfNull(format);

        if (string.Equals(format.Name, GebAudioPreviewProvider.FormatName, StringComparison.Ordinal))
        {
            return new GebAudioPreviewProvider();
        }

        // Models before the texture fallback, because TexturePreviewProvider claims every
        // non-audio kind and would otherwise answer "unsupported" for a model entry.
        if (format.Kind is AssetKind.Model)
        {
            return new ModelPointPreviewProvider(maxEdge);
        }

        return new TexturePreviewProvider(maxEdge);
    }
}