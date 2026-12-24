using Xunit;

public sealed class InfiniteJumpRuntimeStatusTests
{
    [Fact]
    public void DistinguishesMissingStartingAndUnsupportedHelperChannels()
    {
        const int expectedMagic = 0x47384A33;
        Assert.Equal("Unavailable", InfiniteJumpRuntimeStatus.FormatChannel(false, false, 0, expectedMagic));
        Assert.Equal("Waiting for game helper", InfiniteJumpRuntimeStatus.FormatChannel(true, false, 0, expectedMagic));
        Assert.Equal("Starting game helper", InfiniteJumpRuntimeStatus.FormatChannel(true, true, 0, expectedMagic));
        Assert.Equal("Unsupported helper version", InfiniteJumpRuntimeStatus.FormatChannel(true, true, 0x47384A32, expectedMagic));
        Assert.Equal("Waiting for player input", InfiniteJumpRuntimeStatus.FormatChannel(true, true, expectedMagic, expectedMagic));
    }

    [Fact]
    public void ReportsWaitingUntilThePlayerObserverIsReady()
    {
        Assert.Equal("Waiting for player input", InfiniteJumpRuntimeStatus.Format(false, true, 0, 0, 0, 0));
    }

    [Fact]
    public void DistinguishesNoAirbornePressFromAnObservedPress()
    {
        Assert.Equal("Active · waiting for an airborne Jump press",
            InfiniteJumpRuntimeStatus.Format(true, true, 0, 0, 0, 0));
        Assert.Equal("Active · Jump press seen · waiting for the falling transition",
            InfiniteJumpRuntimeStatus.Format(true, true, 1, 0, 0, 0));
    }

    [Fact]
    public void ReportsRejectedAndAcceptedTransitionsSeparately()
    {
        Assert.Equal("Active · Jump press seen · 1 transition rejected",
            InfiniteJumpRuntimeStatus.Format(true, true, 1, 1, 0, 1));
        Assert.Equal("Active · 1 extra jump accepted",
            InfiniteJumpRuntimeStatus.Format(true, true, 1, 1, 1, 0));
        Assert.Equal("Active · 2 extra jumps accepted",
            InfiniteJumpRuntimeStatus.Format(true, true, 2, 2, 2, 0));
    }

    [Fact]
    public void DisabledStateDoesNotPresentStaleCountersAsActive()
    {
        Assert.Equal("Inactive", InfiniteJumpRuntimeStatus.Format(true, false, 4, 3, 2, 1));
    }
}
