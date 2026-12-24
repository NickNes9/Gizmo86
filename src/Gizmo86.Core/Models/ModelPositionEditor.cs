using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Gizmo86.Core.Models;

/// <summary>One position stream in file order. Indices are stable for an unchanged source entry.</summary>
public sealed record ModelPositionBlock(int Index, Vector3[] Positions);

/// <summary>Edits only XYZ components in a PC ERModel entry. All other bytes are retained.</summary>
public static class ModelPositionEditor
{
    private sealed record StreamBlock(int Offset, bool FixedPoint, Vector3[] Positions);

    public static IReadOnlyList<ModelPositionBlock> Read(byte[] bytes) =>
        Parse(bytes).Select((b, i) => new ModelPositionBlock(i, b.Positions)).ToArray();

    internal static IEnumerable<(int Offset, int Length)> Components(byte[] bytes)
    {
        foreach (var block in Parse(bytes))
        {
            int width = block.FixedPoint ? 2 : 4;
            for (int vertex = 0; vertex < block.Positions.Length; vertex++)
                for (int axis = 0; axis < 3; axis++)
                    yield return (block.Offset + (vertex * 4 + axis) * width, width);
        }
    }

    public static byte[] Patch(byte[] bytes, IReadOnlyList<ModelPositionBlock> edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        var blocks = Parse(bytes);
        if (edits.Count != blocks.Count) throw new InvalidDataException("Position block count differs.");
        byte[] result = (byte[])bytes.Clone();
        for (int i = 0; i < blocks.Count; i++)
        {
            StreamBlock block = blocks[i];
            ModelPositionBlock edit = edits[i];
            if (edit is null || edit.Index != i || edit.Positions is null || edit.Positions.Length != block.Positions.Length)
                throw new InvalidDataException($"Position block {i} does not match the source.");
            for (int j = 0; j < edit.Positions.Length; j++)
            {
                Vector3 p = edit.Positions[j];
                if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z))
                    throw new InvalidDataException($"Non-finite position in block {i}, vertex {j}.");
                // Leave unchanged values untouched, including signed zero and padding.
                if (p == block.Positions[j]) continue;
                int offset = checked(block.Offset + j * (block.FixedPoint ? 8 : 16));
                WriteComponent(result.AsSpan(offset), p.X, block.FixedPoint);
                WriteComponent(result.AsSpan(offset + (block.FixedPoint ? 2 : 4)), p.Y, block.FixedPoint);
                WriteComponent(result.AsSpan(offset + (block.FixedPoint ? 4 : 8)), p.Z, block.FixedPoint);
            }
        }
        return result;
    }

    private static void WriteComponent(Span<byte> destination, float value, bool fixedPoint)
    {
        if (!fixedPoint) { BinaryPrimitives.WriteSingleLittleEndian(destination, value); return; }
        double scaled = Math.Round(value * 4096d, MidpointRounding.ToEven);
        if (scaled < short.MinValue || scaled > short.MaxValue)
            throw new InvalidDataException("Position exceeds signed 12-fractional-bit range.");
        BinaryPrimitives.WriteInt16LittleEndian(destination, (short)scaled);
    }

    private static List<StreamBlock> Parse(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        try
        {
            using var stream = new MemoryStream(bytes, false);
            using var reader = new BinaryReader(stream, Encoding.ASCII);
            if (bytes.Length < 6 || !bytes.AsSpan(0, 6).SequenceEqual(new byte[6]))
                throw new InvalidDataException("Not a PC ERModel header.");
            stream.Position = 6;
            int nameLength = 0;
            while (reader.ReadByte() != 0)
                if (++nameLength > 96) throw new InvalidDataException("Model name is too long.");
            if (reader.ReadByte() != 0) throw new InvalidDataException("Missing model header terminator.");
            reader.ReadSingle();
            int groups = Count(reader, 100_000);
            var blocks = new List<StreamBlock>();
            long total = 0;
            for (int g = 0; g < groups; g++)
            {
                reader.ReadInt32();
                int variants = Count(reader, 100_000);
                for (int v = 0; v < variants; v++)
                {
                    reader.ReadUInt32();
                    uint flags = reader.ReadUInt32();
                    reader.ReadUInt32();
                    bool extra = false;
                    int commands = 0;
                    while (true)
                    {
                        if (++commands > 1_000_000) throw new InvalidDataException("Too many model commands.");
                        byte command = reader.ReadByte();
                        if (command == 6) break;
                        if (command == 1) { reader.ReadUInt16(); reader.ReadByte(); continue; }
                        if (command is 2 or 4) { extra = true; continue; }
                        if (command is 3 or 5) { extra = false; continue; }
                        if (command != 0) throw new InvalidDataException("Unknown model command.");
                        bool fixedPoint = (flags & 16) != 0;
                        int n = Count(reader, 1_000_000);
                        total += n;
                        if (total > 4_000_000 || blocks.Count >= 1_000_000)
                            throw new InvalidDataException("Model exceeds geometry budget.");
                        long size = (long)n * ((fixedPoint ? 8 : 16) + ((flags & 2) != 0 ? (fixedPoint ? 4 : 8) : 0)
                            + ((flags & 4) != 0 ? 4 : 0) + ((flags & 8) != 0 ? 4 : 0) + (extra ? 4 : 0));
                        Require(stream, size);
                        int offset = checked((int)stream.Position);
                        var positions = new Vector3[n];
                        for (int i = 0; i < n; i++)
                        {
                            float ReadComponent() => fixedPoint ? reader.ReadInt16() / 4096f : reader.ReadSingle();
                            positions[i] = new Vector3(ReadComponent(), ReadComponent(), ReadComponent());
                            ReadComponent();
                            if (!float.IsFinite(positions[i].X) || !float.IsFinite(positions[i].Y) || !float.IsFinite(positions[i].Z))
                                throw new InvalidDataException("Non-finite source position.");
                        }
                        stream.Position = offset + size;
                        blocks.Add(new StreamBlock(offset, fixedPoint, positions));
                        if ((flags & 32) != 0 && (flags & 0x10000000) == 0)
                        {
                            long indexBytes = (long)Count(reader, 8_000_000) * 2;
                            Require(stream, indexBytes);
                            stream.Position += indexBytes;
                        }
                    }
                }
            }
            return blocks;
        }
        catch (EndOfStreamException ex) { throw new InvalidDataException("Truncated PC ERModel.", ex); }
    }

    private static int Count(BinaryReader reader, int maximum)
    {
        int value = reader.ReadInt32();
        if (value < 0 || value > maximum) throw new InvalidDataException("Invalid model count.");
        return value;
    }

    private static void Require(Stream stream, long count)
    {
        if (count > stream.Length - stream.Position) throw new InvalidDataException("Truncated model stream.");
    }
}
