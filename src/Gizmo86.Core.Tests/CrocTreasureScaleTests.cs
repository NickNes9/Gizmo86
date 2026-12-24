using Gizmo86.Core.Mods;

namespace Gizmo86.Core.Tests;

public sealed class CrocTreasureScaleTests
{
    static readonly string Hash = new('A', 64);

    [Fact]
    public void StructuredScaleRetainsPinnedLevelAndModelAcrossProjectEdits()
    {
        using var project = new CrocProject();
        project.SetTreasureScales("level01", Hash, [new("12345678", 2f, Hash)]);
        var row = Assert.Single(project.Rows);
        Assert.Equal("Native scale - playtest required", row.Status);
        Assert.Equal(Hash, Assert.Single(project.Manifest!.Contributions).OriginalSha256);
        Assert.Equal(new TreasureScale("12345678", 2f, Hash), Assert.Single(project.ReadTreasureScales(row.ContributionId!)));
        project.UpdateStructured(row.ContributionId!, $"[{{\"id\":\"12345678\",\"scale\":3,\"originalModelSha256\":\"{Hash}\"}}]");
        Assert.Equal(3f, Assert.Single(project.ReadTreasureScales(row.ContributionId!)).Scale);
        Assert.Throws<InvalidDataException>(() => project.SetTreasureScales("level01", new string('B', 64),
            [new("12345678", 2f, Hash)]));
    }

    [Fact]
    public void RejectsInvalidIdsScalesHashesAndDuplicateProperties()
    {
        using var project = new CrocProject();
        Assert.Throws<InvalidDataException>(() => project.SetTreasureScales("level01", Hash, [new("12345678", float.NaN, Hash)]));
        Assert.Throws<InvalidDataException>(() => project.SetTreasureScales("level01", Hash, [new("12345678", 2, "bad")]));
        Assert.Throws<InvalidDataException>(() => project.SetTreasureScales("level01", Hash,
            [new("12345678", 2, Hash), new("12345678", 3, Hash)]));
        project.SetTreasureScales("level01", Hash, [new("12345678", 2, Hash)]);
        string id = Assert.Single(project.Rows).ContributionId!;
        Assert.Throws<InvalidDataException>(() => project.UpdateStructured(id,
            $"[{{\"id\":\"12345678\",\"scale\":2,\"scale\":3,\"originalModelSha256\":\"{Hash}\"}}]"));
        Assert.Equal(2f, Assert.Single(project.ReadTreasureScales(id)).Scale);
    }
}
