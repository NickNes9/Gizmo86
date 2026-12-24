namespace Gizmo86.Core.Tests;

public class GameFixtureTests
{
    [Fact]
    public void ConcatenationPreservesEveryPartInOrder()
    {
        var joined = ArcBytes.Concat(ArcBytes.U32(1), ArcBytes.I32(-2), ArcBytes.I64(3), ArcBytes.AsciiZ("ab"));

        Assert.Equal(new byte[] { 1, 0, 0, 0 }, joined[..4]);
        Assert.Equal("ab\0", System.Text.Encoding.ASCII.GetString(joined[^3..]));
        Assert.Equal(4 + 4 + 8 + 3, joined.Length);
    }

    [Fact]
    public void IntegersAreWrittenLittleEndian()
    {
        Assert.Equal(new byte[] { 0x04, 0x03, 0x02, 0x01 }, ArcBytes.U32(0x01020304));
        Assert.Equal(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }, ArcBytes.I32(-1));
        Assert.Equal(new byte[] { 0x01, 0, 0, 0, 0, 0, 0, 0 }, ArcBytes.I64(1));
    }

    [Fact]
    public void DiscoveryEitherFindsBothTreesOrExplainsWhyNot()
    {
        var fixture = GameFixture.Discover();

        if (fixture.Root is null)
            Assert.Contains(GameFixture.FixtureRootVariable, fixture.RootSkipReason);
        else
            Assert.Null(fixture.RootSkipReason);

        if (fixture.LooseTree is null)
            Assert.Contains(GameFixture.LooseTreeVariable, fixture.LooseTreeSkipReason);
        else
            Assert.Null(fixture.LooseTreeSkipReason);
    }

    [GameFact]
    public void LiveFixtureOpensTheRealFontsArchiveReadOnly()
    {
        var fixture = GameFixture.Discover();

        using var stream = fixture.OpenArchiveReadOnly("fonts.arc");

        Assert.True(stream.CanRead);
        Assert.False(stream.CanWrite);
        Assert.Equal(18_636, stream.Length);
    }

    [LooseTreeTheory]
    [InlineData("fonts")]
    [InlineData("textures")]
    public void TheLooseTreeExposesTheSubtreesTheHashTestsNeed(string subtree)
    {
        var fixture = GameFixture.Discover();

        Assert.NotNull(fixture.LooseTree);
        Assert.True(Directory.Exists(Path.Combine(fixture.LooseTree!, subtree)));
    }
}
