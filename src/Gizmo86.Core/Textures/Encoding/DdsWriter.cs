using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Textures.Encoding;

// Wraps a single-mip DXT1/DXT3 block payload in a 128-byte DDS header. The TXFL DXT payload is
// already in D3D block order, so nothing is converted: the DDS body is the payload verbatim, which
// is why the exporter only calls this for non-mipmapped textures and why the body length is enforced.
public static class DdsWriter
{
    public static byte[] BuildDds(TxflHeader header, ReadOnlySpan<byte> body)
    {
        ArgumentNullException.ThrowIfNull(header);
        if (header.Format is not (TxflPixelFormat.Dxt1 or TxflPixelFormat.Dxt3))
            throw new ArgumentException($"DDS passthrough supports DXT1/DXT3, not {header.Format}.", nameof(header));
        if (header.HasMipmaps)
            throw new ArgumentException($"DDS passthrough supports single-mip textures; '{header.Name}' is mipmapped.", nameof(header));
        if (header.Width % 4 != 0 || header.Height % 4 != 0)
            throw new ArgumentException($"DXT block sizes require both dimensions to be a multiple of 4 (got {header.Width}x{header.Height}).", nameof(header));

        int blockSize = header.Format == TxflPixelFormat.Dxt1 ? 8 : 16;
        long expected = (long)(header.Width / 4) * (header.Height / 4) * blockSize;
        if (body.Length != expected)
            throw new ArgumentException($"A {header.Width}x{header.Height} {header.Format} body must be {expected} bytes but is {body.Length}.", nameof(body));

        var dds = new byte[128 + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(dds, 0x20534444);          // "DDS "
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(4), 124);       // dwSize
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(8), 0x1 | 0x2 | 0x4 | 0x1000 | 0x80000); // DDSD_CAPS|HEIGHT|WIDTH|PIXELFORMAT|LINEARSIZE
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(12), header.Height);
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(16), header.Width);
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(20), (uint)expected); // dwPitchOrLinearSize
        // Field offsets are the ones Microsoft's DDS_HEADER prescribes for the 128-byte file:
        // 4 magic + 124 header, dwReserved1[11] spans 32..75, so DDS_PIXELFORMAT starts at 76
        // (dwSize 76, dwFlags 80, dwFourCC 84) and dwCaps is at 108. A reader validating
        // "DDS_PIXELFORMAT size is 32" reads whatever sits at 76, so a pixel format written
        // anywhere else makes the file unloadable.
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(76), 32);        // ddspf.dwSize
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(80), 0x4);       // DDPF_FOURCC
        // Fully qualified: inside this namespace the name "Encoding" binds to the enclosing
        // Gizmo86.Core.Textures.Encoding namespace, not to System.Text.Encoding.
        System.Text.Encoding.ASCII.GetBytes(header.Format == TxflPixelFormat.Dxt1 ? "DXT1" : "DXT3").CopyTo(dds.AsSpan(84));
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(108), 0x1000);   // dwCaps = DDSCAPS_TEXTURE
        body.CopyTo(dds.AsSpan(128));
        return dds;
    }
}
