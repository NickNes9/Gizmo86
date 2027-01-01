using Gizmo86.Core.GameRuntime;
using Xunit;

namespace Gizmo86.Core.Tests;

public sealed class PcLiveAmountProfilesTests
{
    [Theory]
    [InlineData("1eef7c5ce53072068f6bb6a624f1b6a4711d6dd6f703da52d5449a38c54dcb0f")]
    [InlineData("0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7")]
    public void RetailProfilesKeepExistingHudBehavior(string hash)
    {
        Assert.True(PcLiveAmountProfiles.TryResolve(hash, out var profile));
        Assert.NotNull(profile);
        Assert.True(profile.SupportsHudRefresh);
        Assert.Empty(profile.RuntimeSignatures);
    }

    [Fact]
    public void GhidraBuildHasScopedLayoutAndRuntimeAnchors()
    {
        Assert.True(PcLiveAmountProfiles.TryResolve(
            "9488b76db09521080d5c0b7b0dbe681bd070842b9bf671b4c8fd573243c6cbea", out var profile));
        Assert.NotNull(profile);
        Assert.False(profile.SupportsHudRefresh);
        Assert.Equal(0x400000u, profile.RequiredImageBase);
        Assert.Equal(0x517034u, profile.PlayerPointerRva);
        Assert.Equal(0x4EEC58u, profile.CanteenPointerRva);
        Assert.NotEmpty(profile.RuntimeSignatures);
        Assert.All(profile.RuntimeSignatures, signature =>
        {
            Assert.NotEmpty(Convert.FromHexString(signature.Hex));
            Assert.True(signature.Rva + (uint)(signature.Hex.Length / 2) <= 0x55B000);
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("9488b76db09521080d5c0b7b0dbe681bd070842b9bf671b4c8fd573243c6cbe0")]
    public void UnknownBuildsDoNotResolve(string? hash)
    {
        Assert.False(PcLiveAmountProfiles.TryResolve(hash, out var profile));
        Assert.Null(profile);
    }
}
