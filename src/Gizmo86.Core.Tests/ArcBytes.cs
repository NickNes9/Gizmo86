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
