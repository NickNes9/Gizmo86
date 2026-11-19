using System.Buffers.Binary;
using System.Numerics;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Models;

public sealed record Ps2IconHeader(int ShapeCount, int TextureType, int VertexCount)
{
    public bool HasTexture => (TextureType & 0x4) != 0;
    public bool HasCompressedTexture => HasTexture && (TextureType & 0x8) != 0;
}

public sealed record Ps2IconAsset(ModelSurface Surface, Ps2IconHeader Header, float AnimationSpeed);

/// <summary>
/// Reads the PS2 Content Browser's .ICN mesh and embedded 128×128 16-bit texture.
/// Geometry is exposed as the first shape; the original bytes retain any icon morph animation.
/// </summary>
public static class Ps2IconReader
{
    public const string FormatName = "PlayStation 2 ICN model";
    private const uint Magic = 0x00010000;
    private const int TextureEdge = 128;
    private const int TexturePixelCount = TextureEdge * TextureEdge;

    public static Ps2IconHeader ReadHeader(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 20) throw new InvalidDataException("A PS2 ICN model needs a 20-byte header.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes) != Magic)
            throw new InvalidDataException("Expected PS2 ICN magic 0x00010000.");

        uint shapes = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        uint textureType = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        uint reserved = BinaryPrimitives.ReadUInt32LittleEndian(bytes[12..]);
        uint vertices = BinaryPrimitives.ReadUInt32LittleEndian(bytes[16..]);
        if (shapes is 0 or > 16) throw new InvalidDataException($"PS2 ICN shape count {shapes} is outside the supported range 1–16.");
        if (textureType > 31) throw new InvalidDataException($"PS2 ICN texture-type flags {textureType} exceed the defined bit range.");
        if (reserved != 0x3F800000) throw new InvalidDataException("PS2 ICN reserved header word is not the expected 1.0 value.");
        if (vertices is < 3 or > 1_000_000 || vertices % 3 != 0)
            throw new InvalidDataException($"PS2 ICN vertex count {vertices} cannot be represented as a bounded triangle list.");
        return new Ps2IconHeader((int)shapes, (int)textureType, (int)vertices);
    }

    public static Ps2IconAsset Read(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken = default)
    {
        Ps2IconHeader header = ReadHeader(bytes);
        int vertexStride = checked(header.ShapeCount * 8 + 16);
        long geometryEnd = 20L + (long)header.VertexCount * vertexStride;
        if (geometryEnd + 20 > bytes.Length)
            throw new InvalidDataException("PS2 ICN vertex or animation header data is truncated.");

        var positions = new Vector3[header.VertexCount];
        var normals = new Vector3[header.VertexCount];
        var uvs = new Vector2[header.VertexCount];
        var colors = new Vector4[header.VertexCount];
        for (int vertex = 0; vertex < header.VertexCount; vertex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int start = checked(20 + vertex * vertexStride);
            int normalOffset = header.ShapeCount * 8;
            // Each morph shape stores signed 16-bit fixed-point XYZ with twelve fractional bits.
            positions[vertex] = new Vector3(
                Fixed12(bytes, start), Fixed12(bytes, start + 2), Fixed12(bytes, start + 4));
            normals[vertex] = new Vector3(
                Fixed12(bytes, start + normalOffset),
                Fixed12(bytes, start + normalOffset + 2),
                Fixed12(bytes, start + normalOffset + 4));
            int uvOffset = checked(start + normalOffset + 8);
            uvs[vertex] = new Vector2(Fixed12(bytes, uvOffset), Fixed12(bytes, uvOffset + 2));
            int colorOffset = checked(start + normalOffset + 12);
            colors[vertex] = new Vector4(
                bytes[colorOffset] / 255f,
                bytes[colorOffset + 1] / 255f,
                bytes[colorOffset + 2] / 255f,
                1f);
            if (!float.IsFinite(positions[vertex].X) || !float.IsFinite(positions[vertex].Y) ||
                !float.IsFinite(positions[vertex].Z) || !float.IsFinite(normals[vertex].X) ||
                !float.IsFinite(normals[vertex].Y) || !float.IsFinite(normals[vertex].Z) ||
                !float.IsFinite(uvs[vertex].X) || !float.IsFinite(uvs[vertex].Y))
                throw new InvalidDataException($"PS2 ICN vertex {vertex} contains non-finite coordinates.");
        }

        int animationOffset = checked((int)geometryEnd);
        (float animationSpeed, int textureOffset) = ReadAnimationTail(bytes, animationOffset, cancellationToken);
        SurfaceTexture? texture = header.HasTexture
            ? DecodeTexture(bytes, textureOffset, header.HasCompressedTexture)
            : null;

        var part = new SurfacePart(0, positions, uvs,
            Enumerable.Range(0, header.VertexCount).ToArray())
        {
            Normals = normals,
            VertexColors = colors
        };
        IReadOnlyDictionary<uint, SurfaceTexture> textures = texture is null
            ? new Dictionary<uint, SurfaceTexture>()
            : new Dictionary<uint, SurfaceTexture> { [0] = texture };
        var surface = new ModelSurface("PS2 save icon", [part], textures)
        {
            ParsedByteCount = bytes.Length,
            // The PC archive's memory-card ICN has its logo-bearing cover turned away
            // from the generic model-viewer angle. Start at its measured cover-facing view.
            PreferredPreviewYaw = 8f * MathF.PI / 9f,
            PreferredPreviewPitch = 0.12f,
            // ICN triangle winding does not consistently match its stored normals. The
            // preview uses the authored normals to determine front/back and light direction.
            TrustSourceNormalsForPreview = true
        };
        return new Ps2IconAsset(surface, header, animationSpeed);
    }

    private static int FindTextureOffset(ReadOnlySpan<byte> bytes, int animationOffset,
        CancellationToken cancellationToken)
    {
        int position = checked(animationOffset + 20);
        uint frameCount = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(animationOffset + 16, 4));
        if (frameCount > 100_000) throw new InvalidDataException($"PS2 ICN animation has an unreasonable {frameCount} frames.");
        for (uint frame = 0; frame < frameCount; frame++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (position > bytes.Length - 8) throw new InvalidDataException("PS2 ICN animation frame header is truncated.");
            uint keyCount = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(position + 4, 4));
            if (keyCount > 1_000_000) throw new InvalidDataException($"PS2 ICN animation frame has an unreasonable {keyCount} keys.");
            long next = (long)position + 8 + (long)keyCount * 8;
            if (next > bytes.Length) throw new InvalidDataException("PS2 ICN animation keys are truncated.");
            position = (int)next;
        }
        return position;
    }

    private static (float Speed, int TextureOffset) ReadAnimationTail(ReadOnlySpan<byte> bytes, int offset,
        CancellationToken cancellationToken)
    {
        float speed = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(offset + 8, 4)));
        if (!float.IsFinite(speed)) throw new InvalidDataException("PS2 ICN animation speed is not finite.");
        return (speed, FindTextureOffset(bytes, offset, cancellationToken));
    }

    private static SurfaceTexture DecodeTexture(ReadOnlySpan<byte> bytes, int offset, bool compressed)
    {
        if (!compressed)
        {
            int byteCount = TexturePixelCount * 2;
            if (offset < 0 || bytes.Length - offset < byteCount)
                throw new InvalidDataException("PS2 ICN 128×128 texture pixels are truncated.");
            return ConvertTexture(bytes.Slice(offset, byteCount));
        }

        if (offset < 0 || bytes.Length - offset < 4)
            throw new InvalidDataException("PS2 ICN compressed texture has no size field.");
        uint compressedSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);
        if (compressedSize > int.MaxValue || compressedSize > bytes.Length - offset - 4)
            throw new InvalidDataException("PS2 ICN compressed texture extends beyond its file.");
        byte[] pixels = DecodeRle(bytes.Slice(offset + 4, (int)compressedSize));
        return ConvertTexture(pixels);
    }

    private static byte[] DecodeRle(ReadOnlySpan<byte> source)
    {
        var output = new byte[TexturePixelCount * 2];
        int input = 0, pixel = 0;
        if (source.Length >= 2 && BinaryPrimitives.ReadUInt16LittleEndian(source) == 0) input = 2;
        while (pixel < TexturePixelCount)
        {
            if (source.Length - input < 2) throw new InvalidDataException("PS2 ICN texture RLE command is truncated.");
            ushort command = BinaryPrimitives.ReadUInt16LittleEndian(source[input..]);
            input += 2;
            if (command >= 0xFE00)
            {
                int count = 0x10000 - command;
                int bytes = checked(count * 2);
                if (count == 0 || count > TexturePixelCount - pixel || source.Length - input < bytes)
                    throw new InvalidDataException("PS2 ICN texture RLE literal run exceeds the image or stream.");
                source.Slice(input, bytes).CopyTo(output.AsSpan(pixel * 2));
                input += bytes;
                pixel += count;
            }
            else
            {
                int count = command;
                if (count == 0 || count > TexturePixelCount - pixel || source.Length - input < 2)
                    throw new InvalidDataException("PS2 ICN texture RLE repeat run exceeds the image or stream.");
                ushort value = BinaryPrimitives.ReadUInt16LittleEndian(source[input..]);
                input += 2;
                for (int i = 0; i < count; i++)
                    BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan((pixel + i) * 2, 2), value);
                pixel += count;
            }
        }
        return output;
    }

    private static SurfaceTexture ConvertTexture(ReadOnlySpan<byte> source)
    {
        if (source.Length != TexturePixelCount * 2)
            throw new InvalidDataException($"PS2 ICN texture must decode to {TexturePixelCount} 16-bit pixels.");
        var rgba = new byte[TexturePixelCount * 4];
        for (int i = 0; i < TexturePixelCount; i++)
        {
            ushort color = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(i * 2, 2));
            int target = i * 4;
            // For this local memory-card icon, mapping the low, middle, and high
            // 5-bit channels to R, G, and B matches the known brown cover. Applying
            // the BGR interpretation directly to RGBA makes the book cover blue.
            // The high alpha bit is unreliable, so render the texture opaque.
            rgba[target] = Expand5(color & 0x1F);
            rgba[target + 1] = Expand5((color >> 5) & 0x1F);
            rgba[target + 2] = Expand5((color >> 10) & 0x1F);
            rgba[target + 3] = 255;
        }
        return new SurfaceTexture("PS2 ICN texture", TextureEdge, TextureEdge, rgba);
    }

    private static byte Expand5(int value) => (byte)((value << 3) | (value >> 2));
    private static float Fixed12(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(offset, 2)) / 4096f;
}
