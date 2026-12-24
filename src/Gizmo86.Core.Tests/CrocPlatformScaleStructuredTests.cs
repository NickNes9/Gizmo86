using Gizmo86.Core.Mods;

namespace Gizmo86.Core.Tests;

public sealed class CrocPlatformScaleStructuredTests
{
    [Fact]
    public void StructuredEditValidatesAndRetainsPinnedLevel()
    {
        using var project = new CrocProject();
        string hash = new('A', 64);
        project.SetPlatformScales("a03", hash, [new(100, 2, 123, new(1, 2, 3))]);
        string id = Assert.Single(project.Rows).ContributionId!;
        project.UpdateStructured(id, """[{"groupOffset":100,"rowIndex":2,"modelCrc":123,"scale":{"x":2,"y":3,"z":4}}]""");
        Assert.Equal(new PlatformScale(100, 2, 123, new(2, 3, 4)), Assert.Single(project.ReadPlatformScales(id)));
        Assert.Equal(hash, Assert.Single(project.Manifest!.Contributions).OriginalSha256);

        foreach (string invalid in new[]
        {
            """[{"groupOffset":100,"rowIndex":2,"modelCrc":123,"scale":{"x":0,"y":3,"z":4}}]""",
            """[{"groupOffset":100,"rowIndex":2,"modelCrc":123,"scale":{"x":2,"y":3,"z":4}},{"groupOffset":100,"rowIndex":2,"modelCrc":123,"scale":{"x":2,"y":3,"z":4}}]""",
            """[{"groupOffset":100,"rowIndex":2,"modelCrc":123,"scale":{"x":2,"x":3,"y":3,"z":4}}]"""
        })
            Assert.Throws<InvalidDataException>(() => project.UpdateStructured(id, invalid));
        Assert.Equal(new PlatformScale(100, 2, 123, new(2, 3, 4)), Assert.Single(project.ReadPlatformScales(id)));
    }
}
