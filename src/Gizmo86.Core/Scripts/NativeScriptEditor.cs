using System.Buffers.Binary;
using System.Globalization;

namespace Gizmo86.Core.Scripts;

public sealed record NativeScriptInstruction(int Index, string Text, int? BranchTarget, bool CanRetarget,
    string? BranchMode = null, int? ConditionStackSlot = null, int? ConditionStackDepth = null);
public sealed record NativeScriptConstant(int Index, string Kind, string Value, IReadOnlyList<int> StackSlots);
public sealed record NativeScriptGraph(IReadOnlyList<NativeScriptInstruction> Instructions,
    IReadOnlyList<NativeScriptConstant> Constants);
public sealed record NativeScriptEdit(string Kind, int Index, string Value);

public static partial class GameScriptDisassembler
{
    /// <summary>Reads the root instruction graph and supported fixed-size operand edits.</summary>
    public static NativeScriptGraph ReadEditableGraph(byte[] bytes)
    {
        var (document, script) = ReadEditDocument(bytes);
        var byWord = script.Instructions.ToDictionary(i => (uint)i.EncodedWordIndex, i => i.Index);
        bool knownLayout = script.Instructions.All(i => i.Opcode is 0 or 1 or 2 or 3 or 5 or 6 or 7 or 8);
        var incoming = knownLayout ? AnalyzeIncomingStacks(script, document) : null;
        return new NativeScriptGraph(script.Instructions.Select(i =>
        {
            int? target = i.Opcode == 7 && byWord.TryGetValue(i.Arg2, out int destination) ? destination : null;
            bool conditional = knownLayout && i.Opcode == 7 && i.Arg1 <= 1;
            int? depth = i.Opcode == 6 && incoming?[i.Index] is { IsValid: true } state &&
                i.Arg1 > 0 && i.Arg1 <= state.Stack.Count ? state.Stack.Count : null;
            return new NativeScriptInstruction(i.Index, FormatInstruction(i, script), target,
                conditional && target.HasValue,
                conditional && (target.HasValue || i.Arg2 == (uint)script.EncodedWordCount)
                    ? i.Arg1 == 0 ? "if-not" : "if" : null,
                depth.HasValue ? (int)i.Arg1 : null, depth);
        }).ToArray(), ReadConstants(document, script));
    }

    /// <summary>Edits existing operands in place; no instruction or serialized object can be resized.</summary>
    public static byte[] ApplyEdits(byte[] original, IReadOnlyList<NativeScriptEdit> edits)
    {
        ValidateEditList(edits);
        var (document, script) = ReadEditDocument(original);
        var graph = ReadEditableGraph(original);
        var constants = graph.Constants.ToDictionary(i => i.Index);
        byte[] result = original.ToArray();
        foreach (var edit in edits)
        {
            if (edit.Kind == "branch-target")
            {
                if (edit.Index >= graph.Instructions.Count || !graph.Instructions[edit.Index].CanRetarget ||
                    !int.TryParse(edit.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int target) ||
                    target < 0 || target >= script.Instructions.Count ||
                    script.Instructions[target].EncodedWordIndex > 0xFFFFF)
                    throw new InvalidDataException("Branch edit requires an existing conditional and decoded destination instruction.");
                var instruction = script.Instructions[edit.Index];
                uint raw = BinaryPrimitives.ReadUInt32LittleEndian(result.AsSpan(instruction.Offset, 4));
                raw = (raw & 0xFF00000Fu) | ((uint)script.Instructions[target].EncodedWordIndex << 4);
                BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(instruction.Offset, 4), raw);
            }
            else if (edit.Kind == "condition-slot")
            {
                if (edit.Index >= graph.Instructions.Count ||
                    graph.Instructions[edit.Index].ConditionStackDepth is not int depth ||
                    !int.TryParse(edit.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int slot) ||
                    slot < 1 || slot > depth)
                    throw new InvalidDataException("Condition slot requires a proven stack depth and a one-based slot within it.");
                var instruction = script.Instructions[edit.Index];
                BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(instruction.Offset, 4), ((uint)slot << 4) | 6u);
            }
            else if (edit.Kind == "branch-mode")
            {
                if (edit.Index >= graph.Instructions.Count || graph.Instructions[edit.Index].BranchMode is null ||
                    edit.Value is not ("if" or "if-not"))
                    throw new InvalidDataException("Branch condition requires an existing supported conditional and if or if-not.");
                var instruction = script.Instructions[edit.Index];
                uint raw = BinaryPrimitives.ReadUInt32LittleEndian(result.AsSpan(instruction.Offset, 4));
                raw = (raw & 0x00FFFFFFu) | (edit.Value == "if" ? 0x01000000u : 0);
                BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(instruction.Offset, 4), raw);
            }
            else
            {
                if (!constants.TryGetValue(edit.Index, out var constant) || constant.Kind != edit.Kind)
                    throw new InvalidDataException("Constant edit requires an initial stack scalar of the matching native type.");
                int offset = document.Objects[edit.Index].ScalarOffset!.Value;
                if (edit.Kind == "int" && int.TryParse(edit.Value, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out int integer))
                    BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(offset, 4), integer);
                else if (edit.Kind == "float" && float.TryParse(edit.Value, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out float real) && float.IsFinite(real))
                    BinaryPrimitives.WriteSingleLittleEndian(result.AsSpan(offset, 4), real);
                else throw new InvalidDataException("Enter a finite float or signed 32-bit integer in invariant notation.");
            }
        }
        _ = ReadEditDocument(result);
        if (edits.Any(e => e.Kind == "condition-slot"))
        {
            var updated = ReadEditableGraph(result);
            foreach (var edit in edits.Where(e => e.Kind == "condition-slot"))
                if (updated.Instructions[edit.Index].ConditionStackSlot is null)
                    throw new InvalidDataException("Edited control flow no longer proves the condition stack slot.");
        }
        return result;
    }

    internal static void ValidateEditList(IReadOnlyList<NativeScriptEdit> edits)
    {
        if (edits.Count is < 1 or > 64 || edits.Any(e => e is null || e.Index < 0 ||
            e.Kind is not ("branch-target" or "branch-mode" or "condition-slot" or "int" or "float") || e.Value is not { Length: > 0 and <= 64 }) ||
            edits.Select(e => (Kind: e.Kind is "int" or "float" ? "scalar" : e.Kind, e.Index)).Distinct().Count() != edits.Count)
            throw new InvalidDataException("Expected 1–64 unique native script operand edits.");
    }

    internal static IEnumerable<(int Offset, int Length)> ChangedEditComponents(byte[] original, byte[] edited)
    {
        if (original.Length != edited.Length) throw new InvalidDataException("Script length cannot change.");
        var (document, script) = ReadEditDocument(original);
        var graph = ReadEditableGraph(original);
        var edits = new List<NativeScriptEdit>();
        var ranges = new List<(int, int)>();
        var targetByWord = script.Instructions.ToDictionary(i => (uint)i.EncodedWordIndex, i => i.Index);
        foreach (var node in graph.Instructions.Where(i => i.BranchMode is not null))
        {
            var instruction = script.Instructions[node.Index];
            int offset = instruction.Offset;
            if (original.AsSpan(offset, 4).SequenceEqual(edited.AsSpan(offset, 4))) continue;
            uint word = BinaryPrimitives.ReadUInt32LittleEndian(edited.AsSpan(offset, 4));
            uint targetWord = (word >> 4) & 0xFFFFF;
            if (targetWord != instruction.Arg2)
            {
                if (!node.CanRetarget || !targetByWord.TryGetValue(targetWord, out int target))
                    throw new InvalidDataException("Invalid edited branch destination.");
                edits.Add(new("branch-target", node.Index, target.ToString(CultureInfo.InvariantCulture)));
            }
            uint mode = word >> 24;
            if (mode != instruction.Arg1)
            {
                if (mode > 1) throw new InvalidDataException("Invalid edited branch condition.");
                edits.Add(new("branch-mode", node.Index, mode == 0 ? "if-not" : "if"));
            }
            ranges.Add((offset, 4));
        }
        foreach (var node in graph.Instructions.Where(i => i.ConditionStackSlot.HasValue))
        {
            int offset = script.Instructions[node.Index].Offset;
            if (original.AsSpan(offset, 4).SequenceEqual(edited.AsSpan(offset, 4))) continue;
            uint word = BinaryPrimitives.ReadUInt32LittleEndian(edited.AsSpan(offset, 4));
            if ((word & 0xFu) != 6 || (word >> 4) > int.MaxValue)
                throw new InvalidDataException("Invalid edited condition slot.");
            edits.Add(new("condition-slot", node.Index, (word >> 4).ToString(CultureInfo.InvariantCulture)));
            ranges.Add((offset, 4));
        }
        foreach (var constant in graph.Constants)
        {
            int offset = document.Objects[constant.Index].ScalarOffset!.Value;
            if (original.AsSpan(offset, 4).SequenceEqual(edited.AsSpan(offset, 4))) continue;
            string value = constant.Kind == "int"
                ? BinaryPrimitives.ReadInt32LittleEndian(edited.AsSpan(offset, 4)).ToString(CultureInfo.InvariantCulture)
                : BinaryPrimitives.ReadSingleLittleEndian(edited.AsSpan(offset, 4)).ToString("R", CultureInfo.InvariantCulture);
            edits.Add(new(constant.Kind, constant.Index, value));
            ranges.Add((offset, 4));
        }
        byte[] rebuilt = edits.Count == 0 ? original : ApplyEdits(original, edits);
        if (!rebuilt.AsSpan().SequenceEqual(edited)) throw new InvalidDataException("Unsupported native script byte change.");
        return ranges;
    }

    static (ScriptDocument Document, ScriptPayload Script) ReadEditDocument(byte[] bytes)
    {
        if (bytes.Length is < 1 or > MaximumPayloadLength)
            throw new InvalidDataException("Script payload exceeds the edit budget.");
        try
        {
            ScriptDocument document = Parse(bytes);
            if (document.TrailingByteCount != 0 || document.RootObjectIndex >= document.Objects.Count ||
                document.Objects[(int)document.RootObjectIndex].Script is not ScriptPayload script ||
                script.InitialStack.Any(reference => reference > document.Objects.Count))
                throw new InvalidDataException("Native edits require a complete supported root script and valid object references.");
            return (document, script);
        }
        catch (DecodeException ex) { throw new InvalidDataException($"Incomplete script at 0x{ex.Offset:X}: {ex.Message}", ex); }
    }

    static NativeScriptConstant[] ReadConstants(ScriptDocument document, ScriptPayload script) => script.InitialStack
        .Select((reference, slot) => (Reference: reference, Slot: slot))
        .Where(item => item.Reference != 0)
        .GroupBy(item => (int)item.Reference - 1)
        .Where(group => document.Objects[group.Key].ScalarOffset.HasValue)
        .Select(group =>
        {
            StoredObject value = document.Objects[group.Key];
            return new NativeScriptConstant(group.Key, value.TypeName == "ESDInt" ? "int" : "float",
                value.DisplayValue, group.Select(item => item.Slot).ToArray());
        }).ToArray();
}
