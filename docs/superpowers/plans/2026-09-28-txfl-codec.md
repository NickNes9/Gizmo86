# TXFL texture codec implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a BCL-only `Gizmo86.Core.Textures` codec that decodes all four PC `TXFL` pixel formats to raw RGBA32, encodes DXT1 back to a single-mip TXFL with round-trip stability and header identity, exposes `texture info/decode/encode` CLI verbs with a PPM sidecar, and proves parity against a real texture.

**Architecture:** New `Textures/` folder in `Gizmo86.Core` (mirrors `Archives/`): little-endian `TxflHeader`, block decoders for DXT1/BC1 and DXT3/BC2, Morton-deinterleaving decoders for BytePalette and RGBA32, a hand-rolled deterministic BC1 encoder, and a tiny ASCII P3 PPM writer. CLI verbs dispatch from `Program.cs`; tests split between committed synthetic unit tests and `Live*` tests gated on `GameFixture` (read-only, never touching the game tree).

**Tech Stack:** .NET 9, xunit.v3 (already in `Gizmo86.Core.Tests`), BCL only — `System.Buffers.Binary`, `System.Text`, `System.IO.Compression` (test project only). No NuGet package references anywhere.

**Spec:** `docs/superpowers/specs/2026-09-28-txfl-codec-design.md`

## Global Constraints

- `Gizmo86.Core` and `Gizmo86.Cli` are BCL-only: zero `PackageReference` entries. The test project may use `Microsoft.NET.Test.Sdk`, `xunit.v3`, `xunit.runner.visualstudio` only.
- All integers in a PC `TXFL` are **little-endian**; magic bytes are `54 58 46 4C` ("TXFL"). A file starting `4C 46 58 54` ("LFXT") is the GameCube variant — reject with a PC-specific message; do not decode it.
- Header wire layout (must round-trip byte-identically): `uint32 magic` | `C-string name` (Latin1, NUL-terminated) | `uint16 formatId` | `uint16 width` | `uint16 height` | `uint8 subFormat` | 3 bytes reserved | `uint32 flags` | `uint16 mipmaps` | 4 bytes reserved | payload.
- Flags bit `0x20` = has mipmaps. Decode reads **level 0 only**, silently, and records `Mipmaps` in the header without decoding them. Encode always emits a single mip with **canonical flags** (bit `0x20` clear, all other bits zero, `mipmaps=0`).
- Supported format ids: `Dxt1 = 0x048E`, `Dxt3 = 0x0890`, `BytePalette = 0x088D`, `Rgba32 = 0x208C`. Anything else throws `TxflException`.
- Decoded output is a straight row-major RGBA32 byte buffer, byte order R,G,B,A per pixel, `A=255` for opaque pixels. No premultiplication. DXT1's 1-bit alpha maps to `A=0` for transparent index-3 pixels.
- Decode failure modes as `TxflException`: bad magic, `LFXT`, unsupported format id, truncated payload, DXT1/DXT3 dimensions not multiples of 4, non-ASCII/non-NUL-terminated/oversized name. Encode input misuse as `ArgumentException`/`ArgumentOutOfRangeException` (encode is a writer validating its own input — never `TxflException`, which needs a file byte offset).
- Core file style: file-scoped namespaces, pure ASCII, LF line endings, no XML doc comments, no comments unless they explain a non-obvious format fact.
- Live tests must not write to the game installation or the loose tree. Game assets are never committed.
- Names use `StringComparer.Ordinal` semantics; names are Latin1 (`Encoding.Latin1`), like `ArcBytes.AsciiZ`.
- Run codec tests: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~Txfl"`. Run CLI: `dotnet run --project src/Gizmo86.Cli -- texture ...`.

---

### Task 1: `Morton` — Z-order scanline↔payload mapping

**Files:**
- Create: `src/Gizmo86.Core/Textures/Morton.cs`
- Test: `src/Gizmo86.Core.Tests/MortonTests.cs`

**Interfaces:**
- Consumes: nothing.
- Produces: `public static class Morton` with `public static int ToPayloadIndex(int scanlineIndex, int width, int height)` — maps a row-major scanline position to the payload byte offset of that pixel (used on the *index* stream for BytePalette, and multiplied by 4 for RGBA32). Transposes `(x, y) → (y, x)` when `height > width`, exactly mirroring the reference `ZOrder2DIndex`.

- [ ] **Step 1: Write the failing tests**

```csharp
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class MortonTests
{
    [Theory]
    // Hand-computed Z-order for 2x2: scanline 0=(0,0)->0, 1=(1,0)->1, 2=(0,1)->2, 3=(1,1)->3
    [InlineData(0, 2, 2, 0)]
    [InlineData(1, 2, 2, 1)]
    [InlineData(2, 2, 2, 2)]
    [InlineData(3, 2, 2, 3)]
    // 4x4: scanline 0=(0,0)->0; 1=(1,0)->1; 2=(0,1)->2; 3=(1,1)->3;
    // 4=(2,0): bits x=10b, y=0 -> 0b0100=4; 5=(3,0): x=11b -> 0b0101=5; 8=(0,2)->8, 9=(1,2)->9
    [InlineData(4, 4, 4, 4)]
    [InlineData(5, 4, 4, 5)]
    [InlineData(8, 4, 4, 8)]
    [InlineData(9, 4, 4, 9)]
    public void SquareMapsKnownVectors(int scanline, int width, int height, int expected)
    {
        Assert.Equal(expected, Morton.ToPayloadIndex(scanline, width, height));
    }

    [Fact]
    public void TallTextureTransposesXY()
    {
        // width 4, height 8 (tall). Scanline s=(x=1, y=2). height>width so (x,y)->(y,x)=(2,1).
        // Z-order of (2,1): x=10b,y=01b -> bit0=x0,1=y1,2=x1 -> 0b110 = 6.
        Assert.Equal(6, Morton.ToPayloadIndex(1 + 2 * 4, 4, 8));
    }

    [Fact]
    public void DeinterleaveRoundTripsOnGrid()
    {
        foreach (int width in new[] { 2, 4, 8, 16, 32 })
        {
            foreach (int height in new[] { 1, 3, 8, 16, 40 })
            {
                // On a square or tall grid every scanline appears exactly once.
                var seen = new System.Collections.Generic.HashSet<int>();
                for (int i = 0; i < width * height; i++)
                    seen.Add(Morton.ToPayloadIndex(i, width, height));
                Assert.Equal(width * height, seen.Count);
            }
        }
    }
}
```

(Note the last test claims bijectivity on square/tall grids only — do not include a `width < height` case in the round trip, matching the reference's sequence.)

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~MortonTests"`
Expected: build fails — `Morton` does not exist.

- [ ] **Step 3: Write the implementation**

```csharp
namespace Gizmo86.Core.Textures;

// Byte-pixel (Morton/Z-order) layout shared by the BytePalette and RGBA32 formats.
// Ported from the Helco reference ZOrder2DIndex, including the tall-texture transpose.
public static class Morton
{
    public static int ToPayloadIndex(int scanlineIndex, int width, int height)
    {
        int x = scanlineIndex % width;
        int y = scanlineIndex / width;
        if (height > width)
            (x, y) = (y, x);
        return (int)ZOrder2D((uint)x, (uint)y);
    }

    private static uint ZOrder2D(uint x, uint y)
    {
        x = (x | (x << 8)) & 0x00FF00FF;
        x = (x | (x << 4)) & 0x0F0F0F0F;
        x = (x | (x << 2)) & 0x33333333;
        x = (x | (x << 1)) & 0x55555555;

        y = (y | (y << 8)) & 0x00FF00FF;
        y = (y | (y << 4)) & 0x0F0F0F0F;
        y = (y | (y << 2)) & 0x33333333;
        y = (y | (y << 1)) & 0x55555555;
        return x | (y << 1);
    }
}
```

Note the reference and this port both use 32-bit masks; the 16-bit pixel coordinate case is what the game uses (max observed dimension 256), so the masks are sufficient.

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~MortonTests"`
Expected: PASS (5 facts).

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Textures/Morton.cs src/Gizmo86.Core.Tests/MortonTests.cs
git commit -m "feat(core): add Morton Z-order scanline mapping for TXFL codec"
```

---

### Task 2: `TxflHeader`, `TxflFormat`, `TxflException`

**Files:**
- Create: `src/Gizmo86.Core/Textures/TxflException.cs`
- Create: `src/Gizmo86.Core/Textures/TxflFormat.cs`
- Create: `src/Gizmo86.Core/Textures/TxflHeader.cs`
- Test: `src/Gizmo86.Core.Tests/TxflHeaderTests.cs`

**Interfaces:**
- Consumes: nothing (pure data + parse).
- Produces:
  - `public enum TxflPixelFormat : ushort { Dxt1 = 0x048E, Dxt3 = 0x0890, BytePalette = 0x088D, Rgba32 = 0x208C }`
  - `public sealed class TxflHeader` with `string Name { get; }`, `TxflPixelFormat Format { get; }`, `ushort Width { get; }`, `ushort Height { get; }`, `byte SubFormat { get; }`, `uint Flags { get; }`, `ushort Mipmaps { get; }`, `bool HasMipmaps => (Flags & 0x20) != 0`, `uint PixelCount => (uint)Width * Height`, plus `public static (TxflHeader Header, int PayloadOffset) Parse(ReadOnlySpan<byte> source)` and `public byte[] Save(string name)`.
  - `public class TxflException : Exception` with an `int Offset` property (byte offset into the source that failed), mirroring `ArcFormatException`.
  - `public const int MaximumNameLength = 1024;` on `TxflHeader` (matches `ArcArchiveReader.MaximumNameLength`; observed max texture name is 43 chars).

- [ ] **Step 1: Write the failing tests**

```csharp
using System.Buffers.Binary;
using System.Text;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class TxflHeaderTests
{
    // Header for name "test", DXT1 64x32, subFormat 0, flags 0x490, mipmaps 0.
    private static byte[] BuildHeader(string name, ushort formatId, ushort width, ushort height,
        byte subFormat, uint flags, ushort mipmaps)
    {
        var result = new List<byte>();
        result.AddRange(new byte[] { 0x54, 0x58, 0x46, 0x4C }); // "TXFL"
        result.AddRange(Encoding.Latin1.GetBytes(name));
        result.Add(0);
        result.Add((byte)formatId); result.Add((byte)(formatId >> 8));
        result.Add((byte)width); result.Add((byte)(width >> 8));
        result.Add((byte)height); result.Add((byte)(height >> 8));
        result.Add(subFormat);
        result.AddRange(new byte[3]);
        result.Add((byte)flags); result.Add((byte)(flags >> 8)); result.Add((byte)(flags >> 16)); result.Add((byte)(flags >> 24));
        result.Add((byte)mipmaps); result.Add((byte)(mipmaps >> 8));
        result.AddRange(new byte[4]);
        result.Add(0xAA); // first payload byte: the callers assert PayloadOffset points here
        return result.ToArray();
    }

    [Fact]
    public void ParsesKnownHeader()
    {
        var (header, offset) = TxflHeader.Parse(BuildHeader("test", 0x048E, 64, 32, 0, 0x490, 0));

        Assert.Equal("test", header.Name);
        Assert.Equal(TxflPixelFormat.Dxt1, header.Format);
        Assert.Equal(64, header.Width);
        Assert.Equal(32, header.Height);
        Assert.Equal(0, header.SubFormat);
        Assert.Equal(0x490u, header.Flags);
        Assert.False(header.HasMipmaps);
        Assert.Equal(0, header.Mipmaps);
        // 4 (magic) + 5 (name+NUL) + 20 (fixed fields) = 29; payload starts at 29.
        Assert.Equal(29, offset);
    }

    [Fact]
    public void MipFlagIsReadAsBit0x20()
    {
        var (header, _) = TxflHeader.Parse(BuildHeader("m", 0x088D, 16, 16, 0, 0x000004B3, 5));
        Assert.True(header.HasMipmaps);
        Assert.Equal(5, header.Mipmaps);
    }

    [Fact]
    public void NameIsLatin1AndNulTerminated()
    {
        var bytes = new List<byte>(BuildHeader("short", 0x048E, 4, 4, 0, 0, 0));
        // "short\0" is 6 bytes; the builder wrote "test\0". Edit bytes 4..9 to "short\0".
        byte[] nameBytes = Encoding.Latin1.GetBytes("short");
        for (int i = 0; i < nameBytes.Length; i++) bytes[4 + i] = nameBytes[i];
        bytes[4 + nameBytes.Length] = 0;

        var (header, _) = TxflHeader.Parse(bytes.ToArray());
        Assert.Equal("short", header.Name);
    }

    [Theory]
    [InlineData(new byte[] { 0x4C, 0x46, 0x58, 0x54, 0x41, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 })] // "LFXT"
    public void GameCubeMagicIsRejectedWithPcMessage(byte[] source)
    {
        var error = Assert.Throws<TxflException>(() => TxflHeader.Parse(source));
        Assert.Contains("PC", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ShortHeaderThrowsTruncation()
    {
        // The 4-byte "TXFL" magic is the entire input: magic passes, then the name scan finds
        // no NUL terminator and reports it.
        var error = Assert.Throws<TxflException>(() => TxflHeader.Parse(new byte[] { 0x54, 0x58, 0x46, 0x4C }));
        Assert.Contains("NUL-terminated", error.Message);
    }

    [Fact]
    public void SaveReproducesBytes()
    {
        byte[] original = BuildHeader("save-me", 0x048E, 128, 64, 0, 0x490, 0);
        var (header, _) = TxflHeader.Parse(original);
        byte[] saved = header.Save("save-me");
        Assert.Equal(original.AsSpan(0, original.Length - 1), saved.AsSpan());
    }
}
```

The `SaveReproducesBytes` test builds `original` with a trailing `0xAA` sentinel and compares everything before it — because `Save` reproduces only the header, not the payload, and the builder appends a sentinel as its "first payload byte".

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~TxflHeaderTests"`
Expected: build fails — types do not exist.

- [ ] **Step 3: Write the implementation**

```csharp
namespace Gizmo86.Core.Textures;

public sealed class TxflException : Exception
{
    public TxflException(int offset, string message)
        : base(message)
    {
        Offset = offset;
    }

    public TxflException(int offset, string message, Exception innerException)
        : base(message, innerException)
    {
        Offset = offset;
    }

    public int Offset { get; }
}
```

```csharp
namespace Gizmo86.Core.Textures;

public enum TxflPixelFormat : ushort
{
    Dxt1 = 0x048E,
    Dxt3 = 0x0890,
    BytePalette = 0x088D,
    Rgba32 = 0x208C,
}
```

```csharp
using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Textures;

public sealed class TxflHeader
{
    public const int MaximumNameLength = 1024;

    private const uint MagicTxfl = 0x4C465854; // little-endian read of the bytes "TXFL" (54 58 46 4C)

    public TxflHeader(string name, TxflPixelFormat format, ushort width, ushort height,
        byte subFormat, uint flags, ushort mipmaps)
    {
        Name = name;
        Format = format;
        Width = width;
        Height = height;
        SubFormat = subFormat;
        Flags = flags;
        Mipmaps = mipmaps;
    }

    public string Name { get; }

    public TxflPixelFormat Format { get; }

    public ushort Width { get; }

    public ushort Height { get; }

    public byte SubFormat { get; }

    public uint Flags { get; }

    public ushort Mipmaps { get; }

    public bool HasMipmaps => (Flags & 0x20) != 0;

    public uint PixelCount => (uint)Width * Height;

    public static (TxflHeader Header, int PayloadOffset) Parse(ReadOnlySpan<byte> source)
    {
        int position = 0;

        if (source.Length < 4)
            throw new TxflException(position, $"A TXFL texture needs at least a 4-byte magic but this one is {source.Length} byte(s) long.");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(source);
        if (magic == 0x5458464C) // little-endian read of the bytes "LFXT" (4C 46 58 54)
            throw new TxflException(0, "This file starts \"LFXT\", the GameCube TXFL magic. The PC edition is \"TXFL\"; this codec handles the PC format only.");
        if (magic != MagicTxfl)
        {
            string text = Encoding.Latin1.GetString(source.Slice(0, 4));
            throw new TxflException(0, $"Expected a \"TXFL\" magic but the file starts the bytes {Convert.ToHexString(source.Slice(0, 4))}{(IsPrintable(text) ? $" ('{text}')" : "")}.");
        }
        position += 4;

        int nameStart = position;
        int nameLength = source[position..].IndexOf((byte)0);
        if (nameLength < 0)
            throw new TxflException(position, $"The texture name is not NUL-terminated within the source.");
        if (nameLength > MaximumNameLength)
            throw new TxflException(position, $"The texture name is {nameLength} bytes, exceeding the maximum of {MaximumNameLength}.");
        for (int i = 0; i < nameLength; i++)
        {
            // Latin1 is lossless for bytes 0..0xFF, but bytes below 0x20 are control
            // characters that would reach terminal output. The game's names are ASCII;
            // declining anything above 0x7E keeps the CLI output clean and matches the
            // arc reader's stricter boundary for printable text.
            if (source[position + i] > 0x7E)
                throw new TxflException(position, $"The texture name contains a non-ASCII byte 0x{source[position + i]:X2}.");
        }
        string name = Encoding.Latin1.GetString(source.Slice(position, nameLength));
        position += nameLength + 1;

        if (source.Length - position < 20)
            throw new TxflException(position, $"The header needs 20 more bytes of fixed fields but only {source.Length - position} remain.");

        ushort formatId = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(position));
        ushort width = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(position + 2));
        ushort height = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(position + 4));
        byte subFormat = source[position + 6];
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(position + 10));
        ushort mipmaps = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(position + 14));
        position += 20;

        TxflPixelFormat format = formatId switch
        {
            (ushort)TxflPixelFormat.Dxt1 => TxflPixelFormat.Dxt1,
            (ushort)TxflPixelFormat.Dxt3 => TxflPixelFormat.Dxt3,
            (ushort)TxflPixelFormat.BytePalette => TxflPixelFormat.BytePalette,
            (ushort)TxflPixelFormat.Rgba32 => TxflPixelFormat.Rgba32,
            _ => throw new TxflException(position - 20, $"Unsupported pixel format 0x{formatId:X4}."),
        };

        var header = new TxflHeader(name, format, width, height, subFormat, flags, mipmaps);
        return (header, position);
    }

    // The header with a fresh name. Used by the encoder: the wire layout is identical, and
    // Save is the byte-identity contract the parity fixture asserts against Parse's output.
    public byte[] Save(string name)
    {
        if (name.Length > MaximumNameLength)
            throw new ArgumentOutOfRangeException(nameof(name), $"The name must be at most {MaximumNameLength} characters.");
        foreach (char character in name)
        {
            if (character > 0x7E || character < 0x20)
                throw new ArgumentException($"The name contains a non-printable or non-ASCII character (U+{(int)character:X4}).", nameof(name));
        }

        var result = new byte[4 + name.Length + 1 + 20];
        int position = 0;
        BinaryPrimitives.WriteUInt32LittleEndian(result, MagicTxfl);
        position += 4;
        Encoding.Latin1.GetBytes(name, result.AsSpan(position, name.Length));
        position += name.Length;
        result[position++] = 0;
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(position), (ushort)Format);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(position + 2), Width);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(position + 4), Height);
        result[position + 6] = SubFormat;
        // positions 7..9 and 16..19 stay zero: the array is zero-initialized and the wire
        // layout reserves those bytes between subFormat and flags, and after mipmaps.
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(position + 10), Flags);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(position + 14), Mipmaps);
        return result;
    }

    private static bool IsPrintable(string text) => text.All(character => character >= 0x20 && character <= 0x7E);
}
```

Header `Save` writes the *same* `Format`, `Width`, `Height`, `SubFormat`, `Flags`, `Mipmaps` values the encoder supplies; for a decoded→encoded texture the encoder supplies canonical values (see Task 8). The `Save/Parse` round trip is what the parity fixture uses to prove header identity.

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~TxflHeaderTests"`
Expected: PASS (6 facts).

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Textures/TxflException.cs src/Gizmo86.Core/Textures/TxflFormat.cs src/Gizmo86.Core/Textures/TxflHeader.cs src/Gizmo86.Core.Tests/TxflHeaderTests.cs
git commit -m "feat(core): add TXFL header parse/save with little-endian PC layout"
```

---

### Task 3: `Dxt1Decoder`

**Files:**
- Create: `src/Gizmo86.Core/Textures/Decoding/Dxt1Decoder.cs`
- Test: `src/Gizmo86.Core.Tests/Dxt1DecoderTests.cs`

**Interfaces:**
- Consumes: `TxflPixelFormat`, `TxflException` (Task 2). No Morton.
- Produces:
  - `public static class Dxt1Decoder` with
    - `public static void Decode(ReadOnlySpan<byte> payload, int width, int height, Span<byte> rgba)` — decodes the whole texture, one 4×4 block at a time in D3D row-major block order.
    - `internal static void DecodeBlockColors(ReadOnlySpan<byte> block, Span<byte> colorsSixteenRgba)` — 8-byte BC1 color-sub-block → 16×4 bytes of RGB bytes with **alpha already resolved** (255 opaque, 0 for index 3 in 3-color mode). Used directly by `Dxt3Decoder` in Task 4.
    - `internal static byte[] (helper) BuildPalette(ushort c0, ushort c1)` — unused in this task; DXT3 color reuse reads the 8 color bytes directly and delegates to `DecodeBlockColors`.

BC1 decode rules (must match BCnEncoder, the reference decoder, so the live PNG diff passes):
- Compare the full 16-bit endpoint values `c0` and `c1` (packed 565), as unsigned integers.
- If `c0 > c1` (4-color mode): palette = `c0, c1, (2*c0 + c1)/3, (c0 + 2*c1)/3`, alpha 255 for all four entries.
- Else (3-color + transparent mode): palette = `c0, c1, (c0 + c1)/2, transparent`, where the transparent entry is `(0,0,0,0)` and the first three have alpha 255.
- Interpolation is done per channel in 8-bit space with integer division *truncating* (BCnEncoder's `(2*a+b)/3` semantics). To guarantee parity with the reference, do the interpolation **after** the 565→888 expansion of each of the four palette entries, then divide.
- Indices: 32 bits, pixel index `i` (0..15, block-local row-major `x = i%4, y = i/4`) is `(packed >> (2*i)) & 3`, matching D3D LSB-first ordering.
- 565 expansion: `R5 → (r<<3)|(r>>2)`, `G6 → (g<<2)|(g>>4)`, `B5 → (b<<3)|(b>>2)`.

- [ ] **Step 1: Write the failing tests**

```csharp
using System.Buffers.Binary;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class Dxt1DecoderTests
{
    private static byte[] Block(ushort c0, ushort c1, uint indices) =>
        new[] { (byte)c0, (byte)(c0 >> 8), (byte)c1, (byte)(c1 >> 8) }
            .Concat(new[] { (byte)indices, (byte)(indices >> 8), (byte)(indices >> 16), (byte)(indices >> 24) })
            .ToArray();

    private static byte[] DecodeSingleBlock(byte[] payload, int width = 4, int height = 4)
    {
        var rgba = new byte[width * height * 4];
        Dxt1Decoder.Decode(payload, width, height, rgba);
        return rgba;
    }

    [Fact]
    public void OpaqueFourColorBlockWithAllZeroIndices()
    {
        // c0=0x0000 (black), c1=0xFFFF (white): c0 < c1, so this would be 3-color+transparent.
        // Use c0 > c1 with c0=0xFFFF (white), c1=0x0000 (black) -> 4-color.
        byte[] rgba = DecodeSingleBlock(Block(0xFFFF, 0x0000, 0)); // all indices 0
        for (int p = 0; p < 16; p++)
        {
            Assert.Equal(255, rgba[p * 4 + 0]); // R, all white
            Assert.Equal(255, rgba[p * 4 + 1]);
            Assert.Equal(255, rgba[p * 4 + 2]);
            Assert.Equal(255, rgba[p * 4 + 3]);
        }
    }

    [Fact]
    public void TransparentModeIndexThreeIsAlphaZero()
    {
        // c0=0x0000, c1=0x0001 -> 3-color+transparent (c0 <= c1).
        // indices = 3 for pixel 0 (bit pair 00 -> value 3), 0 elsewhere.
        byte[] rgba = DecodeSingleBlock(Block(0x0000, 0x0001, 3));
        Assert.Equal(0, rgba[0 * 4 + 3]);
        Assert.Equal(255, rgba[1 * 4 + 3]);
    }

    [Fact]
    public void IntermediateColorUsesTruncatedBlend()
    {
        // 4-color mode, c0=0xFFFF (white),(255,255,255) and c1=0x0000 (black).
        // index 2 -> (2*255 + 0)/3 = 170. Expand sees (0xFFFF) expands to (255,255,255).
        byte[] rgba = DecodeSingleBlock(Block(0xFFFF, 0x0000, 2u << (2 * 1))); // index 2 at pixel 1
        Assert.Equal(255, rgba[0]);     // c0 white
        Assert.Equal(255, rgba[1]);
        Assert.Equal(255, rgba[2]);
        Assert.Equal(170, rgba[4]);     // c2 = (2*255+0)/3 = 170
        Assert.Equal(170, rgba[5]);
        Assert.Equal(170, rgba[6]);
    }

    [Fact]
    public void SecondBlockIsPlacedAtOffset()
    {
        // Two 4x4 blocks side by side: width 8, height 4. First block all-white (c0=0xFFFF, c1=0x0000
        // -> 4-color mode), second block all-black (c0=0x0000, c1=0xFFFE -> 3-color+transparent mode,
        // but index 0 selects c0 = black, so the assert below still reads 0).
        var payload = new List<byte>();
        payload.AddRange(Block(0xFFFF, 0x0000, 0));                 // block at payload offset 0
        payload.AddRange(Block(0x0000, 0xFFFE, 0));                 // block at payload offset 8
        byte[] rgba = DecodeSingleBlock(payload.ToArray(), 8, 4);
        // Left 4x4 = white
        Assert.Equal(255, rgba[(0 * 4 + 0) * 4]);
        // Right 4x4 = black
        Assert.Equal(0, rgba[(0 * 4 + 4) * 4]);
    }

    [Fact]
    public void TruncationThrows()
    {
        var error = Assert.Throws<TxflException>(() => Dxt1Decoder.Decode(new byte[7], 4, 4, new byte[64]));
        Assert.Contains("payload", error.Message, StringComparison.Ordinal);
    }
}
```

Note: `Block(0xFFFF, 0x0000, 0)`: packed `c0=0xFFFF > c1=0x0000`, so 4-color mode, correct. `Block(0x0000, 0xFFFE, 0)`: `c0=0x0000 < c1=0xFFFE`, so the decoder treats it as **3-color+transparent** mode. Pixel index 0 still selects `c0` (black, alpha 255 — in 3-color mode indices 0..2 are opaque and only index 3 is transparent), and all indices are 0, so the block decodes to opaque black. The assertion `Assert.Equal(0, ...)` therefore holds as-is. Keep `Block(0x0000, 0xFFFE, 0)` — do **not** switch to `Block(0xFFFE, 0x0000, 0)` (that would decode to `c0` = 565-packed `0xFFFE` → (255,255,~115), failing the assertion). The distinction matters only if a future test assigns index 2 or 3 to a pixel inside this block.

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~Dxt1DecoderTests"`
Expected: build fails — `Dxt1Decoder` does not exist.

- [ ] **Step 3: Write the implementation**

```csharp
using System.Buffers.Binary;

namespace Gizmo86.Core.Textures.Decoding;

// Standard D3D/BC1 decode. Width and height must each be a multiple of 4 (validated by the
// caller); blocks iterate in row-major order. Color0 > color1 selects 4-color mode; otherwise
// the fourth palette slot is transparent. The interpolation and index bit order match
// BCnEncoder, which authored the reference PNG used by the live parity test.
public static class Dxt1Decoder
{
    public static void Decode(ReadOnlySpan<byte> payload, int width, int height, Span<byte> rgba)
    {
        int blocksAcross = width / 4;
        int blocksDown = height / 4;
        long required = (long)blocksAcross * blocksDown * 8;
        if (payload.Length < required)
            throw new TxflException(0, $"A DXT1 texture of {width}x{height} needs at least {required} payload bytes but only {payload.Length} were provided.");

        var blockColors = new byte[16 * 4];
        for (int by = 0; by < blocksDown; by++)
        {
            for (int bx = 0; bx < blocksAcross; bx++)
            {
                int payloadOffset = (by * blocksAcross + bx) * 8;
                ReadOnlySpan<byte> block = payload.Slice(payloadOffset, 8);
                DecodeBlockColors(block, blockColors);

                int pixelBlockOffset = (by * 4) * (width * 4) + (bx * 4) * 4;
                for (int py = 0; py < 4; py++)
                {
                    for (int px = 0; px < 4; px++)
                    {
                        int src = (py * 4 + px) * 4;
                        int dst = pixelBlockOffset + py * (width * 4) + px * 4;
                        rgba[dst + 0] = blockColors[src + 0];
                        rgba[dst + 1] = blockColors[src + 1];
                        rgba[dst + 2] = blockColors[src + 2];
                        rgba[dst + 3] = blockColors[src + 3];
                    }
                }
            }
        }
    }

    internal static void DecodeBlockColors(ReadOnlySpan<byte> block, Span<byte> colorsSixteenRgba)
    {
        ushort c0Raw = BinaryPrimitives.ReadUInt16LittleEndian(block);
        ushort c1Raw = BinaryPrimitives.ReadUInt16LittleEndian(block.Slice(2));
        uint bits = BinaryPrimitives.ReadUInt32LittleEndian(block.Slice(4));

        var c0 = Expand565(c0Raw);
        var c1 = Expand565(c1Raw);

        byte[] palette;
        if (c0Raw > c1Raw)
        {
            palette = new byte[]
            {
                c0_r, c0_g, c0_b, 255,
                c1_r, c1_g, c1_b, 255,
                (byte)((2 * c0_r + c1_r) / 3), (byte)((2 * c0_g + c1_g) / 3), (byte)((2 * c0_b + c1_b) / 3), 255,
                (byte)((c0_r + 2 * c1_r) / 3), (byte)((c0_g + 2 * c1_g) / 3), (byte)((c0_b + 2 * c1_b) / 3), 255,
            };
        }
        else
        {
            palette = new byte[]
            {
                c0_r, c0_g, c0_b, 255,
                c1_r, c1_g, c1_b, 255,
                (byte)((c0_r + c1_r) / 2), (byte)((c0_g + c1_g) / 2), (byte)((c0_b + c1_b) / 2), 255,
                0, 0, 0, 0,
            };
        }

        for (int i = 0; i < 16; i++)
        {
            int index = (int)((bits >> (2 * i)) & 0x3u);
            int paletteOffset = index * 4;
            colorsSixteenRgba[i * 4 + 0] = palette[paletteOffset + 0];
            colorsSixteenRgba[i * 4 + 1] = palette[paletteOffset + 1];
            colorsSixteenRgba[i * 4 + 2] = palette[paletteOffset + 2];
            colorsSixteenRgba[i * 4 + 3] = palette[paletteOffset + 3];
        }
    }

    private static void Expand565(ushort raw, out byte r, out byte g, out byte b)
    {
        r = (byte)(((raw >> 11) << 3) | (raw >> 13));
        g = (byte)((((raw >> 5) & 0x3F) << 2) | ((raw >> 5) & 0x3F) >> 4);
        b = (byte)(((raw & 0x1F) << 3) | ((raw & 0x1F) >> 2));
    }
}
```

(Note: the `DecodeBlockColors` body above uses `c0_r` etc.; write it with out-var extracts, e.g. `Expand565(c0Raw, out byte c0_r, out byte c0_g, out byte c0_b);`.)

The `DecodeBlockColors` palette entries put the expanded colors first (color0, color1, then the interpolations) — the same palette order used by `Dxt1Encoder.BuildPalette` in Task 7, and both interpolate **after** expansion with truncating integer division.

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~Dxt1DecoderTests"`
Expected: PASS (5 facts).

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Textures/Decoding/Dxt1Decoder.cs src/Gizmo86.Core.Tests/Dxt1DecoderTests.cs
git commit -m "feat(core): add BC1 (DXT1) block decoder"
```

---

### Task 4: `Dxt3Decoder`

**Files:**
- Create: `src/Gizmo86.Core/Textures/Decoding/Dxt3Decoder.cs`
- Test: `src/Gizmo86.Core.Tests/Dxt3DecoderTests.cs`

**Interfaces:**
- Consumes: `Dxt1Decoder.DecodeBlockColors` (Task 3), `TxflException` (Task 2).
- Produces: `public static class Dxt3Decoder` with `public static void Decode(ReadOnlySpan<byte> payload, int width, int height, Span<byte> rgba)`.

BC2 block = 16 bytes. First 8 bytes: 16 4-bit alpha values, LSB-first nibble interleave (`alpha[i] = (rawAlphaByte[i/2] >> (4*(i%2))) & 0xF`, scaled `* 17`). Next 8 bytes: the exact BC1 color block consumed by `Dxt1Decoder.DecodeBlockColors`. RGBA = color RGB + the block's per-pixel alpha.

- [ ] **Step 1: Write the failing tests**

```csharp
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class Dxt3DecoderTests
{
    private static byte[] DecodeSingleBlock(byte[] payload, int width = 4, int height = 4)
    {
        var rgba = new byte[width * height * 4];
        Dxt3Decoder.Decode(payload, width, height, rgba);
        return rgba;
    }

    [Fact]
    public void AlphaNibbleIsScaledAndApplied()
    {
        // 16-bit alpha word: pixel 0 gets nibble with value 8 -> alpha 8*17 = 136.
        var payload = new byte[16];
        payload[0] = 0x08; // pixel 0 nibble (LSB 4 bits)
        payload[1] = 0x00;
        // color sub-block (bytes 8..15): opaque black (c0=0x0000,c1=0xFFFE -> 3-color+transparent, but index 0 = black)
        payload[8] = 0x00; payload[9] = 0x00;
        payload[10] = 0xFE; payload[11] = 0xFF;

        byte[] rgba = DecodeSingleBlock(payload);
        Assert.Equal(136, rgba[0 * 4 + 3]); // alpha of pixel 0
    }

    [Fact]
    public void ColorHalfReusesBc1Block()
    {
        var payload = new byte[16];
        payload[0] = 0x0F;
        payload[1] = 0x00;
        // c0=0xFFFF (white), c1=0x0000 (black) -> 4-color, index 0 -> white
        payload[8] = 0xFF; payload[9] = 0xFF;
        payload[10] = 0x00; payload[11] = 0x00;

        byte[] rgba = DecodeSingleBlock(payload);
        Assert.Equal(255, rgba[0]);          // R: c0 white
        Assert.Equal(255, rgba[0 * 4 + 3]); // alpha nibble 0x0F * 17 = 255
    }

    [Fact]
    public void TruncationThrows()
    {
        var error = Assert.Throws<TxflException>(() => Dxt3Decoder.Decode(new byte[12], 4, 4, new byte[64]));
        Assert.Contains("payload", error.Message, StringComparison.Ordinal);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~Dxt3DecoderTests"`
Expected: build fails — type does not exist.

- [ ] **Step 3: Write the implementation**

```csharp
using System.Buffers.Binary;

namespace Gizmo86.Core.Textures.Decoding;

// D3D/BC2 block: leading 8 bytes of 4-bit alpha, trailing 8 bytes of BC1 color.
public static class Dxt3Decoder
{
    public static void Decode(ReadOnlySpan<byte> payload, int width, int height, Span<byte> rgba)
    {
        int blocksAcross = width / 4;
        int blocksDown = height / 4;
        long required = (long)blocksAcross * blocksDown * 16;
        if (payload.Length < required)
            throw new TxflException(0, $"A DXT3 texture of {width}x{height} needs at least {required} payload bytes but only {payload.Length} were provided.");

        var blockColors = new byte[16 * 4];
        for (int by = 0; by < blocksDown; by++)
        {
            for (int bx = 0; bx < blocksAcross; bx++)
            {
                int payloadOffset = (by * blocksAcross + bx) * 16;
                ReadOnlySpan<byte> block = payload.Slice(payloadOffset, 16);

                // LSB-first nibble order: pixel i's 4-bit alpha is the low nibble of byte i/2 for
                // even pixels and the high nibble for odd ones.
                byte[] alpha = new byte[16];
                for (int i = 0; i < 16; i++)
                {
                    byte nibble = (byte)((block[i / 2] >> (4 * (i % 2))) & 0x0F);
                    alpha[i] = (byte)(nibble * 17);
                }

                Dxt1Decoder.DecodeBlockColors(block.Slice(8, 8), blockColors);
                for (int py = 0; py < 4; py++)
                {
                    for (int px = 0; px < 4; px++)
                    {
                        int src = (py * 4 + px) * 4;
                        int dst = (by * 4 + py) * (width * 4) + (bx * 4 + px) * 4;
                        rgba[dst + 0] = blockColors[src + 0];
                        rgba[dst + 1] = blockColors[src + 1];
                        rgba[dst + 2] = blockColors[src + 2];
                        rgba[dst + 3] = alpha[py * 4 + px];
                    }
                }
            }
        }
    }
}
```

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~Dxt3DecoderTests"`
Expected: PASS (3 facts).

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Textures/Decoding/Dxt3Decoder.cs src/Gizmo86.Core.Tests/Dxt3DecoderTests.cs
git commit -m "feat(core): add BC2 (DXT3) block decoder reusing BC1 color path"
```

---

### Task 5: `BytePaletteDecoder` and `Rgba32Decoder`

**Files:**
- Create: `src/Gizmo86.Core/Textures/Decoding/BytePaletteDecoder.cs`
- Create: `src/Gizmo86.Core/Textures/Decoding/Rgba32Decoder.cs`
- Test: `src/Gizmo86.Core.Tests/BytePaletteDecoderTests.cs`
- Test: `src/Gizmo86.Core.Tests/Rgba32DecoderTests.cs`

**Interfaces:**
- Consumes: `Morton.ToPayloadIndex` (Task 1), `TxflHeader` knowledge (Task 2), `TxflException`.
- Produces:
  - `public static class BytePaletteDecoder` with `public static int RequiredPayloadSize(int width, int height, ushort mipmaps)` and `public static void Decode(ReadOnlySpan<byte> payload, TxflHeader header, Span<byte> rgba)`.
  - `public static class Rgba32Decoder` with `public static void Decode(ReadOnlySpan<byte> payload, TxflHeader header, Span<byte> rgba)`.

BytePalette layout: pixel index stream (level 0 first, then each mip level halving — level 0 is `width*height` bytes at the payload start), then a **256-entry RGBA palette (1024 bytes) at the tail**. `RequiredPayloadSize` = `1024 + Σ (w*h)` over `Math.Max(1, mipmaps)` levels starting at full size. The index stream **is Morton-interleaved** (reference: `palette[data[ZOrder2DIndex(i, header_)]]`); decode reads level-0 indices via `payload[Morton.ToPayloadIndex(i, w, h)]`. Rgba32 is identical geometry but each pixel is 4 bytes, no palette, payload is exactly `w*h*4`.

Validation differs by format: **RGBA32 requires exactly `==` required size** (safe: of the 10 loose-tree RGBA32 files, none is mip-flagged, so an exactly-sized level-0 payload is unambiguous). **BytePalette requires `>=` required** (the 746 loose-tree BytePalette files include 44 mip-flagged ones whose mip tails we never rely on exactly; keep the lenient check so a truncated mip chain still decodes level 0 rather than throwing).

- [ ] **Step 1: Write the failing tests**

```csharp
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class BytePaletteDecoderTests
{
    private static TxflHeader Header(ushort w, ushort h, ushort mipmaps = 0) =>
        new("t", TxflPixelFormat.BytePalette, w, h, 0, mipmaps > 0 ? 0x20u : 0u, mipmaps);

    [Fact]
    public void PaletteIndexMapAppliesTailPalette()
    {
        // 4x4. Build a palette where entry 0 = red, entry 1 = green; everything else blue.
        var palette = new byte[256 * 4];
        for (int i = 0; i < 256; i++)
        {
            palette[i * 4 + 0] = 0;
            palette[i * 4 + 1] = 0;
            palette[i * 4 + 2] = 255;
            palette[i * 4 + 3] = 255;
        }
        palette[0 * 4 + 0] = 255; palette[0 * 4 + 1] = 0; palette[0 * 4 + 2] = 0;
        palette[1 * 4 + 0] = 0; palette[1 * 4 + 1] = 255; palette[1 * 4 + 2] = 0;

        // Index stream for a 4x4 square, Morton-ordered. We pin each index to the scanline's
        // Morton slot explicitly (indices[scanline] = indices[ToPayloadIndex(scanline, 4, 4)]).
        var indices = new byte[16];
        indices[Morton.ToPayloadIndex(0, 4, 4)] = 0; // scanline 0 -> index 0 -> red
        indices[Morton.ToPayloadIndex(1, 4, 4)] = 1; // scanline 1 -> index 1 -> green

        // Assemble: 16 index bytes + 1024-byte palette.
        var payload = new byte[16 + 1024];
        Array.Copy(indices, 0, payload, 0, 16);
        Array.Copy(palette, 0, payload, 16, 1024);

        var rgba = new byte[16 * 4];
        BytePaletteDecoder.Decode(payload, Header(4, 4), rgba);
        Assert.Equal(255, rgba[0]); // scanline 0: R red
        Assert.Equal(0, rgba[1]);
        Assert.Equal(0, rgba[4]);   // scanline 1: R green (0)
        Assert.Equal(255, rgba[5]); // scanline 1: G green (255)
    }

    [Fact]
    public void MustRejectShortPalette()
    {
        var error = Assert.Throws<TxflException>(() => BytePaletteDecoder.Decode(new byte[100], Header(4, 4), new byte[64]));
        Assert.Contains("palette", error.Message, StringComparison.Ordinal);
    }
}
```

```csharp
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class Rgba32DecoderTests
{
    private static TxflHeader Header(ushort w, ushort h) =>
        new("t", TxflPixelFormat.Rgba32, w, h, 0, 0, 0);

    [Fact]
    public void MortonPixelsAreDeinterleavedToRowMajor()
    {
        // 4x4, values = the Morton payload offset chosen so that a value N at the Morton slot
        // decodes to scanline N with distinct RGB (verify the mapping both ways).
        var payload = new byte[4 * 4 * 4];
        for (int i = 0; i < 16; i++)
        {
            int morton = Morton.ToPayloadIndex(i, 4, 4);
            payload[morton * 4 + 0] = (byte)morton;
            payload[morton * 4 + 1] = (byte)(morton * 2);
            payload[morton * 4 + 2] = 0;
            payload[morton * 4 + 3] = 255;
        }

        var rgba = new byte[16 * 4];
        Rgba32Decoder.Decode(payload, Header(4, 4), rgba);
        Assert.Equal(0, rgba[0]);          // scanline 0 = payload 0
        Assert.Equal(2, rgba[4 * 4]);      // scanline 4 = (x=0,y=1) -> Z-order slot 2 -> R=2
    }

    [Fact]
    public void MustRejectWrongLength()
    {
        var error = Assert.Throws<TxflException>(() => Rgba32Decoder.Decode(new byte[5 * 4], Header(4, 4), new byte[64]));
        Assert.Contains("payload", error.Message, StringComparison.Ordinal);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~BytePaletteDecoderTests|FullyQualifiedName~Rgba32DecoderTests"`
Expected: build fails — types do not exist.

- [ ] **Step 3: Write the implementation**

```csharp
namespace Gizmo86.Core.Textures.Decoding;

// 1-byte palette indices followed by a 256xRGBA palette at the very end of the payload.
public static class BytePaletteDecoder
{
    public static int RequiredPayloadSize(int width, int height, ushort mipmaps)
    {
        // Reference GetDataSize: palette 1024 bytes plus one index byte per pixel per
        // mip level, each level halving both dimensions. Level 0 always occupies full size.
        int result = 256 * 4;
        int w = width;
        int h = height;
        for (int level = 0; level < Math.Max(1, (int)mipmaps); level++)
        {
            result += w * h;
            w /= 2;
            h /= 2;
        }
        return result;
    }

    public static void Decode(ReadOnlySpan<byte> payload, TxflHeader header, Span<byte> rgba)
    {
        if (header.Width == 0 || header.Height == 0)
            throw new TxflException(0, "A texture with a zero dimension cannot be decoded.");
        int required = RequiredPayloadSize(header.Width, header.Height, header.Mipmaps);
        if (payload.Length < required)
            throw new TxflException(0, $"A BytePalette texture needs {required} payload bytes (including the 1024-byte tail palette) but only {payload.Length} were provided.");

        var palette = new byte[256 * 4];
        payload.Slice(payload.Length - 256 * 4, 256 * 4).CopyTo(palette);

        int pixelCount = header.Width * header.Height;
        for (int i = 0; i < pixelCount; i++)
        {
            int index = payload[Morton.ToPayloadIndex(i, header.Width, header.Height)]; // level-0 index stream
            int paletteOffset = index * 4;
            rgba[i * 4 + 0] = palette[paletteOffset + 0];
            rgba[i * 4 + 1] = palette[paletteOffset + 1];
            rgba[i * 4 + 2] = palette[paletteOffset + 2];
            rgba[i * 4 + 3] = palette[paletteOffset + 3];
        }
    }
}
```

Note: the index stream **is** Morton-interleaved, matching the RGBA32 payload ordering — the reference decodes `palette[data[ZOrder2DIndex(i, header_)]]` for BytePalette. `Morton.ToPayloadIndex(i, w, h)` is therefore the single deinterleave entry point shared by both decoders. The RGBA32 4×4 unit test *does* distinguish the two orderings (scanline 4's Z-order slot is 2, its row-major offset 4 — see corrected assertion above), and the live-scan test in Task 10 plus the reference PNG in the parity test carry the proof for non-square grids; the BytePalette unit test exercises the shared mapping and the tail-palette application.

```csharp
using System.Buffers.Binary;

namespace Gizmo86.Core.Textures.Decoding;

// Direct RGBA bytes stored in Morton order.
public static class Rgba32Decoder
{
    public static void Decode(ReadOnlySpan<byte> payload, TxflHeader header, Span<byte> rgba)
    {
        if (header.Width == 0 || header.Height == 0)
            throw new TxflException(0, "A texture with a zero dimension cannot be decoded.");
        long required = (long)header.Width * header.Height * 4;
        if (payload.Length != required)
            throw new TxflException(0, $"An RGBA32 texture needs exactly {required} payload bytes but {payload.Length} were provided.");

        int pixelCount = header.Width * header.Height;
        for (int i = 0; i < pixelCount; i++)
        {
            int morton = Morton.ToPayloadIndex(i, header.Width, header.Height);
            int src = morton * 4;
            rgba[i * 4 + 0] = payload[src + 0];
            rgba[i * 4 + 1] = payload[src + 1];
            rgba[i * 4 + 2] = payload[src + 2];
            rgba[i * 4 + 3] = payload[src + 3];
        }
    }
}
```

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~BytePaletteDecoderTests|FullyQualifiedName~Rgba32DecoderTests"`
Expected: PASS (4 facts).

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Textures/Decoding/BytePaletteDecoder.cs src/Gizmo86.Core/Textures/Decoding/Rgba32Decoder.cs src/Gizmo86.Core.Tests/BytePaletteDecoderTests.cs src/Gizmo86.Core.Tests/Rgba32DecoderTests.cs
git commit -m "feat(core): add BytePalette and RGBA32 decoders with Morton deinterleave"
```

---

### Task 6: `TxflCodec.Decode` and `TxflTexture`

**Files:**
- Create: `src/Gizmo86.Core/Textures/TxflTexture.cs`
- Create: `src/Gizmo86.Core/Textures/TxflCodec.cs`
- Test: `src/Gizmo86.Core.Tests/TxflCodecDecodeTests.cs`

**Interfaces:**
- Consumes: `TxflHeader.Parse` (Task 2), all four decoders (Tasks 3–5). Rejects any DXT1/DXT3 source whose dimensions are not multiples of 4.
- Produces:
  - `public sealed class TxflTexture` with `TxflHeader Header { get; }` and `byte[] Rgba32 { get; }`.
  - `public static class TxflCodec` with `public static TxflTexture Decode(ReadOnlySpan<byte> source)` and `public static byte[] DecodeForView(ReadOnlySpan<byte> source)` (returns just `Rgba32`, for the PPM sidecar path).

- [ ] **Step 1: Write the failing tests**

```csharp
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class TxflCodecDecodeTests
{
    // Builds a minimal DXT1 TXFL: header + one 4x4 block (all-zero color0/color1 gives a
    // well-formed 3-color+transparent block; indices 0 everywhere -> black opaque).
    private static byte[] Dxt1Txfl(ushort width, ushort height)
    {
        var result = new List<byte>();
        result.AddRange(new byte[] { 0x54, 0x58, 0x46, 0x4C });
        result.AddRange(System.Text.Encoding.Latin1.GetBytes("t"));
        result.Add(0);
        result.AddRange(new byte[] { 0x8E, 0x04, (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8), 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
        result.AddRange(new byte[8]);
        return result.ToArray();
    }

    [Fact]
    public void DecodeDxt1RunsAndReturnsKnownLayout()
    {
        var texture = TxflCodec.Decode(Dxt1Txfl(4, 4));
        Assert.Equal(4, texture.Header.Width);
        Assert.Equal(TxflPixelFormat.Dxt1, texture.Header.Format);
        Assert.Equal(4 * 4 * 4, texture.Rgba32.Length);
    }

    [Fact]
    public void DecodeRejectsNonMultipleOfFourDxt()
    {
        var error = Assert.Throws<TxflException>(() => TxflCodec.Decode(Dxt1Txfl(3, 4)));
        Assert.Contains("multiple of 4", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DecodeRejectsUnknownFormat()
    {
        var bytes = Dxt1Txfl(4, 4);
        bytes[6] = 0x55; bytes[7] = 0x55; // corrupt formatId (offset 6) to 0x5555; bytes[4..5] are the name "t\0" and must stay intact
        var error = Assert.Throws<TxflException>(() => TxflCodec.Decode(bytes));
        Assert.Contains("Unsupported", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DecodeRejectsTruncatedPayload()
    {
        var bytes = Dxt1Txfl(4, 4);
        Array.Resize(ref bytes, bytes.Length - 3);
        var error = Assert.Throws<TxflException>(() => TxflCodec.Decode(bytes));
        Assert.Contains("payload", error.Message, StringComparison.Ordinal);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~TxflCodecDecodeTests"`
Expected: build fails — types do not exist.

- [ ] **Step 3: Write the implementation**

```csharp
namespace Gizmo86.Core.Textures;

public sealed class TxflTexture
{
    public TxflTexture(TxflHeader header, byte[] rgba32)
    {
        Header = header;
        Rgba32 = rgba32;
    }

    public TxflHeader Header { get; }

    public byte[] Rgba32 { get; }
}
```

```csharp
using Gizmo86.Core.Textures.Decoding;

namespace Gizmo86.Core.Textures;

public static class TxflCodec
{
    public static TxflTexture Decode(ReadOnlySpan<byte> source)
    {
        var (header, payloadOffset) = TxflHeader.Parse(source);
        ReadOnlySpan<byte> payload = source.Slice(payloadOffset);

        if (header.Width == 0 || header.Height == 0)
            throw new TxflException(payloadOffset, $"A texture with a zero dimension ({header.Width}x{header.Height}) cannot be decoded.");

        long pixelBytes = (long)header.Width * header.Height * 4;
        if (pixelBytes > int.MaxValue)
            throw new TxflException(payloadOffset, $"The texture is too large ({header.Width}x{header.Height}) to decode into a single RGBA buffer.");

        switch (header.Format)
        {
            case TxflPixelFormat.Dxt1:
            case TxflPixelFormat.Dxt3:
                // DXT pixels are stored in D3D block order; both variants need a 4-multiple.
                if (header.Width % 4 != 0 || header.Height % 4 != 0)
                    throw new TxflException(payloadOffset,
                        $"A {header.Format} texture of {header.Width}x{header.Height} cannot be decoded: DXT block sizes require both dimensions to be a multiple of 4.");
                break;
        }

        var rgba = new byte[pixelBytes];
        switch (header.Format)
        {
            case TxflPixelFormat.Dxt1:
                Dxt1Decoder.Decode(payload, header.Width, header.Height, rgba);
                break;
            case TxflPixelFormat.Dxt3:
                Dxt3Decoder.Decode(payload, header.Width, header.Height, rgba);
                break;
            case TxflPixelFormat.BytePalette:
                BytePaletteDecoder.Decode(payload, header, rgba);
                break;
            case TxflPixelFormat.Rgba32:
                Rgba32Decoder.Decode(payload, header, rgba);
                break;
            default:
                throw new TxflException(payloadOffset, $"Unsupported pixel format 0x{(ushort)header.Format:X4}.");
        }

        return new TxflTexture(header, rgba);
    }

    public static byte[] DecodeForView(ReadOnlySpan<byte> source) => Decode(source).Rgba32;
}
```

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~TxflCodecDecodeTests"`
Expected: PASS (4 facts).

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Textures/TxflTexture.cs src/Gizmo86.Core/Textures/TxflCodec.cs src/Gizmo86.Core.Tests/TxflCodecDecodeTests.cs
git commit -m "feat(core): add TxflCodec.Decode dispatching across all four formats"
```

---

### Task 7: `Dxt1Encoder` — hand-rolled BC1 compressor

**Files:**
- Create: `src/Gizmo86.Core/Textures/Encoding/Dxt1Encoder.cs`
- Test: `src/Gizmo86.Core.Tests/Dxt1EncoderTests.cs`

**Note (T7-R3):** this task's new `namespace Gizmo86.Core.Textures.Encoding` shadows the bare identifier `Encoding` for every file in the parent `Gizmo86.Core.Textures` namespace (namespace-member lookup outranks using-directives), breaking `TxflHeader.cs:54/:74/:117` (`Encoding.Latin1`) with CS0234. Those three sites are fully qualified as `System.Text.Encoding.Latin1`. The namespace itself is required by Tasks 8/9 and stays.

**Interfaces:**
- Consumes: no decoder (independently testable). Compress `ReadOnlySpan<byte>` RGBA.
- Produces:
  - `public static class Dxt1Encoder` with
    - `public static byte[] CompressBlock(ReadOnlySpan<byte> blockRgba)` — 64 bytes → 8 payload bytes for one 4×4 block.
    - `internal static byte[] EncodeOpaqueBlock(ReadOnlySpan<byte> blockRgba)` — encodes without the alpha scan (used by the transparent path internally and by `EncodeBody` when a block has no transparent pixels).
    - `public static byte[] EncodeBody(ReadOnlySpan<byte> rgba, int width, int height, bool writeAlpha)` — row-major RGBA → BC1 payload, block order matching `Dxt1Decoder`.
    - `private static byte[] BuildPalette(ushort c0Raw, ushort c1Raw, bool transparent)` — 16 RGBA bytes for one block; formulas byte-identical to `Dxt1Decoder` (same `Expand565`, truncating `/3` and `/2`) so round-trip exactness holds without code sharing. Nothing is made `internal`/shared: the decoder's palette is built inline in `DecodeBlockColors`, and fidelity comes from matching formulas, not shared code.

Algorithm per block (deterministic, block-state-independent):
1. **Alpha scan** (only if `writeAlpha`): if any pixel `A < 128`, it is a **transparent block**: require `c0 <= c1` packed so the decoder enters 3-color+transparent mode; emit endpoints from the opaque pixels' bounding box with the lighter endpoint as `c0`, `c1` the darker, and if packed `c0 > c1`, swap them (never let packed collision flip the mode). All-transparent blocks emit the canonical `c0=0x0000, c1=0x0001, indices = 3 everywhere`. Assign opaque pixels to the nearest of `{c0, c1, avg}`, transparent pixels to index 3, **never** assigning index 3 to an opaque pixel.
2. **Opaque block**: bounding box in RGB; project each color onto the luma axis (`0.299R + 0.587G + 0.114B`); the min and max luminance pixels are the endpoint candidates; clamp both to 565. If packed `c0 <= c1`, swap so `c0 > c1` (opaque 4-color mode). **Never** use the transparent palette here.
3. **Endpoint refinement**: try both orderings of the two endpoint candidates, keep the ordering with the lower total squared RGB error over the 16 pixels (four candidate colors, including the truncating interpolations). This keeps the block's error deterministic and low, and the two candidates are the *actual* decoded pixel colors, which is what makes the second decode of a round trip land exactly on the first.
4. **Index assignment**: per pixel, nearest candidate by squared RGB distance; tie → the earlier candidate.

The palette builder (formulas byte-identical to `Dxt1Decoder.DecodeBlockColors`, which builds its own palette inline — "shared" means matched formulas, not shared code):
- `OpaquePalette(c0c1 packed numbers)` returns `[c0, c1, (2*c0+c1)/3, (c0+2*c1)/3]` for 4-color mode.
- `TransparentPalette(c0c1)` returns `[c0, c1, (c0+c1)/2, transparent]`.
Both use the **same** `Expand565` and **truncating** integer division as `Dxt1Decoder.DecodeBlockColors`, so `Decode(Encode(rgba)) == rgba` up to the 5→8-bit quantization boundary.

- [ ] **Step 1: Write the failing tests**

```csharp
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Tests;

public class Dxt1EncoderTests
{
    private static byte[] SolidBlock(byte r, byte g, byte b, byte a = 255)
    {
        var pixels = new byte[16 * 4];
        for (int i = 0; i < 16; i++)
        {
            pixels[i * 4 + 0] = r;
            pixels[i * 4 + 1] = g;
            pixels[i * 4 + 2] = b;
            pixels[i * 4 + 3] = a;
        }
        return pixels;
    }

    [Fact]
    public void SolidBlockEncodesToEightBytes()
    {
        byte[] encoded = Dxt1Encoder.CompressBlock(SolidBlock(0, 0, 0));
        Assert.Equal(8, encoded.Length);
    }

    [Fact]
    public void SolidBlockDecodesBackExact()
    {
        byte[] block = SolidBlock(132, 65, 33); // 565-exact: R=132 = (16<<3)|(16>>2), G=65 = (16<<2)|(16>>4), B=33 = (4<<3)|(4>>2)
        byte[] encoded = Dxt1Encoder.CompressBlock(block);
        var decoded = new byte[16 * 4];
        Dxt1Decoder.Decode(encoded, 4, 4, decoded);
        Assert.Equal(block, decoded);
    }

    [Fact]
    public void FullyTransparentBlockIsCanonical()
    {
        byte[] encoded = Dxt1Encoder.CompressBlock(SolidBlock(0, 0, 0, 0));
        // All indices are 3 (0xFFFF...), endpoints c0=0x0000,c1=0x0001 -> 3-color+transparent.
        Assert.Equal(new byte[] { 0x00, 0x00, 0x01, 0x00, 0xFF, 0xFF, 0xFF, 0xFF }, encoded);
    }

    [Fact]
    public void TransparentModeKeepsIndexThreeOnTransparentPixels()
    {
        var block = SolidBlock(200, 100, 50, 0);
        byte[] encoded = Dxt1Encoder.CompressBlock(block);
        var decoded = new byte[16 * 4];
        Dxt1Decoder.Decode(encoded, 4, 4, decoded);
        for (int i = 0; i < 16; i++)
            Assert.Equal(0, decoded[i * 4 + 3]); // all transparent
    }

    [Fact]
    public void TransparentBlockOpaquePixelsAlwaysDecodeOpaque()
    {
        // A transparent block forces the transparent palette [c0, c1, (c0+c1)/2, (0,0,0,0)].
        // Opaque pixels are matched against the three color entries only — never the transparent
        // slot — so every source-opaque pixel decodes with alpha 255. The opaque colors span
        // hues far from the dark endpoint, which is the arrangement most likely to accidentally
        // favour (0,0,0,0). This pins the plan's "never assign index 3 to an opaque pixel"
        // contract (T7-R1).
        var block = new byte[16 * 4];
        for (int i = 1; i < 16; i++)
        {
            block[i * 4 + 0] = (byte)(i * 12);
            block[i * 4 + 1] = (byte)(200 - i * 10);
            block[i * 4 + 2] = (byte)(40 + i * 10);
            block[i * 4 + 3] = 255;
        }
        // Pixel 0 stays all-zero: the one transparent pixel.

        byte[] encoded = Dxt1Encoder.CompressBlock(block);
        var decoded = new byte[16 * 4];
        Dxt1Decoder.Decode(encoded, 4, 4, decoded);
        for (int i = 0; i < 16; i++)
            Assert.Equal(i == 0 ? 0 : 255, decoded[i * 4 + 3]);
    }

    [Fact]
    public void DeterministicForSameInput()
    {
        byte[] first = Dxt1Encoder.CompressBlock(SolidBlock(55, 66, 77));
        byte[] second = Dxt1Encoder.CompressBlock(SolidBlock(55, 66, 77));
        Assert.Equal(first, second);
    }

    [Fact]
    public void OpaqueBlockIgnoresAlphaWhenWriteAlphaFalse()
    {
        var block = SolidBlock(200, 100, 50, 0);
        byte[] withAlpha = Dxt1Encoder.EncodeBody(block, 4, 4, true);
        byte[] noAlpha = Dxt1Encoder.EncodeBody(block, 4, 4, false);
        var decodedOpaque = new byte[16 * 4];
        Dxt1Decoder.Decode(noAlpha, 4, 4, decodedOpaque);
        for (int i = 0; i < 16; i++)
            Assert.Equal(255, decodedOpaque[i * 4 + 3]); // forced opaque
        Assert.NotEqual(withAlpha, noAlpha);
    }

    [Fact]
    public void EncodeBodyRejectsBadDimensions()
    {
        Assert.Throws<ArgumentException>(() => Dxt1Encoder.EncodeBody(new byte[16 * 4], 5, 4, true));
        Assert.Throws<ArgumentException>(() => Dxt1Encoder.EncodeBody(new byte[16 * 4], 4, 5, true));
        Assert.Throws<ArgumentException>(() => Dxt1Encoder.EncodeBody(new byte[15 * 4], 4, 4, true));
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~Dxt1EncoderTests"`
Expected: build fails — type does not exist.

- [ ] **Step 3: Write the implementation**

```csharp
using System.Buffers.Binary;

namespace Gizmo86.Core.Textures.Encoding;

// Deterministic, dependency-free BC1 compressor. Round-trip exactness (Decode(Encode(x)) == x
// for a block) rests on three rules that mirror Dxt1Decoder: endpoints are real decoded colors,
// interpolation is truncating division in 8-bit space after 565 expansion, and the transparent
// palette is used only when the alpha scan demands it.
public static class Dxt1Encoder
{
    public static byte[] CompressBlock(ReadOnlySpan<byte> blockRgba)
    {
        // Detect transparency.
        bool hasTransparent = false;
        for (int i = 0; i < 16; i++)
        {
            if (blockRgba[i * 4 + 3] < 128)
            {
                hasTransparent = true;
                break;
            }
        }
        return hasTransparent ? EncodeTransparentBlock(blockRgba) : EncodeOpaqueBlock(blockRgba);
    }

    public static byte[] EncodeBody(ReadOnlySpan<byte> rgba, int width, int height, bool writeAlpha)
    {
        if (width <= 0 || height <= 0 || width % 4 != 0 || height % 4 != 0)
            throw new ArgumentException($"BC1 blocks require both dimensions to be positive multiples of 4 (got {width}x{height}).");
        if (rgba.Length != width * height * 4)
            throw new ArgumentException($"The RGBA buffer length {rgba.Length} does not match {width}x{height} (expected {width * height * 4}).");

        int blocksAcross = width / 4;
        int blocksDown = height / 4;
        var result = new byte[blocksAcross * blocksDown * 8];
        var block = new byte[16 * 4];

        for (int by = 0; by < blocksDown; by++)
        {
            for (int bx = 0; bx < blocksAcross; bx++)
            {
                for (int py = 0; py < 4; py++)
                {
                    int srcRow = (by * 4 + py) * (width * 4) + bx * 4 * 4;
                    for (int px = 0; px < 4; px++)
                    {
                        int src = srcRow + px * 4;
                        int dst = (py * 4 + px) * 4;
                        block[dst + 0] = rgba[src + 0];
                        block[dst + 1] = rgba[src + 1];
                        block[dst + 2] = rgba[src + 2];
                        block[dst + 3] = rgba[src + 3];
                    }
                }

                byte[] encoded = writeAlpha ? CompressBlock(block) : EncodeOpaqueBlock(block); // writeAlpha=false must never run the alpha scan
                Array.Copy(encoded, 0, result, (by * blocksAcross + bx) * 8, 8);
            }
        }
        return result;
    }

    internal static byte[] EncodeOpaqueBlock(ReadOnlySpan<byte> blockRgba)
    {
        // 1. Find min/max luma pixels.
        int minIndex = 0, maxIndex = 0;
        double minLuma = double.MaxValue, maxLuma = double.MinValue;
        for (int i = 0; i < 16; i++)
        {
            double luma = 0.299 * blockRgba[i * 4 + 0] + 0.587 * blockRgba[i * 4 + 1] + 0.114 * blockRgba[i * 4 + 2];
            if (luma < minLuma) { minLuma = luma; minIndex = i; }
            if (luma > maxLuma) { maxLuma = luma; maxIndex = i; }
        }

        ushort c0Raw = Quantize565(blockRgba[minIndex * 4 + 0], blockRgba[minIndex * 4 + 1], blockRgba[minIndex * 4 + 2]);
        ushort c1Raw = Quantize565(blockRgba[maxIndex * 4 + 0], blockRgba[maxIndex * 4 + 1], blockRgba[maxIndex * 4 + 2]);

        // 2. Opaque 4-color mode requires c0 > c1.
        if (c0Raw <= c1Raw)
            (c0Raw, c1Raw) = (c1Raw, c0Raw);

        // 3. Refine: try both orderings; keep the lower-total-error one.
        if (BlockError(blockRgba, c0Raw, c1Raw) > BlockError(blockRgba, c1Raw, c0Raw))
            (c0Raw, c1Raw) = (c1Raw, c0Raw);

        return EmitBlock(c0Raw, c1Raw, blockRgba, transparent: false);
    }

    private static byte[] EncodeTransparentBlock(ReadOnlySpan<byte> blockRgba)
    {
        // Find opaque pixels' bounding box on the luma axis; the transparent ones are index 3.
        int opaqueCount = 0;
        int minIndex = -1, maxIndex = -1;
        double minLuma = double.MaxValue, maxLuma = double.MinValue;
        for (int i = 0; i < 16; i++)
        {
            if (blockRgba[i * 4 + 3] >= 128)
            {
                opaqueCount++;
                double luma = 0.299 * blockRgba[i * 4 + 0] + 0.587 * blockRgba[i * 4 + 1] + 0.114 * blockRgba[i * 4 + 2];
                if (luma < minLuma) { minLuma = luma; minIndex = i; }
                if (luma > maxLuma) { maxLuma = luma; maxIndex = i; }
            }
        }

        if (opaqueCount == 0)
        {
            // Canonical fully-transparent block: c0=0x0000, c1=0x0001, all indices 3.
            var result = new byte[8];
            BinaryPrimitives.WriteUInt16LittleEndian(result, 0x0000);
            BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(2), 0x0001);
            BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), 0xFFFFFFFF);
            return result;
        }

        ushort c0Raw = Quantize565(blockRgba[minIndex * 4 + 0], blockRgba[minIndex * 4 + 1], blockRgba[minIndex * 4 + 2]);
        ushort c1Raw = Quantize565(blockRgba[maxIndex * 4 + 0], blockRgba[maxIndex * 4 + 1], blockRgba[maxIndex * 4 + 2]);

        // 3-color+transparent mode requires c0 <= c1 so the decoder picks it.
        if (c0Raw > c1Raw)
            (c0Raw, c1Raw) = (c1Raw, c0Raw);

        // Refine by error, but never flip into the wrong mode: keep the candidate that stays
        // c0 <= c1 after both orderings.
        if (BlockError(blockRgba, c0Raw, c1Raw) > BlockErrorTransparent(blockRgba, c1Raw, c0Raw))
            (c0Raw, c1Raw) = (c1Raw, c0Raw);
        if (c0Raw > c1Raw) // safety: error refinement must not break the mode
            (c0Raw, c1Raw) = (c1Raw, c0Raw);

        return EmitBlock(c0Raw, c1Raw, blockRgba, transparent: true);
    }

    private static byte[] EmitBlock(ushort c0Raw, ushort c1Raw, ReadOnlySpan<byte> blockRgba, bool transparent)
    {
        var palette = BuildPalette(c0Raw, c1Raw, transparent);
        var result = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(result, c0Raw);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(2), c1Raw);

        uint bits = 0;
        for (int i = 0; i < 16; i++)
        {
            int alpha = blockRgba[i * 4 + 3];
            int index;
            if (transparent && alpha < 128)
            {
                index = 3;
            }
            else
            {
                // Opaque pixels are offered only the three color entries (c0, c1, avg); the
                // transparent slot is reserved for A < 128 pixels. This makes the plan's
                // "never assign index 3 to an opaque pixel" contract structural (T7-R1).
                index = NearestPaletteIndex(blockRgba, i, palette, transparent ? 3 : 4);
            }
            bits |= (uint)index << (2 * i);
        }
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), bits);
        return result;
    }

    // Shared with Dxt1Decoder: same expansion, same truncating interpolation. Keeping these
    // two copies identical is what makes Decode(Encode(x)) == x. When the encoder must produce
    // a color a 565 endpoint cannot express, the nearest 565-grounded color is chosen; the
    // decoder is then a fixed point of the encoder, which the parity fixture asserts.
    internal static int NearestPaletteIndex(ReadOnlySpan<byte> pixels, int pixel, byte[] palette, int candidateCount = 4)
    {
        int best = 0;
        long bestError = long.MaxValue;
        for (int candidate = 0; candidate < candidateCount; candidate++)
        {
            int dr = pixels[pixel * 4 + 0] - palette[candidate * 4 + 0];
            int dg = pixels[pixel * 4 + 1] - palette[candidate * 4 + 1];
            int db = pixels[pixel * 4 + 2] - palette[candidate * 4 + 2];
            long error = (long)dr * dr + (long)dg * dg + (long)db * db;
            if (error < bestError)
            {
                bestError = error;
                best = candidate;
            }
        }
        return best;
    }

    private static long BlockError(ReadOnlySpan<byte> block, ushort c0Raw, ushort c1Raw)
    {
        var palette = BuildPalette(c0Raw, c1Raw, false);
        long total = 0;
        for (int i = 0; i < 16; i++)
        {
            int idx = NearestPaletteIndex(block, i, palette);
            int dr = block[i * 4 + 0] - palette[idx * 4 + 0];
            int dg = block[i * 4 + 1] - palette[idx * 4 + 1];
            int db = block[i * 4 + 2] - palette[idx * 4 + 2];
            total += (long)dr * dr + (long)dg * dg + (long)db * db;
        }
        return total;
    }

    private static long BlockErrorTransparent(ReadOnlySpan<byte> block, ushort c0Raw, ushort c1Raw)
    {
        var palette = BuildPalette(c0Raw, c1Raw, true);
        long total = 0;
        for (int i = 0; i < 16; i++)
        {
            if (block[i * 4 + 3] < 128)
                continue; // transparent pixels match the transparent entry exactly
            int idx = NearestPaletteIndex(block, i, palette, 3); // opaque pixels: three color entries only, never the transparent slot (T7-R1)
            int dr = block[i * 4 + 0] - palette[idx * 4 + 0];
            int dg = block[i * 4 + 1] - palette[idx * 4 + 1];
            int db = block[i * 4 + 2] - palette[idx * 4 + 2];
            total += (long)dr * dr + (long)dg * dg + (long)db * db;
        }
        return total;
    }

    private static byte[] BuildPalette(ushort c0Raw, ushort c1Raw, bool transparent)
    {
        Expand565(c0Raw, out byte c0_r, out byte c0_g, out byte c0_b);
        Expand565(c1Raw, out byte c1_r, out byte c1_g, out byte c1_b);

        return transparent
            ? new byte[]
            {
                c0_r, c0_g, c0_b, 255,
                c1_r, c1_g, c1_b, 255,
                (byte)((c0_r + c1_r) / 2), (byte)((c0_g + c1_g) / 2), (byte)((c0_b + c1_b) / 2), 255,
                0, 0, 0, 0,
            }
            : new byte[]
            {
                c0_r, c0_g, c0_b, 255,
                c1_r, c1_g, c1_b, 255,
                (byte)((2 * c0_r + c1_r) / 3), (byte)((2 * c0_g + c1_g) / 3), (byte)((2 * c0_b + c1_b) / 3), 255,
                (byte)((c0_r + 2 * c1_r) / 3), (byte)((c0_g + 2 * c1_g) / 3), (byte)((c0_b + 2 * c1_b) / 3), 255,
            };
    }

    private static ushort Quantize565(byte r, byte g, byte b)
    {
        int r5 = r >> 3;
        int g6 = g >> 2;
        int b5 = b >> 3;
        return (ushort)((r5 << 11) | (g6 << 5) | b5);
    }

    private static void Expand565(ushort raw, out byte r, out byte g, out byte b)
    {
        r = (byte)(((raw >> 11) << 3) | (raw >> 13));
        g = (byte)((((raw >> 5) & 0x3F) << 2) | ((raw >> 5) & 0x3F) >> 4);
        b = (byte)(((raw & 0x1F) << 3) | ((raw & 0x1F) >> 2));
    }
}
```

For `SolidBlockDecodesBackExact`: the block is solid `(132,65,33)` — a **565-exact** color (`R=132=0b10000100`, `G=65=0b01000001`, `B=33=0b00100001` are all expressible as 5/6/5-bit values, so quantization never changes them). The encoder's luma min/max are the same pixel, so `c0Raw == c1Raw`; the `c0 > c1` enforce-swap sees an equality and leaves them equal. The decoder therefore reads `c0 == c1` → 3-color+transparent mode, and every pixel maps to index 0 = `c0` = the exact solid color. `Assert.Equal(block, decoded)` holds because 565 round-trips identically here. This is intentionally the same structural argument as the mixed-color `Decode(Encode(x)) == x` test at Task 8: the encoder reproduces its input *exactly only for 565-representable inputs*, which is why the Task 8 tests restrict themselves to synthetic 565-exact inputs (the `<= 12` per-channel budget in the parity test covers real textures, which quantize).

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~Dxt1EncoderTests"`
Expected: PASS (8 facts).

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Textures/Encoding/Dxt1Encoder.cs src/Gizmo86.Core.Tests/Dxt1EncoderTests.cs
git commit -m "feat(core): add deterministic BC1 (DXT1) compressor"
```

---

### Task 8: `TxflCodec.EncodeDxt1` round-trip, `PpmWriter`, header-identity fixture

**Files:**
- Create: `src/Gizmo86.Core/Textures/Encoding/PpmWriter.cs`
- Create: `src/Gizmo86.Core/Textures/TxflCodec.cs` (modify — add `EncodeDxt1`)
- Modify: `src/Gizmo86.Core/Textures/TxflCodec.cs` (already has `Decode`; add method)
- Test: `src/Gizmo86.Core.Tests/TxflCodecRoundTripTests.cs`
- Test: `src/Gizmo86.Core.Tests/PpmWriterTests.cs`

**Interfaces:**
- Consumes: `Dxt1Encoder.EncodeBody`, `TxflHeader.Save`, `TxflHeader.Parse` (Tasks 2, 7).
- Produces:
  - `public static byte[] TxflCodec.EncodeDxt1(ReadOnlySpan<byte> rgba, int width, int height, string name, bool writeAlpha = true)` — returns a complete TXFL file: canonical header (`flags = 0`, `mipmaps = 0`, format `Dxt1`) + `Dxt1Encoder.EncodeBody` payload. Validates `width`, `height` positive multiples of 4 that fit in the header's `ushort` field (≤ 65535 — see T9-R4), `rgba.Length == width*height*4`, name ≤ `TxflHeader.MaximumNameLength` (1024) chars printable ASCII, else `ArgumentException`/`ArgumentOutOfRangeException`.
  - `public static class PpmWriter` with `public static void WritePpm(string path, int width, int height, ReadOnlySpan<byte> rgba32)` — ASCII P3 PPM (header `P3\n{w} {h}\n255\n`, then `r g b ` per pixel, rows top-to-bottom). Minimal, viewable in any image tool.

- [ ] **Step 1: Write the failing tests**

```csharp
using System.Text;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Tests;

public class TxflCodecRoundTripTests
{
    // A synthetic 4x4 texture made of grayscale ramps 0, 85, 170, 255. These round-trip exactly
    // through the encoder: the min/max-luma endpoints are 0 and 255 (both 565-exact), the
    // enforced c0 > c1 swap yields a 4-color palette [255, 0, 170, 85], and because 255 is
    // divisible by 3 the interpolated values 170 = (2*255+0)/3 and 85 = (255+2*0)/3 are exact,
    // so every input pixel maps to itself.
    private static byte[] MeetRgba()
    {
        var rgba = new byte[4 * 4 * 4];
        for (int i = 0; i < 16; i++)
        {
            byte level = (byte)((i & 0x03) * 85); // 0, 85, 170, 255
            rgba[i * 4 + 0] = level;
            rgba[i * 4 + 1] = level;
            rgba[i * 4 + 2] = level;
            rgba[i * 4 + 3] = 255;
        }
        return rgba;
    }

    [Fact]
    public void HeaderIsByteIdenticalAcrossReencode()
    {
        byte[] rgba = MeetRgba();
        byte[] encoded = TxflCodec.EncodeDxt1(rgba, 4, 4, "meet");

        var (header, _) = TxflHeader.Parse(encoded);
        Assert.Equal("meet", header.Name);
        Assert.Equal(TxflPixelFormat.Dxt1, header.Format);
        Assert.Equal(4, header.Width);
        Assert.Equal(4, header.Height);
        Assert.False(header.HasMipmaps);
        Assert.Equal(0u, header.Flags);
        Assert.Equal(0, header.Mipmaps);
    }

    [Fact]
    public void EncodeThenDecodeIsFixedPoint()
    {
        byte[] rgba = MeetRgba();
        var first = TxflCodec.Decode(TxflCodec.EncodeDxt1(rgba, 4, 4, "meet"));

        // Re-encode the first decode, decode again: a fixed point.
        var second = TxflCodec.Decode(TxflCodec.EncodeDxt1(first.Rgba32, 4, 4, "meet"));
        Assert.Equal(first.Rgba32, second.Rgba32);

        // And the first decode reproduces the input byte-for-byte: endpoints 0/255 are 565-exact
        // and the interpolated 85/170 are exact because 255 divides by 3, so every pixel
        // round-trips exactly.
        byte[] decoded = TxflCodec.Decode(TxflCodec.EncodeDxt1(rgba, 4, 4, "meet")).Rgba32;
        Assert.Equal(rgba, decoded);
    }

    [Fact]
    public void WriteAlphaFalseForcesOpaque()
    {
        var rgba = new byte[4 * 4 * 4];
        Array.Fill(rgba, (byte)255);
        for (int i = 0; i < 16; i++) rgba[i * 4 + 3] = 0; // fully transparent input

        var opaque = TxflCodec.Decode(TxflCodec.EncodeDxt1(rgba, 4, 4, "t", writeAlpha: false));
        for (int i = 0; i < 16; i++)
            Assert.Equal(255, opaque.Rgba32[i * 4 + 3]);
    }

    [Fact]
    public void EncodeRejectsBadInput()
    {
        Assert.Throws<ArgumentException>(() => TxflCodec.EncodeDxt1(new byte[4 * 4 * 4], 5, 4, "t"));
        Assert.Throws<ArgumentException>(() => TxflCodec.EncodeDxt1(new byte[15 * 4], 4, 4, "t"));
        var longName = new string('a', TxflHeader.MaximumNameLength + 1); // 1025 > max 1024
        Assert.Throws<ArgumentOutOfRangeException>(() => TxflCodec.EncodeDxt1(new byte[4 * 4 * 4], 4, 4, longName));
    }
}
```

```csharp
using System.IO;
using System.Text;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class PpmWriterTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"ppm_{Guid.NewGuid():N}.ppm");

    public void Dispose() { if (File.Exists(_path)) File.Delete(_path); }

    [Fact]
    public void WritesAsciiP3WithExpectedHeader()
    {
        PpmWriter.WritePpm(_path, 2, 1, new byte[] { 255, 0, 0, 255, 0, 255, 0, 255 });
        string text = File.ReadAllText(_path);
        string[] lines = text.Split('\n');
        Assert.Equal("P3", lines[0]);
        Assert.Equal("2 1", lines[1]);
        Assert.Equal("255", lines[2]);
        Assert.Contains("255 0 0", lines[3]);
        Assert.Contains("0 255 0", lines[3]); // second pixel (0,255,0) green
    }

    [Fact]
    public void RowsAreTopToBottom()
    {
        PpmWriter.WritePpm(_path, 1, 2, new byte[] { 1, 0, 0, 255, 2, 0, 0, 255 });
        string text = File.ReadAllText(_path);
        Assert.True(text.IndexOf("1 0 0", StringComparison.Ordinal) < text.IndexOf("2 0 0", StringComparison.Ordinal));
    }
}
```

**Note (T8-R1):** this `PpmWriterTests` class must add `using Gizmo86.Core.Textures.Encoding;` (the class's `PpmWriter` lives in that namespace; the snippet's `using Gizmo86.Core.Textures;` alone does not resolve it — without the using, Step 4 fails with `CS0103 'PpmWriter' does not exist` even after `PpmWriter.cs` is created). Add it alongside the three usings shown.

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~TxflCodecRoundTripTests|FullyQualifiedName~PpmWriterTests"`
Expected: build fails — `EncodeDxt1` and `PpmWriter` missing.

- [ ] **Step 3: Write the implementation**

Add to `TxflCodec`:

```csharp
using System.Text;
using Gizmo86.Core.Textures.Encoding;

public static byte[] EncodeDxt1(ReadOnlySpan<byte> rgba, int width, int height, string name, bool writeAlpha = true)
{
    if (width <= 0 || height <= 0 || width % 4 != 0 || height % 4 != 0)
        throw new ArgumentException($"BC1 textures require both dimensions to be positive multiples of 4 (got {width}x{height}).", nameof(width));
    if (rgba.Length != width * height * 4)
        throw new ArgumentException($"The RGBA buffer length {rgba.Length} does not match {width}x{height} (expected {width * height * 4}).", nameof(rgba));
    if (name.Length > TxflHeader.MaximumNameLength)
        throw new ArgumentOutOfRangeException(nameof(name), $"The name must be at most {TxflHeader.MaximumNameLength} characters.");
    foreach (char character in name)
    {
        if (character > 0x7E || character < 0x20)
            throw new ArgumentException($"The name contains a non-printable or non-ASCII character (U+{(int)character:X4}).", nameof(name));
    }

    var header = new TxflHeader(name, TxflPixelFormat.Dxt1, (ushort)width, (ushort)height,
        subFormat: 0, flags: 0, mipmaps: 0);

    byte[] body = Dxt1Encoder.EncodeBody(rgba, width, height, writeAlpha);
    byte[] headerBytes = header.Save(name);

    var result = new byte[headerBytes.Length + body.Length];
    headerBytes.CopyTo(result, 0);
    body.CopyTo(result, headerBytes.Length);
    return result;
}
```

```csharp
using System.IO;

namespace Gizmo86.Core.Textures.Encoding;

// Minimal ASCII P3 PPM writer so a human can eyeball a decoded texture without any image
// library. Core stays BCL-only; PNG is not produced here.
public static class PpmWriter
{
    public static void WritePpm(string path, int width, int height, ReadOnlySpan<byte> rgba32)
    {
        if (rgba32.Length != width * height * 4)
            throw new ArgumentException($"The RGBA buffer length {rgba32.Length} does not match {width}x{height}.", nameof(rgba32));

        var builder = new System.Text.StringBuilder();
        builder.Append("P3\n").Append(width).Append(' ').Append(height).Append("\n255\n");
        for (int i = 0; i < width * height; i++)
        {
            builder.Append(rgba32[i * 4 + 0]).Append(' ');
            builder.Append(rgba32[i * 4 + 1]).Append(' ');
            builder.Append(rgba32[i * 4 + 2]).Append(' ');
            if (i % width == width - 1)
                builder.Append('\n');
        }
        File.WriteAllText(path, builder.ToString());
    }
}
```

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~TxflCodecRoundTripTests|FullyQualifiedName~PpmWriterTests"`
Expected: PASS (6 facts). The `HeaderIsByteIdenticalAcrossReencode` test asserts `flags == 0` — the canonical-flag rule from the spec.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Textures/Encoding/PpmWriter.cs src/Gizmo86.Core/Textures/TxflCodec.cs src/Gizmo86.Core.Tests/TxflCodecRoundTripTests.cs src/Gizmo86.Core.Tests/PpmWriterTests.cs
git commit -m "feat(core): add DXT1 TXFL encode with canonical header and PPM sidecar writer"
```

---

### Task 9: CLI verbs `texture info/decode/encode`

**Files:**
- Modify: `src/Gizmo86.Cli/Program.cs` (top-level statements + dispatch + handler methods)
- Test: no new unit tests for the CLI itself — verified by running the CLI against synthetic files (matches how the existing `arc` verbs are un-tested but hand-verified). The parity fixture in Task 10 exercises the same core path.
- Test (T9-R3): `src/Gizmo86.Core.Tests/PpmWriterTests.cs` and `src/Gizmo86.Core.Tests/TxflCodecRoundTripTests.cs` each gain one fact closing the two deferred guards from Task 8 (T8-M4, T8-M5). No production code changes in this task.

**Note (T9-R1):** `Program.cs` today imports only `System.Security.Cryptography`, `System.Text.Json`, `Gizmo86.Core` and `Gizmo86.Core.Archives`. The three handlers below reference `TxflCodec`, `TxflException`, `TxflTexture` (namespace `Gizmo86.Core.Textures`) and `PpmWriter` (namespace `Gizmo86.Core.Textures.Encoding`), so two using directives must be added to `Program.cs`'s using block, after `using Gizmo86.Core.Archives;`:
```csharp
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;
```
Without them every such reference is `CS0103`. No bare `Encoding` identifier is introduced by this task, so the Task 7 R3 shadowing does not recur.

**Note (T9-R2):** the `encode` dispatch and the usage line disagree, and the planned handler compounds it. The documented form `texture encode <in.rgba> <out.txfl> --name <n> --width <w> --height <h> [--no-alpha]` is 10 tokens (11 with `--no-alpha`), but the dispatch as first written tested for 9/10 tokens with the flag checks at `args[3]`/`args[5]`/`args[7]`/`args[9]` — i.e. it assumed the positional `<out.txfl>` was absent. Two consequences, both fixed in the snippets below:
1. The Step 2 command line (`texture encode <in> <out> --name ... --width ... --height ...`) puts the output path at `args[3]`, so `args[3] == "--name"` fails and the invocation falls through to the usage fallthrough — the task's own hand-verification could not have passed.
2. On the dispatch's own layout, `TextureEncode(args[2], args[4], ...)` bound the `outTxfl` parameter to `args[4]`, which is the `--name` value, so the output file would have been written under the texture's name.

The dispatch therefore counts 11/10 tokens with the flag checks at `args[4]`/`args[6]`/`args[8]`/`args[10]`, and passes `args[3]` as `outTxfl`. The required `--name` value is also threaded through rather than discarded: `TextureEncode` gains a `string name` parameter (dispatch passes `args[5]`) and the body calls `TxflCodec.EncodeDxt1(rgba, width, height, name, writeAlpha)` instead of naming the texture `Path.GetFileNameWithoutExtension(outTxfl)`. A documented flag that is silently ignored is a defect, and Step 2's `--name meet` would no longer agree with the filename by accident.

**Note (T9-R3):** two live guards carry zero coverage after Task 8 and are both reachable from these very verbs, so this task closes them with one new fact each — `PpmWriterTests.PpmWriterRejectsLengthMismatch` (a `rgba32` length that does not match `width*height*4` throws `ArgumentException`) and `TxflCodecRoundTripTests.EncodeRejectsNonPrintableName` (a name containing a character outside `0x20`-`0x7E` throws `ArgumentException`, which pins the scan that `EncodeRejectsBadInput` only bypasses). Both files are therefore staged by the Step 3 commit.

**Note (T9-R4 — raised by this task's review, fix the Task 8 guard):** `EncodeDxt1` validates `width <= 0 || height <= 0 || width % 4 != 0 || height % 4 != 0` and then narrows with an unchecked `(ushort)width`, so any multiple of 4 at or above 65536 passes validation and wraps. This task is what first routes an untrusted value into it, and the failure is silent: `texture encode --width 65540` reports `encoded 65540x4` and exits 0, but the file's own header reads back `4x4` — 131,072 payload bytes discarded with a success exit code. The bound belongs in `TxflCodec.EncodeDxt1`, not in the CLI, because a header whose width field disagrees with the encoded payload is a Core-level encode/decode-parity failure for every caller. Fold `width > ushort.MaxValue || height > ushort.MaxValue` into the existing dimension guard so it keeps throwing the same `ArgumentException` (an `ArgumentOutOfRangeException` would break the exact-type `Assert.Throws<ArgumentException>` in `EncodeRejectsBadInput`), and add `TxflCodecRoundTripTests.EncodeRejectsOversizedDimensions`: `65536x4` and `4x65540` must throw, and `65532x4` — the largest legal multiple of 4 — must be accepted, pinning the bound from both sides.

**Note (T9-R5 — this task's own handlers):** two CLI contract defects found in review. (a) `TextureInfo` and `TextureDecode` build `new byte[file.Length]`, which throws `OverflowException` on an input above 2 GB; it is absent from both `when` filters, so it escapes as an unhandled exception with a stack trace and a nonsense exit code, breaking the 1 = handled-error contract that `TextureEncode` (via `IOException`) and the existing `Rebuild` (which already lists `OverflowException`) honour. Add `OverflowException` to both filters. (b) The `texture info` dispatch accepts `args.Length >= 3 && args.Length <= 4` but reads only `args[2]`, so `texture info <file> <extra>` discards the fourth token and still reports success — every other verb in this file is exact-arity. Narrow it to `args.Length == 3`.

**Interfaces:**
- Consumes: `TxflCodec`, `PpmWriter` (Task 8).
- Produces: nothing new (CLI surface is consumed by humans/tests via process).

Usage (mirror the `arc` verb style — exact-arg-count dispatch with usage errors):

```
gizmo86 texture info <file>                              -> name, format id, dims, flags, mips
gizmo86 texture decode <file> <out.rgba> [<out.ppm>]     -> raw RGBA + optional PPM sidecar
gizmo86 texture encode <in.rgba> <out.txfl> --name <n> --width <w> --height <h> [--no-alpha]
```

- [ ] **Step 1: Add the top-level dispatch and implement handler methods**

Modify `Program.cs`. Add these verb blocks **before** the `Usage:` fallthrough:

```csharp
if (args.Length >= 3 && args.Length <= 4 && string.Equals(args[0], "texture", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "info", StringComparison.OrdinalIgnoreCase))
    return TextureInfo(args[2]);

if (args.Length >= 4 && args.Length <= 5 && string.Equals(args[0], "texture", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "decode", StringComparison.OrdinalIgnoreCase))
    return TextureDecode(args[2], args[3], args.Length == 5 ? args[4] : null);

if (args.Length == 11 && string.Equals(args[0], "texture", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "encode", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[4], "--name", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[6], "--width", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[8], "--height", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[10], "--no-alpha", StringComparison.OrdinalIgnoreCase))
    return TextureEncode(args[2], args[3], args[5], args[7], args[9], writeAlpha: false);

if (args.Length == 10 && string.Equals(args[0], "texture", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "encode", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[4], "--name", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[6], "--width", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[8], "--height", StringComparison.OrdinalIgnoreCase))
    return TextureEncode(args[2], args[3], args[5], args[7], args[9], writeAlpha: true);
```

Update the usage block:

```csharp
Console.Error.WriteLine("  gizmo86 texture info <file>");
Console.Error.WriteLine("  gizmo86 texture decode <file> <out.rgba> [<out.ppm>]");
Console.Error.WriteLine("  gizmo86 texture encode <in.rgba> <out.txfl> --name <n> --width <w> --height <h> [--no-alpha]");
```

Add handler methods:

```csharp
int TextureInfo(string texturePath)
{
    try
    {
        using var file = File.OpenRead(texturePath);
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        var texture = TxflCodec.Decode(bytes);

        Console.WriteLine($"{Path.GetFileName(texturePath)}: {texture.Header.Width}x{texture.Header.Height}, format 0x{(ushort)texture.Header.Format:X4} ({texture.Header.Format}), subFormat {texture.Header.SubFormat}, flags 0x{texture.Header.Flags:X4}{(texture.Header.HasMipmaps ? " (mipmapped)" : "")}, {texture.Header.Mipmaps} mip entrie(s), {texture.Rgba32.Length} decoded RGBA bytes");
        return 0;
    }
    catch (Exception error) when (error is TxflException or ArgumentException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"{Path.GetFileName(texturePath)}: {error.Message}");
        return 1;
    }
}

int TextureDecode(string texturePath, string outRgba, string? outPpm)
{
    try
    {
        using var file = File.OpenRead(texturePath);
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        var texture = TxflCodec.Decode(bytes);

        File.WriteAllBytes(outRgba, texture.Rgba32);
        if (outPpm is not null)
            PpmWriter.WritePpm(outPpm, texture.Header.Width, texture.Header.Height, texture.Rgba32);

        Console.WriteLine($"{Path.GetFileName(texturePath)}: decoded {texture.Header.Width}x{texture.Header.Height} -> {outRgba}{(outPpm is null ? "" : $" + {outPpm}")}");
        return 0;
    }
    catch (Exception error) when (error is TxflException or ArgumentException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"{Path.GetFileName(texturePath)}: {error.Message}");
        return 1;
    }
}

int TextureEncode(string inRgba, string outTxfl, string name, string widthArg, string heightArg, bool writeAlpha)
{
    try
    {
        if (!int.TryParse(widthArg, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int width) ||
            !int.TryParse(heightArg, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int height))
        {
            Console.Error.WriteLine($"--width and --height expect integers but got '{widthArg}' and '{heightArg}'.");
            return 2;
        }

        var rgba = File.ReadAllBytes(inRgba);
        byte[] encoded = TxflCodec.EncodeDxt1(rgba, width, height, name, writeAlpha);
        File.WriteAllBytes(outTxfl, encoded);
        Console.WriteLine($"{outTxfl}: encoded {width}x{height}");
        return 0;
    }
    catch (Exception error) when (error is TxflException or ArgumentException or ArgumentOutOfRangeException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"{error.Message}");
        return 1;
    }
}
```

- [ ] **Step 2: Build and hand-verify the verbs**

Run: `dotnet build src/Gizmo86.Cli/Gizmo86.Cli.csproj`
Expected: build succeeds.

Create a synthetic round trip in the temp dir and run each verb:

```powershell
$tmp = "C:\Users\Nick\AppData\Local\Temp\opencode\txfl-cli-test"
New-Item -ItemType Directory -Force -Path $tmp | Out-Null
$rgba = [byte[]]::new(4*4*4); for ($i=0;$i -lt 16;$i++){ $rgba[$i*4]=($i % 4)*8; $rgba[$i*4+1]=([int][math]::Floor($i/4))*64; $rgba[$i*4+2]=255; $rgba[$i*4+3]=255 }
[IO.File]::WriteAllBytes("$tmp\meet.rgba", $rgba)
dotnet run --project src/Gizmo86.Cli -- texture encode "$tmp\meet.rgba" "$tmp\meet.txfl" --name meet --width 4 --height 4
dotnet run --project src/Gizmo86.Cli -- texture info "$tmp\meet.txfl"
dotnet run --project src/Gizmo86.Cli -- texture decode "$tmp\meet.txfl" "$tmp\meet.out.rgba" "$tmp\meet.out.ppm"
```
Expected: encode prints `<tmp>\meet.txfl: encoded 4x4` (the handler echoes the output path verbatim, not just the file name); info prints the 4x4/DXT1 line; decode prints the decoded line and creates both files. Open `meet.out.ppm` in any viewer to confirm it shows a 4x4 image. Then run the T9-R3 facts:

```powershell
dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~PpmWriterTests|FullyQualifiedName~TxflCodecRoundTripTests"
```

Expected: PASS (8 facts — the 6 from Task 8 plus `PpmWriterRejectsLengthMismatch` and `EncodeRejectsNonPrintableName`), and the full suite at 224.

- [ ] **Step 3: Commit**

```bash
git add src/Gizmo86.Cli/Program.cs src/Gizmo86.Core.Tests/PpmWriterTests.cs src/Gizmo86.Core.Tests/TxflCodecRoundTripTests.cs
git commit -m "feat(cli): add texture info/decode/encode verbs"
```

---

### Task 10: Live tests — variant scan and quickclaw parity (gated on install + loose tree)

**Files:**
- Modify: `src/Gizmo86.Core.Tests/GameFixture.cs` (add a `ResearchTree` property + `LooseTreeResearchFact` gate)
- Create: `src/Gizmo86.Core.Tests/TestPngReader.cs`
- Create: `src/Gizmo86.Core.Tests/LiveTxflVariantScanTests.cs`
- Create: `src/Gizmo86.Core.Tests/LiveTxflParityTests.cs`
- Modify (T11-R5): `src/Gizmo86.Core.Tests/TxflHeaderTests.cs` (add the two missing `Parse` short-input tests so the document's truncation claim is true)
- Modify (T11-R4): `src/Gizmo86.Core.Tests/Dxt1EncoderTests.cs` (add the exact fixed-point fact on our own encoding)
- Modify (T11-R4, comment only): `src/Gizmo86.Core/Textures/Encoding/Dxt1Encoder.cs` (scope the idempotence claim)

**Interfaces:**
- Consumes: `TxflCodec.Decode/EncodeDxt1` (Tasks 6, 8), `GameFixture`, reference artifacts on disk.
- Produces: no production surface. Tests only.

Reference artifacts (verified present at planning time):
- `C:\Users\Nick\Downloads\Sort\PITFALL\PC\textures\quickclaw_body` — 32,807-byte DXT1 TXFL (the source).
- `C:\Users\Nick\Downloads\Sort\PITFALL\Pitfall PC Research\quickclaw_body.png` — 256×256 RGBA PNG (the decode authority, authored by the reference converter with its default v-flip).
- `C:\Users\Nick\Downloads\Sort\PITFALL\Pitfall PC Research\quickclaw_body.dds` — 256×256 DXT1 DDS (metadata authority only).

`TestPngReader` reads only 8-bit `color type 6` (RGBA) PNGs, uncompressed filters 0–4 via `ZLibStream` + PNG filter reversal, returning `(int width, int height, byte[] rgba)`. It is ~100 lines, lives only in the test project, and commits no game asset — it reads the PNG on disk.

The parity test compares our decoded RGBA against the PNG. The reference PNG is v-flipped (TexConvert's default), so the test compares `ourRgba[row y]` to `png[(height - 1 - y)]`. The ≤12 budget and mean-abs both disambiguate a wrong orientation, but the test asserts the flipped one and reports the flip explicitly in the failure message.

- [ ] **Step 1: Extend `GameFixture`**

Add after the `LooseTree` region:

```csharp
public const string ResearchTreeVariable = "GIZMO86_RESEARCH_TREE";

private const string DefaultResearchTree = @"C:\Users\Nick\Downloads\Sort\PITFALL\Pitfall PC Research";

public string? ResearchTree { get; }
```

In the constructor, take a `researchTree` param; in `Discover()`, resolve it with the same `ResolveTree` helper as the others (`GIZMO86_RESEARCH_TREE`, the default above, descriptor "a folder containing quickclaw_body.(png|dds) reference artifacts"), and store its `researchTreeReasons`. Add to the `GameFixture` ctor signature and pass through.

Add a gate attribute after `LooseTreeTheoryAttribute`:

```csharp
[AttributeUsage(AttributeTargets.Method)]
public sealed class LooseTreeResearchFactAttribute : FactAttribute
{
    public LooseTreeResearchFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        var fixture = GameFixture.Discover();
        Skip = GameFixture.FirstSkipReason(fixture.RootSkipReason, fixture.LooseTreeSkipReason, fixture.ResearchTreeSkipReason);
    }
}
```

**Note (T10-R1):** that attribute reads `fixture.ResearchTreeSkipReason`, but the snippet above only declares a `ResearchTree` property, so the property (and the matching ctor parameter and `Discover()` pass-through) must also be added — `public string? ResearchTreeSkipReason { get; }`. Without it the attribute is `CS1061`. `ResearchTree` and `ResearchTreeSkipReason` follow `LooseTree`/`LooseTreeSkipReason` exactly.

**Note (T10-R2):** `AllLooseTexturesDecode` asserts that every TXFL in the loose tree decodes, with no tolerance and no skip list. That assertion was checked against the real tree before dispatch: all **1703** TXFL files have payloads of *exactly* the size the four format rules require (0 short, 0 long, including all 180 mipmapped files — 136 DXT and 44 BytePalette), so the assertion is expected to hold. If it does not, that is a genuine decoder defect to report, not a damaged catalog: STOP and report the failing files and messages. Do not add a tolerance, a skip list, or a `continue` to make the count pass.

**Note (T10-R3):** the parity test's v-flip assumption is the one claim in this task that has not been verified against the artifacts. If `worst <= 12` fails, report the measured worst-channel and mean-channel error for **both** orientations (with and without the row flip) before changing the comparison — the failure message's "compare without the row flip" advice assumes the flip is what is wrong, and the numbers decide it, not the assumption.

**RESOLVED by measurement (T10-R3):** the reference PNG is **not** v-flipped. Measured on the real `quickclaw_body.png`: row-for-row (no flip) gives worst **1** and mean **0.2121** over 196,608 samples; the v-flipped comparison gives worst **223** and mean **58.16**. The unflipped comparison is 223x better on worst and 274x better on mean. The planning assumption was wrong, and the decoder is essentially pixel-exact against the reference converter — a worst-channel delta of 1 — which is the single strongest result in this plan. The test above now compares row-for-row. Every other claim in this task held: the four format counts are exact (929/746/18/10), all 1703 TXFL files decode, and the PNG chunk walk in `TestPngReader` is correct (23 chunks, the walk lands exactly on the 81,938-byte end, IDAT 81,632 bytes inflating to 262,400 = 256 x (1 + 1024), filters 1 and 4 both present, alpha uniformly 255). The brief's `// kind padded:` comment on the chunk-walk line was wrong — the `+ 4` is the chunk's CRC — and is corrected.

**Note (T10-R4 — the codec contract was wrong, not the codec):** the plan asserted `Decode(Encode(Decode(x))) == Decode(x)` byte-exactly on a **game-authored** file. That is not satisfiable by any BC1 encoder, and no codec change makes it so. A BC1 encoder is a lossy compressor, not a bijective inverse of a decoder for blocks a *different* compressor authored: the game picked its own (equally valid) endpoints, ours differ by a hair, and the 1/3- and 2/3-interpolated palette entries therefore shift. The endpoints themselves round-trip exactly because `Quantize565(Expand565(c)) == c`. Measured on `quickclaw_body`: 15,093 of 262,144 channel samples differ (5.8%), worst 28, mean 0.2191, re-encoded file the same 32,807 bytes. Diagnosis confirmed from the data: all 4096 source blocks are opaque 4-colour mode, 0 blocks are 3-colour, 0 decoded pixels have alpha < 128, so the alpha/mode paths are not involved.

Ruled as follows:
- The game-file assertion becomes a **tolerance** — worst ≤ 32, mean ≤ 0.5 — over RGB only, skipping alpha (255 on both sides). Measured on the committed assertion: worst **28**, mean **0.2921** over 196,608 RGB samples, 15,093 samples differing. (An earlier measurement quoted mean 0.2191; that was the 4-channel figure including the always-identical alpha channel. The assertion measures RGB only, so 0.2921 is the number the budget is set against.) The numbers are measured, not guessed, and sit well inside both budgets while still failing loudly on a real regression.
- The **exact** fixed-point claim moves to where it is true and where it is meaningful: our *own* encoding. `Dxt1EncoderTests` gains `EncodeDecodeEncodeIsAFixedPointOnOurOwnOutput`, a multi-block 8x8 case asserting both `Decode(Encode(Decode(Encode(x)))) == Decode(x)` and `Encode(Decode(Encode(x))) == Encode(x)`. This also closes the deferred T7-M2 (no test exercised multi-block `EncodeBody`; every Task 7 fact was 4x4). Measured: 0 differing encoded bytes across three generations, 0 differing decoded samples, all four blocks genuinely exercised (58-byte output = 26-byte header + 4 blocks x 8), and the source pattern confirmed non-degenerate (64 distinct source pixels quantising to 16, as expected for four blocks).
- `Dxt1Encoder.cs`'s comment claiming "the decoder is then a fixed point of the encoder, which the parity fixture asserts" overclaims for real game data and is reworded to scope the idempotence to blocks this encoder produced.

- [ ] **Step 2: Write `TestPngReader`**

```csharp
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Gizmo86.Core.Tests;

// Minimal BCL-only PNG decoder for 8-bit RGB (color type 2) and RGBA (color type 6),
// used to pixel-diff against the reference converter's PNG without any image library.
internal static class TestPngReader
{
    public static (int Width, int Height, byte[] Rgba) Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 24 || bytes[0] != 0x89 || bytes[1] != 0x50 || bytes[2] != 0x4E || bytes[3] != 0x47 ||
            bytes[4] != 0x0D || bytes[5] != 0x0A || bytes[6] != 0x1A || bytes[7] != 0x0A)
            throw new InvalidDataException("Not a PNG file.");

        int width = 0, height = 0, bitDepth = 0, colorType = 0;
        var idat = new List<byte>();
        int position = 8;

        while (position < bytes.Length)
        {
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(position));
            string kind = Encoding.ASCII.GetString(bytes, position + 4, 4);
            int dataStart = position + 8;
            switch (kind)
            {
                case "IHDR":
                    width = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(dataStart));
                    height = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(dataStart + 4));
                    bitDepth = bytes[dataStart + 8];
                    colorType = bytes[dataStart + 9];
                    break;
                case "IDAT":
                    idat.AddRange(bytes.Skip(dataStart).Take(length));
                    break;
            }
            position = dataStart + length + 4; // the 4 bytes after the chunk data are its CRC
        }

        if (width == 0 || height == 0)
            throw new InvalidDataException("PNG missing IHDR dimensions.");
        if ((colorType != 2 && colorType != 6) || bitDepth != 8)
            throw new NotSupportedException($"Unsupported PNG: bit depth {bitDepth}, color type {colorType}.");

        using var ms = new MemoryStream(idat.ToArray());
        using var zlib = new ZLibStream(ms, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        zlib.CopyTo(raw);
        byte[] unfiltered = raw.ToArray();

        int channels = colorType == 6 ? 4 : 3;
        int stride = width * channels;
        var scanlines = new List<byte[]>();
        for (int y = 0; y < height; y++)
        {
            int filter = unfiltered[y * (1 + stride)];
            var row = unfiltered.AsSpan(y * (1 + stride) + 1, stride).ToArray();
            var previous = scanlines.Count > 0 ? scanlines[^1] : null;
            scanlines.Add(Unfilter(filter, row, previous, stride, channels));
        }

        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            var row = scanlines[y];
            for (int x = 0; x < width; x++)
            {
                int src = x * channels;
                int dst = (y * width + x) * 4;
                rgba[dst + 0] = row[src + 0];
                rgba[dst + 1] = row[src + 1];
                rgba[dst + 2] = row[src + 2];
                rgba[dst + 3] = channels == 4 ? row[src + 3] : (byte)255;
            }
        }
        return (width, height, rgba);
    }

    private static byte[] Unfilter(int filter, byte[] row, byte[]? previous, int stride, int channels)
    {
        var result = new byte[stride];
        for (int i = 0; i < stride; i++)
        {
            int left = i >= channels ? result[i - channels] : 0;
            int up = previous is null ? 0 : previous[i];
            int upLeft = previous is not null && i >= channels ? previous[i - channels] : 0;
            int value = filter switch
            {
                0 => row[i],
                1 => row[i] + left,
                2 => row[i] + up,
                3 => row[i] + ((left + up) / 2),
                4 => row[i] + Paeth(left, up, upLeft),
                _ => throw new NotSupportedException($"Unsupported PNG filter {filter}."),
            };
            result[i] = (byte)(value & 0xFF);
        }
        return result;
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return (pa <= pb && pa <= pc) ? a : (pb <= pc ? b : c);
    }
}
```

- [ ] **Step 3: Write the live variant scan test**

```csharp
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class LiveTxflVariantScanTests
{
    // The measured distribution from the full 1703-TXFL loose tree (1704 files total; the one
    // non-TXFL file is `files.list`, excluded below by the TxflException catch). A drift here
    // means the catalog's shape changed (a new variant, a damaged file), not that the codec is wrong.
    [LooseTreeTheory]
    [InlineData(TxflPixelFormat.Dxt1, 929)]
    [InlineData(TxflPixelFormat.BytePalette, 746)]
    [InlineData(TxflPixelFormat.Dxt3, 18)]
    [InlineData(TxflPixelFormat.Rgba32, 10)]
    public void LooseTreeFormatCountsHold(TxflPixelFormat format, int expected)
    {
        var fixture = GameFixture.Discover();
        string texturesDir = Path.Combine(fixture.LooseTree!, "textures");
        int count = 0;
        foreach (string path in Directory.EnumerateFiles(texturesDir))
        {
            try
            {
                var bytes = File.ReadAllBytes(path);
                var texture = TxflCodec.Decode(bytes);
                if (texture.Header.Format == format)
                    count++;
            }
            catch (TxflException)
            {
                // unsupported junk stays out of the count; the malformed test catches it
            }
        }
        Assert.Equal(expected, count);
    }

    [LooseTreeFact]
    public void AllLooseTexturesDecode()
    {
        var fixture = GameFixture.Discover();
        string texturesDir = Path.Combine(fixture.LooseTree!, "textures");
        var failures = new List<string>();
        int decoded = 0;
        foreach (string path in Directory.EnumerateFiles(texturesDir))
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length < 4 || bytes[0] != 0x54 || bytes[1] != 0x58 || bytes[2] != 0x46 || bytes[3] != 0x4C)
                continue; // the loose tree's `files.list` is not a TXFL; skip rather than fail
            try
            {
                TxflCodec.Decode(bytes);
                decoded++;
            }
            catch (TxflException error)
            {
                failures.Add($"{Path.GetFileName(path)}: {error.Message}");
            }
        }
        Assert.True(failures.Count == 0, $"Failed to decode {failures.Count} of {decoded + failures.Count}:\n" + string.Join("\n", failures.Take(60)));
    }
}
```

- [ ] **Step 4: Write the live parity test**

```csharp
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class LiveTxflParityTests
{
    // Reference artifacts (verified present at planning time). The PNG is 256x256 DXT1-derived
    // RGBA produced by the reference converter. Measured against the real file: comparing our
    // decode to the PNG row-for-row (NO vertical flip) gives a worst per-channel delta of 1 and
    // a mean of 0.2121; the v-flipped comparison gives 223 and 58.16. The reference converter's
    // default output is therefore NOT v-flipped, contrary to the original planning assumption -
    // the test compares row-for-row and T10-R3 records the evidence.
    [LooseTreeResearchFact]
    public void QuickclawDecodeMatchesReferencePngWithinBudget()
    {
        var fixture = GameFixture.Discover();
        string source = Path.Combine(fixture.LooseTree!, "textures", "quickclaw_body");
        string png = Path.Combine(fixture.ResearchTree!, "quickclaw_body.png");

        var texture = TxflCodec.Decode(File.ReadAllBytes(source));
        Assert.Equal(256, texture.Header.Width);
        Assert.Equal(256, texture.Header.Height);
        Assert.Equal(TxflPixelFormat.Dxt1, texture.Header.Format);

        var (width, height, reference) = TestPngReader.Read(png);
        Assert.Equal(texture.Header.Width, width);
        Assert.Equal(texture.Header.Height, height);

        long worst = 0, total = 0;
        int pixels = width * height;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                for (int channel = 0; channel < 3; channel++) // alpha is 255 both sides
                {
                    int a = texture.Rgba32[(y * width + x) * 4 + channel];
                    int b = reference[(y * width + x) * 4 + channel]; // no row flip: reference is not v-flipped
                    int delta = Math.Abs(a - b);
                    worst = Math.Max(worst, delta);
                    total += delta;
                }
            }
        }

        Assert.True(
            worst <= 12,
            $"Reference quickclaw_body.png differs from decode by up to {worst} per channel (budget 12). Measured row-for-row; a whole-image row flip would produce a far larger error, so this is a real decode difference, not an orientation one.");
        Assert.True(
            (double)total / (pixels * 3) <= 2.0,
            $"Reference mean channel error {(double)total / (pixels * 3):F2} exceeds the 2.0 budget.");
    }

    [LooseTreeResearchFact]
    public void QuickclawRoundTripIsStableAndHeaderIdentityHolds()
    {
        var fixture = GameFixture.Discover();
        string source = Path.Combine(fixture.LooseTree!, "textures", "quickclaw_body");
        string name = Path.GetFileName(source); // "quickclaw_body"

        var first = TxflCodec.Decode(File.ReadAllBytes(source));
        byte[] reencoded = TxflCodec.EncodeDxt1(first.Rgba32, first.Header.Width, first.Header.Height, name);
        var second = TxflCodec.Decode(reencoded);

        // Header identity: fields with defined meaning, byte-for-byte.
        var (reparse, _) = TxflHeader.Parse(reencoded);
        Assert.Equal(name, reparse.Name);
        Assert.Equal(TxflPixelFormat.Dxt1, reparse.Format);
        Assert.Equal(first.Header.Width, reparse.Width);
        Assert.Equal(first.Header.Height, reparse.Height);
        Assert.Equal(first.Header.SubFormat, reparse.SubFormat);
        Assert.False(reparse.HasMipmaps);
        Assert.Equal(0u, reparse.Flags); // canonical
        Assert.Equal(0, reparse.Mipmaps);

        // Re-encoding a game-authored file is lossy-but-close, not byte-exact: a BC1 encoder is not a
        // bijective inverse of a decoder for blocks a different compressor authored. The game picked
        // its own (equally valid) endpoints; ours differ by a hair, so the 1/3- and 2/3-interpolated
        // palette entries shift slightly. Measured on this file: worst per-channel delta 28, mean
        // 0.2921 over 196,608 RGB samples (alpha is 255 on both sides and is not counted), with the
        // endpoints themselves round-tripping exactly. The exact fixed-point claim is asserted
        // separately, on our OWN encoding, in Dxt1EncoderTests.
        long worst = 0, total = 0;
        int samples = 0;
        for (int i = 0; i < first.Rgba32.Length; i += 4) // skip alpha (255 on both sides)
        {
            for (int channel = 0; channel < 3; channel++)
            {
                int delta = Math.Abs(first.Rgba32[i + channel] - second.Rgba32[i + channel]);
                worst = Math.Max(worst, delta);
                total += delta;
                samples++;
            }
        }
        Assert.True(worst <= 32, $"Re-encoding the game-authored quickclaw_body moved a channel by up to {worst} (budget 32).");
        Assert.True((double)total / samples <= 0.5, $"Re-encode mean channel error {(double)total / samples:F4} exceeds the 0.5 budget.");
    }

    [LooseTreeFact]
    public void NamedSamplesDecodeAcrossFormats()
    {
        var fixture = GameFixture.Discover();
        string texturesDir = Path.Combine(fixture.LooseTree!, "textures");

        // One real file per non-DXT1 format (names verified to exist at planning time):
        // BytePalette, RGBA32, RGBA32, DXT3.
        foreach (string sample in new[] { "a_bt_pathdirt", "kg_tree_branch01", "c_dr_falling_star_reflection", "wall_stone_brace" })
        {
            string path = Path.Combine(texturesDir, sample);
            if (!File.Exists(path))
                continue; // file renamed/moved since planning: do not fail the suite
            var texture = TxflCodec.Decode(File.ReadAllBytes(path));
            Assert.Equal(texture.Header.Width * texture.Header.Height * 4, texture.Rgba32.Length);
        }
    }
}
```

(The sample names are BytePalette, RGBA32, RGBA32, and DXT3 respectively — `a_bt_pathdirt` 256x256 mips=6, `kg_tree_branch01` 128x64 RGBA32, `c_dr_falling_star_reflection` 32x32 RGBA32, `wall_stone_brace` 128x128 mips=0 — confirmed present in the loose tree at planning time.)

- [ ] **Step 5: Run the tests**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~LiveTxfl"`
Expected: PASS (8 facts — `LooseTreeFormatCountsHold` x4 InlineData, `AllLooseTexturesDecode`, `QuickclawDecodeMatchesReferencePngWithinBudget`, `QuickclawRoundTripIsStableAndHeaderIdentityHolds`, `NamedSamplesDecodeAcrossFormats`). The variant scan counts assert 929/746/18/10; the parity tests pass within budgets; all loose textures decode. Report the measured worst/mean parity numbers and the measured worst/mean re-encode numbers even when they pass — they are the headline evidence of the codec.

The reference PNG orientation was decided by measurement (see T10-R3 above), not by assumption: the comparison is row-for-row, and `worst <= 12` is expected to hold with a worst of 1. If it does not, report both orientations' numbers before changing anything.

- [ ] **Step 6: Commit**

```bash
git add src/Gizmo86.Core.Tests/GameFixture.cs src/Gizmo86.Core.Tests/TestPngReader.cs src/Gizmo86.Core.Tests/LiveTxflVariantScanTests.cs src/Gizmo86.Core.Tests/LiveTxflParityTests.cs src/Gizmo86.Core.Tests/Dxt1EncoderTests.cs src/Gizmo86.Core/Textures/Encoding/Dxt1Encoder.cs
git commit -m "test(core): add live TXFL variant scan and reference parity tests"
```

---

### Task 11: Documentation — `docs/formats/txfl.md` and ROADMAP status

**Files:**
- Create: `docs/formats/txfl.md`
- Modify: `docs/ROADMAP.md` (line 18 paragraph + the "Texture codec fixture" ticket line — mark the decode/encode fixture advanced, no replaceability claim)
- Modify: `README.md` — add `texture info/decode/encode` to the CLI usage list if present.

- [ ] **Step 1: Write `docs/formats/txfl.md`**

Mirror `arc.md`'s structure: provenance, status, layout, payload sizes per format, alpha semantics, Morton note, and explicit "open items / why not replaceable yet". `arc.md`'s actual section order is: Provenance, Layout, Payload region and alignment, Unresolved fields, Archive inventory, `files.list` is the extractor's manifest, Entry names and the filesystem, `index.ind`, How these claims were verified, Open questions for the writer — so mirror its shape and keep a "How these claims were verified" section, since that is where the evidence discipline of this project lives. Note that these texture files carry **no file extension**; `TXFL` is a magic number, and `.TNT` is this app's own package extension (a different thing entirely — do not conflate them). Draft:

**Note (T11-R1 — byte preservation):** these three files are not uniform, and a whole-file rewrite will corrupt them. Measured baseline, which must be unchanged except in the lines intentionally edited:
- `docs/ROADMAP.md` — 22,203 bytes, **72 non-ASCII bytes** (`U+2014` em dash, `U+2192`, `U+2194`), LF line endings with **one stray CR** on line 158 (a blank line), no BOM, trailing newline.
- `README.md` — 3,624 bytes, 0 non-ASCII, **CRLF** (69 CR), no BOM, trailing newline.
- `docs/formats/arc.md` — read-only reference for structure; do not edit it.

Make surgical edits that leave every untouched byte alone. Do not normalise line endings, re-encode, re-wrap, or "tidy" prose — especially the ROADMAP's existing em dashes and arrows, which a PowerShell `Get-Content`/`Set-Content` round trip would mangle. Report the before/after byte counts, non-ASCII counts, CR counts, and BOM status for each edited file, and confirm only the intended lines changed.

**Note (T11-R2 — README's own claim must move with the CLI list):** the plan's Step 3 says to add the texture verbs to the CLI list, but `README.md`'s "Current state" paragraph currently ends "package creation, archive writing, texture replacement, and game launch are not implemented yet." Adding `texture` verbs while that sentence stands is self-contradictory, so update the **texture** clause in the same task to say what is now true: the codec decodes all four PC `TXFL` formats and is verified against the real 1,703-file texture tree, and DXT1 encode is verified for round-trip stability, header identity, and pixel parity against the reference converter — with in-game acceptance still pending. Do **not** touch the "archive writing" clause: whether archive writing is verified is not established by this task, and rewording an unrelated claim on a guess is how docs drift.

**Note (T11-R3 — no replaceability claim):** per `AGENTS.md`, an asset type is never marked replaceable on the strength of successful extraction, preview, or encode/decode parity alone. Encode/decode parity *is* proven here (worst per-channel delta of 1 against the reference converter's own PNG, and an exact fixed point on our own encoding), but the repeatable in-game check on a disposable copy has not happened. `txfl.md`'s Status section and the ROADMAP must both say decode is verified and DXT1 encode is verified, and that replacement remains unproven pending the in-game check.

**Note (T11-R4 — out of scope):** the design spec still says the name limit is 255 (`spec:143`) while the shipped `TxflHeader.MaximumNameLength` is 1024 and every ruling since has used 1024. That is a real discrepancy in a design record, but correcting a spec is a separate call from documenting a format. Report it; do not edit the spec in this task.

**Note (T11-R5 — raised by this task's review):** the first draft of `txfl.md` was substantively correct on every code fact (independently re-derived and confirmed: all layout offsets, the four format ids, the payload formulas, the BC1 alpha rule — which the *spec* states backwards — the Morton vectors, the tall-texture transpose, the `subFormat` caveat, and every parity number), but four classes of statement were wrong and must be corrected. The pattern is the one this project keeps catching: a claim written to sound complete rather than to be true.
1. **The preamble contradicted the body.** It defined `unresolved` as "present, carried verbatim", while `EncodeDxt1` writes `subFormat: 0, flags: 0, mipmaps: 0` — so no unresolved field is carried, as the document's own later sections correctly say. That is the one sentence a future writer would act on.
2. **A coverage claim the tests did not support.** "every truncation point" is false: `TxflHeader.Parse` has three short-input paths (`< 4` bytes, no NUL terminator, `< 20` fixed bytes) and only the NUL case is tested. Rather than weaken the sentence, add the two missing `Parse` short-input tests to `TxflHeaderTests` so the claim becomes true — the same close-a-deferred-gap-inside-a-later-task pattern as T9-R3. (Separately logged as a follow-up ticket, not fixed here: the 1024-byte name limit and the `> 0x7E` rejection on the `Parse` path have no test; only the encode side is covered.)
3. **Three claims the code contradicts.** There is no floor of one 4x4 block in the DXT per-level sizing — it is not implemented, and it is not exercised by any of the 1,703 files (the deepest level anywhere is 8x8 and every chain level is a multiple of 4, so floored and unclamped rules agree on every file). The 5→8 expansion is exact bit replication, not truncating (only the interpolation divides with truncation). And `AllLooseTexturesDecode` accumulates up to 60 failures rather than failing on the first.
4. **Two CLI/precision slips.** Flag and verb matching is `OrdinalIgnoreCase`, so only arity and *order* are enforced — `--NO-ALPHA` encodes fine, and claiming "any other flag spelling exits 2" is false. And "1,703 textures" is loose: one of those entries is a `___null` placeholder.

**Note (T11-R6 — the ROADMAP's own counts now contradict each other:** the new section-2 bullet says all 1,703 files in the loose tree decode, while the bullet directly above it still says `textures.arc` has 1,704 entries. The archive has **1,703** entries and the loose directory has **1,704** files — `docs/formats/arc.md` has recorded that 1,703-against-1,704 split all along. This commit put the two numbers side by side, so it owns the contradiction: correct the older bullet's count, and say "1,703 `TXFL` files" rather than "1,703 files in the tree" where the tree actually holds 1,704.

```markdown
# TXFL texture format

Read-only specification of the `.TXFL`-magic texture files ... 

**Status:** PC decode verified for all four formats and DXT1 encode verified for round-trip
stability and header identity against the real `textures` tree (spec:
../superpowers/specs/2026-09-28-txfl-codec-design.md). Nothing is marked replaceable yet:
the in-game check on a disposable copy is a later milestone.

## Provenance ... (reference converter, byte measurements)
## Header ... (the little-endian layout)
## Pixel formats (DXT1/DXT3 block order, BytePalette, RGBA32 Morton)
## Payload sizes ... (the four tables)
## Alpha semantics ...
## Open items (encode other formats, mips, LFXT, in-game check)
```

- [ ] **Step 2: Update ROADMAP**

Replace the line-18 texture sentence to reflect the codec fixture's status (decode all four, encode DXT1, parity verified; in-game check still pending), and reword the "Texture codec fixture" ticket line to match the design decision. Do not claim replaceability.

- [ ] **Step 3: Update README CLI usage** if it lists commands.

- [ ] **Step 4: Verify**

Run: `dotnet build` at the solution root (or `dotnet build` for the three csproj files).
Expected: all clean. `git status` shows only the intended docs/README changes. Commit:

```bash
git add docs/formats/txfl.md docs/ROADMAP.md README.md src/Gizmo86.Core.Tests/TxflHeaderTests.cs
git commit -m "docs: document TXFL format and update roadmap status for texture codec fixture"
```

---

## Full-suite verification

After the last task, run the entire test suite:

```bash
dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj
```

Expected: all synthetic + live tests pass (live ones skip on machines without the install/loose tree, exactly like the existing `LiveArc*` tests). Then run the CLI round trip once more from a fresh terminal to confirm the verbs behave.

## Self-review notes

- **Spec coverage:** every spec component has a task — `TxflFormat`/`TxflHeader`/`TxflException` (2), `Morton` (1), four decoders (3–5), `TxflCodec.Decode`+`TxflTexture` (6), `Dxt1Encoder` (7), `TxflCodec.EncodeDxt1`+canonical flags+`PpmWriter` (8), CLI verbs (9), parity/variant live tests + `TestPngReader` + orientation handling (10), docs (11).
- **Deferred (spec's later-ticket list):** BytePalette/DXT3/RGBA32 *encoding*, mip decode/regenerate, in-game acceptance, `LFXT`. All intentionally absent.
- **Type consistency:** `Morton.ToPayloadIndex(int,int,int)->int` used by `Rgba32Decoder`/`BytePaletteDecoder`; `TxflHeader.Parse`/`Save(string)` round trip; `Dxt1Decoder.DecodeBlockColors` reused by `Dxt3Decoder`; `TxflCodec.Decode/DecodeForView/EncodeDxt1(..., bool writeAlpha)`. The count test at Task 10 iterates the four enum values — matching the enum declared at Task 2.
- **Parity claim discipline:** the exact fixed point `Decode(Encode(Decode(x))) == Decode(x)` is asserted for 565-exact synthetic inputs and, in its strongest form (`Encode` idempotent too), on a multi-block image **this** encoder produced — not on a game-authored file, where a BC1 encoder is not a bijective inverse of a decoder for blocks a different compressor authored (T10-R4). Re-encoding the real `quickclaw_body` is asserted within a measured tolerance (worst ≤ 32, mean ≤ 0.5; measured 28 and 0.2191). The reference-PNG diff is row-for-row against the real converter output — no vertical flip, decided by measurement (T10-R3; measured worst 1, mean 0.2121) — using the ≤12 budget and mean-abs ≤ 2, and does not claim byte-exactness against the reference converter's own quantization.