namespace Gizmo86.Core.Export;

// One file the exporter wrote, and the archive entry it came from. Every field is part of the
// manifest's byte-exact contract, so the shapes below are the format: changing a name, an
// order, or a nullability changes the JSON and breaks every consumer that pins the bytes.
public sealed record ExportArtifact(
    // The asset category the entry was filed under, e.g. "Textures".
    string Category,

    // The archive file the entry was read from, e.g. "textures.arc" - a name, never a path.
    string Archive,

    // The entry's exact stored name. A CRC token is an identity, not a name: an entry with no
    // name has no name here either, and never a synthetic stand-in that looks like one.
    string EntryName,

    // The format of the written file: one of the ExportConversions.Format* values.
    string Format,

    // Where the file was written relative to the export root, as "Category/name.ext" with '/'
    // on every platform, so a manifest written on Windows reads the same on Linux.
    string RelativePath,

    // Size of the written file in bytes, not the size of the archive entry.
    long Size,

    // SHA-256 of the written file, 64 lowercase hex. This is the identity of the output: a
    // consumer re-hashes a file and matches it against this.
    string Sha256,

    // The archive entry's stored CRC, 8 uppercase hex, kept for identity only. It is never
    // resolved to a name and never a substitute for Sha256.
    //
    // An artifact copied from a file that is not an archive has no entry table and so no stored
    // CRC, and the column is not nullable, so those artifacts carry the CRC-32 of the copied
    // file's own bytes instead - CRC-32/ISO-HDLC over the whole file, not an archive's field. A
    // reader must not compare it against an archive's entry table: the file is the archive it
    // came from, and the value is a checksum of the file rather than of an entry within one.
    string StoredCrc,

    // The conversion that produced this file, or null when the archive bytes were copied raw.
    // Null is a statement - "no conversion" - so it is written, not omitted.
    string? Conversion,

    // Was true only for JPEG, and only when at least one decoded pixel had alpha below 255, so
    // a lossy format's inability to carry transparency was visible in the manifest rather than
    // discovered later. JPEG is gone and PNG carries alpha, so the field now carries a constant
    // false on every artifact. It stays because the WRITTEN field set is frozen, not because a
    // reader needs it: the serializer always emits it, ExportManifestJsonTests pins its position
    // in the bytes, and a manifest omitting it still parses - the bool would default to false.
    bool AlphaDropped);
