/* Pure motion bookkeeping shared with the focused native fixture. */
#ifndef GIZMO_LIVE_MOTION_RULES_H
#define GIZMO_LIVE_MOTION_RULES_H
static int BridgeJumpTrackDouble(int state, int seen)
{
    if (state == 27) return 1;
    if (state != 11) return 0;
    return seen;
}
static float BridgePogoCycleFrame(unsigned cycle, int high, float phase)
{
    return (float)(cycle % 4) * (high ? 48.0f : 28.0f) + phase;
}
#endif
