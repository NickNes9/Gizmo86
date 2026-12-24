namespace Gizmo86.Core.Archives;

// The write-side counterpart of ArcEntry. It deliberately carries no payload bytes and no
// Offset: the writer derives offsets from the block size rather than trusting a recorded
// one, because honoring recorded offsets would let a wrong layout rule pass the parity
// test. Payload bytes arrive through the writer's openPayload accessor so that a 509 MB
// archive never has to be resident in memory.
public sealed record ArcWriteEntry(
    string Name,
    long Size,
    uint StoredCrc,
    long StoredTimestamp);
