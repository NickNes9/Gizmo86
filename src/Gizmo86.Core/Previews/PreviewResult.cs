namespace Gizmo86.Core.Previews;

// The four ways a preview can end, kept apart because a browser pane says a different thing
// about each of them. Only the first carries an image.
public enum PreviewResultKind
{
    // Decoded, and Png holds a PNG of Width x Height pixels.
    Ready,

    // The bytes are a format a provider claims, and the decoder refused them. Detail is the
    // decoder's own message, not a restatement of it, so a user is told what is wrong with the
    // file rather than only that the file is broken.
    Undecodable,

    // Nothing claimed the format. This is the majority of the catalog by entry count, and it is
    // an honest "no preview available" rather than an error, because a file the tool cannot
    // show is not a file the tool has failed on.
    Unsupported,

    // A provider claimed the format and the work still went wrong - a read that threw, a
    // payload that would not fit in memory. Detail is the message of whatever was caught.
    Failed,
}

// One preview outcome, named. What each field means follows from Kind, and null is how a field
// says it has nothing to say rather than carrying a placeholder a consumer could mistake for a
// value:
//   Ready        - Png, Width and Height all non-null; Detail null, there is nothing to explain
//                  about a success. Width and Height are the edges of Png.
//   Undecodable  - all three null; Detail is the decoder's message.
//   Unsupported  - all four null: no image because no preview was attempted, and no Detail
//                  because nobody failed - there was simply nothing to render.
//   Failed       - Png, Width and Height null; Detail is the caught message.
// Nothing enforces that pairing at construction - a record cannot - so it is stated here, and
// nothing in Core constructs one yet. Nullability is still the mechanism worth having: a
// consumer switching on Kind still has to decide what a missing field means instead of reading
// a 0 that is indistinguishable from a real width.
public sealed record PreviewResult(
    PreviewResultKind Kind,
    byte[]? Png,
    int? Width,
    int? Height,
    string? Detail);
