using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Previews;

// What a provider is asked to render: the entry's own bytes, the name a person would recognise
// it by, and what the content probe made of it. The format is the request's own claim, passed
// in rather than re-probed, so the provider decodes the bytes the caller was shown a
// classification for - and a name, because a preview pane that reports "undecodable" is only
// useful next to the entry it is talking about.
//
// Bytes are a ReadOnlyMemory rather than a ReadOnlySpan because LoadAsync is asynchronous: a
// span cannot outlive the call that produced it, while memory can be held by the continuation
// the codec work runs on. It is also a view rather than a copy, so handing a provider a
// possibly large payload does not clone it.
public sealed record PreviewRequest(ReadOnlyMemory<byte> Bytes, string Name, AssetFormat Format);

// The seam between a decoded asset and a pane that can draw it. Core holds this interface and
// not any image type, so a preview is bytes plus dimensions and stays testable without a UI.
//
// CanPreview has to answer without decoding, because it is asked once per entry while a list
// is being built and the catalog holds 16,322 of them. LoadAsync is the method that does the
// decoding, and it returns an outcome rather than throwing, so one unreadable entry cannot take
// the list down with it.
public interface IPreviewProvider
{
    bool CanPreview(AssetFormat format);

    Task<PreviewResult> LoadAsync(PreviewRequest request, CancellationToken cancellationToken);
}
