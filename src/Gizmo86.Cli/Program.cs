using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Packages;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

if (args.Length == 2 && string.Equals(args[0], "scan", StringComparison.OrdinalIgnoreCase))
    return Scan(args[1]);

if (args.Length == 3 && string.Equals(args[0], "arc", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "list", StringComparison.OrdinalIgnoreCase))
    return List(args[2]);

if (args.Length == 5 && string.Equals(args[0], "arc", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "verify", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[3], "--against", StringComparison.OrdinalIgnoreCase))
    return Verify(args[2], args[4]);

if (args.Length == 3 && string.Equals(args[0], "arc", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "rebuild", StringComparison.OrdinalIgnoreCase))
    return Rebuild(args[2]);

// extract all: `arc extract <archive> --out <dir>`
if (args.Length == 5 && string.Equals(args[0], "arc", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "extract", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[3], "--out", StringComparison.OrdinalIgnoreCase))
    return ArcExtract(args[2], null, args[4]);

// extract one: `arc extract <archive> --entry <name> --out <dir>`
if (args.Length == 7 && string.Equals(args[0], "arc", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "extract", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[3], "--entry", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[5], "--out", StringComparison.OrdinalIgnoreCase))
    return ArcExtract(args[2], args[4], args[6]);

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

if (args.Length == 3 && string.Equals(args[0], "texture", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "info", StringComparison.OrdinalIgnoreCase))
    return TextureInfo(args[2]);

if (args.Length >= 4 && args.Length <= 5 && string.Equals(args[0], "texture", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "decode", StringComparison.OrdinalIgnoreCase))
    return TextureDecode(args[2], args[3], args.Length == 5 ? args[4] : null);

// `texture export <file> <out.png>` writes a PNG sibling of the RGBA/ppm exports.
if (args.Length == 4 && string.Equals(args[0], "texture", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "export", StringComparison.OrdinalIgnoreCase))
    return TextureExport(args[2], args[3]);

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

if (args.Length == 7 && string.Equals(args[0], "package", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "build", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[3], "--game", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[5], "--recipe", StringComparison.OrdinalIgnoreCase))
    return PackageBuild(args[2], args[4], args[6]);

if (args.Length == 3 && string.Equals(args[0], "package", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "inspect", StringComparison.OrdinalIgnoreCase))
    return PackageInspect(args[2]);

Console.Error.WriteLine("Usage:");
Console.Error.WriteLine("  gizmo86 scan <PC game folder>");
Console.Error.WriteLine("  gizmo86 arc list <archive>");
Console.Error.WriteLine("  gizmo86 arc verify <archive> --against <loose-dir>");
Console.Error.WriteLine("  gizmo86 arc rebuild <archive> [--block-size <n>]");
Console.Error.WriteLine("  gizmo86 arc extract <archive> --out <dir>");
Console.Error.WriteLine("  gizmo86 arc extract <archive> --entry <name> --out <dir>");
Console.Error.WriteLine("  gizmo86 texture info <file>");
Console.Error.WriteLine("  gizmo86 texture decode <file> <out.rgba> [<out.ppm>]");
Console.Error.WriteLine("  gizmo86 texture export <file> <out.png>");
Console.Error.WriteLine("  gizmo86 texture encode <in.rgba> <out.txfl> --name <n> --width <w> --height <h> [--no-alpha]");
Console.Error.WriteLine("  gizmo86 package build <out.TNT> --game <dir> --recipe <path>");
Console.Error.WriteLine("  gizmo86 package inspect <file.TNT>");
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

// Both forms, a swept directory and a single archive, resolve the block size from this
// per-archive table; --block-size overrides the table for a single run. The sweep is the
// hand-runnable form of the live parity test, and it reports any archive whose real layout
// disagrees with the table below, which is what keeps that table honest. Declared as a local
// function rather than a field because this file is top-level statements, where fields do
// not exist.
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

            // A directory holding no .arc at all is what a mistyped path or an image-only
            // directory looks like. "0 of 0 archive(s) rebuild byte-for-byte" would report
            // that as a clean bill of health, and the same shape Verify refuses at :100,
            // so the sweep refuses it too rather than reporting success for a run that
            // checked nothing. The sweep's mission stays the same: the exit code is about
            // rebuilds, and finding none to check is not a rebuild that passed.
            if (checkedCount == 0)
            {
                Console.WriteLine($"No .arc archives found in {target}");
                return 1;
            }

            Console.WriteLine($"{checkedCount - failures.Count} of {checkedCount} archive(s) rebuild byte-for-byte in {target}");
            return failures.Count == 0 ? 0 : 1;
        }

        using var archiveFile = File.OpenRead(target);
        ArcRebuildResult single = ArcRebuildParity.Verify(archiveFile, blockSize ?? KnownBlockSizeFor(Path.GetFileName(target)));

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

int ArcExtract(string archivePath, string? entryName, string outputDirectory)
{
    try
    {
        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read(Path.GetFileName(archivePath));

        string output = Path.GetFullPath(outputDirectory);

        // The entry name is printed (Quoted, so a trailing space or dot is visible), and
        // when Windows has stripped such a suffix from the file that landed on disk, both
        // names are shown so the rename is never silent.
        List<string> written = entryName is null
            ? [.. ArcExtractor.ExtractAll(reader, archive, output)]
            : [ArcExtractor.ExtractOne(reader, archive, output, entryName)];

        for (int index = 0; index < written.Count; index++)
        {
            string name = entryName ?? archive.Entries[index].Name;
            string onDisk = Path.GetFileName(written[index]);
            string line = name == onDisk ? Quoted(name) : $"{Quoted(name)} (written as {Quoted(onDisk)}; Windows strips a trailing dot or space)";
            Console.WriteLine($"  {line}");
        }
        Console.WriteLine($"{archive.SourceName}: extracted {written.Count} entr{(written.Count == 1 ? "y" : "ies")} -> {output}");
        return 0;
    }
    catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException or DirectoryNotFoundException or EndOfStreamException)
    {
        Console.Error.WriteLine($"{Path.GetFileName(archivePath)}: {error.Message}");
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
    catch (Exception error) when (error is TxflException or ArgumentException or IOException or UnauthorizedAccessException or OverflowException)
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
    catch (Exception error) when (error is TxflException or ArgumentException or IOException or UnauthorizedAccessException or OverflowException)
    {
        Console.Error.WriteLine($"{Path.GetFileName(texturePath)}: {error.Message}");
        return 1;
    }
}

int TextureExport(string texturePath, string outPng)
{
    try
    {
        using var file = File.OpenRead(texturePath);
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        var texture = TxflCodec.Decode(bytes);

        PngWriter.WritePng(outPng, texture.Header.Width, texture.Header.Height, texture.Rgba32);

        Console.WriteLine($"{Path.GetFileName(texturePath)}: exported {texture.Header.Width}x{texture.Header.Height} -> {outPng}");
        return 0;
    }
    catch (Exception error) when (error is TxflException or ArgumentException or ArgumentOutOfRangeException or IOException or UnauthorizedAccessException or OverflowException)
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
        // scanner already resolved where `data` lives. GameArchiveLookup itself is handed paths
        // and knows nothing about the layout; "data" is this file's knowledge, not the lookup's.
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
        // ArcFormatException is listed because GameArchiveLookup is the only thing on this path that
        // can throw it, and nothing else in the list covers it: it derives from Exception directly,
        // so a damaged .arc printed a stack trace while the five pre-existing catch sites naming
        // it - across the arc list, verify and rebuild verbs - each handled it in one line.
        // Catching the base also covers ArcDuplicateEntryException.
    catch (Exception error) when (error is ModPackageException or ArcFormatException or IOException or UnauthorizedAccessException or ArgumentException)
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
    // Nothing on the read path throws ArcFormatException today - every rejection here is either a
    // ModPackageException from the reader or a file-level failure, all of which the rest of this
    // filter already covers. It is here because this filter is the handler's whole contract with
    // the user, and the reader is a public library over third-party input: its guards are wider than
    // today's reach and ticket 6 puts archive code on this path. Stated that way it is a deliberate
    // widening; stated as "the two verbs should not differ", it would be symmetry, and a catch list
    // assembled from symmetry rather than reachability is how PackageBuild lost ArcFormatException
    // for a whole task.
    catch (Exception error) when (error is ModPackageException or ArcFormatException or IOException or UnauthorizedAccessException or ArgumentException)
    {
        Console.Error.WriteLine($"{Path.GetFileName(packagePath)}: {error.Message}");
        return 1;
    }
}
