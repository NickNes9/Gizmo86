namespace Gizmo86.Core.Assets;

public enum AssetKind
{
    Unknown,
    Texture,
    Image,
}

// The outcome of a cheap content probe of a file's or archive entry's leading bytes.
// Name is a short human label; Detail carries what the probe could cheaply learn
// (e.g. TXFL dimensions, pixel format, and interior name).
public sealed record AssetFormat(AssetKind Kind, string Name, string? Detail);
