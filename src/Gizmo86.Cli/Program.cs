using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gizmo86.Core;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Catalog;
using Gizmo86.Core.Export;
using Gizmo86.Core.Fonts;
using Gizmo86.Core.Gameplay;
using Gizmo86.Core.GameRuntime;
using Gizmo86.Core.Images;
using Gizmo86.Core.Indexing;
using Gizmo86.Core.Models;
using Gizmo86.Core.Media;
using Gizmo86.Core.Packages;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

if (args is ["runtime", "find-health", var executablePath])
{
    try
    {
        using FileStream input = File.OpenRead(executablePath);
        var candidates = PcHealthCandidateFinder.Inspect(input);
        input.Position = 0;
        Console.WriteLine($"SHA-256 {Convert.ToHexString(SHA256.HashData(input))}");
        foreach (var c in candidates)
            Console.WriteLine($"Vtable RVA 0x{c.VtableRva:X8}  Get 0x{c.GetterRva:X8}  Set 0x{c.SetterRva:X8}  Max 0x{c.MaxGetterRva:X8}  Fields +0x{c.CurrentOffset:X}/+0x{c.MaximumOffset:X}");
        Console.WriteLine($"{candidates.Count} candidate(s). Static hints only. No live access was enabled.");
        return 0;
    }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or ArgumentException)
    {
        Console.Error.WriteLine(error.Message);
        return 2;
    }
}

if (args is ["arc", "checkout" or "replace" or "delta" or "compose" or "overlay" or "placements" or "move" or "portal" or "pack", ..]) return ArcEditCommand.Run(args);

if (args.Length == 5 && args[0].Equals("dataset", StringComparison.OrdinalIgnoreCase) &&
    args[1].Equals("export-first", StringComparison.OrdinalIgnoreCase) && args[3].Equals("--out", StringComparison.OrdinalIgnoreCase))
    return DatasetExportFirst(args[2], args[4], false);

if (args.Length == 5 && args[0].Equals("dataset", StringComparison.OrdinalIgnoreCase) &&
    args[1].Equals("export-sections", StringComparison.OrdinalIgnoreCase) && args[3].Equals("--out", StringComparison.OrdinalIgnoreCase))
    return DatasetExportFirst(args[2], args[4], true);

if (args.Length >= 2 && args[0].Equals("control", StringComparison.OrdinalIgnoreCase))
    return GizmoControlCommand.Run(args.Skip(1).ToArray());

if (args.Length >= 2 && args[0].Equals("memory", StringComparison.OrdinalIgnoreCase) &&
    args[1].Equals("watch", StringComparison.OrdinalIgnoreCase))
    return MemoryWatchCommand.Run(args.Skip(2).ToArray());

if (args.Length >= 2 && args[0].Equals("pe", StringComparison.OrdinalIgnoreCase) &&
    args[1].Equals("inspect", StringComparison.OrdinalIgnoreCase))
    return PeImageCommand.Run(args.Skip(2).ToArray());

if (args.Length >= 2 && args[0].Equals("inventory", StringComparison.OrdinalIgnoreCase))
    return InventoryCommand(args.Skip(1).ToArray());

if (args.Length == 5 && args[0].Equals("lookup", StringComparison.OrdinalIgnoreCase) &&
    args[1].Equals("build", StringComparison.OrdinalIgnoreCase) &&
    args[3].Equals("--out", StringComparison.OrdinalIgnoreCase))
    return AssetFunctionLookupCommand.Run(args[2], args[4]);

if ((args.Length == 4 || args.Length == 5) && args[0].Equals("lookup", StringComparison.OrdinalIgnoreCase) &&
    args[1].Equals("search", StringComparison.OrdinalIgnoreCase))
    return AssetFunctionLookupCommand.Search(args[2], args[3], args.Length == 5 ? args[4] : null);

if ((args.Length == 4 || args.Length == 5) && args[0].Equals("lookup", StringComparison.OrdinalIgnoreCase) &&
    args[1].Equals("export-text", StringComparison.OrdinalIgnoreCase))
    return AssetFunctionLookupCommand.ExportText(args[2], args[3], args.Length == 5 ? args[4] : null);

if (args.Length == 5 && args[0].Equals("stats", StringComparison.OrdinalIgnoreCase) &&
    args[1].Equals("export-events", StringComparison.OrdinalIgnoreCase) &&
    args[3].Equals("--out", StringComparison.OrdinalIgnoreCase))
    return ExportGameplayEvents(args[2], args[4]);

if (args.Length >= 3 && args[0].Equals("randomizer", StringComparison.OrdinalIgnoreCase) &&
    args[1].Equals("preview", StringComparison.OrdinalIgnoreCase))
    return RandomizerPreviewCommand(args.Skip(2).ToArray());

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

if (args.Length == 4 && string.Equals(args[0], "model", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "translations-all", StringComparison.OrdinalIgnoreCase))
    return ModelRigTranslationsAll(args[2], args[3]);
// Retarget a skinned model's joint references, optionally baking it into the target bind pose.
if (args.Length is >= 6 and <= 8 && string.Equals(args[0], "model", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "retarget", StringComparison.OrdinalIgnoreCase))
{
    string[] retargetOptions = args.Skip(6).ToArray();
    bool bakeBindPose = retargetOptions.Any(option => option.Equals("--bind-pose", StringComparison.OrdinalIgnoreCase));
    string[] unexpectedOptions = retargetOptions.Where(option => !option.Equals("--bind-pose", StringComparison.OrdinalIgnoreCase)).ToArray();
    if (unexpectedOptions.Length > 1)
    {
        Console.Error.WriteLine("model retarget accepts at most one mapping CSV and the optional --bind-pose flag.");
        return 2;
    }
    return ModelRigRetarget(args[2], args[3], args[4], args[5], unexpectedOptions.SingleOrDefault(), bakeBindPose);
}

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

if (args.Length == 5 && string.Equals(args[0], "font", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "inspect-game", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[3], "--out", StringComparison.OrdinalIgnoreCase))
    return FontInspectGame(args[2], args[4]);

if (args.Length == 5 && string.Equals(args[0], "font", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "extract-vfc-rasters", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[3], "--out", StringComparison.OrdinalIgnoreCase))
    return FontExtractVfcRasters(args[2], args[4]);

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

if (args.Length == 3 && string.Equals(args[0], "index", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "list", StringComparison.OrdinalIgnoreCase))
    return IndexList(args[2]);

if (args.Length == 5 && string.Equals(args[0], "index", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "verify", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[3], "--against", StringComparison.OrdinalIgnoreCase))
    return IndexVerify(args[2], args[4]);

if (args.Length == 3 && string.Equals(args[0], "package", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "inspect", StringComparison.OrdinalIgnoreCase))
    return PackageInspect(args[2]);

if (args.Length >= 2 && args.Length <= 3 && string.Equals(args[0], "classify", StringComparison.OrdinalIgnoreCase))
    return Classify(args[1], args.Length == 3 ? args[2] : null);

// Compares one platform's entry names against another's, and reports what a merged naming would
// change. The join is exact - it is on storedCrc, which is identical on all four platforms for
// every entry that exists on both - so "Differing" counts real disagreements rather than lookup
// misses. This is what lets a browse view label an entry with the best available name and say
// which platform it came from.
if (args.Length >= 4 && string.Equals(args[0], "names", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[2], "--against", StringComparison.OrdinalIgnoreCase))
    return CompareNames(args[1], args.Skip(3).ToArray());

// export all/one: `export <game-dir> --out <dir> [--category X] [--entry Y] [--formats ...] [--manifest] [--dry-run] [--search text]`
// Three arguments is the shortest legal call, not four: --out is optional while --dry-run is set,
// so `export <dir> --dry-run` must reach the handler rather than falling through to the usage block.
if (args.Length >= 3 && string.Equals(args[0], "export", StringComparison.OrdinalIgnoreCase))
    return ExportCommand(args);

// verify all: `verify <game-dir> --out <dir>`. Its own verb rather than a flag on `export`, because
// the two answer different questions: an export writes files, and a verify re-reads an export that
// already exists and compares it to the install. A flag on the export could only ever compare a
// run against itself, which is the one comparison that cannot fail.
if (args.Length == 4 && string.Equals(args[0], "verify", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[2], "--out", StringComparison.OrdinalIgnoreCase))
    return VerifyPreservation(args[1], args[3]);

Console.Error.WriteLine("Usage:");
Console.Error.WriteLine("  gizmo86 runtime find-health <image.exe>");
Console.Error.WriteLine("  gizmo86 memory watch [--exe <Pitfall.exe>] [--wait] [--table <file.CT>] [--out <session-root>] [--interval-ms <n>] [--show-noisy]");
Console.Error.WriteLine("  gizmo86 pe inspect <image.exe> [--va <hex-address> | --rva <hex-address> | --file-offset <hex-offset>]");
Console.Error.WriteLine("  gizmo86 scan <PC game folder>");
Console.Error.WriteLine("  gizmo86 arc list <archive>");
Console.Error.WriteLine("  gizmo86 arc verify <archive> --against <loose-dir>");
Console.Error.WriteLine(ArcEditCommand.Usage);
Console.Error.WriteLine("  gizmo86 arc rebuild <archive> [--block-size <n>]");
Console.Error.WriteLine("  gizmo86 arc extract <archive> --out <dir>");
Console.Error.WriteLine("  gizmo86 arc extract <archive> --entry <name> --out <dir>");
Console.Error.WriteLine("  gizmo86 model retarget <model> <source-rig> <target-rig> <out-model> [<map.csv>] [--bind-pose]");
Console.Error.WriteLine("  gizmo86 model translations-all <characte.arc> <out.csv>");
Console.Error.WriteLine("  gizmo86 texture info <file>");
Console.Error.WriteLine("  gizmo86 dataset export-sections <extracted-pc-bundle> --out <new-directory>");
Console.Error.WriteLine("  gizmo86 dataset export-first <extracted-pc-bundle> --out <new-directory>");
Console.Error.WriteLine("  gizmo86 font inspect-game <game-font-resource> --out <new.json>");
Console.Error.WriteLine("  gizmo86 font extract-vfc-rasters <Pitfall-Regular.vfc> --out <new-directory>");
Console.Error.WriteLine("  gizmo86 texture decode <file> <out.rgba> [<out.ppm>]");
Console.Error.WriteLine("  gizmo86 texture export <file> <out.png>");
Console.Error.WriteLine("  gizmo86 texture encode <in.rgba> <out.txfl> --name <n> --width <w> --height <h> [--no-alpha]");
Console.Error.WriteLine("  gizmo86 classify <file-or-directory> [kind]");
Console.Error.WriteLine("  gizmo86 names <data-dir> --against <data-dir> [<data-dir> ...]");
Console.Error.WriteLine("  gizmo86 index list <index.ind>");
Console.Error.WriteLine("  gizmo86 index verify <index.ind> --against <data-dir>");
Console.Error.WriteLine("  gizmo86 package build <out.TNT> --game <dir> --recipe <path>");
Console.Error.WriteLine("  gizmo86 package inspect <file.TNT>");
Console.Error.WriteLine("  gizmo86 export <game-dir> --out <dir> [--category <X>] [--entry <Y>] [--formats raw,png,dds,jpeg,wav,json,txt,jbsp,fbx] [--fbx-animations] [--fbx-native-bone-axes] [--manifest] [--dry-run] [--search <text>]");
Console.Error.WriteLine("  gizmo86 verify <game-dir> --out <dir>");
Console.Error.WriteLine("  gizmo86 inventory <install> [--search text | --inspect exact-id | --out new-directory | --verify existing-export | --json output.json]");
Console.Error.WriteLine("  gizmo86 lookup build <game-data-dir> --out <asset-function-lookup.json>");
Console.Error.WriteLine("  gizmo86 lookup search <asset-function-lookup.json> <query> [scripts|shaders|models|textures|animations|audio|sound-cues|rigs]");
Console.Error.WriteLine("  gizmo86 lookup export-text <asset-function-lookup.json> <out.txt> [scripts|shaders|all]");
Console.Error.WriteLine("  gizmo86 stats export-events <GameplayEvents-directory> --out <new-file.csv>");
Console.Error.WriteLine("  gizmo86 randomizer preview <pc-randomizer-world-model.json> [seed] [--mode vanilla|modded] [--items grant|no-items] [--out new-preview.json]");
return 2;

int RandomizerPreviewCommand(string[] commandArgs)
{
    string worldModelPath = commandArgs[0];
    string? requestedSeed = null;
    string? outputPath = null;
    RandomizerGameMode gameMode = RandomizerRulesetProfile.VanillaWithItems.GameMode;
    RandomizerItemPolicy itemPolicy = RandomizerRulesetProfile.VanillaWithItems.ItemPolicy;

    for (int index = 1; index < commandArgs.Length; index++)
    {
        string option = commandArgs[index];
        if (option.Equals("--mode", StringComparison.OrdinalIgnoreCase))
        {
            if (++index >= commandArgs.Length || !RandomizerRulesetProfile.TryParseGameMode(commandArgs[index], out gameMode))
            {
                Console.Error.WriteLine("--mode must be followed by 'vanilla' or 'modded'.");
                return 2;
            }
        }
        else if (option.Equals("--items", StringComparison.OrdinalIgnoreCase))
        {
            if (++index >= commandArgs.Length || !RandomizerRulesetProfile.TryParseItemPolicy(commandArgs[index], out itemPolicy))
            {
                Console.Error.WriteLine("--items must be followed by 'grant' or 'no-items'.");
                return 2;
            }
        }
        else if (option.Equals("--out", StringComparison.OrdinalIgnoreCase))
        {
            if (++index >= commandArgs.Length || string.IsNullOrWhiteSpace(commandArgs[index]))
            {
                Console.Error.WriteLine("--out must be followed by a new JSON file path.");
                return 2;
            }
            if (outputPath is not null)
            {
                Console.Error.WriteLine("Only one --out file may be supplied.");
                return 2;
            }
            outputPath = commandArgs[index];
        }
        else if (option.StartsWith("-", StringComparison.Ordinal))
        {
            Console.Error.WriteLine($"Unknown randomizer preview option '{option}'.");
            return 2;
        }
        else if (requestedSeed is null)
        {
            requestedSeed = option;
        }
        else
        {
            Console.Error.WriteLine("Only one seed may be supplied.");
            return 2;
        }
    }

    return RandomizerPreview(worldModelPath, requestedSeed, outputPath,
        new RandomizerRulesetProfile(gameMode, itemPolicy));
}

int RandomizerPreview(string worldModelPath, string? requestedSeed, string? outputPath,
    RandomizerRulesetProfile profile)
{
    try
    {
        byte[] sourceBytes = File.ReadAllBytes(worldModelPath);
        Gizmo86.Core.Gameplay.RandomizerPreviewReport report =
            Gizmo86.Core.Gameplay.RandomizerPreviewBuilder.Build(sourceBytes, requestedSeed, profile);
        string reportJson = Gizmo86.Core.Gameplay.RandomizerPreviewBuilder.Serialize(report);
        if (outputPath is not null)
        {
            string outputFullPath = Path.GetFullPath(outputPath);
            if (string.Equals(outputFullPath, Path.GetFullPath(worldModelPath), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The preview output file cannot replace the source world model.", nameof(outputPath));

            string? outputDirectory = Path.GetDirectoryName(outputFullPath);
            if (!string.IsNullOrEmpty(outputDirectory)) Directory.CreateDirectory(outputDirectory);
            using var output = new FileStream(outputFullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            byte[] reportBytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                .GetBytes(reportJson + Environment.NewLine);
            output.Write(reportBytes);
        }

        Console.WriteLine(reportJson);
        return 0;
    }
    catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or
                                  JsonException or InvalidDataException or InvalidOperationException or KeyNotFoundException)
    {
        Console.Error.WriteLine(error.Message);
        return 1;
    }
}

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

int ExportGameplayEvents(string runDirectory, string outputPath)
{
    string input;
    string output;
    try
    {
        input = Path.GetFullPath(runDirectory);
        output = Path.GetFullPath(outputPath);
    }
    catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or
                                  System.Security.SecurityException or NotSupportedException)
    {
        Console.Error.WriteLine($"Invalid gameplay-event export path: {error.Message}");
        return 1;
    }

    if (!Directory.Exists(input))
    {
        Console.Error.WriteLine($"Gameplay-event run directory does not exist: {input}");
        return 1;
    }

    string[] files;
    try
    {
        files = Directory.GetFiles(input, "run-*.json", SearchOption.TopDirectoryOnly)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
    }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                                  System.Security.SecurityException or ArgumentException)
    {
        Console.Error.WriteLine($"Could not list gameplay-event runs: {error.Message}");
        return 1;
    }

    if (files.Length == 0)
    {
        Console.Error.WriteLine("No run-*.json gameplay-event files were found; no CSV was written.");
        return 1;
    }

    var runs = new List<GameplayEventRun>(files.Length);
    bool invalidRun = false;
    foreach (string file in files)
    {
        try
        {
            runs.Add(GameplayEventRunStore.Load(file));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                                      System.Security.SecurityException or ArgumentException or
                                      InvalidDataException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine($"Invalid gameplay-event run '{Path.GetFileName(file)}': {error.Message}");
            invalidRun = true;
        }
    }

    if (invalidRun)
    {
        Console.Error.WriteLine("Export stopped because at least one run file could not be read. No CSV was written.");
        return 1;
    }

    if (files.Any(file => string.Equals(Path.GetFullPath(file), output, StringComparison.OrdinalIgnoreCase)))
    {
        Console.Error.WriteLine("The CSV output path must not replace a gameplay-event run file.");
        return 1;
    }

    string? outputDirectory = Path.GetDirectoryName(output);
    if (string.IsNullOrEmpty(outputDirectory) || !Directory.Exists(outputDirectory))
    {
        Console.Error.WriteLine("The CSV output directory must already exist.");
        return 1;
    }

    byte[] bytes = Encoding.UTF8.GetBytes(GameplayEventCsvExporter.Build(runs));
    bool outputCreated = false;
    try
    {
        using (var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                   bufferSize: 64 * 1024, FileOptions.WriteThrough))
        {
            outputCreated = true;
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }

        int observationCount = runs.Sum(run => run.Ledger.SnapshotObservations().Count);
        Console.WriteLine($"Exported {observationCount} observation(s) from {runs.Count} run(s) to {output}.");
        return 0;
    }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                                  System.Security.SecurityException or ArgumentException)
    {
        if (outputCreated)
        {
            try { File.Delete(output); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        Console.Error.WriteLine($"Gameplay-event CSV export failed: {error.Message}");
        return 1;
    }
}

int List(string archivePath)
{
    try
    {
        string fileName = Path.GetFileName(archivePath);
        if (AssetCategory.ForStandaloneImageFileName(fileName) is not null)
        {
            StandaloneDecodedImage image = StandaloneImageDecoder.ReadFile(archivePath);
            Console.Error.WriteLine($"{fileName}: this is a standalone {image.Format} image ({image.Width} × {image.Height}), not an ARC archive. Browse it in Files > Assets or export with --category Images.");
            return 2;
        }

        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read(Path.GetFileName(archivePath));

        Console.WriteLine($"{archive.SourceName}: {archive.Entries.Count} entries, {archive.Length} bytes, table at {archive.Header.TableOffset}");
        foreach (var entry in archive.Entries)
            Console.WriteLine($"  {entry.Offset,12}  {entry.Size,12}  {Quoted(entry.Name)}");

        return 0;
    }
    catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or InvalidDataException or UnauthorizedAccessException)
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

int ModelRigTranslationsAll(string characterArchivePath, string outputPath)
{
    var candidates = new (string Label, string Model, string Notes, bool Include)[]
    {
        ("Pitfall Harry", "harrymodel", "Reference player rig.", true),
        ("Harry Snow Gear", "harrymodel_snowgear", "Known alias to Harry player rig.", true),
        ("Nicole Player", "nichole_as_harry", "Exact Harry-order player rig.", true),
        ("Native Athlete / NativePlayer", "nativeathletemodel", "Exact Harry-order player rig; NativePlayer bundle resolves to this appearance.", true),
        ("Native", "Native", "User-listed candidate; profile is generated only if a matching character rig exists.", true),
        ("Harry Original", "harrymodel_original", "Exact 76-bone player rig.", true),
        ("Harry Super", "harrymodel_super", "Exact 76-bone player rig; separate visibility issue is not addressed here.", true),
        ("Nicole Stage 1", "nichole", "Named Nicole rig.", true),
        ("Nicole Stage 2", "nichole_stage2", "Named Nicole rig.", true),
        ("Nicole Stage 3", "nichole_stage3", "Inferred shared Nichole rig; no dedicated character rig entry.", true),
        ("Nicole Stage 4", "nichole_stage4", "No PC model entry was found.", false),
        ("Nicole Stage 5", "nicole_stage5", "Inferred shared Nichole rig; no dedicated character rig entry.", true),
        ("Nicole Stage 6", "nichole_stage6", "Inferred shared Nichole rig; no dedicated character rig entry.", true),
        ("Nicole Snow Gear", "nichole_snowgear", "Known alias to Nichole rig.", true),
        ("Nicole Chute", "nicholewchutemodel", "Full-quality model and named rig association from U12 inventory.", true),
        ("StClaire", "stClair", "Named humanoid rig.", true),
        ("Micah", "micay", "Named humanoid rig; intended Nicole player path.", true),
        ("Leech", "leechmodel", "Named humanoid rig.", true),
        ("Mole", "themole", "Named humanoid rig.", true),
        ("Native Chief", "chief", "Bip02 aliases normalize to Harry naming.", true),
        ("Pusca", "pusca", "Named humanoid rig.", true),
        ("Renegade Native", "renegadenative", "Named humanoid rig.", true),
        ("Generic Native", "genericnative", "Known alias to native_gen.", true),
        ("Native Villager", "NativeVillager", "User-listed test name; association with genericnative is not confirmed.", true),
        ("Explorer 1", "ExplorerModel", "Named humanoid rig.", true),
        ("Explorer 2", "explorermodel_type2", "Known Explorer 2 rig alias.", true),
        ("Explorer 3", "explorermodel_type3", "Known Explorer 3 rig alias.", true),
        ("Henchman", "henchmanmodel", "Named humanoid rig.", true),
        ("Shaman", "ShamanModel", "Named humanoid rig.", true),
        ("Spinja", "spinjamodel", "Named humanoid rig; seated-leg pose issue is separate.", true),
        ("Bush Ninja", "bushninja", "Named humanoid rig.", true),
        ("Bush Native", "BushNative", "User-listed candidate; profile is generated only if a matching character rig exists.", true),
        ("Renegade Bush Ninja", "renegadebushninja", "Named humanoid rig.", true),
        ("Bittenbinder", "bernardmodel", "Named humanoid rig.", true),
        ("Graham / Pilot", "Pilot", "Named humanoid rig; thigh parent differs from Harry.", true),
        ("SnowBowler", "snbowlermodel", "Rig exists, but no matching full-quality model was confirmed.", true),
        ("Supai", "Supai", "Different Point_* rig naming; no safe Harry match is inferred.", false),
        ("Quickclaw", "quickclaw", "Quadruped; excluded from humanoid translation.", false),
        ("Kevin McCallister - Dead", "mcallister_dead", "Static dead-body model has no rigged skin references.", false)
    };

    try
    {
        using var archiveStream = File.OpenRead(characterArchivePath);
        var archiveReader = new ArcArchiveReader(archiveStream);
        ArcArchive archive = archiveReader.Read(characterArchivePath);
        var rigs = new List<CharacterRig>();
        foreach (ArcEntry entry in archive.Entries)
        {
            try
            {
                using Stream entryStream = archiveReader.OpenEntry(entry);
                using var bytes = new MemoryStream();
                entryStream.CopyTo(bytes);
                rigs.Add(CharacterRigReader.Read(bytes.ToArray()));
            }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException or OverflowException)
            {
                // The character archive also contains entries that are not rig records.
            }
        }

        CharacterRigAssociation? harryAssociation = CharacterRigAssociationResolver.Resolve("harrymodel", rigs);
        if (harryAssociation is null)
            throw new InvalidDataException("The archive has no uniquely associated Harry player rig.");
        CharacterRig harry = harryAssociation.Rig;
        var profileRows = new List<string>();
        var summaryRows = new List<string>();
        var nicolePlayerRows = new List<string>();
        var nicolePlayerSummaryRows = new List<string>();
        int builtProfiles = 0;
        int boneRows = 0;
        CharacterRig? nicolePlayerRig = CharacterRigAssociationResolver.Resolve("nichole_as_harry", rigs)?.Rig;

        foreach ((string label, string model, string notes, bool include) in candidates)
        {
            CharacterRigAssociation? association = CharacterRigAssociationResolver.Resolve(model, rigs);
            if (!include)
            {
                string exclusionStatus = model switch
                {
                    "nichole_stage4" => "missing model entry",
                    "Supai" => "no safe Harry map",
                    "quickclaw" => "excluded quadruped",
                    "mcallister_dead" => "excluded static mesh",
                    _ => "excluded"
                };
                WriteSummary(label, model, exclusionStatus, "", association?.Rig.Name ?? "", notes, null);
                WriteProfileStatus(label, model, exclusionStatus, association?.Kind.ToString() ?? "", association?.Rig.Name ?? "", notes);
                continue;
            }
            if (association is null)
            {
                WriteSummary(label, model, "no rig association", "", "", notes, null);
                WriteProfileStatus(label, model, "no rig association", "", "", notes);
                continue;
            }

            BoneTranslationProfile profile = BoneTranslationProfileBuilder.Build(harry, association.Rig);
            builtProfiles++;
            string profileStatus = model == "snbowlermodel"
                ? "rig profile - full-quality model unconfirmed"
                : association.Kind == CharacterRigAssociationKind.InferredAlias ? "candidate - inferred rig" : "candidate";
            WriteSummary(label, model, profileStatus, association.Kind.ToString(), association.Rig.Name, notes, profile);
            foreach (BoneTranslationEntry bone in profile.Bones)
            {
                boneRows++;
                profileRows.Add(string.Join(',', new[]
                {
                    Field(label), Field(model), Field("candidate profile - not applied"), Field(association.Kind.ToString()),
                    Field(harry.Name), Field(association.Rig.Name), bone.SourceIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Field(bone.SourceName), bone.TargetIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), Field(bone.TargetName),
                    Field(bone.MappingReason), Bool(bone.DirectNameMatch), Bool(bone.ParentCompatible), Bool(bone.IsAttachmentBone),
                    Number(bone.SourceLocalPosition.X), Number(bone.SourceLocalPosition.Y), Number(bone.SourceLocalPosition.Z),
                    Number(bone.TargetLocalPosition.X), Number(bone.TargetLocalPosition.Y), Number(bone.TargetLocalPosition.Z),
                    NullableVector(bone.LocalTranslationDeltaCandidate),
                    Number(bone.SourceRootRelativePosition.X), Number(bone.SourceRootRelativePosition.Y), Number(bone.SourceRootRelativePosition.Z),
                    Number(bone.TargetRootRelativePosition.X), Number(bone.TargetRootRelativePosition.Y), Number(bone.TargetRootRelativePosition.Z),
                    NullableVector(bone.RootRelativePositionDifference), Field(notes)
                }));
            }

            if (nicolePlayerRig is not null && IsNicoleAppearance(model))
            {
                BoneTranslationProfile nicoleProfile = BoneTranslationProfileBuilder.Build(association.Rig, nicolePlayerRig);
                nicolePlayerSummaryRows.Add(string.Join(',', new[]
                {
                    Field(label), Field(model), Field(association.Rig.Name), Field(nicolePlayerRig.Name),
                    nicoleProfile.SourceBoneCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    nicoleProfile.TargetBoneCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    nicoleProfile.DirectMatchCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    nicoleProfile.ParentCompatibleDirectMatchCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    nicoleProfile.ParentFallbackCount.ToString(System.Globalization.CultureInfo.InvariantCulture), Field(notes)
                }));
                foreach (BoneTranslationEntry bone in nicoleProfile.Bones)
                {
                    nicolePlayerRows.Add(string.Join(',', new[]
                    {
                        Field(label), Field(model), Field(association.Rig.Name), Field(nicolePlayerRig.Name),
                        bone.SourceIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), Field(bone.SourceName),
                        bone.TargetIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), Field(bone.TargetName),
                        Field(bone.MappingReason), Bool(bone.DirectNameMatch), Bool(bone.ParentCompatible),
                        Number(bone.SourceLocalPosition.X), Number(bone.SourceLocalPosition.Y), Number(bone.SourceLocalPosition.Z),
                        Number(bone.TargetLocalPosition.X), Number(bone.TargetLocalPosition.Y), Number(bone.TargetLocalPosition.Z),
                        NullableVector(bone.LocalTranslationDeltaCandidate), Field(notes)
                    }));
                }
            }
        }

        string fullOutput = Path.GetFullPath(outputPath);
        string? directory = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        using (var writer = new StreamWriter(fullOutput, false, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
        {
            writer.WriteLine("candidate,model_entry,profile_status,association_kind,source_rig,target_rig,source_index,source_bone,target_index,target_bone,mapping_reason,direct_name_match,parent_compatible,attachment_bone,source_local_x,source_local_y,source_local_z,target_local_x,target_local_y,target_local_z,local_translation_delta_x_y_z,source_root_relative_x,source_root_relative_y,source_root_relative_z,target_root_relative_x,target_root_relative_y,target_root_relative_z,root_relative_position_difference_x_y_z,notes");
            foreach (string row in profileRows) writer.WriteLine(row);
        }

        string summaryPath = fullOutput + ".summary.csv";
        using (var writer = new StreamWriter(summaryPath, false, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
        {
            writer.WriteLine("candidate,model_entry,profile_status,association_kind,source_rig,target_rig,target_bones,direct_matches,parent_compatible_direct_matches,parent_fallbacks,notes");
            foreach (string row in summaryRows) writer.WriteLine(row);
        }

        string nicolePath = fullOutput + ".nicole-player.csv";
        using (var writer = new StreamWriter(nicolePath, false, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
        {
            writer.WriteLine("candidate,model_entry,source_rig,target_rig,source_index,source_bone,target_index,target_bone,mapping_reason,direct_name_match,parent_compatible,source_local_x,source_local_y,source_local_z,target_local_x,target_local_y,target_local_z,local_translation_delta_x_y_z,notes");
            foreach (string row in nicolePlayerRows) writer.WriteLine(row);
        }

        string nicoleSummaryPath = nicolePath + ".summary.csv";
        using (var writer = new StreamWriter(nicoleSummaryPath, false, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
        {
            writer.WriteLine("candidate,model_entry,source_rig,target_rig,source_bones,target_bones,direct_matches,parent_compatible_direct_matches,parent_fallbacks,notes");
            foreach (string row in nicolePlayerSummaryRows) writer.WriteLine(row);
        }

        Console.WriteLine($"Harry rig: {harry.Name} ({harry.Bones.Count} bones); parsed {rigs.Count} character rigs from {Path.GetFileName(characterArchivePath)}.");
        Console.WriteLine($"Translations: {boneRows} bone rows across {builtProfiles} rig profiles; exclusions and missing assets are also recorded -> {fullOutput}");
        Console.WriteLine($"Coverage and exclusions -> {summaryPath}");
        Console.WriteLine($"Nicole source-rig -> Nicole Player skin-binding profiles -> {nicolePath}");
        return 0;

        void WriteSummary(string label, string model, string status, string associationKind, string targetRig, string notes, BoneTranslationProfile? profile)
        {
            summaryRows.Add(string.Join(',', new[]
            {
                Field(label), Field(model), Field(status), Field(associationKind), Field(harry.Name), Field(targetRig),
                profile?.TargetBoneCount.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
                profile?.DirectMatchCount.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
                profile?.ParentCompatibleDirectMatchCount.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
                profile?.ParentFallbackCount.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
                Field(notes)
            }));
        }

        void WriteProfileStatus(string label, string model, string status, string associationKind, string targetRig, string notes)
        {
            profileRows.Add(string.Join(',', new[]
            {
                Field(label), Field(model), Field(status), Field(associationKind), Field(harry.Name), Field(targetRig),
                "", "", "", "", Field(""), "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", Field(notes)
            }));
        }
    }
    catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or InvalidDataException or OverflowException)
    {
        Console.Error.WriteLine($"Bone translation export failed: {error.Message}");
        return 1;
    }

    static string Field(string value) => $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    static bool IsNicoleAppearance(string model) => model is
        "nichole" or "nichole_stage2" or "nichole_stage3" or "nicole_stage5" or "nichole_stage6" or "nichole_snowgear";
    static string Bool(bool value) => value ? "true" : "false";
    static string Number(float value) => value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    static string NullableVector(System.Numerics.Vector3? value) => value is System.Numerics.Vector3 vector
        ? string.Join(';', Number(vector.X), Number(vector.Y), Number(vector.Z))
        : "";
}
int ModelRigRetarget(string modelPath, string sourceRigPath, string targetRigPath, string outputPath,
    string? mapCsvPath, bool bakeBindPose)
{
    try
    {
        byte[] model = File.ReadAllBytes(modelPath);
        CharacterRig sourceRig = CharacterRigReader.Read(File.ReadAllBytes(sourceRigPath));
        CharacterRig targetRig = CharacterRigReader.Read(File.ReadAllBytes(targetRigPath));
        IReadOnlyDictionary<int, int>? overrides = mapCsvPath is null ? null : ReadRigMapCsv(mapCsvPath);
        ModelRigRetargetResult result = ModelRigRetargeter.Retarget(model, sourceRig, targetRig, overrides, bakeBindPose);

        string fullOutput = Path.GetFullPath(outputPath);
        string? directory = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllBytes(fullOutput, result.Bytes);
        string mapPath = fullOutput + ".map.csv";
        using (var writer = new StreamWriter(mapPath, false, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
        {
            writer.WriteLine("source_index,source_joint,target_index,target_joint,mapping");
            foreach (BoneIndexMapping mapping in result.BoneMappings)
                writer.WriteLine($"{mapping.SourceIndex},{Csv(mapping.SourceName)},{mapping.TargetIndex},{Csv(mapping.TargetName)},{Csv(mapping.Reason)}");
        }

        Console.WriteLine($"{result.ModelName}: rig {sourceRig.Name} ({sourceRig.Bones.Count} joints) -> {targetRig.Name} ({targetRig.Bones.Count} joints)");
        Console.WriteLine($"Joint references: {result.ChangedReferenceCount} changed of {result.ReferenceCount}; map: {mapPath}");
        if (bakeBindPose)
            Console.WriteLine($"Bind-pose vertices baked: {result.BindPoseVerticesBaked}; packed normals rotated: {result.BindPoseNormalsBaked}; unskinned vertices preserved: {result.UnskinnedVerticesPreserved}.");
        return 0;
    }
    catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or InvalidDataException or OverflowException)
    {
        Console.Error.WriteLine($"Model rig retarget failed: {error.Message}");
        return 1;
    }

    static IReadOnlyDictionary<int, int> ReadRigMapCsv(string path)
    {
        var mappings = new Dictionary<int, int>();
        using IEnumerator<string> lines = File.ReadLines(path).GetEnumerator();
        if (!lines.MoveNext()) throw new InvalidDataException("Rig map CSV is empty.");
        string[] header = lines.Current.Split(',');
        int sourceColumn = Array.IndexOf(header, "source_index");
        int targetColumn = Array.IndexOf(header, "target_index");
        if (sourceColumn < 0 || targetColumn < 0) throw new InvalidDataException("Rig map CSV needs source_index and target_index columns.");
        while (lines.MoveNext())
        {
            string line = lines.Current;
            if (string.IsNullOrWhiteSpace(line)) continue;
            string[] fields = line.Split(',');
            if (fields.Length <= Math.Max(sourceColumn, targetColumn) || !int.TryParse(fields[sourceColumn], out int source) || !int.TryParse(fields[targetColumn], out int target))
                throw new InvalidDataException($"Invalid rig map CSV row: {line}");
            if (!mappings.TryAdd(source, target)) throw new InvalidDataException($"Duplicate source bone {source} in rig map CSV.");
        }
        return mappings;
    }

    static string Csv(string value) => $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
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

int DatasetExportFirst(string sourcePath, string outputDirectory, bool allSupported)
{
    try
    {
        string source = Path.GetFullPath(sourcePath), target = Path.GetFullPath(outputDirectory);
        if (File.Exists(target) || Directory.Exists(target))
            throw new IOException("Output path already exists; choose a new directory.");
        byte[] data = File.ReadAllBytes(source);
        var sections = PcDatasetFirstSectionReader.ReadSupportedSections(data);
        if (sections.Count == 0)
            throw new InvalidDataException("Unsupported or incomplete PC first section; original bundle is untouched.");
        Directory.CreateDirectory(target);
        var entries = new List<object>();
        int sectionLimit = allSupported ? sections.Count : 1;
        for (int n = 0; n < sectionLimit; n++)
        {
            var section = sections[n];
            for (int i = 0; i < section.Items.Count; i++)
            {
                var item = section.Items[i];
                string name = $"{n:D2}-{section.SectionName}-{i:D5}-{item.Key:X8}.bin";
                using var output = new FileStream(Path.Combine(target, name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                output.Write(data.AsSpan(item.PayloadOffset, item.PayloadLength));
                string? waveFile = null;
                string? pngFile = null;
                string? conversionError = null;
                if (section.SectionName == "Textures")
                {
                    try
                    {
                        var texture = TxflCodec.Decode(data.AsSpan(item.PayloadOffset, item.PayloadLength));
                        byte[] png = PngWriter.Encode(texture.Header.Width, texture.Header.Height, texture.Rgba32);
                        pngFile = Path.ChangeExtension(name, ".png");
                        using var pngOutput = new FileStream(Path.Combine(target, pngFile), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        pngOutput.Write(png);
                    }
                    catch (Exception error) when (error is TxflException or InvalidDataException or ArgumentException)
                    { conversionError = error.Message; }
                }
                if (section.SectionName == "Samples" && item.HeaderWord <= (uint)item.PayloadLength)
                {
                    try
                    {
                        int prefix = (int)item.HeaderWord;
                        byte[] wave = Gizmo86.Core.Audio.PcSampleWave.Wrap(data.AsSpan(item.PayloadOffset + prefix, item.PayloadLength - prefix));
                        waveFile = Path.ChangeExtension(name, ".wav");
                        using var wavOutput = new FileStream(Path.Combine(target, waveFile), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        wavOutput.Write(wave);
                    }
                    catch (InvalidDataException error) { conversionError = error.Message; }
                }
                entries.Add(new { file = name, section = section.SectionName, item.Key, item.HeaderWord, item.PayloadOffset, item.PayloadLength,
                    sha256 = Convert.ToHexString(SHA256.HashData(data.AsSpan(item.PayloadOffset, item.PayloadLength))), waveFile, pngFile, conversionError });
            }
        }
        int nextOffset = sections[sectionLimit - 1].NextOffset;
        var manifest = new { schema = 2, sourceSha256 = Convert.ToHexString(SHA256.HashData(data)), sections[0].BundleName,
            declaredSections = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(9)), exportedSections = sectionLimit, nextOffset,
            limitation = "Consecutive supported sections only; stops at first unsupported or invalid section. Original payloads are raw; validated samples may also have Xbox IMA ADPCM WAV wrappers.", items = entries };
        File.WriteAllText(Path.Combine(target, "manifest.json"), JsonSerializer.Serialize(manifest,
            new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }), new UTF8Encoding(false));
        Console.WriteLine($"Exported {entries.Count} raw entries from {sectionLimit} section(s) to {target}; see manifest for remaining sections.");
        return 0;
    }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
    {
        Console.Error.WriteLine($"Dataset export failed: {error.Message}");
        return 1;
    }
}

int FontInspectGame(string sourcePath, string destinationPath)
{
    try
    {
        string source = Path.GetFullPath(sourcePath), destination = Path.GetFullPath(destinationPath);
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase) || File.Exists(destination) || Directory.Exists(destination))
        {
            Console.Error.WriteLine("Choose a new output file; existing files were not changed.");
            return 2;
        }
        var info = new FileInfo(source);
        if (info.Length is not (8563 or 10000))
        {
            Console.Error.WriteLine("Unsupported measured PC game font profile.");
            return 1;
        }
        if (!PcGameFontMetadataReader.TryRead(File.ReadAllBytes(source), out var font, out string error))
        {
            Console.Error.WriteLine(error);
            return 1;
        }
        string json = JsonSerializer.Serialize(font, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        using var file = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new StreamWriter(file, new UTF8Encoding(false));
        writer.Write(json);
        Console.WriteLine($"Exported {font!.Glyphs.Count} character records and {font.PairAdjustments.Count} pair adjustments to {destination}");
        return 0;
    }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
    {
        Console.Error.WriteLine($"Font inspection failed: {error.Message}");
        return 1;
    }
}

int FontExtractVfcRasters(string sourcePath, string outDirectory)
{
    string? stagingDirectory = null;
    try
    {
        byte[] source = File.ReadAllBytes(sourcePath);
        if (!PitfallVfcGlyphRasterReader.TryRead(source, out var glyphSet, out string error) || glyphSet is null)
        {
            Console.Error.WriteLine($"{Path.GetFileName(sourcePath)}: {error}");
            return 1;
        }

        string destination = Path.GetFullPath(outDirectory);
        if (Directory.Exists(destination) || File.Exists(destination))
        {
            Console.Error.WriteLine($"Output already exists: {destination}. Choose a new directory; existing files were not changed.");
            return 2;
        }

        string parent = Path.GetDirectoryName(destination) ?? throw new ArgumentException("Output directory needs a parent path.");
        Directory.CreateDirectory(parent);
        stagingDirectory = Path.Combine(parent, $".{Path.GetFileName(destination)}.gizmo-tmp-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stagingDirectory);

        var manifestGlyphs = new List<object>(glyphSet.Glyphs.Count);
        var galleryCards = new System.Text.StringBuilder();
        int unicodeSuggestionCount = 0;
        foreach (var glyph in glyphSet.Glyphs)
        {
            string? imageFile = null;
            if (glyph.PngBytes is not null)
            {
                imageFile = $"{glyph.Index:D3}-{SafeGlyphFileName(glyph.Name)}.png";
                File.WriteAllBytes(Path.Combine(stagingDirectory, imageFile), glyph.PngBytes);
            }
            int? unicodeScalar = PitfallVfcGlyphUnicodeMapper.TryMap(glyph.Name, out int mappedScalar)
                ? mappedScalar
                : null;
            if (unicodeScalar.HasValue) unicodeSuggestionCount++;
            string? unicodeCodePoint = unicodeScalar is int scalar ? $"U+{scalar:X4}" : null;
            string? unicodeCharacter = unicodeScalar is int characterScalar
                ? char.ConvertFromUtf32(characterScalar)
                : null;
            manifestGlyphs.Add(new
            {
                glyph.Index,
                glyph.Name,
                unicodeCodePoint,
                unicodeCharacter,
                unicodeMappingSource = unicodeScalar.HasValue
                    ? "Adobe Glyph List For New Fonts (AGLFN), exact glyph-name match"
                    : null,
                imageFile,
                glyph.Width,
                glyph.Height,
                hasEmbeddedRaster = glyph.PngBytes is not null
            });

            string encodedName = System.Net.WebUtility.HtmlEncode(glyph.Name);
            string imageMarkup = imageFile is null
                ? "<div class=\"missing\">No embedded raster</div>"
                : $"<img src=\"{System.Net.WebUtility.HtmlEncode(imageFile)}\" alt=\"{encodedName}\" loading=\"lazy\">";
            string unicodeMarkup = unicodeCodePoint is null
                ? "<small class=\"unmapped\">No AGLFN suggestion</small>"
                : $"<small>{unicodeCodePoint} · {System.Net.WebUtility.HtmlEncode(unicodeCharacter)}</small>";
            galleryCards.AppendLine($"<figure>{imageMarkup}<figcaption><strong>{encodedName}</strong>{unicodeMarkup}</figcaption></figure>");
        }

        string sourceHash = Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant();
        var manifest = new
        {
            profile = glyphSet.Profile,
            sourceFile = Path.GetFileName(sourcePath),
            sourceSha256 = sourceHash,
            glyphCount = glyphSet.Glyphs.Count,
            rasterCount = glyphSet.ImageCount,
            limitations = new[]
            {
                "Unicode code points are AGLFN suggestions based on exact glyph-name matches; they are not decoded from the VFC character map.",
                "This does not decode vector outlines, advance widths, bearings, baseline, or kerning.",
                "This reader supports the measured Pitfall-Regular layout only and is not a general FontLab VFC reader."
            },
            glyphs = manifestGlyphs
        };
        File.WriteAllText(Path.Combine(stagingDirectory, "manifest.json"),
            JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        string galleryHtml = """
            <!doctype html>
            <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <title>Pitfall VFC glyph raster preview</title>
            <style>
            :root{color-scheme:dark;font:15px/1.45 system-ui,sans-serif;background:#171918;color:#eee}
            body{margin:0;padding:24px}h1{font-size:1.5rem;margin:0 0 6px}p{max-width:72rem;color:#b8c0b8;margin:0 0 18px}
            .grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(126px,1fr));gap:10px}
            figure{margin:0;min-height:150px;padding:10px;border:1px solid #444c44;border-radius:6px;background:#222622;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:8px}
            img{max-width:100%;max-height:104px;object-fit:contain;image-rendering:auto}.missing{height:104px;display:grid;place-items:center;color:#c5b47a;font-size:.8rem}
            figcaption{width:100%;text-align:center;display:grid;gap:2px}small{color:#a6c98a}.unmapped{color:#a3aaa3}
            </style></head><body><h1>Pitfall VFC glyph raster preview</h1>
            <p>Unicode labels are suggestions from exact Adobe Glyph List For New Fonts (AGLFN) glyph-name matches. They are not verified VFC character-map entries. See manifest.json for source hash and extraction limits.</p>
            <main class="grid">
            """ + galleryCards + "</main></body></html>";
        File.WriteAllText(Path.Combine(stagingDirectory, "index.html"), galleryHtml);
        Directory.Move(stagingDirectory, destination);

        Console.WriteLine($"Extracted {glyphSet.ImageCount} named glyph rasters from {Path.GetFileName(sourcePath)} into {destination}");
        Console.WriteLine($"Added {unicodeSuggestionCount} AGLFN Unicode suggestions and browser gallery: {Path.Combine(destination, "index.html")}");
        Console.WriteLine($"Glyph map and limitations: {Path.Combine(destination, "manifest.json")}");
        return 0;
    }
    catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
    {
        Console.Error.WriteLine($"Font raster extraction failed: {error.Message}");
        if (stagingDirectory is not null) Console.Error.WriteLine($"Incomplete output, if any, is isolated at: {stagingDirectory}");
        return 1;
    }
}

static string SafeGlyphFileName(string name)
{
    string safe = new(name.Select(character => char.IsAsciiLetterOrDigit(character) ? character : '-').ToArray());
    safe = safe.Trim('-');
    return safe.Length == 0 ? "glyph" : safe;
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

// Reports what the entries inside archives actually are, by content signature rather than by
// name. This is the honest answer to "what type is this file": only 33 of 16,322 entry names
// contain a dot, and the archive categories do not name formats - sounds.arc holds cue
// definitions and datasets.arc holds compound bundles. A directory is swept; a single archive is
// broken down the same way. An optional second argument restricts the report to one kind.
static IReadOnlyList<AssetName>? LoadNames(string platform, string dataDirectory, List<string> problems)
{
    if (!Directory.Exists(dataDirectory))
    {
        problems.Add($"{platform}: {dataDirectory} does not exist, so its names were not read.");
        return null;
    }

    var archives = Directory.EnumerateFiles(dataDirectory, "*.arc").OrderBy(path => path, StringComparer.Ordinal).ToArray();
    if (archives.Length == 0)
    {
        problems.Add($"{platform}: no .arc archives in {dataDirectory}, so its names were not read.");
        return null;
    }

    var all = new List<IReadOnlyList<AssetName>>();
    foreach (string path in archives)
    {
        try
        {
            using var file = File.OpenRead(path);
            var archive = new ArcArchiveReader(file).Read(Path.GetFileName(path));
            // The category has to be the canonical name, not the eight-character archive stem:
            // the per-category platform preference in AssetNameIndex is keyed on "Sounds", and a
            // stem of "sounds" would miss every lookup and leave the merge to fall back to
            // whichever tree happened to be listed first.
            string category = AssetCategory.ForArchiveFileName(path) ?? Path.GetFileNameWithoutExtension(path);
            all.Add(AssetNameIndex.FromArchive(platform, category, archive));
        }
        catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            // The four files carrying an .arc extension without being archives land here, and so
            // do the early prototype builds whose table predates the retail layout. Neither is a
            // reason to abandon the comparison.
            problems.Add($"SKIP {platform}/{Path.GetFileName(path)}: {error.Message}");
        }
    }

    if (all.Count == 0)
    {
        problems.Add($"{platform}: no archive in {dataDirectory} could be read, so its names were not used.");
        return null;
    }

    return all.SelectMany(archive => archive).ToArray();
}

int CompareNames(string primaryDirectory, string[] otherDirectories)
{
    try
    {
        var problems = new List<string>();
        var indexes = new List<IReadOnlyList<AssetName>>();

        IReadOnlyList<AssetName>? primary = LoadNames("PC", primaryDirectory, problems);
        if (primary is not null) indexes.Add(primary);

        foreach (string directory in otherDirectories)
        {
            // Labelled from the folder name rather than asked for, because the caller should not
            // have to know the preference table's vocabulary to try a tree. An unrecognised label
            // simply never wins, which is safe: it contributes names and takes none.
            string platform = PlatformLabelFor(directory);
            IReadOnlyList<AssetName>? other = LoadNames(platform, directory, problems);
            if (other is not null) indexes.Add(other);
        }

        if (indexes.Count < 2)
        {
            Console.WriteLine("At least two readable platform trees are needed to compare names.");
            foreach (string problem in problems) Console.WriteLine($"  {problem}");
            return 1;
        }

        IReadOnlyList<AssetName> merged = AssetNameIndex.Merge(indexes);
        Console.WriteLine($"{merged.Count:N0} assets resolved across {indexes.Count} platform tree(s)\n");

        Console.WriteLine($"{"platform",-8} {"shared",8} {"would change",13} {"won by others",14}");
        Console.WriteLine($"{"PC",-8} {AssetNameIndex.Compare(indexes, "PC").Shared,8:N0} {AssetNameIndex.Compare(indexes, "PC").Differing,13:N0} {AssetNameIndex.Compare(indexes, "PC").WonByOthers,14:N0}");
        foreach (string directory in otherDirectories)
        {
            string platform = PlatformLabelFor(directory);
            AssetNameComparison c = AssetNameIndex.Compare(indexes, platform);
            Console.WriteLine($"{platform,-8} {c.Shared,8:N0} {c.Differing,13:N0} {c.WonByOthers,14:N0}");
        }

        Console.WriteLine("\nmerged names, by platform:");
        foreach (var group in merged.GroupBy(a => a.Platform).OrderByDescending(g => g.Count()))
            Console.WriteLine($"  {group.Key,-6} {group.Count(),7:N0}");

        if (problems.Count > 0)
        {
            Console.WriteLine($"\n{problems.Count} note(s):");
            foreach (string problem in problems.Take(20)) Console.WriteLine($"  {problem}");
            if (problems.Count > 20) Console.WriteLine($"  and {problems.Count - 20} more not shown");
        }

        return 0;
    }
    catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"{error.Message}");
        return 1;
    }
}

// Names the tree from its folder, which is where the collection keeps the platform. A name that
// is not recognised is still usable - it just never wins a category, so the preference table
// stays the single place that decides.
static string PlatformLabelFor(string directory)
{
    // The whole path, not just the last folder: both console trees keep their archives in a
    // folder called "files", so a last-component match labels the GameCube and the Wii
    // identically and neither can ever win a category.
    foreach (string known in new[] { "PS2", "Wii", "GC", "PC" })
    {
        if (directory.Contains(known, StringComparison.OrdinalIgnoreCase))
            return known;
    }

    return Path.GetFileName(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
}

int Classify(string target, string? kindFilter)
{
    try
    {
        if (File.Exists(target))
        {
            ClassifyArchive(target, out _, out var counts, out var samples);
            PrintCounts(Path.GetFileName(target), counts, samples, kindFilter);
            return 0;
        }

        if (!Directory.Exists(target))
        {
            Console.WriteLine($"{target}: the path does not exist, so there was nothing to classify.");
            return 1;
        }

        var archives = Directory.EnumerateFiles(target, "*.arc").OrderBy(path => path, StringComparer.Ordinal).ToArray();
        if (archives.Length == 0)
        {
            // Said rather than reported as a clean sweep, for the same reason arc verify refuses
            // to pass on an empty directory: nothing was checked, and that is not a result.
            Console.WriteLine($"No .arc archives found in {target}");
            return 1;
        }

        var total = new Dictionary<AssetKind, int>();
        var totalSamples = new Dictionary<AssetKind, List<string>>();
        var skipped = new List<string>();
        int classified = 0, entries = 0, unreadable = 0;

        foreach (string path in archives)
        {
            // A sweep must survive the four files that carry an .arc extension without being
            // archives - two BMPs and two Targa files in the PC data directory - and the early
            // prototype archives, whose table layout predates the retail one. They are reported
            // as skipped rather than allowed to end the run, so the exit code stays about the
            // archives that were actually classified.
            try
            {
                ClassifyArchive(path, out int count, out var counts, out var samples);
                entries += count;
                classified++;

                foreach ((AssetKind kind, int n) in counts)
                {
                    total[kind] = total.GetValueOrDefault(kind) + n;
                    if (!totalSamples.TryGetValue(kind, out var list)) totalSamples[kind] = list = [];
                    foreach (string sample in samples[kind])
                    {
                        if (list.Count < 3) list.Add(sample);
                    }
                }
            }
            catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                unreadable++;
                skipped.Add($"{Path.GetFileName(path)}: {error.Message}");
            }
        }

        Console.WriteLine($"{classified} of {archives.Length} archive(s) readable in {target}; {entries:N0} entries");
        PrintCounts("all archives", total, totalSamples, kindFilter, indent: "  ");

        if (unreadable > 0)
        {
            Console.WriteLine($"  {unreadable} archive(s) skipped:");
            foreach (string note in skipped)
                Console.WriteLine($"    SKIP {note}");
        }

        return 0;
    }
    catch (Exception error) when (error is ArcFormatException or AssetIndexFormatException or ArgumentException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"{target}: {error.Message}");
        return 1;
    }
}

static void ClassifyArchive(string path, out int entryCount, out Dictionary<AssetKind, int> counts, out Dictionary<AssetKind, List<string>> samples)
{
    counts = [];
    samples = [];
    entryCount = 0;

    using var file = File.OpenRead(path);
    var reader = new ArcArchiveReader(file);
    ArcArchive archive = reader.Read(Path.GetFileName(path));

    foreach (ArcEntry entry in archive.Entries)
    {
        entryCount++;
        byte[] probe = new byte[(int)Math.Min(AssetFormatDetector.ProbeLength, entry.Size)];
        if (probe.Length > 0)
        {
            using Stream payload = reader.OpenEntry(entry);
            payload.ReadExactly(probe);
        }

        AssetFormat format = AssetFormatDetector.Detect(probe, entry.Name);
        counts[format.Kind] = counts.GetValueOrDefault(format.Kind) + 1;
        if (!samples.TryGetValue(format.Kind, out var list)) samples[format.Kind] = list = [];
        if (list.Count < 3) list.Add(entry.Name);
    }
}

static void PrintCounts(string label, Dictionary<AssetKind, int> counts, Dictionary<AssetKind, List<string>> samples, string? kindFilter, string indent = "")
{
    int total = counts.Values.Sum();
    Console.WriteLine($"{indent}{label}: {total:N0} entries by detected kind");
    foreach ((AssetKind kind, int n) in counts.OrderByDescending(pair => pair.Value))
    {
        if (kindFilter is not null && !kind.ToString().Contains(kindFilter, StringComparison.OrdinalIgnoreCase))
            continue;

        string share = total == 0 ? "" : $" ({100.0 * n / total:F1}%)";
        string examples = samples.TryGetValue(kind, out var list) && list.Count > 0
            ? $"  e.g. {string.Join(", ", list.Select(Quoted))}"
            : "";
        Console.WriteLine($"{indent}  {kind,-9} {n,7:N0}{share}{examples}");
    }
}

int IndexList(string indexPath)
{
    try
    {
        using var file = File.OpenRead(indexPath);
        var index = new AssetIndexReader(file).Read(Path.GetFileName(indexPath));

        Console.WriteLine($"{index.SourceName}: {index.Categories.Count} categor(ies), {index.Categories.Sum(category => category.Entries.Count)} entries, {index.Length} bytes");
        foreach (AssetIndexCategory category in index.Categories)
        {
            Console.WriteLine($"  {category.Name} ({category.Entries.Count})");
            foreach (AssetIndexEntry entry in category.Entries)
                Console.WriteLine($"    {entry.StoredCrc:X8}  {entry.Offset,12}  {entry.Size,12}");
        }

        return 0;
    }
    catch (Exception error) when (error is AssetIndexFormatException or ArgumentException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"{Path.GetFileName(indexPath)}: {error.Message}");
        return 1;
    }
}

// The category a recipe or index names, to the archive file that holds it. The game truncates
// archive names to eight characters, so this cannot be derived - "Animations" is animatio.arc
// and "Fonts" keeps all five letters. The table is AssetCategory's, shared with the name
// comparison so the two cannot drift.
static string? KnownArchiveForCategory(string category) => AssetCategory.ArchiveFileNameFor(category);

int IndexVerify(string indexPath, string dataDirectory)
{
    // Declared outside the try so a failure part way through still reports what was checked and
    // names the file that actually failed, rather than always blaming the index.
    var problems = new List<string>();
    int categoriesChecked = 0;
    int entriesMatched = 0;
    int entriesIndexed = 0;
    string subject = Path.GetFileName(indexPath);

    // Bounds the per-category difference listing so a wholesale disagreement - an index from a
    // different build against this install's archives - cannot bury the summary. Everything cut
    // is counted in the output rather than dropped, and the summary above is unaffected.
    const int ListedDifferencesShown = 20;

    try
    {
        if (!Directory.Exists(dataDirectory))
        {
            Console.WriteLine($"data directory {dataDirectory}: the directory does not exist, so there was nothing to verify.");
            return 1;
        }

        AssetIndex index;
        using (var indexFile = File.OpenRead(indexPath))
            index = new AssetIndexReader(indexFile).Read(Path.GetFileName(indexPath));

        foreach (AssetIndexCategory category in index.Categories)
        {
            string? archiveName = KnownArchiveForCategory(category.Name);
            if (archiveName is null)
            {
                problems.Add($"UNMAPPED category {category.Name}: no archive name is known for it, so its {category.Entries.Count} entries went unchecked");
                continue;
            }

            subject = $"{category.Name} against {archiveName}";

            string archivePath = Path.Combine(dataDirectory, archiveName);
            ArcArchive archive;
            try
            {
                using var archiveFile = File.OpenRead(archivePath);
                archive = new ArcArchiveReader(archiveFile).Read(archiveName);
            }
            catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                // A missing or unreadable archive leaves this category unchecked, which is not the
                // same as it passing, so it is recorded as a problem and the sweep continues.
                // Its entries are also left out of the summary denominator below: counting them
                // there would print a ratio implying thousands of entries had mismatched when
                // in fact their archives were never opened.
                problems.Add($"UNREADABLE {subject}: {error.Message}");
                continue;
            }

            // Counted once the archive is open, so the summary covers only what was compared.
            entriesIndexed += category.Entries.Count;

            // Read once per category, and the file handle closes before the next category opens,
            // because a sweep over the game's own data opens sixteen archives and the largest of
            // them is hundreds of megabytes.
            AssetIndexParityResult result = AssetIndexParity.Compare(category, archive);
            categoriesChecked++;
            entriesMatched += result.MatchingEntries;

            if (result.IsIdentical)
            {
                Console.WriteLine($"OK   {category.Name}: {result.IndexedEntries} entries match {archiveName}");
                continue;
            }

            problems.Add($"MISMATCH {subject}: index lists {result.IndexedEntries} entries, the archive has {result.ArchiveEntries}, {result.MatchingEntries} match");
            foreach (AssetIndexEntryDifference difference in result.Differences.Take(ListedDifferencesShown))
            {
                string field = difference.Field switch
                {
                    AssetIndexEntryField.StoredCrc => "crc",
                    AssetIndexEntryField.Offset => "offset",
                    _ => "size",
                };

                problems.Add($"  entry {difference.Position} {field} differs: index={difference.IndexedValue} archive={difference.ArchiveValue}");
            }

            int omitted = result.Differences.Count - ListedDifferencesShown;
            if (omitted > 0)
                problems.Add($"  and {omitted} further field difference(s) not shown");
        }

        // A run that checked nothing reports that rather than success, the same refusal
        // arc verify makes at :165: "0 of 0 match" is not a bill of health.
        if (categoriesChecked == 0)
        {
            Console.WriteLine($"No index category could be checked against {dataDirectory}");
            foreach (string problem in problems)
                Console.WriteLine($"  {problem}");
            return 1;
        }

        Console.WriteLine($"{entriesMatched} of {entriesIndexed} indexed entries match their archive across {categoriesChecked} categor(ies) in {dataDirectory}");
        foreach (string problem in problems)
            Console.WriteLine($"  {problem}");

        return problems.Count == 0 ? 0 : 1;
    }
    catch (Exception error) when (error is AssetIndexFormatException or ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException)
    {
        // The categories already checked are still reported: a sweep that dies part way through
        // has still established something, and discarding it would hide a partial result.
        foreach (string problem in problems)
            Console.WriteLine($"  {problem}");

        Console.Error.WriteLine($"{subject}: {error.Message}");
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

// Parses the export grammar by hand, like the other verbs: the flags are optional and
// repeatable in any order, so an exact-count branch would not do. Formats default to raw;
// decoded formats are additional outputs. --search requires --dry-run and lists matches only.
int ExportCommand(string[] args)
{
    string source = args[1];
    string? outDirectory = null, category = null, entry = null, search = null;
    var requested = new List<string>();
    bool formatsSeen = false;
    bool writeManifest = false, dryRun = false, fbxAnimations = false, fbxOrientBonesForBlender = true;
    double fbxScale = 10.0;
    string fbxAxis = "zup";
    string fbxV = "flip";

    // One place decides what counts as a value for the five value-taking flags, and every case
    // below reads its value only through it, so the two ways of getting that wrong - nothing
    // after the flag, or another flag after it - cannot drift apart between call sites. They are
    // the same typo, and this verb already treated the first as a usage error: left to `args[++i]`,
    // `--out --dry-run` takes the flag as a relative output directory, exports the whole game
    // into a folder named after it, and reports success. A bad flag returns 2 everywhere else in
    // this file (see the --block-size branch above, which parses its value for this reason) and
    // does so here for a flag supplied where a value belongs, whichever flag that is.
    bool TryTakeValue(ref int index, out string value)
    {
        value = string.Empty;
        if (index + 1 >= args.Length)
        {
            Console.Error.WriteLine($"{args[index]} needs a value.");
            return false;
        }

        // Keyed on the two dashes rather than one, because a single-dash path is a legal value in
        // this grammar and every flag in it carries both.
        string candidate = args[index + 1];
        if (candidate.StartsWith("--", StringComparison.Ordinal))
        {
            Console.Error.WriteLine($"{args[index]} needs a value, not '{candidate}'.");
            return false;
        }

        value = args[++index];
        return true;
    }

    for (int i = 2; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--out":
                if (!TryTakeValue(ref i, out outDirectory)) return 2;
                break;
            case "--category":
                if (!TryTakeValue(ref i, out category)) return 2;
                break;
            case "--entry":
                if (!TryTakeValue(ref i, out entry)) return 2;
                break;
            case "--search":
                if (!TryTakeValue(ref i, out search)) return 2;
                break;
            case "--formats":
                if (!TryTakeValue(ref i, out string formats)) return 2;
                    if (!formatsSeen) { requested.Clear(); formatsSeen = true; }
                    foreach (string part in formats.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (part is not ("raw" or "png" or "dds" or "jpeg" or "wav" or "json" or "txt" or "jbsp" or "fbx"))
                        {
                            Console.Error.WriteLine($"--formats takes raw,png,dds,jpeg,wav,json,txt,jbsp,fbx but got '{part}'.");
                            return 2;
                        }
                        requested.Add(part);
                }
                if (formatsSeen && requested.Count == 0)
                {
                    Console.Error.WriteLine("--formats needs at least one supported format.");
                    return 2;
                }
                break;
            case "--manifest": writeManifest = true; break;
            case "--no-manifest": writeManifest = false; break; // Retained as a compatibility alias.
            case "--fbx-animations": fbxAnimations = true; break;
            case "--fbx-blender-bones": fbxOrientBonesForBlender = true; break;
            case "--fbx-native-bone-axes": fbxOrientBonesForBlender = false; break;
            case "--fbx-scale":
                if (!TryTakeValue(ref i, out string scaleText)) return 2;
                if (!double.TryParse(scaleText, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out fbxScale) || fbxScale is <= 0 or > 1000)
                {
                    Console.Error.WriteLine("--fbx-scale takes a number between 0 and 1000.");
                    return 2;
                }
                break;
            case "--fbx-axis":
                if (!TryTakeValue(ref i, out fbxAxis)) return 2;
                if (fbxAxis is not ("stored" or "zup"))
                {
                    Console.Error.WriteLine("--fbx-axis takes stored (game axes) or zup (Blender Y- = Z+).");
                    return 2;
                }
                break;
            case "--dry-run": dryRun = true; break;
            default:
                Console.Error.WriteLine($"Unknown argument '{args[i]}'.");
                Console.Error.WriteLine("  gizmo86 export <game-dir> --out <dir> [--category <X>] [--entry <Y>] [--formats raw,png,dds,jpeg,wav,json,txt,jbsp,fbx] [--fbx-animations] [--fbx-blender-bones|--fbx-native-bone-axes] [--manifest] [--dry-run] [--search <text>]");
                return 2;
        }
    }

    if (search is not null && !dryRun)
    {
        Console.Error.WriteLine("--search requires --dry-run (it lists matching entries rather than exporting).");
        return 2;
    }
    if (entry is not null && category is null)
    {
        Console.Error.WriteLine("--entry requires --category.");
        return 2;
    }
    if (outDirectory is null && !dryRun)
    {
        Console.Error.WriteLine("--out <dir> is required to export.");
        return 2;
    }
    if (!dryRun && (!formatsSeen || requested.Count == 0))
    {
        Console.Error.WriteLine("An export format must be selected explicitly with --formats. Use --formats raw for original files.");
        return 2;
    }

    try
    {
        string dataDirectory = GameInstallScanner.ResolveDataDirectory(source);
        var discoveries = GameDataCatalog.Discover(dataDirectory);

        if (dryRun)
        {
            if (search is not null)
            {
                // One hit beyond the cap, so a cut is distinguishable from a catalog that happens
                // to end exactly at it - the reason the name-difference and note listings above
                // state what they left out rather than just bounding themselves. `hitsOmitted` is
                // a lower bound, because the search stops at the limit and cannot report a
                // larger remainder, so the line below never understates what is missing; the
                // headline stays the count of the entries this output is listing.
                var hits = CatalogSearch.Search(discoveries, text: search, category: category, limit: CatalogSearch.DefaultLimit + 1);
                int hitsOmitted = hits.Count - CatalogSearch.DefaultLimit;
                if (hitsOmitted > 0) hits = hits.Take(CatalogSearch.DefaultLimit).ToArray();

                Console.WriteLine($"{hits.Count:N0} entr{(hits.Count == 1 ? "y" : "ies")} matching \"{search}\"{(category is null ? "" : $" in {category}")}");
                foreach (var hit in hits)
                    Console.WriteLine($"  {hit.Category}/{hit.EntryName}");
                if (hitsOmitted > 0)
                    Console.WriteLine($"  and {hitsOmitted:N0} more not shown");
                return 0;
            }

            foreach (var discovery in discoveries)
            {
                if (discovery.Note is not null)
                {
                    Console.WriteLine($"SKIP {discovery.Archive}: {discovery.Note}");
                    continue;
                }
                if (discovery.IsStandaloneImage)
                {
                    StandaloneDecodedImage image = StandaloneImageDecoder.ReadFile(Path.Combine(dataDirectory, discovery.Archive));
                    Console.WriteLine($"{AssetCategory.ImagesCategory,-12} {discovery.Archive,-14} {image.Format} {image.Width}x{image.Height}");
                    continue;
                }
                Console.WriteLine($"{discovery.Category,-12} {discovery.Archive,-14} {discovery.Entries.Count,6:N0} entr{(discovery.Entries.Count == 1 ? "y" : "ies")}");
            }
            Console.WriteLine($"{discoveries.Count(d => d.Note is null)} of {discoveries.Count} data file(s) readable in {dataDirectory}");
            return 0;
        }

        var options = new ExportOptions(
            WritePng: requested.Contains("png"),
            WriteDds: requested.Contains("dds"),
            WriteManifest: writeManifest,
            WriteRaw: requested.Contains("raw"),
            WriteJpeg: requested.Contains("jpeg"),
            WriteWav: requested.Contains("wav"),
            WriteJson: requested.Contains("json"),
            WriteText: requested.Contains("txt"),
            WriteJbsp: requested.Contains("jbsp"),
            WriteFbx: requested.Contains("fbx"),
            FbxScale: fbxScale,
            FbxYupToZup: fbxAxis == "zup",
            FbxFlipTextureV: fbxV != "keep",
            FbxIncludeAnimations: fbxAnimations,
            FbxOrientBonesForBlender: fbxOrientBonesForBlender);
        // The exporter's note stream is unbounded by contract: one note per entry it could not
        // decode, so `--category Scripts --formats raw,png` produces 3,584 of them. Capped like
        // every other listing in this file, with the omitted count stated, because a run that
        // prints thousands of identical SKIP lines and then stops has said nothing a reader can
        // use. The cap is applied inside the callback rather than after the call, so a skip is
        // printed the moment it happens and a multi-minute whole-game run still shows progress
        // while it works. The counter runs over every note, not over the printed ones, so the
        // omitted count is exact: the cap is where printing stops, not where counting does.
        // (The --search cap above is only a lower bound, because the search itself stops at its
        // limit and cannot report a larger remainder.) Export prints nothing else, so the notes
        // stay in arrival order relative to each other and the omission line lands exactly
        // where the last note would have. The two counters below are computed from the
        // artifacts, not from what was printed, so they are exact either way.
        const int ExportNotesShown = 20;
        int noteCount = 0;
        var artifacts = AssetExporter.Export(dataDirectory, outDirectory!, options, category, entry, note =>
        {
            noteCount++;
            if (noteCount <= ExportNotesShown)
                Console.WriteLine($"  {note}");
        }, decodeAudio: (bytes, token) => BinkAudioDecoder.DecodeAsync(bytes, token).GetAwaiter().GetResult());

        int notesOmitted = noteCount - ExportNotesShown;
        if (notesOmitted > 0)
            Console.WriteLine($"  and {notesOmitted:N0} more note(s) not shown");

        int rawCount = artifacts.Count(a => a.Format == ExportConversions.FormatRaw);
        Console.WriteLine($"exported {rawCount:N0} raw {(rawCount == 1 ? "file" : "files")} and {artifacts.Count - rawCount:N0} decoded artifact(s) -> {Path.GetFullPath(outDirectory!)}");
        Console.WriteLine(writeManifest
            ? $"manifest recorded {artifacts.Count:N0} artifact(s)"
            : "manifest omitted (use --manifest to write one)");
        return 0;
    }
    catch (Exception error) when (error is ArgumentException or DirectoryNotFoundException or IOException or UnauthorizedAccessException or ArcFormatException)
    {
        Console.Error.WriteLine($"{source}: {error.Message}");
        return 1;
    }
}

// Verify an existing export without changing it. Re-exporting here would hide corruption.
int VerifyPreservation(string source, string outDirectory)
{
    try
    {
        string dataDirectory = GameInstallScanner.ResolveDataDirectory(source);

        // Every difference is printed as it is found rather than collected and summarised, because
        // a whole-game comparison is a long run and a user should not wait a minute to learn that
        // something is already wrong. Nothing here stops at the first one.
        PreservationReport report = PreservationVerifier.Verify(dataDirectory, outDirectory,
            note: message => Console.WriteLine($"  {message}"));

        Console.WriteLine($"{report.Total:N0} files, {report.Matched:N0} matched, {report.Mismatched:N0} mismatched, {report.Missing:N0} missing, {report.Extra:N0} extra, {report.RoundTripsChecked} non-archive codec round trip(s)");
        Console.WriteLine($"verified {Path.GetFullPath(outDirectory)} against {dataDirectory}");
        return report.IsClean ? 0 : 1;
    }
    // IOException covers the FileNotFoundException PreservationVerifier throws for a missing
    // manifest and the DirectoryNotFoundException ResolveDataDirectory's caller may produce;
    // InvalidDataException is the manifest reader's own refusal, and ArcFormatException the archive
    // reader's. Every one of them is a reason the run checked nothing, and reporting that as a
    // clean result would be the one outcome a verifier must never produce.
    catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or InvalidDataException or ArcFormatException)
    {
        Console.Error.WriteLine($"{source}: {error.Message}");
        return 1;
    }
}

int InventoryCommand(string[] input)
{
    try
    {
        if (input.Length != 1 && input.Length != 3) throw new ArgumentException("inventory <install> [--search text | --inspect exact-id | --out new-directory | --verify existing-export | --json output.json]");
        string? option = input.Length == 3 ? input[1] : null;
        if (option is not null && option is not ("--search" or "--inspect" or "--out" or "--verify" or "--json")) throw new ArgumentException("Unknown inventory option.");
        using var cancel = new CancellationTokenSource();
        ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancel.Cancel(); };
        Console.CancelKeyPress += handler;
        try
        {
            int files = 0;
            var inventory = InstallInventoryReader.Read(input[0], cancel.Token, _ => { if (++files % 250 == 0) Console.Error.WriteLine($"inventory: {files} physical files read"); });
            if (option == "--json")
            {
                InstallRawExporter.SaveInventory(inventory, input[2]);
            }
            else if (option == "--out")
            {
                int count = 0;
                InstallRawExporter.Export(inventory, input[2], cancel.Token, _ => { if (++count % 1000 == 0) Console.Error.WriteLine($"export: {count}/{inventory.Items.Count}"); });
            }
            else if (option == "--verify")
            {
                var stored = JsonSerializer.Deserialize<InstallInventory>(File.ReadAllText(Path.Combine(input[2], "inventory.json"))) ?? throw new InvalidDataException("Missing inventory.");
                int differences = 0;
                var old = stored.Items.ToDictionary(x => x.Id, StringComparer.Ordinal);
                foreach (var item in inventory.Items)
                {
                    cancel.Token.ThrowIfCancellationRequested();
                    if (!old.Remove(item.Id, out var prior) || prior.Sha256 != item.Sha256 || prior.Length != item.Length) { Console.WriteLine($"SOURCE DIFFERENCE {item.Id}"); differences++; }
                    string path = Path.Combine(input[2], InstallRawExporter.OutputPath(item));
                    if (!File.Exists(path)) { Console.WriteLine($"MISSING {item.Id}"); differences++; continue; }
                    using var payload = File.OpenRead(path);
                    string hash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
                    if (hash != item.Sha256) { Console.WriteLine($"MISMATCH {item.Id}"); differences++; }
                }
                differences += old.Count;
                var expected = inventory.Items.Select(InstallRawExporter.OutputPath).ToHashSet(StringComparer.Ordinal);
                foreach (string folder in new[] { "files", "payloads" })
                    if (Directory.Exists(Path.Combine(input[2], folder)))
                        differences += Directory.EnumerateFiles(Path.Combine(input[2], folder), "*", SearchOption.AllDirectories).Count(x => !expected.Contains(Path.GetRelativePath(input[2], x)));
                Console.WriteLine($"{inventory.Items.Count} payloads checked; {differences} differences");
                return differences == 0 ? 0 : 1;
            }
            else if (option == "--inspect")
            {
                var item = inventory.Items.SingleOrDefault(x => x.Id == input[2]) ?? throw new ArgumentException("Inventory ID not found.");
                var inspection = InstallInventoryReader.Inspect(inventory, item, cancel.Token);
                Console.WriteLine($"{item.Id} | {item.Format} | {item.Coverage}\n{item.Detail}\nSHA256: {inspection.Sha256}\n{inspection.Text}\n{inspection.Hex}");
            }
            else if (option == "--search")
                foreach (var item in inventory.Search(input[2])) Console.WriteLine($"{item.Id} | {item.Format} | {item.Coverage} | {item.Length}");
            Console.WriteLine($"{inventory.Items.Count(x => x.Depth == 0)} physical files; {inventory.Items.Count(x => x.Depth > 0)} contained assets; {inventory.Items.Count(x => x.Coverage == "raw-only/unresolved")} unresolved/raw-only");
            return 0;
        }
        finally { Console.CancelKeyPress -= handler; }
    }
    catch (OperationCanceledException) { Console.Error.WriteLine("Cancelled; unfinished export removed."); return 130; }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
    { Console.Error.WriteLine(e.Message); return 1; }
}
