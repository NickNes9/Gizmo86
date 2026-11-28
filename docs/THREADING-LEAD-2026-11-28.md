# Resource prefetch and global memory lead — 2026-11-28

## Provenance

User-provided lead from a Discord discussion. It has not yet been checked against the PC executable, symbols, or runtime traces.

## Reported sequence

The discussion reportedly connects a thread stall to a resource-prefetcher thread, a global scratch buffer used by that thread, and a global memory manager. Treat each link as a hypothesis until the exact thread, buffer ownership, and allocation path are identified in the PC build.

## Evidence needed

1. Identify the prefetcher thread entry point, creation site, work queue, and shutdown/join behavior.
2. Find the scratch buffer's declaration/allocation, size and lifetime, and every reader/writer. Check whether the prefetcher and main/render threads can access it concurrently.
3. Identify the global memory manager's allocate/free paths, locks, pools, and calls made by resource loading.
4. Trace one observed stall from request through prefetch, allocation, and resource handoff. Distinguish lock contention, synchronous waiting, I/O, and allocator pressure.
5. Keep changes disabled until the responsible path is supported by build-specific evidence and a repeatable measurement.

No memory layout, thread behavior, or performance cause is confirmed by this note.
