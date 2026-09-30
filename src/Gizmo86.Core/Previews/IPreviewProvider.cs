using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Previews;

// What a provider is asked to render: the entry's own bytes, the entry's own name in its archive
// (the format's label is Format.Name, which is a different string), and what the content probe
// made of those bytes. The format travels in rather than being re-probed, so the provider decodes
// exactly the bytes the caller was shown a classification for - and a name comes with them,
// because a preview pane that reports "undecodable" is only useful next to the entry it is
// talking about.
//
// Bytes are a ReadOnlyMemory rather than a ReadOnlySpan because LoadAsync is asynchronous: a
// span cannot outlive the call that produced it, while memory can be held by the continuation
// the codec work runs on. One built over a byte[] is also a view rather than a copy, so handing
// a provider a large payload does not clone it.
public sealed record PreviewRequest(ReadOnlyMemory<byte> Bytes, string Name, AssetFormat Format);

// The seam between a decoded asset and a pane that can draw it. PreviewResult crosses it as PNG
// bytes plus two dimensions, so a pane needs no decoded image type out of Core and the seam can
// be exercised with no UI in the loop. Core does carry the codecs' own types - TxflTexture,
// BmpImage, GreyscaleImage - but none of them is named on this interface.
//
// CanPreview cannot decode, because it answers about a whole catalog: the installed PC game's
// twenty .arc files, sixteen of which parse, hold 16,322 entries between them, and a decode per
// answer would be a whole-catalog decode. So the answer is a function of format.Kind and of
// nothing else, and AssetFormat being a record over the probe's own words is the reason to be
// careful with the other two members, because both are per entry. Detail on a TXFL entry is that
// entry's interior name, dimensions and pixel format, or the header's own error message when the
// header will not parse.
//
// Name is not stable across a kind either: the detector returns AssetKind.Texture under two
// names, "TXFL texture", and "GameCube TXFL texture" for the GameCube LFXT magic. Keying on one
// of them answers about a label rather than about a kind, and on this install that costs nothing
// only because the build ships one magic - all 1,703 of its Texture entries carry
// "TXFL texture" and none carries the GameCube name.
//
// The mirror of that is the hazard worth stating. Kind cannot separate LFXT from TXFL either,
// both being AssetKind.Texture, so a provider keying on Kind claims a GameCube entry and
// LoadAsync then returns Undecodable. That is the right answer from a codec that reads the PC
// format only - TxflHeader.Parse throws on LFXT and its message names the magic it found - so a
// format the codec cannot read is reported rather than hidden, which is what the Undecodable
// case exists for, and a per-entry label is the wrong axis to key on at all.
//
// The same holds one kind over, and it is the case the shipped provider actually has: the
// detector returns AssetKind.Image for a PNG signature, so an image-shaped entry is claimed and
// the codec reads a bitmap and an 8-bit greyscale Targa and no more. It arrives as Undecodable
// rather than as Failed, because Failed means claimed work went wrong and this is a claimed
// format the decoder refused - a distinction a pane has to be able to make, since one of the two
// reaches a title that says the user's file could not be read.
//
// LoadAsync is the method that does the decoding, and it returns an outcome rather than
// throwing, so one unreadable entry cannot take the list down with it. The one thing it does
// throw on is a null request, synchronously and before any task exists: that is a caller bug
// rather than anything about the bytes, and a provider that reported it as an outcome would be
// reporting a fault in its own caller as a fault in a file.
public interface IPreviewProvider
{
    bool CanPreview(AssetFormat format);

    Task<PreviewResult> LoadAsync(PreviewRequest request, CancellationToken cancellationToken);
}
