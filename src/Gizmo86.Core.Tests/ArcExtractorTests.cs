using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class ArcExtractorTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "gizmo86-extract-" + Guid.NewGuid().ToString("N"));

    public ArcExtractorTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void ExtractsEveryEntryToAFileNamedForIt()
    {
        (string, byte[])[] entries =
        [
            ("nub_wireframe.txfl", [1, 2, 3, 4]),
            ("quickclaw_body", Enumerable.Range(0, 4096).Select(value => (byte)(value % 251)).ToArray()),
        ];
        byte[] archive = ArchiveWith(entries);
        var reader = new ArcArchiveReader(new MemoryStream(archive));
        var parsed = reader.Read("test.arc");

        string[] written = ArcExtractor.ExtractAll(reader, parsed, _tempRoot);

        Assert.Equal(2, written.Length);
        Assert.Equal(entries.Select(entry => entry.Item1).Order(), written.Select(Path.GetFileName).Order());
        foreach (var (name, payload) in entries)
        {
            byte[] onDisk = File.ReadAllBytes(Path.Combine(_tempRoot, name));
            Assert.Equal(payload, onDisk);
        }
    }

    [Fact]
    public void ExtractsTheRequestedEntryOnly()
    {
        (string, byte[])[] entries =
        [
            ("first", [1, 2]),
            ("second", [3, 4, 5]),
        ];
        byte[] archive = ArchiveWith(entries);
        var reader = new ArcArchiveReader(new MemoryStream(archive));
        var parsed = reader.Read("test.arc");

        string written = ArcExtractor.ExtractOne(reader, parsed, _tempRoot, "second");

        Assert.Equal(Path.Combine(_tempRoot, "second"), written);
        Assert.Equal(new byte[] { 3, 4, 5 }, File.ReadAllBytes(Path.Combine(_tempRoot, "second")));
        Assert.False(File.Exists(Path.Combine(_tempRoot, "first")));
    }

    [Fact]
    public void ExtractOneRefusesANameTheArchiveDoesNotHold()
    {
        byte[] archive = ArchiveWith(("only", new byte[] { 1 }));
        var reader = new ArcArchiveReader(new MemoryStream(archive));
        var parsed = reader.Read("test.arc");

        var error = Assert.Throws<ArgumentException>(() => ArcExtractor.ExtractOne(reader, parsed, _tempRoot, "missing"));

        Assert.Contains("missing", error.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFiles(_tempRoot));
    }

    [Fact]
    public void RefusesToOverwriteAnExistingFile()
    {
        byte[] archive = ArchiveWith(("existing", new byte[] { 9 }));
        var reader = new ArcArchiveReader(new MemoryStream(archive));
        var parsed = reader.Read("test.arc");
        File.WriteAllText(Path.Combine(_tempRoot, "existing"), "sentinel");

        Assert.Throws<IOException>(() => ArcExtractor.ExtractAll(reader, parsed, _tempRoot));

        Assert.Equal("sentinel", File.ReadAllText(Path.Combine(_tempRoot, "existing")));
    }

    [Fact]
    public void RefusesAnOutputDirectoryThatDoesNotExist()
    {
        byte[] archive = ArchiveWith(("entry", new byte[] { 1 }));
        var reader = new ArcArchiveReader(new MemoryStream(archive));
        var parsed = reader.Read("test.arc");
        string missing = Path.Combine(_tempRoot, "does-not-exist");

        Assert.Throws<DirectoryNotFoundException>(() => ArcExtractor.ExtractAll(reader, parsed, missing));
    }

    [Fact]
    public void AZeroEntryArchiveExtractsNothing()
    {
        byte[] archive = ArchiveWith();
        var reader = new ArcArchiveReader(new MemoryStream(archive));
        var parsed = reader.Read("test.arc");

        string[] written = ArcExtractor.ExtractAll(reader, parsed, _tempRoot);

        Assert.Empty(written);
    }

    [Fact]
    public void TheStoredNameIsTrimmedOnWindowsAndPreservedElsewhere()
    {
        byte[] archive = ArchiveWith(("note ", new byte[] { 7 }));
        var reader = new ArcArchiveReader(new MemoryStream(archive));
        var parsed = reader.Read("test.arc");

        string written = ArcExtractor.ExtractOne(reader, parsed, _tempRoot, "note ");

        string stored = Path.GetFileName(written);
        if (OperatingSystem.IsWindows())
        {
            // NTFS stores the name without the trailing space; the returned path must
            // name the file that actually exists so a later "written as" comparison
            // against the entry's name shows the rename.
            Assert.Equal("note", stored);
            Assert.True(File.Exists(Path.Combine(_tempRoot, "note")));
            Assert.Equal(new byte[] { 7 }, File.ReadAllBytes(Path.Combine(_tempRoot, "note")));
        }
        else
        {
            Assert.Equal("note ", stored);
            Assert.True(File.Exists(Path.Combine(_tempRoot, "note ")));
        }
    }

    [Fact]
    public void RefusesANameThatCouldEscapeTheOutputDirectory()
    {
        // Built directly, past the reader: proves the extractor's own guard, not the
        // reader's. '.'/'..' and a '/'-segmented name are non-bare on every platform;
        // a backslash or drive prefix is an extra escape on Windows only.
        var reader = new ArcArchiveReader(new MemoryStream());

        string[] everyPlatform = [".", "..", "nested/name", "/absolute"];
        foreach (string name in everyPlatform)
            AssertEscapes(reader, name);

        if (OperatingSystem.IsWindows())
        {
            AssertEscapes(reader, "..\\escape");
            AssertEscapes(reader, "C:\\absolute");
        }
        else
        {
            // On a system with no ':'/'\' path meaning, a literal "C:\absolute" file
            // inside the output directory is an odd but harmless name, and writing it
            // must not leave the directory.
            var odd = new ArcArchive("test.arc", 0, new ArcHeader(0), [new ArcEntry("C:\\absolute", 0, 1, 0, 0)]);
            string written = ArcExtractor.ExtractAll(reader, odd, _tempRoot).Single();
            Assert.Equal(Path.Combine(_tempRoot, "C:\\absolute"), written);
            Assert.Single(Directory.GetFiles(_tempRoot));
        }

        void AssertEscapes(ArcArchiveReader reader, string name)
        {
            var one = new ArcArchive("test.arc", 0, new ArcHeader(0), [new ArcEntry(name, 0, 1, 0, 0)]);
            var error = Assert.Throws<ArgumentException>(() => ArcExtractor.ExtractAll(reader, one, _tempRoot));
            Assert.Contains(name, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void WindowsTrimmedCollisionIsRefusedBeforeAnythingIsWritten()
    {
        (string, byte[])[] entries = [("dup", [1]), ("dup ", [2])];
        byte[] archive = ArchiveWith(entries);
        var reader = new ArcArchiveReader(new MemoryStream(archive));
        var parsed = reader.Read("test.arc");

        if (OperatingSystem.IsWindows())
        {
            string[] names = entries.Select(entry => entry.Item1).ToArray();
            var error = Assert.Throws<ArgumentException>(() => ArcExtractor.ExtractAll(reader, parsed, _tempRoot));
            foreach (string name in names)
                Assert.Contains(name, error.Message, StringComparison.Ordinal);
            Assert.Empty(Directory.EnumerateFiles(_tempRoot));
        }
        else
        {
            // On platforms that preserve a trailing space, "dup" and "dup " are two
            // distinct files and extracting both is fine.
            string[] written = ArcExtractor.ExtractAll(reader, parsed, _tempRoot);
            Assert.Equal(2, written.Length);
        }
    }

    private static byte[] ArchiveWith(params (string Name, byte[] Payload)[] entries)
    {
        var offsets = new int[entries.Length];
        int tableOffset = ArcBytes.HeaderLength;
        for (int index = 0; index < entries.Length; index++)
        {
            offsets[index] = tableOffset;
            tableOffset += entries[index].Payload.Length;
        }

        var parts = new List<byte[]> { ArcBytes.U32((uint)tableOffset) };
        foreach (var entry in entries)
            parts.Add(entry.Payload);

        parts.Add(ArcBytes.I32(entries.Length));
        for (int index = 0; index < entries.Length; index++)
        {
            parts.Add(ArcBytes.U32(0));
            parts.Add(ArcBytes.I32(offsets[index]));
            parts.Add(ArcBytes.I32(entries[index].Payload.Length));
            parts.Add(ArcBytes.AsciiZ(entries[index].Name));
            parts.Add(ArcBytes.I64(0));
        }

        return ArcBytes.Concat([.. parts]);
    }
}