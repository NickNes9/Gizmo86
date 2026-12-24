using System.Buffers.Binary;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Mods;
using Gizmo86.Core.Scripts;
using static Gizmo86.Core.Tests.ArcBytes;

namespace Gizmo86.Core.Tests;

public sealed class NativeScriptEditorTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("croc-native-script-").FullName;
    public void Dispose() => Directory.Delete(root, recursive: true);

    static byte[] Script()
    {
        // Serialized EScriptData base v1, ESDInt, ESDFloat and ERScript v1.
        byte[] Group(uint hash, uint count) => Concat(U32(hash), [1, 0], U32(count));
        return Concat(U32(3), Group(0x20FBD33F, 0), Group(0x56CF054E, 1),
            Group(0x4CED2E3C, 1), Group(0x1AFAC8D1, 1), I32(-23), [0xB7],
            I32(BitConverter.SingleToInt32Bits(4.5f)), [0xB7], AsciiZ("fixture"),
            U32(5), U32(0x01000037), U32(0x06900003), U32(4), U32(0), U32(0),
            U32(3), U32(1), U32(2), U32(1), U32(0), [0xB7], U32(2));
    }

    [Fact]
    public void RetargetsDecodedInstructionNotExtensionWordAndEditsTypedConstants()
    {
        byte[] original = Script();
        var graph = GameScriptDisassembler.ReadEditableGraph(original);
        Assert.Equal(4, graph.Instructions.Count);
        Assert.True(graph.Instructions[0].CanRetarget);
        Assert.Equal(2, graph.Instructions[0].BranchTarget);
        Assert.Equal(new[] { 0, 2 }, graph.Constants[0].StackSlots);
        var edits = new NativeScriptEdit[] { new("branch-target", 0, "3"), new("int", 0, "-4"), new("float", 1, "5.25") };
        byte[] modified = GameScriptDisassembler.ApplyEdits(original, edits);
        Assert.Equal(original.Length, modified.Length);
        var updated = GameScriptDisassembler.ReadEditableGraph(modified);
        Assert.Equal(3, updated.Instructions[0].BranchTarget);
        Assert.Equal("-4", updated.Constants[0].Value);
        Assert.Equal("5.25", updated.Constants[1].Value);
        int branchOffset = 4 + 40 + 10 + 8 + 4;
        Assert.Equal(0x01000047u, BinaryPrimitives.ReadUInt32LittleEndian(modified.AsSpan(branchOffset, 4)));
        Assert.Equal(Script(), original);
    }

    [Fact]
    public void ConditionSlotEditsOnlyProvenOneBasedStackOperand()
    {
        byte[] original = Script();
        int branchOffset = 4 + 40 + 10 + 8 + 4;
        int conditionOffset = branchOffset + 4;
        // Replace the fixture's two-word global with a condition and an exit.
        BinaryPrimitives.WriteUInt32LittleEndian(original.AsSpan(conditionOffset, 4), 0x26u);
        BinaryPrimitives.WriteUInt32LittleEndian(original.AsSpan(conditionOffset + 4, 4), 0u);
        var condition = GameScriptDisassembler.ReadEditableGraph(original).Instructions[1];
        Assert.Equal(2, condition.ConditionStackSlot);
        Assert.Equal(3, condition.ConditionStackDepth);
        byte[] modified = GameScriptDisassembler.ApplyEdits(original, [new("condition-slot", 1, "3")]);
        byte[] expected = original.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(expected.AsSpan(conditionOffset, 4), 0x36u);
        Assert.Equal(expected, modified);
        Assert.Equal((conditionOffset, 4), Assert.Single(GameScriptDisassembler.ChangedEditComponents(original, modified)));
        Assert.Equal(3, GameScriptDisassembler.ReadEditableGraph(modified).Instructions[1].ConditionStackSlot);
        foreach (string invalid in new[] { "0", "4", "-1", "2147483648" })
            Assert.Throws<InvalidDataException>(() => GameScriptDisassembler.ApplyEdits(original, [new("condition-slot", 1, invalid)]));
        Assert.Throws<InvalidDataException>(() => GameScriptDisassembler.ApplyEdits(original, [new("condition-slot", 0, "1")]));
        modified[conditionOffset] ^= 1;
        Assert.Throws<InvalidDataException>(() => GameScriptDisassembler.ChangedEditComponents(original, modified));
    }

    [Fact]
    public void ConditionalPolarityAndDestinationComposeInEitherOrderAsOneWord()
    {
        byte[] original = Script();
        var branch = GameScriptDisassembler.ReadEditableGraph(original).Instructions[0];
        Assert.Equal("if", branch.BranchMode);
        var mode = new NativeScriptEdit("branch-mode", 0, "if-not");
        var target = new NativeScriptEdit("branch-target", 0, "3");
        byte[] modified = GameScriptDisassembler.ApplyEdits(original, [mode, target]);
        Assert.Equal(modified, GameScriptDisassembler.ApplyEdits(original, [target, mode]));
        var updated = GameScriptDisassembler.ReadEditableGraph(modified).Instructions[0];
        Assert.Equal("if-not", updated.BranchMode);
        Assert.Equal(3, updated.BranchTarget);
        int branchOffset = 4 + 40 + 10 + 8 + 4;
        Assert.Equal(0x00000047u, BinaryPrimitives.ReadUInt32LittleEndian(modified.AsSpan(branchOffset, 4)));
        Assert.Equal((branchOffset, 4), Assert.Single(GameScriptDisassembler.ChangedEditComponents(original, modified)));
        Assert.Equal(original, GameScriptDisassembler.ApplyEdits(
            GameScriptDisassembler.ApplyEdits(original, [mode]), [new("branch-mode", 0, "if")]));

        modified[branchOffset] ^= 1;
        Assert.Throws<InvalidDataException>(() => GameScriptDisassembler.ChangedEditComponents(original, modified));
        Assert.Throws<InvalidDataException>(() => GameScriptDisassembler.ApplyEdits(original, [mode, mode]));
        Assert.Equal(Script(), original);
    }

    [Fact]
    public void ConditionalAtStreamEndSupportsPolarityButKeepsExistingDestinationRestriction()
    {
        byte[] original = Script();
        int branchOffset = 4 + 40 + 10 + 8 + 4;
        BinaryPrimitives.WriteUInt32LittleEndian(original.AsSpan(branchOffset, 4), 0x01000057u);
        var branch = GameScriptDisassembler.ReadEditableGraph(original).Instructions[0];
        Assert.Null(branch.BranchTarget);
        Assert.False(branch.CanRetarget);
        Assert.Equal("if", branch.BranchMode);
        byte[] modified = GameScriptDisassembler.ApplyEdits(original, [new("branch-mode", 0, "if-not")]);
        Assert.Equal(0x00000057u, BinaryPrimitives.ReadUInt32LittleEndian(modified.AsSpan(branchOffset, 4)));
        Assert.Equal((branchOffset, 4), Assert.Single(GameScriptDisassembler.ChangedEditComponents(original, modified)));
        BinaryPrimitives.WriteUInt32LittleEndian(original.AsSpan(branchOffset, 4), 0x02000057u);
        Assert.Null(GameScriptDisassembler.ReadEditableGraph(original).Instructions[0].BranchMode);
        Assert.Throws<InvalidDataException>(() => GameScriptDisassembler.ApplyEdits(original, [new("branch-mode", 0, "if")]));
    }

    [Fact]
    public void CopiedPcConditionalFlipsOnlyModeByte()
    {
        string? archive = Environment.GetEnvironmentVariable("GIZMO86_NATIVE_SCRIPT_ARC_FIXTURE");
        if (string.IsNullOrWhiteSpace(archive) || !File.Exists(archive))
            Assert.Skip("Set GIZMO86_NATIVE_SCRIPT_ARC_FIXTURE to a copied stock PC scripts.arc.");
        byte[] original = ArcEntryEditor.Read(archive!, "m05_bittenbinderfirstmeet");
        var branch = GameScriptDisassembler.ReadEditableGraph(original).Instructions[28];
        Assert.Equal("if-not", branch.BranchMode);
        Assert.Equal(44, branch.BranchTarget);
        Assert.Equal(0x00000307u, BinaryPrimitives.ReadUInt32LittleEndian(original.AsSpan(0xF2, 4)));
        byte[] modified = GameScriptDisassembler.ApplyEdits(original, [new("branch-mode", 28, "if")]);
        Assert.Equal(0x01000307u, BinaryPrimitives.ReadUInt32LittleEndian(modified.AsSpan(0xF2, 4)));
        byte[] expected = original.ToArray();
        expected[0xF5] = 1;
        Assert.Equal(expected, modified);
        Assert.Equal((0xF2, 4), Assert.Single(GameScriptDisassembler.ChangedEditComponents(original, modified)));
        Assert.Equal(44, GameScriptDisassembler.ReadEditableGraph(modified).Instructions[28].BranchTarget);
        Assert.Equal(original, ArcEntryEditor.Read(archive!, "m05_bittenbinderfirstmeet"));
    }

    [Theory]
    [InlineData("branch-target", 1, "2")]
    [InlineData("branch-target", 0, "4")]
    [InlineData("branch-mode", 1, "if")]
    [InlineData("branch-mode", 0, "always")]
    [InlineData("branch-mode", 0, "2")]
    [InlineData("int", 1, "3")]
    [InlineData("int", 0, "2147483648")]
    [InlineData("float", 1, "NaN")]
    [InlineData("float", 1, "Infinity")]
    [InlineData("float", 1, "5,25")]
    [InlineData("unknown", 0, "2")]
    public void RejectsUnsupportedEdits(string kind, int index, string value) =>
        Assert.Throws<InvalidDataException>(() => GameScriptDisassembler.ApplyEdits(Script(), [new(kind, index, value)]));

    [Fact]
    public void RejectsIncompleteAndDuplicateEdits()
    {
        var edit = new NativeScriptEdit("int", 0, "4");
        Assert.Throws<InvalidDataException>(() => GameScriptDisassembler.ApplyEdits(Script()[..^1], [edit]));
        Assert.Throws<InvalidDataException>(() => GameScriptDisassembler.ApplyEdits([.. Script(), 1], [edit]));
        Assert.Throws<InvalidDataException>(() => GameScriptDisassembler.ApplyEdits(Script(), [edit, edit]));
    }

    [Fact]
    public void ProjectRoundtripStagesAndRecoversScriptsAndIdenticalDatasetCopies()
    {
        byte[] original = Script();
        string arc = Path.Combine(root, "scripts.arc");
        byte[] archive = Concat(U32((uint)original.Length + 4), original, U32(1), U32(123),
            U32(4), U32((uint)original.Length), AsciiZ("event"), I64(0));
        File.WriteAllBytes(arc, archive);
        byte[] Bundle(string name, byte[] bytes) => Concat(new byte[9], U32(1), AsciiZ(name),
            AsciiZ("Scripts"), U32(1), U32(123), U32((uint)bytes.Length), U32(0), bytes);
        byte[] same = Bundle("same", original);
        byte[] variant = Bundle("variant", GameScriptDisassembler.ApplyEdits(original, [new("int", 0, "1")]));
        byte[] datasets = Concat(U32((uint)(4 + same.Length + variant.Length)), same, variant, U32(2),
            U32(11), U32(4), U32((uint)same.Length), AsciiZ("same"), I64(0),
            U32(12), U32((uint)(4 + same.Length)), U32((uint)variant.Length), AsciiZ("variant"), I64(0));
        string dataArc = Path.Combine(root, "datasets.arc");
        File.WriteAllBytes(dataArc, datasets);
        var edits = new NativeScriptEdit[] { new("branch-target", 0, "3"), new("branch-mode", 0, "if-not"), new("float", 1, "5.25") };
        using var project = new CrocProject();
        project.SetNativeScriptEdits("event", original, edits);
        string path = Path.Combine(root, "native.croc");
        project.Save(path, root, "Fixture", "Local", "Fixture", "1.0", false);
        using var reopened = CrocProject.Open(path, root);
        Assert.Equal(edits, reopened.ReadNativeScriptEdits(Assert.Single(reopened.Rows).ContributionId!));
        byte[] expected = GameScriptDisassembler.ApplyEdits(original, edits);
        Assert.Equal(expected, CrocArcDelta.ReadMergedEntry(arc, "event", [path]));
        string competingPath = Path.Combine(root, "competing.croc");
        using (var competing = new CrocProject())
        {
            competing.SetNativeScriptEdits("event", original, [new("branch-target", 0, "1")]);
            competing.Save(competingPath, root, "Competing", "Local", "Fixture", "1.0", false);
        }
        Assert.Equal(expected, CrocArcDelta.ReadMergedEntry(arc, "event", [path, competingPath]));
        byte[] competed = GameScriptDisassembler.ApplyEdits(original, [new("branch-target", 0, "1"), new("float", 1, "5.25")]);
        Assert.Equal(competed, CrocArcDelta.ReadMergedEntry(arc, "event", [competingPath, path]));
        try
        {
            ArcModSession.Prepare(root, [path]);
            Assert.Equal(expected, ArcEntryEditor.Read(arc, "event"));
            Assert.Equal(Bundle("same", expected), ArcEntryEditor.Read(dataArc, "same"));
            Assert.Equal(variant, ArcEntryEditor.Read(dataArc, "variant"));
        }
        finally { ArcModSession.Recover(root); }
        Assert.Equal(archive, File.ReadAllBytes(arc));
        Assert.Equal(datasets, File.ReadAllBytes(dataArc));
        using var wrong = new CrocProject();
        wrong.SetNativeScriptEdits("event", expected, [new("int", 0, "2")]);
        Assert.Throws<InvalidDataException>(() => wrong.Save(Path.Combine(root, "wrong.croc"), root,
            "Wrong", "Local", "Wrong", "1.0", false));
        Assert.Equal(archive, File.ReadAllBytes(arc));
    }
}
