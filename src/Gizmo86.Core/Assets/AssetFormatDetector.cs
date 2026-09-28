using System.Buffers.Binary;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Assets;

// Classifies a file or archive entry from its leading bytes alone, so names without an
// extension are still recognized inside an arc listing. Kept deliberately small: every
// recognizer added here must stay strictly cheaper than decoding the whole asset and must
// never throw on arbitrary input - callers probe thousands of entries at once.
public static class AssetFormatDetector
{
    // The TXFL header is 4 magic + NUL-terminated name + 20 fixed bytes. 256 covers names
    // up to 231 bytes (real game names run ~14-19) while still being a bounded probe.
    public const int ProbeLength = 256;

    private const uint TxflMagic = 0x4C465854;
    private const uint GameCubeTxflMagic = 0x5458464C; // "LFXT"

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static AssetFormat Detect(ReadOnlySpan<byte> leadBytes)
    {
        if (leadBytes.Length >= sizeof(uint))
        {
            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(leadBytes);

            if (magic == TxflMagic)
                return InspectTxfl(leadBytes);

            if (magic == GameCubeTxflMagic)
                return new AssetFormat(AssetKind.Texture, "GameCube TXFL texture",
                    "This starts \"LFXT\", the GameCube magic; the PC edition uses \"TXFL\".");
        }

        if (leadBytes.Length >= PngSignature.Length && leadBytes[..PngSignature.Length].SequenceEqual(PngSignature))
            return new AssetFormat(AssetKind.Image, "PNG image", null);

        return new AssetFormat(AssetKind.Unknown, "data", null);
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
