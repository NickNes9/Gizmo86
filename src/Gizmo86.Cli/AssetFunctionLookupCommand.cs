using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Audio;
using Gizmo86.Core.Models;
using Gizmo86.Core.Scripts;
using Gizmo86.Core.Shaders;

internal static class AssetFunctionLookupCommand
{
    private const int SearchResultLimit = 80;
    private static readonly Regex ScriptCallPattern = new(
        @"(?m)^\s*\d{4}\s+@0x[0-9A-F]{8}\s+call (?<call>.+?)\s+\[table \d+, function \d+\]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ScriptNamePattern = new(
        @"(?m)^Script name: (?<name>[^\r\n]+)\r?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ScriptStringPattern = new(
        @"(?m)^\s+\[\d{3}\] (?<value>.+)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ScriptInitialStackStringPattern = new(
        @"(?m)^\s+\[(?<index>\d+)\] ESDString\s+(?<value>""(?:\\.|[^""\\])*"")\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ShaderEmbeddedNamePattern = new(
        @"(?m)^Embedded name: (?<name>[^\r\n]+)\r?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ShaderLayerCountPattern = new(
        @"(?m)^Layer count: (?<count>\d+)\r?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ShaderTexturePattern = new(
        @"(?m)^\s+texture ID: 0x(?<id>[0-9A-F]{8})\r?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static int Run(string dataDirectory, string outputPath)
    {
        try
        {
            string data = Path.GetFullPath(dataDirectory);
            string output = Path.GetFullPath(outputPath);
            string[] requiredArchives = ["scripts.arc", "models.arc", "shaders.arc", "textures.arc"];
            string[] optionalArchives = ["animatio.arc", "characte.arc", "sounds.arc", "samples.arc", "audiostr.arc"];
            foreach (string archive in requiredArchives)
                if (!File.Exists(Path.Combine(data, archive)))
                    throw new FileNotFoundException($"Required archive '{archive}' was not found in '{data}'.");

            IReadOnlyList<TextureLookup> textures = ReadTextures(data);
            Dictionary<uint, TextureLookup> uniqueTextures = UniqueByCrc(textures);
            IReadOnlyList<ShaderLookup> shaders = ReadShaders(data, uniqueTextures);
            Dictionary<uint, ShaderLookup> uniqueShaders = UniqueByCrc(shaders);
            bool rigArchivePresent = File.Exists(Path.Combine(data, "characte.arc"));
            IReadOnlyList<CharacterRig> rigs = ReadCharacterRigs(data);
            IReadOnlyList<ModelLookup> models = ReadModels(data, uniqueShaders, rigs, rigArchivePresent);
            ScriptResourceKeyIndex resourceKeyIndex = ScriptResourceKeyIndex.ReadFromDirectory(data);
            IReadOnlyList<ScriptLookup> scripts = ReadScripts(data, resourceKeyIndex);
            IReadOnlyList<AnimationLookup> animations = ReadAnimations(data, rigs, rigArchivePresent);
            IReadOnlyList<AudioLookup> audio = ReadAudio(data);
            IReadOnlyList<SoundCueLookup> soundCues = ReadSoundCues(data);
            ScriptFunctionCatalog functionCatalog = ReadScriptFunctions();
            RigLookup[] rigCatalog = rigs.Select(rig => new RigLookup(rig.Name, rig.Bones.Count,
                rig.TrailingByteCount, rig.Bones.Select(bone => new RigBoneLookup(bone.Index, bone.Name,
                    bone.ParentIndex, bone.Children.ToArray(),
                    [bone.RestPosition.X, bone.RestPosition.Y, bone.RestPosition.Z],
                    [bone.RestRotation.X, bone.RestRotation.Y, bone.RestRotation.Z, bone.RestRotation.W],
                    bone.TransformFlags, MatrixValues(bone.ReferenceMatrix),
                    MatrixValues(bone.InverseReferenceMatrix))).ToArray())).ToArray();
            ArchiveFingerprint[] archives = requiredArchives.Concat(optionalArchives)
                .Where(name => File.Exists(Path.Combine(data, name)))
                .Select(name => DescribeArchive(Path.Combine(data, name))).ToArray();

            var summary = new LookupSummary(scripts.Count, shaders.Count, models.Count, textures.Count,
                scripts.Count(script => !script.DecodeComplete), models.Count(model => model.DecodeError is not null),
                animations.Count, audio.Count, soundCues.Count,
                animations.Count(animation => animation.RigAssociation?.Status is
                    "unique-prefix" or "unique-channel-count" or "unique-contained-name-channel-count"),
                animations.Count(animation => animation.RigAssociation?.Status == "unique-channel-count"),
                animations.Count(animation => animation.RigAssociation?.Status == "unique-contained-name-channel-count"),
                animations.Count(animation => animation.RigAssociation?.Status is
                    "ambiguous-prefix" or "ambiguous-prefix-channel-count" or "ambiguous-contained-name-channel-count"),
                animations.Count(animation => animation.RigAssociation?.Status == "unmatched"),
                models.Count(model => model.RigAssociation?.RigName is not null),
                models.Count(model => model.RigAssociation?.Status == "Ambiguous"),
                models.Count(model => model.RigAssociation?.Status == "Unmatched"),
                scripts.Sum(script => script.InitialStackStrings?.Length ?? 0));
            var document = new AssetFunctionLookup(19, DateTimeOffset.UtcNow, data, archives,
                functionCatalog.Sha256, rigCatalog, summary, scripts, functionCatalog.Functions, shaders, models, textures,
                animations, audio, soundCues);

            string? parent = Path.GetDirectoryName(output);
            if (string.IsNullOrEmpty(parent))
                throw new ArgumentException("Output must include a directory.", nameof(outputPath));
            Directory.CreateDirectory(parent);
            string temporary = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonSerializer.Serialize(document,
                    new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
                File.Move(temporary, output, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }

            Console.WriteLine($"Wrote lookup: {output}");
            Console.WriteLine($"Character rigs indexed: {rigCatalog.Length}");
            Console.WriteLine($"Scripts: {scripts.Count} files, {functionCatalog.Functions.Length} engine signatures, " +
                $"{summary.ScriptInitialStackStringCount} initial-stack string literals; " +
                $"shaders: {shaders.Count}; models: {models.Count}; textures: {textures.Count}; " +
                $"animations: {animations.Count}; audio resources: {audio.Count}; sound cues: {soundCues.Count}");
            Console.WriteLine($"Decode issues: scripts={summary.ScriptDecodeIssues}, models={summary.ModelDecodeIssues}");
            Console.WriteLine($"Animation rig links: {summary.AnimationRigMatches} unique, " +
                $"{summary.AnimationRigAmbiguous} ambiguous, {summary.AnimationRigUnmatched} unmatched" +
                (rigArchivePresent ? "" : " (characte.arc absent; links not evaluated)"));
            Console.WriteLine($"Model rig links: {summary.ModelRigMatches} unique, " +
                $"{summary.ModelRigAmbiguous} ambiguous, {summary.ModelRigUnmatched} unmatched" +
                (rigArchivePresent ? "" : " (characte.arc absent; links not evaluated)"));
            return 0;
        }
        catch (Exception error) when (error is ArcFormatException or IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    public static int Search(string lookupPath, string query, string? kind = null)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            Console.Error.WriteLine("Search query cannot be empty.");
            return 2;
        }
        if (kind is not null && !new[] { "scripts", "shaders", "models", "textures", "animations", "audio", "sound-cues", "rigs" }
                .Contains(kind, StringComparer.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"Unknown lookup category '{kind}'. Choose scripts, shaders, models, textures, animations, audio, sound-cues, or rigs.");
            return 2;
        }

        try
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            AssetFunctionLookup lookup = JsonSerializer.Deserialize<AssetFunctionLookup>(File.ReadAllText(lookupPath), options)
                ?? throw new InvalidDataException("The lookup file did not contain an asset index.");
            if (lookup.SchemaVersion < 3 || lookup.ScriptFunctions is null)
                throw new InvalidDataException("This lookup predates the unified audio and animation catalog. Rebuild it with lookup build.");
            var matches = new List<string>();

            if (Includes("scripts"))
            {
                foreach (ScriptLookup script in lookup.Scripts)
                {
                    ScriptInitialStackString[] literals = script.InitialStackStrings ?? [];
                    string metadata = string.Join("\n", script.Name, script.ScriptName ?? "",
                        string.Join("\n", script.Calls), string.Join("\n", script.Strings),
                        string.Join("\n", literals.Select(literal => $"{literal.InitialStackIndex}: {literal.Value}")));
                    string searchable = metadata + "\n" + script.Disassembly;
                    if (HasQuery(searchable))
                        matches.Add($"script {script.Name} [{script.ScriptName ?? "unnamed"}] | " +
                            $"calls={script.Calls.Length}, string-table={script.Strings.Length}, " +
                            $"stack-string-literals={literals.Length} | {Excerpt(searchable, query)}");
                }
                foreach (ScriptFunctionLookup function in lookup.ScriptFunctions)
                {
                    string signature = FormatScriptFunction(function);
                    string searchable = $"{signature} {function.Arguments} {function.ReturnType}";
                    if (HasQuery(searchable))
                        matches.Add($"script-function table={function.Table}, index={function.Index} | " +
                            signature);
                }
            }

            if (Includes("shaders"))
            {
                foreach (ShaderLookup shader in lookup.Shaders)
                {
                    string links = string.Join("; ", shader.Layers.Select(layer =>
                        $"layer {layer.Layer}: 0x{layer.Id:X8} {layer.TextureName ?? "(unresolved)"}"));
                    string searchable = string.Join("\n", shader.Name, shader.EmbeddedName ?? "", links,
                        $"0x{shader.StoredCrc:X8}", shader.StructuredText);
                    if (HasQuery(searchable))
                        matches.Add($"shader {shader.Name} (0x{shader.StoredCrc:X8}) | {links} | {Excerpt(searchable, query)}");
                }
            }

            if (Includes("models"))
            {
                foreach (ModelLookup model in lookup.Models)
                {
                    string association = model.RigAssociation is { } rig
                        ? $"{rig.Status} {rig.RigName} {rig.ResolutionMethod} {string.Join(" ", rig.Candidates)}"
                        : "";
                    SkinPaletteLookup[] skinPalettes = model.SkinPalettes ?? [];
                    string paletteSearch = string.Join("\n", skinPalettes
                        .SelectMany(palette => palette.ReferencedBoneIndices)
                        .Distinct().Order()
                        .Select(index => $"skin bone index {index}"));
                    string identity = string.Join("\n", model.Name, model.EmbeddedName ?? "",
                        $"0x{model.StoredCrc:X8}", association);
                    string[] relevantMaterials = model.Materials
                        .Where(material => HasQuery(MaterialText(material)))
                        .Select(MaterialText)
                        .ToArray();
                    if (!HasQuery(identity) && !HasQuery(paletteSearch) && relevantMaterials.Length == 0)
                        continue;
                    if (relevantMaterials.Length == 0)
                        relevantMaterials = model.Materials.Take(3).Select(MaterialText).ToArray();
                    string materialSummary = relevantMaterials.Length == 0
                        ? "no materials"
                        : string.Join("; ", relevantMaterials);
                    string rigSummary = model.RigAssociation is { } resolvedRig
                        ? $"rig={resolvedRig.RigName ?? resolvedRig.Status}" +
                          (resolvedRig.Kind is null ? "" : $" [{resolvedRig.Kind}]") +
                          (resolvedRig.Candidates.Length > 1
                              ? $" candidates=[{string.Join(", ", resolvedRig.Candidates)}]" : "")
                        : "rig=not evaluated";
                    string paletteSummary = skinPalettes.Length == 0
                        ? "skin palette=none"
                        : string.Join("; ", skinPalettes.Select(palette =>
                            $"part {palette.PartIndex}: slots=[{string.Join(", ", palette.PaletteSlots)}], " +
                            $"bones=[{string.Join(", ", palette.ReferencedBoneIndices)}], " +
                            $"weights={palette.WeightEncoding} ({palette.WeightByteCount}/{palette.VertexCount * 4} bytes)"));
                    matches.Add($"model {model.Name} (0x{model.StoredCrc:X8}) | {rigSummary} | " +
                        $"parts={model.PartCount?.ToString() ?? "?"}, skinned={model.SkinnedPartCount?.ToString() ?? "?"} | {paletteSummary} | {materialSummary}");
                }
            }

            if (Includes("rigs") && lookup.RigCatalog is { } rigs)
            {
                foreach (RigLookup rig in rigs)
                {
                    string[] boneText = rig.Bones.Select(bone =>
                    {
                        string parentName = bone.ParentIndex < 0 ? "(root)" :
                            rig.Bones.FirstOrDefault(candidate => candidate.Index == bone.ParentIndex)?.Name ?? "(unresolved)";
                        string restPosition = string.Join(", ", bone.RestPosition.Select(value => value.ToString("0.######", CultureInfo.InvariantCulture)));
                        string restRotation = string.Join(", ", bone.RestRotation.Select(value => value.ToString("0.######", CultureInfo.InvariantCulture)));
                        return $"index={bone.Index} name={bone.Name} parent={parentName} children=[{string.Join(", ", bone.Children)}] " +
                            $"rest=({restPosition}) rotation=({restRotation}) flags={bone.TransformFlags}";
                    }).ToArray();
                    string searchableRig = rig.Name + "\\n" + string.Join("\\n", boneText);
                    if (!HasQuery(searchableRig)) continue;
                    string[] relevantBones = boneText.Where(HasQuery).Take(20).ToArray();
                    if (relevantBones.Length == 0) relevantBones = boneText.Take(12).ToArray();
                    matches.Add($"rig {rig.Name} ({rig.BoneCount} bones, trailing={rig.TrailingByteCount}) | " +
                        string.Join("; ", relevantBones));
                }
            }

            if (Includes("textures"))
            {
                foreach (TextureLookup texture in lookup.Textures)
                {
                    if (HasQuery($"{texture.Name}\n0x{texture.StoredCrc:X8}"))
                        matches.Add($"texture {texture.Name} (0x{texture.StoredCrc:X8}, {texture.Size} bytes)");
                }
            }

            if (Includes("animations"))
            {
                foreach (AnimationLookup animation in lookup.Animations)
                {
                    string association = animation.RigAssociation is { } rig
                        ? $"{rig.Status} {rig.RigName} {rig.ResolutionMethod} {string.Join(" ", rig.Candidates)}"
                        : "";
                    string searchable = $"{animation.Name} {animation.DurationCandidateSeconds} " +
                        $"{animation.BoneChannelCount} {animation.EventCount} {animation.DecodeError} {association}";
                    if (HasQuery(searchable))
                        matches.Add($"animation {animation.Name} | duration≈{animation.DurationCandidateSeconds?.ToString("0.###", CultureInfo.InvariantCulture) ?? "?"}s, " +
                            $"channels={animation.BoneChannelCount?.ToString() ?? "?"}, events={animation.EventCount?.ToString() ?? "?"}" +
                            (animation.RigAssociation is { } associationResult
                                ? $", rig={associationResult.RigName ?? associationResult.Status}" +
                                  (associationResult.Candidates.Length > 1
                                      ? $" candidates=[{string.Join(", ", associationResult.Candidates)}]" : "")
                                : "") +
                            (animation.DecodeError is null ? "" : $" | decode issue: {animation.DecodeError}"));
                }
            }

            if (Includes("audio"))
            {
                foreach (AudioLookup resource in lookup.Audio)
                {
                    string searchable = $"{resource.Name} {resource.Archive} 0x{resource.StoredCrc:X8} {resource.Size}";
                    if (HasQuery(searchable))
                        matches.Add($"audio {resource.Archive}:{resource.Name} (0x{resource.StoredCrc:X8}, {resource.Size} bytes)");
                }
            }

            if (Includes("sound-cues"))
            {
                foreach (SoundCueLookup cue in lookup.SoundCues)
                {
                    string links = string.Join("; ", cue.Samples.Select(sample =>
                        $"{sample.Name} (0x{sample.Identity:X8})"));
                    string searchable = $"{cue.Name} 0x{cue.StoredCrc:X8} {links} {cue.DecodeError}";
                    if (HasQuery(searchable))
                        matches.Add($"sound-cue {cue.Name} (0x{cue.StoredCrc:X8}) | " +
                            (links.Length == 0 ? "no resolved sample links" : links) +
                            (cue.DecodeError is null ? "" : $" | decode issue: {cue.DecodeError}"));
                }
            }

            Console.WriteLine($"Lookup: {lookupPath}");
            Console.WriteLine($"Query: {query}; category: {kind ?? "all"}; matches: {matches.Count}");
            foreach (string match in matches.Take(SearchResultLimit))
                Console.WriteLine(match);
            if (matches.Count > SearchResultLimit)
                Console.WriteLine($"… {matches.Count - SearchResultLimit} more matches omitted; narrow the query or category.");
            return 0;

            bool Includes(string category) => kind is null || kind.Equals(category, StringComparison.OrdinalIgnoreCase);
            bool HasQuery(string text) => text.Contains(query, StringComparison.OrdinalIgnoreCase);
            string MaterialText(MaterialLookup material) =>
                $"0x{material.Id:X8} {material.ShaderName ?? "(unresolved shader)"} -> " +
                string.Join(", ", material.Textures.Select(texture =>
                    $"0x{texture.Id:X8} {texture.TextureName ?? "(unresolved texture)"}"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine($"Could not search the asset lookup: {error.Message}");
            return 1;
        }
    }

    public static int ExportText(string lookupPath, string outputPath, string? kind = null)
    {
        string selectedKind = string.IsNullOrWhiteSpace(kind) ? "all" : kind.Trim().ToLowerInvariant();
        if (selectedKind is not ("scripts" or "shaders" or "all"))
        {
            Console.Error.WriteLine("Text export kind must be scripts, shaders, or all.");
            return 2;
        }

        try
        {
            string input = Path.GetFullPath(lookupPath);
            string output = Path.GetFullPath(outputPath);
            if (string.Equals(input, output, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The text export destination cannot replace the lookup JSON.");
            if (File.Exists(output))
                throw new IOException($"Output already exists; choose a new destination: {output}");

            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            AssetFunctionLookup lookup = JsonSerializer.Deserialize<AssetFunctionLookup>(File.ReadAllText(input), options)
                ?? throw new InvalidDataException("The lookup file did not contain an asset index.");
            if (lookup.SchemaVersion < 1 || lookup.Scripts is null || lookup.Shaders is null)
                throw new InvalidDataException("The lookup does not contain decoded scripts and structured shaders.");

            string lookupHash;
            using (FileStream stream = File.OpenRead(input))
                lookupHash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            var text = new StringBuilder();
            text.AppendLine("Gizmo86 decoded text export");
            text.AppendLine($"Source lookup: {input}");
            text.AppendLine($"Source lookup SHA-256: {lookupHash}");
            text.AppendLine($"Schema: {lookup.SchemaVersion}; generated UTC: {lookup.GeneratedAtUtc:O}");
            text.AppendLine($"Included sections: {selectedKind}");
            int exportedScripts = 0;
            int exportedShaders = 0;

            if (selectedKind is "scripts" or "all")
            {
                foreach (ScriptLookup script in lookup.Scripts.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
                {
                    text.AppendLine();
                    text.AppendLine(new string('=', 78));
                    text.AppendLine($"SCRIPT: {script.Name} | CRC32: 0x{script.StoredCrc:X8} | {script.Size} bytes");
                    text.AppendLine(new string('=', 78));
                    text.AppendLine(script.Disassembly.TrimEnd());
                    exportedScripts++;
                }
            }

            if (selectedKind is "shaders" or "all")
            {
                foreach (ShaderLookup shader in lookup.Shaders.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
                {
                    text.AppendLine();
                    text.AppendLine(new string('=', 78));
                    text.AppendLine($"SHADER: {shader.Name} | CRC32: 0x{shader.StoredCrc:X8} | {shader.Size} bytes");
                    if (!string.IsNullOrWhiteSpace(shader.EmbeddedName))
                        text.AppendLine($"Embedded name: {shader.EmbeddedName}");
                    text.AppendLine(new string('=', 78));
                    text.AppendLine(shader.StructuredText.TrimEnd());
                    exportedShaders++;
                }
            }

            if (exportedScripts == 0 && exportedShaders == 0)
                throw new InvalidDataException($"The lookup contains no records for the '{selectedKind}' export.");

            string? parent = Path.GetDirectoryName(output);
            if (string.IsNullOrEmpty(parent))
                throw new ArgumentException("Output must include a directory.", nameof(outputPath));
            Directory.CreateDirectory(parent);
            string temporary = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, text.ToString(), new UTF8Encoding(false));
                File.Move(temporary, output);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }

            Console.WriteLine($"Wrote readable text export: {output}");
            Console.WriteLine($"Scripts: {exportedScripts}; structured shaders: {exportedShaders}");
            Console.WriteLine($"Source lookup SHA-256: {lookupHash}");
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or JsonException)
        {
            Console.Error.WriteLine($"Could not export decoded text: {error.Message}");
            return 1;
        }
    }

    private static string Excerpt(string text, string query)
    {
        int index = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (index < 0) return string.Empty;
        int start = Math.Max(0, index - 64);
        int end = Math.Min(text.Length, index + query.Length + 96);
        string excerpt = text[start..end].Replace('\r', ' ').Replace('\n', ' ').Trim();
        return (start > 0 ? "…" : string.Empty) + excerpt + (end < text.Length ? "…" : string.Empty);
    }

    private static string FormatScriptFunction(ScriptFunctionLookup function)
    {
        string[] arguments = function.Arguments.Length == 0
            ? []
            : function.Arguments.Select(FormatScriptType).ToArray();
        string result = function.ReturnType == 0 ? "" : " -> " + FormatScriptType((char)function.ReturnType);
        return $"{function.Name}({string.Join(", ", arguments)}){result}";
    }

    private static string FormatScriptType(char code) => code switch
    {
        'f' => "float",
        'i' => "int",
        'm' => "matrix",
        'p' => "pointer",
        's' => "string",
        'v' => "vector",
        'r' => "resource",
        'e' => "script",
        't' => "particle type",
        'a' => "animation",
        'w' => "model",
        'h' => "shader",
        'o' => "sound",
        _ => $"type {code}"
    };

    private static IReadOnlyList<ScriptLookup> ReadScripts(
        string data,
        ScriptResourceKeyIndex resourceKeyIndex)
    {
        using FileStream file = File.OpenRead(Path.Combine(data, "scripts.arc"));
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("scripts.arc");
        var output = new List<ScriptLookup>(archive.Entries.Count);
        foreach (ArcEntry entry in archive.Entries)
        {
            using Stream payload = reader.OpenEntry(entry);
            string text = GameScriptDisassembler.Inspect(payload, entry.Name,
                resourceKeyIndex: resourceKeyIndex).Text;
            string? scriptName = GroupValue(ScriptNamePattern, text, "name");
            string[] calls = ScriptCallPattern.Matches(text).Cast<Match>()
                .Select(match => match.Groups["call"].Value.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            int stringTable = text.IndexOf("String table (", StringComparison.Ordinal);
            string[] strings = stringTable < 0 ? [] : ScriptStringPattern.Matches(text[stringTable..]).Cast<Match>()
                .Select(match => match.Groups["value"].Value.Trim())
                .ToArray();
            ScriptInitialStackString[] initialStackStrings = ScriptInitialStackStringPattern.Matches(text)
                .Cast<Match>()
                .Select(match => new ScriptInitialStackString(
                    int.Parse(match.Groups["index"].Value, NumberStyles.None, CultureInfo.InvariantCulture),
                    JsonSerializer.Deserialize<string>(match.Groups["value"].Value) ?? string.Empty))
                .ToArray();
            bool complete = !text.Contains("Partial decode", StringComparison.Ordinal);
            output.Add(new ScriptLookup(entry.Name, entry.StoredCrc, entry.Size, scriptName,
                calls, strings, initialStackStrings, complete, text));
        }
        return output;
    }

    private static ScriptFunctionCatalog ReadScriptFunctions()
    {
        const string resourceName = "Gizmo86.Core.Scripts.ScriptTables.json";
        using Stream resource = typeof(GameScriptDisassembler).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidDataException($"Embedded function table '{resourceName}' is missing.");
        using var buffer = new MemoryStream();
        resource.CopyTo(buffer);
        byte[] bytes = buffer.ToArray();
        JsonFunction[][] tables = JsonSerializer.Deserialize<JsonFunction[][]>(bytes,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("The embedded script function table is empty.");
        ScriptFunctionLookup[] functions = tables.SelectMany((table, tableIndex) =>
            table.Select((function, functionIndex) => new ScriptFunctionLookup(tableIndex, functionIndex,
                function.Name ?? "<unnamed>", function.Args is null or "0" ? "" : function.Args,
                function.ReturnType == ' ' ? 0 : function.ReturnType))).ToArray();
        string hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        return new ScriptFunctionCatalog(hash, functions);
    }

    private static IReadOnlyList<TextureLookup> ReadTextures(string data)
    {
        using FileStream file = File.OpenRead(Path.Combine(data, "textures.arc"));
        ArcArchive archive = new ArcArchiveReader(file).Read("textures.arc");
        return archive.Entries.Select(entry => new TextureLookup(entry.Name, entry.StoredCrc, entry.Size)).ToArray();
    }

    private static IReadOnlyList<CharacterRig> ReadCharacterRigs(string data)
    {
        string path = Path.Combine(data, "characte.arc");
        if (!File.Exists(path)) return [];
        using var stream = File.OpenRead(path);
        var archiveReader = new ArcArchiveReader(stream);
        ArcArchive archive = archiveReader.Read("characte.arc");
        var rigs = new List<CharacterRig>();
        foreach (ArcEntry entry in archive.Entries)
        {
            try
            {
                rigs.Add(CharacterRigReader.Read(ReadEntry(archiveReader, entry)));
            }
            catch (Exception error) when (error is ArcFormatException or InvalidDataException or
                                            EndOfStreamException or IOException or OverflowException)
            {
                // The archive can contain non-rig records; only successfully decoded rigs are relevant.
            }
        }
        return rigs;
    }

    private static IReadOnlyList<AnimationLookup> ReadAnimations(string data,
        IReadOnlyList<CharacterRig> rigs, bool rigArchivePresent)
    {
        string path = Path.Combine(data, "animatio.arc");
        if (!File.Exists(path)) return [];
        using var stream = File.OpenRead(path);
        var archiveReader = new ArcArchiveReader(stream);
        ArcArchive archive = archiveReader.Read("animatio.arc");
        var output = new List<AnimationLookup>(archive.Entries.Count);
        foreach (ArcEntry entry in archive.Entries)
        {
            AnimationRigAssociationResult? resolution = rigArchivePresent
                ? AnimationRigAssociationResolver.ResolveDetailed(entry.Name, rigs)
                : null;
            AnimationRigAssociationLookup? association = ToLookup(resolution);
            try
            {
                AnimationClipSummary summary = AnimationClipReader.ReadSummary(ReadEntry(archiveReader, entry));
                if (rigArchivePresent)
                {
                    resolution = AnimationRigAssociationResolver.ResolveDetailed(
                        entry.Name, summary.BoneChannelCount, rigs);
                    association = ToLookup(resolution);
                }
                output.Add(new AnimationLookup(entry.Name, entry.StoredCrc, entry.Size,
                    summary.DurationCandidateSeconds, summary.BoneChannelCount, summary.EventCount,
                    summary.TrailingByteCount, association, null));
            }
            catch (Exception error) when (error is ArcFormatException or InvalidDataException or EndOfStreamException or IOException or OverflowException)
            {
                output.Add(new AnimationLookup(entry.Name, entry.StoredCrc, entry.Size,
                    null, null, null, null, association, error.Message));
            }
        }
        return output;

        static AnimationRigAssociationLookup? ToLookup(AnimationRigAssociationResult? result) => result is null
            ? null
            : new AnimationRigAssociationLookup(result.Status, result.Rig?.Name, result.Rig?.Bones.Count,
                result.Candidates.Select(candidate => candidate.Name).ToArray(), result.ResolutionMethod);
    }

    private static IReadOnlyList<AudioLookup> ReadAudio(string data)
    {
        var output = new List<AudioLookup>();
        foreach (string archiveName in new[] { "samples.arc", "audiostr.arc" })
        {
            string path = Path.Combine(data, archiveName);
            if (!File.Exists(path)) continue;
            using var stream = File.OpenRead(path);
            ArcArchive archive = new ArcArchiveReader(stream).Read(archiveName);
            output.AddRange(archive.Entries.Select(entry =>
                new AudioLookup(archiveName, entry.Name, entry.StoredCrc, entry.Size)));
        }
        return output;
    }

    private static IReadOnlyList<SoundCueLookup> ReadSoundCues(string data)
    {
        string path = Path.Combine(data, "sounds.arc");
        if (!File.Exists(path)) return [];
        PcAudioResources? audioResources = PcAudioResources.Find(data);
        using var stream = File.OpenRead(path);
        var archiveReader = new ArcArchiveReader(stream);
        ArcArchive archive = archiveReader.Read("sounds.arc");
        var output = new List<SoundCueLookup>(archive.Entries.Count);
        foreach (ArcEntry entry in archive.Entries)
        {
            try
            {
                if (audioResources is null)
                    throw new InvalidDataException("PC sample/stream archives were not available for cue resolution.");
                PcAudioResource[] samples = audioResources.CueClips(ReadEntry(archiveReader, entry)).ToArray();
                output.Add(new SoundCueLookup(entry.Name, entry.StoredCrc, entry.Size,
                    samples.Select(sample => new SoundSampleLookup(sample.Name, sample.Identity, sample.Archive)).ToArray(), null));
            }
            catch (Exception error) when (error is ArcFormatException or InvalidDataException or EndOfStreamException or IOException or OverflowException)
            {
                output.Add(new SoundCueLookup(entry.Name, entry.StoredCrc, entry.Size, [], error.Message));
            }
        }
        return output;
    }

    private static byte[] ReadEntry(ArcArchiveReader reader, ArcEntry entry)
    {
        if (entry.Size > 128L * 1024 * 1024)
            throw new InvalidDataException($"Entry '{entry.Name}' exceeds the 128 MiB lookup read limit.");
        using Stream payload = reader.OpenEntry(entry);
        byte[] bytes = new byte[checked((int)entry.Size)];
        payload.ReadExactly(bytes);
        return bytes;
    }

    private static IReadOnlyList<ShaderLookup> ReadShaders(string data,
        IReadOnlyDictionary<uint, TextureLookup> textures)
    {
        using FileStream file = File.OpenRead(Path.Combine(data, "shaders.arc"));
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("shaders.arc");
        var output = new List<ShaderLookup>(archive.Entries.Count);
        foreach (ArcEntry entry in archive.Entries)
        {
            using Stream payload = reader.OpenEntry(entry);
            string text = ShaderDefinitionReader.Inspect(payload, entry.Name).Text;
            string? embeddedName = GroupValue(ShaderEmbeddedNamePattern, text, "name");
            int? layerCount = int.TryParse(GroupValue(ShaderLayerCountPattern, text, "count"), out int count)
                ? count
                : null;
            ShaderTextureLookup[] layers = ShaderTexturePattern.Matches(text).Cast<Match>()
                .Select((match, index) =>
                {
                    uint id = uint.Parse(match.Groups["id"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    return new ShaderTextureLookup(index, id,
                        id != 0 && textures.TryGetValue(id, out TextureLookup? texture) ? texture.Name : null);
                })
                .ToArray();
            output.Add(new ShaderLookup(entry.Name, entry.StoredCrc, entry.Size, embeddedName,
                layerCount, layers, text));
        }
        return output;
    }

    private static IReadOnlyList<ModelLookup> ReadModels(string data,
        IReadOnlyDictionary<uint, ShaderLookup> shaders, IReadOnlyList<CharacterRig> rigs,
        bool rigArchivePresent)
    {
        using FileStream file = File.OpenRead(Path.Combine(data, "models.arc"));
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("models.arc");
        var output = new List<ModelLookup>(archive.Entries.Count);
        foreach (ArcEntry entry in archive.Entries)
        {
            ModelRigAssociationLookup? rigAssociation = null;
            if (rigArchivePresent)
            {
                CharacterRigAssociationResult resolution = CharacterRigAssociationResolver.ResolveDetailed(entry.Name, rigs);
                rigAssociation = new ModelRigAssociationLookup(resolution.Status,
                    resolution.Association?.Kind.ToString(), resolution.Association?.Rig.Name,
                    resolution.Association?.Rig.Bones.Count,
                    resolution.Candidates.Select(candidate => candidate.Name).ToArray(), resolution.ResolutionMethod,
                    resolution.Association?.SkinPaletteOffset);
            }
            try
            {
                using Stream payload = reader.OpenEntry(entry);
                using var memory = new MemoryStream(checked((int)entry.Size));
                payload.CopyTo(memory);
                ModelSurface surface = ModelSurfaceReader.Read(memory.ToArray());
                uint[] materialIds = surface.Parts.Select(part => part.MaterialId).Distinct().Order().ToArray();
                MaterialLookup[] materials = materialIds.Select(id =>
                {
                    bool resolved = shaders.TryGetValue(id, out ShaderLookup? shader);
                    return new MaterialLookup(id, resolved ? shader!.Name : null,
                        resolved ? shader!.Layers : []);
                }).ToArray();
                SkinPaletteLookup[] skinPalettes = surface.Parts
                    .Select((part, partIndex) => part.Skinning is { } binding
                        ? new SkinPaletteLookup(partIndex, binding.BonePalette.ToArray(),
                            binding.BonePalette.Where(index => index >= 0).Distinct().Order().ToArray(),
                            part.Positions.Length, binding.VertexWeights?.Length ?? 0,
                            binding.VertexWeights is null ? "implicit-first-palette-bone" : "four-byte-per-vertex")
                        : null)
                    .OfType<SkinPaletteLookup>()
                    .ToArray();
                if (rigArchivePresent)
                {
                    int[] paletteBoneIndices = skinPalettes.SelectMany(palette => palette.ReferencedBoneIndices)
                        .Distinct().ToArray();
                    CharacterRigAssociationResult resolution =
                        CharacterRigAssociationResolver.ResolveDetailed(entry.Name, rigs, paletteBoneIndices);
                    rigAssociation = new ModelRigAssociationLookup(resolution.Status,
                        resolution.Association?.Kind.ToString(), resolution.Association?.Rig.Name,
                        resolution.Association?.Rig.Bones.Count,
                        resolution.Candidates.Select(candidate => candidate.Name).ToArray(), resolution.ResolutionMethod,
                        resolution.Association?.SkinPaletteOffset);
                }
                output.Add(new ModelLookup(entry.Name, entry.StoredCrc, entry.Size, memory.Length - surface.ParsedByteCount, surface.Name,
                    surface.Parts.Length, surface.VertexCount, surface.TriangleCount,
                    surface.Parts.Count(part => part.Skinning is not null), skinPalettes, materials, rigAssociation, null));
            }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException or OverflowException)
            {
                output.Add(new ModelLookup(entry.Name, entry.StoredCrc, entry.Size, null, null,
                    null, null, null, null, null, [], rigAssociation, error.Message));
            }
        }
        return output;
    }

    private static string? GroupValue(Regex pattern, string text, string group) =>
        pattern.Match(text) is { Success: true } match ? match.Groups[group].Value.Trim() : null;

    private static Dictionary<uint, T> UniqueByCrc<T>(IReadOnlyList<T> items) where T : IHasStoredCrc =>
        items.GroupBy(item => item.StoredCrc).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single());

    private static float[] MatrixValues(System.Numerics.Matrix4x4 matrix) =>
    [
        matrix.M11, matrix.M12, matrix.M13, matrix.M14,
        matrix.M21, matrix.M22, matrix.M23, matrix.M24,
        matrix.M31, matrix.M32, matrix.M33, matrix.M34,
        matrix.M41, matrix.M42, matrix.M43, matrix.M44
    ];

    private static ArchiveFingerprint DescribeArchive(string path)
    {
        using FileStream file = File.OpenRead(path);
        string hash = Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
        return new ArchiveFingerprint(Path.GetFileName(path), file.Length, hash);
    }

    private interface IHasStoredCrc { uint StoredCrc { get; } }
    private sealed record TextureLookup(string Name, uint StoredCrc, long Size) : IHasStoredCrc;
    private sealed record JsonFunction(string? Name, string? Args, int ReturnType);
    private sealed record ScriptFunctionLookup(int Table, int Index, string Name, string Arguments, int ReturnType);
    private sealed record ScriptFunctionCatalog(string Sha256, ScriptFunctionLookup[] Functions);
    private sealed record ShaderTextureLookup(int Layer, uint Id, string? TextureName);
    private sealed record ShaderLookup(string Name, uint StoredCrc, long Size, string? EmbeddedName,
        int? LayerCount, ShaderTextureLookup[] Layers, string StructuredText) : IHasStoredCrc;
    private sealed record MaterialLookup(uint Id, string? ShaderName, ShaderTextureLookup[] Textures);
    private sealed record RigLookup(string Name, int BoneCount, int TrailingByteCount, RigBoneLookup[] Bones);
    private sealed record RigBoneLookup(int Index, string Name, int ParentIndex, int[] Children, float[] RestPosition,
        float[] RestRotation, byte TransformFlags, float[] ReferenceMatrixRowMajor, float[] InverseReferenceMatrixRowMajor);
    private sealed record ModelLookup(string Name, uint StoredCrc, long Size, long? TrailingByteCount, string? EmbeddedName,
        int? PartCount, int? VertexCount, int? TriangleCount, int? SkinnedPartCount,
        SkinPaletteLookup[]? SkinPalettes,
        MaterialLookup[] Materials, ModelRigAssociationLookup? RigAssociation, string? DecodeError);
    private sealed record SkinPaletteLookup(int PartIndex, int[] PaletteSlots, int[] ReferencedBoneIndices,
        int VertexCount, int WeightByteCount, string WeightEncoding);
    private sealed record ModelRigAssociationLookup(string Status, string? Kind, string? RigName,
        int? RigBoneCount, string[] Candidates, string? ResolutionMethod, int? SkinPaletteOffset);
    private sealed record ScriptInitialStackString(int InitialStackIndex, string Value);
    private sealed record ScriptLookup(string Name, uint StoredCrc, long Size, string? ScriptName,
        string[] Calls, string[] Strings, ScriptInitialStackString[]? InitialStackStrings,
        bool DecodeComplete, string Disassembly);
    private sealed record AnimationLookup(string Name, uint StoredCrc, long Size,
        float? DurationCandidateSeconds, int? BoneChannelCount, int? EventCount, int? TrailingByteCount,
        AnimationRigAssociationLookup? RigAssociation,
        string? DecodeError);
    private sealed record AnimationRigAssociationLookup(string Status, string? RigName, int? RigBoneCount,
        string[] Candidates, string? ResolutionMethod = null);
    private sealed record AudioLookup(string Archive, string Name, uint StoredCrc, long Size);
    private sealed record SoundSampleLookup(string Name, uint Identity, string Archive);
    private sealed record SoundCueLookup(string Name, uint StoredCrc, long Size,
        SoundSampleLookup[] Samples, string? DecodeError);
    private sealed record ArchiveFingerprint(string Name, long Size, string Sha256);
    private sealed record LookupSummary(int Scripts, int Shaders, int Models, int Textures,
        int ScriptDecodeIssues, int ModelDecodeIssues, int Animations, int AudioResources, int SoundCues,
        int AnimationRigMatches, int AnimationRigChannelCountDisambiguated,
        int AnimationRigContainedNameChannelCount,
        int AnimationRigAmbiguous, int AnimationRigUnmatched,
        int ModelRigMatches, int ModelRigAmbiguous, int ModelRigUnmatched,
        int ScriptInitialStackStringCount);
    private sealed record AssetFunctionLookup(int SchemaVersion, DateTimeOffset GeneratedAtUtc,
        string GameDataDirectory, ArchiveFingerprint[] Archives, string ScriptFunctionTableSha256, RigLookup[]? RigCatalog,
        LookupSummary Summary, IReadOnlyList<ScriptLookup> Scripts,
        IReadOnlyList<ScriptFunctionLookup> ScriptFunctions, IReadOnlyList<ShaderLookup> Shaders,
        IReadOnlyList<ModelLookup> Models, IReadOnlyList<TextureLookup> Textures,
        IReadOnlyList<AnimationLookup> Animations, IReadOnlyList<AudioLookup> Audio,
        IReadOnlyList<SoundCueLookup> SoundCues);
}
