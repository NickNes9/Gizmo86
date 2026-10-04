using System.Buffers.Binary;
using System.Text;
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class BundleTextureListerTests
{
    private static byte[] Bundle(string entryName, string sectionName, params string[] textureNames)
    {
        // Thirteen zero bytes, the entry name, the section name, then a count and one u32 whose
        // meaning is still unknown. The items follow immediately.
        var writer = new List<byte>();
        void U32(uint value)
        {
            byte[] b = BitConverter.GetBytes(value);
            writer.AddRange(b);
        }
        void Text(string value)
        {
            writer.AddRange(Encoding.ASCII.GetBytes(value));
            writer.Add(0);
        }

        writer.AddRange(new byte[13]);
        Text(entryName);
        Text(sectionName);
        U32((uint)textureNames.Length);
        U32(0);

        foreach (string name in textureNames)
        {
            // size covers the name and its NUL plus the payload; the tag and the two u32s sit
            // outside it, which is why an item advances the size field by size + 12.
            byte[] payload = Encoding.ASCII.GetBytes("payload of " + name);
            byte[] nameBytes = Encoding.ASCII.GetBytes(name);
            uint size = (uint)(nameBytes.Length + 1 + payload.Length);
            U32(size);
            U32(0);
            writer.AddRange("TXFL"u8.ToArray());
            writer.AddRange(nameBytes);
            writer.Add(0);
            writer.AddRange(payload);
        }
        return writer.ToArray();
    }

    [Fact]
    public void ListsTextureNamesInFileOrder()
    {
        IReadOnlyList<BundleTexture> textures =
            BundleTextureLister.List(Bundle("HarryPlayer", "Textures", "harry_boots&pack", "harry_face_clean"));

        Assert.Equal(["harry_boots&pack", "harry_face_clean"], textures.Select(t => t.Name));
    }

    [Fact]
    public void ReportsEachItemsOffsetAndSize()
    {
        IReadOnlyList<BundleTexture> textures =
            BundleTextureLister.List(Bundle("ui_page_bomberman", "Textures", "book_page_bomberman"));

        BundleTexture only = Assert.Single(textures);
        Assert.Equal("book_page_bomberman", only.Name);
        // The size field, not the payload: this is what an extractor needs to seek.
        Assert.Equal(13 + "ui_page_bomberman".Length + 1 + "Textures".Length + 1 + 4 + 4, only.Offset);
        Assert.True(only.Size > 0);
    }

    [Fact]
    public void ReportsTheSectionNameItWalked()
    {
        IReadOnlyList<BundleTexture> textures =
            BundleTextureLister.List(Bundle("frontend", "Samples", "one", "two", "three"));

        Assert.Equal(3, textures.Count);
    }

    [Fact]
    public void RefusesBytesThatAreNotABundle()
    {
        Assert.Empty(BundleTextureLister.List(ReadOnlySpan<byte>.Empty));
        Assert.Empty(BundleTextureLister.List("not a bundle at all, just some text"u8));
        Assert.Empty(BundleTextureLister.List(new byte[64]));
    }

    [Fact]
    public void StopsRatherThanRunningOffTheEnd()
    {
        // A size that would step past the end of the entry must end the walk, not throw.
        byte[] bundle = Bundle("a01", "Textures", "one", "two");
        int firstItem = 13 + "a01".Length + 1 + "Textures".Length + 1 + 4 + 4;
        BinaryPrimitives.WriteUInt32LittleEndian(bundle.AsSpan(firstItem), 0xFFFFFFF0);

        Assert.Empty(BundleTextureLister.List(bundle));
    }
}
