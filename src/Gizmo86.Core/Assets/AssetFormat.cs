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
//
// Extension is a DISPLAY suffix, and that distinction is the whole point of it being separate from
// the name. 16,322 archive entries carry no extension at all - TXFL is a four-byte magic, not a
// suffix - so a browser listing shows `quickclaw_body` for a texture and `systemfont` for a font and
// the reader has to open each one to learn what it is. Rendering `quickclaw_body.txfl` makes the list
// scannable without asserting anything new about the bytes.
//
// It is never written to a file name. Exports carry the game's own names verbatim, the thumbnail
// cache keys on the stored name, and docs/formats/txfl.md states the rule this must not break: a
// format is never inferred from a name and a name is never invented from a format on disk.
public sealed record AssetFormat(AssetKind Kind, string Name, string? Detail)
{
    // Empty for every family that has no file extension of its own, which on this install is most of
    // them: scripts, shaders, models, animations, datasets and particles are proprietary payloads the
    // game loads by table, not by suffix, so there is no honest suffix to show. Those rows keep the
    // bare name and the format column beside them says what they are.
    public string Extension => Name switch
    {
        "TXFL texture" => ".txfl",
        "GameCube TXFL texture" => ".lfxt",
        "RIFF/WAVE audio" => ".wav",
        "BMP image" => ".bmp",
        "PNG image" => ".png",
        "Bink media" => ".bik",
        "PlayStation 2 ICN model" => ".icn",
        "Xbox XPR0 texture" => ".xbx",
        _ => string.Empty,
    };
}
