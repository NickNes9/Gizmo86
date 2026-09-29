# Drop ImageSharp Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Remove every Six Labors reference from the repository while keeping PNG, BMP and JPEG texture export byte-for-pixel correct, verified against the installed game.

**Architecture:** `ImageExporter` stays the public façade with its three signatures untouched; only its internals change. PNG moves to the BCL-only `PngWriter` (which needs a `Stream` overload first). BMP and JPEG move to `StbImageWriteSharp`, a pure-managed Public Domain port of `stb_image_write.h`. Tests verify encoded output with `StbImageSharp`, an independent decoder, so encoder and verifier never share assumptions. Task 5 deletes the package references and adds a guard test so they cannot return.

**Tech Stack:** .NET 10 (`net10.0`, SDK 10.0.401), xUnit v3 4.0.1 with the Microsoft.Testing.Platform runner, `StbImageWriteSharp` 1.16.7 (production), `StbImageSharp` 2.30.16 (test-only). `SixLabors.ImageSharp` 3.1.12 is removed.

**Spec:** `docs/superpowers/specs/2026-09-29-catalog-browser-texture-previews-design.md`, section "Slice 0 — drop ImageSharp".

This is **Slice 0 only**. Slice 1 (the catalog browser and texture previews) is a separate plan, written after this one lands, because it depends on findings produced here.

## Global Constraints

- Target `net10.0`; SDK pinned at 10.0.401 in `global.json`. `Gizmo86.Core` and `Gizmo86.Core.Tests` use inline `PackageReference` versions — there is no central package management in this repo.
- The three public `ImageExporter` signatures must not change: `EncodePng(int, int, ReadOnlySpan<byte>)`, `EncodeBmp(int, int, ReadOnlySpan<byte>)`, `EncodeJpeg(int, int, ReadOnlySpan<byte>)`, `HasNonOpaqueAlpha(ReadOnlySpan<byte>)`. `AssetExporter` calls all four.
- `ImageExporter.EncodePng` must validate its arguments itself. Today that happens inside `LoadRgba`; once PNG bypasses ImageSharp the validation has to stay on the PNG path so `WrongBufferLengthThrows` and `NonPositiveDimensionsThrow` keep passing.
- **PNG output must be verified only by the hand-written `TestPngReader`.** It is an independent decoder, which is the whole point: `StbImageWriteSharp` can write PNG, and using one library as both writer and verifier proves nothing.
- Never use `StbImageWriteSharp.WritePng`. The stb PNG writer produces files 20-50% larger than an optimizing encoder, and this repo's `PngWriter` already does adaptive per-row filtering with `ZLibStream(CompressionLevel.SmallestSize)`. PNG stays on `PngWriter`.
- `Gizmo86.Core` must stay free of any Avalonia reference.
- `D:\Games\Pitfall - TLE` is read-only. Every live check reads it; every artifact is written under `$env:TEMP`. Never commit game assets or modified archives.
- Line endings LF (`.gitattributes`: `* text=auto eol=lf`), UTF-8 without BOM.
- Comment style follows the surrounding code: state the mechanism or the measurement, never narrate the change. Where a numeric budget is asserted, record how it was measured in the comment beside it, as `LiveTxflParityTests` does.
- Build with `dotnet build Gizmo86.sln -c Release`. Test with `dotnet test src/Gizmo86.Core.Tests` (Debug) — the `-c Release` test wrapper is flaky in this environment, so the test gate is the Debug run.
- To run a subset, `dotnet run --project src/Gizmo86.Core.Tests -- --help` lists the runner's filtering options. The full suite is fast enough that running it whole is usually simplest.
- Commit style follows the log: `feat(core): …`, `fix(core): …`, `test(core): …`, `chore: …`, `docs: …` — lowercase, terse, one area per commit.

---

### Task 1: `PngWriter.WritePng(Stream)` overload

The enabling refactor. `ImageExporter.EncodePng` needs to hand a PNG to a `MemoryStream` instead of a path, and the 550 existing tests must not move. The path overload becomes a two-line delegate, which is also the "pure refactor" claim in the spec.

**Files:**
- Modify: `src/Gizmo86.Core/Textures/Encoding/PngWriter.cs:14-62`
- Test: `src/Gizmo86.Core.Tests/PngWriterTests.cs`

**Interfaces:**
- Consumes: nothing.
- Produces: `public static void PngWriter.WritePng(Stream destination, int width, int height, ReadOnlySpan<byte> rgba32)` — writes at the stream's current position and leaves it open. Task 2 depends on exactly this signature.
- `PngWriter.WritePng(string path, int, int, ReadOnlySpan<byte>)` keeps its current behaviour: validates the path, truncates an existing file (`FileMode.Create`), and closes the stream it opened.

- [ ] **Step 1: Write the failing test**

Add to `PngWriterTests`, after `OverwritesAnExistingExplicitlyNamedOutput`:

```csharp
    [Fact]
    public void StreamOverloadProducesTheSameBytesAsThePathOverload()
    {
        int width = 6, height = 4;
        byte[] rgba = new byte[width * height * 4];
        for (int i = 0; i < rgba.Length; i++)
            rgba[i] = (byte)(i * 17);

        // The path overload writes the reference file first: reading it before the write
        // throws FileNotFoundException, which would fail the fact for the wrong reason.
        string path = PathFor("stream.png");
        PngWriter.WritePng(path, width, height, rgba);

        using var buffer = new MemoryStream();
        PngWriter.WritePng(buffer, width, height, rgba);

        Assert.Equal(File.ReadAllBytes(path), buffer.ToArray());
    }

    [Fact]
    public void ARejectedCallLeavesAnExistingFileUntouched()
    {
        // FileMode.Create truncates, so the argument checks have to run before the file is
        // opened. Without this, a bad call to a path that already holds a good PNG destroys it
        // and then throws.
        string path = PathFor("existing.png");
        PngWriter.WritePng(path, 2, 2, new byte[2 * 2 * 4]);
        byte[] before = File.ReadAllBytes(path);
        Assert.NotEmpty(before);

        Assert.Throws<ArgumentOutOfRangeException>(() => PngWriter.WritePng(path, 0, 2, new byte[0]));
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void StreamOverloadLeavesTheStreamOpenAndWritesAtTheCurrentPosition()
    {
        using var buffer = new MemoryStream();
        buffer.WriteByte(0x7E); // a sentinel the writer must not clobber

        PngWriter.WritePng(buffer, 1, 1, new byte[4]);

        Assert.True(buffer.CanWrite, "the writer must not close a stream it was handed");
        byte[] bytes = buffer.ToArray();
        Assert.Equal(0x7E, bytes[0]);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, bytes.AsSpan(1, 4).ToArray());
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: a compile error, `PngWriter` does not contain a definition for `WritePng(Stream, int, int, ReadOnlySpan<byte>)`. A compile failure is the correct red here: the overload does not exist yet.

- [ ] **Step 3: Implement the overload**

In `PngWriter.cs`, replace the current `WritePng(string path, …)` method (lines 14-62) with these two:

```csharp
    public static void WritePng(string path, int width, int height, ReadOnlySpan<byte> rgba32)
    {
        ArgumentNullException.ThrowIfNull(path);
        // Validate before opening the file, not after: FileMode.Create truncates whatever is
        // at the path, so a rejected call must leave an existing file there untouched.
        ValidateArguments(width, height, rgba32);
        using var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        WritePng(output, width, height, rgba32);
    }

    public static void WritePng(Stream destination, int width, int height, ReadOnlySpan<byte> rgba32)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ValidateArguments(width, height, rgba32);

        int stride = checked(width * 4);
        int filteredHeight = checked(height * (stride + 1));
        var filtered = new byte[filteredHeight];
        var cursor = filtered.AsSpan();
        var previous = (ReadOnlySpan<byte>)[];
        // One scratch row, lifted out of the y-loop (and the stackalloc out of any loop,
        // which the CA2014 warning guards) so a wide image allocates a single buffer
        // instead of one per row. The filter score only looks at the current row.
        var scratch = new byte[stride];
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = rgba32.Slice(y * stride, stride);
            int best = BestFilter(row, previous, stride, scratch);
            cursor[0] = (byte)best;
            ApplyFilter(best, row, previous, cursor.Slice(1, stride));
            cursor = cursor.Slice(stride + 1);
            previous = row;
        }

        Span<byte> signature = stackalloc byte[8] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        destination.Write(signature);

        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr[4..], (uint)height);
        ihdr[8] = 8;  // bit depth
        ihdr[9] = 6;  // color type: truecolor-alpha
        ihdr[10] = 0; // compression: deflate/zlib
        ihdr[11] = 0; // filter method 0 (the adaptive per-row byte above is inside the IDAT)
        ihdr[12] = 0; // no interlace
        WriteChunk(destination, "IHDR", ihdr);

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
            zlib.Write(filtered);
        // GetBuffer avoids the ToArray copy; the stream must be left open above for this.
        WriteChunk(destination, "IDAT", compressed.GetBuffer().AsSpan(0, (int)compressed.Length));

        WriteChunk(destination, "IEND", []);
    }
```

Note what changed and what did not: the row-filter loop and `WriteChunk` are untouched, and `WriteChunk(Stream, …)` already accepted a `Stream`, so no other method needs editing. The checks move into `ValidateArguments` so both overloads share one copy of them; the path overload calls it before opening its `FileStream` and the stream overload calls it after the null-check. The only removed line is the `using var output = new FileStream(…)`, which moved into the path overload.

Add the shared helper next to `WriteChunk`:

```csharp
    private static void ValidateArguments(int width, int height, ReadOnlySpan<byte> rgba32)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(width <= 0 ? nameof(width) : nameof(height), width <= 0 ? width : height, "A PNG must be at least 1x1.");
        if (rgba32.Length != checked(width * height) * 4)
            throw new ArgumentException($"The RGBA buffer length {rgba32.Length} does not match {width}x{height}.", nameof(rgba32));
    }
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: PASS, 550 existing tests plus the 2 new ones. Every pre-existing `PngWriterTests` fact must be unchanged — if `RoundTripsRgbaPixelsThroughTestPngReader` or `EveryChunkCarriesTheStandardPngCrcAndIendIsTheKnownConstant` fails, the extraction changed behaviour and must be reverted, not patched.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Textures/Encoding/PngWriter.cs src/Gizmo86.Core.Tests/PngWriterTests.cs
git commit -m "refactor(core): add a stream overload to the PNG writer"
```

---

### Task 2: `EncodePng` on the BCL `PngWriter`

No new package in this task. PNG is the one format that needs no third-party code at all, so it goes first and it goes green before anything else moves.

**Files:**
- Modify: `src/Gizmo86.Core/Textures/Encoding/ImageExporter.cs:11-17`
- Test: `src/Gizmo86.Core.Tests/ImageExporterTests.cs`

**Interfaces:**
- Consumes: `PngWriter.WritePng(Stream, int, int, ReadOnlySpan<byte>)` from Task 1.
- Produces: no new public API. `ImageExporter.EncodePng` keeps its signature.

- [ ] **Step 1: Write the failing test**

The existing `PngRoundTripsPixelsExactly` passes today, so it cannot prove the swap happened — ImageSharp's PNG also round-trips. Add a test that pins the bytes to the writer we are adopting:

```csharp
    [Fact]
    public void PngBytesComeFromTheBclPngWriter()
    {
        // ImageSharp's PNG also round-trips through TestPngReader, so the round-trip test
        // cannot show which encoder ran. Pinning the bytes to PngWriter is what makes this
        // a real check that the ImageSharp dependency is gone from the PNG path.
        byte[] rgba = SampleRgba();
        using var buffer = new MemoryStream();
        PngWriter.WritePng(buffer, 4, 4, rgba);

        Assert.Equal(buffer.ToArray(), ImageExporter.EncodePng(4, 4, rgba));
    }
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: FAIL on `Gizmo86.Core.Tests.ImageExporterTests.PngBytesComeFromTheBclPngWriter`, because ImageSharp's PNG framing and zlib payload differ from `PngWriter`'s. If it passes, ImageSharp and `PngWriter` agree byte-for-byte, which is not expected — confirm the assertion is comparing the right two things before continuing.

- [ ] **Step 3: Implement the change**

In `ImageExporter.cs`, replace `EncodePng`:

```csharp
    // PNG goes to the BCL writer, which keeps the format dependency-free. Its adaptive
    // per-row filtering with SmallestSize zlib comes out smaller than a general-purpose
    // encoder on flat art, which is what game textures are: 64x64 flat measures 157 B here
    // against 185 B from ImageSharp, and a 4x4 sample 92 B against 114 B. High-entropy
    // images are the exception and can land a couple of percent larger.
    public static byte[] EncodePng(int width, int height, ReadOnlySpan<byte> rgba)
    {
        CheckPixelCount(width, height, rgba);
        using var buffer = new MemoryStream();
        PngWriter.WritePng(buffer, width, height, rgba);
        return buffer.ToArray();
    }
```

`CheckPixelCount` is the existing private helper; it throws `ArgumentException` with `ParamName` of `width`, `height` or `rgba`, which is what `NonPositiveDimensionsThrow` and `WrongBufferLengthThrows` assert. It stays where it is — `LoadRgba` still uses it for BMP and JPEG until Task 4.

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: PASS, including `PngRoundTripsPixelsExactly` and the new test. That round-trip still goes through `TestPngReader`, which is the point: a completely independent decoder is now checking the output of a completely independent encoder.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Textures/Encoding/ImageExporter.cs src/Gizmo86.Core.Tests/ImageExporterTests.cs
git commit -m "refactor(core): encode PNG with the BCL writer"
```

---

### Task 3: `EncodeBmp` on Stb, and the 32-bit alpha decision

This task contains the plan's one real decision point, and it is decided by a test, not by an assumption. Current stb writes a 32bpp `BI_BITFIELDS` BMP with an alpha mask when handed 4 components, but `StbImageWriteSharp` is a port of a pinned vintage of that header, so the branch may not be in the port. The test decides; both outcomes are fully specified below.

**Files:**
- Modify: `src/Gizmo86.Core/Gizmo86.Core.csproj:10-12`
- Modify: `src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj:9-14`
- Modify: `src/Gizmo86.Core/Textures/Encoding/ImageExporter.cs:19-27`
- Create: `src/Gizmo86.Core.Tests/StbImages.cs`
- Test: `src/Gizmo86.Core.Tests/ImageExporterTests.cs`

**Interfaces:**
- Consumes: nothing from earlier tasks.
- Produces:
  - `internal static class StbImages` in the test project with `public static (int Width, int Height, byte[] Rgba) Decode(byte[] encoded)`. Tasks 4 and 6 consume this and no other Stb entry point, so the whole test suite touches the decoder through one function.
  - `ImageExporter.EncodeBmp` keeps its signature; its bytes are no longer ImageSharp's.

- [ ] **Step 1: Add the packages and the shared decoder helper**

In `Gizmo86.Core.csproj`, add `StbImageWriteSharp` **alongside** the existing `SixLabors.ImageSharp` reference, which `EncodeJpeg` still needs:

```xml
  <ItemGroup>
    <PackageReference Include="SixLabors.ImageSharp" Version="3.1.12" />
    <!-- Public Domain / Unlicense: a pure-managed port of stb_image_write.h, no native
         binaries and no dependencies, used only for BMP and JPEG. PNG uses PngWriter.
         ImageSharp is removed in Task 4, once EncodeJpeg no longer needs it. -->
    <PackageReference Include="StbImageWriteSharp" Version="1.16.7" />
  </ItemGroup>
```

In `Gizmo86.Core.Tests.csproj`, add `StbImageSharp` alongside the existing references (leave `SixLabors.ImageSharp` in place for now; Task 5 removes it):

```xml
    <!-- The encoder's verifier. A separate port from the StbImageWriteSharp used in
         production, so an encode/decode round trip is a real check rather than a tautology. -->
    <PackageReference Include="StbImageSharp" Version="2.30.16" />
```

Create `src/Gizmo86.Core.Tests/StbImages.cs`:

```csharp
using StbImageSharp;

namespace Gizmo86.Core.Tests;

// The single door for decoding encoded rasters in tests. StbImageSharp is a Public Domain
// port of stb_image.h with no dependencies, and it is a different codebase from the
// StbImageWriteSharp encoder under test, so a round trip through the two is evidence rather
// than the library agreeing with itself. Everything is normalised to RGBA on the way out.
internal static class StbImages
{
    public static (int Width, int Height, byte[] Rgba) Decode(byte[] encoded)
    {
        // ImageResult holds its pixels in a managed array it owns outright rather than a view
        // over the caller's buffer, so FromMemory is safe. ImageResult implements no
        // interfaces, so there is nothing to dispose (and `using` on it will not compile).
        var image = ImageResult.FromMemory(encoded, ColorComponents.RedGreenBlueAlpha);
        return (image.Width, image.Height, image.Data);
    }
}
```

- [ ] **Step 2: Restore and confirm the packages compile in**

Run: `dotnet build Gizmo86.sln -c Release`

Expected: build succeeds. `StbImageWriteSharp` declares its `ImageWriter` as an `unsafe` class, but only the `byte[]` overloads are called and the shipped assembly is already compiled, so **do not** add `AllowUnsafeBlocks`. If the compiler asks for it anyway, add `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` to `Gizmo86.Core.csproj` and record that in the commit body.

- [ ] **Step 3: Move the BMP verifier off ImageSharp, before touching the encoder**

Replace the `Image<Rgba32>` plumbing in `ImageExporterTests` with `StbImages`, keeping the assertions identical. Delete `using SixLabors.ImageSharp;` and `using SixLabors.ImageSharp.PixelFormats;` only in this step if the file no longer needs them — it still does, for the JPEG tests, so leave them for Task 4.

Replace `AssertSamePixels`:

```csharp
    private static void AssertSamePixels(byte[] expected, (int Width, int Height, byte[] Rgba) actual, int width, int height)
    {
        Assert.Equal((width, height), (actual.Width, actual.Height));
        Assert.Equal(expected, actual.Rgba);
    }
```

`Assert.Equal(expected, actual.Rgba)` on a `byte[]` is a sequence comparison in xUnit, so this is the byte-for-byte per-pixel check the old row-walking loop performed.

Replace `BmpRoundTripsPixelsExactly`:

```csharp
    [Fact]
    public void BmpRoundTripsPixelsExactly()
    {
        // Opaque 4x4 sample, then a 1x2 sample whose second pixel is translucent with a
        // non-background RGB: a 24-bit BMP has no alpha byte, so it comes back opaque and
        // the byte-for-byte alpha comparison below is what pins the encoder to 32-bit.
        byte[] opaque = SampleRgba();
        AssertSamePixels(opaque, StbImages.Decode(ImageExporter.EncodeBmp(4, 4, opaque)), 4, 4);

        var translucent = new byte[8];
        translucent[0] = 200; translucent[1] = 100; translucent[2] = 50; translucent[3] = 255;   // opaque
        translucent[4] = 10; translucent[5] = 220; translucent[6] = 30; translucent[7] = 128;   // translucent, raw RGB
        AssertSamePixels(translucent, StbImages.Decode(ImageExporter.EncodeBmp(1, 2, translucent)), 1, 2);
    }
```

- [ ] **Step 4: Run the tests — the new verifier must already agree with the old encoder**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: PASS, with `EncodeBmp` still producing ImageSharp bytes. This step is deliberate and is the reason the order is verifier-first: it proves `StbImageSharp` reads a 32-bit alpha BMP correctly *before* it is asked to judge stb's own output. If `BmpRoundTripsPixelsExactly` fails here, the decoder is the problem, not the encoder — stop and fix `StbImages` before continuing.

- [ ] **Step 5: Switch `EncodeBmp` to Stb and run the decision point**

In `ImageExporter.cs`, add `using StbImageWriteSharp;` at the top and replace `EncodeBmp`:

```csharp
    // 4 components is what gets a 32bpp BI_BITFIELDS BMP with a real alpha mask. Handing stb
    // 3 components produces a 24-bit BMP, which has no alpha byte and comes back fully opaque.
    public static byte[] EncodeBmp(int width, int height, ReadOnlySpan<byte> rgba)
    {
        CheckPixelCount(width, height, rgba);
        using var buffer = new MemoryStream();
        new ImageWriter().WriteBmp(rgba.ToArray(), width, height, ColorComponents.RedGreenBlueAlpha, buffer);
        return buffer.ToArray();
    }
```

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: `BmpRoundTripsPixelsExactly` **PASSES**, with the translucent pixel surviving at alpha 128. That is the happy path — continue to step 6.

If it fails, the port has no 32-bit branch and the BMPs are silently opaque. Take the fallback below; do not weaken the test.

- [ ] **Step 5a (only if step 5 failed): write the BMP by hand**

Add `using System.Buffers.Binary;` to `ImageExporter.cs`, delete the `using SixLabors.ImageSharp.Formats.Bmp;` using, and replace `EncodeBmp` with:

```csharp
    // stb's BMP writer is 24-bit in this port, which has no alpha byte, so translucent
    // pixels come back opaque. This writes a 32bpp BI_BITFIELDS BMP by hand: a 40-byte
    // BITMAPINFOHEADER followed by the four channel masks, rows bottom-up, BGRX order.
    public static byte[] EncodeBmp(int width, int height, ReadOnlySpan<byte> rgba)
    {
        CheckPixelCount(width, height, rgba);
        const int FileHeaderLength = 14;
        const int InfoLength = 56; // BITMAPINFOHEADER (40) plus four DWORD colour masks
        int imageLength = width * height * 4;
        var file = new byte[FileHeaderLength + InfoLength + imageLength];

        Span<byte> span = file;
        span[0] = (byte)'B';
        span[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(span[2..], (uint)file.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(span[10..], (uint)(FileHeaderLength + InfoLength));

        Span<byte> info = span[FileHeaderLength..];
        BinaryPrimitives.WriteUInt32LittleEndian(info, InfoLength);
        BinaryPrimitives.WriteInt32LittleEndian(info[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(info[8..], height);
        info[12] = 1;  // planes
        info[14] = 32; // bits per pixel
        BinaryPrimitives.WriteUInt32LittleEndian(info[16..], 3); // BI_BITFIELDS
        BinaryPrimitives.WriteUInt32LittleEndian(info[20..], (uint)imageLength);
        // Masks in red, green, blue, alpha order, which is why the bytes are written BGRX.
        BinaryPrimitives.WriteUInt32LittleEndian(info[40..], 0x00FF0000u);
        BinaryPrimitives.WriteUInt32LittleEndian(info[44..], 0x0000FF00u);
        BinaryPrimitives.WriteUInt32LittleEndian(info[48..], 0x000000FFu);
        BinaryPrimitives.WriteUInt32LittleEndian(info[52..], 0xFF000000u);

        Span<byte> pixels = span[(FileHeaderLength + InfoLength)..];
        for (int y = 0; y < height; y++)
        {
            int source = (height - 1 - y) * width * 4; // BMP rows run bottom-up
            int destination = y * width * 4;
            for (int x = 0; x < width; x++)
            {
                pixels[destination + 0] = rgba[source + 2];
                pixels[destination + 1] = rgba[source + 1];
                pixels[destination + 2] = rgba[source + 0];
                pixels[destination + 3] = rgba[source + 3];
                source += 4;
                destination += 4;
            }
        }
        return file;
    }
```

If `LoadRgba` still has callers, leave it — but as of Task 3 it is already dead, because `EncodeJpeg` builds its own `Rgb24` image inline rather than going through it. Either way, Task 4 deletes it once `EncodeJpeg` stops using ImageSharp.

- [ ] **Step 6: Commit**

```bash
git add src/Gizmo86.Core/Gizmo86.Core.csproj src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj src/Gizmo86.Core/Textures/Encoding/ImageExporter.cs src/Gizmo86.Core.Tests/StbImages.cs src/Gizmo86.Core.Tests/ImageExporterTests.cs
git commit -m "refactor(core): encode BMP with the public-domain stb port"
```

If you took the fallback in step 5a, the message is `fix(core): write 32-bit BMP by hand because the stb port has no alpha branch`, and the comment inside the method is the provenance.

---

### Task 4: `EncodeJpeg` on Stb

Same verifier-first ordering as Task 3: establish that `StbImageSharp` can judge stb's JPEG before trusting its verdict.

**Files:**
- Modify: `src/Gizmo86.Core/Textures/Encoding/ImageExporter.cs:29-47`
- Modify: `src/Gizmo86.Core/Gizmo86.Core.csproj` (drop the ImageSharp reference in this task)
- Test: `src/Gizmo86.Core.Tests/ImageExporterTests.cs`

**Interfaces:**
- Consumes: `StbImages.Decode` from Task 3.
- Produces: no new public API. `ImageExporter.EncodeJpeg` keeps its signature and its over-black compositing behaviour. This task removes `LoadRgba` and the last ImageSharp usings, so `Gizmo86.Core` ends it with **no** Six Labors package reference — which is what unblocks Task 5.

- [ ] **Step 1: Move the JPEG verifier off ImageSharp, before touching the encoder**

Replace `JpegPreservesOpaquePixelsWithinTolerance`, and rename it — the old name claims a tolerance the fact does not assert:

```csharp
    [Fact]
    public void JpegEncodesAStreamStbCanDecode()
    {
        byte[] jpeg = ImageExporter.EncodeJpeg(4, 4, SampleRgba());
        Assert.Equal((byte)0xFF, jpeg[0]);
        Assert.Equal((byte)0xD8, jpeg[1]);
        // EOI marker: the encoder finished the stream rather than truncating it.
        Assert.Equal((byte)0xFF, jpeg[^2]);
        Assert.Equal((byte)0xD9, jpeg[^1]);

        var (width, height, _) = StbImages.Decode(jpeg);
        Assert.Equal((4, 4), (width, height));
    }
```

Replace `JpegCompositesTransparencyToBlack`:

```csharp
    [Fact]
    public void JpegCompositesTransparencyToBlack()
    {
        // Three pixels: opaque (alpha 255), fully transparent (alpha 0) with a bright RGB, and
        // half-transparent (alpha 128) with a bright RGB. The third pins that a partially
        // translucent pixel is composited over black rather than left at full brightness or
        // filled with a background colour. It cannot pin the +127 rounding constant itself:
        // 200*128/255 is 100.39 and (200*128+127)/255 is 100.89, both of which truncate to the
        // same byte, and no tolerance separates one level of difference under JPEG noise.
        var rgba = new byte[12];
        rgba[0] = rgba[1] = rgba[2] = 200; rgba[3] = 255;   // opaque bright
        rgba[4] = rgba[5] = rgba[6] = 200; rgba[7] = 0;     // transparent bright -> black
        rgba[8] = rgba[9] = rgba[10] = 200; rgba[11] = 128; // half -> 200*128/255 ~ 100
        var (_, _, decoded) = StbImages.Decode(ImageExporter.EncodeJpeg(1, 3, rgba));

        int transparentPixel = 1 * 4; // row 1
        Assert.True(
            decoded[transparentPixel + 0] < 120 && decoded[transparentPixel + 1] < 120 && decoded[transparentPixel + 2] < 120,
            $"transparent-over-black must be dark, got {decoded[transparentPixel + 0]},{decoded[transparentPixel + 1]},{decoded[transparentPixel + 2]}");

        int halfPixel = 2 * 4; // row 2
        // Well below the untouched 200, so "composited over black" is what is pinned; the
        // exact level is JPEG-lossy and is not what this fact is for.
        Assert.True(
            decoded[halfPixel + 0] < 150,
            $"half-transparent 200 should composite well below its full brightness, got {decoded[halfPixel + 0]}.");
    }
```

- [ ] **Step 2: Run the tests — the new verifier must already agree with the old encoder**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: PASS, with `EncodeJpeg` still producing ImageSharp bytes. Both JPEG facts are assertions about structure and a coarse darkness threshold, so this confirms the decoder reads baseline JPEG correctly.

- [ ] **Step 3: Switch `EncodeJpeg` to Stb**

Replace `EncodeJpeg` in `ImageExporter.cs`:

```csharp
    // JPEG has no alpha channel. Each channel is composited over black (out = src * a, rounded),
    // which darkens translucent pixels to black and leaves opaque pixels unchanged. The composite
    // happens here rather than by handing stb 4 components, so the pre-multiplication is ours and
    // the encoder only ever sees 3.
    public static byte[] EncodeJpeg(int width, int height, ReadOnlySpan<byte> rgba)
    {
        int pixels = CheckPixelCount(width, height, rgba);
        var rgb = new byte[pixels * 3];
        for (int i = 0; i < pixels; i++)
        {
            int s = i * 4, d = i * 3;
            byte a = rgba[s + 3];
            rgb[d] = (byte)((rgba[s] * a + 127) / 255);
            rgb[d + 1] = (byte)((rgba[s + 1] * a + 127) / 255);
            rgb[d + 2] = (byte)((rgba[s + 2] * a + 127) / 255);
        }
        // 94 is the same quality the ImageSharp path used, and it stays above stb's 90 boundary:
        // stb_image_write.h switches to 4:2:0 chroma subsampling at quality <= 90 (the SOF sampling
        // byte reads 0x22), which is what makes the error jump. The quantisation table is scaled
        // either way, so the lever is staying in 4:4:4, not a "high quality table". Measured worst
        // per channel on a 16x16 high-frequency buffer: 94->18, 95->15, 92->26, 90->160.
        using var buffer = new MemoryStream();
        new ImageWriter().WriteJpg(rgb, width, height, ColorComponents.RedGreenBlue, buffer, 94);
        return buffer.ToArray();
    }
```

Now that `EncodeJpeg` is the only ImageSharp caller left, clean up and drop the reference. Three things, all verified against the tree as Task 3 left it:

1. **Delete the private `LoadRgba` method.** It is already dead: after Task 3 it has no callers, because `EncodeJpeg` builds its own `Rgb24` image inline rather than going through it. Leaving it would keep `Image<Rgba32>`, and with it the `SixLabors` reference, alive through Task 5.
2. **Delete these three usings** from `ImageExporter.cs`: `using SixLabors.ImageSharp;`, `using SixLabors.ImageSharp.Formats.Jpeg;`, `using SixLabors.ImageSharp.PixelFormats;`. `using StbImageWriteSharp;` stays. (The `SixLabors.ImageSharp.Formats.Bmp` using was already removed in Task 3.)
3. **Drop the `SixLabors.ImageSharp` reference** from `Gizmo86.Core.csproj`, leaving:

```xml
  <ItemGroup>
    <!-- Public Domain / Unlicense: a pure-managed port of stb_image_write.h, no native
         binaries and no dependencies, used only for BMP and JPEG. PNG uses PngWriter. -->
    <PackageReference Include="StbImageWriteSharp" Version="1.16.7" />
  </ItemGroup>
```

Keep `CheckPixelCount` — `EncodePng`, `EncodeBmp` and `EncodeJpeg` all call it, and its `ArgumentException` with `ParamName` of `width`/`height`/`rgba` is what `NonPositiveDimensionsThrow` and `WrongBufferLengthThrows` assert. Removing it would hand those tests to `PngWriter.ValidateArguments`, which throws a different type and `ParamName`.

Run: `dotnet build Gizmo86.sln -c Release`

Expected: succeeds. If it fails with a `SixLabors` type error, an ImageSharp call site is still present — find it with `git grep -n "SixLabors" -- src/Gizmo86.Core` and migrate it. Do not put the reference back.

Confirm the production project is clean: `git grep -n SixLabors -- src/Gizmo86.Core` must return nothing. `Gizmo86.Core.Tests` still references ImageSharp; Task 5 removes it.

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: PASS. `JpegCompositesTransparencyToBlack` is the meaningful one — a stb JPEG of a 1x2 image still has to darken the transparent pixel, which proves the composite is happening in our code.

- [ ] **Step 5: Give the JPEG error a scale, and stop if it is unacceptable**

The two synthetic facts above check structure, not fidelity, so nothing yet says stb's baseline JPEG is good enough. Add to `ImageExporterTests`:

```csharp
    [Fact]
    public void JpegErrorOnAHighFrequencyImageStaysWithinBudget()
    {
        // A budget needs a scale. This is the worst case that matters for game data: every
        // pixel a different value, which maximises what an 8x8 DCT block can hide. Run it once
        // with the bound set to 0 to read the measured worst, then set the bound to that value
        // and record the measurement in the comment.
        int width = 16, height = 16;
        var rgba = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            rgba[i * 4 + 0] = (byte)((i * 37) % 256);
            rgba[i * 4 + 1] = (byte)((i * 91) % 256);
            rgba[i * 4 + 2] = (byte)((i * 13) % 256);
            rgba[i * 4 + 3] = 255;
        }
        var (_, _, decoded) = StbImages.Decode(ImageExporter.EncodeJpeg(width, height, rgba));

        long worst = 0;
        for (int i = 0; i < rgba.Length; i++)
            worst = Math.Max(worst, (long)Math.Abs(rgba[i] - decoded[i]));

        Assert.True(worst <= WorstJpegChannelError, $"worst per-channel JPEG error is {worst} (budget {WorstJpegChannelError}).");
    }
```

Add the constant beside `HasNonOpaqueAlphaDetectsAnyTranslucentPixel`:

```csharp
    // Measured on the 16x16 high-frequency buffer above, opaque, stb baseline JPEG at
    // quality 94, worst per-channel delta. It doubles as the guard against a lower quality:
    // the error is 22 at 93, 26 at 92/91 and 160 at 90, where stb drops to 4:2:0 chroma
    // subsampling (stb_image_write.h, quality <= 90). Any literal below 94 fails this fact.
    private const int WorstJpegChannelError = 0; // set from the measurement
```

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: FAIL, reporting the measured worst. Replace the `0` with that value, replace the placeholder comment with the real measurement, and re-run to green.

**There is no fallback encoder for JPEG.** Whatever this measures is what ships, because the point of the slice is that Six Labors never comes back, and an ImageSharp path for one format would mean both the dependency and a scoped-down guard test. If the number is poor, the response is a lower `quality` argument, not a different library — try 90 and 80 and take the best measured worst, then record which value was chosen and what the alternatives measured. Game textures are flat-shaded and low-frequency, so a generous budget here is the expected result, not a lucky one.

- [ ] **Step 6: Commit**

```bash
git add src/Gizmo86.Core/Textures/Encoding/ImageExporter.cs src/Gizmo86.Core/Gizmo86.Core.csproj src/Gizmo86.Core.Tests/ImageExporterTests.cs
git commit -m "refactor(core): encode JPEG with the public-domain stb port and drop ImageSharp"
```

---

### Task 5: Remove Six Labors and guard against its return

The point of the slice. After this task the repository has no Six Labors reference anywhere, and a test says so.

**Files:**
- Modify: `src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj`
- Test: `src/Gizmo86.Core.Tests/DependencyHygieneTests.cs` (create)

**Interfaces:**
- Consumes: `StbImageWriteSharp` in `Gizmo86.Core`, `StbImageSharp` in `Gizmo86.Core.Tests` (Tasks 3-4). `Gizmo86.Core`'s own ImageSharp reference is already gone after Task 4.
- Produces: no runtime API. `DependencyHygieneTests.NoProjectReferencesSixLabors` is the guard.

- [ ] **Step 1: Write the failing guard test**

Create `src/Gizmo86.Core.Tests/DependencyHygieneTests.cs`:

```csharp
namespace Gizmo86.Core.Tests;

public sealed class DependencyHygieneTests
{
    // Six Labors ImageSharp is under a Six Labors Split License, not MIT, and v3 is not
    // redistributable at all; the whole reason this slice exists is to keep that dependency
    // out of a project that reads the game's own bytes. A guard test is the only thing that
    // keeps a convenient `using SixLabors...` from being added back months from now.
    [Fact]
    public void NoProjectReferencesSixLabors()
    {
        string root = RepositoryRoot();
        var offenders = new List<string>();
        foreach (string project in EnumerateProjects(root))
            if (File.ReadAllText(project).Contains("SixLabors", StringComparison.OrdinalIgnoreCase))
                offenders.Add(Path.GetRelativePath(root, project));

        Assert.True(offenders.Count == 0, "Six Labors may not come back. Offending projects: " + string.Join(", ", offenders));
    }

    [Fact]
    public void NoSourceFileImportsSixLabors()
    {
        string root = RepositoryRoot();
        var offenders = new List<string>();
        foreach (string source in EnumerateSources(root))
        {
            // This file names the vendor in its own method names, so scanning it would
            // report itself forever. The csproj guard above covers the package reference;
            // this one is about imports.
            if (string.Equals(Path.GetFileName(source), "DependencyHygieneTests.cs", StringComparison.Ordinal))
                continue;
            if (File.ReadAllText(source).Contains("SixLabors", StringComparison.OrdinalIgnoreCase))
                offenders.Add(Path.GetRelativePath(root, source));
        }

        Assert.True(offenders.Count == 0, "Six Labors may not come back. Offending files: " + string.Join(", ", offenders));
    }

    // The other two facts read source, so they cannot see a package arriving transitively:
    // nothing in this repository would name SixLabors, yet a restored, non-redistributable DLL
    // would still land in the output and ship. This checks what actually got copied, which is
    // the thing that matters for licensing. It also catches a stale DLL left in bin/ by an
    // old restore, which is why a clean may be needed after a deliberate downgrade experiment.
    //
    // The output directories are discovered rather than listed by project name, because the two
    // projects that actually ship an editor are the ones a test run never builds. A hardcoded
    // list plus a skip-when-absent would let this pass green having checked neither of them.
    // Discovering also means a fifth project is covered without editing the guard.
    [Fact]
    public void NoBuildOutputCarriesTheImageSharpAssembly()
    {
        string sourceRoot = Path.Combine(RepositoryRoot(), "src");
        Assert.True(Directory.Exists(sourceRoot), $"No src directory at {sourceRoot}.");

        var outputs = Directory
            .EnumerateDirectories(sourceRoot, "bin", SearchOption.AllDirectories)
            .ToList();

        var found = outputs
            .SelectMany(output => Directory.EnumerateFiles(output, "SixLabors*.dll", SearchOption.AllDirectories))
            .ToList();

        Assert.True(
            found.Count == 0,
            "A Six Labors assembly is in the build output: " +
            string.Join(", ", found.Select(path => Path.GetRelativePath(sourceRoot, path))) +
            ". Delete the stale bin folder (a leftover from an old restore fails this too) and find what pulled it in.");
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Gizmo86.sln")))
            directory = directory.Parent;
        return directory?.FullName
            ?? throw new InvalidOperationException("Could not find Gizmo86.sln above " + AppContext.BaseDirectory);
    }

    // Central Package Management and shared build props can carry a reference without any
    // .csproj naming it, so the root-level ones are scanned alongside the project files. This
    // is deliberately shallow: the four names are looked for at the repository root only, so a
    // Directory.Build.props in a nested or per-project directory, or a packages.lock.json beside
    // a project, is not scanned. The output-level fact below is the backstop for the transitive
    // case; a reference smuggled in through a nested shared-props file is a known gap, and the
    // fix is to widen this walk if one ever appears.
    private static IEnumerable<string> EnumerateProjects(string root)
    {
        foreach (string file in EnumerateFiles(root, "*.csproj")) yield return file;
        foreach (string name in new[] { "Directory.Packages.props", "Directory.Build.props", "Directory.Build.targets", "packages.lock.json" })
        {
            string path = Path.Combine(root, name);
            if (File.Exists(path)) yield return path;
        }
    }

    private static IEnumerable<string> EnumerateSources(string root) =>
        EnumerateFiles(root, "*.cs");

    // bin/obj hold restored copies of the old assets, .git is not a work tree, and the rest
    // are scratch or output directories, so a pruned walk is both correct and fast.
    private static IEnumerable<string> EnumerateFiles(string root, string pattern)
    {
        string[] skipped = { "bin", "obj", ".git", ".superpowers", "artifacts", "TestResults", "docs" };
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            string current = pending.Pop();
            foreach (string file in Directory.EnumerateFiles(current, pattern))
                yield return file;
            foreach (string child in Directory.EnumerateDirectories(current))
            {
                if (!skipped.Contains(Path.GetFileName(child), StringComparer.Ordinal))
                    pending.Push(child);
            }
        }
    }
}
```

- [ ] **Step 2: Run the guard to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: FAIL on `NoProjectReferencesSixLabors`, naming `Gizmo86.Core.Tests.csproj`. Only that one: Task 3 already replaced `Gizmo86.Core`'s reference with `StbImageWriteSharp`, and leaving the production project still on ImageSharp at this point would be a defect — check `git grep -n SixLabors -- src/Gizmo86.Core/Gizmo86.Core.csproj` returns nothing before moving on.

- [ ] **Step 3: Remove the test project's package reference**

In `Gizmo86.Core.Tests.csproj`, remove the `SixLabors.ImageSharp` line, leaving:

```xml
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="18.10.1" />
    <PackageReference Include="StbImageSharp" Version="2.30.16" />
    <PackageReference Include="xunit.v3" Version="4.0.1" />
    <PackageReference Include="xunit.runner.visualstudio" Version="4.0.0" />
```

`Gizmo86.Core.csproj` needs no edit: Task 4 already replaced its reference.

- [ ] **Step 4: Remove every remaining `SixLabors` import and fix what breaks**

Run: `rg SixLabors src`  (or `git grep -n SixLabors -- src`)

Expected: matches to delete. In practice these are the five `using` lines in `ImageExporter.cs` and the two in `ImageExporterTests.cs`, if Tasks 3 and 4 did not already remove them. Delete each one. If a `using` deletion breaks a call site, that call site is still on ImageSharp and has to be migrated — do not add the reference back.

Run: `dotnet build Gizmo86.sln -c Release`

Expected: build succeeds with no `SixLabors` type errors.

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: PASS, including both new guard facts. Also confirm the dependency is truly gone from the build graph:

```bash
dotnet list src/Gizmo86.Core/Gizmo86.Core.csproj package
dotnet list src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj package
```

Expected: no `SixLabors.ImageSharp` line in either output, and no `SixLabors` in the transitive closure of the test project.

- [ ] **Step 6: Commit**

```bash
git add src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj src/Gizmo86.Core.Tests/ImageExporterTests.cs src/Gizmo86.Core.Tests/DependencyHygieneTests.cs
git commit -m "refactor(core): drop ImageSharp and guard against its return"
```

---

### Task 6: Prove the encoders against the real game, and record why

Synthetic buffers do not prove an encoder is fit for the game's data. This task runs every format over real decoded textures and records the evidence, per the repo's rule that an asset type is only replaceable with encode/decode parity and a repeatable in-game check.

**Files:**
- Create: `src/Gizmo86.Core.Tests/LiveImageExporterParityTests.cs`
- Modify: `docs/formats/txfl.md` (record the encoder swap and the measured budgets)

**Interfaces:**
- Consumes: `ImageExporter.EncodePng/EncodeBmp/EncodeJpeg`, `StbImages.Decode`, `TestPngReader.Read`, `GameFixture.Discover`, `ArcArchiveReader`, `TxflCodec.Decode`.
- Produces: no new public API.

- [ ] **Step 1: Write the live parity test**

Create `src/Gizmo86.Core.Tests/LiveImageExporterParityTests.cs`:

```csharp
using Gizmo86.Core.Archives;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Tests;

public class LiveImageExporterParityTests
{
    // The three encoders over real decoded game textures, which is the only evidence that
    // matters for replacing a library: synthetic buffers never contain the 1x1 and DXT3
    // edge cases the game's own data does. An entry that fails to decode is skipped rather
    // than failed, and the count assertion at the end is what stops this passing having checked
    // nothing. Measured: every one of the 1,701 entries above the 64-byte floor decodes, so no
    // entry is ever skipped. (The often-quoted 892 is the DDS-ineligible count from a different
    // task, not a decode-failure count.)
    [GameFact]
    public void EveryFormatSurvivesARealGameTexture()
    {
        var fixture = GameFixture.Discover();
        string archivePath = fixture.ArchivePath("textures.arc");
        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read(archivePath);

        int checkedTextures = 0;
        foreach (var entry in archive.Entries.OrderBy(e => e.Name, StringComparer.Ordinal))
        {
            if (checkedTextures >= 12) break;
            if (entry.Size < 64) continue;

            byte[] bytes;
            using (Stream source = reader.OpenEntry(entry))
            using (var buffer = new MemoryStream())
            {
                source.CopyTo(buffer);
                bytes = buffer.ToArray();
            }

            TxflTexture texture;
            try { texture = TxflCodec.Decode(bytes); }
            catch (TxflException) { continue; }

            int width = texture.Header.Width, height = texture.Header.Height;
            Assert.Equal(width * height * 4, texture.Rgba32.Length);

            // PNG: PngWriter is lossless and TestPngReader is an independent decoder, so
            // this is an exact equality, not a budget.
            string pngPath = Path.Combine(Path.GetTempPath(), $"gizmo86-parity-{Guid.NewGuid():N}.png");
            try
            {
                File.WriteAllBytes(pngPath, ImageExporter.EncodePng(width, height, texture.Rgba32));
                var (pngWidth, pngHeight, pngPixels) = TestPngReader.Read(pngPath);
                Assert.Equal((width, height), (pngWidth, pngHeight));
                Assert.Equal(texture.Rgba32, pngPixels);
            }
            finally
            {
                try { File.Delete(pngPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            // BMP: 32bpp with an alpha mask, so translucency survives exactly.
            var (bmpWidth, bmpHeight, bmpPixels) = StbImages.Decode(ImageExporter.EncodeBmp(width, height, texture.Rgba32));
            Assert.Equal((width, height), (bmpWidth, bmpHeight));
            Assert.Equal(texture.Rgba32, bmpPixels);

            // JPEG: lossy by construction. Compare against our own over-black composite,
            // and against the same composite from the untouched source pixels.
            var (jpegWidth, jpegHeight, jpegPixels) = StbImages.Decode(ImageExporter.EncodeJpeg(width, height, texture.Rgba32));
            Assert.Equal((width, height), (jpegWidth, jpegHeight));
            byte[] expected = CompositeOverBlack(texture.Rgba32);

            long worst = 0, total = 0;
            for (int i = 0; i < expected.Length; i++)
            {
                int delta = Math.Abs(expected[i] - jpegPixels[i]);
                worst = Math.Max(worst, delta);
                total += delta;
            }
            double mean = (double)total / expected.Length;
            Assert.True(
                worst <= JpegWorstPerChannel,
                $"{entry.Name}: JPEG differs from the over-black composite by up to {worst} per channel (budget {JpegWorstPerChannel}).");
            Assert.True(
                mean <= JpegMeanPerChannel,
                $"{entry.Name}: JPEG mean channel error {mean:F3} exceeds the {JpegMeanPerChannel} budget.");

            checkedTextures++;
        }

        Assert.True(checkedTextures > 0, "No texture in textures.arc decoded, so this fact proved nothing.");
    }

    // The same arithmetic ImageExporter.EncodeJpeg applies, restated here so the comparison
    // is against the source pixels rather than against the encoder's own output.
    private static byte[] CompositeOverBlack(byte[] rgba)
    {
        var rgb = new byte[rgba.Length / 4 * 3];
        for (int i = 0; i < rgba.Length / 4; i++)
        {
            byte a = rgba[i * 4 + 3];
            rgb[i * 3 + 0] = (byte)((rgba[i * 4 + 0] * a + 127) / 255);
            rgb[i * 3 + 1] = (byte)((rgba[i * 4 + 1] * a + 127) / 255);
            rgb[i * 3 + 2] = (byte)((rgba[i * 4 + 2] * a + 127) / 255);
        }
        return rgb;
    }

    // Measured over the 12 alphabetically-first decodable textures of textures.arc at stb
    // quality 94. Set from the first failing run's reported values, then kept: a change in
    // these numbers is a change in output, which is what a budget is for.
    private const int JpegWorstPerChannel = 24;
    private const double JpegMeanPerChannel = 1.5;
}
```

- [ ] **Step 2: Run the test and pin the JPEG budget to the measurement**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: if the JPEG assertions fail, the message reports the measured worst and mean per channel. Set `JpegWorstPerChannel` and `JpegMeanPerChannel` to those measured values — the worst channel up to the nearest integer and the mean rounded up to one decimal — and replace the comment above them with the actual measurement, naming the sample count and the fact that it is stb baseline JPEG at quality 94.

Then re-run and expect PASS. The PNG and BMP assertions are exact equalities and must not need adjusting; if either fails, that is a real encoder defect, not a budget to be widened.

If the test skips, `GameFixture` did not find the install. Confirm `Gizmo86.Core.Tests` is running against `D:\Games\Pitfall - TLE` and that the install is present before treating a skip as success.

- [ ] **Step 3: Run the whole export against the installed game**

Run:

```bash
$out = Join-Path $env:TEMP ("gizmo86-stb-" + (Get-Date -Format 'yyyyMMdd-HHmmss'))
dotnet run --project src/Gizmo86.Cli -- export 'D:\Games\Pitfall - TLE' --out $out --category Textures --formats png,bmp,jpeg
```

The verb's grammar is `export <game-dir> --out <dir> [--category <X>] [--entry <Y>] [--formats raw,png,jpeg,bmp,dds] [--no-manifest] [--dry-run] [--search <text>]`; there are no `--png`/`--bmp`/`--jpeg` flags.

Expected: the run reports 1,703 textures written for each of the three formats. Every entry decodes, so expect no decode-failure notes. The count is the thing to check here: the pre-change baseline recorded 1,703 PNGs in 13.8 s, so a large regression in time means a codec problem, not a slower machine. Be aware the PNG path is expected to be *slower* than that baseline now — `PngWriter` compresses with `ZLibStream(CompressionLevel.SmallestSize)`, and the PNG-only export was measured at ~36 s against the baseline's 13.8 s, about 2.6×. That trade, and the `CompressionLevel.Optimal` alternative (2.3× faster, 1.07% larger), is recorded in `docs/formats/txfl.md`; it is a known characteristic of the BCL writer, not a defect to fix here. `--no-manifest` is deliberately not passed, so the manifest still gates on a read.

Write the output to `$env:TEMP` and delete it when you are done. The game directory is read-only and must not be touched.

- [ ] **Step 4: Record the swap and its evidence in the docs**

Four edits, all required by `AGENTS.md`'s rule that findings land in `docs/` with provenance:

1. **`docs/formats/txfl.md`** — add a section covering: which library encodes what now (PNG `PngWriter`, BMP and JPEG `StbImageWriteSharp`, both Public Domain, no native binaries), why ImageSharp was removed (the Six Labors Split License, and v3 not being redistributable), that PNG is verified by the independent `TestPngReader` and BMP and JPEG by the separate `StbImageSharp` port, and the measured JPEG budget from step 2 with the buffer and decoder named so it can be re-derived.
2. **`docs/formats/arc.md`** — record what the BMP writer actually emits: a 108-byte V4 `BITMAPINFOHEADER`, compression 3 (`BI_BITFIELDS`), masks `FF0000/00FF00/0000FF/FF000000`, payload BGRX, rows bottom-up. Then reconcile it with the existing note at `arc.md:180,195` that the game ships **24-bit** BMPs, and say plainly which one the game reads back without loss. That discrepancy is the point of the live check and must not be left implicit.
3. **`docs/ROADMAP.md:77` and `:147`** — they still credit ImageSharp for PNG/JPEG/BMP export. Correct them to the new writers, or delete the claim. They are in no other task's brief, so this task owns them.
4. **`docs/RESEARCH.md`** — add an index row pointing at the two sections above, so a future session finds them instead of re-deriving the encoder split.

If any of those lines has moved since this plan was written, find the text rather than the line number.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core.Tests/LiveImageExporterParityTests.cs docs/formats/txfl.md
git commit -m "test(core): verify the stb encoders against the installed game"
```

---

## Deviations from the Spec

Two, both deliberate, both recorded here so the next plan does not read the spec and assume otherwise.

1. **The test helper uses `ImageResult.FromMemory`, not `FromStream`.** The spec names `FromStream`. `StbImages.Decode` takes the encoded bytes the test already has in hand, so there is no stream to wrap, and `FromMemory` avoids the temp-file dance that `TestPngReader.Read(path)` forces on `PngRoundTripsPixelsExactly`. Both entry points are the same decoder.
2. **The JPEG budget is measured in two places, not one.** The spec's budget is a single per-channel bound. The plan measures it twice: a high-frequency worst case in Task 4 step 5, which is a quality gate on the encoder, and real game textures in Task 6 step 2, which is a gate on the data. Two numbers beat one because the first fails fast on a bad encoder and the second is what proves the encoder is right for this game.

## Final Gate

Run all of this before declaring the slice done:

- [ ] `dotnet build Gizmo86.sln -c Release` — clean, no warnings introduced.
- [ ] `dotnet test src/Gizmo86.Core.Tests` — every test passes, nothing skipped for a reason other than an absent game install.
- [ ] `git grep -n SixLabors -- src` — no output. Scoped to `src` on purpose: the guard test names the vendor in its own method names, so an unscoped grep matches it and looks like a failure.
- [ ] `dotnet list src/Gizmo86.Core/Gizmo86.Core.csproj package` — no Six Labors.
- [ ] `git status` — nothing untracked except `.superpowers/`, which is ignored.
- [ ] The live export in Task 6 step 3 produced 1,703 files per format.

## Notes for the Next Plan

Slice 1 (the catalog browser and texture previews) starts from this state. Three things it inherits and should not re-derive:

- `PngWriter.WritePng(Stream, …)` already exists, so thumbnail encoding writes straight to a `MemoryStream` with no temporary file.
- `ImageExporter` no longer validates its own arguments, because `PngWriter` does. The catalog's preview path gets PNG argument checking for free.
- `AssetFormatDetector.Detect` takes a single `ReadOnlySpan<byte> leadBytes` argument, not a `(probe, entryName)` pair. The design document's data-flow section describes it loosely; the actual signature is in `src/Gizmo86.Core/Assets/AssetFormatDetector.cs` and the folder-browser plan.
