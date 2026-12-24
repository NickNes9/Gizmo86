using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Scripts;

public sealed record ScriptFunctionCatalogEntry(
    int TableIndex,
    int FunctionIndex,
    string Name,
    string Signature,
    int? ScriptReferences,
    int? CallSites)
{
    public string IdText => $"Table/function {TableIndex}/{FunctionIndex}";
    public string StaticUsageText => ScriptReferences is null || CallSites is null
        ? "Static caller counts unavailable"
        : ScriptReferences == 0
            ? "No decoded script callers in this snapshot"
            : $"{ScriptReferences.Value:N0} script entries · {CallSites.Value:N0} static calls";
}

/// <summary>
/// Reads the packed event-script format used by scripts.arc. This is a bounded disassembler,
/// not a source-code decompiler or an interpreter. Original payload bytes remain available in
/// the inspection Hex view and through the normal raw-asset export.
/// </summary>
public static partial class GameScriptDisassembler
{
    private const int MaximumPayloadLength = 16 * 1024 * 1024;
    private const uint MaximumObjectCount = 100_000;
    private const int MaximumTypeGroups = 64;
    private const int MaximumInstructions = 2_000_000;
    private const int MaximumArrayItems = 1_000_000;
    private const int MaximumStaticAnalysisInstructions = 4_096;
    private const int MaximumStaticAnalysisStackDepth = 1_024;
    private const byte ObjectTerminator = 0xB7;

    private static readonly Dictionary<uint, string> TypeNames = BuildTypeNames();
    private static readonly Lazy<IReadOnlyList<IReadOnlyList<ScriptFunction>>> FunctionTables =
        new(ReadFunctionTables, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<FunctionUsageSnapshot> FunctionUsage =
        new(ReadFunctionUsage, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<IReadOnlyList<ScriptFunctionCatalogEntry>> FunctionCatalog =
        new(BuildFunctionCatalog, LazyThreadSafetyMode.ExecutionAndPublication);
    private static string _embeddedFunctionTableSha256 = "";

    /// <summary>
    /// Returns every entry in the embedded PC script-VM function table. These identifiers are
    /// disassembly metadata, not native executable addresses or an invocation API.
    /// </summary>
    public static IReadOnlyList<ScriptFunctionCatalogEntry> FunctionCatalogEntries => FunctionCatalog.Value;

    /// <summary>Describes the pinned static caller snapshot and its validation state.</summary>
    public static string FunctionUsageSummaryStatusText => FunctionUsage.Value.StatusText;

    /// <summary>
    /// Creates the ordinary payload inspection, replacing its ASCII-string listing with a
    /// disassembly when the script payload validates. The normal Hex view still shows original
    /// bytes, and AssetInspection retains the original SHA-256.
    /// </summary>
    public static AssetInspection Inspect(
        Stream source,
        string entryName,
        CancellationToken cancellationToken = default,
        ScriptResourceKeyIndex? resourceKeyIndex = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[64 * 1024];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = source.Read(chunk, 0, chunk.Length);
            if (read == 0) break;
            if (buffer.Length + read > MaximumPayloadLength)
                throw new InvalidDataException($"Script payload exceeds the {MaximumPayloadLength:N0}-byte decode limit.");
            buffer.Write(chunk, 0, read);
        }

        byte[] bytes = buffer.ToArray();
        AssetInspection inspection = AssetInspection.Read(new MemoryStream(bytes, writable: false), cancellationToken);
        string text = Disassemble(bytes, entryName, resourceKeyIndex);
        return inspection with { Text = text };
    }

    /// <summary>Returns a readable partial disassembly or a precise rejection reason.</summary>
    public static string Disassemble(
        ReadOnlySpan<byte> bytes,
        string entryName,
        ScriptResourceKeyIndex? resourceKeyIndex = null)
    {
        var output = new StringBuilder();
        output.AppendLine("Pitfall event script · compiled data disassembly");
        output.Append("Entry: ").AppendLine(entryName);
        output.AppendLine("This is a structured disassembly, not the original editable source.");
        output.AppendLine("Call inputs are annotated only when a bounded static stack walk resolves the same typed values on every path; conditions are not executed.");
        output.AppendLine("Unknown data is left uninterpreted; the Hex view and raw export retain the original bytes.");
        output.AppendLine();

        try
        {
            ScriptDocument document = Parse(bytes);
            output.Append("Objects: ").Append(document.Objects.Count)
                .Append(" · type groups: ").Append(document.Groups.Count)
                .Append(" · root object: ").Append(document.RootObjectIndex)
                .AppendLine();
            output.AppendLine("Type table:");
            foreach (TypeGroup group in document.Groups)
            {
                output.Append("  ").Append(group.Hash.ToString("X8"))
                    .Append("  ").Append(group.Name)
                    .Append("  version ").Append(group.Version)
                    .Append("  count ").Append(group.Count).AppendLine();
            }
            output.AppendLine();

            if (document.RootObjectIndex >= document.Objects.Count)
            {
                output.AppendLine($"Partial decode: root object index {document.RootObjectIndex} is outside the {document.Objects.Count}-object table.");
                return output.ToString();
            }

            StoredObject root = document.Objects[(int)document.RootObjectIndex];
            if (root.Script is null)
            {
                output.Append("Partial decode: root object is ").Append(root.TypeName)
                    .AppendLine("; no ERScript instruction block was found.");
                return output.ToString();
            }

            ScriptPayload script = root.Script;
            IReadOnlyDictionary<int, IReadOnlyList<string>> callInputAnnotations =
                AnalyzeCallArguments(script, document, resourceKeyIndex);
            output.Append("Script name: ").AppendLine(Quote(script.Name));
            output.Append("Encoded instruction words: ").Append(script.EncodedWordCount)
                .Append(" · decoded instructions: ").Append(script.Instructions.Count).AppendLine();
            output.AppendLine();
            output.AppendLine("Instructions:");
            foreach (Instruction instruction in script.Instructions)
            {
                output.Append(instruction.Index.ToString("D4", CultureInfo.InvariantCulture))
                    .Append("  @0x").Append(instruction.Offset.ToString("X8", CultureInfo.InvariantCulture))
                    .Append("  ").Append(FormatInstruction(instruction, script));
                output.Append("  [raw ").Append(instruction.Raw.ToString("X8", CultureInfo.InvariantCulture));
                if (instruction.ExtensionRaw is { } extension)
                    output.Append(' ').Append(extension.ToString("X8", CultureInfo.InvariantCulture));
                if (callInputAnnotations.TryGetValue(instruction.Index, out IReadOnlyList<string>? callInputs))
                    output.Append("]  [static inputs: ").AppendJoin("; ", callInputs);
                else
                    output.Append(']');
                output.AppendLine();
            }

            if (script.InitialStack.Count > 0)
            {
                output.AppendLine();
                output.Append("Initial stack (").Append(script.InitialStack.Count).AppendLine("):" );
                for (int i = 0; i < script.InitialStack.Count; i++)
                {
                    uint reference = script.InitialStack[i];
                    output.Append("  [").Append(i.ToString("D3", CultureInfo.InvariantCulture)).Append("] ");
                    if (reference == 0)
                    {
                        output.AppendLine("null");
                        continue;
                    }
                    uint objectIndex = reference - 1;
                    if (objectIndex >= document.Objects.Count)
                    {
                        output.Append("invalid object reference ").AppendLine(reference.ToString(CultureInfo.InvariantCulture));
                        continue;
                    }
                    StoredObject value = document.Objects[(int)objectIndex];
                    output.Append(value.TypeName).Append("  ").AppendLine(value.DisplayValue);
                }
            }

            if (resourceKeyIndex is not null)
                AppendResourceKeyMatches(output, document, resourceKeyIndex);

            if (script.Strings.Count > 0)
            {
                output.AppendLine();
                output.Append("String table (").Append(script.Strings.Count).AppendLine("):" );
                for (int i = 0; i < script.Strings.Count; i++)
                    output.Append("  [").Append(i.ToString("D3", CultureInfo.InvariantCulture)).Append("] ")
                        .AppendLine(Quote(script.Strings[i]));
            }

            if (document.TrailingByteCount > 0)
            {
                output.AppendLine();
                output.Append("Uninterpreted trailing bytes: ").Append(document.TrailingByteCount)
                    .Append(" starting at 0x").Append(document.ParsedLength.ToString("X8", CultureInfo.InvariantCulture)).AppendLine();
            }
            output.AppendLine();
            output.AppendLine("Opcode note: engine-call names come from the community function table. Opcode 0xC uses Helco's reference enum label NopC only; its runtime effect is unverified. Opcodes 0x9–0xB and 0xD–0xF remain numeric.");
            return output.ToString();
        }
        catch (DecodeException error)
        {
            output.Append("Partial decode stopped at 0x").Append(error.Offset.ToString("X8", CultureInfo.InvariantCulture))
                .Append(": ").AppendLine(error.Message);
            output.AppendLine("The original payload remains available in the Hex view and raw export.");
            return output.ToString();
        }
    }

    private static void AppendResourceKeyMatches(
        StringBuilder output,
        ScriptDocument document,
        ScriptResourceKeyIndex resourceKeyIndex)
    {
        uint[] resourceKeys = document.Objects
            .Where(item => string.Equals(item.TypeName, "ESDResource", StringComparison.Ordinal))
            .Select(item => TryParseResourceKey(item.DisplayValue, out uint key) ? key : (uint?)null)
            .Where(key => key.HasValue)
            .Select(key => key!.Value)
            .Distinct()
            .Order()
            .ToArray();
        if (resourceKeys.Length == 0) return;

        output.AppendLine();
        output.AppendLine("Archive resource-key matches (exact StoredCrc equality only; VM type and call-site meaning are not inferred):");
        foreach (uint resourceKey in resourceKeys)
        {
            IReadOnlyList<string> matches = resourceKeyIndex.FindMatches(resourceKey);
            output.Append("  0x").Append(resourceKey.ToString("X8", CultureInfo.InvariantCulture)).Append(": ");
            if (matches.Count == 0)
                output.AppendLine("no exact StoredCrc match in readable ARC tables");
            else
                output.AppendJoin("; ", matches).AppendLine();
        }

        output.Append("Readable ARC tables indexed: ")
            .Append(resourceKeyIndex.ReadableArchiveCount.ToString(CultureInfo.InvariantCulture))
            .AppendLine();
        if (resourceKeyIndex.UnreadableArchives.Count > 0)
        {
            output.Append("Skipped unreadable ARC tables: ")
                .AppendJoin(", ", resourceKeyIndex.UnreadableArchives)
                .AppendLine();
        }
    }

    private static bool TryParseResourceKey(string value, out uint resourceKey)
    {
        resourceKey = 0;
        return value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(value.AsSpan(2), NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture, out resourceKey);
    }

    private static ScriptDocument Parse(ReadOnlySpan<byte> bytes)
    {
        var cursor = new ScriptCursor(bytes);
        uint objectCount = cursor.ReadUInt32("object count");
        if (objectCount is 0 or > MaximumObjectCount)
            throw cursor.Error($"object count {objectCount} is outside the supported range.");

        var groups = new List<TypeGroup>();
        uint remaining = objectCount;
        while (remaining > 0)
        {
            if (groups.Count >= MaximumTypeGroups)
                throw cursor.Error($"type table exceeds {MaximumTypeGroups} rows.");
            if (cursor.Remaining < 10)
                throw cursor.Error("type table ends before all object groups are described.");

            uint hash = cursor.ReadUInt32("type hash");
            ushort version = cursor.ReadUInt16("read version");
            uint count = cursor.ReadUInt32("type instance count");
            if (count > remaining)
                throw cursor.Error($"type {hash:X8} claims {count} instances with only {remaining} remaining.");
            string name = TypeNames.TryGetValue(hash, out string? knownName)
                ? knownName
                : $"unknown type 0x{hash:X8}";
            groups.Add(new TypeGroup(hash, version, count, name));
            remaining -= count; // Zero-count base classes are real rows and must be skipped safely.
        }

        var objects = new List<StoredObject>((int)objectCount);
        ushort esdBaseVersion = groups.FirstOrDefault(x => x.Hash == HashName("EScriptData"))?.Version ?? 0;
        for (int groupIndex = 0; groupIndex < groups.Count; groupIndex++)
        {
            TypeGroup group = groups[groupIndex];
            for (uint instance = 0; instance < group.Count; instance++)
            {
                int objectStart = cursor.Position;
                var value = new StoredObject(group.Name, group.Version, objectStart);
                ReadObject(ref cursor, group, esdBaseVersion, value);
                byte marker = cursor.ReadByte("storable terminator");
                if (marker != ObjectTerminator)
                    throw cursor.Error($"expected storable terminator 0x{ObjectTerminator:X2} after {group.Name}, found 0x{marker:X2}.");
                objects.Add(value);
            }
        }

        uint rootIndex = cursor.ReadUInt32("root object index");
        int parsedLength = cursor.Position;
        var document = new ScriptDocument(groups, objects, rootIndex, parsedLength, bytes.Length - parsedLength);
        return document;
    }

    private static void ReadObject(ref ScriptCursor cursor, TypeGroup group, ushort esdBaseVersion, StoredObject value)
    {
        switch (group.Name)
        {
            case "EStorable":
                return;
            case "EResource":
                value.DisplayValue = Quote(cursor.ReadCString("resource name"));
                return;
            case "ERScript":
                if (group.Version == 1)
                    value.Script = ReadScriptPayload(ref cursor);
                else if (group.Version == 0)
                    value.Script = ReadScriptPayload(ref cursor, hasName: false);
                else
                    throw cursor.Error($"ERScript read version {group.Version} is unsupported.");
                value.DisplayValue = Quote(value.Script.Name);
                return;
            case "EScriptData":
                ReadScriptDataBase(ref cursor, group.Version);
                value.DisplayValue = "base value";
                return;
            case "ESDResource": case "ESDAnimation": case "ESDScript": case "ESDModel":
            case "ESDSound": case "ESDShader": case "ESDParticleType":
                ReadScriptDataBase(ref cursor, esdBaseVersion);
                uint resourceId = cursor.ReadUInt32("resource id");
                value.DisplayValue = $"0x{resourceId:X8}";
                return;
            case "ESDInt":
                ReadScriptDataBase(ref cursor, esdBaseVersion);
                value.ScalarOffset = cursor.Position;
                value.DisplayValue = cursor.ReadInt32("integer value").ToString(CultureInfo.InvariantCulture);
                return;
            case "ESDFloat":
                ReadScriptDataBase(ref cursor, esdBaseVersion);
                value.ScalarOffset = cursor.Position;
                value.DisplayValue = cursor.ReadSingle("float value").ToString("R", CultureInfo.InvariantCulture);
                return;
            case "ESDString":
                ReadScriptDataBase(ref cursor, esdBaseVersion);
                value.DisplayValue = Quote(cursor.ReadCString("string value"));
                return;
            case "ESDVector":
                ReadScriptDataBase(ref cursor, esdBaseVersion);
                value.DisplayValue = $"({cursor.ReadSingle("vector x").ToString("R", CultureInfo.InvariantCulture)}, {cursor.ReadSingle("vector y").ToString("R", CultureInfo.InvariantCulture)}, {cursor.ReadSingle("vector z").ToString("R", CultureInfo.InvariantCulture)})";
                return;
            case "ESDMatrix":
                ReadScriptDataBase(ref cursor, esdBaseVersion);
                var matrix = new string[16];
                for (int i = 0; i < matrix.Length; i++)
                    matrix[i] = cursor.ReadSingle("matrix value").ToString("R", CultureInfo.InvariantCulture);
                value.DisplayValue = "[" + string.Join(", ", matrix) + "]";
                return;
            case "ESDPointer":
                ReadScriptDataBase(ref cursor, esdBaseVersion);
                value.DisplayValue = "object reference " + cursor.ReadUInt32("pointer object id").ToString(CultureInfo.InvariantCulture);
                return;
            default:
                throw cursor.Error($"no verified payload schema for {group.Name}; remaining bytes were not interpreted.");
        }
    }

    private static void ReadScriptDataBase(ref ScriptCursor cursor, ushort version)
    {
        if (version == 1)
            return;
        if (version == 0)
        {
            _ = cursor.ReadUInt32("unused EScriptData base field");
            return;
        }
        throw cursor.Error($"EScriptData base read version {version} is unsupported.");
    }

    private static ScriptPayload ReadScriptPayload(ref ScriptCursor cursor, bool hasName = true)
    {
        string name = hasName ? cursor.ReadCString("script name") : "";
        int encodedWordCount = cursor.ReadBoundedCount("instruction word count", MaximumInstructions);
        var instructions = new List<Instruction>(Math.Min(encodedWordCount, 4096));
        int wordIndex = 0;
        while (wordIndex < encodedWordCount)
        {
            int encodedWordIndex = wordIndex;
            int offset = cursor.Position;
            uint raw = cursor.ReadUInt32("instruction word");
            wordIndex++;
            byte opcode = (byte)(raw & 0xF);
            uint arg = raw >> 4;
            uint arg1 = arg;
            uint arg2 = 0;
            uint? extension = null;
            if (opcode == 3)
            {
                if (wordIndex >= encodedWordCount)
                    throw cursor.Error("global instruction is missing its extension word.");
                extension = cursor.ReadUInt32("global extension word");
                wordIndex++;
                if ((extension.Value & 0xF) != 4)
                    throw cursor.Error("global extension word does not carry the GlobalExt opcode.");
                uint extensionArg = extension.Value >> 4;
                // The first word also holds the object type. The PC VM masks it
                // out before combining the two halves of the global's key.
                arg2 = (arg & 0xFFFF) | (extensionArg << 16);
                arg1 = (arg >> 16) & 0xFF;
            }
            else if (opcode is 7 or 8)
            {
                arg2 = arg & 0xFFFFF;
                arg1 = arg >> 20;
            }
            instructions.Add(new Instruction(instructions.Count, offset, raw, extension, opcode, arg1, arg2, encodedWordIndex));
        }

        int stackCount = cursor.ReadBoundedCount("initial stack count", MaximumArrayItems);
        var stack = new uint[stackCount];
        for (int i = 0; i < stack.Length; i++) stack[i] = cursor.ReadUInt32("initial stack reference");

        int stringCount = cursor.ReadBoundedCount("string table count", MaximumArrayItems);
        var strings = new string[stringCount];
        for (int i = 0; i < strings.Length; i++) strings[i] = cursor.ReadCString("script string");

        return new ScriptPayload(name, encodedWordCount, instructions, stack, strings);
    }

    private static IReadOnlyDictionary<int, IReadOnlyList<string>> AnalyzeCallArguments(
        ScriptPayload script,
        ScriptDocument document,
        ScriptResourceKeyIndex? resourceKeyIndex)
    {
        StackAnalysisState?[]? incoming = AnalyzeIncomingStacks(script, document);
        if (incoming is null) return new Dictionary<int, IReadOnlyList<string>>();
        int instructionCount = script.Instructions.Count;
        IReadOnlyList<IReadOnlyList<ScriptFunction>> tables = FunctionTables.Value;
        var annotations = new Dictionary<int, IReadOnlyList<string>>();
        for (int index = 0; index < instructionCount; index++)
        {
            Instruction instruction = script.Instructions[index];
            StackAnalysisState? state = incoming[index];
            if (instruction.Opcode != 8 || state is not { IsValid: true } ||
                instruction.Arg1 >= tables.Count || instruction.Arg2 >= tables[(int)instruction.Arg1].Count)
                continue;

            ScriptFunction function = tables[(int)instruction.Arg1][(int)instruction.Arg2];
            if (function.ArgumentTypes.Count == 0 || state.Stack.Count < function.ArgumentTypes.Count)
                continue;

            var resolved = new string[function.ArgumentTypes.Count];
            bool allInputsKnown = true;
            for (int argumentIndex = 0; argumentIndex < function.ArgumentTypes.Count; argumentIndex++)
            {
                uint expectedType = function.ArgumentTypes[argumentIndex];
                StackAnalysisValue value = state.Stack[state.Stack.Count - 1 - argumentIndex];
                if (!value.IsKnown || value.Type != expectedType)
                {
                    allInputsKnown = false;
                    break;
                }

                resolved[argumentIndex] = $"arg{argumentIndex + 1} ({FormatDataType(expectedType)}) = {value.DisplayValue}";
                if (expectedType == 't' && resourceKeyIndex is not null &&
                    TryParseResourceKey(value.DisplayValue, out uint key))
                {
                    var names = resourceKeyIndex.FindMatches(key).Where(match =>
                        match.StartsWith("particle.arc: ", StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (names.Length != 0)
                        resolved[argumentIndex] += $" ({string.Join(", ", names)})";
                }
            }

            if (allInputsKnown)
                annotations.Add(index, Array.AsReadOnly(resolved));
        }

        return annotations;
    }

    private static StackAnalysisState?[]? AnalyzeIncomingStacks(ScriptPayload script, ScriptDocument document)
    {
        int instructionCount = script.Instructions.Count;
        if (instructionCount == 0 || instructionCount > MaximumStaticAnalysisInstructions ||
            script.InitialStack.Count > MaximumStaticAnalysisStackDepth)
            return null;

        var instructionByWord = script.Instructions.ToDictionary(
            instruction => instruction.EncodedWordIndex,
            instruction => instruction.Index);
        var incoming = new StackAnalysisState?[instructionCount];
        var queued = new bool[instructionCount];
        var pending = new Queue<int>();
        var initialStack = script.InitialStack
            .Select(reference => ResolveInitialStackValue(reference, document))
            .ToArray();
        incoming[0] = new StackAnalysisState(true, initialStack);
        pending.Enqueue(0);
        queued[0] = true;

        int maximumSteps = Math.Min(32_768, Math.Max(128, instructionCount * 8));
        int steps = 0;
        while (pending.Count > 0)
        {
            if (++steps > maximumSteps)
                return null;

            int index = pending.Dequeue();
            queued[index] = false;
            StackAnalysisState state = incoming[index]!;
            Instruction instruction = script.Instructions[index];
            if (instruction.Opcode == 7 &&
                instruction.Arg2 != (uint)script.EncodedWordCount &&
                !instructionByWord.ContainsKey((int)instruction.Arg2))
            {
                // A reachable branch that does not land on a decoded boundary leaves
                // an unknown path. Do not infer call inputs while silently dropping it.
                return null;
            }

            StackAnalysisState outgoing = ApplyStackInstruction(instruction, state);
            foreach (int successor in GetSuccessors(instruction, instructionCount, instructionByWord))
            {
                StackAnalysisState? existing = incoming[successor];
                StackAnalysisState merged = existing is null
                    ? outgoing
                    : MergeStackStates(existing, outgoing);
                if (existing is not null && StackStatesEqual(existing, merged))
                    continue;

                incoming[successor] = merged;
                if (!queued[successor])
                {
                    pending.Enqueue(successor);
                    queued[successor] = true;
                }
            }
        }

        return incoming;
    }

    private static StackAnalysisValue ResolveInitialStackValue(uint reference, ScriptDocument document)
    {
        if (reference == 0)
            return StackAnalysisValue.Unknown(0);

        uint objectIndex = reference - 1;
        if (objectIndex >= document.Objects.Count)
            return StackAnalysisValue.Unknown(0);

        StoredObject stored = document.Objects[(int)objectIndex];
        uint type = GetStoredScriptDataType(stored.TypeName);
        return type != 0 && stored.DisplayValue.Length > 0
            ? new StackAnalysisValue(type, stored.DisplayValue, true)
            : StackAnalysisValue.Unknown(type);
    }

    private static uint GetStoredScriptDataType(string typeName) => typeName switch
    {
        "ESDFloat" => (uint)'f',
        "ESDInt" => (uint)'i',
        "ESDMatrix" => (uint)'m',
        "ESDPointer" => (uint)'p',
        "ESDString" => (uint)'s',
        "ESDVector" => (uint)'v',
        "ESDResource" => (uint)'r',
        "ESDScript" => (uint)'e',
        "ESDParticleType" => (uint)'t',
        "ESDAnimation" => (uint)'a',
        "ESDModel" => (uint)'w',
        "ESDShader" => (uint)'h',
        "ESDSound" => (uint)'o',
        _ => 0
    };

    private static StackAnalysisState ApplyStackInstruction(Instruction instruction, StackAnalysisState state)
    {
        if (!state.IsValid)
            return StackAnalysisState.Invalid;

        var stack = new List<StackAnalysisValue>(state.Stack);
        switch (instruction.Opcode)
        {
            case 0: // exit
            case 7: // branch; stack is unchanged
                break;
            case 1: // copy &n, where n is counted from the top (one-based)
                if (instruction.Arg1 == 0 || instruction.Arg1 > stack.Count)
                    return StackAnalysisState.Invalid;
                stack.Add(stack[stack.Count - (int)instruction.Arg1]);
                break;
            case 2: // create
                if (instruction.Arg1 == 't')
                {
                    int localId = instruction.Index + 1;
                    // A loop can create distinct objects at the same instruction.
                    if (stack.Any(value => value.ParticleLocalId == localId))
                        return StackAnalysisState.Invalid;
                    stack.Add(StackAnalysisValue.Unknown('t') with { ParticleLocalId = localId });
                    break;
                }
                stack.Add(StackAnalysisValue.Unknown(instruction.Arg1));
                break;
            case 3: // global
                stack.Add(StackAnalysisValue.Unknown(instruction.Arg1));
                break;
            case 5: // pop
                if (instruction.Arg1 > stack.Count)
                    return StackAnalysisState.Invalid;
                stack.RemoveRange(stack.Count - (int)instruction.Arg1, (int)instruction.Arg1);
                break;
            case 6: // condition reads a stack slot into the branch flag
                if (instruction.Arg1 == 0 || instruction.Arg1 > stack.Count)
                    return StackAnalysisState.Invalid;
                break;
            case 8: // call
                IReadOnlyList<IReadOnlyList<ScriptFunction>> tables = FunctionTables.Value;
                if (instruction.Arg1 >= tables.Count || instruction.Arg2 >= tables[(int)instruction.Arg1].Count)
                    return StackAnalysisState.Invalid;
                ScriptFunction function = tables[(int)instruction.Arg1][(int)instruction.Arg2];
                int outputSlots = function.ReturnType == 0 ? 0 : 1;
                if (function.ArgumentTypes.Count + outputSlots > stack.Count)
                    return StackAnalysisState.Invalid;
                int argumentStart = stack.Count - function.ArgumentTypes.Count;
                if (instruction.Arg1 == 0 && (instruction.Arg2 is 136 or 137) &&
                    function.Name == "=" && function.ReturnType == 0 &&
                    function.ArgumentTypes.Count == 2 && function.ArgumentTypes[0] == 't' &&
                    function.ArgumentTypes[1] == (instruction.Arg2 == 136 ? 'r' : 't'))
                {
                    // The native wrappers write the source key into the destination object.
                    // Copy duplicates an object reference, so any surviving aliases get the new value.
                    var destination = stack[^1];
                    var source = stack[^2];
                    bool knownKey = destination.Type == 't' && source.Type == function.ArgumentTypes[1] &&
                        source.IsKnown && TryParseResourceKey(source.DisplayValue, out _);
                    RewriteParticleAliases(stack, argumentStart, destination.ParticleLocalId,
                        knownKey ? source.DisplayValue : null);
                }
                else
                {
                    // The exact ordinary SpawnEmitter overload traced in PC R00B reads its input.
                    bool readsParticleOnly = instruction.Arg1 == 4 && instruction.Arg2 == 2 &&
                        function.Name == "SpawnEmitter";
                    if (!readsParticleOnly)
                    {
                        for (int argument = 0; argument < function.ArgumentTypes.Count; argument++)
                        {
                            var value = stack[stack.Count - 1 - argument];
                            if (value.Type == 't' || function.ArgumentTypes[argument] == 't')
                                RewriteParticleAliases(stack, argumentStart, value.ParticleLocalId, null);
                        }
                    }
                }
                stack.RemoveRange(stack.Count - function.ArgumentTypes.Count, function.ArgumentTypes.Count);
                if (function.ReturnType != 0)
                {
                    // Native wrappers pop arguments, then write into the caller's
                    // preallocated output variable at the top of the remaining stack.
                    if (stack[^1].Type != function.ReturnType)
                        return StackAnalysisState.Invalid;
                    if (function.ReturnType == 't')
                        RewriteParticleAliases(stack, stack.Count, stack[^1].ParticleLocalId, null);
                    stack[^1] = StackAnalysisValue.Unknown(function.ReturnType);
                }
                break;
            default:
                // Unknown opcodes may change the stack; do not infer through them.
                return StackAnalysisState.Invalid;
        }

        if (stack.Count > MaximumStaticAnalysisStackDepth)
            return StackAnalysisState.Invalid;
        return new StackAnalysisState(true, stack);
    }

    private static void RewriteParticleAliases(List<StackAnalysisValue> stack, int count,
        int localId, string? resourceKey)
    {
        for (int i = 0; i < count; i++)
        {
            var value = stack[i];
            if (value.ParticleLocalId == 0 || (localId != 0 && value.ParticleLocalId != localId))
                continue;
            stack[i] = value with
            {
                DisplayValue = localId != 0 ? resourceKey ?? "" : "",
                IsKnown = localId != 0 && resourceKey is not null
            };
        }
    }

    private static IEnumerable<int> GetSuccessors(
        Instruction instruction,
        int instructionCount,
        IReadOnlyDictionary<int, int> instructionByWord)
    {
        if (instruction.Opcode == 0)
            yield break;

        if (instruction.Opcode == 7)
        {
            if (instructionByWord.TryGetValue((int)instruction.Arg2, out int target))
                yield return target;

            // Modes 0/1 are known conditional forms. For any other mode the
            // branch semantics are not established, so include fall-through too.
            if (instruction.Index + 1 < instructionCount)
                yield return instruction.Index + 1;
            yield break;
        }

        if (instruction.Index + 1 < instructionCount)
            yield return instruction.Index + 1;
    }

    private static StackAnalysisState MergeStackStates(StackAnalysisState left, StackAnalysisState right)
    {
        if (!left.IsValid || !right.IsValid || left.Stack.Count != right.Stack.Count)
            return StackAnalysisState.Invalid;

        var merged = new StackAnalysisValue[left.Stack.Count];
        for (int index = 0; index < merged.Length; index++)
        {
            StackAnalysisValue leftValue = left.Stack[index];
            StackAnalysisValue rightValue = right.Stack[index];
            merged[index] = leftValue == rightValue
                ? leftValue
                : StackAnalysisValue.Unknown(leftValue.Type == rightValue.Type ? leftValue.Type : 0) with
                {
                    ParticleLocalId = leftValue.ParticleLocalId == rightValue.ParticleLocalId
                        ? leftValue.ParticleLocalId : 0
                };
        }

        return new StackAnalysisState(true, merged);
    }

    private static bool StackStatesEqual(StackAnalysisState left, StackAnalysisState right)
    {
        if (left.IsValid != right.IsValid || left.Stack.Count != right.Stack.Count)
            return false;
        for (int index = 0; index < left.Stack.Count; index++)
            if (left.Stack[index] != right.Stack[index])
                return false;
        return true;
    }

    private static string FormatInstruction(Instruction instruction, ScriptPayload script)
    {
        uint a = instruction.Arg1;
        uint b = instruction.Arg2;
        return instruction.Opcode switch
        {
            0 => "exit",
            1 => $"copy stack[{a}]",
            2 => $"create {FormatDataType(a)}",
            3 => $"global {FormatDataType(a)} ${b:X8}",
            5 => $"pop {a}",
            6 => $"condition stack[{a}]",
            7 when a == 0 => $"if-not goto {FormatJumpTarget(b, script)}",
            7 when a == 1 => $"if goto {FormatJumpTarget(b, script)}",
            7 => $"goto {FormatJumpTarget(b, script)} (mode {a})",
            8 => FormatCall(a, b),
            4 => "unexpected GlobalExt without preceding Global",
            12 => "reference enum NopC · runtime effect unverified",
            _ => $"unknown opcode 0x{instruction.Opcode:X} · operand 0x{(instruction.Raw >> 4):X7}"
        };
    }

    private static string FormatJumpTarget(uint target, ScriptPayload script)
    {
        string word = $"word #{target.ToString("D4", CultureInfo.InvariantCulture)}";
        if (target == (uint)script.EncodedWordCount)
            return $"{word} (end of instruction stream)";
        if (target > (uint)script.EncodedWordCount)
            return $"{word} (outside instruction stream)";

        int low = 0;
        int high = script.Instructions.Count - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) >> 1);
            Instruction candidate = script.Instructions[middle];
            if ((uint)candidate.EncodedWordIndex == target)
                return $"{word} → instruction #{candidate.Index.ToString("D4", CultureInfo.InvariantCulture)}";
            if ((uint)candidate.EncodedWordIndex < target)
                low = middle + 1;
            else
                high = middle - 1;
        }

        return $"{word} (not an instruction boundary)";
    }

    private static string FormatCall(uint tableIndex, uint functionIndex)
    {
        IReadOnlyList<IReadOnlyList<ScriptFunction>> tables = FunctionTables.Value;
        if (tableIndex < tables.Count && functionIndex < tables[(int)tableIndex].Count)
        {
            ScriptFunction function = tables[(int)tableIndex][(int)functionIndex];
            string arguments = function.ArgumentTypes.Count == 0
                ? ""
                : string.Join(", ", function.ArgumentTypes.Select(FormatDataType));
            string result = function.ReturnType == 0 ? "" : " -> " + FormatDataType(function.ReturnType);
            return $"call {function.Name}({arguments}){result}  [table {tableIndex}, function {functionIndex}]";
        }
        return $"call unknown function [table {tableIndex}, function {functionIndex}]";
    }

    private static string FormatDataType(uint value) => value switch
    {
        (uint)'f' => "float",
        (uint)'i' => "int",
        (uint)'m' => "matrix",
        (uint)'p' => "pointer",
        (uint)'s' => "string",
        (uint)'v' => "vector",
        (uint)'r' => "resource",
        (uint)'e' => "script",
        (uint)'t' => "particle type",
        (uint)'a' => "animation",
        (uint)'w' => "model",
        (uint)'h' => "shader",
        (uint)'o' => "sound",
        0 => "invalid",
        _ => $"type 0x{value:X}"
    };

    private static IReadOnlyList<ScriptFunctionCatalogEntry> BuildFunctionCatalog()
    {
        IReadOnlyList<IReadOnlyList<ScriptFunction>> tables = FunctionTables.Value;
        FunctionUsageSnapshot usage = FunctionUsage.Value;
        var entries = new List<ScriptFunctionCatalogEntry>(tables.Sum(table => table.Count));
        for (int tableIndex = 0; tableIndex < tables.Count; tableIndex++)
        {
            IReadOnlyList<ScriptFunction> table = tables[tableIndex];
            for (int functionIndex = 0; functionIndex < table.Count; functionIndex++)
            {
                ScriptFunction function = table[functionIndex];
                string arguments = string.Join(", ", function.ArgumentTypes.Select(FormatDataType));
                string result = function.ReturnType == 0 ? "" : " -> " + FormatDataType(function.ReturnType);
                FunctionUsageCounts? counts = usage.ByFunction.TryGetValue(FunctionKey(tableIndex, functionIndex), out var found)
                    ? found
                    : usage.IsAvailable ? new FunctionUsageCounts(0, 0) : null;
                entries.Add(new ScriptFunctionCatalogEntry(tableIndex, functionIndex, function.Name,
                    $"{function.Name}({arguments}){result}", counts?.ScriptReferences, counts?.CallSites));
            }
        }
        return Array.AsReadOnly(entries.ToArray());
    }

    private static IReadOnlyList<IReadOnlyList<ScriptFunction>> ReadFunctionTables()
    {
        const string resourceName = "Gizmo86.Core.Scripts.ScriptTables.json";
        using Stream stream = typeof(GameScriptDisassembler).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidDataException($"Embedded function table '{resourceName}' is missing.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        byte[] bytes = buffer.ToArray();
        _embeddedFunctionTableSha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        JsonFunction[][] rows = JsonSerializer.Deserialize<JsonFunction[][]>(bytes,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("The embedded function table is empty.");
        return rows.Select(table => (IReadOnlyList<ScriptFunction>)table.Select(row =>
        {
            string args = string.IsNullOrEmpty(row.Args) || row.Args == "0" ? "" : row.Args;
            uint returnType = row.ReturnType == ' ' ? 0u : (uint)row.ReturnType;
            return new ScriptFunction(row.Name ?? "<unnamed>", args.Select(ch => (uint)ch).ToArray(), returnType);
        }).ToArray()).ToArray();
    }

    private static FunctionUsageSnapshot ReadFunctionUsage()
    {
        try
        {
            IReadOnlyList<IReadOnlyList<ScriptFunction>> tables = FunctionTables.Value;
            const string resourceName = "Gizmo86.Core.Data.pc-script-function-usage-summary.json";
            using Stream stream = typeof(GameScriptDisassembler).Assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidDataException($"Embedded usage summary '{resourceName}' is missing.");
            FunctionUsageManifest manifest = JsonSerializer.Deserialize<FunctionUsageManifest>(stream,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidDataException("The embedded function usage summary is empty.");

            int functionCount = tables.Sum(table => table.Count);
            if (manifest.SchemaVersion != 1 || manifest.SourceSchemaVersion != 19 ||
                manifest.FunctionEntries != functionCount || manifest.ScriptEntries <= 0 ||
                manifest.CalledFunctions != manifest.Functions.Length ||
                !string.Equals(manifest.ScriptFunctionTableSha256, _embeddedFunctionTableSha256,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The caller summary does not match the embedded schema-19 function table.");

            var counts = new Dictionary<long, FunctionUsageCounts>(manifest.Functions.Length);
            long callSiteTotal = 0;
            long referenceTotal = 0;
            foreach (int[] tuple in manifest.Functions)
            {
                if (tuple is not { Length: 4 })
                    throw new InvalidDataException("A function usage row does not have four fields.");
                int tableIndex = tuple[0];
                int functionIndex = tuple[1];
                int callSites = tuple[2];
                int scriptReferences = tuple[3];
                if (tableIndex < 0 || tableIndex >= tables.Count ||
                    functionIndex < 0 || functionIndex >= tables[tableIndex].Count ||
                    callSites <= 0 || scriptReferences <= 0 || scriptReferences > manifest.ScriptEntries ||
                    !counts.TryAdd(FunctionKey(tableIndex, functionIndex), new(callSites, scriptReferences)))
                    throw new InvalidDataException("The caller summary contains an invalid or duplicate function row.");
                callSiteTotal += callSites;
                referenceTotal += scriptReferences;
            }

            if (callSiteTotal != manifest.CallSites || referenceTotal != manifest.ScriptFunctionReferences ||
                manifest.CallSites <= 0 || manifest.ScriptFunctionReferences <= 0)
                throw new InvalidDataException("The caller summary totals do not match its rows.");

            string status = $"Pinned static snapshot: {manifest.CallSites:N0} decoded call sites across " +
                            $"{manifest.ScriptEntries:N0} scripts; counts are not runtime frequency. " +
                            $"scripts.arc SHA-256 {manifest.ScriptsArchiveSha256}.";
            return new FunctionUsageSnapshot(true, status, counts);
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            return new FunctionUsageSnapshot(false,
                $"Static caller counts unavailable: {exception.Message}",
                new Dictionary<long, FunctionUsageCounts>());
        }
    }

    private static long FunctionKey(int tableIndex, int functionIndex) =>
        ((long)(uint)tableIndex << 32) | (uint)functionIndex;

    private sealed record FunctionUsageManifest
    {
        public int SchemaVersion { get; init; }
        public int SourceSchemaVersion { get; init; }
        public string? ScriptsArchiveSha256 { get; init; }
        public string? ScriptFunctionTableSha256 { get; init; }
        public int ScriptEntries { get; init; }
        public int FunctionEntries { get; init; }
        public int CalledFunctions { get; init; }
        public int CallSites { get; init; }
        public int ScriptFunctionReferences { get; init; }
        public int[][] Functions { get; init; } = [];
    }

    private sealed record FunctionUsageCounts(int CallSites, int ScriptReferences);

    private sealed record FunctionUsageSnapshot(
        bool IsAvailable,
        string StatusText,
        IReadOnlyDictionary<long, FunctionUsageCounts> ByFunction);

    private sealed record StackAnalysisState(bool IsValid, IReadOnlyList<StackAnalysisValue> Stack)
    {
        public static StackAnalysisState Invalid { get; } = new(false, Array.Empty<StackAnalysisValue>());
    }

    private readonly record struct StackAnalysisValue(uint Type, string DisplayValue, bool IsKnown,
        int ParticleLocalId = 0)
    {
        public static StackAnalysisValue Unknown(uint type) => new(type, "", false);
    }

    private static Dictionary<uint, string> BuildTypeNames()
    {
        string[] names =
        [
            "EStorable", "EResource", "ERScript", "EScriptData", "ESDResource", "ESDAnimation",
            "ESDScript", "ESDModel", "ESDSound", "ESDShader", "ESDParticleType", "ESDFloat",
            "ESDVector", "ESDInt", "ESDMatrix", "ESDString", "ESDPointer"
        ];
        return names.ToDictionary(HashName, name => name);
    }

    private static uint HashName(string name)
    {
        uint hash = 0xFFFFFFFF;
        foreach (byte value in Encoding.UTF8.GetBytes(name))
        {
            hash ^= value;
            for (int bit = 0; bit < 8; bit++)
                hash = (hash >> 1) ^ ((hash & 1) == 0 ? 0u : 0xEDB88320u);
        }
        return ~hash;
    }

    private static string Quote(string value) => "\"" + value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("\r", "\\r", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal)
        .Replace("\t", "\\t", StringComparison.Ordinal)
        .Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private sealed record TypeGroup(uint Hash, ushort Version, uint Count, string Name);
    private sealed record Instruction(int Index, int Offset, uint Raw, uint? ExtensionRaw, byte Opcode, uint Arg1, uint Arg2, int EncodedWordIndex);
    private sealed record ScriptPayload(string Name, int EncodedWordCount, IReadOnlyList<Instruction> Instructions,
        IReadOnlyList<uint> InitialStack, IReadOnlyList<string> Strings);
    private sealed record ScriptDocument(IReadOnlyList<TypeGroup> Groups, IReadOnlyList<StoredObject> Objects,
        uint RootObjectIndex, int ParsedLength, int TrailingByteCount);
    private sealed class StoredObject(string typeName, ushort version, int offset)
    {
        public string TypeName { get; } = typeName;
        public ushort Version { get; } = version;
        public int Offset { get; } = offset;
        public string DisplayValue { get; set; } = "";
        public int? ScalarOffset { get; set; }
        public ScriptPayload? Script { get; set; }
    }
    private sealed record ScriptFunction(string Name, IReadOnlyList<uint> ArgumentTypes, uint ReturnType);
    private sealed record JsonFunction(string? Name, string? Args, int ReturnType);

    private ref struct ScriptCursor(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        public int Position { get; private set; }
        public int Remaining => _data.Length - Position;
        public DecodeException Error(string message) => new(Position, message);

        public byte ReadByte(string field)
        {
            Ensure(1, field);
            return _data[Position++];
        }

        public ushort ReadUInt16(string field)
        {
            Ensure(2, field);
            ushort value = BinaryPrimitives.ReadUInt16LittleEndian(_data[Position..]);
            Position += 2;
            return value;
        }

        public uint ReadUInt32(string field)
        {
            Ensure(4, field);
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(_data[Position..]);
            Position += 4;
            return value;
        }

        public int ReadInt32(string field) => unchecked((int)ReadUInt32(field));
        public float ReadSingle(string field) => BitConverter.Int32BitsToSingle(ReadInt32(field));

        public int ReadBoundedCount(string field, int maximum)
        {
            int value = ReadInt32(field);
            if (value < 0 || value > maximum)
                throw Error($"{field} {value} is outside the supported range 0..{maximum}.");
            return value;
        }

        public string ReadCString(string field)
        {
            int end = _data[Position..].IndexOf((byte)0);
            if (end < 0) throw Error($"{field} is not NUL-terminated.");
            string value = Encoding.UTF8.GetString(_data.Slice(Position, end));
            Position += end + 1;
            return value;
        }

        private void Ensure(int count, string field)
        {
            if (count < 0 || Remaining < count)
                throw Error($"not enough bytes remain for {field} (needs {count}, has {Remaining}).");
        }
    }

    private sealed class DecodeException(int offset, string message) : Exception(message)
    {
        public int Offset { get; } = offset;
    }
}
