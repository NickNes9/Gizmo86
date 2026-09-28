namespace Gizmo86.Core.Tests;

// The tolerance for re-encoding a game-authored TXFL file, shared by the two tests that measure
// the same lossy encode: LiveTxflParityTests, which measures the codec directly, and
// LiveModPackageTests, which measures it through a package. They exist to answer different
// questions and must not be able to disagree about the answer, so the budgets live here rather
// than being copied into each test as a literal that can drift on its own.
//
// The values are measured, not chosen, and they were fixed *before* the measurement rather than
// after: the TXFL ticket set 32 and 0.5, and the encode then came back at 28 and 0.2921. That order
// is the point. A budget picked to make a red test green proves nothing, and this one cannot have
// been.
//
// The four levels of headroom are a tripwire against an encoder change, not slack for texture
// variation. Both call sites are hard-coded to quickclaw_body and the encode is deterministic, so
// the measured value is a fixed constant of (file x encoder) with no flakiness to absorb; any real
// change to endpoint selection moves the worst case by far more than four levels.
internal static class ReencodeBudget
{
    public const int WorstPerChannel = 32;

    public const double MeanPerChannel = 0.5;
}
