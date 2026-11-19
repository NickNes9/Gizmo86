using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Archives;

// Lists the textures packed inside one datasets.arc bundle entry.
//
// A bundle entry opens with nine zero bytes, a little-endian u32 section count at offset 9, its
// own NUL-terminated name at offset 13, then section records. This texture-only reader starts at
// that bundle name and reads a NUL-terminated section name ("Textures" in the measured cases), a
// u32 item count and one more u32 whose meaning remains unknown. The count agrees with the items
// that follow - HarryPlayer reports 3 and holds harry_boots&pack, harrybodyparts and
// harry_face_clean - but the walk below still checks every item rather than trusting it, because a
// bundle whose count lies should produce a short list instead of a wrong one.
//
// Each item is:
//
//   u32 size          covers the name and its NUL plus the payload
//   u32 zero          observed zero on every item measured
//   "TXFL"            tag
//   name NUL          ASCII, then the payload, together exactly `size` bytes
//
// so an item advances the next size field by size + 12. That stride was confirmed by prediction
// rather than by fitting: HarryPlayer's second item gives 65,631 + 32,807 + 12 = 98,450, and the
// third item's size field is at 98,450.
//
// This lists names and offsets only. It does not attach a texture to a model: the association
// lives in a field of the section record that has not been identified, and inferring one from a
// name like "quickclaw_body" is exactly the guess this project refuses to publish.
public sealed record BundleTexture(string Name, long Offset, uint Size);

public static class BundleTextureLister
{
    private const int HeaderLength = 13;
    private const int ItemOverhead = 12;   // size field, zero field, TXFL tag

    public static IReadOnlyList<BundleTexture> List(ReadOnlySpan<byte> entry)
    {
        List<BundleTexture> found = [];
        if (TryReadName(entry, HeaderLength, out _, out int at) is false)
        {
            return found;
        }
        // Section name, then the count and the unidentified u32.
        if (TryReadName(entry, at, out _, out at) is false || at + 8 > entry.Length)
        {
            return found;
        }
        at += 8;

        while (at + ItemOverhead <= entry.Length)
        {
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(entry[at..]);
            if (BinaryPrimitives.ReadUInt32LittleEndian(entry[(at + 4)..]) != 0)
            {
                break;
            }
            if (entry[(at + 8)..].StartsWith("TXFL"u8) is false)
            {
                break;
            }

            long payload = (long)at + ItemOverhead;
            if (payload + size > entry.Length)
            {
                break;
            }
            if (TryReadName(entry, (int)payload, out string? name, out _) is false)
            {
                break;
            }

            found.Add(new BundleTexture(name!, at, size));
            at = (int)(payload + size);
        }
        return found;
    }

    private static bool TryReadName(ReadOnlySpan<byte> bytes, int at, out string? name, out int after)
    {
        name = null;
        after = at;
        if (at < 0 || at >= bytes.Length)
        {
            return false;
        }
        // Every name in this format is ASCII and NUL-terminated; anything else is not a name and
        // the walk stops rather than inventing one.
        int end = at;
        while (end < bytes.Length && bytes[end] != 0)
        {
            if (bytes[end] is < 0x20 or > 0x7E)
            {
                return false;
            }
            end++;
        }
        if (end == bytes.Length || end == at)
        {
            return false;
        }
        name = Encoding.ASCII.GetString(bytes[at..end]);
        after = end + 1;
        return true;
    }
}
