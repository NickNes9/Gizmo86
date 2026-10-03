using Gizmo86.Core.Scripts;

namespace Gizmo86.Core.Tests;

// The scripts.arc reader publishes a tag and a text judgement and nothing else. These tests say
// so: each of them fails if an invented field creeps in, which is the failure mode worth guarding
// against in a reader whose next step is a full decompilation.
//
// The tag range is measured across all 3,584 installed entries, so "the common range" is a real
// distribution rather than a round number someone picked.
public sealed class GameScriptReaderTests
{
    private static byte[] Body(int tag, params byte[] body)
    {
        var bytes = new byte[4 + body.Length];
        BitConverter.GetBytes((uint)tag).CopyTo(bytes, 0);
        body.CopyTo(bytes, 4);
        return bytes;
    }

    [Fact]
    public void ReadsTheTagFromTheFirstDword()
    {
        GameScriptEntry? entry = GameScriptReader.Read(Body(8, 1, 2, 3, 4), "b01a-intro movie");

        Assert.NotNull(entry);
        Assert.Equal(8u, entry.TypeTag);
        Assert.Equal("b01a-intro movie", entry.EntryName);
        // Length is the payload only, not the whole buffer: the tag is the reader's own framing,
        // not part of the script. A caller comparing this with the archive's stored entry size
        // needs to know that, so it is worth one line in a test.
        Assert.Equal(4, entry.Length);
        Assert.Contains("binary", entry.FormatName);
    }

    [Fact]
    public void RefusesBytesShorterThanATag()
    {
        Assert.Null(GameScriptReader.Read(new byte[3], "stub"));
        Assert.Null(GameScriptReader.Read(ReadOnlySpan<byte>.Empty, "empty"));
    }

    [Fact]
    public void TheCommonTagRangeIsOneToSixtyFour()
    {
        // Measured across the installed archive: tags 1..64 hold 3,270 of 3,584 entries, and the
        // tail runs to 462 in ones and twos. Sixty-four is where the distribution thins, not a
        // guess.
        Assert.True(GameScriptReader.Read(Body(1, 0), "x")!.TagInCommonRange);
        Assert.True(GameScriptReader.Read(Body(64, 0), "x")!.TagInCommonRange);
        Assert.False(GameScriptReader.Read(Body(65, 0), "x")!.TagInCommonRange);
        Assert.False(GameScriptReader.Read(Body(462, 0), "x")!.TagInCommonRange);
        Assert.False(GameScriptReader.Read(Body(0, 0), "x")!.TagInCommonRange);
    }

    [Fact]
    public void MostlyPrintableBodyIsCalledTextual()
    {
        Assert.True(GameScriptReader.LooksTextual("wait for harry to arrive then play"u8));
    }

    [Fact]
    public void MostlyZeroBodyIsNotCalledTextual()
    {
        // The real entries look like this: a fixed preamble of near-random dwords followed by a
        // tag-specific blob. Calling that textual would put binary into a text preview.
        byte[] binary = [0xCF, 0x1B, 0xC9, 0x52, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x8F, 0x62];

        Assert.False(GameScriptReader.LooksTextual(binary));
    }

    [Fact]
    public void AMostlyZeroBodyIsNotCalledTextualEvenWithSomeText()
    {
        // A 1-in-8 printable ratio is nowhere near a script. The threshold is three quarters and
        // this is the case that would cross it if it were lowered to "contains any text".
        var bytes = new byte[4 + 64];
        BitConverter.GetBytes(8u).CopyTo(bytes, 0);
        for (int i = 0; i < 64; i += 8) bytes[4 + i] = (byte)'A';

        Assert.False(GameScriptReader.LooksTextual(bytes));
    }

    [Fact]
    public void AnEntryWithNoBodyIsNotCalledTextual()
    {
        Assert.False(GameScriptReader.LooksTextual(Body(8)));
    }

    [Fact]
    public void TheReaderPublishesNoOpcodeOrInstructionClaims()
    {
        // A record's own members are the whole contract. If a future revision adds an opcode
        // table without the body being decoded, this fails and says so.
        string[] members = typeof(GameScriptEntry)
            .GetProperties()
            .Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            new[] { "EntryName", "FormatName", "Length", "PayloadLooksTextual", "TagInCommonRange", "TypeTag" }
                .OrderBy(n => n, StringComparer.Ordinal),
            members);
    }
}