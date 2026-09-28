namespace Gizmo86.Core.Tests;

// The tolerance for re-encoding a game-authored TXFL file, shared by the two tests that measure
// the same lossy encode: LiveTxflParityTests, which measures the codec directly, and
// LiveModPackageTests, which measures it through a package. They exist to answer different
// questions and must not be able to disagree about the answer, so the budgets live here rather
// than being copied into each test as a literal that can drift on its own.
//
// The values are measured, not chosen. On quickclaw_body the worst per-channel delta is 28 and
// the mean is 0.2921 over 196,608 RGB samples. The budgets sit above those with room to spare,
// because a DXT1 encoder's error depends on the compressor that authored the source blocks, so
// another texture may sit slightly differently. What must not move is this pair: raising a budget
// to make a red test green defeats the purpose of having one.
internal static class ReencodeBudget
{
    public const int WorstPerChannel = 32;

    public const double MeanPerChannel = 0.5;
}
