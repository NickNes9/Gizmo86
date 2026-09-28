using System.Buffers.Binary;
using System.Text;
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
public static class AssetFormatDetector
{
    // The TXFL header is 4 magic + NUL-terminated name + 20 fixed bytes. 256 covers names
    // up to 231 bytes (real game names run ~14-19) while still being a bounded probe.
    public const int ProbeLength = 256;

    // A models.arc entry begins with six zero bytes and then an internal display name. The name
    // is short in practice, so the field is bounded rather than scanning to the first NUL.
    private const int ModelNameOffset = 6;
    private const int MaximumModelNameLength = 96;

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

        if (LooksLikeWav(leadBytes))
            return InspectWav(leadBytes);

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

        return new AssetFormat(AssetKind.Unknown, "data", null);
    }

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

    // datasets.arc entries begin with ten zero bytes and a section count, then a list of
    // name/size/data sections labelled Scripts, Samples and Textures. All 266 entries have this
    // shape, and it is what makes a dataset a bundle of other assets rather than one file.
    private static uint? SectionCountAtBundleStart(ReadOnlySpan<byte> leadBytes)
    {
        // Eight zero bytes, not ten: the section count occupies offsets 8 and 9, so requiring
        // them to be zero as well would reject every real entry.
        if (leadBytes.Length < 12) return null;
        for (int i = 0; i < 8; i++)
        {
            if (leadBytes[i] != 0) return null;
        }

        uint count = BinaryPrimitives.ReadUInt32LittleEndian(leadBytes[8..]);
        return count is >= 1 and <= 4096 ? count : null;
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
