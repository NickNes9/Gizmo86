# Resource prefetch and global memory lead — 2026-11-28

## Provenance

User-provided lead from a Discord discussion. It has not yet been checked against the PC executable, symbols, or runtime traces.

## Reported sequence

The discussion reportedly connects a thread stall to a resource-prefetcher thread, a global scratch buffer used by that thread, and a global memory manager. Treat each link as a hypothesis until the exact thread, buffer ownership, and allocation path are identified in the PC build.

## Static script-level prefetch evidence — 2026-11-29

The archived PC script-call census contains **244 `PreFetchLevel(resource)` call sites across 170 distinct scripts**. Several small resources are explicitly named for neighboring directions, such as `a03-prefetch_east` and `a03-prefetch_rising_strike_north`. A decoded example, `a17-prefetch_north`, passes the `a53` level resource and prints “Prefetching a53...”. The full census is `artifacts/research/archive/2026-11-28/root-experiments/gizmo-function-census/all-calls.csv`; bounded script disassemblies and resolved call arguments are in the adjacent `fresh-lookup.json`.

This establishes a script/engine request to prefetch level resources. It does **not** establish that `PreFetchLevel` creates or owns a worker thread, nor that it uses the scratch buffer or global memory manager from the Discord report. Keep those as separate layers: script request → engine prefetch service → resource I/O/decode → allocator handoff. The census is static data from the archived PC resource corpus; it is not a runtime thread trace.

## Evidence needed

1. Identify the prefetcher thread entry point, creation site, work queue, and shutdown/join behavior.
2. Find the scratch buffer's declaration/allocation, size and lifetime, and every reader/writer. Check whether the prefetcher and main/render threads can access it concurrently.
3. Identify the global memory manager's allocate/free paths, locks, pools, and calls made by resource loading.
4. Trace one observed stall from request through prefetch, allocation, and resource handoff. Distinguish lock contention, synchronous waiting, I/O, and allocator pressure.
5. Keep changes disabled until the responsible path is supported by build-specific evidence and a repeatable measurement.

No memory layout, thread behavior, or performance cause is confirmed by this note.
