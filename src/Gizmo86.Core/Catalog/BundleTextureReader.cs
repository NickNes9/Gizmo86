using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Catalog;

// Reads the textures packed inside one datasets.arc bundle, given the catalog's own entry.
//
// This exists because the preview path could not take the job. A bundle is AssetKind.Archive, the
// same kind as every models.arc entry and every other archive in the game, so an IPreviewProvider
// that claimed bundles would claim all of them. The catalog already knows which archive an entry
// came from, so the seam is here instead: give it the entry, it answers.
//
// Two limits are deliberate. It returns an empty list for anything that is not a bundle rather than
// throwing, because a caller asking about a model entry is a normal question with a normal answer.
// And an empty list does NOT mean "this bundle has no textures" - it can equally mean "this is not
// a texture section", which the format cannot yet distinguish. Nothing may render that as
// "textureless".
public static class BundleTextureReader
{
    // The largest bundle read in full. The biggest in datasets.arc is 11.9 MB, so this ceiling
    // costs nothing on real data and bounds a malformed or hostile size field.
    private const int MaxEntryBytes = 64 * 1024 * 1024;

    /// <summary>Reads one archive entry and lists the textures inside it.</summary>
    public static IReadOnlyList<BundleTexture> Read(Stream archive, ArcEntry entry)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.Size <= 0 || entry.Size > MaxEntryBytes)
        {
            return [];
        }
        if (!archive.CanSeek)
        {
            return [];
        }

        long start = archive.Position;
        try
        {
            archive.Position = entry.Offset;
            byte[] data = new byte[entry.Size];
            int got = 0;
            while (got < data.Length)
            {
                int n = archive.Read(data, got, data.Length - got);
                if (n <= 0)
                {
                    break;
                }
                got += n;
            }
            return got == data.Length ? BundleTextureLister.List(data) : [];
        }
        catch (IOException)
        {
            // A truncated or unreadable entry is not a crash; the caller shows nothing.
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
        finally
        {
            archive.Position = start;
        }
    }

    /// <summary>Lists the textures in already-extracted entry bytes.</summary>
    public static IReadOnlyList<BundleTexture> List(ReadOnlySpan<byte> entry) =>
        BundleTextureLister.List(entry);
}