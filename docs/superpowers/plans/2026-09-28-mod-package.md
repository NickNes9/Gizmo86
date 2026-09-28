# Mod Package Format and Deterministic Build Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Define the app-managed `.TNT` mod package container, with a manifest that records asset
identity and hashes, a writer whose output is byte-identical for the same logical input, and a reader
that rejects anything it cannot trust.

**Architecture:** A new `Gizmo86.Core.Packages` namespace holds the model, the manifest validation,
canonical JSON, the deterministic writer and the strict reader. The package carries opaque
replacement blobs; it does not reference `Archives` or `Textures`, and it installs nothing. Payloads
are content-addressed (`payloads/<sha256>`) and stored uncompressed, so determinism follows from six
explicit controls with no bookkeeping: stored compression, sorted entry order, sorted manifest
arrays, a fixed entry timestamp, a normalised ZIP platform byte, and canonical serialisation
including its JSON encoder.

**Tech Stack:** C# 13 / .NET 9, `System.IO.Compression.ZipArchive` (BCL), `System.Text.Json` (BCL),
`System.Security.Cryptography.SHA256` (BCL), xunit.v3 for tests. No new `PackageReference`.

**Spec:** `docs/superpowers/specs/2026-09-28-mod-package-design.md` - the plan argues from the spec,
so the spec travels with it; executors read both.

## Global Constraints

These apply to every task. Copy them verbatim into each task dispatch.

- `Gizmo86.Core` and `Gizmo86.Cli` are **BCL-only**: zero `PackageReference` entries. The test project
  uses only the SDK plus the pre-existing xunit.v3 packages.
- `namespace Gizmo86.Core.Packages;` - file-scoped namespaces, matching the existing
  `Gizmo86.Core.Archives` and `Gizmo86.Core.Textures` files.
- Pure ASCII in every file. No em dashes, curly quotes, or any character above `0x7E` in source
  or comments. Use `-` for a dash.
- LF line endings in the index, no BOM, trailing newline. Policy is `.gitattributes` as
  `* text=auto eol=lf`.
- No XML doc comments. Explain intent in ordinary `//` comments where a comment earns its place.
- `System.Linq` may be used in the new `Gizmo86.Core.Packages` namespace and in
  `Gizmo86.Cli`, which is collection-oriented and BCL-only. The existing hot decode paths
  (`Textures/**`) stay span-and-loop based and are not touched by this work.
- Stage files by explicit path. Never `git add -A`.
- Commit messages are lowercase, imperative, and follow the existing pattern
  (`feat(core): ...`, `fix(core): ...`, `docs: ...`).
- Determinism is a hard requirement: same logical input, byte-identical output, on any machine or
  runtime.
- A test must be able to fail for the right reason. When several guards could produce the same
  exception type, assert on the message so the fact identifies which guard fired.
- `ModPackage` must not reference `Archives` or `Textures`. `GameArchiveLookup` is the one
  exception, added in Task 5: resolving a recipe's `(category, name)` to original bytes means
  opening the game's archive, and that is read side, not the replacement side. It still must not
  reference `Textures`. Any *other* need for `Archives` is a design error: stop and report.

## File Structure

Created:

| File | Responsibility |
| --- | --- |
| `src/Gizmo86.Core/Packages/ModPackage.cs` | Format constants: `.TNT` extension, schema version, entry-name helpers. |
| `src/Gizmo86.Core/Packages/ModPackageException.cs` | The single format-error exception type. |
| `src/Gizmo86.Core/Packages/ModManifest.cs` | Manifest records and all field validation. No I/O, no JSON. |
| `src/Gizmo86.Core/Packages/ModManifestJson.cs` | Canonical serialisation and strict deserialisation. |
| `src/Gizmo86.Core/Packages/ModPackageWriter.cs` | Deterministic build. |
| `src/Gizmo86.Core/Packages/ModPackageReader.cs` | Open, validate, verify. Returns `ModPackageContents`. |
| `src/Gizmo86.Core/Packages/ModPackageContents.cs` | The read result: manifest plus payload access. |
| `src/Gizmo86.Core/Packages/GameArchiveLookup.cs` | Resolves a recipe's (category, name) to original bytes. Added in Task 5. |
| `src/Gizmo86.Core/Packages/ModBuildRecipe.cs` | The CLI build input, loaded from JSON. |
| `src/Gizmo86.Core.Tests/ModManifestTests.cs` | Field validation. |
| `src/Gizmo86.Core.Tests/ModManifestJsonTests.cs` | Canonical bytes, round trip, unknown properties. |
| `src/Gizmo86.Core.Tests/ModPackageWriterTests.cs` | Determinism, ordering, dedup, entry shape. |
| `src/Gizmo86.Core.Tests/ModPackageReaderTests.cs` | Happy path, verification, the rejection matrix. |
| `src/Gizmo86.Core.Tests/ModPackageTestZip.cs` | Test helper: builds a hostile ZIP with arbitrary entries. |
| `src/Gizmo86.Core.Tests/ModBuildRecipeTests.cs` | Recipe loading. |
| `src/Gizmo86.Core.Tests/LiveModPackageTests.cs` | A package carries a real texture that still decodes. The payload is byte-identical; the RGBA is not, and cannot be. |
| `src/Gizmo86.Core.Tests/GameArchiveLookupTests.cs` | Category-to-archive resolution and its refusals. Added in Task 5. |
| `src/Gizmo86.Core.Tests/ReencodeBudget.cs` | The re-encode tolerance, shared by the two live tests. Added in Task 6. |

Deleted: `src/Gizmo86.Core/ModPackage.cs` (its two constants move to
`src/Gizmo86.Core/Packages/ModPackage.cs`; nothing else in the repo references them, verified).

Modified: `src/Gizmo86.Cli/Program.cs`, `src/Gizmo86.Desktop/MainWindow.cs` (interpolates
`ModPackage.Extension`, which is why the namespace move touched it), `README.md`, `docs/ROADMAP.md`.

---

### Task 1: Manifest model and field validation

**Files:**
- Create: `src/Gizmo86.Core/Packages/ModPackage.cs`
- Create: `src/Gizmo86.Core/Packages/ModPackageException.cs`
- Create: `src/Gizmo86.Core/Packages/ModManifest.cs`
- Delete: `src/Gizmo86.Core/ModPackage.cs`
- Test: `src/Gizmo86.Core.Tests/ModManifestTests.cs`

**Interfaces:**
- Consumes: nothing. This is the foundation.
- Produces:
  - `namespace Gizmo86.Core.Packages;`
  - `public static class ModPackage` with `public const string Extension = ".TNT";`
    `public const int SchemaVersion = 1;` `public const string ManifestEntryName = "manifest.json";`
    `public const string PayloadDirectory = "payloads/";` and
    `public static string PayloadEntryName(string sha256)` returning `PayloadDirectory + sha256`.
  - `public sealed class ModPackageException : Exception` with `(string message)` and
    `(string message, Exception inner)` constructors.
  - `public sealed record ModArchiveFingerprint(string Name, long Length, string Sha256);`
  - `public sealed record ModGameFingerprint(string ExecutableSha256, string IndexSha256, IReadOnlyList<ModArchiveFingerprint> Archives);`
  - `public sealed record ModAssetEntry(string Category, string Name, string OriginalSha256, string ReplacementSha256, string Payload);`
  - `public sealed record ModManifest(int SchemaVersion, string Title, string Author, string Version, ModGameFingerprint SupportedGame, IReadOnlyList<ModAssetEntry> Assets, IReadOnlyList<string> Dependencies, IReadOnlyList<string> Conflicts, string? RuntimeSettings);`
  - `public static class ModManifestValidator` with `public static void Validate(ModManifest manifest)`
    throwing `ModPackageException`, and `public static bool IsSha256Hex(string value)` returning
    `true` only for exactly 64 lowercase hex characters.

- [ ] **Step 1: Write the failing tests**

Create `src/Gizmo86.Core.Tests/ModManifestTests.cs`:

```csharp
using Gizmo86.Core.Packages;

namespace Gizmo86.Core.Tests;

public class ModManifestTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string OtherHash = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

    private static ModAssetEntry Asset(string category = "textures", string name = "quickclaw_body") =>
        new(category, name, Hash, OtherHash, ModPackage.PayloadEntryName(OtherHash));

    private static ModManifest Manifest(
        int schemaVersion = ModPackage.SchemaVersion,
        string title = "A mod",
        string author = "Someone",
        string version = "1.0.0",
        IReadOnlyList<ModAssetEntry>? assets = null) =>
        new(
            schemaVersion,
            title,
            author,
            version,
            new ModGameFingerprint(Hash, OtherHash, [new ModArchiveFingerprint("textures.arc", 10, Hash)]),
            assets ?? [Asset()],
            [],
            [],
            null);

    [Fact]
    public void ValidManifestPasses()
    {
        var manifest = Manifest();
        ModManifestValidator.Validate(manifest);
    }

    [Fact]
    public void RejectsUnsupportedSchemaVersion()
    {
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(Manifest(schemaVersion: 2)));
        Assert.Contains("schemaVersion 2", error.Message);
        Assert.Contains("this build requires 1", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void RejectsBlankTitleAuthorOrVersion(string blank)
    {
        Assert.Contains("title", Assert.Throws<ModPackageException>(
            () => ModManifestValidator.Validate(Manifest(title: blank))).Message);
        Assert.Contains("author", Assert.Throws<ModPackageException>(
            () => ModManifestValidator.Validate(Manifest(author: blank))).Message);
        Assert.Contains("version", Assert.Throws<ModPackageException>(
            () => ModManifestValidator.Validate(Manifest(version: blank))).Message);
    }

    [Theory]
    [InlineData("0123")]                                              // too short
    [InlineData("0123456789ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef")]  // uppercase
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdeg")]  // not hex
    public void RejectsMalformedHashes(string malformed)
    {
        // The malformed value goes INTO the manifest, so the throw comes from the guard under
        // test. Building a manifest of valid hashes and asserting a throw would fail for the
        // wrong reason.
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(
            Manifest(assets: [new ModAssetEntry("textures", "quickclaw_body", malformed, OtherHash, ModPackage.PayloadEntryName(OtherHash))])));
        Assert.Contains("originalSha256", error.Message);
        Assert.Contains(malformed, error.Message);

        // And directly against the shared predicate, which every guard uses.
        Assert.False(ModManifestValidator.IsSha256Hex(malformed));
        Assert.True(ModManifestValidator.IsSha256Hex(Hash));
    }

    [Fact]
    public void RejectsBlankCategoryOrName()
    {
        Assert.Contains("category", Assert.Throws<ModPackageException>(
            () => ModManifestValidator.Validate(Manifest(assets: [Asset(category: "")]))).Message);
        Assert.Contains("name", Assert.Throws<ModPackageException>(
            () => ModManifestValidator.Validate(Manifest(assets: [Asset(name: "")]))).Message);
    }

    [Fact]
    public void RejectsDuplicateAssetIdentity()
    {
        var error = Assert.Throws<ModPackageException>(
            () => ModManifestValidator.Validate(Manifest(assets: [Asset(), Asset()])));
        Assert.Contains("textures/quickclaw_body", error.Message);
    }

    [Fact]
    public void RejectsPayloadNotMatchingItsOwnReplacementHash()
    {
        var wrong = Asset() with { Payload = ModPackage.PayloadEntryName(Hash) };
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(Manifest(assets: [wrong])));
        Assert.Contains("payload", error.Message);
        Assert.Contains("replacementSha256", error.Message);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~ModManifestTests"`

Expected: build fails. `Gizmo86.Core.Packages` does not exist, so every `using` in the test file
errors. Capture the verbatim compiler output.

- [ ] **Step 3: Write the implementation**

Create `src/Gizmo86.Core/Packages/ModPackageException.cs`:

```csharp
namespace Gizmo86.Core.Packages;

// The single error type for anything wrong with a .TNT package: unreadable container, bad
// manifest, or a payload that does not match its recorded hash. Distinct from an IOException,
// which means the file could not be read at all rather than that its contents are wrong.
public sealed class ModPackageException : Exception
{
    public ModPackageException(string message) : base(message)
    {
    }

    public ModPackageException(string message, Exception inner) : base(message, inner)
    {
    }
}
```

Create `src/Gizmo86.Core/Packages/ModPackage.cs`:

```csharp
namespace Gizmo86.Core.Packages;

public static class ModPackage
{
    // App-managed ZIP package. The game is not known to load this extension directly.
    public const string Extension = ".TNT";
    public const int SchemaVersion = 1;
    public const string ManifestEntryName = "manifest.json";
    public const string PayloadDirectory = "payloads/";

    public static string PayloadEntryName(string sha256) => PayloadDirectory + sha256;
}
```

Create `src/Gizmo86.Core/Packages/ModManifest.cs`:

```csharp
namespace Gizmo86.Core.Packages;

public sealed record ModArchiveFingerprint(string Name, long Length, string Sha256);

public sealed record ModGameFingerprint(
    string ExecutableSha256,
    string IndexSha256,
    IReadOnlyList<ModArchiveFingerprint> Archives);

public sealed record ModAssetEntry(
    string Category,
    string Name,
    string OriginalSha256,
    string ReplacementSha256,
    string Payload);

public sealed record ModManifest(
    int SchemaVersion,
    string Title,
    string Author,
    string Version,
    ModGameFingerprint SupportedGame,
    IReadOnlyList<ModAssetEntry> Assets,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<string> Conflicts,
    string? RuntimeSettings);

public static class ModManifestValidator
{
    // Lowercase hex only. Accepting uppercase would let a manifest's hash field and its
    // payload path disagree in case while still comparing equal, so the shape is narrowed
    // rather than the comparison made case-insensitive.
    public static bool IsSha256Hex(string value)
    {
        if (value.Length != 64)
            return false;
        foreach (char character in value)
        {
            bool digit = character is >= '0' and <= '9';
            bool lower = character is >= 'a' and <= 'f';
            if (!digit && !lower)
                return false;
        }
        return true;
    }

    public static void Validate(ModManifest manifest)
    {
        if (manifest.SchemaVersion != ModPackage.SchemaVersion)
        {
            throw new ModPackageException(
                $"The manifest declares schemaVersion {manifest.SchemaVersion}, but this build requires {ModPackage.SchemaVersion}.");
        }

        RequireText(manifest.Title, "title");
        RequireText(manifest.Author, "author");
        RequireText(manifest.Version, "version");

        RequireHash(manifest.SupportedGame.ExecutableSha256, "supportedGame.executableSha256");
        RequireHash(manifest.SupportedGame.IndexSha256, "supportedGame.indexSha256");
        foreach (ModArchiveFingerprint archive in manifest.SupportedGame.Archives)
        {
            RequireText(archive.Name, "supportedGame.archives[].name");
            if (archive.Length < 0)
                throw new ModPackageException($"The archive '{archive.Name}' has a negative length {archive.Length}.");
            RequireHash(archive.Sha256, $"supportedGame.archives[].sha256");
        }

        foreach (ModAssetEntry asset in manifest.Assets)
        {
            RequireText(asset.Category, "assets[].category");
            RequireText(asset.Name, "assets[].name");
            RequireHash(asset.OriginalSha256, "assets[].originalSha256");
            RequireHash(asset.ReplacementSha256, "assets[].replacementSha256");

            // The payload path is derived from the hash, so the two are checked against each
            // other rather than trusted: a manifest that points at another asset's payload
            // would otherwise pass every shape check.
            string expected = ModPackage.PayloadEntryName(asset.ReplacementSha256);
            if (!string.Equals(asset.Payload, expected, StringComparison.Ordinal))
            {
                throw new ModPackageException(
                    $"The asset '{asset.Category}/{asset.Name}' declares payload '{asset.Payload}' but its replacementSha256 requires '{expected}'.");
            }
        }

        var identities = new HashSet<string>(StringComparer.Ordinal);
        foreach (ModAssetEntry asset in manifest.Assets)
        {
            string identity = asset.Category + "/" + asset.Name;
            if (!identities.Add(identity))
                throw new ModPackageException($"The manifest lists the asset '{identity}' more than once.");
        }

        foreach (string dependency in manifest.Dependencies)
            RequireText(dependency, "dependencies[]");
        foreach (string conflict in manifest.Conflicts)
            RequireText(conflict, "conflicts[]");
    }

    private static void RequireText(string value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ModPackageException($"The manifest field '{field}' is required and cannot be blank.");
    }

    private static void RequireHash(string value, string field)
    {
        if (!IsSha256Hex(value))
            throw new ModPackageException($"The manifest field '{field}' must be 64 lowercase hex characters, but was '{value}'.");
    }
}
```

Delete `src/Gizmo86.Core/ModPackage.cs`. Before deleting, confirm nothing references it:

Run: `git grep -n "ModPackage" -- src | grep -v "Packages/"`
Expected: no output. If there is output, stop and report.

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~ModManifestTests"`

Expected: PASS. The filter covers one fact plus the inline data of the two theories.

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj`

Expected: all pass, including the 238 facts from earlier work.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Packages/ModPackage.cs src/Gizmo86.Core/Packages/ModPackageException.cs src/Gizmo86.Core/Packages/ModManifest.cs src/Gizmo86.Core.Tests/ModManifestTests.cs
git rm src/Gizmo86.Core/ModPackage.cs
git commit -m "feat(core): add the mod package manifest and its field validation"
```

---

### Task 2: Canonical manifest JSON

**Files:**
- Create: `src/Gizmo86.Core/Packages/ModManifestJson.cs`
- Test: `src/Gizmo86.Core.Tests/ModManifestJsonTests.cs`

**Interfaces:**
- Consumes: `ModManifestJson`, `ModPackage.SchemaVersion` (Task 1).
- Produces:
  - `public static class ModManifestJson` with
    `public static byte[] Serialize(ModManifest manifest)` returning UTF-8 compact bytes, and
    `public static ModManifest Deserialize(ReadOnlySpan<byte> json)` throwing
    `ModPackageException` on malformed JSON, on an unsupported `schemaVersion`, and on a null
    element inside a collection. It **normalises** a null collection or string rather than
    rejecting it, so that the validator then rejects it by field name.
  - `public static JsonSerializerOptions Options` - camelCase, not indented, non-ASCII escaped
    (`JavaScriptEncoder.Default`), set explicitly so no option affecting the bytes is left to a
    runtime default. Internal callers only, exposed for tests that assert the exact byte layout.

**Null handling (ruled during Task 1's review, binding on this task):** `ModManifestValidator`
dereferences `Assets` and `Archives`, and `IsSha256Hex` reads `value.Length`, with no null guards,
because their parameters are non-nullable under `<Nullable>enable</Nullable>`. A JSON manifest can
still say `"assets": null`. The spec promises every rejection is a `ModPackageException` and that no
case is a generic failure, and an unhandled `NullReferenceException` on hostile input would break that
and surface to a user as a stack trace. So `Deserialize` is where the boundary is repaired, and it is
repaired by **normalising, not by widening signatures**: a null `assets`, `dependencies`, `conflicts`
or `archives` becomes an empty collection, and a null `title`, `author`, `version` or hash becomes an
empty string, so every downstream guard sees a well-formed value and throws `ModPackageException`
naming the field. `IsSha256Hex` keeps its non-nullable signature - making it nullable would conflate
"field absent" with "field malformed" and change a signature six tasks are written against.

Add a fact proving it: a manifest with `"assets": null` deserialises to empty collections and
validates cleanly; a manifest with `"title": null` deserialises to an empty string and is then
rejected **by `ModManifestValidator.Validate`**, which names the field. `Deserialize` normalises and
returns - it does not validate fields, and the fact is written to reflect that separation rather than
expecting deserialisation to reject a field it only repairs. Assert the exception **type**, since a
`NullReferenceException` in place of `ModPackageException` is the defect these facts exist to prevent.

**A null ELEMENT is rejected, not normalised (ruled during Task 2's review).** Coalescing covers a
null *collection* and a null *member*, but not a null element inside a collection. Without this,
`"assets":[null]`, an asset with a null `originalSha256` or `replacementSha256`, an `archives`
containing null, and an archive with a null `sha256` all reach `ModManifestValidator.Validate` as a
null reference and throw `NullReferenceException` on a file a user handed the app.

Reject rather than substitute. Nulling a *collection* to empty is defensible leniency - `"assets":
null` plausibly means "none". A null *element* is a different statement: `[null]` is not "no assets",
it is "an asset that is null", and substituting an empty record would make the validator report
`assets[].category is required and cannot be blank` for a manifest whose actual fault is a null entry.
The spec requires the message to name what went wrong, so the boundary names the index:

```csharp
        if (manifest.Assets.Any(asset => asset is null))
            throw new ModPackageException("The manifest's assets array contains a null entry; every asset must be an object.");
        if (manifest.SupportedGame.Archives.Any(archive => archive is null))
            throw new ModPackageException("The manifest's supportedGame.archives array contains a null entry; every archive must be an object.");
```

A null `originalSha256`, `replacementSha256` or `sha256` inside a present element is handled the same
way as a null top-level string - normalised to empty by the existing coalescing, then rejected by the
existing `RequireHash` guard, which names the field. No new guard is needed for those three.

**The encoder is set explicitly (ruled during Task 2's review).** The class comment claims the
serialisation is "pinned rather than left to defaults", but the one option with a visible effect on
the bytes was left implicit: with no `Encoder`, `&` serialises as `\u0026` and non-ASCII as `\uXXXX`.
The real tree contains `harrybody&pack`, so this is not hypothetical. Determinism is not currently at
risk - the escaping table is fixed and machine-independent - but a later reader who "fixes" the
escaping would silently change every package's canonical bytes. Set it to the conservative default,
explicitly, so the comment and the code agree and the choice cannot drift by default:

```csharp
        Encoder = JavaScriptEncoder.Default,
```

Add `using System.Text.Encodings.Web;` to the file.

- [ ] **Step 1: Write the failing tests**

Create `src/Gizmo86.Core.Tests/ModManifestJsonTests.cs`:

```csharp
using System.Text;
using Gizmo86.Core.Packages;

namespace Gizmo86.Core.Tests;

public class ModManifestJsonTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static ModManifest Manifest(IReadOnlyList<ModAssetEntry>? assets = null) =>
        new(
            ModPackage.SchemaVersion,
            "A mod",
            "Someone",
            "1.0.0",
            new ModGameFingerprint(Hash, Hash, []),
            assets ?? [],
            [],
            [],
            null);

    [Fact]
    public void SerializedBytesHaveTheExactCanonicalShape()
    {
        var manifest = Manifest([new ModAssetEntry("textures", "quickclaw_body", Hash, Hash, ModPackage.PayloadEntryName(Hash))]);
        string json = Encoding.UTF8.GetString(ModManifestJson.Serialize(manifest));

        // The whole determinism argument for the manifest rests on this exact byte layout, so it
        // is asserted as a literal rather than compared against a re-serialisation.
        Assert.Equal(
            "{\"schemaVersion\":1,\"title\":\"A mod\",\"author\":\"Someone\",\"version\":\"1.0.0\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[]}," +
            "\"assets\":[{\"category\":\"textures\",\"name\":\"quickclaw_body\",\"originalSha256\":\"" + Hash + "\"," +
            "\"replacementSha256\":\"" + Hash + "\",\"payload\":\"payloads/" + Hash + "\"}]," +
            "\"dependencies\":[],\"conflicts\":[],\"runtimeSettings\":null}",
            json);
        Assert.DoesNotContain('\n', json);
        Assert.DoesNotContain('\r', json);
    }

    [Fact]
    public void RoundTripsEveryField()
    {
        var original = Manifest([new ModAssetEntry("textures", "a name with spaces", Hash, Hash, ModPackage.PayloadEntryName(Hash))])
            with
            {
                SupportedGame = new ModGameFingerprint(Hash, Hash, [new ModArchiveFingerprint("textures.arc", 42, Hash)]),
                Dependencies = ["another-mod"],
                Conflicts = ["rival-mod"],
                RuntimeSettings = "{\"gamma\":1.5}",
            };

        var restored = ModManifestJson.Deserialize(ModManifestJson.Serialize(original));

        Assert.Equal(original.SchemaVersion, restored.SchemaVersion);
        Assert.Equal(original.Title, restored.Title);
        Assert.Equal(original.Author, restored.Author);
        Assert.Equal(original.Version, restored.Version);
        Assert.Equal(original.SupportedGame.ExecutableSha256, restored.SupportedGame.ExecutableSha256);
        Assert.Equal(original.SupportedGame.IndexSha256, restored.SupportedGame.IndexSha256);
        ModArchiveFingerprint archive = Assert.Single(restored.SupportedGame.Archives);
        Assert.Equal("textures.arc", archive.Name);
        Assert.Equal(42, archive.Length);
        Assert.Equal(Hash, archive.Sha256);
        ModAssetEntry asset = Assert.Single(restored.Assets);
        Assert.Equal("a name with spaces", asset.Name);
        Assert.Equal(ModPackage.PayloadEntryName(Hash), asset.Payload);
        Assert.Equal(["another-mod"], restored.Dependencies);
        Assert.Equal(["rival-mod"], restored.Conflicts);
        Assert.Equal("{\"gamma\":1.5}", restored.RuntimeSettings);
    }

    [Fact]
    public void IgnoresUnknownProperties()
    {
        // Forward compatibility: a newer producer may add fields within a schema version this
        // reader does not know, and that must not make the package unreadable.
        const string json =
            "{\"schemaVersion\":1,\"title\":\"A\",\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[]}," +
            "\"assets\":[],\"dependencies\":[],\"conflicts\":[],\"somethingNew\":{\"a\":1}}";

        var manifest = ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(json));
        Assert.Equal("A", manifest.Title);
    }

    [Fact]
    public void RejectsMalformedJson()
    {
        var error = Assert.Throws<ModPackageException>(
            () => ModManifestJson.Deserialize(Encoding.UTF8.GetBytes("{ not json")));
        Assert.Contains("manifest", error.Message);
    }

    [Fact]
    public void RejectsUnsupportedSchemaVersion()
    {
        const string json =
            "{\"schemaVersion\":99,\"title\":\"A\",\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[]}," +
            "\"assets\":[],\"dependencies\":[],\"conflicts\":[]}";

        var error = Assert.Throws<ModPackageException>(() => ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(json)));
        Assert.Contains("schemaVersion 99", error.Message);
        Assert.Contains($"this build requires {ModPackage.SchemaVersion}", error.Message);
    }

    [Fact]
    public void NormalisesNullCollectionsAndStringsInsteadOfThrowingNullReference()
    {
        // A JSON manifest can say "assets": null even though the record's parameters are
        // non-nullable. The boundary repairs that so every downstream guard sees a well-formed
        // value, and the spec's promise that every rejection is a ModPackageException holds.
        const string nullAssets =
            "{\"schemaVersion\":1,\"title\":\"A\",\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[]}," +
            "\"assets\":null,\"dependencies\":[],\"conflicts\":[]}";
        ModManifest fromNullAssets = ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(nullAssets));
        Assert.Empty(fromNullAssets.Assets);
        ModManifestValidator.Validate(fromNullAssets);

        // A null required string is normalised to empty. Deserialize does not validate fields -
        // that is the validator's job - so the fact pins the normalisation, then hands the
        // manifest to the validator and asserts the guard reports it by name. Asserting the exact
        // exception type is the point: NullReferenceException here would be the defect this fact
        // exists to prevent.
        const string nullTitle =
            "{\"schemaVersion\":1,\"title\":null,\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[]}," +
            "\"assets\":[],\"dependencies\":[],\"conflicts\":[]}";
        ModManifest fromNullTitle = ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(nullTitle));
        Assert.Equal(string.Empty, fromNullTitle.Title);
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(fromNullTitle));
        Assert.Contains("title", error.Message);
    }

    [Fact]
    public void NormalisesANullSupportedGameObject()
    {
        // "supportedGame": null is a null OBJECT, not a null member of one, and normalising only
        // the members would dereference it and throw NullReferenceException - the exact
        // stack-trace-on-hostile-input outcome the normalisation exists to prevent, and a .TNT is
        // a file a user can hand the app. It becomes an empty fingerprint, so the existing hash
        // guard rejects it by name.
        const string nullGame =
            "{\"schemaVersion\":1,\"title\":\"A\",\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":null,\"assets\":[],\"dependencies\":[],\"conflicts\":[]}";
        ModManifest fromNullGame = ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(nullGame));
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(fromNullGame));
        Assert.Contains("executableSha256", error.Message);
    }

    [Fact]
    public void RejectsANullElementInsideACollection()
    {
        // A null collection is leniency - "assets": null can mean "none". A null ELEMENT is a
        // different statement: [null] is not "no assets", it is "an asset that is null". These are
        // rejected at the boundary naming the shape, rather than substituted with an empty record
        // that would make the validator report the wrong problem.
        const string nullAsset =
            "{\"schemaVersion\":1,\"title\":\"A\",\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[]}," +
            "\"assets\":[null],\"dependencies\":[],\"conflicts\":[]}";
        var assetError = Assert.Throws<ModPackageException>(
            () => ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(nullAsset)));
        Assert.Contains("null entry", assetError.Message);
        Assert.Contains("assets", assetError.Message);

        const string nullArchive =
            "{\"schemaVersion\":1,\"title\":\"A\",\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[null]}," +
            "\"assets\":[],\"dependencies\":[],\"conflicts\":[]}";
        var archiveError = Assert.Throws<ModPackageException>(
            () => ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(nullArchive)));
        Assert.Contains("null entry", archiveError.Message);
        Assert.Contains("archives", archiveError.Message);
    }

    [Fact]
    public void RejectsANullHashInsideAnElement()
    {
        // A null hash inside a present element is normalised to empty and then rejected by the
        // existing hash guard, which names the field - the same treatment as a null top-level
        // string, and needing no new guard.
        const string nullHash =
            "{\"schemaVersion\":1,\"title\":\"A\",\"author\":\"B\",\"version\":\"1\"," +
            "\"supportedGame\":{\"executableSha256\":\"" + Hash + "\",\"indexSha256\":\"" + Hash + "\",\"archives\":[]}," +
            "\"assets\":[{\"category\":\"textures\",\"name\":\"x\",\"originalSha256\":null," +
            "\"replacementSha256\":\"" + Hash + "\",\"payload\":\"payloads/" + Hash + "\"}]," +
            "\"dependencies\":[],\"conflicts\":[]}";
        var manifest = ModManifestJson.Deserialize(Encoding.UTF8.GetBytes(nullHash));
        var error = Assert.Throws<ModPackageException>(() => ModManifestValidator.Validate(manifest));
        Assert.Contains("originalSha256", error.Message);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~ModManifestJsonTests"`

Expected: build fails. `ModManifestJson` does not exist. Capture the verbatim compiler output.

- [ ] **Step 3: Write the implementation**

Create `src/Gizmo86.Core/Packages/ModManifestJson.cs`:

```csharp
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gizmo86.Core.Packages;

// The manifest's exact bytes are part of the package format: two builds of the same logical
// package must produce identical files, so the serialisation is pinned rather than left to
// defaults. Property order comes from the record declaration order in ModManifest, the output
// is compact with no newlines, and camelCase is applied by policy rather than by renaming
// anything. No floating-point value appears anywhere in the model, so no culture-sensitive
// number formatting can vary between machines.
public static class ModManifestJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Encoder = JavaScriptEncoder.Default,
    };

    public static byte[] Serialize(ModManifest manifest) =>
        JsonSerializer.SerializeToUtf8Bytes(manifest, Options);

    public static ModManifest Deserialize(ReadOnlySpan<byte> json)
    {
        ModManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<ModManifest>(json, Options);
        }
        catch (JsonException error)
        {
            throw new ModPackageException("The manifest is not valid JSON for a mod package.", error);
        }

        if (manifest is null)
            throw new ModPackageException("The manifest is empty; a mod package needs a manifest object.");

        // Checked here as well as in the full validator because a package read is the trust
        // boundary: a version this build cannot interpret must be refused before its fields are
        // believed, and the message has to name what was found and what is required.
        if (manifest.SchemaVersion != ModPackage.SchemaVersion)
        {
            throw new ModPackageException(
                $"The manifest declares schemaVersion {manifest.SchemaVersion}, but this build requires {ModPackage.SchemaVersion}.");
        }

        // A JSON manifest can say "assets": null even though the record's parameters are
        // non-nullable, and the validator has no null guards because the compiler says the
        // contract is established. Repairing it here rather than widening every signature
        // means the downstream guards see a well-formed value and throw
        // ModPackageException naming the field, which is what the spec promises. An empty
        // string for a null required string is deliberately the same shape as an empty
        // string, so the existing "required and cannot be blank" guard reports it.
        //
        // supportedGame is handled as an object in its own right, not only member by member: a
        // manifest can carry "supportedGame": null, and normalising the members of a null object
        // would dereference it. It becomes an empty fingerprint, so the existing hash guard
        // rejects it by name.
        ModGameFingerprint game = manifest.SupportedGame ?? new ModGameFingerprint(string.Empty, string.Empty, []);

        // A null ELEMENT is rejected rather than normalised, and this check comes before any
        // dereference of an element below. Nulling a collection to empty is defensible leniency -
        // "assets": null can mean "none" - but [null] is not "no assets", it is "an asset that is
        // null", and substituting an empty record would make the validator report the wrong
        // problem. The ?? [] on each side keeps the guard itself safe for the null-collection
        // shapes that are meant to pass through.
        if ((manifest.Assets ?? []).Any(asset => asset is null))
            throw new ModPackageException("The manifest's assets array contains a null entry; every asset must be an object.");
        if ((game.Archives ?? []).Any(archive => archive is null))
            throw new ModPackageException("The manifest's supportedGame.archives array contains a null entry; every archive must be an object.");

        // The three hashes reach the validator through RequireHash, which calls IsSha256Hex, which
        // reads value.Length - so a null one is a NullReferenceException rather than a named
        // rejection. Every other member is a string reached through RequireText or
        // string.Equals, both of which are already null-safe, so these three are the whole list.
        ModAssetEntry[] assets = (manifest.Assets ?? [])
            .Select(asset => asset with
            {
                OriginalSha256 = asset.OriginalSha256 ?? string.Empty,
                ReplacementSha256 = asset.ReplacementSha256 ?? string.Empty,
            })
            .ToArray();

        ModArchiveFingerprint[] archives = (game.Archives ?? [])
            .Select(archive => archive with { Sha256 = archive.Sha256 ?? string.Empty })
            .ToArray();

        return manifest with
        {
            SupportedGame = game with
            {
                ExecutableSha256 = game.ExecutableSha256 ?? string.Empty,
                IndexSha256 = game.IndexSha256 ?? string.Empty,
                Archives = archives,
            },
            Title = manifest.Title ?? string.Empty,
            Author = manifest.Author ?? string.Empty,
            Version = manifest.Version ?? string.Empty,
            Assets = assets,
            Dependencies = manifest.Dependencies ?? [],
            Conflicts = manifest.Conflicts ?? [],
        };
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~ModManifestJsonTests"`

Expected: PASS.

If `SerializedBytesHaveTheExactCanonicalShape` fails only on spacing or property order, that is
System.Text.Json behaving differently from the literal. Do not "fix" the test by relaxing the
literal - report it, because the byte layout is the contract.

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj`

Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Packages/ModManifestJson.cs src/Gizmo86.Core.Tests/ModManifestJsonTests.cs
git commit -m "feat(core): add canonical manifest serialisation"
```

---

### Task 3: Deterministic writer

**Files:**
- Create: `src/Gizmo86.Core/Packages/ModPackageWriter.cs`
- Modify: `src/Gizmo86.Core/Gizmo86.Core.csproj` (grant the test project access to internals - see the note below)
- Test: `src/Gizmo86.Core.Tests/ModPackageWriterTests.cs`

**Interfaces:**
- Consumes: `ModManifest`, `ModManifestJson.Serialize`, `ModManifestValidator`, `ModPackage`
  (Tasks 1 and 2).
- Produces:
  - `public sealed record ModPackageAsset(string Category, string Name, byte[] Original, byte[] Replacement);`
  - `public static class ModPackageWriter` with
    `public static ModManifest Build(string outputPath, string title, string author, string version, ModGameFingerprint game, IReadOnlyList<ModPackageAsset> assets)`
    which writes the file and returns the manifest it wrote.

- [ ] **Step 1: Write the failing tests**

Create `src/Gizmo86.Core.Tests/ModPackageWriterTests.cs`:

```csharp
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Gizmo86.Core.Packages;

namespace Gizmo86.Core.Tests;

public class ModPackageWriterTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pkg_{Guid.NewGuid():N}.TNT");

    public void Dispose()
    {
        if (File.Exists(_path))
            File.Delete(_path);
    }

    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static ModGameFingerprint Game() => new(Hash, Hash, [new ModArchiveFingerprint("textures.arc", 10, Hash)]);

    private static byte[] Bytes(byte value, int length) => Enumerable.Repeat(value, length).ToArray();

    private static string HashOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    [Fact]
    public void BuildingTwiceProducesIdenticalBytes()
    {
        var assets = new[]
        {
            new ModPackageAsset("textures", "b_asset", Bytes(1, 16), Bytes(2, 32)),
            new ModPackageAsset("textures", "a_asset", Bytes(3, 16), Bytes(4, 48)),
        };

        ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);
        byte[] first = File.ReadAllBytes(_path);

        ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);
        byte[] second = File.ReadAllBytes(_path);

        Assert.Equal(first, second);
    }

    [Fact]
    public void InputOrderDoesNotAffectTheOutput()
    {
        // The determinism claim in the spec is that the same *logical* package is byte-identical
        // however the caller ordered it, so this is the fact that actually tests it.
        var a = new ModPackageAsset("textures", "zebra", Bytes(1, 8), Bytes(2, 8));
        var b = new ModPackageAsset("textures", "apple", Bytes(3, 8), Bytes(4, 8));
        var c = new ModPackageAsset("textures", "mango", Bytes(5, 8), Bytes(6, 8));

        ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), [a, b, c]);
        byte[] forwards = File.ReadAllBytes(_path);

        ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), [c, a, b]);
        byte[] backwards = File.ReadAllBytes(_path);

        Assert.Equal(forwards, backwards);
    }

    [Fact]
    public void IdenticalReplacementsShareOnePayload()
    {
        byte[] shared = Bytes(9, 24);
        var assets = new[]
        {
            new ModPackageAsset("textures", "one", Bytes(1, 8), shared),
            new ModPackageAsset("textures", "two", Bytes(2, 8), shared),
        };

        ModManifest manifest = ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);

        using ZipArchive archive = ZipFile.OpenRead(_path);
        string[] payloads = archive.Entries.Select(e => e.FullName).Where(n => n.StartsWith(ModPackage.PayloadDirectory, StringComparison.Ordinal)).ToArray();
        Assert.Single(payloads);
        Assert.Equal(ModPackage.PayloadEntryName(HashOf(shared)), payloads[0]);
        Assert.Equal(2, manifest.Assets.Count);
    }

    [Fact]
    public void ContainsOnlyTheManifestAndSortedPayloadEntriesAllStored()
    {
        var assets = new[]
        {
            // Deliberately in the order that does NOT match the sorted payload paths, so the
            // entry-order assertion below can fail. `one` and `two` happened to sort in insertion
            // order, which made the assertion pass either way and caught nothing.
            new ModPackageAsset("textures", "two", Bytes(3, 8), Bytes(4, 8)),
            new ModPackageAsset("textures", "one", Bytes(1, 8), Bytes(2, 8)),
        };

        ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);

        using ZipArchive archive = ZipFile.OpenRead(_path);
        List<ZipArchiveEntry> entries = archive.Entries.ToList();

        // The manifest first, then exactly the payloads for the two assets.
        Assert.Equal(3, entries.Count);
        Assert.Equal("manifest.json", entries[0].FullName);

        string[] names = entries.Select(e => e.FullName).ToArray();
        string[] sorted = names.Skip(1).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(sorted, names.Skip(1).ToArray());

        // And the fact says out loud that the two orders differ, rather than assuming it. If a
        // future change to the fixture bytes made the payload paths sort in insertion order, this
        // line fails and tells us the assertion above has stopped being load-bearing, instead of
        // leaving a green test that proves nothing.
        string[] insertion = assets.Select(a => "payloads/" + HashOf(a.Replacement)).ToArray();
        Assert.NotEqual(insertion, insertion.OrderBy(n => n, StringComparer.Ordinal).ToArray());

        foreach (ZipArchiveEntry entry in entries)
        {
            // Stored means the payload is not compressed at all, which is what makes the bytes
            // independent of the runtime's deflate implementation.
            Assert.Equal(entry.Length, entry.CompressedLength);
            Assert.Equal(new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero).DateTime, entry.LastWriteTime.DateTime);
        }
    }

    [Fact]
    public void ManifestArraysAreSortedByIdentity()
    {
        var assets = new[]
        {
            new ModPackageAsset("textures", "zebra", Bytes(1, 8), Bytes(2, 8)),
            new ModPackageAsset("textures", "apple", Bytes(3, 8), Bytes(4, 8)),
        };

        ModManifest manifest = ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);

        // Sorted regardless of the order the caller supplied. The determinism proof is the
        // byte-identical facts above, not this one: records holding IReadOnlyList members do not
        // compare equal across instances, so manifest equality is not the right assertion here.
        Assert.Equal(["textures/apple", "textures/zebra"], manifest.Assets.Select(a => a.Category + "/" + a.Name).ToArray());
        Assert.Equal(["textures.arc"], manifest.SupportedGame.Archives.Select(a => a.Name).ToArray());
    }

    [Fact]
    public void SortsDependenciesAndConflicts()
    {
        // The other two manifest arrays. Every other fact in this file calls Build's six-parameter
        // overload, so nothing else reaches these parameters at all - without this fact the two
        // sorts could be deleted and every test would still pass.
        ModManifest manifest = ModPackageWriter.Build(
            _path, "A mod", "Someone", "1.0.0", Game(), [],
            suppliedDependencies: ["zeta", "alpha", "mu"],
            suppliedConflicts: ["gamma", "beta"]);

        Assert.Equal(["alpha", "mu", "zeta"], manifest.Dependencies);
        Assert.Equal(["beta", "gamma"], manifest.Conflicts);
    }

    [Fact]
    public void NormalisesThePlatformByteInEveryCentralDirectoryEntry()
    {
        // The ZIP central directory records the writing platform in the high byte of "version made
        // by": Windows writes 0, Unix writes 3, and the API gives no way to override it. The
        // writer normalises it after the archive is closed, so the same inputs produce the same
        // bytes on any host.
        //
        // The test injects the Unix value and calls the repair DIRECTLY, because the other order
        // cannot work: a fresh Build truncates the file with FileMode.Create, so hostile bytes
        // written beforehand are discarded before anything could repair them, and on a Windows
        // host the byte is already 0 anyway. An assertion over a freshly built file would pass
        // with the repair deleted, on this machine and on every other.
        ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(),
            [new ModPackageAsset("textures", "one", Bytes(1, 8), Bytes(2, 8))]);

        byte[] bytes = [.. File.ReadAllBytes(_path)];
        int end = FindEndOfCentralDirectory(bytes);
        int entryCount = BitConverter.ToUInt16(bytes, end + 10);
        Assert.True(entryCount >= 2, "Expected a manifest entry and at least one payload entry.");

        for (int entry = 0; entry < entryCount; entry++)
        {
            bytes[CentralDirectoryOffset(bytes, end, entry) + 5] = 3;
        }
        File.WriteAllBytes(_path, bytes);

        // Prove the hostile bytes really are there, or the fact would pass against a repair that
        // does nothing.
        Assert.Equal(3, PlatformByteAt(_path, 0));

        ModPackageWriter.NormaliseVersionMadeBy(_path);

        for (int entry = 0; entry < entryCount; entry++)
        {
            Assert.Equal(0, PlatformByteAt(_path, entry));
        }
    }

    [Fact]
    public void RecordsRealHashesAndResolvesThePayloadPath()
    {
        byte[] original = Bytes(7, 12);
        byte[] replacement = Bytes(8, 20);

        ModManifest manifest = ModPackageWriter.Build(
            _path, "A mod", "Someone", "1.0.0", Game(), [new ModPackageAsset("textures", "x", original, replacement)]);

        ModAssetEntry asset = Assert.Single(manifest.Assets);
        Assert.Equal(HashOf(original), asset.OriginalSha256);
        Assert.Equal(HashOf(replacement), asset.ReplacementSha256);
        Assert.Equal(ModPackage.PayloadEntryName(HashOf(replacement)), asset.Payload);

        // The manifest the writer returns is the one it validated, so it must survive the full
        // validator rather than only the shape checks.
        ModManifestValidator.Validate(manifest);
    }

    // The end-of-central-directory record has no version-made-by field at all: its layout is a
    // 4-byte signature, two disk numbers, two entry counts, the directory size and offset, and a
    // comment length. The platform byte exists only in the fixed 46-byte header of each
    // central-directory entry, which is what this walks to.
    private static int CentralDirectoryOffset(byte[] bytes, int end, int entry)
    {
        int offset = (int)BitConverter.ToUInt32(bytes, end + 16);
        for (int seen = 0; seen < entry; seen++)
        {
            offset += 46
                + BitConverter.ToUInt16(bytes, offset + 28)
                + BitConverter.ToUInt16(bytes, offset + 30)
                + BitConverter.ToUInt16(bytes, offset + 32);
        }
        return offset;
    }

    private static int PlatformByteAt(string path, int entry)
    {
        byte[] bytes = [.. File.ReadAllBytes(path)];
        return bytes[CentralDirectoryOffset(bytes, FindEndOfCentralDirectory(bytes), entry) + 5];
    }
    private static int FindEndOfCentralDirectory(byte[] bytes)
    {
        for (int position = bytes.Length - 22; position >= 0; position--)
        {
            if (bytes[position] == 0x50 && bytes[position + 1] == 0x4B &&
                bytes[position + 2] == 0x05 && bytes[position + 3] == 0x06)
                return position;
        }

        throw new InvalidOperationException("No end-of-central-directory record in the test archive.");
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~ModPackageWriterTests"`

Expected: build fails. `ModPackageWriter` and `ModPackageAsset` do not exist.

- [ ] **Step 3: Write the implementation**

Create `src/Gizmo86.Core/Gizmo86.Core.csproj` addition - one element, and the only change to any
project file in this feature:

```xml
  <ItemGroup>
    <InternalsVisibleTo Include="Gizmo86.Core.Tests" />
  </ItemGroup>
```

Place it after the existing `<PropertyGroup>`. The test project has to reach
`ModPackageWriter.NormaliseVersionMadeBy` directly, because the alternative - asserting over a
freshly built file - cannot fail on a Windows host, where the platform byte is already 0. Reaching
it by reflection would also work and would keep the project file untouched, but reflection in a test
is the kind of cleverness that ages badly, and the platform byte is a real format guarantee that
deserves a test which fails when the guarantee is removed.

Create `src/Gizmo86.Core/Packages/ModPackageWriter.cs`:

```csharp
using System.IO.Compression;
using System.Security.Cryptography;

namespace Gizmo86.Core.Packages;

public sealed record ModPackageAsset(string Category, string Name, byte[] Original, byte[] Replacement);

public static class ModPackageWriter
{
    // The ZIP epoch, and the earliest value ZipArchiveEntry.LastWriteTime accepts. Any fixed
    // constant would do, but this one is both legal everywhere and obviously a constant
    // rather than a real modification time.
    private static readonly DateTimeOffset FixedTimestamp = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static ModManifest Build(
        string outputPath,
        string title,
        string author,
        string version,
        ModGameFingerprint game,
        IReadOnlyList<ModPackageAsset> assets,
        IReadOnlyList<string>? suppliedDependencies = null,
        IReadOnlyList<string>? suppliedConflicts = null,
        string? suppliedRuntimeSettings = null)
    {
        var entries = new List<ModAssetEntry>();
        var payloadBytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        foreach (ModPackageAsset asset in assets)
        {
            string originalHash = Hash(asset.Original);
            string replacementHash = Hash(asset.Replacement);

            // Two assets with the same replacement share one payload entry, which falls out of
            // addressing by content rather than needing a special case.
            if (!payloadBytes.ContainsKey(replacementHash))
                payloadBytes.Add(replacementHash, asset.Replacement);

            entries.Add(new ModAssetEntry(
                asset.Category,
                asset.Name,
                originalHash,
                replacementHash,
                ModPackage.PayloadEntryName(replacementHash)));
        }

        // Sorted here rather than left to the caller, so ordering cannot be the caller's
        // accident. The identity sort is what makes the output independent of input order.
        ModAssetEntry[] sortedAssets = entries
            .OrderBy(entry => entry.Category, StringComparer.Ordinal)
            .ThenBy(entry => entry.Name, StringComparer.Ordinal)
            .ToArray();

        ModArchiveFingerprint[] sortedArchives = game.Archives
            .OrderBy(archive => archive.Name, StringComparer.Ordinal)
            .ToArray();

        IReadOnlyList<string> dependencies = suppliedDependencies ?? [];
        IReadOnlyList<string> conflicts = suppliedConflicts ?? [];
        string? runtimeSettings = suppliedRuntimeSettings;

        var manifest = new ModManifest(
            ModPackage.SchemaVersion,
            title,
            author,
            version,
            game with { Archives = sortedArchives },
            sortedAssets,
            dependencies.OrderBy(name => name, StringComparer.Ordinal).ToArray(),
            conflicts.OrderBy(name => name, StringComparer.Ordinal).ToArray(),
            runtimeSettings);

        ModManifestValidator.Validate(manifest);

        byte[] manifestBytes = ModManifestJson.Serialize(manifest);

        using var stream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false);

        // The manifest first, then payloads in path order. The manifest's own bytes are
        // already order-independent, so this ordering only has to be stable, not meaningful.
        WriteEntry(archive, ModPackage.ManifestEntryName, manifestBytes);

        foreach (string path in payloadBytes.Keys.OrderBy(key => key, StringComparer.Ordinal))
            WriteEntry(archive, ModPackage.PayloadEntryName(path), payloadBytes[path]);

        // After the archive is finalised, so the archive itself never has to be reopened.
        archive.Dispose();
        NormaliseVersionMadeBy(outputPath);

        return manifest;
    }

    private static void WriteEntry(ZipArchive archive, string name, byte[] bytes)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
        entry.LastWriteTime = FixedTimestamp;
        using Stream target = entry.Open();
        target.Write(bytes);
    }

    private static string Hash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    // The ZIP central directory records the writing platform in the high byte of each entry's
    // "version made by" field, and ZipArchive writes the HOST's value unconditionally: 0 on
    // Windows, 3 on Unix, with no way to override it through the public API. Left alone, that one
    // byte per entry would make a package built on Windows differ from the same package built on
    // Linux or macOS, which breaks the promise that a package is a byte-for-byte function of its
    // inputs. It is normalised after the archive is written, by rewriting that byte in every
    // central-directory entry to 0 - the value Windows already produces, so a Windows build's bytes
    // are unchanged and only a Unix build's are corrected. Nothing else in the file is touched: the
    // walk reads each entry's three length fields to find the next one and moves past them.
    // Visible to the test project, not to callers. The committed test has to be able to inject the
    // Unix platform byte and watch this method repair it, because on a Windows host the byte is
    // already 0 and an assertion over a freshly built file would pass whether or not this method
    // exists. Reaching it by reflection instead would work but is the kind of cleverness that ages
    // badly; the test project is granted internals by one element in Gizmo86.Core.csproj.
    internal static void NormaliseVersionMadeBy(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int end = FindEndOfCentralDirectory(bytes);

        int entryCount = BitConverter.ToUInt16(bytes, end + 10);
        int offset = (int)BitConverter.ToUInt32(bytes, end + 16);

        for (int entry = 0; entry < entryCount; entry++)
        {
            bytes[offset + 5] = 0;

            int nameLength = BitConverter.ToUInt16(bytes, offset + 28);
            int extraLength = BitConverter.ToUInt16(bytes, offset + 30);
            int commentLength = BitConverter.ToUInt16(bytes, offset + 32);
            offset += 46 + nameLength + extraLength + commentLength;
        }

        File.WriteAllBytes(path, bytes);
    }

    private static int FindEndOfCentralDirectory(byte[] bytes)
    {
        for (int position = bytes.Length - 22; position >= 0; position--)
        {
            if (bytes[position] == 0x50 && bytes[position + 1] == 0x4B &&
                bytes[position + 2] == 0x05 && bytes[position + 3] == 0x06)
                return position;
        }

        throw new ModPackageException("The written package has no ZIP end-of-central-directory record.");
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~ModPackageWriterTests"`

Expected: PASS (8 facts).

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj`

Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Packages/ModPackageWriter.cs src/Gizmo86.Core/Gizmo86.Core.csproj src/Gizmo86.Core.Tests/ModPackageWriterTests.cs
git commit -m "feat(core): add the deterministic mod package writer"
```

---

### Task 4: Strict reader

**Files:**
- Create: `src/Gizmo86.Core/Packages/ModPackageContents.cs`
- Create: `src/Gizmo86.Core/Packages/ModPackageReader.cs`
- Create: `src/Gizmo86.Core.Tests/ModPackageTestZip.cs`
- Test: `src/Gizmo86.Core.Tests/ModPackageReaderTests.cs`

**Interfaces:**
- Consumes: `ModPackage`, `ModManifestJson`, `ModManifestValidator` (Tasks 1 and 2).
- Produces:
  - `public sealed class ModPackageContents` with `public ModManifest Manifest { get; }` and
    `public IReadOnlyDictionary<string, byte[]> Payloads { get; }` keyed by replacement SHA-256,
    plus `public byte[] PayloadFor(ModAssetEntry entry)`.
  - `public static class ModPackageReader` with
    `public static ModPackageContents Read(string path)` and
    `public static ModPackageContents Read(Stream stream)`.
  - `public static class ModPackageTestZip` (test project) with
    `public static string WriteTemporary(Action<ZipArchive> populate)` returning a temp path.

- [ ] **Step 1: Write the failing tests**

Create `src/Gizmo86.Core.Tests/ModPackageTestZip.cs`:

```csharp
using System.IO.Compression;
using System.Text;

namespace Gizmo86.Core.Tests;

// Builds ZIPs a conforming writer would never produce, so the reader's rejection paths can be
// exercised against real archives rather than against a mock.
public static class ModPackageTestZip
{
    public static string WriteTemporary(Action<ZipArchive> populate)
    {
        string path = Path.Combine(Path.GetTempPath(), $"hostile_{Guid.NewGuid():N}.TNT");
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false);
        populate(archive);
        return path;
    }

    public static void AddStored(ZipArchive archive, string name, byte[] bytes)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
        using Stream target = entry.Open();
        target.Write(bytes);
    }

    private const uint EndOfCentralDirectory = 0x06054b50;
    private const uint CentralFileHeader = 0x02014b50;

    // Rewrites one central directory record so it claims more compressed bytes than the entry
    // actually holds. The archive still opens as a ZIP and still lists the entry correctly, so
    // the damage only surfaces when the reader opens that entry - which is the point: it proves
    // the framework throws from inside the read phase rather than from the ZipArchive
    // constructor. Offsets below are the fixed central directory file header layout (compressed
    // size at +20, name length at +28, extra at +30, comment at +32, name at +46).
    public static void InflateEntryCompressedSizeInCentralDirectory(string path, string entryName)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int eocd = LastIndexOf(bytes, EndOfCentralDirectory);
        if (eocd < 0)
            throw new InvalidOperationException("No end-of-central-directory record found.");

        int count = BitConverter.ToUInt16(bytes, eocd + 10);
        int offset = (int)BitConverter.ToUInt32(bytes, eocd + 16);
        byte[] name = Encoding.ASCII.GetBytes(entryName);

        for (int record = 0; record < count; record++)
        {
            if (BitConverter.ToUInt32(bytes, offset) != CentralFileHeader)
                throw new InvalidOperationException("Malformed central directory.");

            int nameLength = BitConverter.ToUInt16(bytes, offset + 28);
            int extraLength = BitConverter.ToUInt16(bytes, offset + 30);
            int commentLength = BitConverter.ToUInt16(bytes, offset + 32);

            if (nameLength == name.Length && bytes.AsSpan(offset + 46, nameLength).SequenceEqual(name))
            {
                uint claimed = BitConverter.ToUInt32(bytes, offset + 20);
                BitConverter.TryWriteBytes(bytes.AsSpan(offset + 20), claimed + 4096);
                File.WriteAllBytes(path, bytes);
                return;
            }

            offset += 46 + nameLength + extraLength + commentLength;
        }

        throw new InvalidOperationException($"No central directory record named '{entryName}'.");
    }

    private static int LastIndexOf(byte[] haystack, uint value)
    {
        byte[] needle = BitConverter.GetBytes(value);
        for (int start = haystack.Length - needle.Length; start >= 0; start--)
        {
            bool hit = true;
            for (int index = 0; index < needle.Length; index++)
            {
                if (haystack[start + index] != needle[index])
                {
                    hit = false;
                    break;
                }
            }

            if (hit)
                return start;
        }

        return -1;
    }
}
```

Create `src/Gizmo86.Core.Tests/ModPackageReaderTests.cs`:

```csharp
using System.IO.Compression;
using System.Text;
using Gizmo86.Core.Packages;

namespace Gizmo86.Core.Tests;

public class ModPackageReaderTests : IDisposable
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"read_{Guid.NewGuid():N}.TNT");
    private readonly List<string> _temporary = [];

    public void Dispose()
    {
        foreach (string path in _temporary)
            if (File.Exists(path))
                File.Delete(path);
        if (File.Exists(_path))
            File.Delete(_path);
    }

    private static ModGameFingerprint Game() => new(Hash, Hash, [new ModArchiveFingerprint("textures.arc", 10, Hash)]);

    private static byte[] Bytes(byte value, int length) => Enumerable.Repeat(value, length).ToArray();

    [Fact]
    public void ReadsBackWhatWasBuilt()
    {
        var assets = new[]
        {
            new ModPackageAsset("textures", "one", Bytes(1, 8), Bytes(2, 16)),
            new ModPackageAsset("textures", "two", Bytes(3, 8), Bytes(4, 24)),
        };
        ModManifest written = ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);

        ModPackageContents contents = ModPackageReader.Read(_path);

        // Compared as serialised bytes, not as records: a record holding IReadOnlyList members
        // does not compare equal across instances, so record equality would fail for a reason
        // that has nothing to do with the reader.
        Assert.Equal(ModManifestJson.Serialize(written), ModManifestJson.Serialize(contents.Manifest));
        Assert.Equal(Bytes(2, 16), contents.PayloadFor(written.Assets[0]));
        Assert.Equal(Bytes(4, 24), contents.PayloadFor(written.Assets[1]));
    }

    [Fact]
    public void ReadsBackAPackageWhoseAssetsShareOnePayload()
    {
        // The writer stores identical replacement bytes once, and the validator forces each
        // asset's payload name to be the entry name for its replacement hash. So two assets with
        // the same replacement bytes name the same payload by construction - the spec's dedup
        // shape, not a conflict. This fact is here because a reader that treats a repeated
        // payload reference as an error rejects the writer's own output, and no other fact in
        // this file builds a deduplicated package.
        byte[] shared = Bytes(7, 16);
        var assets = new[]
        {
            new ModPackageAsset("textures", "one", Bytes(1, 8), shared),
            new ModPackageAsset("textures", "two", Bytes(2, 8), shared),
        };

        ModManifest written = ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);
        ModPackageContents contents = ModPackageReader.Read(_path);

        Assert.Equal(2, contents.Manifest.Assets.Count);
        Assert.Single(contents.Payloads);
        Assert.Equal(shared, contents.PayloadFor(contents.Manifest.Assets[0]));
        Assert.Equal(shared, contents.PayloadFor(contents.Manifest.Assets[1]));
    }

    [Fact]
    public void RejectsSomethingThatIsNotAZip()
    {
        string path = Path.Combine(Path.GetTempPath(), $"notzip_{Guid.NewGuid():N}.TNT");
        _temporary.Add(path);
        File.WriteAllText(path, "this is not a zip archive at all");

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("ZIP", error.Message);
    }

    [Fact]
    public void RejectsAMissingManifest()
    {
        string path = Hostile(archive => ModPackageTestZip.AddStored(archive, "payloads/" + Hash, Bytes(1, 4)));
        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("no manifest.json", error.Message);
    }

    [Fact]
    public void RejectsADuplicateManifest()
    {
        // Two *different* manifests, not two copies of one. Byte-identical copies would prove
        // only that the count is checked; the case worth protecting is a package offering the
        // reader a choice between two disagreeing manifests.
        byte[] manifest = ModManifestJson.Serialize(ValidManifest());
        byte[] other = ModManifestJson.Serialize(ValidManifest() with { Title = "A different mod" });
        string path = Hostile(archive =>
        {
            ModPackageTestZip.AddStored(archive, "manifest.json", manifest);
            ModPackageTestZip.AddStored(archive, "manifest.json", other);
        });

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("more than one manifest.json", error.Message);
    }

    [Fact]
    public void RejectsADuplicatePayloadEntry()
    {
        // Two entries with one name. GetEntry honours the first, so without an explicit refusal
        // which copy is authoritative would be the archive author's choice - the same ambiguity
        // the duplicate-manifest guard exists to prevent, and the same rule ArcArchiveLayout
        // applies. The entry bytes are irrelevant: the name check runs before any hash.
        var manifest = ValidManifest(assets: [new ModAssetEntry("textures", "one", Hash, Hash, ModPackage.PayloadEntryName(Hash))]);
        byte[] bytes = ModManifestJson.Serialize(manifest);
        string path = Hostile(archive =>
        {
            ModPackageTestZip.AddStored(archive, "manifest.json", bytes);
            ModPackageTestZip.AddStored(archive, "payloads/" + Hash, Bytes(1, 4));
            ModPackageTestZip.AddStored(archive, "payloads/" + Hash, Bytes(1, 4));
        });

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("more than one entry named", error.Message);
        Assert.Contains("payloads/" + Hash, error.Message);
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("payloads/nothex")]
    [InlineData("payloads/")]
    [InlineData("manifest.json.bak")]
    [InlineData("other/thing.bin")]
    public void RejectsUnexpectedEntryPaths(string entryName)
    {
        byte[] manifest = ModManifestJson.Serialize(ValidManifest());
        string path = Hostile(archive =>
        {
            ModPackageTestZip.AddStored(archive, "manifest.json", manifest);
            ModPackageTestZip.AddStored(archive, entryName, Bytes(1, 4));
        });

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("Unexpected entry", error.Message);
        Assert.Contains(entryName, error.Message);
    }

    [Fact]
    public void RejectsAMissingPayload()
    {
        var manifest = ValidManifest(assets: [new ModAssetEntry("textures", "one", Hash, Hash, ModPackage.PayloadEntryName(Hash))]);
        byte[] bytes = ModManifestJson.Serialize(manifest);
        string path = Hostile(archive => ModPackageTestZip.AddStored(archive, "manifest.json", bytes));

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("payloads/" + Hash, error.Message);
    }

    [Fact]
    public void RejectsAnUnreferencedPayload()
    {
        byte[] manifest = ModManifestJson.Serialize(ValidManifest());
        string path = Hostile(archive =>
        {
            ModPackageTestZip.AddStored(archive, "manifest.json", manifest);
            ModPackageTestZip.AddStored(archive, "payloads/" + Hash, Bytes(1, 4));
        });

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("not referenced", error.Message);
    }

    [Fact]
    public void RejectsAPayloadThatWasAlteredAfterHashing()
    {
        var assets = new[] { new ModPackageAsset("textures", "one", Bytes(1, 8), Bytes(2, 16)) };
        ModManifest written = ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);
        ModAssetEntry entry = written.Assets[0];

        // Rebuild the archive with the manifest intact but the payload bytes changed, which is
        // what a tampered or truncated download looks like to the reader.
        string path = Hostile(archive =>
        {
            ModPackageTestZip.AddStored(archive, "manifest.json", ModManifestJson.Serialize(written));
            ModPackageTestZip.AddStored(archive, ModPackage.PayloadEntryName(entry.ReplacementSha256), Bytes(99, 16));
        });

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("hash", error.Message);
        Assert.Contains("textures/one", error.Message);
    }

    [Fact]
    public void RejectsAPackageWhoseEntryDataIsDamaged()
    {
        var assets = new[] { new ModPackageAsset("textures", "one", Bytes(1, 8), Bytes(2, 16)) };
        ModManifest written = ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);
        string payload = ModPackage.PayloadEntryName(written.Assets[0].ReplacementSha256);

        // Built by the writer, so the package is valid in every respect and its payload is
        // referenced - no other guard can produce a failure here, which is what makes the
        // assertion about the *type* of failure meaningful. Then corrupt it: one entry's central
        // directory record now claims more compressed bytes than the entry holds, so the archive
        // still opens, the entry list is still correct, and the damage surfaces only at
        // ZipArchiveEntry.Open(), which validates the local header against the central
        // directory. That is the shape a constructor-only guard cannot catch.
        ModPackageTestZip.InflateEntryCompressedSizeInCentralDirectory(_path, payload);

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(_path));
        Assert.Contains("ZIP structure is damaged", error.Message);

        // The framework exception is captured rather than leaked, and kept for diagnosis. Pinned
        // to InvalidDataException deliberately: the exact type is the signal, because it is the
        // difference between "the guard caught it" and "the guard happened to be wide enough to
        // catch it". A vague assertion would keep passing after the framework moved. If this
        // fails on a different type, the framework changed and the guard's `when` filter needs
        // re-checking; if it fails on the message instead, the framework has started rejecting
        // the archive at construction time. Both are true failures worth knowing about.
        Assert.IsType<InvalidDataException>(error.InnerException);
    }

    [Fact]
    public void RejectsAManifestThatFailsFieldValidation()
    {
        var manifest = ValidManifest() with { Title = "  " };
        byte[] bytes = ModManifestJson.Serialize(manifest);
        string path = Hostile(archive => ModPackageTestZip.AddStored(archive, "manifest.json", bytes));

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("title", error.Message);
    }

    private static ModManifest ValidManifest(IReadOnlyList<ModAssetEntry>? assets = null) =>
        new(
            ModPackage.SchemaVersion,
            "A mod",
            "Someone",
            "1.0.0",
            new ModGameFingerprint(Hash, Hash, []),
            assets ?? [],
            [],
            [],
            null);

    private string Hostile(Action<ZipArchive> populate)
    {
        string path = ModPackageTestZip.WriteTemporary(populate);
        _temporary.Add(path);
        return path;
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~ModPackageReaderTests"`

Expected: build fails. `ModPackageReader` and `ModPackageContents` do not exist.

- [ ] **Step 3: Write the implementation**

Create `src/Gizmo86.Core/Packages/ModPackageContents.cs`:

```csharp
namespace Gizmo86.Core.Packages;

// The result of reading a package. Payloads are keyed by replacement SHA-256, which is the
// same string the manifest's payload path is built from, so lookup needs no parsing.
public sealed class ModPackageContents
{
    internal ModPackageContents(ModManifest manifest, IReadOnlyDictionary<string, byte[]> payloads)
    {
        Manifest = manifest;
        Payloads = payloads;
    }

    public ModManifest Manifest { get; }

    public IReadOnlyDictionary<string, byte[]> Payloads { get; }

    public byte[] PayloadFor(ModAssetEntry entry) => Payloads[entry.ReplacementSha256];
}
```

Create `src/Gizmo86.Core/Packages/ModPackageReader.cs`:

```csharp
using System.IO.Compression;
using System.Security.Cryptography;

namespace Gizmo86.Core.Packages;

public static class ModPackageReader
{
    public static ModPackageContents Read(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Read(stream);
    }

    public static ModPackageContents Read(Stream stream)
    {
        ZipArchive archive;
        try
        {
            archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException error)
        {
            throw new ModPackageException("The file is not a readable ZIP archive.", error);
        }

        using (archive)
        {
            // The archive must be fully readable before any of it is interpreted, because a ZIP
            // whose central directory or entry data is damaged throws from the framework deep
            // inside the read loop, not from the constructor. Without this the caller gets a raw
            // InvalidDataException or EndOfStreamException - a stack trace from `package inspect`
            // on a file the user was handed, which is the outcome this reader exists to prevent.
            try
            {
                return ReadArchive(archive);
            }
            catch (ModPackageException)
            {
                throw;
            }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException or NotSupportedException or IOException)
            {
                throw new ModPackageException("The package could not be read; its ZIP structure is damaged.", error);
            }
        }
    }

    private static ModPackageContents ReadArchive(ZipArchive archive)
    {
        ZipArchiveEntry[] manifests = archive.Entries
            .Where(entry => entry.FullName == ModPackage.ManifestEntryName)
            .ToArray();

        if (manifests.Length == 0)
            throw new ModPackageException("The package has no manifest.json at its root.");
        if (manifests.Length > 1)
            throw new ModPackageException("The package has more than one manifest.json; exactly one is required.");

        // Content addressing makes traversal impossible by construction, so this is a check
        // the format does not need in order to be safe. It is here because a package is
        // third-party input: a hand-built archive can contain any entry name at all, and
        // refusing names we do not recognise is cheaper than trusting them. A repeated payload
        // name is refused for the same reason a repeated manifest.json is: GetEntry would
        // silently honour whichever copy the archive author listed first, and
        // ArcArchiveLayout rejects repeated entry names too.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (entry.FullName == ModPackage.ManifestEntryName)
                continue;
            if (!IsPayloadEntryName(entry.FullName))
                throw new ModPackageException($"Unexpected entry '{entry.FullName}' in the package; only manifest.json and payloads/<sha256> are allowed.");
            if (!seen.Add(entry.FullName))
                throw new ModPackageException($"The package contains more than one entry named '{entry.FullName}'.");
        }

        ModManifest manifest;
        using (Stream source = manifests[0].Open())
        {
            using var buffer = new MemoryStream();
            source.CopyTo(buffer);
            manifest = ModManifestJson.Deserialize(buffer.ToArray());
        }

        ModManifestValidator.Validate(manifest);

        var referenced = new HashSet<string>(StringComparer.Ordinal);
        var payloads = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        foreach (ModAssetEntry asset in manifest.Assets)
        {
            // Two assets may legitimately name one payload. The writer stores identical
            // replacement bytes once, and the validator forces payload == PayloadEntryName of
            // replacementSha256, so a shared payload is exactly a shared replacement hash - the
            // spec's blessed dedup shape, not a conflict. A repeated *entry name* in the archive
            // is the fault, and that was refused above. So record the reference without treating
            // a repeat as an error.
            referenced.Add(asset.Payload);

            ZipArchiveEntry? entry = archive.GetEntry(asset.Payload);
            if (entry is null)
                throw new ModPackageException($"The manifest references '{asset.Payload}' for '{asset.Category}/{asset.Name}', but the package has no such entry.");

            using Stream source = entry.Open();
            using var buffer = new MemoryStream();
            source.CopyTo(buffer);
            byte[] bytes = buffer.ToArray();

            string actual = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (!string.Equals(actual, asset.ReplacementSha256, StringComparison.Ordinal))
            {
                throw new ModPackageException(
                    $"The payload for '{asset.Category}/{asset.Name}' does not match its recorded hash; the file is damaged or was altered.");
            }

            // TryAdd, not Add: a second asset sharing this payload holds byte-identical content
            // (the hash comparison above just proved it), so keeping the first copy is correct
            // and Add would throw a raw ArgumentException on a legal package.
            payloads.TryAdd(asset.ReplacementSha256, bytes);
        }

        // The mirror of the missing-payload check: a payload nobody claims means the manifest
        // and the archive disagree, which is a different problem with a different fix, so it
        // is reported as its own error rather than ignored.
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (entry.FullName == ModPackage.ManifestEntryName)
                continue;
            if (!referenced.Contains(entry.FullName))
                throw new ModPackageException($"The package contains '{entry.FullName}', which is not referenced by the manifest.");
        }

        return new ModPackageContents(manifest, payloads);
    }

    private static bool IsPayloadEntryName(string name)
    {
        if (!name.StartsWith(ModPackage.PayloadDirectory, StringComparison.Ordinal))
            return false;
        return ModManifestValidator.IsSha256Hex(name.Substring(ModPackage.PayloadDirectory.Length));
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~ModPackageReaderTests"`
Expected: PASS. `RejectsUnexpectedEntryPaths` runs five times.

Twelve fact methods, sixteen test cases: eleven `[Fact]` plus one `[Theory]` carrying five
`InlineData` cases. Three facts were added in review round 1, and each has a specific reason to
exist:

- `ReadsBackAPackageWhoseAssetsShareOnePayload` - the round 1 Critical. The writer deduplicates
  identical replacement bytes, and the validator ties each asset's payload name to its replacement
  hash, so a shared payload reference is a legal package. `ReadsBackWhatWasBuilt` uses two
  different replacement byte arrays, so nothing else in this file builds a deduplicated package and
  the reader's refusal of one went unnoticed.
- `RejectsADuplicatePayloadEntry` - the round 1 Important. Two entries with one name, where
  `GetEntry` silently honours the first.
- `RejectsAPackageWhoseEntryDataIsDamaged` - the round 1 Important. Built by the writer so the
  package is valid in every other respect and its payload is referenced, then corrupted by
  overstating one entry's central-directory compressed size: the constructor still succeeds and the
  entry list is still correct, so only reading the entry's data can fail. That is the shape that
  distinguishes a guarded read phase from a constructor-only guard. The original version of this
  fact used a manifest with no assets, so the entry was never read and the unreferenced sweep threw
  first - the fact could not fail for the reason it existed. It also asserted
  `IsAssignableFrom<IOException>`, which is unsatisfiable here: `InvalidDataException` derives from
  `SystemException`, not `IOException`, so only `EndOfStreamException` among the reviewer's two
  observed types is an `IOException`. Both errors were found by the implementer, who stopped rather
  than weakening either line.

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj`

Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Packages/ModPackageContents.cs src/Gizmo86.Core/Packages/ModPackageReader.cs src/Gizmo86.Core.Tests/ModPackageTestZip.cs src/Gizmo86.Core.Tests/ModPackageReaderTests.cs
git commit -m "feat(core): add the strict mod package reader"
```

---

### Task 5: Build recipe and the `package` CLI verbs

**Files:**
- Create: `src/Gizmo86.Core/Packages/ModBuildRecipe.cs`
- Create: `src/Gizmo86.Core/Packages/GameArchiveLookup.cs`
- Modify: `src/Gizmo86.Cli/Program.cs` (dispatch after the `texture` blocks; handlers after `TextureEncode`; three usage lines)
- Test: `src/Gizmo86.Core.Tests/ModBuildRecipeTests.cs`
- Test: `src/Gizmo86.Core.Tests/GameArchiveLookupTests.cs`

**Note (carried from Task 1's review, recorded here because this is the only task that builds a
fingerprint from the scanner - the scanner emits UPPERCASE hex):** `GameInstallScanner.Hash`
(`src/Gizmo86.Core/GameInstallScanner.cs:41`) returns `Convert.ToHexString(...)`, which is
uppercase, and `GameInstallSnapshot.ExecutableSha256` / `IndexSha256` / `ArchiveSnapshot.Sha256` carry
that casing. The manifest requires 64 **lowercase** hex, so `PackageBuild` must lowercase every hash
it copies out of the snapshot - the executable hash, the index hash, and each archive's hash. The
lowercase rule itself is the format's contract and does not change: widening `IsSha256Hex` to accept
uppercase would let a hash field and its derived payload path disagree in case, which is the
ambiguity the rule exists to prevent. Copying scanner output in verbatim would make every real
package fail validation.

**Warning: the first draft of this task's code did the opposite.** The note above existed and the
`PackageBuild` handler still built the fingerprint with `snapshot.ExecutableSha256` verbatim, so
every real package would have failed its own manifest validation. This is the same prose-versus-code
divergence that has now appeared in three separate tasks, and it is the single most expensive class
of defect in this plan: the prose is the thing a reviewer reads and the code is the thing that runs.
**Every numeric or string literal in this task's handlers that comes from the scanner must be traced
back to this note and lowercased, and the implementer must say so explicitly in the report, naming
each of the three.**

**Note (carried from Task 4's review): the archive lookup moves into `Core` and is tested.** The
first draft put `ReadOriginal` in `Program.cs` as a local function, where it could not be tested at
all. It is the code most likely to be wrong: it resolves a recipe asset to the original bytes whose
SHA-256 the manifest will record, and a wrong answer here is silent - the package builds, validates,
and claims a replacement for the wrong file. The game truncates archive names to eight characters
(`characte.arc`, `animatio.arc`, `quickdat.arc`), so a category cannot be mapped to an archive by
simple concatenation - `"character"` is not `characte.arc`. `GameArchiveLookup` therefore matches
the category against each archive's file name case-insensitively, with or without the `.arc`
extension, and on no match reports the archives that are actually there, so the recipe author is told
what to write instead of guessing.

**Interfaces:**
- Consumes: `ModPackageWriter.Build`, `ModPackageReader.Read`, `GameInstallScanner`,
  `ArcArchiveReader` (Tasks 3 and 4, plus existing code).
- Produces:
  - `public sealed record ModBuildRecipeAsset(string Category, string Name, string Replacement);`
  - `public sealed record ModBuildRecipe(string Title, string Author, string Version, IReadOnlyList<ModBuildRecipeAsset> Assets);`
  - `public static class ModBuildRecipeJson` with `public static ModBuildRecipe Load(string path)`.
  - `public sealed class GameArchiveLookup : IDisposable` with a constructor taking
    `IReadOnlyList<(string Name, string Path)>` - **not** `ArchiveSnapshot`, which carries no path -
    and `public byte[] ReadOriginal(string category, string name)`.
  - CLI: `gizmo86 package build <out.TNT> --game <dir> --recipe <path>` (7 tokens) and
    `gizmo86 package inspect <file.TNT>` (3 tokens). Exit `0` / `1` handled error / `2` usage.

- [ ] **Step 1: Write the failing tests**

Create `src/Gizmo86.Core.Tests/ModBuildRecipeTests.cs`:

```csharp
using Gizmo86.Core.Packages;

namespace Gizmo86.Core.Tests;

public class ModBuildRecipeTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"recipe_{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_path))
            File.Delete(_path);
    }

    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [Fact]
    public void LoadsARecipe()
    {
        File.WriteAllText(_path, """
            {
              "title": "A mod",
              "author": "Someone",
              "version": "1.0.0",
              "assets": [
                { "category": "textures", "name": "quickclaw_body", "replacement": "C:/mods/quickclaw_body.txfl" },
                { "category": "textures", "name": "a name with spaces", "replacement": "C:/mods/other.txfl" }
              ]
            }
            """);

        ModBuildRecipe recipe = ModBuildRecipeJson.Load(_path);

        Assert.Equal("A mod", recipe.Title);
        Assert.Equal("Someone", recipe.Author);
        Assert.Equal("1.0.0", recipe.Version);
        Assert.Equal(2, recipe.Assets.Count);
        Assert.Equal("a name with spaces", recipe.Assets[1].Name);
        Assert.Equal("C:/mods/other.txfl", recipe.Assets[1].Replacement);
    }

    [Fact]
    public void RejectsAnAssetWithNoReplacementPath()
    {
        File.WriteAllText(_path, """
            {
              "title": "A", "author": "B", "version": "1",
              "assets": [ { "category": "textures", "name": "x", "replacement": "" } ]
            }
            """);

        var error = Assert.Throws<ModPackageException>(() => ModBuildRecipeJson.Load(_path));
        Assert.Contains("replacement", error.Message);
    }

    [Fact]
    public void RejectsARecipeWithNoAssets()
    {
        File.WriteAllText(_path, """{ "title": "A", "author": "B", "version": "1", "assets": [] }""");
        Assert.Throws<ModPackageException>(() => ModBuildRecipeJson.Load(_path));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~ModBuildRecipeTests"`

Expected: build fails. `ModBuildRecipeJson` does not exist.

- [ ] **Step 3: Write the implementation**

Create `src/Gizmo86.Core/Packages/ModBuildRecipe.cs`:

```csharp
using System.Text.Json;

namespace Gizmo86.Core.Packages;

public sealed record ModBuildRecipeAsset(string Category, string Name, string Replacement);

public sealed record ModBuildRecipe(
    string Title,
    string Author,
    string Version,
    IReadOnlyList<ModBuildRecipeAsset> Assets);

// The CLI's build input is a file rather than per-asset flags, because the real asset names
// contain spaces, dots, commas and ampersands. No flag grammar stays unambiguous in the presence
// of those, and a structured file can also be reviewed and reproduced.
public static class ModBuildRecipeJson
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static ModBuildRecipe Load(string path)
    {
        ModBuildRecipe? recipe;
        try
        {
            recipe = JsonSerializer.Deserialize<ModBuildRecipe>(File.ReadAllText(path), Options);
        }
        catch (JsonException error)
        {
            throw new ModPackageException($"The build recipe '{path}' is not valid JSON.", error);
        }
        catch (IOException error)
        {
            throw new ModPackageException($"The build recipe '{path}' could not be read.", error);
        }

        if (recipe is null)
            throw new ModPackageException($"The build recipe '{path}' is empty.");

        if (string.IsNullOrWhiteSpace(recipe.Title))
            throw new ModPackageException("The build recipe needs a non-empty title.");
        if (string.IsNullOrWhiteSpace(recipe.Author))
            throw new ModPackageException("The build recipe needs a non-empty author.");
        if (string.IsNullOrWhiteSpace(recipe.Version))
            throw new ModPackageException("The build recipe needs a non-empty version.");
        if (recipe.Assets.Count == 0)
            throw new ModPackageException("The build recipe lists no assets, so there is nothing to package.");

        foreach (ModBuildRecipeAsset asset in recipe.Assets)
        {
            if (string.IsNullOrWhiteSpace(asset.Category))
                throw new ModPackageException($"A recipe asset needs a non-empty category (offending name '{asset.Name}').");
            if (string.IsNullOrWhiteSpace(asset.Name))
                throw new ModPackageException("A recipe asset needs a non-empty name.");
            if (string.IsNullOrWhiteSpace(asset.Replacement))
                throw new ModPackageException($"The recipe asset '{asset.Category}/{asset.Name}' has no replacement path.");
            if (!File.Exists(asset.Replacement))
                throw new ModPackageException($"The replacement file '{asset.Replacement}' for '{asset.Category}/{asset.Name}' does not exist.");
        }

        return recipe;
    }
}
```

Create `src/Gizmo86.Core/Packages/GameArchiveLookup.cs`:

```csharp
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Packages;

// Resolves a recipe's (category, name) to the original bytes whose SHA-256 the manifest records.
// Two decisions are load-bearing here. The category selects the archive, because the manifest
// identifies an asset by the pair: resolving by name alone could return the entry of the same name
// from a different archive and record a hash of the wrong file, which is a silent wrong answer
// rather than an error. And each archive is parsed at most once, because ArcArchiveReader.Read
// costs real work on the big ones - datasets.arc is 485 MB - and this type exists so that cost is
// paid once per build rather than once per asset.
public sealed class GameArchiveLookup : IDisposable
{
    private readonly Dictionary<string, FileStream> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ArcArchiveReader> _readers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ArcArchive> _tables = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _archiveNames = [];

    public GameArchiveLookup(IReadOnlyList<(string Name, string Path)> archives)
    {
        foreach ((string name, string path) in archives)
        {
            // The game truncates archive names to eight characters, so the category a recipe uses
            // may be the truncated stem. Both the bare stem and the full file name are accepted
            // rather than deriving one from the other.
            _archiveNames.Add(name);
            _files[name] = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            _readers[name] = new ArcArchiveReader(_files[name]);
        }
    }

    public byte[] ReadOriginal(string category, string name)
    {
        ArcArchive table = Table(category);

        // No ambiguity check on the entry name, deliberately. ArcArchiveLayout already refuses
        // repeated entry names, so ArcArchiveReader.Read throws before this ever sees a table
        // holding two entries called the same thing. A guard against an impossible state is a
        // claim no test can back, and this plan has already spent a review round on a guard that
        // turned out to be exactly that kind of claim - in the reader, where it was worse, because
        // it rejected a package the writer legitimately produced.
        ArcEntry? match = null;
        foreach (ArcEntry entry in table.Entries)
        {
            if (string.Equals(entry.Name, name, StringComparison.Ordinal))
            {
                match = entry;
                break;
            }
        }

        if (match is null)
        {
            throw new ModPackageException(
                $"The archive for category '{category}' has no entry named '{name}'.");
        }

        using Stream entryStream = _readers[table.SourceName!].OpenEntry(match);
        using var buffer = new MemoryStream();
        entryStream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private ArcArchive Table(string category)
    {
        string file = category.EndsWith(".arc", StringComparison.OrdinalIgnoreCase) ? category : category + ".arc";
        if (!_files.ContainsKey(file))
        {
            throw new ModPackageException(
                $"No archive matches category '{category}'. The installed game has: {string.Join(", ", _archiveNames.Order(StringComparer.Ordinal))}.");
        }

        if (!_tables.TryGetValue(file, out ArcArchive? table))
        {
            table = _readers[file].Read(file);
            _tables[file] = table;
        }

        return table;
    }

    public void Dispose()
    {
        foreach (FileStream file in _files.Values)
            file.Dispose();
    }
}
```

Create `src/Gizmo86.Core.Tests/GameArchiveLookupTests.cs`:

```csharp
using System.Text;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Packages;

namespace Gizmo86.Core.Tests;

public class GameArchiveLookupTests : IDisposable
{
    private readonly List<string> _paths = [];

    public void Dispose()
    {
        foreach (string path in _paths)
            if (File.Exists(path))
                File.Delete(path);
    }

    [Theory]
    [InlineData("textures", "textures.arc")]
    [InlineData("textures.arc", "textures.arc")]
    [InlineData("TEXTURES", "textures.arc")]
    public void ResolvesAnAssetByCategoryAndName(string category, string archive)
    {
        string path = WriteArchive(archive, ("quickclaw_body", "original bytes"));
        using var lookup = new GameArchiveLookup([(archive, path)]);

        Assert.Equal("original bytes", Encoding.ASCII.GetString(lookup.ReadOriginal(category, "quickclaw_body")));
    }

    [Fact]
    public void RefusesAnUnknownCategoryAndListsWhatIsThere()
    {
        string path = WriteArchive("textures.arc", ("quickclaw_body", "original bytes"));
        using var lookup = new GameArchiveLookup([("textures.arc", path)]);

        var error = Assert.Throws<ModPackageException>(() => lookup.ReadOriginal("nope", "quickclaw_body"));

        // The message has to name the real archives. Game archive names are truncated to eight
        // characters, so a recipe author who writes "character" has to be told the file is called
        // "characte.arc" rather than left to guess what the category should be.
        Assert.Contains("nope", error.Message);
        Assert.Contains("textures.arc", error.Message);
    }

    [Fact]
    public void RefusesAnUnknownEntryAndNamesTheCategory()
    {
        string path = WriteArchive("textures.arc", ("quickclaw_body", "original bytes"));
        using var lookup = new GameArchiveLookup([("textures.arc", path)]);

        var error = Assert.Throws<ModPackageException>(() => lookup.ReadOriginal("textures", "absent"));
        Assert.Contains("absent", error.Message);
        Assert.Contains("textures", error.Message);
    }

    [Fact]
    public void ReadsTwoAssetsFromOneArchiveWithoutReparsing()
    {
        string path = WriteArchive(
            "textures.arc",
            ("quickclaw_body", "first payload"),
            ("quickclaw_claw", "second payload"));
        using var lookup = new GameArchiveLookup([("textures.arc", path)]);

        Assert.Equal("first payload", Encoding.ASCII.GetString(lookup.ReadOriginal("textures", "quickclaw_body")));
        Assert.Equal("second payload", Encoding.ASCII.GetString(lookup.ReadOriginal("textures", "quickclaw_claw")));
    }

    private string WriteArchive(string name, params (string Entry, string Content)[] entries)
    {
        string path = Path.Combine(Path.GetTempPath(), $"lookup_{Guid.NewGuid():N}.arc");
        _paths.Add(path);

        var write = new List<ArcWriteEntry>();
        var payloads = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach ((string entry, string content) in entries)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(content);
            write.Add(new ArcWriteEntry(entry, bytes.Length, Crc32(bytes), 0));
            payloads[entry] = bytes;
        }

        using FileStream file = new(path, FileMode.Create, FileAccess.Write, FileShare.None);
        ArcArchiveWriter.Write(file, write, 2048, entryName =>
        {
            var stream = new MemoryStream(payloads[entryName], writable: false);
            return stream;
        });

        return path;
    }

    // No CRC helper: the reader never verifies CRCs, so a literal 0 is what the writer
    // records and ArcArchiveWriterTests already does the same. System.IO.Hashing is a NuGet
    // package, not BCL, and the plan adds no PackageReference.
}
```

**`GameArchiveLookup`'s constructor takes `IReadOnlyList<(string Name, string Path)>`**, not
`IReadOnlyList<ArchiveSnapshot>`. `ArchiveSnapshot` is `(string Name, long Length, string Sha256)`
and carries no path, so it cannot reach the file on disk; the CLI projects the snapshot onto name
and path pairs where it already knows the `data` directory. The snapshot's hash is irrelevant to a
lookup and must not influence the design.

**Two facts about the block size and the CRC, both established by opening the real archives rather
than by reasoning, and both now settled so no one re-derives them wrongly:**

- **`blockSize` is `1`, not `2048`.** `2048` is `audiostr.arc`'s value. The eleven byte-tight
  containers including `textures.arc` carry no padding at all; only `audiostr` (2048), `datasets`
  (4096), `samples` (4) and `sounds` (64) are padded. A wrong block size still round-trips through
  the test's own writer, so a passing fact could not have caught it - the value was only knowable
  from the archives themselves.
- **No CRC is needed, and `System.IO.Hashing` is not available anyway.** It is a NuGet package,
  absent from the .NET 9 reference pack, so it is not BCL and this plan adds no `PackageReference`
  for it. The reader never verifies CRCs, so a literal `0` is correct, and it is what
  `ArcArchiveWriterTests` already records.
Modify `src/Gizmo86.Cli/Program.cs`. Add two usings to its using block:

```csharp
using Gizmo86.Core.Packages;
using Gizmo86.Core.Textures;
```

Insert these two dispatch blocks after the `texture encode` blocks and before
`Console.Error.WriteLine("Usage:")`:

```csharp
if (args.Length == 7 && string.Equals(args[0], "package", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "build", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[3], "--game", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[5], "--recipe", StringComparison.OrdinalIgnoreCase))
    return PackageBuild(args[2], args[4], args[6]);

if (args.Length == 3 && string.Equals(args[0], "package", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "inspect", StringComparison.OrdinalIgnoreCase))
    return PackageInspect(args[2]);
```

Add these two lines to the usage block, after the `texture encode` line:

```csharp
Console.Error.WriteLine("  gizmo86 package build <out.TNT> --game <dir> --recipe <path>");
Console.Error.WriteLine("  gizmo86 package inspect <file.TNT>");
```

Append these handlers after `TextureEncode`:

```csharp
int PackageBuild(string outputPath, string gameDirectory, string recipePath)
{
    try
    {
        ModBuildRecipe recipe = ModBuildRecipeJson.Load(recipePath);

        // The fingerprint and every original hash come from the installed game rather than from
        // the recipe, so neither can be mistyped by whoever wrote it.
        GameInstallSnapshot snapshot = GameInstallScanner.Scan(gameDirectory);

        // The scanner emits UPPERCASE hex and the manifest requires 64 lowercase hex, so all
        // three hashes are lowercased here. Widening IsSha256Hex to accept uppercase would be the
        // wrong fix: it would let a hash field and its derived payload path disagree in case.
        var fingerprint = new ModGameFingerprint(
            snapshot.ExecutableSha256.ToLowerInvariant(),
            snapshot.IndexSha256.ToLowerInvariant(),
            snapshot.Archives
                .Select(archive => new ModArchiveFingerprint(archive.Name, archive.Length, archive.Sha256.ToLowerInvariant()))
                .ToArray());

        var assets = new List<ModPackageAsset>();
                // ArchiveSnapshot carries no path, so the name and path are projected here, where the
        // scanner already resolved where `data` lives. The lookup must not assume that layout.
        var archiveFiles = snapshot.Archives
            .Select(archive => (archive.Name, Path.Combine(snapshot.GameDirectory, "data", archive.Name)))
            .ToArray();
        using var originals = new GameArchiveLookup(archiveFiles);
        foreach (ModBuildRecipeAsset asset in recipe.Assets)
        {
            byte[] source = originals.ReadOriginal(asset.Category, asset.Name);
            byte[] replacement = File.ReadAllBytes(asset.Replacement);
            assets.Add(new ModPackageAsset(asset.Category, asset.Name, source, replacement));
        }

        ModPackageWriter.Build(outputPath, recipe.Title, recipe.Author, recipe.Version, fingerprint, assets);
        Console.WriteLine($"{Path.GetFileName(outputPath)}: built {assets.Count} asset(s), {new FileInfo(outputPath).Length} bytes");
        return 0;
    }
    catch (Exception error) when (error is ModPackageException or IOException or UnauthorizedAccessException or ArgumentException)
    {
        Console.Error.WriteLine(error.Message);
        return 1;
    }
}

int PackageInspect(string packagePath)
{
    try
    {
        ModPackageContents contents = ModPackageReader.Read(packagePath);
        ModManifest manifest = contents.Manifest;

        Console.WriteLine($"{Path.GetFileName(packagePath)}: {manifest.Title} {manifest.Version} by {manifest.Author}");
        Console.WriteLine($"  schema version {manifest.SchemaVersion}; {manifest.Assets.Count} asset(s); {contents.Payloads.Count} verified payload(s)");
        foreach (ModAssetEntry asset in manifest.Assets)
            Console.WriteLine($"  {asset.Category}/{asset.Name}  {contents.PayloadFor(asset).Length} bytes  {asset.ReplacementSha256}");

        return 0;
    }
    catch (Exception error) when (error is ModPackageException or IOException or UnauthorizedAccessException or ArgumentException)
    {
        Console.Error.WriteLine($"{Path.GetFileName(packagePath)}: {error.Message}");
        return 1;
    }
}
```

Note that `GameArchiveLookup` replaces the first draft's `ReadOriginal` local function entirely: do
not add that function back. **Correction: the existing `using Gizmo86.Core.Archives;` in `Program.cs`
must stay** - the pre-existing `arc` handlers use `ArcArchiveReader` and `ArcFormatException`, so
removing it does not compile.

**`ModPackageException`'s comment is now imprecise, and Task 5 is where that becomes visible.** The
first draft of the reader's read-phase guard translates an `IOException` into a
`ModPackageException`, while the exception's own comment says it is "Distinct from an IOException".
Both can be true only because the CLI reads by path: `Read(string)` opens its `FileStream` outside
every guard, so a missing or unreadable file surfaces as `FileNotFoundException` / `IOException` and
is caught by these handlers' own `IOException` arm, giving exit 1 with the real reason. The reader's
`IOException` arm is therefore unreachable from the shipped verbs. **Ruling: correct the comment** to
say that a package read *by stream* wraps an `IOException` as `InnerException` because a truncated or
faulting read is a damaged package, and record the CLI's exit codes for four cases - valid package
(0), missing file (1), not a ZIP (1), wrong argument count (2) - so the mapping is observed rather
than assumed. Report what you observe for each; if the wrong-argument-count case does not already
exit 2, stop and report rather than changing the dispatch arity. **A fact pinning the exit codes is
deferred to Task 8**, not written here: it is a process-level test and belongs with the other
coverage work rather than in a task whose file list is already at five paths.

- [ ] **Step 4: Run the tests and hand-verify the verbs**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~ModBuildRecipeTests|FullyQualifiedName~GameArchiveLookupTests"`

Expected: PASS. Three recipe facts, plus six lookup cases from four methods - `ResolvesAnAssetByCategoryAndName`
runs three times, one per accepted spelling of the category. The three accepted spellings matter:
game archive names are truncated to eight characters, so the recipe author may write the bare stem,
the full file name, or any casing, and all three must resolve to the same archive.

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj`

Expected: all pass.

Run: `dotnet build src/Gizmo86.Cli/Gizmo86.Cli.csproj` -> 0 warnings, 0 errors.

Hand-verify determinism through the CLI, which is the point of shipping the verbs:

```powershell
$tmp = "C:\Users\Nick\AppData\Local\Temp\opencode\package-check"
New-Item -ItemType Directory -Force -Path $tmp | Out-Null
$rgba = [byte[]]::new(256*256*4)
for ($i = 0; $i -lt $rgba.Length; $i++) { $rgba[$i] = [byte](($i * 7) % 256) }
[IO.File]::WriteAllBytes("$tmp\replacement.txfl", $rgba)
'{"title":"Determinism check","author":"Nick","version":"1.0.0","assets":[{"category":"textures","name":"quickclaw_body","replacement":"C:\Users\Nick\AppData\Local\Temp\opencode\package-check\replacement.txfl"}]}' | Set-Content "$tmp\recipe.json"
dotnet run --project src/Gizmo86.Cli -- package build "$tmp\one.TNT" --game "D:\Games\Pitfall - TLE" --recipe "$tmp\recipe.json"
dotnet run --project src/Gizmo86.Cli -- package build "$tmp\two.TNT" --game "D:\Games\Pitfall - TLE" --recipe "$tmp\recipe.json"
(Get-FileHash "$tmp\one.TNT").Hash
(Get-FileHash "$tmp\two.TNT").Hash
dotnet run --project src/Gizmo86.Cli -- package inspect "$tmp\one.TNT"
```

Expected: both hashes identical, and `inspect` prints the title, the asset, and its byte count,
exiting 0. Capture the verbatim output. If the two hashes differ, stop and report: determinism is
this ticket's central claim and a difference here invalidates it.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Packages/ModBuildRecipe.cs src/Gizmo86.Core.Tests/ModBuildRecipeTests.cs src/Gizmo86.Cli/Program.cs
git commit -m "feat(cli): add package build and inspect verbs"
```

---

### Task 6: Live test - a package carries a usable texture

**Files:**
- Create: `src/Gizmo86.Core.Tests/LiveModPackageTests.cs`

**Interfaces:**
- Consumes: `ModPackageWriter`, `ModPackageReader`, `TxflCodec` (Tasks 3, 4, and Task 6-8 of the
  TXFL plan), `GameFixture`.
- Produces: no production surface.

- [ ] **Step 1: Write the test**

Create `src/Gizmo86.Core.Tests/LiveModPackageTests.cs`:

```csharp
using Gizmo86.Core.Packages;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class LiveModPackageTests : IDisposable
{
    private readonly string _package = Path.Combine(Path.GetTempPath(), $"live_{Guid.NewGuid():N}.TNT");

    public void Dispose()
    {
        if (File.Exists(_package))
            File.Delete(_package);
    }

    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [LooseTreeFact]
    public void APackageCarriesATextureThatStillDecodes()
    {
        // The container's claim is that it is transparent, and that claim is exact: the bytes read
        // back are the bytes written, with no tolerance and no re-encoding. That is asserted first,
        // because it is the part this task is actually about.
        //
        // The second half is the reason the ticket exists: a package holds a *usable* asset rather
        // than arbitrary bytes. That half cannot be exact, because re-encoding a game-authored
        // file is lossy-but-close - a BC1 encoder is not a bijective inverse of a decoder for
        // blocks a different compressor authored. Measured on this exact file by
        // LiveTxflParityTests.QuickclawRoundTripIsStableAndHeaderIdentityHolds: worst per-channel
        // delta 28, mean 0.2921 over 196,608 RGB samples, with the endpoints themselves round
        // tripping exactly. The budgets come from ReencodeBudget, which LiveTxflParityTests also
        // uses: the two tests answer different questions about the same lossy encode, so sharing
        // the numbers is what stops them drifting apart rather than a comment claiming they cannot.
        var fixture = GameFixture.Discover();
        byte[] source = File.ReadAllBytes(Path.Combine(fixture.LooseTree!, "textures", "quickclaw_body"));
        TxflTexture original = TxflCodec.Decode(source);

        byte[] replacement = TxflCodec.EncodeDxt1(
            original.Rgba32, original.Header.Width, original.Header.Height, "quickclaw_body");
        var fingerprint = new ModGameFingerprint(Hash, Hash, []);

        ModPackageWriter.Build(
            _package, "Live check", "Nick", "1.0.0", fingerprint,
            [new ModPackageAsset("textures", "quickclaw_body", source, replacement)]);

        ModPackageContents contents = ModPackageReader.Read(_package);
        ModAssetEntry entry = Assert.Single(contents.Manifest.Assets);
        byte[] payload = contents.PayloadFor(entry);

        // Exact. The container did not alter one byte.
        Assert.Equal(replacement, payload);

        TxflTexture restored = TxflCodec.Decode(payload);
        Assert.Equal(original.Header.Width, restored.Header.Width);
        Assert.Equal(original.Header.Height, restored.Header.Height);
        Assert.Equal(TxflPixelFormat.Dxt1, restored.Header.Format);
        Assert.Equal("quickclaw_body", restored.Header.Name);

        long worst = 0, total = 0;
        int samples = 0;
        for (int i = 0; i < original.Rgba32.Length; i += 4) // skip alpha: 255 on both sides
        {
            for (int channel = 0; channel < 3; channel++)
            {
                int delta = Math.Abs(original.Rgba32[i + channel] - restored.Rgba32[i + channel]);
                worst = Math.Max(worst, delta);
                total += delta;
                samples++;
            }
        }

        Assert.True(worst <= ReencodeBudget.WorstPerChannel, $"The packaged texture differs from the original by up to {worst} per channel (budget {ReencodeBudget.WorstPerChannel}).");
        Assert.True((double)total / samples <= ReencodeBudget.MeanPerChannel, $"Packaged texture mean channel error {(double)total / samples:F4} exceeds the {ReencodeBudget.MeanPerChannel} budget.");
    }
}
```

- [ ] **Step 2: Run the test to verify it passes**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~LiveModPackageTests"`

Expected: PASS. If it reports a skip, the loose tree is not resolving - report the skip reason
verbatim rather than continuing.

**Two claims, deliberately asserted at two different strengths. Do not "simplify" this into one.**

- `Assert.Equal(replacement, payload)` is **exact**, and it is the container's actual contract. The
  reader returns the bytes the writer was given, unaltered. If this ever fails, the package is
  broken and no tolerance discussion applies.
- The RGBA comparison is **tolerant**, because the tolerance belongs to the *codec*, not to the
  package. Re-encoding a game-authored file is lossy-but-close: a BC1 encoder is not a bijective
  inverse of a decoder for blocks a different compressor authored, so the interpolated palette
  entries shift. `LiveTxflParityTests.QuickclawRoundTripIsStableAndHeaderIdentityHolds` already
  measures this on the same file, and the budgets here are deliberately the same 32 and 0.5 so the
  two cannot drift apart.

**An earlier draft of this task asserted the RGBA buffers were equal and told the implementer to
replace that with a tolerance if it failed. That instruction is removed, and removing it is the
point.** "Write the assertion you want, weaken it when it is red" is how a test stops testing
anything, and this plan has now hit the same defect from four different directions: a brief whose
tests contradicted its code, a fact satisfied by a neighbouring guard, a fact named for behaviour it
did not pin, and a stale count. The tolerance was always correct; writing it as a *contingency*
rather than as the assertion is what was wrong. State the real bound up front, and if a measurement
comes back above it, that is a finding to report - not a threshold to move.

If either tolerance is exceeded, **stop and report the measured worst and mean** rather than
adjusting the budget. A large value means the codec is wrong, not the package, and the budgets
belong to the TXFL ticket rather than this one.

- [ ] **Step 3: Run the full suite**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj`

Expected: all pass, with no facts skipped.

- [ ] **Step 4: Commit**

```bash
git add src/Gizmo86.Core.Tests/LiveModPackageTests.cs
git commit -m "test(core): verify a packaged texture still decodes"
```

---

### Task 7: Documentation

**Files:**
- Create: `docs/formats/tnt.md`
- Modify: `docs/ROADMAP.md` (section 2 verified-starting-point bullet, section 6 ticket 5)
- Modify: `README.md` (Current state, the run-command block, the format-docs list if it has one)

**Note (added by the controller, Task 7): a format doc is in scope.** The repo documents every format
it implements - `docs/formats/arc.md` and `docs/formats/txfl.md` - and this task's format carries at
least as much detail a user needs: the manifest schema and every field rule, the six determinism
controls, the entry layout, the rejection list, and the exit codes. Without it, the only description
of `.TNT` a modder can find is a superpowers planning document, which is the wrong place to look and
not something to point at. Write `docs/formats/tnt.md` from
`docs/superpowers/specs/2026-09-28-mod-package-design.md`, covering what a user needs to build and
inspect a package, and following the shape of the existing two format docs. **State plainly that no
installer exists and no asset type is replaceable.** If either existing format doc has a house
structure, match it.

**Interfaces:**
- Consumes: nothing.
- Produces: nothing.

- [ ] **Step 1: Update the ROADMAP**

In section 2, the bullet about mod packages currently reads as though no package work exists. State
what is now true: the `.TNT` format, its manifest, the deterministic writer, and the strict reader
are implemented and tested; nothing installs a package yet, and no asset type is replaceable, which
still needs the repeatable in-game check.

In section 6, change ticket 5 to read as advanced but not closed, in the same style as ticket 4:
schema, deterministic build and strict validation are done; the transactional installer that
assembles archives and rolls back is ticket 6, and the M1 gate is still open.

Do not mark any gate as passed, and do not use the word "replaceable" about any asset type.

- [ ] **Step 2: Update the README**

In the run-command block, add these two lines after the `texture encode` line:

```
dotnet run --project src/Gizmo86.Cli -- package inspect 'C:\path\to\mod.TNT'
dotnet run --project src/Gizmo86.Cli -- package build 'C:\out\mod.TNT' --game 'D:\Games\Pitfall - TLE' --recipe 'C:\path\to\recipe.json'
```

In the `Current state` paragraph, the clause "`.TNT` is reserved for app-managed mod packages;
package creation ... not implemented yet" is now false. Replace it with a statement that the
container, manifest, deterministic build and strict validation are implemented, that building a
package does not install it, and that no mod has been applied to a game yet.

Keep the existing sentence that texture replacement is not accepted yet because the in-game check
has not run.

- [ ] **Step 3: Verify the tree and commit**

Run: `git status --short`

Expected: only `docs/formats/tnt.md`, `docs/ROADMAP.md` and `README.md`. Nothing else.

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj`

Expected: all pass - 299 passed, 0 skipped. **Report the skipped count explicitly**; a live test
that silently skips reads as a pass and this plan has been bitten by that shape before.

```bash
git add docs/formats/tnt.md docs/ROADMAP.md README.md
git commit -m "docs: record the mod package format and its current status"
```

**Before committing, verify every factual claim the docs make against the code rather than against
this plan.** In particular: that the six determinism controls are exactly the ones the writer and
the serialiser apply, that the rejection list matches what `ModPackageReader` and `ModManifestValidator` actually
reject, and that the exit codes match the two CLI handlers. This plan has carried at least seven
false claims about its own codebase, every one of them caught downstream by an implementer or a
reviewer reading the real source - so a documentation task is precisely where another one is most
likely, and where it does the most damage, because a documented falsehood is believed.

---

### Task 8: Validator coverage follow-up

**Files:**
- Modify: `src/Gizmo86.Core.Tests/ModManifestTests.cs`
- Modify: `src/Gizmo86.Core.Tests/ModManifestJsonTests.cs`
- Modify: `src/Gizmo86.Core.Tests/ModBuildRecipeTests.cs`
- Modify: `src/Gizmo86.Core.Tests/ModPackageReaderTests.cs`
- Modify: `src/Gizmo86.Core/Packages/ModManifest.cs`

**Interfaces:**
- Consumes: `ModManifest`, `ModManifestValidator`, `ModManifestJson` (Tasks 1 and 2), plus the
  guards of `ModBuildRecipeJson` and `ModPackageReader` added in Tasks 5 and 4.
- Produces: no new API. This task only closes coverage gaps the reviews of Tasks 1, 2, 4, 5 and 7
  found.

**Why this task exists.** Task 1's brief prescribed exactly seven facts, so it passed spec
compliance while leaving seven of the validator's guards with no test at all: deleting any of them
leaves all ten facts green. The gap was a defect in the plan, not in the implementation, and it could
not be closed inside Task 1 without failing that task's spec compliance. The validator is the
manifest's trust boundary, so the gap is closed here.

**The list below is verified, not remembered.** Task 7's review independently re-derived it from the
test sources rather than trusting either this plan or the format doc, and found **eight** untested
guards rather than seven - the extra one is a `ModManifestJson` guard, not a `ModManifest` one, which
is why the file list grew. The eighth is in Step 1b. The format doc's per-case table names, for each
of the eight, what *does* currently exercise the guard - in every case a neighbouring field check, not
a fact aimed at it. That is the honest description of the gap: these guards fire in real malformed
input, but no fact isolates them, so deleting any one would not turn the suite red.

- [ ] **Step 1: Add a fact per uncovered validator guard**

Add to `ModManifestTests.cs`, one fact each, every assertion identifying the guard it exercises:

| Guard | Input that must be rejected | Assert message contains |
| --- | --- | --- |
| `supportedGame.executableSha256` shape | `ExecutableSha256 = "abc"` | `executableSha256` |
| `supportedGame.indexSha256` shape | `IndexSha256 = "abc"` | `indexSha256` |
| `supportedGame.archives[].name` blank | one archive with `Name = " "` | `archives` |
| negative archive length | one archive with `Length = -1` | `negative length` |
| `supportedGame.archives[].sha256` shape | one archive with `Sha256 = "abc"` | `sha256` |
| `assets[].replacementSha256` shape | asset with `ReplacementSha256 = "abc"` | `replacementSha256` |
| blank `dependencies[]` / `conflicts[]` entry | manifest with `Dependencies = [" "]` | `dependencies` |

The shape-guard facts must keep every other field valid, so the throw is provably from the guard under
test rather than a neighbouring one. Reuse the existing `Hash` / `OtherHash` constants and the
existing `Manifest(...)` helper rather than adding new fixtures.

- [ ] **Step 1b: Add the eighth fact, for the JSON null-manifest guard**

Add to `ModManifestJsonTests.cs`. A JSON document of literal `null` deserialises to a null
`ModManifest`, and Task 2 added a guard for it whose message is asserted nowhere. The fact writes
`null` to a file, loads it, and asserts the exception and its message. Check the guard's exact
current message rather than paraphrasing it, and check whether it names the path - if it does, the
fact should assert that too, because a user who wrote the wrong file needs to be told which.

- [ ] **Step 1c: Add the missing-replacement-file fact**

Add to `ModBuildRecipeTests.cs`. `ModBuildRecipeJson.Load` guards a replacement path that does not
exist, and Task 5's review recorded that no fact exercises it - the report admitted the gap. The fact
names a path that does not exist and asserts the message names *that path*, since "the file is
missing" is useless when twenty assets are listed.

- [ ] **Step 2: Add facts pinning the spec's positive permissions**

The spec permits several things, and nothing currently stops a later change from tightening them into
rejections. Add one fact covering all three:

- a manifest with **no assets** validates cleanly
- a manifest with **no archives** validates cleanly
- an asset whose `name` contains a space, a dot, a comma and an ampersand validates cleanly, and
  survives a serialise/deserialise round trip byte for byte

The last one is the one that matters most: the real texture tree contains names like
`b_kg_dirt overlay`, `a_aj_trench_edge.no_alpha` and `objects, dirigible, balloon`, and a future
character whitelist on `name` would break every real package. **Take those names from the real loose
tree, or use a name you have verified exists.** Task 7's review caught the format doc citing a
plausible but non-existent name, which is the characteristic failure of a documentation task: a made-up
example is indistinguishable from a real one to every later reader. The same rule applies here.

- [ ] **Step 3: Name the offending archive in its hash message**

`ModManifest.cs` currently labels the archive hash guard `supportedGame.archives[].sha256`, while the
blank-name guard two lines above already interpolates the archive's name. When there are twenty
archives, `[].sha256` does not say which one is malformed. Change the label to
`supportedGame.archives['{archive.Name}'].sha256` so both guards name the archive. Check no test
asserts the old label; if one does, update it in this task, and say so in your report.

- [ ] **Step 3b: Tighten the reader's one loose assertion, and add its missing control fact**

Two findings from Task 4's reviews, both small and both about the same file.

**`RejectsSomethingThatIsNotAZip` asserts `Assert.Contains("ZIP", ...)`, which the read-phase guard's
message also contains** ("...its ZIP structure is damaged"). It is the only reader fact that does not
identify its own guard by message. It is unreachable today - a text file cannot reach the read phase -
so this is a precision fix rather than a bug fix. Assert the constructor guard's own wording instead,
and confirm the fact is still red with the constructor catch removed.

**`RejectsAPackageWhoseEntryDataIsDamaged` has no permanent control.** Its attribution rests entirely
on the payload being read *before* the unreferenced sweep, and the control that would catch a
regression - the same package reads cleanly when the corruption is absent - exists only in a
throwaway file the implementer wrote and deleted. If the read order ever changed, the fact would
still pass while its reason evaporated. Add the control as a permanent fact: build the same package by
the writer, do not corrupt it, assert it reads back. Two facts together pin the order, which no
current fact pins.

- [ ] **Step 4: Run the tests**

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --filter "FullyQualifiedName~ModManifestTests|FullyQualifiedName~ModManifestJsonTests|FullyQualifiedName~ModBuildRecipeTests|FullyQualifiedName~ModPackageReaderTests"`

Expected: PASS. **Prove each new fact is load-bearing rather than reporting that the suite is
green.** Removing the guard each fact targets must turn *that fact* red and leave the others green -
with a control run before and after, and with `LastWriteTime` forced to now on every file you
mutate, because a stale DLL has invalidated four mutation campaigns in this plan. A fact that cannot
be shown red is a fact that proves nothing, and the entire purpose of this task is that these eight
guards can be shown to matter.

Run: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj`

Expected: all pass, 0 warnings.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core.Tests/ModManifestTests.cs src/Gizmo86.Core.Tests/ModManifestJsonTests.cs src/Gizmo86.Core.Tests/ModBuildRecipeTests.cs src/Gizmo86.Core.Tests/ModPackageReaderTests.cs src/Gizmo86.Core/Packages/ModManifest.cs
git commit -m "test(core): cover every manifest validation guard"
```

---

**Spec coverage.** Every section of the spec maps to a task: decisions table is realised in Tasks 1,
3 and 5; architecture and the dependency rule in Task 1; layout and `PayloadEntryName` in Task 1 and
used by 3 and 4; manifest schema and field rules in Task 1, serialisation in Task 2; build and all
five writer-side determinism controls in Task 3, plus canonical serialisation from Task 2; read
order in Task 4, which supplies the reader's own nine
guards and two happy-path facts, and which reaches six of the spec's fifteen rejection cases only
indirectly - malformed JSON, unknown `schemaVersion`, empty required string, malformed hash,
duplicate asset identity and payload-versus-hash are all produced by Task 1 and Task 2 code and are
covered there, with only the blank-title path exercised through the reader; error handling and exit
codes in Task 5; the recipe and both CLI verbs in Task 5; the live test in Task 6; out-of-scope
items are not implemented anywhere.

**Placeholder scan.** No TBD, TODO, or "similar to Task N". Every step carries real code.

**Type consistency.** `ModPackage.PayloadEntryName` is defined in Task 1 and used in Tasks 2, 3, 4
and 6 with the same signature. `ModManifestValidator.IsSha256Hex` is defined in Task 1 and used by the
reader in Task 4 and by the tests in Task 1. `ModPackageWriter.Build`'s signature in Task 3 matches the
call sites in Tasks 5 and 6. `ModPackageAsset(string, string, byte[], byte[])` is used identically in
Tasks 3, 5 and 6.

**Two defects found and fixed during writing, both recorded in place.** The writer's first draft put
archive names into `dependencies`; the correction is spelled out with the replacement code. The
reader test had two lines asserting nothing meaningful; they are shown and explicitly not to be
written.
