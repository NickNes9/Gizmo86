using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Models;

// One vertex, as the file stores it.
//
// The 4 bytes after z are padding, not a coordinate. That is not a detail: an earlier version of
// this reader treated the zero dword at the *front* of each 16-byte record as a marker and
// published the fourth float as an "angle", which was the padding of one record and the start of
// the next. See docs/GAME-RUNTIME.md §18 and §19.
public sealed record ModelVertex(float X, float Y, float Z);

/// <summary>One chunk's geometry: positions and texture coordinates, in file order.</summary>
/// <param name="Index">The chunk's position in the file, counting from zero.</param>
/// <param name="BoneMatrixCount">How many 01 00 00 00 dwords preceded the terminator.</param>
/// <param name="Vertices">Positions, in file order. Never empty for a real chunk.</param>
/// <param name="Uvs">
/// Texture coordinates, one per vertex, or empty when the file's UV block is not in the unit
/// square. Empty is an honest answer and not a failure - see <see cref="HasPlausibleUvs"/>.
/// </param>
/// <param name="HasPlausibleUvs">
/// True when every UV lies in 0..1. This is the test that established the layout in the first
/// place, and it is what distinguishes a chunk the file really textures from one whose bytes
/// after the positions are something else.
/// </param>
public sealed record ModelGeometryChunk(
    int Index,
    int BoneMatrixCount,
    IReadOnlyList<ModelVertex> Vertices,
    IReadOnlyList<(float U, float V)> Uvs,
    bool HasPlausibleUvs,
    long PayloadOffset);

/// <summary>What can be read from a models.arc entry without resolving topology.</summary>
public sealed record ModelChunkHeader(
    string InternalName,
    long Length,
    IReadOnlyList<ModelGeometryChunk> Chunks)
{
    /// <summary>Total vertices across every chunk. Unlike a face count, this is measured.</summary>
    public int TotalVertexCount => Chunks.Sum(c => c.Vertices.Count);

    /// <summary>Chunks whose UVs are all in the unit square, i.e. the ones the file textures.</summary>
    public int TexturedChunkCount => Chunks.Count(c => c.HasPlausibleUvs);
}

// Reads models.arc entries: the name, and per chunk the vertex positions and texture coordinates.
//
// <b>Topology is not read.</b> The four bytes 8F 62 6B F7 introduce a face block, and commands
// 0x18 and 0x20 inside it are triangles and quads. That part parsed - 231 triangles and 92 quads
// in models.arc's a50 - but the indices carry values up to 255 beside a chunk declaring 119
// vertices, so the block is not per-chunk and faces remain unresolved. Any export or preview that
// needs triangles has to wait for that, and inventing them from consecutive vertices is exactly
// the "fallback faces" failure ROADMAP Stage 4 forbids.
//
// Every entry point returns null or an empty answer rather than throwing.
public static class ModelChunkReader
{
    public const int NameOffset = 6;
    public const int MaximumNameLength = 96;

    /// <summary>Bytes per vertex record: three float32 plus four of padding.</summary>
    public const int VertexStride = 16;

    /// <summary>Bytes per UV pair.</summary>
    public const int UvStride = 8;

    /// <summary>The face-block magic, recognised but deliberately not used.</summary>
    public static ReadOnlySpan<byte> IndexMagic => [0x8F, 0x62, 0x6B, 0xF7];

    /// <summary>True when the bytes open the way a models.arc entry does.</summary>
    public static bool HasChunkHeader(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < NameOffset + 1) return false;
        for (int i = 0; i < NameOffset; i++) if (bytes[i] != 0) return false;
        return bytes[NameOffset] != 0;
    }

    /// <summary>Reads the internal name, or null when the bytes do not open like a chunk.</summary>
    public static string? ReadName(ReadOnlySpan<byte> bytes)
    {
        if (!HasChunkHeader(bytes)) return null;

        int limit = Math.Min(bytes.Length, NameOffset + MaximumNameLength);
        int length = 0;
        while (NameOffset + length < limit && bytes[NameOffset + length] != 0) length++;
        return length == 0 ? null : Encoding.ASCII.GetString(bytes.Slice(NameOffset, length));
    }

    /// <summary>
    /// Reads every chunk in the entry. A models.arc entry holds many - a50 has 2,132 of them - so
    /// this walks the whole payload rather than stopping at the first.
    /// </summary>
    public static ModelChunkHeader? Read(ReadOnlySpan<byte> bytes)
    {
        string? name = ReadName(bytes);
        if (name is null) return null;

        var chunks = new List<ModelGeometryChunk>();
        int at = 0;
        int index = 0;

        while (at + 16 <= bytes.Length)
        {
            if (bytes[at] != 0x01 || bytes[at + 3] != 0x00) { at++; continue; }

            // The bone-matrix run: repeated 01 00 00 00 with the index in the fourth byte.
            int p = at;
            int matrices = 0;
            while (p + 4 <= bytes.Length && bytes[p] == 0x01 && bytes[p + 3] == matrices)
            {
                matrices++;
                p += 4;
            }

            if (p + 5 > bytes.Length || bytes[p] != 0x00) { at++; continue; }

            uint vertexCount = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(p + 1)..]);
            // A vertex count this large means the offset is wrong, not that the model is that big.
            if (vertexCount is 0 or > 100_000) { at++; continue; }

            long payload = p + 5;
            long uvStart = payload + vertexCount * VertexStride;
            if (uvStart + vertexCount * UvStride > bytes.Length) { at++; continue; }

            var vertices = new List<ModelVertex>((int)vertexCount);
            for (uint i = 0; i < vertexCount; i++)
            {
                long at2 = payload + i * VertexStride;
                // x at +0, y at +4, z at +8, and the four bytes after that are padding. The
                // padding is at the END of the record, not the front: a first draft read the
                // leading dword as a zero marker and published the padding as an angle, which
                // shifted every field by four bytes and made the first vertex read (0, x, y).
                vertices.Add(new ModelVertex(
                    BinaryPrimitives.ReadSingleLittleEndian(bytes[(int)at2..]),
                    BinaryPrimitives.ReadSingleLittleEndian(bytes[(int)(at2 + 4)..]),
                    BinaryPrimitives.ReadSingleLittleEndian(bytes[(int)(at2 + 8)..])));
            }

            var uvs = new List<(float, float)>((int)vertexCount);
            bool plausible = true;
            for (uint i = 0; i < vertexCount; i++)
            {
                long at2 = uvStart + i * UvStride;
                float u = BinaryPrimitives.ReadSingleLittleEndian(bytes[(int)at2..]);
                float v = BinaryPrimitives.ReadSingleLittleEndian(bytes[(int)(at2 + 4)..]);
                uvs.Add((u, v));
                if (u is < 0 or > 1 || v is < 0 or > 1) plausible = false;
            }

            chunks.Add(new ModelGeometryChunk(index++, matrices, vertices, plausible ? uvs : [], plausible, payload));
            at = (int)(uvStart + vertexCount * UvStride);
        }

        return new ModelChunkHeader(name, bytes.Length, chunks);
    }

    /// <summary>One line for a list row, or null when the bytes are not a chunk.</summary>
    public static string? Describe(ReadOnlySpan<byte> bytes)
    {
        ModelChunkHeader? header = Read(bytes);
        if (header is null) return null;

        return $"Model chunk \"{header.InternalName}\", {header.Length:N0} bytes, " +
               $"{header.Chunks.Count} geometry chunks, {header.TotalVertexCount:N0} vertices, " +
               $"{header.TexturedChunkCount} with texture coordinates — faces not decoded";
    }
}