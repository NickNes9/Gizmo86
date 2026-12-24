using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Tests;

internal static class ArcBytes
{
    public const int HeaderLength = 4;

    public static byte[] Concat(params byte[][] parts)
    {
        var result = new byte[parts.Sum(part => part.Length)];
        int position = 0;
        foreach (var part in parts)
        {
            Array.Copy(part, 0, result, position, part.Length);
            position += part.Length;
        }
        return result;
    }

    public static byte[] U32(uint value)
    {
        var buffer = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        return buffer;
    }

    // Signed so a test can express an out-of-range count, e.g. I32(-1) is the wire
    // form of a uint32 field holding 0xFFFFFFFF. offset and size are uint32 on the
    // wire and must be built with U32: a builder that only offers a signed overload
    // cannot produce the very archives the reader is required to reject.
    public static byte[] I32(int value)
    {
        var buffer = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, value);
        return buffer;
    }

    public static byte[] I64(long value)
    {
        var buffer = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(buffer, value);
        return buffer;
    }

    public static byte[] AsciiZ(string value) => Encoding.Latin1.GetBytes(value + "\0");
}
