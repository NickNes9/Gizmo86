# ARC no-change rebuild writer — implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A writer that rebuilds any Gizmo 86 `.arc` archive from its own parsed table and reproduces the original file byte-for-byte, plus a parity check that proves it.

**Architecture:** The layout is a pure function of the entry list and one per-archive block size, so it is computed and tested separately from any I/O. The writer then streams the header, payloads, zero padding, and table into a caller-supplied stream, taking payload bytes through an accessor rather than holding them in memory. A parity helper rebuilds into a temp file and compares chunk-wise, so a 509 MB archive never lands in RAM.

**Tech Stack:** .NET 9, C#, BCL only in `Gizmo86.Core`. xunit.v3 for tests. No new package references.

**Spec:** `docs/superpowers/specs/2026-09-27-arc-writer-design.md` — read it before starting; this plan argues from it and the two disagree in two places, corrected below.

## Global Constraints

- `Gizmo86.Core` stays BCL-only: no new `PackageReference`, no Avalonia, no OS-specific APIs. Works on Windows, macOS, and Linux.
- No XML doc comments (`<summary>`) anywhere in `Gizmo86.Core`. Comments explain *why*, in the existing voice — see `ArcArchiveReader.cs` and `ArcBytes.cs` for the register.
- The game installation at `D:\Games\Pitfall - TLE` is **read-only**. Never open it for write, never write a rebuilt archive beside the original, never commit game assets or archives.
- A committed rebuilt archive is a test failure, not a convenience.
- Every task ends with a green `dotnet build Gizmo86.sln` (0 warnings, 0 errors) and `dotnet test Gizmo86.sln` (0 failed).
- Commit after every task. Small commits, one concern each.

### Two decisions the design spec originally got wrong, now amended in the spec

These are constraints on the implementation, kept here so the reasoning survives with the plan.

1. **Payloads are not held in memory.** The spec first said `ArcWriteEntry` carries "payload
   content". Taken literally that buffers a whole archive — `datasets.arc` is 509 MB and
   `models.arc` 237 MB — which defeats the streaming design the spec also asks for. So `ArcWriteEntry`
   carries metadata only, and the writer receives payload bytes through
   `Func<string, Stream> openPayload`. A future authoring path passes a `MemoryStream` over a
   `byte[]`; the parity harness passes the existing `ArcArchiveReader.OpenEntry`. The writer does
   not care which, and does not dispose what it is handed.
2. **Writer input errors throw the `ArgumentException` family, not `ArcFormatException`.**
   `ArcFormatException` requires a byte `Offset`, and a writer validating its own inputs has no file
   position to report. `Program.cs` already catches `ArgumentException`, so this needs no new
   exception type and no change to any catch clause. A payload stream whose length disagrees with
   its entry's table size is such an input error, so `CopyPayload` throws `ArgumentException` as
   well: `InvalidOperationException` is the intuitive choice, but Task 4's catch filter does not
   list it, where it would surface as an unhandled stack trace instead of a message.

---

### Task 1: `ArcArchiveLayout` — the placement rule as a pure function

The risky part of this ticket is the arithmetic, and it needs no I/O to test. Get it exactly right here.

**Files:**
- Create: `src/Gizmo86.Core/Archives/ArcWriteEntry.cs`
- Create: `src/Gizmo86.Core/Archives/ArcArchiveLayout.cs`
- Create: `src/Gizmo86.Core.Tests/ArcArchiveLayoutTests.cs`
- Modify: `src/Gizmo86.Core/Archives/ArcArchiveReader.cs` — promote `MaximumNameLength` from
  `private` to `public`, so the writer's name-length cap and the reader's actual limit cannot
  drift apart. `HeaderLength` and `MinimumRecordLength` are already public for the same reason.

**Interfaces:**
- Consumes: nothing. Standalone.
- Produces:
  ```csharp
  public sealed record ArcWriteEntry(string Name, long Size, uint StoredCrc, long StoredTimestamp);

  public sealed record ArcLayoutEntry(long Offset, long Size);
  public sealed record ArcLayout(IReadOnlyList<ArcLayoutEntry> Entries, long TableOffset, long Length);

  public static class ArcArchiveLayout
  {
      public static ArcLayout Compute(IReadOnlyList<ArcWriteEntry> entries, int blockSize);
  }
  ```

  The result record is `ArcLayout` and the rule is the static class `ArcArchiveLayout`, following
  the data-versus-behaviour split the codebase already uses in `ArcEntry` (read model) and
  `ArcArchiveReader` (behaviour). The class name is the one the task title, the file name, and
  every call site use, and the tests bind the result with `var`, so the record is the cheaper
  name to change. Declaring both as `ArcArchiveLayout` in one file is `CS0101`.

- [ ] **Step 1: Write the failing tests for the block-size rule**

Create `src/Gizmo86.Core.Tests/ArcArchiveLayoutTests.cs`. These four cases are the whole rule; they come from the measured archives.

```csharp
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class ArcArchiveLayoutTests
{
    private static ArcWriteEntry Entry(string name, long size) => new(name, size, 0, 0);

    [Fact]
    public void ABlockSizeOfOnePacksPayloadsFromOffsetFour()
    {
        // Eleven of the fifteen real containers: animatio, characte, levels, models,
        // particle, scripts, shaders, textures, binaries, fonts, quickdat.
        var layout = ArcArchiveLayout.Compute(
            [Entry("a", 5), Entry("b", 7), Entry("c", 1)], blockSize: 1);

        Assert.Equal([4L, 9L, 16L], layout.Entries.Select(entry => entry.Offset));
        // The table follows the last payload with no trailing padding. Length is
        // 4 header + 13 payload + 4 count + 3 records of (21 + 1 name) = 87.
        Assert.Equal(17L, layout.TableOffset);
        Assert.Equal(87L, layout.Length);
    }

    [Fact]
    public void TheFirstPayloadIsAlignedTooWhichIsWhySoundsStartsAtSixtyFour()
    {
        // sounds.arc: 1,813 entries, the first of which is at 64, not 4. A writer that
        // hardcodes "first payload at 4" produces a wrong file for this archive.
        var layout = ArcArchiveLayout.Compute([Entry("a", 127), Entry("b", 155)], blockSize: 64);

        Assert.Equal([64L, 192L], layout.Entries.Select(entry => entry.Offset));
        Assert.Equal(347L, layout.TableOffset);
        Assert.Equal(395L, layout.Length);
    }

    [Fact]
    public void EachPayloadIsPaddedToTheBlockSizeAndTheLastOneIsNot()
    {
        // audiostr.arc pads every payload start to 2048, yet its table sits at 139268,
        // which roundUp(139268, 2048) = 140288 would contradict. The final payload is
        // therefore never padded.
        var layout = ArcArchiveLayout.Compute([Entry("a", 4), Entry("b", 4)], blockSize: 2048);

        Assert.Equal([2048L, 4096L], layout.Entries.Select(entry => entry.Offset));
        Assert.Equal(4100L, layout.TableOffset);
        Assert.Equal(4148L, layout.Length);
    }

    [Fact]
    public void AnEmptyEntryListHasNoTableAndNoLength()
    {
        // movies.arc is 0 bytes. A writer must reproduce that, not invent an 8-byte header.
        var layout = ArcArchiveLayout.Compute([], blockSize: 1);

        Assert.Empty(layout.Entries);
        Assert.Equal(0L, layout.TableOffset);
        Assert.Equal(0L, layout.Length);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test src\Gizmo86.Core.Tests --filter "FullyQualifiedName~ArcArchiveLayoutTests"`

Expected: FAIL — `ArcArchiveLayout` does not exist, so the build reports `CS0246` for the missing type.

- [ ] **Step 3: Add the entry model**

Create `src/Gizmo86.Core/Archives/ArcWriteEntry.cs`:

```csharp
namespace Gizmo86.Core.Archives;

// The write-side counterpart of ArcEntry. It deliberately carries no payload bytes and no
// Offset: the writer derives offsets from the block size rather than trusting a recorded
// one, because honoring recorded offsets would let a wrong layout rule pass the parity
// test. Payload bytes arrive through the writer's openPayload accessor so that a 509 MB
// archive never has to be resident in memory.
public sealed record ArcWriteEntry(
    string Name,
    long Size,
    uint StoredCrc,
    long StoredTimestamp);
```

- [ ] **Step 4: Implement the layout**

Create `src/Gizmo86.Core/Archives/ArcArchiveLayout.cs`:

```csharp
using System.Text;

namespace Gizmo86.Core.Archives;

public sealed record ArcLayoutEntry(long Offset, long Size);

public sealed record ArcLayout(
    IReadOnlyList<ArcLayoutEntry> Entries,
    long TableOffset,
    long Length);

public static class ArcArchiveLayout
{
    private const int FixedRecordBytes = 21;
    private const int CountBytes = 4;

    public static ArcLayout Compute(IReadOnlyList<ArcWriteEntry> entries, int blockSize)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (blockSize < 1)
            throw new ArgumentOutOfRangeException(nameof(blockSize), blockSize, "A block size must be at least 1.");

        // An empty archive is 0 bytes, matching movies.arc, so there is no header to
        // write and nothing to align against.
        if (entries.Count == 0)
            return new ArcLayout(Array.Empty<ArcLayoutEntry>(), 0, 0);

        var placements = new ArcLayoutEntry[entries.Count];
        var seenNames = new HashSet<string>(StringComparer.Ordinal);
        long previousEnd = 4;

        for (int index = 0; index < entries.Count; index++)
        {
            ArcWriteEntry entry = entries[index];
            ValidateName(entry.Name, index);
            ValidateSize(entry.Size, index, entry.Name);

            if (!seenNames.Add(entry.Name))
                throw new ArgumentException(
                    $"Entry {index} repeats the name '{entry.Name}', which already appears earlier in the table.",
                    nameof(entries));

            // Every payload, the first included, is aligned: sounds.arc, audiostr.arc and
            // datasets.arc all begin above 4. previousEnd is the *unpadded* end of the
            // previous payload, which is what makes the last payload's own padding
            // irrelevant.
            long offset = RoundUp(previousEnd, blockSize);
            placements[index] = new ArcLayoutEntry(offset, entry.Size);
            previousEnd = offset + entry.Size;
        }

        long tableOffset = previousEnd;

        // The reader reads each entry's offset and size as a uint32 and then rejects either
        // above int.MaxValue, so int.MaxValue — not uint.MaxValue — is the limit here. Every
        // entry offset is below tableOffset, so capping it bounds them all. Guarding at
        // uint.MaxValue would admit the whole band up to 4 GB and hand back a layout the
        // reader refuses on the first archive it is given.
        if (tableOffset > int.MaxValue)
            throw new ArgumentOutOfRangeException(
                nameof(entries),
                tableOffset,
                "The rebuilt table would start past the 2 GB the reader's 32-bit signed entry offsets can address.");

        long length = tableOffset + CountBytes;
        foreach (ArcWriteEntry entry in entries)
            length += FixedRecordBytes + Encoding.ASCII.GetByteCount(entry.Name);

        return new ArcLayout(placements, tableOffset, length);
    }

    private static long RoundUp(long value, int blockSize)
    {
        long remainder = value % blockSize;
        return remainder == 0 ? value : value + (blockSize - remainder);
    }

    // Mirrors the reader's rule so the writer cannot produce a file its own reader would
    // reject. 0x20-0x7E only: a trailing space is legal and the data contains names that
    // end in one, but control bytes and anything above 0x7E are not.
    private static void ValidateName(string name, int index)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (name.Length == 0)
            throw new ArgumentException($"Entry {index} has an empty name.", nameof(name));

        // ReadName tests for the NUL terminator *inside* its `while (name.Count <
        // MaximumNameLength)` loop, so a name of exactly MaximumNameLength characters runs
        // the loop out before its terminator is read and the reader rejects the archive. The
        // longest name the reader accepts is one shorter than the constant.
        if (name.Length >= ArcArchiveReader.MaximumNameLength)
            throw new ArgumentException(
                $"Entry {index} name is {name.Length} characters, which leaves no room for a NUL terminator within {ArcArchiveReader.MaximumNameLength} bytes.",
                nameof(name));

        foreach (char character in name)
        {
            if (character > 0x7E || character < 0x20)
                throw new ArgumentException(
                    $"Entry {index} name contains character 0x{(int)character:X2}, which is outside the printable ASCII range 0x20-0x7E.",
                    nameof(name));
        }

        // The reader refuses these as well, so accepting them would let the writer emit a
        // file its own reader rejects, and would be a path-traversal hazard the first time
        // a caller extracts entries to disk.
        if (name.Contains('/') || name.Contains('\\') || name.Contains(':') || name is "." or "..")
            throw new ArgumentException(
                $"Entry {index} name '{name}' contains a path separator or a parent-directory segment.",
                nameof(name));
    }

    private static void ValidateSize(long size, int index, string name)
    {
        if (size < 0)
            throw new ArgumentOutOfRangeException(nameof(size), size, $"Entry {index} '{name}' has a negative size.");
        if (size > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(size), size, $"Entry {index} '{name}' is {size} bytes, which does not fit in a 32-bit field.");
    }
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test src\Gizmo86.Core.Tests --filter "FullyQualifiedName~ArcArchiveLayoutTests"`

Expected: PASS, 4 tests.

- [ ] **Step 6: Add the validation tests**

Append to `ArcArchiveLayoutTests.cs`:

```csharp
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ABlockSizeBelowOneIsRejected(int blockSize)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ArcArchiveLayout.Compute([Entry("a", 1)], blockSize));
    }

    [Fact]
    public void NamesThatDifferOnlyByCaseAreAllowed()
    {
        // Ordinal, not OrdinalIgnoreCase: the reader compares names the same way, and a
        // writer that folded case would refuse a table the reader accepts.
        var layout = ArcArchiveLayout.Compute(
            [Entry("File", 1), Entry("file", 1), Entry("FILE", 1)], blockSize: 1);

        Assert.Equal(3, layout.Entries.Count);
    }

    [Fact]
    public void IdenticalNamesAreRejected()
    {
        Assert.Throws<ArgumentException>(
            () => ArcArchiveLayout.Compute([Entry("same", 1), Entry("same", 1)], blockSize: 1));
    }

    [Theory]
    [InlineData("")]
    [InlineData("bad\tname")]
    [InlineData("caf\u00e9")]
    public void NamesOutsidePrintableAsciiAreRejected(string name)
    {
        Assert.Throws<ArgumentException>(() => ArcArchiveLayout.Compute([Entry(name, 1)], blockSize: 1));
    }

    [Theory]
    [InlineData("dir/file")]
    [InlineData("dir\\file")]
    [InlineData("C:file")]
    [InlineData(".")]
    [InlineData("..")]
    public void NamesThatCouldEscapeTheArchiveRootAreRejected(string name)
    {
        // Same rule the reader enforces. A writer that allowed these would emit an archive
        // its own reader refuses, and a caller extracting entries would be one `..` away
        // from writing outside the destination.
        Assert.Throws<ArgumentException>(() => ArcArchiveLayout.Compute([Entry(name, 1)], blockSize: 1));
    }

    [Fact]
    public void ATrailingSpaceIsALegalName()
    {
        // textures.arc stores 'p_plant_mushroom_02 ' with a trailing space. Rejecting it
        // would make the writer unable to reproduce a real archive.
        var layout = ArcArchiveLayout.Compute([Entry("p_plant_mushroom_02 ", 4)], blockSize: 1);

        Assert.Equal(4L, Assert.Single(layout.Entries).Offset);
    }

    [Fact]
    public void ANegativeSizeIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ArcArchiveLayout.Compute([new ArcWriteEntry("a", -1, 0, 0)], blockSize: 1));
    }

    [Fact]
    public void ATableOffsetBeyondFourGigabytesIsRejected()
    {
        // 4 + 2 * int.MaxValue = 4294967298, three bytes past the uint32 the header can
        // hold. Refusing here is the difference between a clear error and a silently
        // wrapped table offset that produces an unreadable archive.
        var error = Assert.Throws<ArgumentOutOfRangeException>(
            () => ArcArchiveLayout.Compute([Entry("a", int.MaxValue), Entry("b", int.MaxValue)], blockSize: 1));

        Assert.Contains("2 GB", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ATableOffsetInsideTheUnsignedBandIsStillRejected()
    {
        // Entry "b" lands at 2147483648 and the table at 2147483649: past the reader's
        // int.MaxValue limit, yet inside the uint32 the header field holds. A guard at
        // uint.MaxValue let this through, so it pins the threshold the reader actually uses.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ArcArchiveLayout.Compute([Entry("a", int.MaxValue - 3), Entry("b", 1)], blockSize: 1));
    }

    [Fact]
    public void ANameTooLongForTheReadersTerminatorCheckIsRejected()
    {
        // The longest real name is 32 characters (textures.arc), so nothing in the game
        // reaches this. The writer still has to refuse it, or it emits an archive its own
        // reader rejects with "not NUL-terminated within 1024 bytes".
        var name = new string('a', ArcArchiveReader.MaximumNameLength);

        Assert.Throws<ArgumentException>(() => ArcArchiveLayout.Compute([Entry(name, 1)], blockSize: 1));
    }

    [Fact]
    public void TheLongestNameTheReaderAcceptsIsAllowed()
    {
        // One shorter than the cap is still legal, so the check cannot be off by one the
        // other way.
        var name = new string('a', ArcArchiveReader.MaximumNameLength - 1);

        var layout = ArcArchiveLayout.Compute([Entry(name, 1)], blockSize: 1);

        Assert.Equal(4L, Assert.Single(layout.Entries).Offset);
    }

    [Fact]
    public void ANullNameIsRejected()
    {
        Assert.Throws<ArgumentNullException>(
            () => ArcArchiveLayout.Compute([new ArcWriteEntry(null!, 1, 0, 0)], blockSize: 1));
    }
```

- [ ] **Step 7: Run the tests**

Run: `dotnet test src\Gizmo86.Core.Tests --filter "FullyQualifiedName~ArcArchiveLayoutTests"`

Expected: PASS, 23 tests.

- [ ] **Step 8: Build and commit**

Run: `dotnet build Gizmo86.sln --nologo`

Expected: `Build succeeded.` with `0 Warning(s)` and `0 Error(s)`.

```bash
git add src/Gizmo86.Core/Archives/ArcWriteEntry.cs src/Gizmo86.Core/Archives/ArcArchiveLayout.cs src/Gizmo86.Core/Archives/ArcArchiveReader.cs src/Gizmo86.Core.Tests/ArcArchiveLayoutTests.cs
git commit -m "Add the ARC payload placement rule as a pure function"
```

---

### Task 2: `ArcArchiveWriter` — stream a complete archive

**Files:**
- Create: `src/Gizmo86.Core/Archives/ArcArchiveWriter.cs`
- Create: `src/Gizmo86.Core.Tests/ArcArchiveWriterTests.cs`

**Interfaces:**
- Consumes: `ArcWriteEntry` and `ArcArchiveLayout.Compute` from Task 1.
- Produces:
  ```csharp
  public static class ArcArchiveWriter
  {
      public static ArcLayout Write(
          Stream destination,
          IReadOnlyList<ArcWriteEntry> entries,
          int blockSize,
          Func<string, Stream> openPayload);
  }
  ```
  `openPayload` is called once per entry, in table order, and must return a readable stream
  positioned at the payload's first byte. The writer disposes nothing it was handed; the
  caller owns the returned streams.

- [ ] **Step 1: Write the failing round-trip test**

Create `src/Gizmo86.Core.Tests/ArcArchiveWriterTests.cs`. The writer's output is always checked by reading it back with the real reader, so a test cannot pass on a plausible-looking byte array.

```csharp
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class ArcArchiveWriterTests
{
    private static byte[] Rebuild(
        IReadOnlyList<(string Name, byte[] Payload)> items,
        int blockSize,
        uint crc = 0,
        long timestamp = 0,
        int maxReadSize = 0)
    {
        var entries = items
            .Select(item => new ArcWriteEntry(item.Name, item.Payload.Length, crc, timestamp))
            .ToArray();
        var payloads = items.ToDictionary(item => item.Name, item => item.Payload, StringComparer.Ordinal);

        using var destination = new MemoryStream();
        ArcArchiveWriter.Write(
            destination,
            entries,
            blockSize,
            name => maxReadSize > 0
                ? new ChunkedStream(new MemoryStream(payloads[name], writable: false), maxReadSize)
                : new MemoryStream(payloads[name], writable: false));

        return destination.ToArray();
    }

    // Returns at most maxReadSize bytes per Read.
    //
    // This exists because MemoryStream.Read returns exactly min(count, remaining), so on a
    // plain MemoryStream `read` and `wanted` are the same value on every iteration. A writer
    // that wrote `wanted` bytes instead of `read`, or advanced `copied` by `wanted`, is then
    // indistinguishable from a correct one -- no payload size exposes it. The parity harness
    // feeds the writer reader-backed substream views, which do return short reads, so the
    // tests exercising the copy loop have to supply them too or they test nothing.
    private sealed class ChunkedStream(Stream inner, int maxReadSize) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            inner.Read(buffer, offset, Math.Min(count, maxReadSize));

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public void WritesAnArchiveTheReaderReadsBackIdentically()
    {
        byte[] bytes = Rebuild(
            [("first.bin", "alpha"u8.ToArray()), ("second.bin", "beta!"u8.ToArray())],
            blockSize: 1,
            crc: 0xDEADBEEF,
            timestamp: 1234567890123);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");

        Assert.Equal(2, archive.Entries.Count);
        Assert.Equal(["first.bin", "second.bin"], archive.Entries.Select(entry => entry.Name));
        Assert.Equal([4L, 9L], archive.Entries.Select(entry => entry.Offset));
        Assert.Equal([5L, 5L], archive.Entries.Select(entry => entry.Size));
        Assert.Equal([0xDEADBEEFu, 0xDEADBEEFu], archive.Entries.Select(entry => entry.StoredCrc));
        Assert.Equal([1234567890123L, 1234567890123L], archive.Entries.Select(entry => entry.StoredTimestamp));
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `dotnet test src\Gizmo86.Core.Tests --filter "FullyQualifiedName~ArcArchiveWriterTests"`

Expected: FAIL — `ArcArchiveWriter` does not exist, so the build reports `CS0246`.

- [ ] **Step 3: Implement the writer**

Create `src/Gizmo86.Core/Archives/ArcArchiveWriter.cs`:

```csharp
using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Archives;

public static class ArcArchiveWriter
{
    // Contract for openPayload: the stream it returns must contain exactly Size bytes of
    // that entry's payload, and nothing else. Both halves of that are the caller's to
    // guarantee -- a stream positioned mid-buffer, or one carrying the next entry's bytes
    // behind the payload, fails the length check or trips the over-long lookahead.
    //
    // Contract for destination: it must be positioned at 0. Write is streaming and never
    // reads the destination's position, so it cannot check this, and appending to a
    // non-empty stream produces a corrupt file with no error. Write to a fresh file, or
    // truncate first.
    public static ArcLayout Write(
        Stream destination,
        IReadOnlyList<ArcWriteEntry> entries,
        int blockSize,
        Func<string, Stream> openPayload)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(openPayload);
        if (!destination.CanWrite)
            throw new ArgumentException("The destination stream must be writable.", nameof(destination));

        // Validated and laid out before a single byte is written, so invalid metadata cannot
        // leave a half-written archive behind. A payload that disagrees with its own table
        // size is a different case and is only detectable mid-copy, so it can: the
        // destination holds a header and a partial payload with no table, which the reader
        // rejects rather than misreads. Writing over an existing .arc is Task 4's problem.
        ArcLayout layout = ArcArchiveLayout.Compute(entries, blockSize);
        if (entries.Count == 0)
            return layout;

        // One copy buffer for the whole archive. Allocated per entry it is 64 KiB zeroed
        // once per entry, and the cost is driven by the entry count alone: scripts.arc's
        // 3,584 entries would spend 224 MiB of Gen0 traffic zeroing buffers, whatever its
        // payloads happen to weigh. The file itself is 1,452,829 bytes.
        byte[] buffer = new byte[64 * 1024];

        // The table offset is known from the sizes alone, so the header is written first
        // and the destination is never required to be seekable. `position` is tracked
        // here rather than read from the stream, which cannot report one.
        WriteUInt32(destination, (uint)layout.TableOffset);
        long position = 4;

        for (int index = 0; index < entries.Count; index++)
        {
            ArcWriteEntry entry = entries[index];
            long offset = layout.Entries[index].Offset;

            // Zero padding up to the aligned start. Measured across all 825,102 padding
            // bytes in the four padded archives, every one of them is zero.
            WriteZeros(destination, offset - position);
            position = offset;

            // Deliberately not disposed: openPayload's streams belong to the caller, and
            // the parity harness hands back reader-backed views over a stream it owns.
            Stream? payload = openPayload(entry.Name);
            if (payload is null)
                throw new ArgumentException($"openPayload returned null for entry '{entry.Name}'.", nameof(openPayload));
            if (!payload.CanRead)
                throw new ArgumentException($"openPayload returned an unreadable stream for entry '{entry.Name}'.", nameof(openPayload));

            CopyPayload(payload, destination, entry, buffer);
            position += entry.Size;
        }

        // No trailing padding: in all fifteen populated containers the table begins at the
        // exact end of the last payload.
        WriteTable(destination, entries, layout);
        return layout;
    }

    private static void WriteTable(Stream destination, IReadOnlyList<ArcWriteEntry> entries, ArcLayout layout)
    {
        WriteUInt32(destination, (uint)entries.Count);

        for (int index = 0; index < entries.Count; index++)
        {
            ArcWriteEntry entry = entries[index];
            ArcLayoutEntry placement = layout.Entries[index];

            // Field order is crc, offset, size, then the NUL-terminated name, then a
            // trailing int64 timestamp. Getting this order wrong yields a file the reader
            // rejects, which is why the reader's order is mirrored literally here.
            WriteUInt32(destination, entry.StoredCrc);
            WriteUInt32(destination, (uint)placement.Offset);
            WriteUInt32(destination, (uint)placement.Size);
            destination.Write(Encoding.ASCII.GetBytes(entry.Name));
            destination.WriteByte(0);
            WriteInt64(destination, entry.StoredTimestamp);
        }
    }

    // Copies exactly the declared size and refuses a payload that is longer or shorter.
    // The layout has already reserved this many bytes, so a mismatch would push every
    // following offset out of step with the table and the parity gate would report a
    // difference hundreds of megabytes from its cause.
    //
    // `buffer` is owned by Write and shared across entries, which is safe only because
    // Stream.Write is synchronous: the bytes are consumed before this method returns, so
    // nothing can read the buffer again. Write's per-entry loop must therefore stay
    // sequential -- parallelising it, or switching to CopyToAsync or a pooled rental, puts
    // two callers on one buffer and corrupts the output nondeterministically.
    private static void CopyPayload(Stream source, Stream destination, ArcWriteEntry entry, byte[] buffer)
    {
        long copied = 0;

        while (copied < entry.Size)
        {
            int wanted = (int)Math.Min(buffer.Length, entry.Size - copied);
            int read = source.Read(buffer, 0, wanted);
            if (read <= 0)
                // A literal, not nameof: CopyPayload has no openPayload parameter to bind
                // to. It names the real parameter of Write, so a reader can correlate it
                // with the call site even though the messages above do not repeat it.
                throw new ArgumentException(
                    $"Entry '{entry.Name}' declares {entry.Size} byte(s) but its payload ended after {copied}.",
                    "openPayload");

            destination.Write(buffer, 0, read);
            copied += read;
        }

        // One byte of lookahead: without it a payload longer than the table says is
        // silently truncated instead of reported. This reads from whatever the caller
        // returned, so it is only meaningful when that stream's remaining length is
        // exactly Size -- which is what Write's contract requires. Against a stream with
        // trailing bytes it fails closed rather than writing a wrong archive.
        if (source.Read(buffer, 0, 1) > 0)
            throw new ArgumentException(
                $"Entry '{entry.Name}' declares {entry.Size} byte(s) but its payload is longer.",
                "openPayload");
    }

    private static void WriteZeros(Stream destination, long count)
    {
        // Written in chunks rather than one allocation sized to the whole gap, which for
        // a 4096-byte block size would be a wasteful buffer per entry.
        Span<byte> zeros = stackalloc byte[1024];
        zeros.Clear();
        while (count > 0)
        {
            int chunk = (int)Math.Min(zeros.Length, count);
            destination.Write(zeros[..chunk]);
            count -= chunk;
        }
    }

    private static void WriteUInt32(Stream destination, uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        destination.Write(buffer);
    }

    private static void WriteInt64(Stream destination, long value)
    {
        Span<byte> buffer = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(buffer, value);
        destination.Write(buffer);
    }
}
```

- [ ] **Step 4: Run the test to verify it passes**

Run: `dotnet test src\Gizmo86.Core.Tests --filter "FullyQualifiedName~ArcArchiveWriterTests"`

Expected: PASS, 1 test.

- [ ] **Step 5: Add the block-size and boundary tests**

Append to `ArcArchiveWriterTests.cs`:

```csharp
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(64)]
    [InlineData(2048)]
    [InlineData(4096)]
    public void EveryBlockSizeProducesAnArchiveTheReaderAccepts(int blockSize)
    {
        byte[] bytes = Rebuild(
            [("a", new byte[3]), ("b", new byte[7]), ("c", new byte[1])],
            blockSize);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");

        Assert.Equal(3, archive.Entries.Count);
        Assert.Equal(archive.Length, bytes.LongLength);
        Assert.Equal(archive.Entries[^1].Offset + archive.Entries[^1].Size, (long)archive.Header.TableOffset);
    }

    [Fact]
    public void ABlockSizeLargerThanThePayloadStillRoundTrips()
    {
        // audiostr.arc pads every entry to 2048 and holds only 68 four-byte payloads, so
        // padding dominates its file. This is the case where a writer that forgets the
        // first-payload alignment would look plausible and still be wrong.
        byte[] bytes = Rebuild([("a", new byte[4]), ("b", new byte[4])], blockSize: 2048);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");

        Assert.Equal([2048L, 4096L], archive.Entries.Select(entry => entry.Offset));
    }

    [Fact]
    public void APayloadEndingExactlyOnABlockBoundaryGetsNoPadding()
    {
        byte[] bytes = Rebuild([("a", new byte[4]), ("b", new byte[4])], blockSize: 4);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");

        Assert.Equal([4L, 8L], archive.Entries.Select(entry => entry.Offset));
    }

    [Fact]
    public void AnEmptyEntryListWritesNoBytes()
    {
        // movies.arc is 0 bytes; an 8-byte header-only file would not match it.
        Assert.Empty(Rebuild([], blockSize: 1));
    }

    [Fact]
    public void APayloadLargerThanTheCopyBufferIsCopiedIntact()
    {
        // The copy loop is the one piece of nontrivial streaming logic in the writer, and
        // it is the path 509 MB of real game data takes. With payloads of at most 22 bytes
        // every other test in this file runs that loop exactly once, leaving the
        // Math.Min clamp, the `copied` accumulation, and the lookahead re-reading the
        // shared buffer entirely uncovered. 200,000 bytes spans three full 64 KiB passes
        // plus a partial one, and maxReadSize forces a short read on every iteration --
        // without it read == wanted always, and a writer that writes `wanted` bytes
        // instead of `read` then passes every other test in this file. That one mutation
        // is what maxReadSize exists to catch. Two more it also exposes, `copied += wanted`
        // and a dropped clamp, were already caught before it existed, by the short- and
        // long-payload tests: they call Write directly and assert a throw, and each
        // mutation stops one of them throwing. Only the first needed this fix.
        byte[] payload = new byte[200_000];
        Random.Shared.NextBytes(payload);

        byte[] bytes = Rebuild([("big", payload)], blockSize: 4096, maxReadSize: 1021);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");
        Assert.Equal(payload, ReadPayload(bytes, archive.Entries[0]));
    }

    [Fact]
    public void SeveralPayloadsLargerThanTheCopyBufferEachRoundTrip()
    {
        // The copy buffer is shared across the whole archive, so one large entry is not the
        // real shape -- an archive with several is. The two sizes differ, both exceed 64 KiB,
        // and neither is a multiple of the buffer size, so bytes written under the wrong
        // entry, or a buffer reused out of order, cannot pass.
        //
        // Note that CopyPayload retaining the buffer cannot corrupt anything: each entry's
        // bytes reach the destination before the next entry's first read, and only a
        // destination that retains the buffer past Write's return could observe a stale
        // one. That invariant is structural, so no test can express it. What this covers is
        // cross-entry reuse, which a single-entry test cannot: with one entry there is
        // nothing for the buffer to be out of step with.
        byte[] first = new byte[70_000];
        byte[] second = new byte[150_000];
        Random.Shared.NextBytes(first);
        Random.Shared.NextBytes(second);

        byte[] bytes = Rebuild([("a", first), ("b", second)], blockSize: 4096, maxReadSize: 1021);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");
        Assert.Equal(["a", "b"], archive.Entries.Select(entry => entry.Name));
        Assert.Equal(first, ReadPayload(bytes, archive.Entries[0]));
        Assert.Equal(second, ReadPayload(bytes, archive.Entries[1]));
    }

    [Fact]
    public void AZeroSizeEntryIsWrittenAndReadsBack()
    {
        // A size of 0 is legal in the format: offset and size both read back as 0 and the
        // entry still occupies a table record.
        byte[] bytes = Rebuild([("empty", [])], blockSize: 1);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");
        ArcEntry entry = Assert.Single(archive.Entries);
        Assert.Equal(0, entry.Size);
        Assert.Empty(ReadPayload(bytes, entry));
    }

    [Fact]
    public void AZeroSizeEntryWithANonEmptyPayloadIsRejected()
    {
        // Pins the lookahead for the size-0 case specifically. Skipping the copy loop
        // entirely when Size is 0 looks like a free micro-optimisation, and it would
        // silently drop this validation: nothing else in the suite objects, because every
        // other zero-size path has an empty payload to begin with.
        var error = Assert.Throws<ArgumentException>(
            () => ArcArchiveWriter.Write(
                new MemoryStream(),
                [new ArcWriteEntry("empty", 0, 0, 0)],
                blockSize: 1,
                openPayload: _ => new MemoryStream([1, 2, 3])));

        Assert.Contains("declares 0 byte(s)", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnreadablePayloadStreamIsRejected()
    {
        // Without an explicit guard this surfaces NotSupportedException from Stream.Read,
        // which is absent from Program.cs's catch filter, so it would escape `arc rebuild`
        // as an unhandled stack trace instead of the message the CLI exists to print. A
        // write-only FileStream is the realistic shape: MemoryStream cannot be made
        // unreadable because its CanRead is get-only.
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            using var writeOnly = new FileStream(path, FileMode.Create, FileAccess.Write);
            using var destination = new MemoryStream();

            var error = Assert.Throws<ArgumentException>(
                () => ArcArchiveWriter.Write(
                    destination,
                    [new ArcWriteEntry("blob", 3, 0, 0)],
                    blockSize: 1,
                    openPayload: _ => writeOnly));

            Assert.Contains("unreadable stream", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(21)]
    [InlineData(22)]
    public void RecordSizeIsTwentyOnePlusTheNameLength(int nameLength)
    {
        string name = new('n', nameLength);
        byte[] one = Rebuild([(name, new byte[1])], blockSize: 1);

        // 4 header + 1 payload + 4 count + (21 + nameLength) record.
        Assert.Equal(4 + 1 + 4 + 21 + nameLength, one.Length);
    }

    [Fact]
    public void APayloadContainingZeroBytesSurvivesIntact()
    {
        // The layout is all zeros, so this proves a zero byte in a payload is never
        // mistaken for padding or for a NUL name terminator.
        byte[] payload = [0x00, 0xFF, 0x00, 0x41, 0x00];
        byte[] bytes = Rebuild([("blob", payload)], blockSize: 1);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");
        Assert.Equal(payload, ReadPayload(bytes, archive.Entries[0]));
    }

    [Fact]
    public void APayloadShorterThanItsTableSizeIsRejected()
    {
        // The layout reserved five bytes for 'blob'. A three-byte payload would leave the
        // table pointing at bytes that belong to the next entry.
        var error = Assert.Throws<ArgumentException>(
            () => ArcArchiveWriter.Write(
                new MemoryStream(),
                [new ArcWriteEntry("blob", 5, 0, 0)],
                blockSize: 1,
                openPayload: _ => new MemoryStream([1, 2, 3])));

        Assert.Contains("declares 5 byte(s)", error.Message, StringComparison.Ordinal);
        Assert.Contains("ended after 3", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void APayloadLongerThanItsTableSizeIsRejectedRatherThanTruncated()
    {
        var error = Assert.Throws<ArgumentException>(
            () => ArcArchiveWriter.Write(
                new MemoryStream(),
                [new ArcWriteEntry("blob", 2, 0, 0)],
                blockSize: 1,
                openPayload: _ => new MemoryStream([1, 2, 3, 4])));

        Assert.Contains("declares 2 byte(s)", error.Message, StringComparison.Ordinal);
        Assert.Contains("longer", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWriterDoesNotDisposeCallerOwnedPayloadStreams()
    {
        // The parity harness hands back reader-backed views over a stream it owns;
        // disposing one here would close a stream the caller still needs.
        using var destination = new MemoryStream();
        using var payload = new MemoryStream([1, 2, 3]);

        ArcArchiveWriter.Write(
            destination,
            [new ArcWriteEntry("blob", 3, 0, 0)],
            blockSize: 1,
            openPayload: _ => payload);

        Assert.True(payload.CanRead);
    }

    private static byte[] ReadPayload(byte[] archiveBytes, ArcEntry entry)
    {
        using var source = new MemoryStream(archiveBytes);
        using Stream payload = new ArcArchiveReader(source).OpenEntry(entry);
        using var copy = new MemoryStream();
        payload.CopyTo(copy);
        return copy.ToArray();
    }
```

- [ ] **Step 6: Run the writer tests**

Run: `dotnet test src\Gizmo86.Core.Tests --filter "FullyQualifiedName~ArcArchiveWriterTests"`

Expected: PASS, 22 tests — 13 `[Fact]` plus 9 `[Theory]` cases (5 + 4).

- [ ] **Step 7: Build and commit**

Run: `dotnet build Gizmo86.sln --nologo`

Expected: `0 Warning(s)`, `0 Error(s)`.

```bash
git add src/Gizmo86.Core/Archives/ArcArchiveWriter.cs src/Gizmo86.Core.Tests/ArcArchiveWriterTests.cs
git commit -m "Write a complete ARC archive: header, payloads, padding, table"
```

---

### Task 3: `ArcRebuildParity` — the milestone gate

**Files:**
- Create: `src/Gizmo86.Core/Archives/ArcRebuildParity.cs`
- Create: `src/Gizmo86.Core.Tests/ArcRebuildParityTests.cs`

**Interfaces:**
- Consumes: `ArcArchiveWriter.Write` (Task 2), `ArcArchiveReader` (existing).
- Produces:
  ```csharp
  public sealed record ArcRebuildResult(
      bool IsIdentical,
      long OriginalLength,
      long RebuiltLength,
      int EntryCount,
      int BlockSize,
      long? FirstDifference);

  public static class ArcRebuildParity
  {
      public static ArcRebuildResult Verify(Stream original, int blockSize);
  }
  ```
  `Verify` reads `original` with `ArcArchiveReader`, builds the write entries from the parsed
  metadata, takes payload bytes from the same reader, and compares. `FirstDifference` is the
  offset of the first byte that differs — the shared prefix is always compared first, so a
  wrong block size reports offset 0 rather than a length boundary — and `null` only when the
  two files are byte-identical.

- [ ] **Step 1: Write the failing tests**

Create `src/Gizmo86.Core.Tests/ArcRebuildParityTests.cs`. A hand-built archive is the only way to test the failure path, because a correctly written archive is trivially identical.

```csharp
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class ArcRebuildParityTests
{
    [Fact]
    public void AHandBuiltArchiveRebuildsIdentically()
    {
        // A hand-built archive that must rebuild byte-identically has to be exactly what
        // the writer produces at blockSize 2048. The writer lays alpha at roundUp(4, 2048)
        // = 2048, beta at roundUp(2053, 2048) = 4096, and the table at 4100. The header is
        // the byte offset of the table, not of the first payload: earlier drafts put
        // U32(4096) here with a 4092 pad, pointing the reader at "alpha" itself, which
        // decodes as an entry count of 1,752,198,241 and is rejected before parity runs.
        byte[] original = ArcBytes.Concat(
            ArcBytes.U32(4100),
            new byte[2044],                       // padding to blockSize 2048, alpha at 2048
            "alpha"u8.ToArray(),
            new byte[2043],                       // padding to the second payload
            "beta"u8.ToArray(),
            ArcBytes.I32(2),
            ArcBytes.U32(0x11223344),
            ArcBytes.I32(2048),
            ArcBytes.I32(5),
            ArcBytes.AsciiZ("alpha"),
            ArcBytes.I64(99),
            ArcBytes.U32(0x55667788),
            ArcBytes.I32(4096),
            ArcBytes.I32(4),
            ArcBytes.AsciiZ("beta"),
            ArcBytes.I64(100));

        var result = ArcRebuildParity.Verify(new MemoryStream(original), blockSize: 2048);

        Assert.True(result.IsIdentical, $"first difference at {result.FirstDifference}");
        Assert.Equal(original.Length, result.OriginalLength);
        Assert.Equal(2, result.EntryCount);
        Assert.Null(result.FirstDifference);
    }

    [Fact]
    public void AnEmptyArchiveRebuildsToZeroBytes()
    {
        var result = ArcRebuildParity.Verify(new MemoryStream(), blockSize: 1);

        Assert.True(result.IsIdentical);
        Assert.Equal(0, result.EntryCount);
        Assert.Equal(0, result.OriginalLength);
    }

    [Fact]
    public void TheWrongBlockSizeIsReportedAsADifference()
    {
        // The point of the gate: a writer fed the wrong block size must not pass silently.
        // The original is a valid blockSize-64 archive: alpha at roundUp(4, 64) = 64, table
        // at 69, and the header names the table offset (69), never the payload offset. The
        // same header-field slip as the ident test would point the reader at "alpha" and
        // decode it as a billion-entry table instead of exercising the gate.
        byte[] original = ArcBytes.Concat(
            ArcBytes.U32(69),
            new byte[60],
            "alpha"u8.ToArray(),
            ArcBytes.I32(1),
            ArcBytes.U32(0),
            ArcBytes.I32(64),
            ArcBytes.I32(5),
            ArcBytes.AsciiZ("alpha"),
            ArcBytes.I64(0));

        var result = ArcRebuildParity.Verify(new MemoryStream(original), blockSize: 1);

        Assert.False(result.IsIdentical);

        // The table offset is the first thing written and it is wrong, so the gate must
        // say 0. Reporting the length boundary instead would point 30 bytes past the
        // cause and hide which change broke the file.
        Assert.Equal(0L, result.FirstDifference);
    }

    [Fact]
    public void TrailingBytesAfterTheTableAreReportedRatherThanIgnored()
    {
        // The reader stops at the end of the last record, so a file with three extra
        // bytes still parses cleanly. The gate has to notice, or a future writer could
        // pad an archive and every live parity test would still pass.
        byte[] valid = BuildValidArchive();
        byte[] withTrailer = [.. valid, 0xDE, 0xAD, 0xBE];

        var result = ArcRebuildParity.Verify(new MemoryStream(withTrailer), blockSize: 1);

        Assert.False(result.IsIdentical);
        Assert.Equal(valid.Length + 3, result.OriginalLength);
        Assert.Equal(valid.Length, result.RebuiltLength);
        Assert.Equal((long?)valid.Length, result.FirstDifference);
    }

    private static byte[] BuildValidArchive()
    {
        var payloads = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["alpha"] = "alpha"u8.ToArray(),
            ["gamma"] = "gamma"u8.ToArray(),
        };

        using var destination = new MemoryStream();
        ArcArchiveWriter.Write(
            destination,
            [new ArcWriteEntry("alpha", 5, 0, 0), new ArcWriteEntry("gamma", 5, 0, 0)],
            blockSize: 1,
            openPayload: name => new MemoryStream(payloads[name], writable: false));

        return destination.ToArray();
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test src\Gizmo86.Core.Tests --filter "FullyQualifiedName~ArcRebuildParityTests"`

Expected: FAIL — `ArcRebuildParity` does not exist, so the build reports `CS0246`.

- [ ] **Step 3: Implement parity**

Create `src/Gizmo86.Core/Archives/ArcRebuildParity.cs`:

```csharp
namespace Gizmo86.Core.Archives;

public sealed record ArcRebuildResult(
    bool IsIdentical,
    long OriginalLength,
    long RebuiltLength,
    int EntryCount,
    int BlockSize,
    long? FirstDifference);

public static class ArcRebuildParity
{
    private const int CompareChunkBytes = 64 * 1024;

    public static ArcRebuildResult Verify(Stream original, int blockSize)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (!original.CanRead || !original.CanSeek)
            throw new ArgumentException("The original stream must be readable and seekable.", nameof(original));

        var reader = new ArcArchiveReader(original);
        ArcArchive archive = reader.Read();

        var entries = new ArcWriteEntry[archive.Entries.Count];
        for (int index = 0; index < entries.Length; index++)
        {
            ArcEntry entry = archive.Entries[index];
            entries[index] = new ArcWriteEntry(entry.Name, entry.Size, entry.StoredCrc, entry.StoredTimestamp);
        }

        // The writer's accessor is keyed by name but the reader's OpenEntry takes the
        // parsed entry, so the mapping is built once. It cannot lose an entry to a
        // collision: the reader rejects a repeated name with ArcDuplicateEntryException
        // while parsing, so the table it hands back holds each name exactly once, and
        // ArcArchiveLayout enforces the same rule on the write side. First-wins would
        // still be the wrong choice if either side ever stopped checking, so the reader's
        // guarantee is what this map rests on, not the fifteen-container survey at
        // docs/formats/arc.md:176 (16,322 entries, no duplicate name within any one
        // archive).
        var byName = new Dictionary<string, ArcEntry>(StringComparer.Ordinal);
        foreach (ArcEntry entry in archive.Entries)
            byName.TryAdd(entry.Name, entry);

        // The rebuild goes to a temp file rather than a MemoryStream: datasets.arc is
        // 509 MB and models.arc 237 MB, so buffering the rebuild would be a ~750 MB
        // allocation on a live run. DeleteOnClose clears the file however this method
        // exits, including on a mismatch or an exception.
        string tempPath = Path.Combine(Path.GetTempPath(), $"gizmo86-rebuild-{Guid.NewGuid():N}.arc");
        using var rebuilt = new FileStream(
            tempPath,
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None,
            CompareChunkBytes,
            FileOptions.DeleteOnClose);

        ArcArchiveWriter.Write(rebuilt, entries, blockSize, name => reader.OpenEntry(byName[name]));
        long rebuiltLength = rebuilt.Length;

        // The same handle is rewound by Compare rather than reopened: DeleteOnClose has
        // already unlinked the path by the time a second FileStream could open it.
        long? firstDifference = Compare(original, rebuilt, archive.Length, rebuiltLength);

        return new ArcRebuildResult(
            firstDifference is null,
            archive.Length,
            rebuiltLength,
            entries.Length,
            blockSize,
            firstDifference);
    }

    // Returns null when the two streams are identical, otherwise the offset of the first
    // byte that differs. A bare "not equal" is useless when the difference is one byte at
    // 509 MB, so the offset is the whole point of this method.
    private static long? Compare(Stream original, Stream rebuilt, long originalLength, long rebuiltLength)
    {
        byte[] left = new byte[CompareChunkBytes];
        byte[] right = new byte[CompareChunkBytes];
        long common = Math.Min(originalLength, rebuiltLength);
        long position = 0;

        // The common prefix is compared even when the lengths differ. A wrong block size
        // usually disagrees in the very first header byte, and reporting the length
        // boundary instead would send the reader 500 MB past the actual cause.
        while (position < common)
        {
            int wanted = (int)Math.Min(CompareChunkBytes, common - position);
            original.Position = position;
            rebuilt.Position = position;
            ReadExactly(original, left, wanted);
            ReadExactly(rebuilt, right, wanted);

            for (int index = 0; index < wanted; index++)
            {
                if (left[index] != right[index])
                    return position + index;
            }

            position += wanted;
        }

        // Identical over the shared range: the only difference is that one side has
        // bytes the other does not, so the divergence starts at the end of the shorter.
        return originalLength == rebuiltLength ? null : common;
    }

    private static void ReadExactly(Stream source, byte[] buffer, int count)
    {
        int read = 0;
        while (read < count)
        {
            int chunk = source.Read(buffer, read, count - read);
            if (chunk <= 0)
                throw new EndOfStreamException($"Expected {count} byte(s) at offset {source.Position} but the stream ended.");
            read += chunk;
        }
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test src\Gizmo86.Core.Tests --filter "FullyQualifiedName~ArcRebuildParityTests"`

Expected: PASS, 4 tests.

- [ ] **Step 5: Build and commit**

Run: `dotnet build Gizmo86.sln --nologo`

Expected: `0 Warning(s)`, `0 Error(s)`.

```bash
git add src/Gizmo86.Core/Archives/ArcRebuildParity.cs src/Gizmo86.Core.Tests/ArcRebuildParityTests.cs
git commit -m "Add the rebuild parity gate with first-difference reporting"
```

---

### Task 4: `gizmo86 arc rebuild` CLI verb

**Files:**
- Modify: `src/Gizmo86.Cli/Program.cs` — add the dispatch arm, the usage line, and the `Rebuild` local function.
- Modify: `README.md:17-19` — add the new command to the run examples.

**Interfaces:**
- Consumes: `ArcRebuildParity.Verify` (Task 3).
- Produces: `gizmo86 arc rebuild <archive> --block-size <n>`, and `gizmo86 arc rebuild <data-directory>` for the whole-directory sweep.

- [ ] **Step 1: Write the failing test**

There is no CLI test project, so this task is verified by running the published behaviour rather than by a unit test. Do not add a test project for one verb; the parity gate itself is covered in Task 3 and Task 5.

Run: `dotnet run --project src\Gizmo86.Cli -- arc rebuild 'D:\Games\Pitfall - TLE\Game\data\fonts.arc' --block-size 1`

Expected: FAIL — the current `Program.cs` has no `rebuild` arm, so it prints the usage block and exits 2.

- [ ] **Step 2: Add the dispatch arm and usage line**

In `src/Gizmo86.Cli/Program.cs`, add after the existing `arc verify` arm (line 16) and before the usage block:

```csharp
if (args.Length == 3 && string.Equals(args[0], "arc", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "rebuild", StringComparison.OrdinalIgnoreCase))
    return Rebuild(args[2]);

if (args.Length == 5 && string.Equals(args[0], "arc", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "rebuild", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[3], "--block-size", StringComparison.OrdinalIgnoreCase))
{
    // Parsed here rather than inside Rebuild so a typo reports a usage error instead of
    // surfacing as an unhandled FormatException from the top-level statement.
    if (!int.TryParse(args[4], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int requested))
    {
        Console.Error.WriteLine($"--block-size expects an integer but got '{args[4]}'.");
        return 2;
    }

    return Rebuild(args[2], requested);
}
```

And in the usage block, after the `arc verify` line:

```csharp
Console.Error.WriteLine("  gizmo86 arc rebuild <archive> [--block-size <n>]");
```

- [ ] **Step 3: Implement `Rebuild`**

Add the local function after `Verify`, before the `Quoted` helper:

```csharp
// A directory is swept with the known-good block sizes; a single archive uses the value
// given, or 1 when none is. The sweep is the hand-runnable form of the live parity test,
// and it reports any archive whose real layout disagrees with the table below, which is
// what keeps that table honest. Declared as a local function rather than a field because
// this file is top-level statements, where fields do not exist.
static int KnownBlockSizeFor(string name) => name.ToLowerInvariant() switch
{
    "audiostr.arc" => 2048,
    "datasets.arc" => 4096,
    "samples.arc" => 4,
    "sounds.arc" => 64,
    _ => 1,
};

int Rebuild(string target, int? blockSize = null)
{
    try
    {
        if (Directory.Exists(target))
        {
            var failures = new List<string>();
            int checkedCount = 0;

            foreach (string path in Directory.EnumerateFiles(target, "*.arc").OrderBy(path => path, StringComparer.Ordinal))
            {
                string name = Path.GetFileName(path)!;
                int size = blockSize ?? KnownBlockSizeFor(name);
                using var file = File.OpenRead(path);

                ArcRebuildResult result;
                try
                {
                    result = ArcRebuildParity.Verify(file, size);
                }
                catch (ArcFormatException error)
                {
                    // The four image files behind an .arc extension land here. Reporting
                    // them as skips rather than failures keeps the sweep's exit code about
                    // rebuilds, which is the only thing it can actually judge.
                    Console.WriteLine($"SKIP {name}: {error.Message}");
                    continue;
                }

                checkedCount++;
                if (result.IsIdentical)
                {
                    Console.WriteLine($"OK   {name}: {result.EntryCount} entries, {result.OriginalLength} bytes, block size {result.BlockSize}");
                }
                else
                {
                    failures.Add(name);
                    Console.WriteLine($"FAIL {name}: differs at offset {result.FirstDifference} (original {result.OriginalLength} bytes, rebuild {result.RebuiltLength} bytes, block size {result.BlockSize})");
                }
            }

            Console.WriteLine($"{checkedCount - failures.Count} of {checkedCount} archive(s) rebuild byte-for-byte in {target}");
            return failures.Count == 0 ? 0 : 1;
        }

        using var archiveFile = File.OpenRead(target);
        ArcRebuildResult single = ArcRebuildParity.Verify(archiveFile, blockSize ?? 1);

        if (single.IsIdentical)
        {
            Console.WriteLine($"{Path.GetFileName(target)}: {single.EntryCount} entries, {single.OriginalLength} bytes, rebuild is byte-for-byte identical (block size {single.BlockSize})");
            return 0;
        }

        Console.WriteLine($"{Path.GetFileName(target)}: rebuild differs at offset {single.FirstDifference} (original {single.OriginalLength} bytes, rebuild {single.RebuiltLength} bytes, block size {single.BlockSize})");
        return 1;
    }
    catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException or OverflowException)
    {
        Console.Error.WriteLine($"{target}: {error.Message}");
        return 1;
    }
}
```

- [ ] **Step 4: Verify the single-archive form**

Run: `dotnet run --project src\Gizmo86.Cli -- arc rebuild 'D:\Games\Pitfall - TLE\Game\data\fonts.arc' --block-size 1`

Expected: exit 0, and `fonts.arc: 2 entries, 18636 bytes, rebuild is byte-for-byte identical (block size 1)`.

- [ ] **Step 5: Verify the directory sweep — this is the real gate**

Run: `dotnet run --project src\Gizmo86.Cli -- arc rebuild 'D:\Games\Pitfall - TLE\Game\data'`

Expected: exit 0, `16 of 16 archive(s) rebuild byte-for-byte`, four `SKIP` lines for the image files, and an `OK` line for each of the 16 containers including `movies.arc` at 0 bytes.

If any container reports `FAIL`, stop. Do not adjust the block sizes in `KnownBlockSizeFor` to make a failure pass — the sizes are measured facts, and a failure means the writer's placement rule is wrong.

- [ ] **Step 6: Update the README run examples**

In `README.md`, after line 19 (the `arc verify` example), add:

```markdown
dotnet run --project src\Gizmo86.Cli -- arc rebuild 'D:\Games\Pitfall - TLE\Game\data'
```

- [ ] **Step 7: Build and commit**

Run: `dotnet build Gizmo86.sln --nologo`

Expected: `0 Warning(s)`, `0 Error(s)`.

```bash
git add src/Gizmo86.Cli/Program.cs README.md
git commit -m "Add the arc rebuild verb and verify all 16 containers byte-for-byte"
```

---

### Task 5: Live parity tests over the real archives

Task 4 proves the gate by hand. This makes it a test that fails in CI the moment the writer regresses.

**Files:**
- Create: `src/Gizmo86.Core.Tests/LiveArcRebuildTests.cs`

**Interfaces:**
- Consumes: `ArcRebuildParity.Verify` (Task 3), `GameFixture` (existing).
- Produces: no new production API.

- [ ] **Step 1: Write the failing test**

Create `src/Gizmo86.Core.Tests/LiveArcRebuildTests.cs`:

```csharp
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class LiveArcRebuildTests
{
    // The measured per-archive block sizes. Eleven containers are byte-tight and share the
    // value 1; the four padded ones are listed individually. A failure here means the
    // writer's placement rule is wrong, so do not "fix" the table to match a failure.
    private static readonly Dictionary<string, int> BlockSizes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["audiostr.arc"] = 2048,
        ["datasets.arc"] = 4096,
        ["samples.arc"] = 4,
        ["sounds.arc"] = 64,
    };

    public static TheoryData<string> Containers()
    {
        var data = new TheoryData<string>();
        foreach (string name in new[]
        {
            "animatio.arc", "audiostr.arc", "binaries.arc", "characte.arc", "datasets.arc",
            "fonts.arc", "levels.arc", "models.arc", "movies.arc", "particle.arc",
            "quickdat.arc", "samples.arc", "scripts.arc", "shaders.arc", "sounds.arc",
            "textures.arc",
        })
        {
            data.Add(name);
        }
        return data;
    }

    [GameTheory]
    [MemberData(nameof(Containers))]
    public void EveryContainerRebuildsByteForByte(string name)
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly(name);

        ArcRebuildResult result = ArcRebuildParity.Verify(file, BlockSizes.GetValueOrDefault(name, 1));

        Assert.True(
            result.IsIdentical,
            $"{name} rebuild differs at offset {result.FirstDifference} (original {result.OriginalLength} bytes, rebuild {result.RebuiltLength} bytes, block size {result.BlockSize})");
    }
}
```

- [ ] **Step 2: Run the tests to verify they pass**

Run: `dotnet test src\Gizmo86.Core.Tests --filter "FullyQualifiedName~LiveArcRebuildTests"`

Expected: PASS, 16 cases. If a case reports a difference, stop and fix the writer — do not adjust `BlockSizes`.

- [ ] **Step 3: Add the empty-archive case explicitly**

`movies.arc` is already in the theory above and asserts 0 bytes, so no separate test is needed. Confirm it ran:

Run: `dotnet test src\Gizmo86.Core.Tests --filter "FullyQualifiedName~LiveArcRebuildTests" -v n`

Expected: the `movies.arc` case passes and reports a 0-byte original.

- [ ] **Step 4: Run the full suite**

Run: `dotnet test Gizmo86.sln --nologo`

Expected: `Passed!` with 0 failed and 0 skipped. The count should be the previous 109 plus the tests added in Tasks 1-3 and 5.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core.Tests/LiveArcRebuildTests.cs
git commit -m "Test byte-for-byte rebuild parity against all 16 real containers"
```

---

## Self-Review

**Spec coverage.** Every deliverable in the spec maps to a task: `ArcWriteEntry` and `ArcArchiveWriter` (Tasks 1-2), `ArcRebuildParity` (Task 3), the `arc rebuild` verb (Task 4), synthetic and live parity tests (Tasks 1-3, 5). The spec's sixth deliverable, updating `docs/formats/arc.md` with the block-size rule, field order, and 0-byte case, was already done in commit `02e4795`, so it is not repeated here.

**Spec alignment.** The two places this plan originally diverged from the spec — payloads held in
memory, and `ArcFormatException` for writer input errors — are no longer divergences.
`docs/superpowers/specs/2026-09-27-arc-writer-design.md` was amended alongside this plan to state
the `openPayload` accessor, the caller's ownership of payload streams, the exact-size copy, the
`uint32` table-offset guard, and the `ArgumentException` family. The spec already stated the
no-trailing-padding rule correctly, so nothing there needed changing; Task 1's third test pins it.

**Type consistency.** `ArcWriteEntry(string, long, uint, long)`, `ArcArchiveLayout.Compute(IReadOnlyList<ArcWriteEntry>, int)`, `ArcArchiveWriter.Write(Stream, IReadOnlyList<ArcWriteEntry>, int, Func<string, Stream>)`, and `ArcRebuildParity.Verify(Stream, int)` are defined once in the task that introduces them and used with the same signatures in every later task. `ArcRebuildResult` field names match between the record definition in Task 3, the assertions in Tasks 3 and 5, and the CLI in Task 4.

**Defects found in review and fixed here, not left for the executor.** Task 2's superseded `Write`
listing and its leftover line; the layout test's length assertion (87, not 25) and its
case-sensitivity test, which asserted a throw for the two names the ordinal comparison must allow;
the missing `using System.Text;`; the parity harness calling `OpenEntry` with a name where the
reader takes an `ArcEntry`, reopening a temp file `DeleteOnClose` had already unlinked, and
reporting a length boundary instead of the real first difference; the writer's name validation
omitting the reader's path-separator rule; the CLI's illegal `static readonly` in top-level
statements, an unguarded `int.Parse`, a nullable `Path.GetFileName` under the zero-warning rule,
and a summary count of 15 where 16 containers rebuild.
