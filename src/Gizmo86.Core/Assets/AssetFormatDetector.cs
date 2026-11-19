using System.Buffers.Binary;
using System.Text;
using Gizmo86.Core.Models;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Assets;

// Classifies a file or archive entry from its leading bytes alone, so entries with no extension
// are still labelled correctly inside an arc listing. Kept deliberately small: every recognizer
// added here must stay strictly cheaper than decoding the whole asset and must never throw on
// arbitrary input - callers probe thousands of entries at once.
//
// The order of the checks matters. Specific magic numbers are tried before the two structural
// heuristics, because a texture whose interior name happens to begin with its entry name is still
// a texture, and reporting it as a name-led script would be a worse answer than a specific one.
// The two image header rules sit with the specific ones and above the heuristics for the same
// reason, and their placement in that group is measured rather than tidied - see Detect.
public static class AssetFormatDetector
{
    // The TXFL header is 4 magic + NUL-terminated name + 20 fixed bytes. 256 covers names
    // up to 231 bytes (real game names run ~14-19) while still being a bounded probe.
    public const int ProbeLength = 256;

    // A models.arc entry begins with six zero bytes and then an internal display name. The name
    // is short in practice, so the field is bounded rather than scanning to the first NUL.
    private const int ModelNameOffset = 6;
    private const int MaximumModelNameLength = 96;

    // A bitmap's 14-byte file header is a 2-byte magic, a 4-byte declared size, 4 bytes the
    // format leaves undefined, and a 4-byte offset to the pixels, so the DIB header follows at 14.
    // A Targa's header is 18 bytes and carries no magic at all: an id length, a colour map type
    // and an image type, then the colour map's origin, length and depth, then the image's two
    // origins, then width at 12, height at 14, pixel_depth at 16 and the descriptor at 17.
    private const int BmpInfoHeaderOffset = 14;
    private const int TargaHeaderLength = 18;

    // The 40-byte BITMAPINFOHEADER's fields this file reads end with biCompression's four bytes at
    // offset 30, so a probe of 34 bytes is the shortest that carries all of them. Below that the
    // header has been declared but is not there to be read, which is the same position the Targa
    // rule is in below TargaHeaderLength. The header itself does not end there: its own eleven
    // fields run to 54, and 34 is this rule's floor rather than the format's.
    private const int BmpInfoHeaderReadLength = 34;

    // The two biCompression values the format defines as carrying a compressed stream rather than
    // rows of pixels, and the only two it pairs with a biBitCount of 0. The numbers are the SDK's
    // own, read 2026-09-30 from the "constants for the biCompression field" block in wingdi.h as
    // published at generation/WinSDK/RecompiledIdlHeaders/um/wingdi.h in github.com/microsoft/
    // win32metadata: BI_RGB 0, BI_RLE8 1, BI_RLE4 2, BI_BITFIELDS 3, BI_JPEG 4, BI_PNG 5. That
    // header defines those six and no other, so there is no compression 6 for this rule to exempt,
    // and the 3 that an earlier revision of this file used here is BI_BITFIELDS - uncompressed
    // pixels with colour masks. The pairing with a zero bit count is Microsoft Learn's
    // BITMAPV5HEADER bV5BitCount table, which gives 0 the meaning "specified or implied by the
    // JPEG or PNG file format". Neither game bitmap uses any of these - both declare 24 beside
    // compression 0 - so nothing in this file measures them.
    private const int BiJpegCompression = 4;
    private const int BiPngCompression = 5;

    // A geometry chunk opens with a bone-matrix dword run, a terminator, then a vertex count.
    // The bound mirrors what the two independent Blender importers accept.
    private const int MaximumVertexCount = 4000;

    // The type tag shared by quickdat, scripts and audiostr. Measured range across all three is
    // 1..43, and 64 is a generous ceiling; anything larger is an offset that happens to be small.
    private const uint MaximumScriptTag = 64;

    private const uint TxflMagic = 0x4C465854;
    private const uint GameCubeTxflMagic = 0x5458464C; // "LFXT"
    private const uint VagMagic = 0x70474156;         // "VAGp"

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    // entryName is optional and is only used by the name-echo recognizer, which needs the name to
    // compare against. Callers listing an archive have it to hand; callers probing a loose file do
    // not, and get the remaining recognizers unchanged.
    public static AssetFormat Detect(ReadOnlySpan<byte> leadBytes, string? entryName = null)
    {
        if (leadBytes.Length >= sizeof(uint))
        {
            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(leadBytes);

            if (XboxXprTextureReader.HasMagic(leadBytes))
            {
                try
                {
                    XboxXprHeader xpr = XboxXprTextureReader.ReadHeader(leadBytes);
                    string format = xpr.PixelFormat switch { 0x0C => "DXT1", 0x0E => "DXT3", _ => $"0x{xpr.PixelFormat:X2}" };
                    return new AssetFormat(AssetKind.Texture, "Xbox XPR0 texture",
                        $"{xpr.Width}x{xpr.Height} · {format} · {xpr.MipLevels} mip level(s)");
                }
                catch (InvalidDataException error)
                {
                    return new AssetFormat(AssetKind.Unknown, "Xbox XPR0 resource", error.Message);
                }
            }

            if (magic == 0x00010000)
            {
                try
                {
                    Ps2IconHeader icon = Ps2IconReader.ReadHeader(leadBytes);
                    string texture = icon.HasTexture ? (icon.HasCompressedTexture ? "RLE 16-bit texture" : "16-bit texture") : "no texture";
                    return new AssetFormat(AssetKind.Model, Ps2IconReader.FormatName,
                        $"{icon.VertexCount:N0} vertices · {icon.ShapeCount} shape(s) · {texture}");
                }
                catch (InvalidDataException error)
                {
                    return new AssetFormat(AssetKind.Unknown, "PS2 ICN data", error.Message);
                }
            }

            if (magic == TxflMagic)
                return InspectTxfl(leadBytes);

            if (magic == GameCubeTxflMagic)
                return new AssetFormat(AssetKind.Texture, "GameCube TXFL texture",
                    "This starts \"LFXT\", the GameCube magic; the PC edition uses \"TXFL\".");

            if (magic == VagMagic)
                return new AssetFormat(AssetKind.Audio, "Sony VAG audio",
                    "The PlayStation 2 and GameCube sample format; the PC edition uses a different codec.");
        }

        if (leadBytes.Length >= PngSignature.Length && leadBytes[..PngSignature.Length].SequenceEqual(PngSignature))
            return new AssetFormat(AssetKind.Image, "PNG image", null);

        if (InspectBink(leadBytes) is { } bink)
            return bink;

        if (LooksLikeWav(leadBytes))
            return InspectWav(leadBytes);

        // Above both structural heuristics. damp.arc and fade.arc open 00 00, which is the opening
        // the zero-run heuristics look for, and what keeps them out is the image_type byte at
        // offset 2 - every image type the format defines is non-zero, so a Targa header always
        // stops them there, and always on one byte. That is a coincidence of layout rather than a
        // rule, and the eighteen bytes the game wrote are the better answer than a shape two of
        // those rules would infer from them. brush.arc and Splash.arc begin "BM" and clear both
        // heuristics on their first byte, so nothing about their own placement is at stake.
        //
        // The header fields are read here rather than through BmpImage and GreyscaleImage, which
        // decode the pixels a classification has no use for and can throw on a truncated probe.
        if (InspectBmp(leadBytes, out string? notABitmap) is { } bitmap)
            return bitmap;

        if (InspectTarga(leadBytes, out string? notATarga) is { } targa)
            return targa;

        if (FollowedByAsciiRepeat(leadBytes, out _))
            return new AssetFormat(AssetKind.Script, "Sound cue or name-led definition",
                "Six zero bytes then a name that is repeated, which is how a cue definition opens.");

        if (SectionCountAtBundleStart(leadBytes) is { } sectionCount)
            return new AssetFormat(AssetKind.Data, "Asset bundle", $"{sectionCount} named sections");

        if (ModelName(leadBytes) is { } modelName)
            return new AssetFormat(AssetKind.Model, "Model mesh", modelName);

        // Before the type tag, because a geometry chunk opens with the same dword 1 a tagged
        // script does and only the extra four bytes tell them apart. The longer match is the
        // better answer, and quickdat/scripts/audiostr entries do not follow with a terminator
        // and a plausible vertex count.
        if (VertexCountAtChunkStart(leadBytes) is { } vertexCount)
            return new AssetFormat(AssetKind.Geometry, "Geometry chunk", $"{vertexCount} vertices");

        // quickdat.arc is 72 of 72, scripts.arc 3,453 of 3,584, audiostr.arc 64 of 68.
        if (leadBytes.Length >= sizeof(uint) && looksLikeScriptTag(BinaryPrimitives.ReadUInt32LittleEndian(leadBytes)))
        {
            uint tag = BinaryPrimitives.ReadUInt32LittleEndian(leadBytes);
            return new AssetFormat(AssetKind.Script, "Script or typed data", $"Leading type tag {tag}.");
        }

        if (entryName is { Length: > 0 } && LeadsWithName(leadBytes, entryName))
            return new AssetFormat(AssetKind.Script, "Name-led data",
                $"The payload begins with its own name '{entryName}', which is how this family identifies itself.");

        // A refusal is held until here rather than used to classify, because a file that is not a
        // bitmap is still some other format this detector has not met yet, and naming a field of
        // a format it is not would be the guess the rules above exist to avoid. Whichever rule
        // saw the file first owns the reason; anything a later rule recognised supersedes it.
        return new AssetFormat(AssetKind.Unknown, "data", notABitmap ?? notATarga);
    }

    // Header-only classification, not playback. Matches FFmpeg's Bink 1 probe fields.
    // Live PC Dee/*.dee and smo/*.smo use BIKi; see docs/formats/external-media.md.
    private static AssetFormat? InspectBink(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 44 || !bytes[..3].SequenceEqual("BIK"u8) ||
            bytes[3] is not ((byte)'b' or (byte)'f' or (byte)'g' or (byte)'h' or (byte)'i' or (byte)'k')) return null;
        uint frames = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        uint width = BinaryPrimitives.ReadUInt32LittleEndian(bytes[20..]);
        uint height = BinaryPrimitives.ReadUInt32LittleEndian(bytes[24..]);
        uint numerator = BinaryPrimitives.ReadUInt32LittleEndian(bytes[28..]);
        uint denominator = BinaryPrimitives.ReadUInt32LittleEndian(bytes[32..]);
        uint tracks = BinaryPrimitives.ReadUInt32LittleEndian(bytes[40..]);
        if (frames is 0 or > 1_000_000 || width is 0 or > 7680 || height is 0 or > 4800 ||
            numerator == 0 || denominator == 0 || tracks > 256) return null;
        string frameRate = ((double)numerator / denominator).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        return new AssetFormat(AssetKind.Video, "Bink media", $"{width}x{height} · {frames} frames · {frameRate} fps · {tracks} audio track(s). Container header identified.");
    }

    // brush.arc and Splash.arc are 24-bit BI_RGB bitmaps the game keeps behind .arc names, read
    // from the installed D:\Games\Pitfall - TLE: both declare a 40-byte BITMAPINFOHEADER at
    // offset 14, one plane, 24 bits, compression 0, and 64x64 and 512x512 dimensions whose
    // arithmetic closes on their own lengths - 14 + 40 + 64*192 = 12,342 and
    // 14 + 40 + 512*1536 = 786,486.
    //
    // Two bytes of magic cannot answer the question on their own, so this reads the DIB header
    // that follows and refuses a file whose bytes are not one. A probe shorter than the 18 bytes
    // that carry the dword naming that header, or shorter than the 34 bytes through which the
    // 40-byte header's fields extend, is left unclassified rather than read past its end. It does
    // not narrow to 24-bit BI_RGB: that is the shape Gizmo86.Core.Images can decode, and calling
    // an 8-bit or run-length-encoded bitmap "data" would hide a real image from a browser rather
    // than refuse a broken one. The bit depth and the compression go in the Detail instead, which
    // is where a consumer reads whether this build can show it.
    private static AssetFormat? InspectBmp(ReadOnlySpan<byte> leadBytes, out string? rejection)
    {
        rejection = null;

        if (leadBytes.Length < 2 || leadBytes[0] != (byte)'B' || leadBytes[1] != (byte)'M')
            return null;

        // Too short for the dword at the header's own offset, and so too short to tell. Two bytes
        // of magic do not make a bitmap, where the PNG rule reads eight bytes of signature and
        // the RIFF/WAVE rule twelve before either claims anything, and a file this rule has not
        // recognised is not a bitmap it can explain. Silence rather than a refusal, because no
        // field has been read to blame.
        if (leadBytes.Length < BmpInfoHeaderOffset + sizeof(int))
            return null;

        int infoHeaderSize = BinaryPrimitives.ReadInt32LittleEndian(leadBytes[BmpInfoHeaderOffset..]);
        if (infoHeaderSize is not (12 or 40 or 108 or 124))
        {
            rejection = $"biSize at offset {BmpInfoHeaderOffset} is {infoHeaderSize}; a bitmap carries a 12, 40, 108 or 124-byte DIB header there, and a file that only starts \"BM\" is not one.";
            return null;
        }

        // The offsets read below are the 40-byte BITMAPINFOHEADER's, which is the header both game
        // files declare. The other three are sizes the same format defines at the same offset 14,
        // so they are reported as bitmaps without a geometry rather than measured at offsets that
        // belong to a header this rule has not read.
        if (infoHeaderSize != 40)
            return new AssetFormat(AssetKind.Image, "BMP image", $"{infoHeaderSize}-byte DIB header at offset {BmpInfoHeaderOffset}");

        // A header this rule has been told about but not been given: the dword above names a
        // 40-byte DIB header and the probe stops before its fields are all present, so there is
        // nothing to report and nothing to blame. Reading past the end would throw, and the
        // detector's contract is that it never does.
        if (leadBytes.Length < BmpInfoHeaderReadLength)
            return null;

        int width = BinaryPrimitives.ReadInt32LittleEndian(leadBytes[18..]);
        if (width <= 0)
        {
            rejection = $"biWidth at offset 18 is {width}; a bitmap is at least one pixel wide.";
            return null;
        }

        // Zero is refused and a negative value is not: the format declares a negative height as
        // the negation of the row count, which is how a bitmap says its rows run top-down, and the
        // reported geometry below is the row count rather than the number the field holds. Both
        // game files declare a positive height.
        int height = BinaryPrimitives.ReadInt32LittleEndian(leadBytes[22..]);
        if (height == 0)
        {
            rejection = "biHeight at offset 22 is 0; a bitmap is at least one pixel tall.";
            return null;
        }

        // biPlanes at offset 26 is left unread: the format fixes it at one, so a value there would
        // not make the file a different format, and both game files declare 1.
        ushort bitCount = BinaryPrimitives.ReadUInt16LittleEndian(leadBytes[28..]);
        int compression = BinaryPrimitives.ReadInt32LittleEndian(leadBytes[30..]);

        // The two fields are one decision, and that is the point of reading the compression here.
        // The bit counts the format defines for stored pixel data are 1, 4, 8, 16, 24 and 32; both
        // game files declare 24. Zero is the one value outside that set which the format still
        // defines, and it defines it beside BI_JPEG and BI_PNG, where the pixel data is a JPEG or
        // a PNG stream rather than rows of BGR and the depth is implied by that stream instead of
        // stored. So a header declaring 0 beside either of those two is a real bitmap this build
        // cannot show - and refusing it would report a genuine image as "data" on the strength of
        // a field another field has already explained, which is the one thing this rule's own
        // principle above forbids. A 0 beside any other compression is refused, and that includes
        // the 3 the SDK calls BI_BITFIELDS: that one is uncompressed pixels described by colour
        // masks at 16 or 32 a pixel, so it has a depth of its own and a 0 beside it is
        // unexplained rather than implied.
        if (bitCount is not (1 or 4 or 8 or 16 or 24 or 32)
            && !(bitCount == 0 && compression is BiJpegCompression or BiPngCompression))
        {
            // A zero beside a compression that does not imply a depth is refused for a different
            // reason than any other value outside the set, and saying so keeps the message true in
            // the one case where the bit count alone would be a false statement about the format.
            rejection = bitCount == 0
                ? $"biBitCount at offset 28 is 0; the format defines that beside biCompression {BiJpegCompression} (BI_JPEG) or {BiPngCompression} (BI_PNG) alone, and the value at offset 30 is {compression}."
                : $"biBitCount at offset 28 is {bitCount}; a bitmap stores its pixels at 1, 4, 8, 16, 24 or 32 bits a pixel.";
            return null;
        }

        // Negated in 64-bit arithmetic because Math.Abs throws on int.MinValue, which is a height
        // a header can declare and the one value this negation cannot survive as an int.
        string layout = $"{width}x{Math.Abs((long)height)} · {bitCount}-bit";
        if (compression != 0)
            layout += $" · biCompression at offset 30 is {compression}, so the rows are not stored as plain BGR";

        return new AssetFormat(AssetKind.Image, "BMP image", layout);
    }

    // damp.arc and fade.arc are 8-bit greyscale in Targa 2.0 containers, and the 18 header bytes
    // of both - read from the installed D:\Games\Pitfall - TLE - are id_length 0, colour_map_type
    // 0, image_type 3, every colour-map and origin field zero, 128x128, pixel_depth 8 and
    // descriptor 0x08. There is no magic here, so what identifies the container is a run of fields
    // that all have to agree, and the rule declines silently until they do: a file it has not
    // recognised is not a Targa it can explain, and a reason invented for one would then sit on
    // every unknown asset in a listing.
    private static AssetFormat? InspectTarga(ReadOnlySpan<byte> leadBytes, out string? rejection)
    {
        rejection = null;

        if (leadBytes.Length < TargaHeaderLength) return null;

        // An id field is how the format carries text ahead of the header, so a non-zero length puts
        // the image data past offset 18 and every field below is somewhere other than where this
        // rule reads it. Nothing to blame, and nothing to say.
        if (leadBytes[0] != 0) return null;

        byte colourMapType = leadBytes[1];
        if (colourMapType > 1) return null;
        if (!IsTargaImageType(leadBytes[2])) return null;

        // From here the container is identified, so every refusal has a field to name.
        int width = BinaryPrimitives.ReadUInt16LittleEndian(leadBytes[12..]);
        if (width == 0)
        {
            rejection = "width at offset 12 is 0; the format carries the image's width there, and an image is at least one pixel wide.";
            return null;
        }

        int height = BinaryPrimitives.ReadUInt16LittleEndian(leadBytes[14..]);
        if (height == 0)
        {
            rejection = "height at offset 14 is 0; the format carries the image's height there, and an image is at least one pixel tall.";
            return null;
        }

        byte pixelDepth = leadBytes[16];
        if (pixelDepth is not (8 or 16 or 24 or 32))
        {
            rejection = $"pixel_depth at offset 16 is {pixelDepth}; the format defines 8, 16, 24 and 32 bits a pixel.";
            return null;
        }

        return new AssetFormat(AssetKind.Image, TargaName(pixelDepth, colourMapType), TargaDetail(width, height, pixelDepth, colourMapType, leadBytes[2]));
    }

    // The image types the format defines: 1, 2 and 3 uncompressed colour-mapped, true-colour and
    // greyscale; 9, 10 and 11 the same three run-length encoded; 32 and 33 the Targa 2.0
    // extensions for run-length encoded colour-mapped and greyscale. 0 is the type a file carries
    // when it has no image at all, so it is not one of these. So 3 is greyscale, one byte a pixel,
    // and it agrees with the pixel_depth 8 both game files declare rather than contradicting it -
    // which corrects docs/formats/arc.md and the greyscale codec's own comments, and which this
    // rule never depended on, because the name below is built from the depth and the colour map
    // rather than from this byte.
    private static bool IsTargaImageType(byte imageType) =>
        imageType is 1 or 2 or 3 or 9 or 10 or 11 or 32 or 33;

    // The name says what the bytes can be rather than what image_type claims. Eight bits a pixel
    // with colour_map_type 0 is greyscale, because the file holds no palette for that byte to
    // select from and one value a pixel can only be a level. The same eight bits with
    // colour_map_type 1 are a palette index, and the colour is in the map, so that is a different
    // name rather than a greyscale one. Both game files declare colour_map_type 0, and that byte
    // - not their pixel_depth alone - is what makes them greyscale. The remaining depths are
    // named from the number the file holds, so the name cannot claim a depth it did not read.
    private static string TargaName(byte pixelDepth, byte colourMapType) =>
        colourMapType == 1 ? "Targa indexed image"
        : pixelDepth == 8 ? "Targa greyscale image"
        : $"Targa {pixelDepth}-bit colour image";

    // image_type is reported rather than trusted. The format gives it a meaning, but the depth and
    // the presence or absence of a colour map are the fields that decide what the payload can be,
    // and a name built on image_type alone would be a reader believing a label over the data.
    private static string TargaDetail(int width, int height, byte pixelDepth, byte colourMapType, byte imageType) =>
        pixelDepth == 8 && colourMapType == 0
            ? $"{width}x{height} · 8-bit levels rather than palette indices, because colour_map_type at offset 1 is 0 · image_type {imageType} at offset 2"
            : $"{width}x{height} · {pixelDepth} bits a pixel · colour_map_type at offset 1 is {colourMapType} · image_type {imageType} at offset 2";

    // sounds.arc entries open the same way models do - six zero bytes then a name - and are told
    // apart by what follows it. A model continues with a scale float and a bone matrix, which is
    // binary; a cue repeats its own name in lower case, which is text. Without this check all
    // 1,813 cues would be reported as models.
    private static bool FollowedByAsciiRepeat(ReadOnlySpan<byte> leadBytes, out string repeated)
    {
        repeated = "";
        if (leadBytes.Length <= ModelNameOffset + 1) return false;

        for (int i = 0; i < ModelNameOffset; i++)
        {
            if (leadBytes[i] != 0) return false;
        }

        int limit = Math.Min(leadBytes.Length, ModelNameOffset + MaximumModelNameLength);
        int nameLength = 0;
        while (ModelNameOffset + nameLength < limit && leadBytes[ModelNameOffset + nameLength] != 0)
            nameLength++;
        if (nameLength == 0) return false;

        // Skip the NUL and any 4-byte-alignment padding, which is what a model also has.
        int next = ModelNameOffset + nameLength + 1;
        while (next < leadBytes.Length && leadBytes[next] == 0 && (next % 4) != 0) next++;
        while (next < leadBytes.Length && leadBytes[next] == 0) next++;

        int run = 0;
        while (next + run < leadBytes.Length && leadBytes[next + run] is >= 0x20 and <= 0x7E) run++;
        if (run < 4) return false;

        repeated = Encoding.ASCII.GetString(leadBytes.Slice(next, run));
        return true;
    }

    // PC datasets.arc entries begin with nine zero bytes, a little-endian u32 section count at
    // offset 9, then a NUL-terminated bundle name at offset 13. The field is a count, not the
    // overlapping u32 at offset 8 (which shifts it left by one byte and reports values such as
    // 1,024 instead of 4). Six entries have zero sections and still carry the bundle name.
    private static uint? SectionCountAtBundleStart(ReadOnlySpan<byte> leadBytes)
    {
        const int countOffset = 9;
        const int nameOffset = 13;
        if (leadBytes.Length <= nameOffset) return null;
        for (int i = 0; i < countOffset; i++)
        {
            if (leadBytes[i] != 0) return null;
        }

        uint count = BinaryPrimitives.ReadUInt32LittleEndian(leadBytes[countOffset..]);
        if (count > 4096) return null;

        int nameEnd = nameOffset;
        while (nameEnd < leadBytes.Length && leadBytes[nameEnd] != 0)
        {
            if (leadBytes[nameEnd] is < 0x20 or > 0x7E) return null;
            nameEnd++;
        }

        return nameEnd > nameOffset && nameEnd < leadBytes.Length ? count : null;
    }

    private static bool looksLikeScriptTag(uint magic) => magic is >= 1 and <= MaximumScriptTag;

    // Six zero bytes then a NUL-terminated printable name. The printability check is what keeps
    // a coincidental run of zeros from being reported as a model: 1,797 of 1,797 real entries
    // carry a name there, and the four non-archives in the data directory do not.
    private static string? ModelName(ReadOnlySpan<byte> leadBytes)
    {
        if (leadBytes.Length <= ModelNameOffset + 1)
            return null;

        for (int i = 0; i < ModelNameOffset; i++)
        {
            if (leadBytes[i] != 0)
                return null;
        }

        int limit = Math.Min(leadBytes.Length, ModelNameOffset + MaximumModelNameLength);
        int length = 0;
        while (ModelNameOffset + length < limit && leadBytes[ModelNameOffset + length] != 0)
        {
            if (leadBytes[ModelNameOffset + length] is < 0x20 or > 0x7E)
                return null;
            length++;
        }

        return length == 0 ? null : Encoding.ASCII.GetString(leadBytes.Slice(ModelNameOffset, length));
    }

    // 01 00 00 00, then a terminator byte, then a vertex count in the range both importers use.
    // A level or model file carries many of these, so one at the start of the probe is enough to
    // call the file geometry.
    private static uint? VertexCountAtChunkStart(ReadOnlySpan<byte> leadBytes)
    {
        if (leadBytes.Length < 9)
            return null;
        if (leadBytes[0] != 0x01 || leadBytes[1] != 0x00 || leadBytes[2] != 0x00 || leadBytes[3] != 0x00 || leadBytes[4] != 0x00)
            return null;

        uint count = BinaryPrimitives.ReadUInt32LittleEndian(leadBytes[5..]);
        return count is >= 3 and <= MaximumVertexCount ? count : null;
    }

    private static bool LeadsWithName(ReadOnlySpan<byte> leadBytes, string entryName)
    {
        int shared = Math.Min(leadBytes.Length, entryName.Length);
        if (shared < 4)
            return false;

        for (int i = 0; i < shared; i++)
        {
            byte actual = leadBytes[i];
            if (actual == 0)
                return false; // the payload's NUL arrived before the whole name
            if (char.ToUpperInvariant((char)actual) != char.ToUpperInvariant(entryName[i]))
                return false;
        }

        // The whole name must be present: matching a short prefix of a long name would classify
        // anything that happens to share its first few letters.
        return entryName.Length <= leadBytes.Length;
    }

    private static bool LooksLikeWav(ReadOnlySpan<byte> leadBytes) =>
        leadBytes.Length >= 12
        && leadBytes[..4].SequenceEqual("RIFF"u8)
        && leadBytes[8..12].SequenceEqual("WAVE"u8);

    private static AssetFormat InspectWav(ReadOnlySpan<byte> leadBytes)
    {
        if (leadBytes.Length < 36)
            return new AssetFormat(AssetKind.Audio, "RIFF/WAVE audio", null);

        ushort channels = BinaryPrimitives.ReadUInt16LittleEndian(leadBytes[22..]);
        int rate = BinaryPrimitives.ReadInt32LittleEndian(leadBytes[24..]);
        int bits = BinaryPrimitives.ReadUInt16LittleEndian(leadBytes[34..]);

        string layout = channels switch { 1 => "mono", 2 => "stereo", _ => $"{channels} channels" };
        return new AssetFormat(AssetKind.Audio, "RIFF/WAVE audio", $"{rate} Hz, {layout}, {bits}-bit");
    }

    private static AssetFormat InspectTxfl(ReadOnlySpan<byte> leadBytes)
    {
        try
        {
            // TxflHeader.Parse reads fully within the span and throws TxflException on a
            // malformed or truncated header, so a damaged or short probe never escapes.
            var (header, _) = TxflHeader.Parse(leadBytes);
            return new AssetFormat(AssetKind.Texture, "TXFL texture",
                $"{header.Name} · {header.Width}x{header.Height} · {header.Format}");
        }
        catch (TxflException error)
        {
            return new AssetFormat(AssetKind.Texture, "TXFL texture", error.Message);
        }
    }
}
