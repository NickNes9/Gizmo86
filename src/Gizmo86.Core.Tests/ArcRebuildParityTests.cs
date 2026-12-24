using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class ArcRebuildParityTests
{
    [Fact]
    public void AHandBuiltArchiveRebuildsIdentically()
    {
        // A hand-built archive that must rebuild byte-identically has to be exactly what
        // the writer produces at blockSize 2048. The writer lays alpha at roundUp(4, 2048)
        // = 2048, beta at roundUp(2053, 2048) = 4096, and the table at 4100. The header is
        // the byte offset of the table, not of the first payload: earlier drafts put
        // U32(4096) here with a 4092 pad, pointing the reader at "alpha" itself, which
        // decodes as an entry count of 1,752,198,241 and is rejected before parity runs.
        byte[] original = ArcBytes.Concat(
            ArcBytes.U32(4100),
            new byte[2044],                       // padding to blockSize 2048, alpha at 2048
            "alpha"u8.ToArray(),
            new byte[2043],                       // padding to the second payload
            "beta"u8.ToArray(),
            ArcBytes.I32(2),
            ArcBytes.U32(0x11223344),
            ArcBytes.I32(2048),
            ArcBytes.I32(5),
            ArcBytes.AsciiZ("alpha"),
            ArcBytes.I64(99),
            ArcBytes.U32(0x55667788),
            ArcBytes.I32(4096),
            ArcBytes.I32(4),
            ArcBytes.AsciiZ("beta"),
            ArcBytes.I64(100));

        var result = ArcRebuildParity.Verify(new MemoryStream(original), blockSize: 2048);

        Assert.True(result.IsIdentical, $"first difference at {result.FirstDifference}");
        Assert.Equal(original.Length, result.OriginalLength);
        Assert.Equal(2, result.EntryCount);
        Assert.Null(result.FirstDifference);
    }

    [Fact]
    public void AnEmptyArchiveRebuildsToZeroBytes()
    {
        var result = ArcRebuildParity.Verify(new MemoryStream(), blockSize: 1);

        Assert.True(result.IsIdentical);
        Assert.Equal(0, result.EntryCount);
        Assert.Equal(0, result.OriginalLength);
    }

    [Fact]
    public void TheWrongBlockSizeIsReportedAsADifference()
    {
        // The point of the gate: a writer fed the wrong block size must not pass silently.
        // The original is a valid blockSize-64 archive: alpha at roundUp(4, 64) = 64, table
        // at 69, and the header names the table offset (69), never the payload offset. The
        // same header-field slip as the ident test would point the reader at "alpha" and
        // decode it as a billion-entry table instead of exercising the gate.
        byte[] original = ArcBytes.Concat(
            ArcBytes.U32(69),
            new byte[60],
            "alpha"u8.ToArray(),
            ArcBytes.I32(1),
            ArcBytes.U32(0),
            ArcBytes.I32(64),
            ArcBytes.I32(5),
            ArcBytes.AsciiZ("alpha"),
            ArcBytes.I64(0));

        var result = ArcRebuildParity.Verify(new MemoryStream(original), blockSize: 1);

        Assert.False(result.IsIdentical);

        // The table offset is the first thing written and it is wrong, so the gate must
        // say 0. Reporting the length boundary instead would point 30 bytes past the
        // cause and hide which change broke the file.
        Assert.Equal(0L, result.FirstDifference);
    }

    [Fact]
    public void TrailingBytesAfterTheTableAreReportedRatherThanIgnored()
    {
        // The reader stops at the end of the last record, so a file with three extra
        // bytes still parses cleanly. The gate has to notice, or a future writer could
        // pad an archive and every live parity test would still pass.
        byte[] valid = BuildValidArchive();
        byte[] withTrailer = [.. valid, 0xDE, 0xAD, 0xBE];

        var result = ArcRebuildParity.Verify(new MemoryStream(withTrailer), blockSize: 1);

        Assert.False(result.IsIdentical);
        Assert.Equal(valid.Length + 3, result.OriginalLength);
        Assert.Equal(valid.Length, result.RebuiltLength);
        Assert.Equal((long?)valid.Length, result.FirstDifference);
    }

    private static byte[] BuildValidArchive()
    {
        var payloads = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["alpha"] = "alpha"u8.ToArray(),
            ["gamma"] = "gamma"u8.ToArray(),
        };

        using var destination = new MemoryStream();
        ArcArchiveWriter.Write(
            destination,
            [new ArcWriteEntry("alpha", 5, 0, 0), new ArcWriteEntry("gamma", 5, 0, 0)],
            blockSize: 1,
            openPayload: name => new MemoryStream(payloads[name], writable: false));

        return destination.ToArray();
    }
}
