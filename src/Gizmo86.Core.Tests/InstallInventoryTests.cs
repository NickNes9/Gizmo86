using Gizmo86.Core.Catalog;
using System.Security.Cryptography;

namespace Gizmo86.Core.Tests;

public sealed class InstallInventoryTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "gizmo-inventory-test-" + Guid.NewGuid().ToString("N"));
    private string Source => Path.Combine(_temp, "source");
    public InstallInventoryTests() { Directory.CreateDirectory(Source); }
    public void Dispose() { Directory.Delete(_temp, true); }
    private void Put(string name, byte[] bytes) { string path = Path.Combine(Source, name); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, bytes); }
    private InstallInventory Read() => InstallInventoryReader.Read(Source, TestContext.Current.CancellationToken);
    private static byte[] Arc(string name, byte[] bytes) => ArcBytes.Concat(ArcBytes.U32((uint)(4 + bytes.Length)), bytes,
        ArcBytes.I32(1), ArcBytes.U32(0), ArcBytes.I32(4), ArcBytes.I32(bytes.Length), ArcBytes.AsciiZ(name), ArcBytes.I64(0));

    [Fact]
    public void IncludesExternalHiddenAndEmptyFilesWithFullHashes()
    {
        Put("external/thing.geb", Enumerable.Repeat((byte)42, 90000).ToArray()); Put("empty.smo", []); Put("hidden.dee", "data"u8.ToArray());
        File.SetAttributes(Path.Combine(Source, "hidden.dee"), FileAttributes.Hidden);
        var inventory = Read(); Assert.Equal(3, inventory.Items.Count);
        var item = Assert.Single(inventory.Search("thing.geb"));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(Source,"external/thing.geb")))).ToLowerInvariant(), item.Sha256);
    }
    [Fact]
    public void NestedArchiveOffsetsPointToExactOriginalBytes()
    {
        Put("outer.arc", Arc("inner.arc", Arc("leaf", "hello"u8.ToArray())));
        var inventory = Read(); var leaf = Assert.Single(inventory.Items, x => x.Depth == 2);
        Assert.Equal(8, leaf.Offset); Assert.Equal(5, leaf.Length);
        Assert.Equal("hello", InstallInventoryReader.Inspect(inventory, leaf, TestContext.Current.CancellationToken).Text);
        string output = Path.Combine(_temp,"export"); InstallRawExporter.Export(inventory,output,TestContext.Current.CancellationToken);
        Assert.Equal("hello"u8.ToArray(),File.ReadAllBytes(Path.Combine(output,"payloads",InstallRawExporter.PayloadName(leaf.Id))));
    }
    [Fact]
    public void MalformedContainerRemainsPreservableAndUnresolved()
    {
        Put("broken.arc", new byte[] {255,255,255,255,1}); var item = Assert.Single(Read().Items);
        Assert.Equal("raw-only/unresolved",item.Coverage); Assert.NotNull(item.Note);
    }
    [Fact]
    public void NonemptyDestinationAndSourceOverlapAreRejected()
    {
        Put("one", "hello"u8.ToArray()); var inventory=Read();
        Assert.Throws<ArgumentException>(()=>InstallRawExporter.Export(inventory,Path.Combine(Source,"output"),TestContext.Current.CancellationToken));
        string output=Path.Combine(_temp,"output"); Directory.CreateDirectory(output); File.WriteAllText(Path.Combine(output,"keep"),"safe");
        Assert.Throws<IOException>(()=>InstallRawExporter.Export(inventory,output,TestContext.Current.CancellationToken));
        Assert.Equal("safe",File.ReadAllText(Path.Combine(output,"keep")));
    }
    [Fact]
    public void CancellationAfterOnePayloadCleansStaging()
    {
        Put("one", "hello"u8.ToArray()); Put("two", "world"u8.ToArray());
        using var cancellation=CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        string output=Path.Combine(_temp,"output");
        Assert.Throws<OperationCanceledException>(()=>InstallRawExporter.Export(Read(),output,cancellation.Token,_=>cancellation.Cancel()));
        Assert.False(Directory.Exists(output)); Assert.Empty(Directory.EnumerateDirectories(_temp,".gizmo-inventory-*"));
    }
    [Fact]
    public void ChangedSourceFailsWithoutPublishingOutput()
    {
        Put("one", "hello"u8.ToArray()); var inventory=Read(); Put("one", "world"u8.ToArray());
        string output=Path.Combine(_temp,"output");
        Assert.Throws<IOException>(()=>InstallRawExporter.Export(inventory,output,TestContext.Current.CancellationToken)); Assert.False(Directory.Exists(output));
    }
    [Fact]
    public void PhysicalFilesKeepTheirPathsAndExtensions()
    {
        Put("external/sound.geb", "hello"u8.ToArray()); var inventory = Read();
        string output = Path.Combine(_temp,"export");
        InstallRawExporter.Export(inventory, output, TestContext.Current.CancellationToken);
        Assert.Equal("hello", File.ReadAllText(Path.Combine(output,"files/external/sound.geb")));
    }
    [Fact]
    public void InventoryReportCannotWriteIntoSourceOrOverwriteOutput()
    {
        Put("one", "hello"u8.ToArray()); var inventory = Read();
        Assert.Throws<ArgumentException>(() => InstallRawExporter.SaveInventory(inventory,Path.Combine(Source,"report.json")));
        string output = Path.Combine(_temp,"report.json"); File.WriteAllText(output,"keep");
        Assert.Throws<IOException>(() => InstallRawExporter.SaveInventory(inventory,output));
        Assert.Equal("keep",File.ReadAllText(output));
    }
    [Fact]
    public void BinkClassificationRequiresPlausibleCompleteHeader()
    {
        byte[] header = new byte[44]; "BIKi"u8.CopyTo(header);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), 323);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), 640);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(24), 480);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(28), 2997);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(32), 100);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(40), 1);
        var result = Gizmo86.Core.Assets.AssetFormatDetector.Detect(header);
        Assert.Equal("Bink media", result.Name); Assert.Contains("640x480", result.Detail);
        Assert.NotEqual("Bink media", Gizmo86.Core.Assets.AssetFormatDetector.Detect(header.AsSpan(0, 43)).Name);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(32), 0);
        Assert.NotEqual("Bink media", Gizmo86.Core.Assets.AssetFormatDetector.Detect(header).Name);
    }
    [Fact]
    public void RootedSnapshotFileCannotEscapeExportStaging()
    {
        Put("one", "hello"u8.ToArray()); var inventory=Read();
        var hostile=new InstallInventory(Source,new[]{inventory.Items[0] with { File=Path.Combine(Source,"one") }});
        Assert.Throws<InvalidDataException>(()=>InstallRawExporter.Export(hostile,Path.Combine(_temp,"output"),TestContext.Current.CancellationToken));
        Assert.Equal("hello",File.ReadAllText(Path.Combine(Source,"one")));
    }
    [Fact]
    public void SnapshotCannotReadOutsideRoot()
    {
        Put("one", "hello"u8.ToArray()); var inventory=Read();
        var hostile=new InstallInventory(Source,new[]{inventory.Items[0] with { File="../secret" }});
        Assert.Throws<InvalidDataException>(()=>InstallRawExporter.Export(hostile,Path.Combine(_temp,"output"),TestContext.Current.CancellationToken));
    }
}
