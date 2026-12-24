using System.Buffers.Binary;

namespace Gizmo86.Next;

internal readonly record struct SourceDiscImageProbeResult(string? Format, string? Diagnostic)
{
    public bool IsSupported => Format is not null;
}

/// <summary>
/// Identifies only disc layouts the current read-only catalog understands. The suffix makes a
/// file eligible for a cheap signature probe; it never proves a console-specific image format.
/// </summary>
internal static class SourceDiscImageProbe
{
    private const int SectorSize = 2048;
    private static readonly HashSet<string> CandidateExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".bin", ".iso", ".img", ".gcm" };

    public static bool IsCandidateName(string name) => CandidateExtensions.Contains(ExtensionWithoutIsoVersion(name));

    public static SourceDiscImageProbeResult Probe(string name, Stream source)
    {
        if (!IsCandidateName(name)) return new(null, null);
        if (!source.CanSeek)
            return new(null, "Disc image probe requires a seekable bounded stream; this input was not opened.");

        long originalPosition = source.Position;
        try
        {
            if (HasXboxSignature(source)) return new("Original Xbox XDVDFS", null);
            if (HasIso9660Signature(source)) return new("2048-byte ISO9660", null);

            string extension = ExtensionWithoutIsoVersion(name);
            if (extension == ".gcm")
                return new(null, "The .gcm suffix does not establish a supported disc format. This build only browses verified 2048-byte ISO9660 or original Xbox XDVDFS contents; GameCube-specific images are not decoded.");
            if (extension == ".iso")
                return new(null, "No supported 2048-byte ISO9660 or original Xbox XDVDFS signature was found. The file remains available for raw export.");
            // .bin and .img also contain ordinary game payloads, so an unrecognized file keeps
            // using the normal asset preview instead of being misreported as a failed disc.
            return new(null, null);
        }
        finally
        {
            source.Position = originalPosition;
        }
    }

    private static bool HasXboxSignature(Stream source)
    {
        if (source.Length < 33L * SectorSize) return false;
        Span<byte> signature = stackalloc byte[20];
        source.Position = 32L * SectorSize;
        source.ReadExactly(signature);
        return signature.SequenceEqual("MICROSOFT*XBOX*MEDIA"u8);
    }

    private static bool HasIso9660Signature(Stream source)
    {
        Span<byte> descriptor = stackalloc byte[130];
        for (int sector = 16; sector < 64 && (sector + 1L) * SectorSize <= source.Length; sector++)
        {
            source.Position = sector * (long)SectorSize;
            source.ReadExactly(descriptor);
            if (!descriptor.Slice(1, 5).SequenceEqual("CD001"u8) || descriptor[0] == 255) break;
            if (descriptor[0] != 1) continue;
            if (BinaryPrimitives.ReadUInt16LittleEndian(descriptor[128..]) == SectorSize)
                return true;
            break;
        }
        return false;
    }

    private static string ExtensionWithoutIsoVersion(string name)
    {
        int version = name.LastIndexOf(';');
        if (version >= 0 && version + 1 < name.Length && name.AsSpan(version + 1).IndexOfAnyExceptInRange('0', '9') < 0)
            name = name[..version];
        return Path.GetExtension(name);
    }
}
