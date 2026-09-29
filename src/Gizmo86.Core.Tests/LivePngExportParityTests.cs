using Gizmo86.Core.Archives;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Tests;

public class LivePngExportParityTests
{
    // PNG over real decoded game textures, which is the only evidence that matters for the
    // writer the exporter's decoded artifacts come from. PngWriterTests works on synthetic
    // buffers, so the lossless claim is pinned only here, against the game's own pixels. The
    // loop takes the first twelve textures.arc entries by name of at least 64 bytes, and skips
    // an entry that fails to decode rather than failing on it, so the count assertion after the
    // loop is what stops this passing having checked nothing. Measured 2026-09-29, a
    // whole-category Textures export turned every one of its 1,703 entries into a PNG with no
    // decode note at all, so that tolerance is not hiding a known-bad entry.
    [GameFact]
    public void EveryFormatSurvivesARealGameTexture()
    {
        var fixture = GameFixture.Discover();
        string archivePath = fixture.ArchivePath("textures.arc");
        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read(archivePath);

        int checkedTextures = 0;
        foreach (var entry in archive.Entries.OrderBy(e => e.Name, StringComparer.Ordinal))
        {
            if (checkedTextures >= 12) break;
            if (entry.Size < 64) continue;

            byte[] bytes;
            using (Stream source = reader.OpenEntry(entry))
            using (var buffer = new MemoryStream())
            {
                source.CopyTo(buffer);
                bytes = buffer.ToArray();
            }

            TxflTexture texture;
            try { texture = TxflCodec.Decode(bytes); }
            catch (TxflException) { continue; }

            int width = texture.Header.Width, height = texture.Header.Height;
            Assert.Equal(width * height * 4, texture.Rgba32.Length);

            // PngWriter is lossless and TestPngReader is an independent decoder, so this is an
            // exact equality rather than a budget: every byte of the decode has to come back.
            string pngPath = Path.Combine(Path.GetTempPath(), $"gizmo86-parity-{Guid.NewGuid():N}.png");
            try
            {
                File.WriteAllBytes(pngPath, PngWriter.Encode(width, height, texture.Rgba32));
                var (pngWidth, pngHeight, pngPixels) = TestPngReader.Read(pngPath);
                Assert.Equal((width, height), (pngWidth, pngHeight));
                Assert.Equal(texture.Rgba32, pngPixels);
            }
            finally
            {
                try { File.Delete(pngPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            checkedTextures++;
        }

        Assert.True(checkedTextures > 0, "No texture in textures.arc decoded, so this fact proved nothing.");
    }
}
