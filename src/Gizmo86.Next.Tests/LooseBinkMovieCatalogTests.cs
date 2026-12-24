using System.Buffers.Binary;
using Gizmo86.Core.Media;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class LooseBinkMovieCatalogTests
{
    [Fact]
    public void MissingAndZeroByteMovieArchivesAreEmptyButNonemptyInvalidDataIsAnError()
    {
        string path = Path.Combine(Path.GetTempPath(), $"gizmo-movies-{Guid.NewGuid():N}.arc");
        try
        {
            Assert.Empty(LooseBinkMovieCatalog.ReadMovieArchiveIndex(path));
            File.WriteAllBytes(path, []);
            Assert.Empty(LooseBinkMovieCatalog.ReadMovieArchiveIndex(path));
            File.WriteAllBytes(path, "not an archive"u8.ToArray());
            Assert.Throws<Gizmo86.Core.Archives.ArcFormatException>(() => LooseBinkMovieCatalog.ReadMovieArchiveIndex(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void FindsLooseSmoRecursivelyAndReturnsOnlyBoundedBinkMetadata()
    {
        string root = Path.Combine(Path.GetTempPath(), $"gizmo-loose-movies-{Guid.NewGuid():N}");
        string nested = Path.Combine(root, "smo");
        Directory.CreateDirectory(nested);
        try
        {
            File.WriteAllBytes(Path.Combine(nested, "003.smo"), BinkHeader(1860, 640, 480));
            File.WriteAllBytes(Path.Combine(nested, "unsupported.smo"), "not a movie"u8.ToArray());
            File.WriteAllBytes(Path.Combine(nested, "not-in-smo-folder.bik"), BinkHeader(100, 640, 480));
            File.WriteAllBytes(Path.Combine(root, "tiny.smo"), BinkHeader(1, 4, 4));

            LooseBinkMovie movie = Assert.Single(LooseBinkMovieCatalog.Find(root, TestContext.Current.CancellationToken));

            Assert.Equal("smo/003.smo", movie.RelativePath);
            Assert.Equal(Path.Combine(nested, "003.smo"), movie.FullPath);
            Assert.Equal(BinkReader.HeaderLength, movie.Size);
            Assert.Equal(1860u, movie.Header.FrameCount);
            Assert.Equal(640, movie.Header.Width);
            Assert.Equal(480, movie.Header.Height);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static byte[] BinkHeader(uint frames, uint width, uint height)
    {
        byte[] bytes = new byte[BinkReader.HeaderLength];
        "BIKi"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), frames);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), width);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24), height);
        return bytes;
    }
}
