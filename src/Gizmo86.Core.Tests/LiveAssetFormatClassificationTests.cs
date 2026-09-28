using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Tests;

public class LiveAssetFormatClassificationTests
{
    [GameFact]
    public void EveryTextureArchiveEntryProbesToASaneFormat()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("textures.arc");
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read("textures.arc");

        Assert.NotEmpty(archive.Entries);

        int textures = 0, named = 0;
        foreach (ArcEntry entry in archive.Entries)
        {
            byte[] probe = new byte[(int)Math.Min(AssetFormatDetector.ProbeLength, entry.Size)];
            using Stream payload = reader.OpenEntry(entry);
            payload.ReadExactly(probe);

            AssetFormat format = AssetFormatDetector.Detect(probe);
            Assert.NotNull(format.Name);
            if (format.Kind is AssetKind.Texture)
                textures++;
            if (!string.IsNullOrEmpty(format.Detail))
                named++;
        }

        Assert.True(textures > archive.Entries.Count / 2,
            $"Expected most textures.arc entries to probe as textures but {textures} of {archive.Entries.Count} were.");
        Assert.True(named > 0, "Expected at least one entry to carry recognizable TXFL detail.");
    }
}
