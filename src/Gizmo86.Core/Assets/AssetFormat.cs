namespace Gizmo86.Core.Assets;

// A file's kind, as distinct from a file extension. The game's archive categories do not name
// kinds - sounds.arc holds cue definitions rather than waveforms - and only 33 of 16,322 entry
// names contain a dot, so an extension read off a name would be invented. See
// docs/formats/assets.md.
public enum AssetKind
{
    Unknown,
    Texture,
    Image,
    Model,
    Geometry,
    Audio,
    Script,
    Font,
    Data,
    Video,
}

// The outcome of a cheap content probe of a file's or archive entry's leading bytes.
// Name is a short human label; Detail carries what the probe could cheaply learn
// (e.g. TXFL dimensions, pixel format, and interior name).
public sealed record AssetFormat(AssetKind Kind, string Name, string? Detail);
