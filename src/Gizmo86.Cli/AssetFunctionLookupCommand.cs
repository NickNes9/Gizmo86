using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Gizmo86.Core.Archives;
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
            string[] archiveNames = ["scripts.arc", "models.arc", "shaders.arc", "textures.arc"];
            foreach (string archive in archiveNames)
                if (!File.Exists(Path.Combine(data, archive)))
                    throw new FileNotFoundException($"Required archive '{archive}' was not found in '{data}'.");

            IReadOnlyList<TextureLookup> textures = ReadTextures(data);
            Dictionary<uint, TextureLookup> uniqueTextures = UniqueByCrc(textures);
            IReadOnlyList<ShaderLookup> shaders = ReadShaders(data, uniqueTextures);
            Dictionary<uint, ShaderLookup> uniqueShaders = UniqueByCrc(shaders);
            IReadOnlyList<ModelLookup> models = ReadModels(data, uniqueShaders);
            IReadOnlyList<ScriptLookup> scripts = ReadScripts(data);
            ScriptFunctionCatalog functionCatalog = ReadScriptFunctions();
            ArchiveFingerprint[] archives = archiveNames
                .Select(name => DescribeArchive(Path.Combine(data, name))).ToArray();

            var summary = new LookupSummary(scripts.Count, shaders.Count, models.Count, textures.Count,
                scripts.Count(script => !script.DecodeComplete), models.Count(model => model.DecodeError is not null));
            var document = new AssetFunctionLookup(2, DateTimeOffset.UtcNow, data, archives,
                functionCatalog.Sha256, summary, scripts, functionCatalog.Functions, shaders, models, textures);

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
            Console.WriteLine($"Scripts: {scripts.Count} files, {functionCatalog.Functions.Length} engine signatures; " +
                $"shaders: {shaders.Count}; models: {models.Count}; textures: {textures.Count}");
            Console.WriteLine($"Decode issues: scripts={summary.ScriptDecodeIssues}, models={summary.ModelDecodeIssues}");
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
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
        if (kind is not null && !new[] { "scripts", "shaders", "models", "textures" }
                .Contains(kind, StringComparer.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"Unknown lookup category '{kind}'. Choose scripts, shaders, models, or textures.");
            return 2;
        }

        try
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            AssetFunctionLookup lookup = JsonSerializer.Deserialize<AssetFunctionLookup>(File.ReadAllText(lookupPath), options)
                ?? throw new InvalidDataException("The lookup file did not contain an asset index.");
            if (lookup.SchemaVersion != 2 || lookup.ScriptFunctions is null)
                throw new InvalidDataException("This lookup predates the script-function catalog. Rebuild it with lookup build.");
            var matches = new List<string>();

            if (Includes("scripts"))
            {
                foreach (ScriptLookup script in lookup.Scripts)
                {
                    string metadata = string.Join("\n", script.Name, script.ScriptName ?? "",
                        string.Join("\n", script.Calls), string.Join("\n", script.Strings));
                    string searchable = metadata + "\n" + script.Disassembly;
                    if (HasQuery(searchable))
                        matches.Add($"script {script.Name} [{script.ScriptName ?? "unnamed"}] | " +
                            $"calls={script.Calls.Length}, strings={script.Strings.Length} | {Excerpt(searchable, query)}");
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
                    string identity = string.Join("\n", model.Name, model.EmbeddedName ?? "", $"0x{model.StoredCrc:X8}");
                    string[] relevantMaterials = model.Materials
                        .Where(material => HasQuery(MaterialText(material)))
                        .Select(MaterialText)
                        .ToArray();
                    if (!HasQuery(identity) && relevantMaterials.Length == 0)
                        continue;
                    if (relevantMaterials.Length == 0)
                        relevantMaterials = model.Materials.Take(3).Select(MaterialText).ToArray();
                    string materialSummary = relevantMaterials.Length == 0
                        ? "no materials"
                        : string.Join("; ", relevantMaterials);
                    matches.Add($"model {model.Name} (0x{model.StoredCrc:X8}) | parts={model.PartCount?.ToString() ?? "?"}, " +
                        $"skinned={model.SkinnedPartCount?.ToString() ?? "?"} | {materialSummary}");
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

    private static IReadOnlyList<ScriptLookup> ReadScripts(string data)
    {
        using FileStream file = File.OpenRead(Path.Combine(data, "scripts.arc"));
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("scripts.arc");
        var output = new List<ScriptLookup>(archive.Entries.Count);
        foreach (ArcEntry entry in archive.Entries)
        {
            using Stream payload = reader.OpenEntry(entry);
            string text = GameScriptDisassembler.Inspect(payload, entry.Name).Text;
            string? scriptName = GroupValue(ScriptNamePattern, text, "name");
            string[] calls = ScriptCallPattern.Matches(text).Cast<Match>()
                .Select(match => match.Groups["call"].Value.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            int stringTable = text.IndexOf("String table (", StringComparison.Ordinal);
            string[] strings = stringTable < 0 ? [] : ScriptStringPattern.Matches(text[stringTable..]).Cast<Match>()
                .Select(match => match.Groups["value"].Value.Trim())
                .ToArray();
            bool complete = !text.Contains("Partial decode", StringComparison.Ordinal);
            output.Add(new ScriptLookup(entry.Name, entry.StoredCrc, entry.Size, scriptName,
                calls, strings, complete, text));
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
        IReadOnlyDictionary<uint, ShaderLookup> shaders)
    {
        using FileStream file = File.OpenRead(Path.Combine(data, "models.arc"));
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("models.arc");
        var output = new List<ModelLookup>(archive.Entries.Count);
        foreach (ArcEntry entry in archive.Entries)
        {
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
                output.Add(new ModelLookup(entry.Name, entry.StoredCrc, entry.Size, surface.Name,
                    surface.Parts.Length, surface.VertexCount, surface.TriangleCount,
                    surface.Parts.Count(part => part.Skinning is not null), materials, null));
            }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException or OverflowException)
            {
                output.Add(new ModelLookup(entry.Name, entry.StoredCrc, entry.Size, null,
                    null, null, null, null, [], error.Message));
            }
        }
        return output;
    }

    private static string? GroupValue(Regex pattern, string text, string group) =>
        pattern.Match(text) is { Success: true } match ? match.Groups[group].Value.Trim() : null;

    private static Dictionary<uint, T> UniqueByCrc<T>(IReadOnlyList<T> items) where T : IHasStoredCrc =>
        items.GroupBy(item => item.StoredCrc).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single());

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
    private sealed record ModelLookup(string Name, uint StoredCrc, long Size, string? EmbeddedName,
        int? PartCount, int? VertexCount, int? TriangleCount, int? SkinnedPartCount,
        MaterialLookup[] Materials, string? DecodeError);
    private sealed record ScriptLookup(string Name, uint StoredCrc, long Size, string? ScriptName,
        string[] Calls, string[] Strings, bool DecodeComplete, string Disassembly);
    private sealed record ArchiveFingerprint(string Name, long Size, string Sha256);
    private sealed record LookupSummary(int Scripts, int Shaders, int Models, int Textures,
        int ScriptDecodeIssues, int ModelDecodeIssues);
    private sealed record AssetFunctionLookup(int SchemaVersion, DateTimeOffset GeneratedAtUtc,
        string GameDataDirectory, ArchiveFingerprint[] Archives, string ScriptFunctionTableSha256,
        LookupSummary Summary, IReadOnlyList<ScriptLookup> Scripts,
        IReadOnlyList<ScriptFunctionLookup> ScriptFunctions, IReadOnlyList<ShaderLookup> Shaders,
        IReadOnlyList<ModelLookup> Models, IReadOnlyList<TextureLookup> Textures);
}
