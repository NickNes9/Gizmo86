using System.Buffers.Binary;
using System.Text;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class TxflHeaderTests
{
    // Header for name "test", DXT1 64x32, subFormat 0, flags 0x490, mipmaps 0.
    private static byte[] BuildHeader(string name, ushort formatId, ushort width, ushort height,
        byte subFormat, uint flags, ushort mipmaps)
    {
        var result = new List<byte>();
        result.AddRange(new byte[] { 0x54, 0x58, 0x46, 0x4C }); // "TXFL"
        result.AddRange(Encoding.Latin1.GetBytes(name));
        result.Add(0);
        result.Add((byte)formatId); result.Add((byte)(formatId >> 8));
        result.Add((byte)width); result.Add((byte)(width >> 8));
        result.Add((byte)height); result.Add((byte)(height >> 8));
        result.Add(subFormat);
        result.AddRange(new byte[3]);
        result.Add((byte)flags); result.Add((byte)(flags >> 8)); result.Add((byte)(flags >> 16)); result.Add((byte)(flags >> 24));
        result.Add((byte)mipmaps); result.Add((byte)(mipmaps >> 8));
        result.AddRange(new byte[4]);
        result.Add(0xAA); // first payload byte: the callers assert PayloadOffset points here
        return result.ToArray();
    }

    [Fact]
    public void ParsesKnownHeader()
    {
        var (header, offset) = TxflHeader.Parse(BuildHeader("test", 0x048E, 64, 32, 0, 0x490, 0));

        Assert.Equal("test", header.Name);
        Assert.Equal(TxflPixelFormat.Dxt1, header.Format);
        Assert.Equal(64, header.Width);
        Assert.Equal(32, header.Height);
        Assert.Equal(0, header.SubFormat);
        Assert.Equal(0x490u, header.Flags);
        Assert.False(header.HasMipmaps);
        Assert.Equal(0, header.Mipmaps);
        // 4 (magic) + 5 (name+NUL) + 20 (fixed fields) = 29; payload starts at 29.
        Assert.Equal(29, offset);
    }

    [Fact]
    public void MipFlagIsReadAsBit0x20()
    {
        var (header, _) = TxflHeader.Parse(BuildHeader("m", 0x088D, 16, 16, 0, 0x000004B3, 5));
        Assert.True(header.HasMipmaps);
        Assert.Equal(5, header.Mipmaps);
    }

    [Fact]
    public void NameIsLatin1AndNulTerminated()
    {
        var bytes = new List<byte>(BuildHeader("short", 0x048E, 4, 4, 0, 0, 0));
        // "short\0" is 6 bytes; the builder wrote "test\0". Edit bytes 4..9 to "short\0".
        byte[] nameBytes = Encoding.Latin1.GetBytes("short");
        for (int i = 0; i < nameBytes.Length; i++) bytes[4 + i] = nameBytes[i];
        bytes[4 + nameBytes.Length] = 0;

        var (header, _) = TxflHeader.Parse(bytes.ToArray());
        Assert.Equal("short", header.Name);
    }

    [Theory]
    [InlineData(new byte[] { 0x4C, 0x46, 0x58, 0x54, 0x41, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 })] // "LFXT"
    public void GameCubeMagicIsRejectedWithPcMessage(byte[] source)
    {
        var error = Assert.Throws<TxflException>(() => TxflHeader.Parse(source));
        Assert.Contains("PC", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ShortHeaderThrowsTruncation()
    {
        // The 4-byte "TXFL" magic is the entire input: magic passes, then the name scan finds
        // no NUL terminator and reports it.
        var error = Assert.Throws<TxflException>(() => TxflHeader.Parse(new byte[] { 0x54, 0x58, 0x46, 0x4C }));
        Assert.Contains("NUL-terminated", error.Message);
    }

    [Fact]
    public void SourceShorterThanTheMagicThrows()
    {
        // Three bytes cannot even hold a magic, so Parse reports the magic guard rather than
        // reaching the name scan the 4-byte case above exercises.
        var error = Assert.Throws<TxflException>(() => TxflHeader.Parse(new byte[] { 0x54, 0x58, 0x46 }));
        Assert.Contains("4-byte magic", error.Message);
    }

    [Fact]
    public void TruncatedFixedFieldsThrowAfterTheName()
    {
        // "TXFL" + "test\0" is 9 bytes; ten more leaves 19, one short of the 20 fixed bytes.
        // The magic and the NUL-terminated name both pass, so the failure is the fixed-field
        // guard and not either of the two above.
        byte[] source = BuildHeader("test", 0x048E, 64, 32, 0, 0, 0).AsSpan(0, 19).ToArray();
        var error = Assert.Throws<TxflException>(() => TxflHeader.Parse(source));
        Assert.Contains("20 more bytes", error.Message);
    }

    [Fact]
    public void ParseEnforcesTheNameLengthLimit()
    {
        // Both sides of the bound are pinned, and the oversized name is all 'a' so every one
        // of its bytes clears the 0x7E scan below the length guard. The length guard is
        // therefore the only thing that can reject it, which is what makes the message
        // assertion meaningful rather than satisfied by whichever guard happened to run.
        string tooLong = new string('a', TxflHeader.MaximumNameLength + 1);
        var error = Assert.Throws<TxflException>(
            () => TxflHeader.Parse(BuildHeader(tooLong, 0x048E, 64, 32, 0, 0, 0)));
        Assert.Contains($"exceeding the maximum of {TxflHeader.MaximumNameLength}", error.Message);

        // A name of exactly the limit is accepted, proved by reading the whole name back out
        // rather than by the absence of a throw. That is the side that catches the guard being
        // tightened from ">" to ">=", which the rejection case alone would not notice.
        string atLimit = new string('b', TxflHeader.MaximumNameLength);
        var (header, _) = TxflHeader.Parse(BuildHeader(atLimit, 0x048E, 64, 32, 0, 0, 0));
        Assert.Equal(atLimit, header.Name);
    }

    [Fact]
    public void ParseRejectsNameBytesAboveTheAsciiCeiling()
    {
        // 0x7F is the first byte above the 0x7E ceiling. This name is 5 bytes, so the length
        // guard above cannot be what fires and the per-byte scan is the only candidate; the
        // message is asserted on so the fact cannot be satisfied by a different guard.
        var error = Assert.Throws<TxflException>(
            () => TxflHeader.Parse(BuildHeader("claw\u007F", 0x048E, 64, 32, 0, 0, 0)));
        Assert.Contains("non-ASCII byte 0x7F", error.Message);

        // 0x7E is accepted, so the boundary is where the guard says it is and not merely above
        // the rejected range. Read back in full to prove it was parsed, not merely tolerated.
        var (header, _) = TxflHeader.Parse(BuildHeader("claw\u007E", 0x048E, 64, 32, 0, 0, 0));
        Assert.Equal("claw\u007E", header.Name);
    }

    [Fact]
    public void SaveReproducesBytes()
    {
        byte[] original = BuildHeader("save-me", 0x048E, 128, 64, 0, 0x490, 0);
        var (header, _) = TxflHeader.Parse(original);
        byte[] saved = header.Save("save-me");
        Assert.Equal(original.AsSpan(0, original.Length - 1), saved.AsSpan());
    }
}
