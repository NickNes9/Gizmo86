using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class LiveArcRebuildTests
{
    // The measured per-archive block sizes. Eleven containers are byte-tight and share the
    // value 1; the four padded ones are listed individually. A failure here means the
    // writer's placement rule is wrong, so do not "fix" the table to match a failure.
    private static readonly Dictionary<string, int> BlockSizes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["audiostr.arc"] = 2048,
        ["datasets.arc"] = 4096,
        ["samples.arc"] = 4,
        ["sounds.arc"] = 64,
    };

    public static TheoryData<string> Containers()
    {
        var data = new TheoryData<string>();
        foreach (string name in new[]
        {
            "animatio.arc", "audiostr.arc", "binaries.arc", "characte.arc", "datasets.arc",
            "fonts.arc", "levels.arc", "models.arc", "movies.arc", "particle.arc",
            "quickdat.arc", "samples.arc", "scripts.arc", "shaders.arc", "sounds.arc",
            "textures.arc",
        })
        {
            data.Add(name);
        }
        return data;
    }

    [GameTheory]
    [MemberData(nameof(Containers))]
    public void EveryContainerRebuildsByteForByte(string name)
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly(name);

        ArcRebuildResult result = ArcRebuildParity.Verify(file, BlockSizes.GetValueOrDefault(name, 1));

        Assert.True(
            result.IsIdentical,
            $"{name} rebuild differs at offset {result.FirstDifference} (original {result.OriginalLength} bytes, rebuild {result.RebuiltLength} bytes, block size {result.BlockSize})");
    }
}
