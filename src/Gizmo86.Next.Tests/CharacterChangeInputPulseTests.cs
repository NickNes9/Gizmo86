using Xunit;

public sealed class CharacterChangeInputPulseTests
{
    [Fact]
    public async Task RefusesToSendWhenGameplayIsNotReady()
    {
        var transport = new FakeTransport();
        var pulse = new CharacterChangeInputPulse(transport);

        CharacterChangePulseResult result = await pulse.TrySendAsync(42, 0x26, gameplayReady: false);

        Assert.Equal(CharacterChangePulseResult.NotInGameplay, result);
        Assert.Empty(transport.Events);
    }

    [Fact]
    public async Task RefusesToSendWhenPitfallIsNotForeground()
    {
        var transport = new FakeTransport { Foreground = false };
        var pulse = new CharacterChangeInputPulse(transport);

        CharacterChangePulseResult result = await pulse.TrySendAsync(42, 0x26, gameplayReady: true);

        Assert.Equal(CharacterChangePulseResult.GameNotForeground, result);
        Assert.Empty(transport.Events);
    }

    [Fact]
    public async Task RefusesToInterruptAnAlreadyHeldMovementKey()
    {
        var transport = new FakeTransport { KeyHeld = true };
        var pulse = new CharacterChangeInputPulse(transport);

        CharacterChangePulseResult result = await pulse.TrySendAsync(42, 0x26, gameplayReady: true);

        Assert.Equal(CharacterChangePulseResult.MovementKeyAlreadyHeld, result);
        Assert.Empty(transport.Events);
    }

    [Fact]
    public async Task SendsConfiguredMovementTapAndAlwaysReleasesIt()
    {
        ushort? configuredUpKey = WindowsCharacterChangePulseTransport.TryGetVirtualKey(0xC8);
        Assert.NotNull(configuredUpKey);

        var transport = new FakeTransport();
        var pulse = new CharacterChangeInputPulse(transport);
        ushort virtualKey = configuredUpKey.GetValueOrDefault();
        CharacterChangePulseResult result = await pulse.TrySendAsync(42, virtualKey, gameplayReady: true);

        Assert.Equal(CharacterChangePulseResult.Sent, result);
        Assert.Equal(new[] { (virtualKey, true), (virtualKey, false) }, transport.Events);
        Assert.Equal(CharacterChangeInputPulse.KeyDownDuration, transport.WaitDuration);
    }

    [Fact]
    public async Task ReleasesMovementKeyEvenIfTheDelayFails()
    {
        var transport = new FakeTransport { FailWait = true };
        var pulse = new CharacterChangeInputPulse(transport);

        CharacterChangePulseResult result = await pulse.TrySendAsync(42, 0x26, gameplayReady: true);

        Assert.Equal(CharacterChangePulseResult.WaitFailed, result);
        Assert.Equal(new[] { ((ushort)0x26, true), ((ushort)0x26, false) }, transport.Events);
    }

    [Fact]
    public async Task ReportsFailedReleaseAfterAcceptedKeyDown()
    {
        var transport = new FakeTransport { FailKeyUp = true };
        var pulse = new CharacterChangeInputPulse(transport);

        CharacterChangePulseResult result = await pulse.TrySendAsync(42, 0x26, gameplayReady: true);

        Assert.Equal(CharacterChangePulseResult.KeyUpRejected, result);
        Assert.Equal(new[] { ((ushort)0x26, true), ((ushort)0x26, false) }, transport.Events);
    }

    sealed class FakeTransport : ICharacterChangePulseTransport
    {
        public bool Foreground { get; init; } = true;
        public bool KeyHeld { get; init; }
        public bool FailWait { get; init; }
        public bool FailKeyUp { get; init; }
        public List<(ushort Key, bool Down)> Events { get; } = [];
        public TimeSpan? WaitDuration { get; private set; }

        public bool IsTargetForeground(int processId) => Foreground;
        public bool IsKeyDown(ushort virtualKey) => KeyHeld;

        public bool SendKey(ushort virtualKey, bool down)
        {
            Events.Add((virtualKey, down));
            return !(FailKeyUp && !down);
        }

        public Task WaitAsync(TimeSpan duration)
        {
            WaitDuration = duration;
            return FailWait ? Task.FromException(new InvalidOperationException("fixture wait failure")) : Task.CompletedTask;
        }
    }
}
