using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Shaders;

/// <summary>
/// Decodes the confirmed structural fields in the PC shader-definition payload. The game-facing
/// meanings of most numeric fields are unknown; they are named by type and left verbatim in Hex.
/// </summary>
public static class ShaderDefinitionReader
{
    private const int MaximumPayloadLength = 1024 * 1024;
    private const int FixedFieldsAfterLayerCountLength = 41;
    private const int LayerLength = 23;

    public static AssetInspection Inspect(Stream source, string entryName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[4096];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = source.Read(chunk, 0, chunk.Length);
            if (read == 0) break;
            if (buffer.Length + read > MaximumPayloadLength)
                throw new InvalidDataException($"Shader payload exceeds the {MaximumPayloadLength:N0}-byte decode limit.");
            buffer.Write(chunk, 0, read);
        }

        byte[] bytes = buffer.ToArray();
        AssetInspection inspection = AssetInspection.Read(new MemoryStream(bytes, writable: false), cancellationToken);
        return inspection with { Text = Describe(bytes, entryName) };
    }

    public static string Describe(ReadOnlySpan<byte> bytes, string entryName)
    {
        var output = new StringBuilder();
        output.AppendLine("Pitfall shader definition · structured binary view");
        output.Append("Entry: ").AppendLine(entryName);
        output.AppendLine("Numeric labels describe stored types. Candidate meanings are identified as inferences; Hex and raw export preserve the original bytes.");
        output.AppendLine();

        try
        {
            ShaderDefinition shader = Parse(bytes);
            output.Append("Embedded name: ").AppendLine(shader.Name);
            if (!shader.Name.Equals(entryName, StringComparison.OrdinalIgnoreCase))
                output.Append("Name note: embedded name differs from archive entry (case-insensitive comparison): ").AppendLine(shader.Name);
            output.Append("Layer count: ").AppendLine(shader.Layers.Count.ToString(CultureInfo.InvariantCulture));
            output.AppendLine();
            output.AppendLine("Header fields (labels follow the community binary template; meanings unresolved):");
            output.Append("  uint32_1: 0x").AppendLine(shader.UInt1.ToString("X8", CultureInfo.InvariantCulture));
            output.Append("  byte_1: 0x").AppendLine(shader.Byte1.ToString("X2", CultureInfo.InvariantCulture));
            output.Append("  uint32_2: 0x").AppendLine(shader.UInt2.ToString("X8", CultureInfo.InvariantCulture));
            output.Append("  uint32_3: 0x").AppendLine(shader.UInt3.ToString("X8", CultureInfo.InvariantCulture));
            output.Append("  uint32_4: 0x").AppendLine(shader.UInt4.ToString("X8", CultureInfo.InvariantCulture));
            AppendVector(output, "vector1", shader.Vector1);
            AppendVector(output, "vector2", shader.Vector2);

            for (int i = 0; i < shader.Layers.Count; i++)
            {
                ShaderLayer layer = shader.Layers[i];
                output.AppendLine();
                output.Append("Layer ").Append(i.ToString(CultureInfo.InvariantCulture)).AppendLine(":");
                output.Append("  texture ID: 0x").AppendLine(layer.TextureId.ToString("X8", CultureInfo.InvariantCulture));
                output.Append("  uint32_1: 0x").AppendLine(layer.UInt1.ToString("X8", CultureInfo.InvariantCulture));
                output.Append("  uint32_2: 0x").AppendLine(layer.UInt2.ToString("X8", CultureInfo.InvariantCulture));
                output.Append("  byte flags: ").AppendLine(string.Join(" ", layer.Flags.Select(value => value.ToString("X2", CultureInfo.InvariantCulture))));
                output.Append("  float32_1: ").AppendLine(FormatFloat(layer.Float1));
            }

            AppendPostLayerBlock(output, shader.Trailer);
        }
        catch (InvalidDataException exception)
        {
            output.Append("Partial decode unavailable: ").AppendLine(exception.Message);
        }

        return output.ToString();
    }

    private static ShaderDefinition Parse(ReadOnlySpan<byte> bytes)
    {
        int nul = bytes.IndexOf((byte)0);
        if (nul < 0 || nul > 4096)
            throw new InvalidDataException("Missing or oversized NUL-terminated embedded name.");

        string name;
        try { name = new UTF8Encoding(false, true).GetString(bytes[..nul]); }
        catch (DecoderFallbackException) { throw new InvalidDataException("Embedded name is not valid UTF-8."); }
        if (name.Length == 0 || name.Any(char.IsControl))
            throw new InvalidDataException("Embedded name is empty or contains control characters.");

        int position = nul + 1;
        if (bytes.Length - position < FixedFieldsAfterLayerCountLength)
            throw new InvalidDataException("Shader header is truncated.");

        byte layerCount = bytes[position++];
        uint uint1 = ReadUInt32(bytes, ref position);
        byte byte1 = bytes[position++];
        uint uint2 = ReadUInt32(bytes, ref position);
        uint uint3 = ReadUInt32(bytes, ref position);
        uint uint4 = ReadUInt32(bytes, ref position);
        Vector3 vector1 = ReadVector3(bytes, ref position);
        Vector3 vector2 = ReadVector3(bytes, ref position);

        int layerBytes = checked(layerCount * LayerLength);
        if (bytes.Length - position < layerBytes)
            throw new InvalidDataException($"Layer count {layerCount} requires {layerBytes} bytes, but the payload is truncated.");

        var layers = new List<ShaderLayer>(layerCount);
        for (int i = 0; i < layerCount; i++)
        {
            uint textureId = ReadUInt32(bytes, ref position);
            uint layerUInt1 = ReadUInt32(bytes, ref position);
            uint layerUInt2 = ReadUInt32(bytes, ref position);
            byte[] flags = bytes.Slice(position, 7).ToArray();
            position += 7;
            float float1 = ReadFloat32(bytes, ref position);
            layers.Add(new ShaderLayer(textureId, layerUInt1, layerUInt2, flags, float1));
        }

        return new ShaderDefinition(name, uint1, byte1, uint2, uint3, uint4, vector1, vector2,
            layers, bytes[position..].ToArray());
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> bytes, ref int position)
    {
        uint value = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(position, sizeof(uint)));
        position += sizeof(uint);
        return value;
    }

    private static float ReadFloat32(ReadOnlySpan<byte> bytes, ref int position)
    {
        float value = BitConverter.Int32BitsToSingle(unchecked((int)ReadUInt32(bytes, ref position)));
        return value;
    }

    private static Vector3 ReadVector3(ReadOnlySpan<byte> bytes, ref int position) =>
        new(ReadFloat32(bytes, ref position), ReadFloat32(bytes, ref position), ReadFloat32(bytes, ref position));

    private static void AppendVector(StringBuilder output, string name, Vector3 value) =>
        output.Append("  ").Append(name).Append(": ")
            .Append(FormatFloat(value.X)).Append(", ")
            .Append(FormatFloat(value.Y)).Append(", ")
            .AppendLine(FormatFloat(value.Z));

    private static void AppendPostLayerBlock(StringBuilder output, byte[] bytes)
    {
        output.AppendLine();
        if (bytes.Length != 28)
        {
            output.Append("Uninterpreted post-layer bytes (").Append(bytes.Length).AppendLine("):");
            output.AppendLine(bytes.Length == 0 ? "  (empty)" : "  " + Convert.ToHexString(bytes));
            return;
        }

        output.AppendLine("Post-layer block (28 bytes: uint32 + six float32 values, matching the PC archive):");
        int position = 0;
        uint selector = ReadUInt32(bytes, ref position);
        output.Append("  candidate surface/material selector: ").Append(selector.ToString(CultureInfo.InvariantCulture))
            .Append(" (0x").Append(selector.ToString("X8", CultureInfo.InvariantCulture))
            .AppendLine("); this association is inferred from name clusters, not confirmed by runtime code");

        for (int i = 0; i < 6; i++)
        {
            float value = ReadFloat32(bytes, ref position);
            output.Append("  float32_parameter_").Append((i + 1).ToString(CultureInfo.InvariantCulture))
                .Append(": ").Append(FormatFloat(value));
            if (i < 2) output.Append("  [likely U/V scroll component; inferred from animated asset names]");
            else if (i >= 4) output.Append("  [1.0 in every surveyed PC shader]");
            output.AppendLine();
        }
        output.AppendLine("  raw bytes: " + Convert.ToHexString(bytes));
    }

    private static string FormatFloat(float value) =>
        float.IsFinite(value) ? value.ToString("G9", CultureInfo.InvariantCulture) : $"non-finite (0x{unchecked((uint)BitConverter.SingleToInt32Bits(value)):X8})";

    private sealed record ShaderDefinition(string Name, uint UInt1, byte Byte1, uint UInt2, uint UInt3, uint UInt4,
        Vector3 Vector1, Vector3 Vector2, IReadOnlyList<ShaderLayer> Layers, byte[] Trailer);

    private sealed record ShaderLayer(uint TextureId, uint UInt1, uint UInt2, byte[] Flags, float Float1);
    private readonly record struct Vector3(float X, float Y, float Z);
}
