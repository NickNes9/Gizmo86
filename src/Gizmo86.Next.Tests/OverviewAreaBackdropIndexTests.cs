using Xunit;

public sealed class OverviewAreaBackdropIndexTests
{
    [Theory]
    [InlineData("a04", "A")]
    [InlineData("b05", "B")]
    [InlineData("c09", "C")]
    [InlineData("s51", "S")]
    public void Single_map_set_selects_its_area(string levelId, string expected)
    {
        var index = OverviewAreaBackdropIndex.Build(
            [new OverviewLevelArea(levelId, 0x12345678, [expected])]);

        Assert.Equal(expected, index[0x12345678]);
    }

    [Theory]
    [InlineData("a55", "A", "B", "A")]
    [InlineData("b03", "A", "B", "B")]
    [InlineData("c06", "A", "C", "C")]
    [InlineData("s50", "A", "S", "S")]
    public void Multi_area_route_uses_matching_level_prefix_when_present(
        string levelId, string first, string second, string expected)
    {
        var index = OverviewAreaBackdropIndex.Build(
            [new OverviewLevelArea(levelId, 0x12345678, [first, second])]);

        Assert.Equal(expected, index[0x12345678]);
    }

    [Fact]
    public void Ambiguous_or_conflicting_levels_do_not_get_guessed()
    {
        var index = OverviewAreaBackdropIndex.Build(
        [
            new OverviewLevelArea("m05", 1, ["A", "B"]),
            new OverviewLevelArea("a04", 2, ["A"]),
            new OverviewLevelArea("b05", 2, ["B"]),
            new OverviewLevelArea("a06", 0, ["A"]),
            new OverviewLevelArea("x07", 3, ["X"])
        ]);

        Assert.Empty(index);
    }
}
