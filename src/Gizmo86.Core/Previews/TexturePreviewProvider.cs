using System.Buffers.Binary;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Images;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Previews;

// The one provider the catalog browser renders through: a game texture, or one of the four
// standalone images, decoded and handed back as PNG bytes plus two dimensions. The seam is
// IPreviewProvider and the outcome is a PreviewResult, so a pane needs no decoded image type out of
// Core and every case below can be exercised with no UI in the loop.
//
// Three decisions are worth stating where they are made rather than in a document nobody opens.
//
// CanPreview keys on format.Kind and on nothing else. Name and Detail are the probe's words for one
// entry - a texture's interior name, its dimensions, its pixel format, or a refusal message - and
// answering about either would answer about a label rather than about a kind. The cost of that is
// stated where it is paid: Kind does not separate a PC "TXFL" from a GameCube "LFXT", both being
// AssetKind.Texture, so this provider claims the second and LoadAsync then returns Undecodable
// naming the magic it found. That is the right answer from a codec that reads the PC format only,
// and reporting it is what the Undecodable case is for.
//
// The two image decoders are told apart by the leading bytes rather than by the format's Name,
// because the request already carries a classification the caller was shown and re-deriving one
// from a label would put a per-entry string on the path. Kind picks the family - Texture goes to
// the texture codec, Image to the one below - and the bytes pick the variant inside the image
// family. The classification is not re-probed with AssetFormatDetector: IPreviewProvider says the
// format travels in rather than being re-probed, and re-probing would be a second opinion about
// bytes somebody has already read.
//
// The work runs off the calling thread. A full-size preview of a 512x512 texture is tens of
// milliseconds and a thumbnail at the 128px bound is single-digit, so a pane that ran either on
// the thread that owns the tree would stop drawing for every entry the user scrolls past; both
// cases run the same decode, so the ratio between them is the difference in encode - about eight
// to one, which is what the bound is for.
//
// **Two measurement sets exist for this figure and they are not reconciled.** Commit 9d28500
// recorded, for native_athlete_torso over three sessions of five warm runs, medians of 65.8, 71.0
// and 79.9 ms full-size (samples 43.6-90.7 ms) and 5.1, 6.4 and 6.9 ms at 128px, and those are
// what README § The Game Data tab, ROADMAP ticket 3f and design spec § Measured carry. Commit
// 430428f recorded, for the same texture and the same shape of run, medians of 63.9, 38.4 and
// 37.8 ms (samples 37.5-79.0 ms) and 7.8, 4.7 and 4.6 ms at 128px, and cited the README and the
// spec as their source. They are two sessions of one procedure rather than one figure recorded
// twice, they cannot both be the same run, and neither was re-measured afterwards - so neither is
// "the" figure and a regression has to be judged against the set it was measured against, since
// they differ by up to 2x. What both agree on is the order of magnitude, which is all the
// decision above rests on.
public sealed class TexturePreviewProvider : IPreviewProvider
{
    // The bound the design spec chose for a grid card, which is why it is a constant here rather
    // than a number the view model invents: docs/superpowers/specs/
    // 2026-09-29-catalog-browser-texture-previews-design.md fixes it at 128 to cover the largest
    // thumbnail display and the 96px grid card without upscaling. A provider is built at either
    // this bound or at FullSizeEdge, so a thumbnail and a full-size view are the same code path
    // with a different argument.
    public const int ThumbnailEdge = 128;

    // A bound no image reaches, which is what makes the full-size case the encoder's own
    // pass-through rather than a second code path: ThumbnailEncoder returns the source pixels
    // unchanged when both edges already fit inside the bound, and every image fits inside this one.
    public const int FullSizeEdge = int.MaxValue;

    // A PNG's IHDR is the first chunk after the 8-byte signature, and a chunk begins with a 4-byte
    // length and a 4-byte type, so the width and height it carries as two big-endian 32-bit values
    // sit at 16 and 20. Those are the offsets the repository's own reader parses at
    // (TestPngReader.Read), and the tests cross-check every reported pair against an independent
    // decode of the same bytes, so a wrong offset here fails rather than reporting a plausible
    // number.
    private const int PngWidthOffset = 16;
    private const int PngHeightOffset = 20;

    // A Targa header opens with two fixed bytes: the length of the id field, and the colour map
    // type. AssetFormatDetector.InspectTarga declines any second byte above 1, which is the same
    // rule, and GreyscaleImage.Decode requires the first to be 0 and reads its levels from offset
    // 18 or not at all. A payload opening 0, 0 or 0, 1 is therefore handed to that decoder, which
    // owns every field after them and produces the message when it will not read one.
    private const int TargaIdLengthOffset = 0;
    private const int TargaColourMapTypeOffset = 1;
    private const byte HighestDefinedColourMapType = 1;

    // A bitmap's two magic bytes, and the shortest payload on which they can be compared at all.
    private const byte BitmapMagicFirst = (byte)'B';
    private const byte BitmapMagicSecond = (byte)'M';
    private const int MagicLength = 2;

    // How many leading bytes a refusal names: the width of the four bytes a texture opens with, and
    // of the four a zip does, so a refusal can quote either whole rather than half of one.
    private const int NamedLeadBytes = 4;

    private readonly int _maxEdge;

    public TexturePreviewProvider(int maxEdge = FullSizeEdge)
    {
        // Refused here rather than left to ThumbnailEncoder, because a bound below 1 would fail on
        // every load rather than at the call that got it wrong.
        ArgumentOutOfRangeException.ThrowIfLessThan(maxEdge, 1);
        _maxEdge = maxEdge;
    }

    public int MaxEdge => _maxEdge;

    public bool CanPreview(AssetFormat format) => format.Kind is AssetKind.Texture or AssetKind.Image;

    public Task<PreviewResult> LoadAsync(PreviewRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Already complete, so a catalog does not queue a task per entry to find out that most of
        // them have no preview. The 16,322 here is the installed game's entry count, summed over
        // the sixteen archives that parse on 2026-09-30 and pinned by LiveAssetKindCensusTests.
        if (!CanPreview(request.Format))
            return Task.FromResult(Unsupported());

        // Measured, because the two obvious ways to honour the token are not the same: handed an
        // already-cancelled token, Task.Run returns a task still in WaitingToRun, which the
        // scheduler cancels only when it reaches the work item, while Task.FromCanceled returns
        // one already in the Canceled state. The pre-check below is what makes the caller's await
        // prompt, and the token on Task.Run is what stops a cancel arriving between the two from
        // queueing the delegate at all. Either way the delegate never runs, and a caller awaiting
        // the task sees an OperationCanceledException rather than a result saying the work failed:
        // a cancel the user asked for is not a broken asset, and reporting it as one would put a
        // false error in a pane.
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<PreviewResult>(cancellationToken);

        return Task.Run(() => Render(request, cancellationToken), cancellationToken);
    }

    private PreviewResult Render(PreviewRequest request, CancellationToken cancellationToken)
    {
        // Before the decode and again before the encode, and outside the try below both times: the
        // catch that turns a failed read into Failed would otherwise report a cancel as a broken
        // file. A cancel that arrived before the call never reaches this far - the pre-check in
        // LoadAsync hands back an already-cancelled task, and that is the case the tests pin.
        //
        // Neither of these two checks is observed by the suite: deleting both of them left every
        // case in it passing, measured on 2026-09-30. The reason is structural rather than a gap in
        // a fact. The three decoders take a span and no token, so there is nothing between the two
        // checks to cancel from, and a cancel issued on the calling thread immediately after the
        // call was observed to beat the pool thread to its first instruction in every run tried -
        // which is how a fact asserting the mid-flight behaviour came to pass with both of these
        // checks deleted, and why that fact was removed rather than kept. They stay because the
        // grid cancels a pending decode when a cell scrolls out of view, and a full-size preview of
        // a 512x512 texture is tens of milliseconds of work - every set of medians measured for it
        // is tens, whether it is the 65.8, 71.0 and 79.9 ms the README carries or the 63.9, 38.4
        // and 37.8 ms this file's own comment above records, and that disagreement is not settled
        // - which is worth abandoning when the cell it was for has gone: a decision about what this
        // provider is for, not a claim a test proves.
        cancellationToken.ThrowIfCancellationRequested();

        byte[] rgba;
        int width;
        int height;
        try
        {
            if (request.Format.Kind is AssetKind.Texture)
            {
                var texture = XboxXprTextureReader.HasMagic(request.Bytes.Span)
                    ? XboxXprTextureReader.Read(request.Bytes.Span).Decode()
                    : TxflCodec.Decode(request.Bytes.Span);
                rgba = texture.Rgba32;
                width = texture.Header.Width;
                height = texture.Header.Height;
            }
            else
            {
                // The other kind CanPreview admits. Unreachable with any other: LoadAsync has
                // already refused those, and this type is sealed, so there is no caller that got
                // past CanPreview with a format this will not render.
                if (!TryDecodeImage(request.Bytes.Span, out rgba!, out width, out height))
                    return Undecodable(NotDecodable(request.Bytes.Span));
            }
        }
        catch (TxflException error)
        {
            return Undecodable(error.Message);
        }
        catch (BmpFormatException error)
        {
            return Undecodable(error.Message);
        }
        catch (GreyscaleFormatException error)
        {
            return Undecodable(error.Message);
        }
        catch (Exception error)
        {
            // Whatever else went wrong after a format was claimed: a payload too large to hold, a
            // read that threw, or a defect in a decoder above this line. Failed is the case for a
            // claimed format whose work went wrong, and the message is the caught one rather than a
            // summary of it, so a pane can show what actually happened.
            return Failed(error.Message);
        }

        cancellationToken.ThrowIfCancellationRequested();

        // The only encode. ThumbnailEncoder passes an image that already fits the bound straight
        // through, so the full-size case and the thumbnail case are this one call, and the pixels
        // are the decoders' own either way.
        return Ready(ThumbnailEncoder.Encode(rgba, width, height, _maxEdge));
    }

    // The two image decoders, told apart by the leading bytes. A bitmap opens "BM"; a Targa
    // container opens with the two fixed fields above. Nothing else here is consulted, so a
    // payload that is neither is not mis-routed to a decoder that would refuse it for a reason
    // about a field further in.
    //
    // False rather than an exception, because "no decoder here reads these bytes" is the expected
    // answer for a whole family rather than a fault: AssetFormatDetector calls a PNG an Image and
    // CanPreview claims every Image - it has to, keying on anything finer means keying on a
    // per-entry label - and this build reads a bitmap and an 8-bit greyscale Targa. Reporting
    // that as Failed would reach the pane's default branch and be titled "Could not be read",
    // which is a claim about the user's file rather than about what this build can show.
    private static bool TryDecodeImage(ReadOnlySpan<byte> file, out byte[] rgba, out int width, out int height)
    {
        rgba = [];
        width = 0;
        height = 0;

        if (file.Length < MagicLength)
            return false;

        if (file[0] == BitmapMagicFirst && file[1] == BitmapMagicSecond)
        {
            var bitmap = BmpImage.Decode(file);
            rgba = bitmap.Rgba;
            width = bitmap.Width;
            height = bitmap.Height;
            return true;
        }

        if (file[TargaIdLengthOffset] == 0 && file[TargaColourMapTypeOffset] <= HighestDefinedColourMapType)
        {
            var greyscale = GreyscaleImage.Decode(file);
            rgba = LevelsToRgba(greyscale);
            width = greyscale.Width;
            height = greyscale.Height;
            return true;
        }

        return false;
    }

    // One level byte a pixel, written into all three colour channels with an opaque alpha. A level
    // has exactly one inverse - itself - whereas only a pixel whose three channels are equal
    // collapses back to a level at all, so this is the one expansion that does not lose anything,
    // and it is the expansion the preview pane needs because it draws one pixel type.
    //
    // No gamma, no inversion, and no reordering: the levels are written in the order the decoder
    // returns them, which is the only order this provider knows anything about. Which way up the
    // game draws these rows is not settled - docs/formats/arc.md records it as open question 6,
    // because a decoder and a writer agreeing on the wrong order still round-trip exactly - so a
    // flip added here would be a guess wearing the costume of a fix.
    private static byte[] LevelsToRgba(in GreyscaleImage image)
    {
        var rgba = new byte[image.Levels.Length * 4];
        for (int i = 0; i < image.Levels.Length; i++)
        {
            byte level = image.Levels[i];
            rgba[i * 4 + 0] = level;
            rgba[i * 4 + 1] = level;
            rgba[i * 4 + 2] = level;
            rgba[i * 4 + 3] = 0xFF; // a level is a colour, not a coverage, so the pixel is opaque
        }
        return rgba;
    }

    // The edges are read back out of the PNG rather than recomputed from the bound. ThumbnailEncoder
    // returns bytes alone and its scale is a rule this provider cannot see, so a second copy of
    // that arithmetic here would be free to drift; PreviewResult promises the edges of Png, so they
    // are taken from the image that was actually produced.
    private static PreviewResult Ready(byte[] png)
    {
        int width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(PngWidthOffset));
        int height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(PngHeightOffset));
        return new PreviewResult(PreviewResultKind.Ready, png, width, height, null);
    }

    // The three non-Ready outcomes, one construction each and nowhere else. A record cannot enforce
    // the pairing PreviewResult's own comment states, and a consumer switching on Kind has to be
    // able to trust that the fields a case does not carry are null rather than zero.
    private static PreviewResult Undecodable(string decoderMessage) =>
        new(PreviewResultKind.Undecodable, null, null, null, decoderMessage);

    private static PreviewResult Unsupported() =>
        new(PreviewResultKind.Unsupported, null, null, null, null);

    private static PreviewResult Failed(string message) =>
        new(PreviewResultKind.Failed, null, null, null, message);

    // Names what the payload holds as well as what was wanted, because the classification and the
    // bytes disagree and a pane showing this has to be able to say so: it is handed a format that
    // was claimed, and the honest report is that the bytes behind it are not what the claim was
    // about. The hex is the leading bytes, or the whole payload when it is shorter than that, and
    // an empty payload says so rather than describing a byte that is not there.
    private static string NotDecodable(ReadOnlySpan<byte> file)
    {
        int length = file.Length;
        string opening = length == 0
            ? "The payload is empty"
            : $"The payload's leading bytes are 0x{Convert.ToHexString(file[..Math.Min(length, NamedLeadBytes)])}";
        return $"This provider decodes a bitmap and an 8-bit greyscale Targa, and these {length} bytes are neither. {opening}, which is not the \"BM\" a bitmap opens with, and not the zero id length and a colour map type of 0 or {HighestDefinedColourMapType} a Targa header opens with.";
    }
}
