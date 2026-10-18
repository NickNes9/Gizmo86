using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Scripts;

/// <summary>
/// Reads the packed event-script format used by scripts.arc. This is a bounded disassembler,
/// not a source-code decompiler or an interpreter. Original payload bytes remain available in
/// the inspection Hex view and through the normal raw-asset export.
/// </summary>
public static class GameScriptDisassembler
{
    private const int MaximumPayloadLength = 16 * 1024 * 1024;
    private const uint MaximumObjectCount = 100_000;
    private const int MaximumTypeGroups = 64;
    private const int MaximumInstructions = 2_000_000;
    private const int MaximumArrayItems = 1_000_000;
    private const byte ObjectTerminator = 0xB7;

    private static readonly Dictionary<uint, string> TypeNames = BuildTypeNames();
    private static readonly Lazy<IReadOnlyList<IReadOnlyList<ScriptFunction>>> FunctionTables =
        new(ReadFunctionTables, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Creates the ordinary payload inspection, replacing its ASCII-string listing with a
    /// disassembly when the script payload validates. The normal Hex view still shows original
    /// bytes, and AssetInspection retains the original SHA-256.
    /// </summary>
    public static AssetInspection Inspect(Stream source, string entryName, CancellationToken cancellationToken = default)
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
        string text = Disassemble(bytes, entryName);
        return inspection with { Text = text };
    }

    /// <summary>Returns a readable partial disassembly or a precise rejection reason.</summary>
    public static string Disassemble(ReadOnlySpan<byte> bytes, string entryName)
    {
        var output = new StringBuilder();
        output.AppendLine("Pitfall event script · compiled data disassembly");
        output.Append("Entry: ").AppendLine(entryName);
        output.AppendLine("This is a structured disassembly, not the original editable source. Unknown data is left uninterpreted; the Hex view and raw export retain the original bytes.");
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
            output.Append("Script name: ").AppendLine(Quote(script.Name));
            output.Append("Encoded instruction words: ").Append(script.EncodedWordCount)
                .Append(" · decoded instructions: ").Append(script.Instructions.Count).AppendLine();
            output.AppendLine();
            output.AppendLine("Instructions:");
            foreach (Instruction instruction in script.Instructions)
            {
                output.Append(instruction.Index.ToString("D4", CultureInfo.InvariantCulture))
                    .Append("  @0x").Append(instruction.Offset.ToString("X8", CultureInfo.InvariantCulture))
                    .Append("  ").Append(FormatInstruction(instruction));
                output.Append("  [raw ").Append(instruction.Raw.ToString("X8", CultureInfo.InvariantCulture));
                if (instruction.ExtensionRaw is { } extension)
                    output.Append(' ').Append(extension.ToString("X8", CultureInfo.InvariantCulture));
                output.AppendLine("]");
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
            output.AppendLine("Opcode note: engine-call names come from the community function table. Opcodes 0x9–0xF are shown numerically because their meanings are not established here.");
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
                value.DisplayValue = cursor.ReadInt32("integer value").ToString(CultureInfo.InvariantCulture);
                return;
            case "ESDFloat":
                ReadScriptDataBase(ref cursor, esdBaseVersion);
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
                arg2 = arg | (extensionArg << 16);
                arg1 = (arg >> 16) & 0xFF;
            }
            else if (opcode is 7 or 8)
            {
                arg2 = arg & 0xFFFFF;
                arg1 = arg >> 20;
            }
            instructions.Add(new Instruction(instructions.Count, offset, raw, extension, opcode, arg1, arg2));
        }

        int stackCount = cursor.ReadBoundedCount("initial stack count", MaximumArrayItems);
        var stack = new uint[stackCount];
        for (int i = 0; i < stack.Length; i++) stack[i] = cursor.ReadUInt32("initial stack reference");

        int stringCount = cursor.ReadBoundedCount("string table count", MaximumArrayItems);
        var strings = new string[stringCount];
        for (int i = 0; i < strings.Length; i++) strings[i] = cursor.ReadCString("script string");

        return new ScriptPayload(name, encodedWordCount, instructions, stack, strings);
    }

    private static string FormatInstruction(Instruction instruction)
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
            7 when a == 0 => $"if-not goto #{b:D4}",
            7 when a == 1 => $"if goto #{b:D4}",
            7 => $"goto #{b:D4} (mode {a})",
            8 => FormatCall(a, b),
            4 => "unexpected GlobalExt without preceding Global",
            _ => $"unknown opcode 0x{instruction.Opcode:X} · operand 0x{(instruction.Raw >> 4):X7}"
        };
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

    private static IReadOnlyList<IReadOnlyList<ScriptFunction>> ReadFunctionTables()
    {
        const string resourceName = "Gizmo86.Core.Scripts.ScriptTables.json";
        using Stream stream = typeof(GameScriptDisassembler).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidDataException($"Embedded function table '{resourceName}' is missing.");
        JsonFunction[][] rows = JsonSerializer.Deserialize<JsonFunction[][]>(stream,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("The embedded function table is empty.");
        return rows.Select(table => (IReadOnlyList<ScriptFunction>)table.Select(row =>
        {
            string args = string.IsNullOrEmpty(row.Args) || row.Args == "0" ? "" : row.Args;
            uint returnType = row.ReturnType == ' ' ? 0u : (uint)row.ReturnType;
            return new ScriptFunction(row.Name ?? "<unnamed>", args.Select(ch => (uint)ch).ToArray(), returnType);
        }).ToArray()).ToArray();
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
    private sealed record Instruction(int Index, int Offset, uint Raw, uint? ExtensionRaw, byte Opcode, uint Arg1, uint Arg2);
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
