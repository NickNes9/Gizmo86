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

// One preview outcome, named. Png is null wherever the outcome is not a rendered image and
// Detail is null where there is nothing to say, which is what tells a format nobody claims
// apart from one a decoder refused, and both of those apart from a failure. Width and Height
// are 0 rather than null where there is no image, so a caller can read them without a null
// check and get a size that cannot be mistaken for a real one.
public sealed record PreviewResult(
    PreviewResultKind Kind,
    byte[]? Png,
    int Width,
    int Height,
    string? Detail);
