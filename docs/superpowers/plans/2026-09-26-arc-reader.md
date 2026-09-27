# ARC Reader Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A read-only `.arc` archive reader in `Gizmo86.Core` that lists entries, streams a single entry's bytes, and is proven against 15 real game archives plus a byte-exact hash oracle.

**Architecture:** An `ArcArchiveReader` instance wraps a read-only `Stream`, seeks to the table offset named in the 4-byte header, and parses the entry table eagerly while never reading a payload. Listing therefore costs the same for a 12 KB archive and a 509 MB one. `OpenEntry` returns a `BoundedReadStream` view positioned from the table's own offset and size, because four real archives pad payloads and summing sizes is provably wrong.

**Tech Stack:** .NET 9 (`net9.0`), BCL only in `Gizmo86.Core`. xunit v3 for tests (`xunit.v3` 4.0.1, `xunit.runner.visualstudio` 4.0.0, `Microsoft.NET.Test.Sdk` 18.10.1 â€” all ship `net8.0` assets, compatible with `net9.0`).

**Spec:** `docs/superpowers/specs/2026-09-26-arc-reader-design.md` â€” the plan argues from the spec, so the spec travels with it; executors read both.

## Global Constraints

- Target `net9.0`. Only the .NET 9.0.310 SDK is installed. The roadmap's .NET 10 LTS move is a release-time concern and does not block this ticket.
- `Gizmo86.Core` stays Avalonia-free, uses no OS-specific APIs, and depends on the BCL only.
- Every access to the live install is `new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)`. No test or library path opens the installation for writing.
- Nothing game-derived is written into the repository (AGENTS.md).
- `Read` never reads a payload. Metadata-only listing is a hard requirement, not an optimisation.
- Entry offsets are read from the table and never recomputed from sizes.
- `StoredCrc` and `StoredTimestamp` are carried verbatim, never interpreted, never validated. Neither is a reproducible checksum.
- Entry names are never case-folded or normalised. Comparison is ordinal.
- Names are rejected if they contain `/`, `\`, `:`, or are exactly `.` or `..`. Rejecting `..` as a *substring* is wrong â€” no real name contains it (verified across 16,322 entries) and it would reject a legitimate name such as `foo..bar` when ticket 3 rebuilds archives.
- Duplicate names throw `ArcDuplicateEntryException`. Entries are never merged or overwritten.
- A 0-byte file is an empty archive, not an error. `movies.arc` is the case in point.
- A non-ARC file is an error: `ArcFormatException` whose message names the leading bytes in hex.
- A record occupies `21 + name.Length` bytes: 12 bytes of fields, the name plus its NUL, and an 8-byte timestamp.
- Existing code style to match: file-scoped namespaces, `sealed record`, no XML doc comments, guard clauses without braces, `var`, 4-space indent, `ToArray()` rather than `ToList()` at boundaries.

### File structure

| File | Responsibility |
| --- | --- |
| `src/Gizmo86.Core/Archives/ArcFormatException.cs` | `ArcFormatException` (offset + reason) and `ArcDuplicateEntryException`. |
| `src/Gizmo86.Core/Archives/ArcEntry.cs` | `ArcHeader`, `ArcEntry`, `ArcArchive` records. |
| `src/Gizmo86.Core/Archives/ArcArchiveReader.cs` | `ArcArchiveReader` â€” table parsing and all validation. |
| `src/Gizmo86.Core/Archives/BoundedReadStream.cs` | Internal read-only seekable view over one entry. |
| `src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj` | xunit v3 test project. |
| `src/Gizmo86.Core.Tests/GlobalUsings.cs` | `global using Xunit;`. |
| `src/Gizmo86.Core.Tests/ArcBytes.cs` | Little-endian primitives and concatenation for building test archives. |
| `src/Gizmo86.Core.Tests/GameFixture.cs` | Fixture discovery plus the four skip attributes. |
| `src/Gizmo86.Core.Tests/ArcArchiveReaderTests.cs` | Synthetic parser and validation tests. |
| `src/Gizmo86.Core.Tests/ArcEntryStreamTests.cs` | Entry view tests, exercised through `OpenEntry`. |
| `src/Gizmo86.Core.Tests/LiveArcArchiveTests.cs` | `fonts.arc` and `textures.arc` hash verification. |
| `src/Gizmo86.Core.Tests/LiveArcVariantScanTests.cs` | All 20 archives classified. |
| `src/Gizmo86.Cli/Program.cs` | Modified: add `arc list` and `arc verify`. |
| `docs/formats/arc.md` | The format specification ticket 3 is written against. |
| `README.md` | Modified: current state and run commands. |

---

### Task 1: Test project and synthetic archive builder

Establishes the test project and the byte-level builder every later task writes tests with. It also proves the `[GameFact]` skip mechanism works, so any xunit v3 API surprise surfaces here rather than in Task 5.

**Files:**
- Create: `src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj`
- Create: `src/Gizmo86.Core.Tests/GlobalUsings.cs`
- Create: `src/Gizmo86.Core.Tests/ArcBytes.cs`
- Create: `src/Gizmo86.Core.Tests/GameFixture.cs`
- Create: `src/Gizmo86.Core.Tests/GameFixtureTests.cs`
- Modify: `Gizmo86.sln`

**Interfaces:**
- Consumes: nothing from earlier tasks.
- Produces:
  - `Gizmo86.Core.Tests.ArcBytes` â€” `Concat(params byte[][]) : byte[]`, `U32(uint) : byte[]`, `I32(int) : byte[]`, `I64(long) : byte[]`, `AsciiZ(string) : byte[]`, `HeaderLength` const = `4`.
  - `Gizmo86.Core.Tests.GameFixture` â€” `static GameFixture Discover()`, `static string? FirstSkipReason(params string?[])`, `string? Root`, `string? LooseTree`, `string? RootSkipReason`, `string? LooseTreeSkipReason`, `string ArchivePath(string name)`, `Stream OpenArchiveReadOnly(string name)`.
  - `Gizmo86.Core.Tests.GameFactAttribute`, `GameTheoryAttribute` â€” skip when the game installation is unavailable.
  - `Gizmo86.Core.Tests.LooseTreeFactAttribute`, `LooseTreeTheoryAttribute` â€” skip when the game installation *or* the loose tree is unavailable. Task 5's two hash-oracle tests use these; every other live test uses `[GameFact]`/`[GameTheory]`.

- [ ] **Step 1: Create the test project file**

`src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net9.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <RootNamespace>Gizmo86.Core.Tests</RootNamespace>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="18.10.1" />
    <PackageReference Include="xunit.v3" Version="4.0.1" />
    <PackageReference Include="xunit.runner.visualstudio" Version="4.0.0" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="../Gizmo86.Core/Gizmo86.Core.csproj" />
  </ItemGroup>
</Project>
```

`OutputType` is `Exe` because xunit v3 test projects are executables.

- [ ] **Step 2: Add the project to the solution**

Run: `dotnet sln Gizmo86.sln add src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj`
Expected: `Project ... added to the solution.` Verify with `dotnet sln Gizmo86.sln list`, which must now list four projects.

- [ ] **Step 3: Create the global usings**

`src/Gizmo86.Core.Tests/GlobalUsings.cs`:

```csharp
global using Xunit;
```

- [ ] **Step 4: Create the byte builder**

`src/Gizmo86.Core.Tests/ArcBytes.cs`:

```csharp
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
```

`AsciiZ` encodes with `Encoding.Latin1` rather than `Encoding.ASCII` because Latin-1 is byte-exact for 0â€“255, whereas `Encoding.ASCII` silently substitutes `'?'` for every byte above 127 â€” a test asking for a non-ASCII name would then build a different archive than the one it believes it built.

- [ ] **Step 5: Create fixture discovery and the skip attributes**

`src/Gizmo86.Core.Tests/GameFixture.cs`:

```csharp
using System.Runtime.CompilerServices;

namespace Gizmo86.Core.Tests;

public sealed class GameFixture
{
    public const string FixtureRootVariable = "GIZMO86_FIXTURE_ROOT";
    public const string LooseTreeVariable = "GIZMO86_LOOSE_TREE";

    private const string DefaultFixtureRoot = @"D:\Games\Pitfall - TLE";
    private const string DefaultLooseTree = @"C:\Users\Nick\Downloads\Sort\PITFALL\PC";

    private GameFixture(string? root, string? looseTree, string? rootSkipReason, string? looseTreeSkipReason)
    {
        Root = root;
        LooseTree = looseTree;
        RootSkipReason = rootSkipReason;
        LooseTreeSkipReason = looseTreeSkipReason;
    }

    public string? Root { get; }

    public string? LooseTree { get; }

    public string? RootSkipReason { get; }

    public string? LooseTreeSkipReason { get; }

    public string ArchivePath(string name) => Path.Combine(Require(Root, RootSkipReason), "Game", "data", name);

    public Stream OpenArchiveReadOnly(string name) =>
        new FileStream(ArchivePath(name), FileMode.Open, FileAccess.Read, FileShare.Read);

    public static string? FirstSkipReason(params string?[] reasons) =>
        reasons.FirstOrDefault(reason => reason is not null);

    public static GameFixture Discover()
    {
        var rootReasons = new List<string>();
        var looseTreeReasons = new List<string>();

        // An explicitly configured path is held to the same existence check as a
        // default one: a stale GIZMO86_FIXTURE_ROOT should skip with a clear reason
        // rather than fail deep inside a test with a missing-file exception.
        var root = ResolveTree(
            Environment.GetEnvironmentVariable(FixtureRootVariable),
            DefaultFixtureRoot,
            FixtureRootVariable,
            "a PC game folder containing Game\\data",
            rootReasons);

        var looseTree = ResolveTree(
            Environment.GetEnvironmentVariable(LooseTreeVariable),
            DefaultLooseTree,
            LooseTreeVariable,
            "a folder containing extracted textures\\ and fonts\\",
            looseTreeReasons);

        return new GameFixture(
            root,
            looseTree,
            Join(rootReasons),
            Join(looseTreeReasons));
    }

    private static string? Join(List<string> reasons) => reasons.Count == 0 ? null : string.Join(" ", reasons);

    private static string Require(string? path, string? skipReason) =>
        path ?? throw new InvalidOperationException(skipReason ?? "The game installation is unavailable.");

    private static string? ResolveTree(
        string? configured,
        string fallback,
        string variable,
        string description,
        List<string> reasons)
    {
        string? candidate = configured;
        if (candidate is null)
        {
            candidate = Directory.Exists(fallback) ? fallback : null;
        }
        else if (!Directory.Exists(candidate))
        {
            reasons.Add($"{variable} points at '{candidate}', which does not exist.");
            return null;
        }

        if (candidate is null)
            reasons.Add($"Set {variable} to {description}.");

        return candidate;
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class GameFactAttribute : FactAttribute
{
    public GameFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = GameFixture.Discover().RootSkipReason;
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class GameTheoryAttribute : TheoryAttribute
{
    public GameTheoryAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = GameFixture.Discover().RootSkipReason;
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class LooseTreeFactAttribute : FactAttribute
{
    public LooseTreeFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        var fixture = GameFixture.Discover();
        Skip = GameFixture.FirstSkipReason(fixture.RootSkipReason, fixture.LooseTreeSkipReason);
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class LooseTreeTheoryAttribute : TheoryAttribute
{
    public LooseTreeTheoryAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        var fixture = GameFixture.Discover();
        Skip = GameFixture.FirstSkipReason(fixture.RootSkipReason, fixture.LooseTreeSkipReason);
    }
}
```

`[GameFact]` and `[GameTheory]` gate on the game installation alone. `[LooseTreeFact]` and `[LooseTreeTheory]` additionally require the loose tree, because the two are independent: a contributor can have the install and no scratch extraction, and a test that only reads `data\*.arc` must still run in that case. Forwarding `[CallerFilePath]`/`[CallerLineNumber]` to the base constructor is required in xunit v3 â€” the parameterless form does not exist on `FactAttribute` and emits `xUnit3003`. Step 6 proves all four attributes compile and behave.

- [ ] **Step 6: Write the failing test**

`src/Gizmo86.Core.Tests/GameFixtureTests.cs`:

```csharp
namespace Gizmo86.Core.Tests;

public class GameFixtureTests
{
    [Fact]
    public void ConcatenationPreservesEveryPartInOrder()
    {
        var joined = ArcBytes.Concat(ArcBytes.U32(1), ArcBytes.I32(-2), ArcBytes.I64(3), ArcBytes.AsciiZ("ab"));

        Assert.Equal(new byte[] { 1, 0, 0, 0 }, joined[..4]);
        Assert.Equal("ab\0", System.Text.Encoding.ASCII.GetString(joined[^3..]));
        Assert.Equal(4 + 4 + 8 + 3, joined.Length);
    }

    [Fact]
    public void IntegersAreWrittenLittleEndian()
    {
        Assert.Equal(new byte[] { 0x04, 0x03, 0x02, 0x01 }, ArcBytes.U32(0x01020304));
        Assert.Equal(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }, ArcBytes.I32(-1));
        Assert.Equal(new byte[] { 0x01, 0, 0, 0, 0, 0, 0, 0 }, ArcBytes.I64(1));
    }

    [Fact]
    public void DiscoveryEitherFindsBothTreesOrExplainsWhyNot()
    {
        var fixture = GameFixture.Discover();

        if (fixture.Root is null)
            Assert.Contains(GameFixture.FixtureRootVariable, fixture.RootSkipReason);
        else
            Assert.Null(fixture.RootSkipReason);

        if (fixture.LooseTree is null)
            Assert.Contains(GameFixture.LooseTreeVariable, fixture.LooseTreeSkipReason);
        else
            Assert.Null(fixture.LooseTreeSkipReason);
    }

    [GameFact]
    public void LiveFixtureOpensTheRealFontsArchiveReadOnly()
    {
        var fixture = GameFixture.Discover();

        using var stream = fixture.OpenArchiveReadOnly("fonts.arc");

        Assert.True(stream.CanRead);
        Assert.False(stream.CanWrite);
        Assert.Equal(18_636, stream.Length);
    }

    [LooseTreeTheory]
    [InlineData("fonts")]
    [InlineData("textures")]
    public void TheLooseTreeExposesTheSubtreesTheHashTestsNeed(string subtree)
    {
        var fixture = GameFixture.Discover();

        Assert.NotNull(fixture.LooseTree);
        Assert.True(Directory.Exists(Path.Combine(fixture.LooseTree!, subtree)));
    }
}
```

- [ ] **Step 7: Run the tests**

Run: `dotnet test Gizmo86.sln`
Expected: **6 passed**, 0 skipped, 0 failed â€” three builder/discovery facts, one live fact, and the two `[InlineData]` rows of the loose-tree theory. On a machine without the game, the live fact and the theory report as **skipped** and the other three pass. Note that xunit counts a theory whose rows all share a skip as a *single* skipped test, not one per row, so a broken configuration totals 5 reported tests rather than 6; the pass/skip *split* is what matters, not the total.

- [ ] **Step 8: Commit**

```bash
git add Gizmo86.sln src/Gizmo86.Core.Tests
git commit -m "Add xunit v3 test project and synthetic ARC byte builder"
```

---

### Task 2: Header, entry table, and validation

The core reader. Every rejection rule the spec lists gets a synthetic test here, so no live test can fail for a reason that should have been caught in isolation.

**Files:**
- Create: `src/Gizmo86.Core/Archives/ArcFormatException.cs`
- Create: `src/Gizmo86.Core/Archives/ArcEntry.cs`
- Create: `src/Gizmo86.Core/Archives/ArcArchiveReader.cs`
- Create: `src/Gizmo86.Core/Archives/BoundedReadStream.cs` â€” required by Step 5's `OpenEntry`; Task 3 adds only its tests.
- Create: `src/Gizmo86.Core.Tests/ArcArchiveReaderTests.cs`

**Interfaces:**
- Consumes: `Gizmo86.Core.Tests.ArcBytes` from Task 1.
- Produces:
  - `Gizmo86.Core.Archives.ArcFormatException(long offset, string message)`, with `public long Offset { get; }`.
  - `Gizmo86.Core.Archives.ArcDuplicateEntryException(long offset, string duplicateName, string message) : ArcFormatException`, with `public string DuplicateName { get; }`.
  - `Gizmo86.Core.Archives.ArcHeader(uint TableOffset)`.
  - `Gizmo86.Core.Archives.ArcEntry(string Name, long Offset, long Size, uint StoredCrc, long StoredTimestamp)`.
  - `Gizmo86.Core.Archives.ArcArchive(string? SourceName, long Length, ArcHeader Header, IReadOnlyList<ArcEntry> Entries)`.
  - `Gizmo86.Core.Archives.ArcArchiveReader` â€” `ArcArchiveReader(Stream source)`, `ArcArchive Read(string? sourceName = null)`, `Stream OpenEntry(ArcEntry entry)`. `public const int HeaderLength = 4;` and `public const int MinimumRecordLength = 21;`.

- [ ] **Step 1: Write the failing tests**

`src/Gizmo86.Core.Tests/ArcArchiveReaderTests.cs`:

```csharp
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class ArcArchiveReaderTests
{
    private static byte[] OneEntry(
        string name = "a.txt",
        byte[]? payload = null,
        uint storedCrc = 0,
        long storedTimestamp = 0,
        int? offset = null,
        int? size = null,
        int? tableOffset = null,
        int? count = null)
    {
        payload ??= "hello"u8.ToArray();
        int entryOffset = offset ?? ArcBytes.HeaderLength;
        int entrySize = size ?? payload.Length;

        return ArcBytes.Concat(
            ArcBytes.U32((uint)(tableOffset ?? entryOffset + payload.Length)),
            payload,
            ArcBytes.I32(count ?? 1),
            ArcBytes.U32(storedCrc),
            ArcBytes.I32(entryOffset),
            ArcBytes.I32(entrySize),
            ArcBytes.AsciiZ(name),
            ArcBytes.I64(storedTimestamp));
    }

    private static ArcArchive Read(byte[] bytes) =>
        new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");

    [Fact]
    public void ReadsTheHeaderAndEntryTableWithoutTouchingPayloads()
    {
        var archive = Read(OneEntry(storedCrc: 0xABCD, storedTimestamp: 42));

        Assert.Equal("memory", archive.SourceName);
        Assert.Equal(39, archive.Length);
        Assert.Equal(9u, archive.Header.TableOffset);
        var entry = Assert.Single(archive.Entries);
        Assert.Equal("a.txt", entry.Name);
        Assert.Equal(4, entry.Offset);
        Assert.Equal(5, entry.Size);
        Assert.Equal(0xABCDu, entry.StoredCrc);
        Assert.Equal(42L, entry.StoredTimestamp);
    }

    [Fact]
    public void ListsEntriesWithoutReadingAnyPayloadByte()
    {
        byte[] bytes = OneEntry();
        using var source = new NoPayloadReadStream(bytes, ArcBytes.HeaderLength, 9);
        var archive = new ArcArchiveReader(source).Read("memory");

        Assert.Equal("a.txt", Assert.Single(archive.Entries).Name);
    }

    [Fact]
    public void RejectsATableOffsetThatWouldOverflowUIntArithmetic()
    {
        // tableOffset + sizeof(int) computed as uint wraps at 2^32. With tableOffset at
        // 0xFFFFFFFF the wrapped value is 3, which would slip past the record-data guard
        // and start parsing the table from inside the header. The guard must see the real
        // sum, 4294967299, and reject.
        const uint tableOffset = uint.MaxValue;
        var source = new SparseStream(4L * 1024 * 1024 * 1024 + 3);
        source.Patch(0, BitConverter.GetBytes(tableOffset));
        source.Patch(tableOffset, BitConverter.GetBytes(1_000u));

        var error = Assert.Throws<ArcFormatException>(
            () => new ArcArchiveReader(source).Read("sparse"));

        Assert.Equal(4_294_967_299L, error.Offset);
        Assert.Contains("entry count", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PreservesEntryOrderAndNameCaseExactly()
    {
        byte[] archive = ArcBytes.Concat(
            ArcBytes.U32(12),
            new byte[] { 1, 1, 1, 1, 2, 2, 2, 2 },
            ArcBytes.I32(2),
            ArcBytes.U32(0), ArcBytes.I32(4), ArcBytes.I32(4), ArcBytes.AsciiZ("Zebra.TXT"), ArcBytes.I64(0),
            ArcBytes.U32(0), ArcBytes.I32(8), ArcBytes.I32(4), ArcBytes.AsciiZ("apple.txt"), ArcBytes.I64(0));

        var entries = Read(archive).Entries;

        Assert.Equal(["Zebra.TXT", "apple.txt"], entries.Select(entry => entry.Name));
    }

    [Fact]
    public void AZeroByteFileIsAnEmptyArchiveRatherThanAnError()
    {
        var archive = Read([]);

        Assert.Empty(archive.Entries);
        Assert.Equal(0, archive.Length);
        Assert.Equal(0u, archive.Header.TableOffset);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RejectsAFileTooShortToHoldAHeader(int length)
    {
        var error = Assert.Throws<ArcFormatException>(() => Read(new byte[length]));

        Assert.Equal(0, error.Offset);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]
    [InlineData(40u)]
    [InlineData(uint.MaxValue)]
    public void RejectsATableOffsetThatLeavesNoRoomForTheCount(uint tableOffset)
    {
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(tableOffset: (int)tableOffset)));

        Assert.Equal(0, error.Offset);
        Assert.Contains("table offset", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsAnEntryCountTooLargeToBeASignedInt32()
    {
        // The count field is a uint32; -1 is how 0xFFFFFFFF reaches the wire.
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(count: -1)));

        Assert.Contains("entry count", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsAnEntryCountLargerThanTheRecordsPresent()
    {
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(count: 5000)));

        Assert.Contains("entry count", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsAnEntryOffsetInsideTheHeader()
    {
        // tableOffset must be passed explicitly: the OneEntry default derives it as
        // entryOffset + payload.Length, which with offset 0 would be 5 and would place
        // the entry count inside the payload, so the count rule would fire before the
        // offset-inside-header rule this test exists to pin.
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(offset: 0, tableOffset: 9)));

        Assert.Contains("header", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsAnEntryWhoseExtentLeavesThePayloadRegion()
    {
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(offset: 100, size: 50, tableOffset: 9)));

        Assert.Contains("payload region", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsAnAbsurdSizeInsteadOfOverflowing()
    {
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(size: int.MaxValue)));

        Assert.Contains("payload region", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsEntriesThatOverlapEachOther()
    {
        byte[] archive = ArcBytes.Concat(
            ArcBytes.U32(14),
            new byte[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 },
            ArcBytes.I32(2),
            ArcBytes.U32(0), ArcBytes.I32(4), ArcBytes.I32(6), ArcBytes.AsciiZ("first"), ArcBytes.I64(0),
            ArcBytes.U32(0), ArcBytes.I32(6), ArcBytes.I32(4), ArcBytes.AsciiZ("second"), ArcBytes.I64(0));

        var error = Assert.Throws<ArcFormatException>(() => Read(archive));

        Assert.Contains("overlap", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsATruncatedArchive()
    {
        byte[] complete = OneEntry();
        byte[] truncated = complete[..20];

        Assert.Throws<ArcFormatException>(() => Read(truncated));
    }

    [Fact]
    public void RejectsANameWithNoNulTerminator()
    {
        byte[] archive = ArcBytes.Concat(
            ArcBytes.U32(9),
            "hello"u8.ToArray(),
            ArcBytes.I32(1),
            ArcBytes.U32(0), ArcBytes.I32(4), ArcBytes.I32(5), "unterminated"u8.ToArray());

        var error = Assert.Throws<ArcFormatException>(() => Read(archive));

        Assert.Contains("NUL", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("dir/file.txt")]
    [InlineData("dir\\file.txt")]
    [InlineData("C:file.txt")]
    public void RejectsNamesThatCouldEscapeTheExtractionDirectory(string name)
    {
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(name: name)));

        Assert.Contains(name, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsAnEmptyName()
    {
        Assert.Throws<ArcFormatException>(() => Read(OneEntry(name: string.Empty)));
    }

    [Fact]
    public void RejectsANonAsciiNameByteInsteadOfSilentlySubstitutingIt()
    {
        // 0xE9 is 'e' with an acute accent in Latin-1. A non-throwing ASCII decode would
        // turn it into '?' and pass a printable-character check, so it has to be refused.
        byte[] archive = ArcBytes.Concat(
            ArcBytes.U32(9),
            "hello"u8.ToArray(),
            ArcBytes.I32(1),
            ArcBytes.U32(0), ArcBytes.I32(4), ArcBytes.I32(5),
            new byte[] { 0x63, 0x61, 0x66, 0xE9, 0x00 },
            ArcBytes.I64(0));

        var error = Assert.Throws<ArcFormatException>(() => Read(archive));

        Assert.Contains("0xE9", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReportsDuplicateNamesWithADistinctExceptionTypeAndTheName()
    {
        byte[] archive = ArcBytes.Concat(
            ArcBytes.U32(12),
            new byte[] { 1, 1, 1, 1, 2, 2, 2, 2 },
            ArcBytes.I32(2),
            ArcBytes.U32(0), ArcBytes.I32(4), ArcBytes.I32(4), ArcBytes.AsciiZ("same.txt"), ArcBytes.I64(0),
            ArcBytes.U32(0), ArcBytes.I32(8), ArcBytes.I32(4), ArcBytes.AsciiZ("same.txt"), ArcBytes.I64(0));

        var error = Assert.Throws<ArcDuplicateEntryException>(() => Read(archive));

        Assert.Equal("same.txt", error.DuplicateName);
        Assert.IsAssignableFrom<ArcFormatException>(error);
    }

    [Fact]
    public void RejectsANonArchiveAndNamesItsLeadingBytes()
    {
        byte[] bmpHeader = [0x42, 0x4D, 0x36, 0x30, 0, 0, 0, 0, 0, 0, 0x36, 0, 0, 0];

        var error = Assert.Throws<ArcFormatException>(() => Read(bmpHeader));

        Assert.Contains("424D3630", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsANullOrUnseekableSource()
    {
        Assert.Throws<ArgumentNullException>(() => new ArcArchiveReader(null!));

        using var forwardOnly = new ForwardOnlyStream("hello"u8.ToArray());
        Assert.Throws<ArgumentException>(() => new ArcArchiveReader(forwardOnly));
    }

    private sealed class ForwardOnlyStream(byte[] bytes) : Stream
    {
        private int _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = Math.Min(count, bytes.Length - _position);
            Array.Copy(bytes, _position, buffer, offset, read);
            _position += read;
            return read;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // Throws if anything reads inside the payload region, so a metadata-only listing
    // cannot silently become a read-through.
    private sealed class NoPayloadReadStream(byte[] bytes, long regionStart, long regionEnd) : Stream
    {
        private int _position;

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => bytes.Length;
        public override long Position { get => _position; set => _position = (int)value; }

        private void Guard(long start, int count)
        {
            if (start < regionEnd && start + count > regionStart)
                throw new InvalidOperationException($"Read [{start}, {start + count}) intersects the payload region [{regionStart}, {regionEnd}).");
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Guard(_position, count);
            int read = Math.Min(count, bytes.Length - _position);
            Array.Copy(bytes, _position, buffer, offset, read);
            _position += read;
            return read;
        }

        public override int ReadByte()
        {
            Guard(_position, 1);
            return bytes[_position++];
        }

        public override long Seek(long offset, SeekOrigin origin) => origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            _ => bytes.Length + offset,
        };

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // Reports a fabricated length far beyond its real bytes, so a stream of a few dozen
    // bytes can stand in for a 4 GiB one. Reads outside a patched window return zero.
    private sealed class SparseStream(long length) : Stream
    {
        private readonly List<(long Offset, byte[] Bytes)> _patches = [];
        private long _position;

        public void Patch(long offset, byte[] bytes) => _patches.Add((offset, bytes));

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => _position; set => _position = value; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Array.Clear(buffer, offset, count);
            int read = (int)Math.Min(count, Math.Max(0, length - _position));

            foreach ((long patchOffset, byte[] bytes) in _patches)
            {
                long start = Math.Max(patchOffset, _position);
                long end = Math.Min(patchOffset + bytes.Length, _position + read);
                for (long at = start; at < end; at++)
                    buffer[offset + (at - _position)] = bytes[at - patchOffset];
            }

            _position += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin) => origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            _ => length + offset,
        };

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test Gizmo86.sln --filter "FullyQualifiedName~ArcArchiveReaderTests"`
Expected: FAIL â€” `CS0246: The type or namespace name 'Gizmo86' could not be found` for `Gizmo86.Core.Archives`.

- [ ] **Step 3: Create the exception types**

`src/Gizmo86.Core/Archives/ArcFormatException.cs`:

```csharp
namespace Gizmo86.Core.Archives;

public class ArcFormatException : Exception
{
    public ArcFormatException(long offset, string message)
        : base(message)
    {
        Offset = offset;
    }

    public ArcFormatException(long offset, string message, Exception innerException)
        : base(message, innerException)
    {
        Offset = offset;
    }

    public long Offset { get; }
}

public sealed class ArcDuplicateEntryException : ArcFormatException
{
    public ArcDuplicateEntryException(long offset, string duplicateName, string message)
        : base(offset, message)
    {
        DuplicateName = duplicateName;
    }

    public string DuplicateName { get; }
}
```

- [ ] **Step 4: Create the records**

`src/Gizmo86.Core/Archives/ArcEntry.cs`:

```csharp
namespace Gizmo86.Core.Archives;

public sealed record ArcHeader(uint TableOffset);

public sealed record ArcEntry(
    string Name,
    long Offset,
    long Size,
    uint StoredCrc,
    long StoredTimestamp);

public sealed record ArcArchive(
    string? SourceName,
    long Length,
    ArcHeader Header,
    IReadOnlyList<ArcEntry> Entries);
```

- [ ] **Step 5: Create the reader**

`src/Gizmo86.Core/Archives/ArcArchiveReader.cs`:

```csharp
using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Archives;

public sealed class ArcArchiveReader
{
    public const int HeaderLength = 4;

    public const int MinimumRecordLength = 21;

    private const int MaximumNameLength = 1024;

    private readonly Stream _source;

    public ArcArchiveReader(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
            throw new ArgumentException("The source stream must be readable and seekable.", nameof(source));

        _source = source;
    }

    public ArcArchive Read(string? sourceName = null)
    {
        long length = _source.Length;

        if (length == 0)
            return new ArcArchive(sourceName, length, new ArcHeader(0), Array.Empty<ArcEntry>());

        if (length < HeaderLength)
            throw new ArcFormatException(0,
                $"An archive needs at least a {HeaderLength}-byte header but this one is {length} byte(s) long. Leading bytes: {LeadingBytesHex(0, (int)length)}");

        uint tableOffset = ReadUInt32(0);

        if (tableOffset < HeaderLength || tableOffset > length - sizeof(int))
            throw new ArcFormatException(0,
                $"Header table offset {tableOffset} does not leave room for a 4-byte entry count inside a {length}-byte archive. Leading bytes: {LeadingBytesHex(0, HeaderLength)}");

        uint rawCount = ReadUInt32(tableOffset);
        if (rawCount > int.MaxValue)
            throw new ArcFormatException(tableOffset, $"Entry count {rawCount} does not fit in a 32-bit signed integer.");

        // The records begin after the count, and that sum must be computed in long:
        // tableOffset is a uint, so adding sizeof(int) to it as uint arithmetic wraps at
        // 2^32, which both disables the guard below and mis-positions the table parse.
        long tableStart = (long)tableOffset + sizeof(int);

        // Never size an allocation from an untrusted count. Every record needs at least
        // MinimumRecordLength bytes, so a count the archive cannot physically hold is
        // malformed regardless of what the bytes after the count go on to claim.
        long minimumRecordBytes = (long)rawCount * MinimumRecordLength;
        if (tableStart + minimumRecordBytes > length)
            throw new ArcFormatException(tableStart,
                $"Entry count {rawCount} needs at least {minimumRecordBytes} bytes of record data but only {length - tableStart} remain in the archive.");

        var entries = new ArcEntry[rawCount];
        var seenNames = new HashSet<string>(StringComparer.Ordinal);
        long position = tableStart;
        long previousEnd = HeaderLength;

        for (int index = 0; index < entries.Length; index++)
        {
            if (position + MinimumRecordLength > length)
                throw new ArcFormatException(position,
                    $"Entry {index} needs {MinimumRecordLength} bytes of fixed fields but only {length - position} remain.");

            long recordStart = position;
            uint storedCrc = ReadUInt32(position);
            uint rawOffset = ReadUInt32(position + 4);
            uint rawSize = ReadUInt32(position + 8);
            position += 12;

            if (rawOffset > int.MaxValue || rawSize > int.MaxValue)
                throw new ArcFormatException(recordStart,
                    $"Entry {index} offset {rawOffset} or size {rawSize} does not fit in a 32-bit signed integer.");

            int entryOffset = (int)rawOffset;
            int entrySize = (int)rawSize;

            string name = ReadName(position, length, index);
            ValidateName(name, index, recordStart);
            position += name.Length + 1;

            if (position + sizeof(long) > length)
                throw new ArcFormatException(position,
                    $"Entry {index} '{name}' needs an 8-byte timestamp but only {length - position} byte(s) remain.");

            long storedTimestamp = ReadInt64(position);
            position += sizeof(long);

            // entryOffset/entrySize are non-negative by construction: the raw values were
            // rejected above unless they fit a signed int32.
            if (entryOffset < HeaderLength)
                throw new ArcFormatException(recordStart,
                    $"Entry {index} '{name}' offset {entryOffset} points inside the {HeaderLength}-byte header.");
            if (entryOffset > tableOffset || (long)entryOffset + entrySize > tableOffset)
                throw new ArcFormatException(recordStart,
                    $"Entry {index} '{name}' occupies [{entryOffset}, {(long)entryOffset + entrySize}) which leaves the payload region [{HeaderLength}, {tableOffset}).");
            if (entryOffset < previousEnd)
                throw new ArcFormatException(recordStart,
                    $"Entry {index} '{name}' offset {entryOffset} overlaps the previous entry, which ends at {previousEnd}.");

            if (!seenNames.Add(name))
                throw new ArcDuplicateEntryException(recordStart, name,
                    $"Entry {index} repeats the name '{name}', which already appears earlier in the table.");

            entries[index] = new ArcEntry(name, entryOffset, entrySize, storedCrc, storedTimestamp);
            previousEnd = (long)entryOffset + entrySize;
        }

        return new ArcArchive(sourceName, length, new ArcHeader(tableOffset), entries);
    }

    public Stream OpenEntry(ArcEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new BoundedReadStream(_source, entry.Offset, entry.Size);
    }

    private static void ValidateName(string name, int index, long recordStart)
    {
        if (name.Length == 0)
            throw new ArcFormatException(recordStart, $"Entry {index} has an empty name.");

        foreach (char character in name)
        {
            if (character > 0x7E || character < 0x20)
                throw new ArcFormatException(recordStart,
                    $"Entry {index} name contains a non-printable or non-ASCII character (U+{(int)character:X4}).");
        }

        if (name.Contains('/') || name.Contains('\\') || name.Contains(':') || name == "." || name == "..")
            throw new ArcFormatException(recordStart,
                $"Entry {index} name '{name}' contains a path separator or a parent-directory segment.");
    }

    private string ReadName(long position, long length, int index)
    {
        if (position >= length)
            throw new ArcFormatException(position, $"Entry {index} has no room for a name.");

        _source.Position = position;
        var name = new List<byte>(32);

        while (name.Count < MaximumNameLength)
        {
            int value = _source.ReadByte();
            if (value < 0)
                throw new ArcFormatException(position,
                    $"Entry {index} name runs to the end of the archive without a NUL terminator.");
            if (value == 0)
                return Encoding.ASCII.GetString(name.ToArray());

            // Reject here rather than in ValidateName: Encoding.ASCII silently maps
            // bytes above 0x7F to '?', which would slip past a printable-character check.
            if (value > 0x7E)
                throw new ArcFormatException(position,
                    $"Entry {index} name contains a non-ASCII byte 0x{value:X2}.");

            name.Add((byte)value);
        }

        throw new ArcFormatException(position,
            $"Entry {index} name is not NUL-terminated within {MaximumNameLength} bytes.");
    }

    private uint ReadUInt32(long position)
    {
        Span<byte> buffer = stackalloc byte[4];
        _source.Position = position;
        _source.ReadExactly(buffer);
        return BinaryPrimitives.ReadUInt32LittleEndian(buffer);
    }

    private long ReadInt64(long position)
    {
        Span<byte> buffer = stackalloc byte[8];
        _source.Position = position;
        _source.ReadExactly(buffer);
        return BinaryPrimitives.ReadInt64LittleEndian(buffer);
    }

    private string LeadingBytesHex(long position, int count)
    {
        var buffer = new byte[count];
        _source.Position = position;
        return Convert.ToHexString(buffer, 0, _source.Read(buffer));
    }
}
```

- [ ] **Step 6: Create the bounded stream**

`src/Gizmo86.Core/Archives/BoundedReadStream.cs`:

```csharp
namespace Gizmo86.Core.Archives;

internal sealed class BoundedReadStream : Stream
{
    private readonly Stream _inner;
    private readonly long _start;
    private readonly long _length;
    private long _position;

    internal BoundedReadStream(Stream inner, long start, long length)
    {
        ArgumentNullException.ThrowIfNull(inner);
        if (start < 0)
            throw new ArgumentOutOfRangeException(nameof(start), start, "Start cannot be negative.");
        if (length < 0)
            throw new ArgumentOutOfRangeException(nameof(length), length, "Length cannot be negative.");
        if (start > inner.Length - length)
            throw new ArgumentOutOfRangeException(nameof(length), length, "The range extends past the end of the archive.");

        _inner = inner;
        _start = start;
        _length = length;
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => _length;

    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        long remaining = _length - _position;
        if (remaining <= 0)
            return 0;

        int wanted = (int)Math.Min(buffer.Length, remaining);
        _inner.Position = _start + _position;
        int read = _inner.Read(buffer[..wanted]);
        _position += read;
        return read;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        long target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => SaturatingAdd(_position, offset),
            SeekOrigin.End => SaturatingAdd(_length, offset),
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, "Unknown seek origin.")
        };

        if (target < 0)
            throw new IOException("Cannot seek to a negative position within an archive entry.");

        _position = target;
        return _position;
    }

    public override void Flush()
    {
    }

    public override void SetLength(long value) =>
        throw new NotSupportedException("An archive entry view has a fixed length.");

    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("An archive entry view is read-only.");

    // A seek past the end is legal, so an offset large enough to overflow long must clamp
    // rather than wrap negative - otherwise the caller's own bound check rejects a
    // position this class is supposed to allow.
    private static long SaturatingAdd(long value, long offset) =>
        offset > 0 && value > long.MaxValue - offset ? long.MaxValue : value + offset;
}
```

Note: `BoundedReadStream` ships in Task 2 with the extent guard and seek arms in their
**pre-fix** form. Task 3's fix round is where they become wrap-safe; this block shows the
post-fix shape so a reader does not reintroduce the bug. The Task 2 source block above it
is left as written in Task 2 and is superseded by this one for those three lines.

- [ ] **Step 7: Run the tests to verify they pass**

Run: `dotnet test Gizmo86.sln --filter "FullyQualifiedName~ArcArchiveReaderTests"`
Expected: PASS, **30** test cases â€” 18 `[Fact]` methods plus 12 `[InlineData]` rows across 3 theories (16 + 2 after fix round 1 added the 4 GiB sparse-stream regression and the payload-never-read test). A **filtered** run reports 30; an unfiltered `dotnet test Gizmo86.sln` reports **36**, because Task 1's `GameFixtureTests` contributes 6 more. Both are correct â€” 36 is not a failure and 30 is not the whole suite. State which you ran.

If `RejectsATruncatedArchive` fails, the truncation at 20 bytes is cutting inside the timestamp field, which is the intent â€” `MinimumRecordLength` bounds the fixed part and the timestamp check catches the rest.

- [ ] **Step 8: Commit**

```bash
git add src/Gizmo86.Core/Archives src/Gizmo86.Core.Tests/ArcArchiveReaderTests.cs
git commit -m "Add ARC reader with table parsing and offset validation"
```

---

### Task 3: Entry views

Proves `OpenEntry` returns exactly the entry's bytes and cannot read a neighbour's or past the end â€” the property that matters most once ticket 3 starts rewriting payloads.

**Files:**
- Create: `src/Gizmo86.Core.Tests/ArcEntryStreamTests.cs`

**Interfaces:**
- Consumes: `ArcArchiveReader(Stream)`, `.Read(string?)`, `.OpenEntry(ArcEntry)`, and the `OneEntry` builder pattern from Task 2.
- Produces: nothing new; this task only exercises existing API.

- [ ] **Step 1: Write the failing tests**

`src/Gizmo86.Core.Tests/ArcEntryStreamTests.cs`:

```csharp
using System.Text;
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class ArcEntryStreamTests
{
    private static byte[] ArchiveWith(params (string Name, byte[] Payload)[] entries)
    {
        // Payloads are written back to back starting at byte 4, so the table offset and
        // every stored offset are real values the reader has to agree with. Writing a
        // placeholder 0 would make every entry fail the "offset inside the header" check.
        var offsets = new int[entries.Length];
        int tableOffset = ArcBytes.HeaderLength;
        for (int index = 0; index < entries.Length; index++)
        {
            offsets[index] = tableOffset;
            tableOffset += entries[index].Payload.Length;
        }

        var parts = new List<byte[]> { ArcBytes.U32((uint)tableOffset) };
        foreach (var entry in entries)
            parts.Add(entry.Payload);

        parts.Add(ArcBytes.I32(entries.Length));
        for (int index = 0; index < entries.Length; index++)
        {
            parts.Add(ArcBytes.U32(0));
            parts.Add(ArcBytes.I32(offsets[index]));
            parts.Add(ArcBytes.I32(entries[index].Payload.Length));
            parts.Add(ArcBytes.AsciiZ(entries[index].Name));
            parts.Add(ArcBytes.I64(0));
        }

        return ArcBytes.Concat([.. parts]);
    }

    private static ArcArchiveReader ReaderFor(byte[] archive) => new(new MemoryStream(archive));

    [Fact]
    public void ReadingAnEntryYieldsExactlyItsBytes()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray()), ("two.txt", "second"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[1]);

        Assert.Equal(6, stream.Length);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        Assert.Equal("second", Encoding.ASCII.GetString(copy.ToArray()));
    }

    [Fact]
    public void ReadingNeverReturnsBytesFromTheFollowingEntry()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray()), ("two.txt", "second"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);
        var buffer = new byte[100];
        int read = stream.Read(buffer, 0, buffer.Length);

        Assert.Equal(5, read);
        Assert.Equal("first", Encoding.ASCII.GetString(buffer, 0, read));
    }

    [Fact]
    public void ReadingAtTheEndReturnsZero()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);
        stream.Seek(0, SeekOrigin.End);

        Assert.Equal(0, stream.Read(new byte[4], 0, 4));
    }

    [Fact]
    public void SeekingPastTheEndIsAllowedAndReadsNothing()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);
        stream.Position = 500;

        Assert.Equal(500, stream.Position);
        Assert.Equal(0, stream.Read(new byte[4], 0, 4));
    }

    [Fact]
    public void SeekingPastTheEndWithAWrappingOffsetIsAllowed()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);
        long position = stream.Seek(long.MaxValue, SeekOrigin.End);

        Assert.True(position >= stream.Length);
        Assert.Equal(0, stream.Read(new byte[4], 0, 4));
    }

    [Fact]
    public void AnEntryWhoseExtentWrapsTheArithmeticIsRefused()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();
        var forged = archive.Entries[0] with { Offset = long.MaxValue - 5, Size = 10 };

        Assert.Throws<ArgumentOutOfRangeException>(() => reader.OpenEntry(forged));
    }

    [Fact]
    public void SeekingBackToZeroRereadsTheSameBytes()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);
        var first = new byte[5];
        stream.ReadExactly(first);
        stream.Seek(0, SeekOrigin.Begin);
        var second = new byte[5];
        stream.ReadExactly(second);

        Assert.Equal(first, second);
    }

    [Fact]
    public void SeeksRelativeToTheCurrentPositionAndTheEnd()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);

        Assert.Equal(2, stream.Seek(2, SeekOrigin.Begin));
        Assert.Equal(3, stream.Seek(1, SeekOrigin.Current));
        Assert.Equal(0, stream.Seek(-5, SeekOrigin.End));
    }

    [Fact]
    public void SeekingBeforeTheStartIsRefused()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);

        Assert.Throws<IOException>(() => stream.Seek(-1, SeekOrigin.Begin));
    }

    [Fact]
    public void ANegativePositionIsRefused()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);

        Assert.Throws<ArgumentOutOfRangeException>(() => stream.Position = -1);
    }

    [Fact]
    public void TheViewIsReadOnly()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);

        Assert.True(stream.CanRead);
        Assert.True(stream.CanSeek);
        Assert.False(stream.CanWrite);
        Assert.Throws<NotSupportedException>(() => stream.Write(new byte[1], 0, 1));
        Assert.Throws<NotSupportedException>(() => stream.SetLength(3));
    }

    [Fact]
    public void AnEntryReachingPastTheEndOfTheArchiveIsRefused()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();
        var forged = archive.Entries[0] with { Offset = archive.Length, Size = 10 };

        Assert.Throws<ArgumentOutOfRangeException>(() => reader.OpenEntry(forged));
    }

    [Fact]
    public void ANegativeEntryExtentIsRefused()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();
        var forged = archive.Entries[0] with { Size = -1 };

        Assert.Throws<ArgumentOutOfRangeException>(() => reader.OpenEntry(forged));
    }
}
```

- [ ] **Step 2: Run the tests**

Run: `dotnet test Gizmo86.sln --filter "FullyQualifiedName~ArcEntryStreamTests"`
Expected: PASS, 13 tests. Most pass immediately because `BoundedReadStream` was written in Task 2, but the two new regressions below are expected to FAIL on the first run and drive the Task 3 fix round:

- `AnEntryWhoseExtentWrapsTheArithmeticIsRefused` â€” forges `Offset = long.MaxValue - 5, Size = 10`. The constructor guard `start + length > inner.Length` wraps to a negative number, so a forged range is accepted and the view lies about its own `Length`.
- `SeekingPastTheEndWithAWrappingOffsetIsAllowed` â€” `Seek(long.MaxValue, SeekOrigin.End)`. `_length + offset` wraps, so a past-end seek is refused with `IOException` even though setting `Position` past the end is allowed.

If `AnEntryReachingPastTheEndOfTheArchiveIsRefused` fails, the reader's range check is comparing against the wrong bound.

- [ ] **Step 3: Commit**

```bash
git add src/Gizmo86.Core.Tests/ArcEntryStreamTests.cs
git commit -m "Cover archive entry stream bounds, seeking, and read-only behaviour"
```

---

### Task 4: CLI harness

Gives the format a manual surface, which is how the four misnamed images become visible to a human instead of looking like corruption.

**Files:**
- Modify: `src/Gizmo86.Cli/Program.cs`

**Interfaces:**
- Consumes: `ArcArchiveReader(Stream)`, `.Read(string?)`, `.OpenEntry(ArcEntry)`, `ArcFormatException`, `ArcEntry`.
- Produces: `gizmo86 arc list <archive>` and `gizmo86 arc verify <archive> --against <loose-dir>`; exit code `0` success, `1` handled failure, `2` usage.

- [ ] **Step 1: Rewrite Program.cs**

Replace the whole of `src/Gizmo86.Cli/Program.cs` with:

```csharp
using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core;
using Gizmo86.Core.Archives;

if (args.Length == 2 && string.Equals(args[0], "scan", StringComparison.OrdinalIgnoreCase))
    return Scan(args[1]);

if (args.Length == 3 && string.Equals(args[0], "arc", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "list", StringComparison.OrdinalIgnoreCase))
    return List(args[2]);

if (args.Length == 5 && string.Equals(args[0], "arc", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "verify", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[3], "--against", StringComparison.OrdinalIgnoreCase))
    return Verify(args[2], args[4]);

Console.Error.WriteLine("Usage:");
Console.Error.WriteLine("  gizmo86 scan <PC game folder>");
Console.Error.WriteLine("  gizmo86 arc list <archive>");
Console.Error.WriteLine("  gizmo86 arc verify <archive> --against <loose-dir>");
return 2;

int Scan(string path)
{
    try
    {
        var snapshot = GameInstallScanner.Scan(path);
        Console.WriteLine(JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }
    catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine(error.Message);
        return 1;
    }
}

int List(string archivePath)
{
    try
    {
        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read(Path.GetFileName(archivePath));

        Console.WriteLine($"{archive.SourceName}: {archive.Entries.Count} entries, {archive.Length} bytes, table at {archive.Header.TableOffset}");
        foreach (var entry in archive.Entries)
            Console.WriteLine($"  {entry.Offset,12}  {entry.Size,12}  {Quoted(entry.Name)}");

        return 0;
    }
    catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"{Path.GetFileName(archivePath)}: {error.Message}");
        return 1;
    }
}

int Verify(string archivePath, string looseDirectory)
{
    // Declared outside the try so a failure anywhere below can still report what the
    // run had already established, and so it can name the side that actually failed
    // rather than always blaming the archive.
    var problems = new List<string>();
    var matchedLooseNames = new HashSet<string>(StringComparer.Ordinal);
    var nameDifferences = new List<string>();
    string subject = Path.GetFileName(archivePath);
    int matched = 0;

    try
    {
        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read(Path.GetFileName(archivePath));

        // A zero-entry archive is legal and the data contains a real 0-byte one, so
        // parsing it as empty is correct. Reporting success for it would not be: the
        // run checked nothing, and "0 of 0" reads as a clean bill of health.
        if (archive.Entries.Count == 0)
        {
            Console.WriteLine($"{archive.SourceName}: the archive contains no entries, so there was nothing to verify.");
            return 1;
        }

        if (!Directory.Exists(looseDirectory))
        {
            Console.WriteLine($"loose tree {looseDirectory}: the directory does not exist, so there was nothing to verify.");
            return 1;
        }

        // Enumerated before the entries are read, because the distinct-file count is
        // kept in terms of the names this directory actually lists rather than the
        // names the archive stores. The listing is the only observation of the loose
        // side that does not depend on guessing how the filesystem resolves a name.
        var looseNames = Directory.EnumerateFiles(looseDirectory)
            .Select(Path.GetFileName)
            .OfType<string>()
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        var looseNameSet = looseNames.ToHashSet(StringComparer.Ordinal);

        foreach (var entry in archive.Entries)
        {
            subject = Path.GetFileName(archivePath);
            string loose = Path.Combine(looseDirectory, entry.Name);

            try
            {
                // File.Exists is also false for a name that is a directory or that the
                // ACL denies, so the wording must not claim the file is absent.
                if (!File.Exists(loose))
                {
                    problems.Add($"MISMATCH missing or unreadable in the loose tree: {Quoted(entry.Name)}");
                    continue;
                }

                if (new FileInfo(loose).Length != entry.Size)
                {
                    problems.Add($"MISMATCH size differs: {Quoted(entry.Name)} archive={entry.Size} loose={new FileInfo(loose).Length}");
                    continue;
                }

                // The archive stays in the label: this is a read of the *archive's* copy
                // of the entry, and the entry name alone would not say which file failed.
                subject = $"{archive.SourceName} entry {Quoted(entry.Name)}";
                byte[] archiveHash;
                using (var entryStream = reader.OpenEntry(entry))
                    archiveHash = SHA256.HashData(entryStream);

                subject = loose;
                byte[] looseHash;
                using (var looseStream = File.OpenRead(loose))
                    looseHash = SHA256.HashData(looseStream);

                if (!archiveHash.AsSpan().SequenceEqual(looseHash))
                {
                    problems.Add($"MISMATCH hash differs: {Quoted(entry.Name)}");
                    continue;
                }

                matched++;

                // Counted from the loose side: the set holds the names this directory
                // lists, not the names the archive stores. Two entries that reach one
                // listed name therefore count once, and two entries that reach two
                // listed names count twice, with nothing assumed about the filesystem.
                string? resolved = ResolvedLooseName(entry.Name, looseNameSet, looseNames);
                if (resolved != null)
                    matchedLooseNames.Add(resolved);
            }
            catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                // One unreadable loose file must not discard the entries already
                // checked, so the failure is recorded and the run carries on.
                problems.Add($"UNREADABLE {subject}: {error.Message}");
            }
        }

        subject = looseDirectory;
        var archiveNames = archive.Entries.Select(entry => entry.Name).ToHashSet(StringComparer.Ordinal);

        // Which archive entries a loose name could be a variant of. Grouped by a fold
        // of case and trailing punctuation, which is a question about the two name
        // strings and not a claim about the directory: a case-sensitive tree can hold
        // "Foo" and "foo" as two files, and this grouping says nothing either way. It
        // only decides which entry names are worth pointing at, and every name the
        // grouping touches is still reported in full below.
        //
        // Names are never trimmed, folded or rewritten on the way in or out: the
        // reader's contract is to reproduce them byte-for-byte, so normalising would
        // destroy the property ticket 3 depends on.
        var variants = archive.Entries
            .Where(entry => !looseNameSet.Contains(entry.Name))
            .GroupBy(entry => NameVariantKey(entry.Name), StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Select(entry => entry.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal);

        // Not an either/or: a loose file with no exact archive-name match is always
        // listed, and is annotated as well when some entry name resembles it. The
        // exclusive form dropped the file from the reported set whenever it was
        // annotated, so a file the tree had renamed was reported under one label
        // instead of two, and the annotation's claim to have classified it away from
        // the extras list is exactly the kind of unobserved filesystem assertion this
        // section avoids.
        var extras = new List<string>();
        foreach (string name in looseNames)
        {
            if (archiveNames.Contains(name))
                continue;

            extras.Add(name);

            if (variants.TryGetValue(NameVariantKey(name), out var entryNames))
                nameDifferences.Add($"NAME DIFFERS loose {Quoted(name)} and archive entry {Describe(entryNames)} differ only by case or trailing punctuation, which Windows resolves to a single file - neither name is an exact match for the other");
        }

        // Printed only when it says something: when the two numbers are equal the
        // parenthetical restates the summary, so it is shown only when the entries
        // read fewer distinct listed names than there were entries.
        string summary = $"{archive.SourceName}: {matched} of {archive.Entries.Count} entries match";
        if (matchedLooseNames.Count != matched)
            summary += $" ({matched} entries read {matchedLooseNames.Count} distinct loose file(s))";
        if (nameDifferences.Count > 0)
            summary += $"; {nameDifferences.Count} loose/archive name difference(s) noted below";

        Console.WriteLine($"{summary} {looseDirectory}");

        // One cap for both name listings so the annotations cannot outgrow the extras
        // list they sit beside.
        const int ListedNamesShown = 20;

        foreach (string problem in problems)
            Console.WriteLine($"  {problem}");

        // Capped for the same reason as the extras list: a tree extracted with altered
        // casing yields one annotation per file, and the count of what was cut is stated
        // so nothing is silently dropped. The summary above still reports every one of
        // them, so the cap only bounds the listing.
        foreach (string difference in nameDifferences.Take(ListedNamesShown))
            Console.WriteLine($"  {difference}");

        int differencesOmitted = nameDifferences.Count - ListedNamesShown;
        if (differencesOmitted > 0)
            Console.WriteLine($"  and {differencesOmitted} more name difference(s) not shown");

        if (extras.Count > 0)
        {
            // Names are quoted, so the separator cannot be confused with a space inside
            // a name, and the list is capped so a whole loose tree cannot become one
            // unreadable line. Everything cut is accounted for rather than dropped.
            string shown = string.Join(", ", extras.Take(ListedNamesShown).Select(Quoted));
            string omitted = extras.Count > ListedNamesShown
                ? $", and {extras.Count - ListedNamesShown} more not shown"
                : string.Empty;

            // "No exact archive-name match" is the fact that was actually computed, and
            // it is true on every filesystem. "Not an archive entry" was the stronger
            // claim, and it was wrong for a file the tree had to store under a trimmed
            // name: that file is a verified asset, so calling it not an entry read as a
            // missing-asset problem when nothing was missing.
            Console.WriteLine($"  {extras.Count} loose file(s) have no exact archive-name match: {shown}{omitted}");

            // Only worth saying when it is actually on the list, which it is for a tree
            // this tool extracted but not for an arbitrary directory of loose assets.
            if (extras.Contains("files.list", StringComparer.Ordinal))
                Console.WriteLine("  (a files.list here is the extractor's own manifest, not a game asset)");
        }

        return problems.Count == 0 ? 0 : 1;
    }
    catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException)
    {
        // A run that dies part way through still shows the problems it had found.
        foreach (string problem in problems)
            Console.WriteLine($"  {problem}");

        Console.Error.WriteLine($"{subject}: {error.Message}");
        return 1;
    }
}

// Names are printed inside double quotes everywhere, so a leading or trailing space is
// visible rather than invisible, and a name reads the same way in `list` and `verify`.
static string Quoted(string name) => $"\"{name.Replace("\"", "\\\"", StringComparison.Ordinal)}\"";

// Folds case and trailing spaces/dots so that two names differing only in those ways
// land on one key. This is arithmetic on two strings and nothing more: it identifies
// names that differ only by case or trailing punctuation, and it deliberately says
// nothing about how any filesystem resolves them. Whether such a pair is one file or
// two is a property of the loose directory, which the tool does not detect and must
// not report on, so every message built on this key claims a difference and not a
// resolution.
static string NameVariantKey(string name) => name.TrimEnd(' ', '.').ToUpperInvariant();

// The listed loose name a matched entry read. Normally that is the entry's own name,
// and the listing settles it. It differs only when the tree cannot store the name
// verbatim - the Win32 trailing space/dot case, where the entry's name is absent from
// the listing because the filesystem trimmed it on the way in - and then the match is
// attributed to the one listed name it varies from. That fallback is reached only
// when the entry's own name is not listed, which means the tree did rewrite it, and a
// tree that rewrote a name cannot also hold two listed names sharing its fold: Win32
// strips trailing punctuation outright and compares case-insensitively, so at most one
// of them can exist. Returning null means the read file is not in the listing under
// any spelling, and it is left out of the count rather than guessed at.
static string? ResolvedLooseName(string entryName, HashSet<string> looseNameSet, string[] looseNames)
{
    if (looseNameSet.Contains(entryName))
        return entryName;

    return looseNames.FirstOrDefault(name => NameVariantKey(name) == NameVariantKey(entryName));
}

static string Describe(string[] entryNames) => entryNames.Length == 1
    ? Quoted(entryNames[0])
    : $"one of {string.Join(", ", entryNames.Select(Quoted))}";
```

Expected exit code `0` and:

```
fonts.arc: 2 entries, 18636 bytes, table at 18567
           4           10000  "systemfont"
       10004           8563  "pitfall_harry"
```

- [ ] **Step 4: Run `arc list` against a misnamed image**

Run: `dotnet run --project src/Gizmo86.Cli -- arc list 'D:\Games\Pitfall - TLE\Game\data\brush.arc'`
Expected exit code `1` and a message on stderr containing `424D3630` â€” the leading bytes that give it away as a BMP.

- [ ] **Step 5: Run `arc verify` against the loose tree**

Run: `dotnet run --project src/Gizmo86.Cli -- arc verify 'D:\Games\Pitfall - TLE\Game\data\fonts.arc' --against 'C:\Users\Nick\Downloads\Sort\PITFALL\PC\fonts'`
Expected exit code `0`, `2 of 2 entries match`, and one informational line naming `files.list` as not being an archive entry.

- [ ] **Step 6: Verify the texture archive end to end**

Run: `dotnet run --project src/Gizmo86.Cli -- arc verify 'D:\Games\Pitfall - TLE\Game\data\textures.arc' --against 'C:\Users\Nick\Downloads\Sort\PITFALL\PC\textures'`
Expected exit code `0` and `1703 of 1703 entries match`, **plus** a `NAME COLLISION` line for `p_plant_mushroom_02`: the archive stores that name with a trailing `0x20`, Windows strips it when resolving the loose file, and the hash still matches. The collision line is a naming disclosure, not a failure, so the exit code stays `0`.

Do not compare this run's output line-for-line against a captured baseline expecting only the match count — the collision and extras lines are part of correct output, and which ones appear depends on which loose directories happen to be extracted. Assert the match count, the exit code, and the presence of the collision line.

The real data has **18** such entries across all 15 conforming archives: 16 trailing-space and 2 trailing-dot, in `models.arc` (1), `samples.arc` (11), `shaders.arc` (5) and `textures.arc` (1). Only the `textures` one surfaces while the loose tree holds just `fonts` and `textures`. In `shaders.arc` four entries end in a space, and because Windows trims before resolving, one of them resolves to a *different* entry's file — caught on size rather than passing silently. That asymmetry is why names are disclosed rather than normalised.

- [ ] **Step 7: Confirm the pre-existing `scan` command still works**

Run: `dotnet run --project src/Gizmo86.Cli -- scan 'D:\Games\Pitfall - TLE'`
Expected exit code `0` and output byte-identical to the pre-change baseline.

Capture the baseline with a byte-exact redirection and **not** with PowerShell's `>` or `Out-File`, which re-encodes native command output to UTF-16LE and adds a BOM, making a byte comparison meaningless. Use `cmd /c "... > out.json"` and compare with `fc /b`, or compare SHA-256 digests of the two captures. "Exit code 0" and "looks the same" are not sufficient — if the dispatch rewrite changed `scan` behaviour, the digest is what will catch it.

- [ ] **Step 8: Commit**

```bash
git add src/Gizmo86.Cli/Program.cs
git commit -m "Add arc list and arc verify commands to the CLI"
```

A follow-up fix round is expected: the first review of this task found that the `verify`
extras check reported a file as "not an archive entry" when the archive genuinely contains
that name under a Windows-collidable spelling, and that a zero-entry archive exited `0`
having verified nothing. The `Verify` body above is the post-fix shape.

Note the wording choices in the second fix round, which a reader must not "simplify" away:

- The listed-loose-files line says these files **have no exact archive-name match**, not that
  they are "not archive entries". A Win32-trimmed match really is an archive entry, under a
  name the loose tree cannot store verbatim, so the stronger phrasing is the false one.
- The per-file annotation says the two names **differ** and that Windows would resolve them
  to a single file. It never asserts they *are* the same file, because the tool cannot
  observe the filesystem's case sensitivity without asking the OS. Deliberately no
  `OperatingSystem.IsWindows()` guard, because case sensitivity on Windows is a per-directory
  flag and such a guard cannot distinguish a case-sensitive directory from a normal one.
- The distinct-file count is taken from the loose side — the number of listed loose names a
  match consumed — not from folded archive names, and the parenthetical is printed only when
  the counts differ, so it can never restate the summary.

An exact answer would need per-directory `GetFileInformationByHandleEx` with
`FileCaseSensitiveInfo`; that was prototyped, verified working, and deliberately not shipped
because it is Windows-only unmanaged interop in a cross-platform CLI to settle a diagnostic
that moves no exit code. Re-derive that trade-off before adding it.

---

### Task 5: Live verification against the real installation

The proof the ticket exists for. These tests assert research results, so a future change that breaks the layout fails by name instead of quietly mis-parsing.

**Files:**
- Create: `src/Gizmo86.Core.Tests/LiveArcArchiveTests.cs`
- Create: `src/Gizmo86.Core.Tests/LiveArcVariantScanTests.cs`

**Interfaces:**
- Consumes: `GameFixture.OpenArchiveReadOnly`, `ArcArchiveReader`, `OpenEntry`.
- Produces: nothing new.

- [ ] **Step 1: Write the font and texture tests**

`src/Gizmo86.Core.Tests/LiveArcArchiveTests.cs`:

```csharp
using System.Security.Cryptography;
using System.Text;
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class LiveArcArchiveTests
{
    private static byte[] Hash(ArcArchiveReader reader, ArcEntry entry)
    {
        using var stream = reader.OpenEntry(entry);
        return SHA256.HashData(stream);
    }

    [LooseTreeFact]
    public void FontsArcHasTwoEntriesMatchingTheLooseTreeByteForByte()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("fonts.arc");
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read("fonts.arc");

        Assert.Equal(18_636, archive.Length);
        Assert.Equal(18_567u, archive.Header.TableOffset);
        Assert.Equal(["systemfont", "pitfall_harry"], archive.Entries.Select(entry => entry.Name));
        Assert.Equal([4L, 10_004L], archive.Entries.Select(entry => entry.Offset));
        Assert.Equal([10_000L, 8_563L], archive.Entries.Select(entry => entry.Size));

        foreach (var entry in archive.Entries)
        {
            string loose = Path.Combine(fixture.LooseTree!, "fonts", entry.Name);
            Assert.True(File.Exists(loose), $"loose file missing: {loose}");
            Assert.Equal(entry.Size, new FileInfo(loose).Length);

            using var looseStream = File.OpenRead(loose);
            Assert.True(Hash(reader, entry).AsSpan().SequenceEqual(SHA256.HashData(looseStream)), $"hash differs: {entry.Name}");
        }
    }

    [LooseTreeFact]
    public void TexturesArcHasSeventeenZeroThreeEntriesAllMatchingTheLooseTree()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("textures.arc");
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read("textures.arc");

        Assert.Equal(1_703, archive.Entries.Count);
        Assert.Equal(39_496_516, archive.Length);
        Assert.Equal(39_428_336u, archive.Header.TableOffset);

        var problems = new List<string>();
        foreach (var entry in archive.Entries)
        {
            string loose = Path.Combine(fixture.LooseTree!, "textures", entry.Name);
            if (!File.Exists(loose))
            {
                problems.Add($"missing loose file: {entry.Name}");
                continue;
            }

            if (new FileInfo(loose).Length != entry.Size)
            {
                problems.Add($"size differs: {entry.Name}");
                continue;
            }

            using var looseStream = File.OpenRead(loose);
            if (!Hash(reader, entry).AsSpan().SequenceEqual(SHA256.HashData(looseStream)))
                problems.Add($"hash differs: {entry.Name}");
        }

        Assert.Empty(problems);
    }

    [GameFact]
    public void PaddedArchivesKeepTheirGaps()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("sounds.arc");
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read("sounds.arc");

        // sounds.arc aligns every payload to 64 bytes, so entries are NOT contiguous.
        Assert.All(archive.Entries, entry => Assert.Equal(0, entry.Offset % 64));
        Assert.NotEqual(
            archive.Entries[0].Offset + archive.Entries[0].Size,
            archive.Entries[1].Offset);
    }

    [GameFact]
    public void EveryRealEntryNameIsUsableAsAFileName()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("models.arc");
        var archive = new ArcArchiveReader(file).Read("models.arc");

        Assert.All(archive.Entries, entry =>
        {
            Assert.DoesNotContain('/', entry.Name);
            Assert.DoesNotContain('\\', entry.Name);
            Assert.All(entry.Name, character => Assert.InRange(character, ' ', '~'));
            Assert.NotEqual(".", entry.Name);
            Assert.NotEqual("..", entry.Name);
        });
    }
}

internal static class ArcTableMath
{
    public static long EndOffset(uint tableOffset, IEnumerable<ArcEntry> entries) =>
        tableOffset + 4 + entries.Sum(entry => 21 + Encoding.ASCII.GetByteCount(entry.Name));
}
```

- [ ] **Step 2: Write the variant scan tests**

`src/Gizmo86.Core.Tests/LiveArcVariantScanTests.cs`:

```csharp
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class LiveArcVariantScanTests
{
    // One table, two projections. xUnit1038 is an *error*, not a warning, and refuses to
    // bind a two-column TheoryData to a one-parameter method — so the theories that only
    // need the archive name read a name-only projection of the same table. Deriving both
    // from one source also means a name dropped here silently narrows the coverage these
    // tests exist to provide, so keep them together.
    private static readonly (string Name, int Entries)[] RealArchiveTable =
    [
        ("animatio.arc", 1518),
        ("audiostr.arc", 68),
        ("binaries.arc", 3),
        ("characte.arc", 268),
        ("datasets.arc", 266),
        ("fonts.arc", 2),
        ("levels.arc", 90),
        ("models.arc", 1797),
        ("particle.arc", 650),
        ("quickdat.arc", 72),
        ("samples.arc", 2084),
        ("scripts.arc", 3584),
        ("shaders.arc", 2404),
        ("sounds.arc", 1813),
        ("textures.arc", 1703),
    ];

    public static TheoryData<string, int> RealArchives
    {
        get
        {
            var data = new TheoryData<string, int>();
            foreach (var (name, entries) in RealArchiveTable)
                data.Add(name, entries);
            return data;
        }
    }

    public static TheoryData<string> RealArchiveNames
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var (name, _) in RealArchiveTable)
                data.Add(name);
            return data;
        }
    }

    public static TheoryData<string> PaddedArchives => new()
    {
        "audiostr.arc",
        "datasets.arc",
        "samples.arc",
        "sounds.arc",
    };

    [GameTheory]
    [MemberData(nameof(RealArchives))]
    public void RealArchiveParsesToTheDocumentedEntryCount(string name, int expectedEntries)
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly(name);

        var archive = new ArcArchiveReader(file).Read(name);

        Assert.Equal(expectedEntries, archive.Entries.Count);

        // The last payload ends where the entry table begins. It does NOT end at the
        // end of the file: the table itself still has to be accounted for.
        Assert.Equal(archive.Header.TableOffset, archive.Entries[^1].Offset + archive.Entries[^1].Size);
    }

    [GameTheory]
    [MemberData(nameof(RealArchiveNames))]
    public void TheEntryTableEndsExactlyAtEndOfFile(string name)
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly(name);

        var archive = new ArcArchiveReader(file).Read(name);

        Assert.Equal(archive.Length, ArcTableMath.EndOffset(archive.Header.TableOffset, archive.Entries));
    }

    [GameTheory]
    [MemberData(nameof(RealArchiveNames))]
    public void EntryNamesAreUniqueOrdinalComparisons(string name)
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly(name);

        var archive = new ArcArchiveReader(file).Read(name);
        var names = archive.Entries.Select(entry => entry.Name).ToArray();

        Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
    }

    [GameTheory]
    [MemberData(nameof(PaddedArchives))]
    public void PaddedArchivesAreNotContiguousAndStillParseFully(string name)
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly(name);

        var archive = new ArcArchiveReader(file).Read(name);

        for (int i = 1; i < archive.Entries.Count; i++)
        {
            long previousEnd = archive.Entries[i - 1].Offset + archive.Entries[i - 1].Size;
            if (archive.Entries[i].Offset > previousEnd)
                return; // Found a gap, which is the point of this test.
        }

        Assert.Fail($"{name} was expected to contain alignment padding but every payload is contiguous.");
    }

    [GameFact]
    public void MoviesArcIsAnEmptyArchiveRatherThanAnError()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("movies.arc");

        var archive = new ArcArchiveReader(file).Read("movies.arc");

        Assert.Empty(archive.Entries);
        Assert.Equal(0, archive.Length);
    }

    [GameTheory]
    [InlineData("brush.arc", "424D3630")]
    [InlineData("damp.arc", "00000300")]
    [InlineData("fade.arc", "00000300")]
    [InlineData("Splash.arc", "424D3600")]
    public void MisnamedImageFilesAreRejectedWithTheirLeadingBytesNamed(string name, string expectedHex)
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly(name);

        var error = Assert.Throws<ArcFormatException>(() => new ArcArchiveReader(file).Read(name));

        Assert.Contains(expectedHex, error.Message, StringComparison.Ordinal);
    }

    [GameFact]
    public void TheDataDirectoryHoldsTwentyFilesEndingInArc()
    {
        var fixture = GameFixture.Discover();

        var archives = Directory.EnumerateFiles(fixture.ArchivePath(""))
            .Where(path => string.Equals(Path.GetExtension(path), ".arc", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.Equal(20, archives.Length);
    }
}
```

`fixture.ArchivePath("")` yields the data directory, because `Path.Combine` drops the empty segment.

- [ ] **Step 3: Run the live tests**

Run: `dotnet test Gizmo86.sln --filter "FullyQualifiedName~Live"`
Expected: **59 passed** from these two files — 4 in `LiveArcArchiveTests` (2 `[LooseTreeFact]`, 2 `[GameFact]`) and 55 in `LiveArcVariantScanTests` (three 15-row theories over `RealArchiveTable`, a 4-row padding theory, a 4-row misnamed-image theory, and 2 facts).

The filtered run reports **60**, not 59: `~Live` also substring-matches the pre-existing Task 1 test `GameFixtureTests.LiveFixtureOpensTheRealFontsArchiveReadOnly`. That is expected, not a duplicate. If you need Task 5's own count, filter by class.

If `TheDataDirectoryHoldsTwentyFilesEndingInArc` fails, the installation changed and the variant table in `docs/formats/arc.md` is out of date.

Two live-data facts that will mislead a future "improvement" here:

- The loose `textures` tree holds **1 704** files against **1 703** entries. The extra is `files.list` (35 819 B), the extractor's own manifest, which the archive does not store. (`___null` *is* a real stored entry — 96 B — and matches.) The comparison is therefore deliberately one-directional — every archive entry must exist in the tree, not the reverse. Do not "improve" it into a bidirectional check; that fails against a correct tree. The same applies to `fonts` (3 loose files vs 2 entries).
- **The hash tests depend on Win32 semantics, and that is not portable.** `textures.arc` stores `p_plant_mushroom_02 ` with a trailing space; the extracted file on disk is `p_plant_mushroom_02`, because Win32 path normalization strips trailing spaces and dots from path components. The test builds a path from the stored name and lets the OS resolve it, so it passes here, but on a case-sensitive filesystem that keeps the name verbatim it would miss. Keep that dependency explicit and commented — it is the concrete reason the writer in ticket 3 must reconcile names rather than round-trip them blindly.
- `RealArchiveTable` must stay a single table projected two ways. `xUnit1038` is an error, not a warning, and rejects a two-column `TheoryData` bound to a one-parameter method.

- [ ] **Step 4: Run the whole suite**

Run: `dotnet test Gizmo86.sln`
Expected: PASS with no skips on this machine.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core.Tests/LiveArcArchiveTests.cs src/Gizmo86.Core.Tests/LiveArcVariantScanTests.cs
git commit -m "Verify the ARC reader against the live game installation"
```

---

### Task 6: Format specification and README

Turns the research into the artefact ticket 3 is written against. The spec's whole point is that unknown fields are marked unknown, so a writer author knows exactly what they may and may not assume.

**Files:**
- Create: `docs/formats/arc.md`
- Modify: `README.md`

**Interfaces:**
- Consumes: every measured value established above.
- Produces: the format contract for ticket 3.

- [ ] **Step 1: Write `docs/formats/arc.md`**

Create `docs/formats/arc.md` with exactly this content:

````markdown
# ARC archive format

Read-only specification of the `.arc` containers shipped with the PC edition of
*Pitfall: The Lost Expedition*.

**Status:** read side settled and verified. Writing is unspecified â€” see
[Roadmap ticket 3](../ROADMAP.md).

Every field below is marked `confirmed` (reproduced from the real bytes) or
`unresolved` (present, carried verbatim, meaning unknown). Nothing marked
`unresolved` should be validated, recomputed, or trusted by a future writer
without new evidence.

## Provenance

- Source: `D:\Games\Pitfall - TLE\Game\data`, read-only, never modified.
- Reference tool: `PitfallARCTool.dll`, SHA-256
  `40BAC6D3CD055E4B08A5890B12277E29983BB998CFAEFE7FFB446EDBF48BF3CE`, consulted
  for hypotheses only and decompiled to test them. Its writer is known broken and
  its CRC and offset logic both diverge from the real archives.
- Loose hash oracle: `C:\Users\Nick\Downloads\Sort\PITFALL\PC`, used to confirm
  that extracted payload bytes equal archive payload bytes.
- Measurements taken 2026-09-26 against 15 real containers.
- No game asset is stored in this repository.

## Layout

```
offset 0        uint32  tableOffset        confirmed, little-endian
offset 4        ...    payload region     confirmed
offset T        int32   entryCount         confirmed, little-endian
offset T+4      entryCount x record       confirmed
end of file
```

A record is 12 bytes of fields, the name and its NUL terminator, and an 8-byte
timestamp â€” `21 + name.Length` bytes total.

| Offset in record | Width | Field | Status |
| --- | --- | --- | --- |
| 0 | 4 | `storedCrc` | **unresolved** |
| 4 | 4 | `offset`, absolute in the file | confirmed |
| 8 | 4 | `size`, in bytes | confirmed |
| 12 | n | `name`, ASCII, NUL-terminated, no length prefix | confirmed |
| 12+n | 1 | NUL terminator | confirmed |
| 13+n | 8 | `storedTimestamp` | **unresolved** |

All integers are little-endian. There is no separate directory and no separate
trailing region: the table at `tableOffset` is the only index.

## Payload region and alignment

Payloads begin at offset 4. Offsets are **authoritative** â€” never derive one by
summing sizes. Eleven of the fifteen containers are byte-tight, but four pad
each payload start to a fixed alignment with zero bytes:

| Archive | Alignment | Padding bytes |
| --- | --- | --- |
| `samples.arc` | 4 | 6,249 |
| `sounds.arc` | 64 | 57,966 |
| `audiostr.arc` | 2048 | 138,992 |
| `datasets.arc` | 4096 | 621,895 |

In all fifteen containers the last payload ends exactly at `tableOffset` and
entries appear in ascending offset order.

## Unresolved fields

**`storedCrc` is not a reproducible checksum.** It is not CRC-32 of the name, of
the name plus its NUL, or of the payload, under standard CRC-32 or under the
reference tool's reflected formulation. Across roughly 11,000 entries the match
count was zero apart from a handful of degenerate names. The reference tool
computes CRC-32 of the ASCII name only for entries *it* writes, so its
`GetFileIndexByCRC` cannot be relied on against retail archives. Carry the field
through unchanged; do not validate it.

**`storedTimestamp` has no established meaning.** Its high 32 bits are nearly
constant within an archive â€” one distinct value across `fonts.arc`, four across
`textures.arc` â€” so it behaves like a build stamp rather than a per-file
timestamp. The reference tool contradicts itself, using `DateTime.Now.ToFileTime()`
when adding an entry and epoch milliseconds when replacing one. Carry it through
unchanged.

## Archive inventory

Fifteen containers, one empty file, and four files that are not archives at all.

| File | Bytes | Entries | Note |
| --- | --- | --- | --- |
| `animatio.arc` | 32,860,890 | 1,518 | |
| `audiostr.arc` | 141,576 | 68 | 2048-byte alignment |
| `binaries.arc` | 58,103 | 3 | |
| `brush.arc` | 12,342 | â€” | **not an archive**: 64x64 24-bit BMP |
| `characte.arc` | 821,871 | 268 | |
| `datasets.arc` | 508,971,491 | 266 | 4096-byte alignment |
| `damp.arc` | 16,428 | â€” | **not an archive**: Targa 2.0, 128x128 |
| `fade.arc` | 16,428 | â€” | **not an archive**: Targa 2.0, 128x128 |
| `fonts.arc` | 18,636 | 2 | `systemfont`, `pitfall_harry` |
| `levels.arc` | 12,783,280 | 90 | |
| `models.arc` | 236,917,119 | 1,797 | |
| `movies.arc` | 0 | 0 | empty archive, not an error |
| `particle.arc` | 252,110 | 650 | |
| `quickdat.arc` | 985,254 | 72 | |
| `samples.arc` | 40,519,391 | 2,084 | 4-byte alignment |
| `scripts.arc` | 1,452,829 | 3,584 | |
| `shaders.arc` | 370,021 | 2,404 | |
| `sounds.arc` | 402,101 | 1,813 | 64-byte alignment |
| `Splash.arc` | 786,486 | â€” | **not an archive**: 512x512 24-bit BMP |
| `textures.arc` | 39,496,516 | 1,703 | |

Total: 16,322 entries across the fifteen containers, with no duplicate names, no
path separators, and no non-printable bytes in any name. Names run 2 to 60
characters.

## `files.list` is the extractor's manifest, not a game asset

`PC\fonts\files.list` and `PC\textures\files.list` list entry names as CRLF text
but are **not** entries of the corresponding archive. `fonts.arc` holds 2
entries against 3 loose files; `textures.arc` holds 1,703 against 1,704. The
`fonts` manifest is 27 bytes; the `textures` manifest is 35,819 bytes. Each
names exactly its archive's entries. (`___null` *is* a real `textures.arc`
entry at 96 bytes and matches — it is not the extra file.)

This resolves an earlier discrepancy: a rebuild that appeared to be two bytes
short was being compared against three payloads when only two game entries ever
existed. There was never a missing NUL terminator to find.

## `index.ind`

196,280 bytes, opening with `20 00 00 00` (32) followed by 32 offset/length
pairs. **Unresolved.** It is not an ARC container and no reader work depends on
it. Whether a writer must update it is an open question for ticket 3.

## How these claims were verified

- The layout was accepted only because all 15 real containers parse to a table
  ending exactly at EOF, and entry counts match independently measured values.
- Payload bytes were confirmed by streaming every entry of `fonts.arc` (2) and
  `textures.arc` (1,703) and comparing SHA-256 against the loose tree. All
  matched.
- The `unresolved` verdicts are negative results: candidate algorithms were
  implemented and rejected against every entry of every container.
- Padding and alignment were measured per archive by ordering entries by offset
  and summing the gaps, then confirming each gap is all zero bytes.

## Open questions for the writer

1. Must a rebuild reproduce the per-archive alignment padding, or does the game
   accept tightly packed payloads? Untested, and the most likely reason a naive
   rebuild would fail.
2. What may a writer put in `storedCrc` and `storedTimestamp` â€” copy the
   original values, or recompute?
3. Must `index.ind` change when an archive's size or contents change?
4. Which of these fields, if any, does the game's loader actually check?

Each needs a repeatable in-game check on a disposable copy before any asset is
declared replaceable.
````

- [ ] **Step 2: Update the README current-state paragraph**

In `README.md`, replace the first paragraph under `## Current state`:

```markdown
This is the first setup. The scanner fingerprints a selected PC game installation and lists its `.arc` files without changing them. A CLI and Avalonia desktop shell use the same core library. `.TNT` is reserved for app-managed mod packages; package creation, archive writing, texture replacement, and game launch are not implemented yet.
```

with:

```markdown
This is the first setup. The scanner fingerprints a selected PC game installation and lists its `.arc` files without changing them. A read-only archive reader parses the entry table of a `.arc` container, streams a single entry, and is verified against the installed game and an extracted reference tree. A CLI and Avalonia desktop shell use the same core library. `.TNT` is reserved for app-managed mod packages; package creation, archive writing, texture replacement, and game launch are not implemented yet.
```

- [ ] **Step 3: Add the arc commands to the README run block**

In `README.md`, replace the code block under `## Build and run` with:

````markdown
```powershell
dotnet build Gizmo86.sln
dotnet run --project src/Gizmo86.Cli -- scan 'D:\Games\Pitfall - TLE'
dotnet run --project src/Gizmo86.Cli -- arc list 'D:\Games\Pitfall - TLE\Game\data\fonts.arc'
dotnet run --project src/Gizmo86.Cli -- arc verify 'D:\Games\Pitfall - TLE\Game\data\textures.arc' --against 'C:\Users\Nick\Downloads\Sort\PITFALL\PC\textures'
dotnet run --project src/Gizmo86.Desktop
dotnet test Gizmo86.sln
```

The live tests read the game installation and the extracted tree. They skip
automatically when either is missing; point `GIZMO86_FIXTURE_ROOT` and
`GIZMO86_LOOSE_TREE` elsewhere to use a different copy. The archive format is
documented in [docs/formats/arc.md](docs/formats/arc.md).
````

- [ ] **Step 4: Verify the documented commands actually work**

Run each of the two `arc` lines from Step 3 verbatim.
Expected: `arc list` prints 2 entries for `fonts.arc`; `arc verify` prints `1703 of 1703 entries match`.

- [ ] **Step 5: Run the full build and test suite**

Run: `dotnet build Gizmo86.sln` then `dotnet test Gizmo86.sln`
Expected: both succeed, no warnings, no failures, no skips on this machine.

- [ ] **Step 6: Commit**

```bash
git add docs/formats/arc.md README.md
git commit -m "Document the ARC format and note the reader in the README"
```

---

## Self-review

**Spec coverage.** Every spec section maps to a task: settled format and its
corrections â†’ Task 2 and Task 6; scope in-scope list â†’ Tasks 2â€“5; non-goals â†’
respected by omission; architecture and public surface â†’ Task 2; error handling
rules â†’ Task 2's rejection tests; safety â†’ the `FileShare.Read` helper in Task 1
and the read-only view in Task 3; test strategy tiers â†’ Tasks 1â€“3 synthetic,
Task 5 live; `docs/formats/arc.md` â†’ Task 6; CLI â†’ Task 4; definition of done
items 1â€“7 â†’ Tasks 5, 2, 4, 6.

**Placeholder scan.** No `TBD`, no "add appropriate error handling", no
"similar to Task N". Every code step carries its full source. Every path, package
version, and measured constant is spelled out.

**Type consistency.** `ArcEntry` is constructed with `(Name, Offset, Size,
StoredCrc, StoredTimestamp)` in the reader and deconstructed as
`.Name/.Offset/.Size/.StoredCrc/.StoredTimestamp` in Tasks 3 and 5. `OpenEntry`
takes one argument everywhere. `ArcTableMath.EndOffset` is defined in Task 5 and
used only there. `GameFixture.OpenArchiveReadOnly` is defined in Task 1 and used
in Tasks 5. `ArcBytes.HeaderLength` is defined in Task 1 and used in Task 2.

**Deliberate deviations from the first draft of the spec**, both corrected in the
spec before this plan was written: the record wire size is `21 + name.Length`,
and `ArcArchiveReader` is a class holding the stream rather than a static class
with a disconnected `OpenEntry`.
