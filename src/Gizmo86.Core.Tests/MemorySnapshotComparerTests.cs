using System.IO.Compression;
using Gizmo86.Core.Memory;

namespace Gizmo86.Core.Tests;

public sealed class MemorySnapshotComparerTests
{
    [Fact]
    public void CompareReportsChangedCellsAndMemoryRangesAddedOrRemoved()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"gizmo-snapshot-diff-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string beforePath = Path.Combine(directory, "before.memory.gz");
        string afterPath = Path.Combine(directory, "after.memory.gz");
        WriteSnapshot(beforePath, (0x1000, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }),
            (0x2000, new byte[] { 9, 10, 11, 12 }));
        WriteSnapshot(afterPath, (0x1000, new byte[] { 1, 2, 0, 4, 5, 6, 7, 8 }),
            (0x3000, new byte[] { 13, 14, 15, 16 }));

        try
        {
            MemorySnapshotComparison result = MemorySnapshotComparer.Compare(
                Snapshot("before", beforePath), Snapshot("after", afterPath));

            Assert.Equal(8, result.ComparedBytes);
            Assert.Equal(1, result.ChangedCells);
            Assert.Equal(4, result.AddedBytes);
            Assert.Equal(4, result.RemovedBytes);
            MemorySnapshotChange change = Assert.Single(result.Changes);
            Assert.Equal(0x1000UL, change.Address);
            Assert.Equal("01020304", change.BeforeHex);
            Assert.Equal("01020004", change.AfterHex);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void CompareStreamsSnapshotsWithDifferentChunkBoundaries()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"gizmo-snapshot-diff-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string beforePath = Path.Combine(directory, "before.memory.gz");
        string afterPath = Path.Combine(directory, "after.memory.gz");
        WriteSnapshot(beforePath, (0x1000, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
        WriteSnapshot(afterPath, (0x1000, new byte[] { 1, 2, 3, 4 }), (0x1004, new byte[] { 5, 6, 7, 9 }));

        try
        {
            MemorySnapshotComparison result = MemorySnapshotComparer.Compare(
                Snapshot("before", beforePath), Snapshot("after", afterPath));

            Assert.Equal(8, result.ComparedBytes);
            Assert.Equal(1, result.ChangedCells);
            Assert.Equal(0, result.AddedBytes);
            Assert.Equal(0, result.RemovedBytes);
            MemorySnapshotChange change = Assert.Single(result.Changes);
            Assert.Equal(0x1004UL, change.Address);
            Assert.Equal("05060708", change.BeforeHex);
            Assert.Equal("05060709", change.AfterHex);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static MemoryWatchSnapshot Snapshot(string name, string path) => new(
        name, DateTimeOffset.UnixEpoch, 1, "Pitfall", "pitfall.exe", "fingerprint", 0x400000, 0x10000,
        0, 0, 0, 0, Path.GetDirectoryName(path)!, path, path + ".json");

    private static void WriteSnapshot(string path, params (ulong Address, byte[] Bytes)[] chunks)
    {
        using var file = File.Create(path);
        using var compressed = new GZipStream(file, CompressionLevel.Fastest);
        using var writer = new BinaryWriter(compressed);
        foreach ((ulong address, byte[] bytes) in chunks)
        {
            writer.Write(address);
            writer.Write((uint)bytes.Length);
            writer.Write(bytes);
        }
    }
}
