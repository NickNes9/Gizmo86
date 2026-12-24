using Gizmo86.Core.Mods;
using Xunit;

namespace Gizmo86.Core.Tests;

public sealed class PositionPortalTriggerTests
{
    static readonly Guid Session = Guid.Parse("c3217088-1633-45c0-8e52-34093c9e3933");
    static PositionPortalTrigger Create() => new(new(1, 2, 3, 10, 20, 30, 5));
    static PositionPortalTrigger.Sample At(float x) => new(Session, 1, 2, false, false, x, 20, 30);

    [Fact]
    public void RequiresObservedEntryAndFiresOnlyOnce()
    {
        var trigger = Create();
        Assert.Equal(3u, trigger.DestinationLevel);
        Assert.False(trigger.Observe(At(10)));
        Assert.False(trigger.Observe(At(16)));
        Assert.True(trigger.Observe(At(15))); // Boundary is inside.
        Assert.False(trigger.Observe(At(10)));
        Assert.False(trigger.Observe(At(16)));
        Assert.False(trigger.Observe(At(10)));
        Assert.False(trigger.Observe(At(16) with { Session = Guid.NewGuid() }));
    }

    [Fact]
    public void InvalidOrOtherWorldSamplesCannotBridgeAnEntry()
    {
        var trigger = Create();
        PositionPortalTrigger.Sample[] invalid =
        [
            At(10) with { IsLoading = true },
            At(10) with { IsLoading = null },
            At(10) with { InFrontEnd = true },
            At(10) with { Level = 9 },
            At(10) with { MapWorld = 9 },
            At(10) with { X = float.NaN },
            At(10) with { Y = float.PositiveInfinity },
            At(10) with { Session = Guid.Empty }
        ];
        foreach (var sample in invalid)
        {
            Assert.False(trigger.Observe(At(16)));
            Assert.False(trigger.Observe(sample));
            Assert.False(trigger.Observe(At(10)));
        }
        Assert.False(trigger.Observe(At(16)));
        Assert.True(trigger.Observe(At(10)));
    }

    [Fact]
    public void SessionReplacementDisarmsAndAllowsOneNewEntry()
    {
        var trigger = Create();
        Assert.False(trigger.Observe(At(16)));
        Guid next = Guid.NewGuid();
        Assert.False(trigger.Observe(At(10) with { Session = next }));
        Assert.False(trigger.Observe(At(16) with { Session = next }));
        Assert.True(trigger.Observe(At(10) with { Session = next }));
        Assert.False(trigger.Observe(At(10) with { Session = next }));
        Assert.False(trigger.Observe(At(16)));
        Assert.True(trigger.Observe(At(10)));
    }

    [Fact]
    public void FailedDispatchRequiresAnotherOutsideToInsideCrossing()
    {
        var trigger = Create();
        Assert.False(trigger.Observe(At(16)));
        Assert.True(trigger.Observe(At(10)));
        trigger.RetryAfterFailedDispatch();
        Assert.False(trigger.HasFired);
        Assert.False(trigger.Observe(At(10)));
        Assert.False(trigger.Observe(At(16)));
        Assert.True(trigger.Observe(At(10)));
    }

    [Fact]
    public void InvalidDefinitionsAreRejected()
    {
        var valid = new PositionPortalTrigger.Definition(1, 2, 3, 10, 20, 30, 5);
        foreach (var definition in new[]
                 {
                     valid with { SourceLevel = 0 }, valid with { SourceMapWorld = 0 },
                     valid with { DestinationLevel = 0 }, valid with { DestinationLevel = 1 },
                     valid with { Radius = 0 }, valid with { Radius = float.NaN },
                     valid with { Z = float.PositiveInfinity }
                 })
            Assert.Throws<ArgumentException>(() => new PositionPortalTrigger(definition));
    }
}
