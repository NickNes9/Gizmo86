using Gizmo86.Core.Mods;
using static Gizmo86.Core.Tests.ArcBytes;

namespace Gizmo86.Core.Tests;

public sealed class CrocArcDeltaTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("arc-delta-").FullName;
    string FileAt(string name) => Path.Combine(root, name);
    public void Dispose() => Directory.Delete(root, true);

    [Fact]
    public void IndependentAndOverlappingEditsComposeAgainstOriginal()
    {
        byte[] original = Concat(U32(11), [1,2,3,4,0,5,6], U32(2),
            U32(123), U32(4), U32(4), AsciiZ("first"), I64(777),
            U32(456), U32(9), U32(2), AsciiZ("last"), I64(888));
        string arc = FileAt("test.arc"), a = FileAt("aa.croc"), b = FileAt("bb.croc"), c = FileAt("cc.croc");
        File.WriteAllBytes(arc, original);
        CrocArcDelta.Create(a, arc, "first", [1,2,3,4], [8,9,3,4]);
        CrocArcDelta.Create(b, arc, "first", [1,2,3,4], [1,7,6,4]);
        CrocArcDelta.Create(c, arc, "last", [5,6], [5,8]);
        Assert.Equal(new byte[] {8,9,6,4}, CrocArcDelta.ReadMergedEntry(arc, "first", [a,b,c]));
        Assert.Equal(new byte[] {1,7,6,4}, CrocArcDelta.ReadMergedEntry(arc, "first", [b]));
        Assert.Equal(new byte[] {5,8}, CrocArcDelta.ReadMergedEntry(arc, "last", [a,b,c]));
        var log = new List<string>();
        CrocArcDelta.Compose(arc, FileAt("result.arc"), [a,b,c], log.Add);
        Assert.Contains(log, x => x.Contains("1 shadowed"));
        Assert.Equal(original, File.ReadAllBytes(arc));
        var expected = original.ToArray();
        expected[4] = 8; expected[5] = 9; expected[6] = 6; expected[10] = 8;
        Assert.Equal(expected, File.ReadAllBytes(FileAt("result.arc")));
        CrocArcDelta.Compose(arc, FileAt("reverse.arc"), [b,a]);
        expected[5] = 7; expected[10] = 6;
        Assert.Equal(expected, File.ReadAllBytes(FileAt("reverse.arc")));
        Assert.Throws<IOException>(() => CrocArcDelta.Compose(arc, arc, [a]));
        Assert.Equal(original, File.ReadAllBytes(arc));
    }

    [Fact]
    public void MismatchAndResizingLeaveNoOutput()
    {
        string arc = FileAt("test.arc"), mod = FileAt("wrong.croc"), output = FileAt("new.arc");
        File.WriteAllBytes(arc, Concat(U32(6), [1,2], U32(1), U32(123), U32(4), U32(2), AsciiZ("first"), I64(777)));
        Assert.Throws<InvalidDataException>(() => CrocArcDelta.Create(mod, arc, "first", [1,2], [3]));
        Assert.Throws<InvalidDataException>(() => CrocArcDelta.Create(mod, arc, "first", [1,2], [1,2]));
        Assert.False(File.Exists(mod));
        CrocArcDelta.Create(mod, arc, "first", [1,9], [1,7]);
        Assert.Throws<InvalidDataException>(() => CrocArcDelta.Compose(arc, output, [mod]));
        Assert.False(File.Exists(output));
    }
}
