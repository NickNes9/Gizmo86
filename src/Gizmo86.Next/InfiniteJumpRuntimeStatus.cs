internal static class InfiniteJumpRuntimeStatus
{
    internal static string FormatChannel(bool gameDetected, bool channelAvailable, int channelMagic, int expectedMagic)
    {
        if (!gameDetected) return "Unavailable";
        if (!channelAvailable) return "Waiting for game helper";
        if (channelMagic == 0) return "Starting game helper";
        if (channelMagic != expectedMagic) return "Unsupported helper version";
        return "Waiting for player input";
    }

    internal static string Format(bool ready, bool enabled, int observedPresses, int transitionAttempts,
        int acceptedJumps, int rejectedTransitions)
    {
        if (!ready) return "Waiting for player input";
        if (!enabled) return "Inactive";
        if (acceptedJumps > 0)
            return $"Active · {acceptedJumps} extra jump{(acceptedJumps == 1 ? "" : "s")} accepted";
        if (rejectedTransitions > 0)
            return $"Active · Jump press seen · {rejectedTransitions} transition{(rejectedTransitions == 1 ? "" : "s")} rejected";
        if (observedPresses > transitionAttempts)
            return "Active · Jump press seen · waiting for the falling transition";
        return "Active · waiting for an airborne Jump press";
    }
}
