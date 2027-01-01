using System.Buffers.Binary;
using Gizmo86.Core.GameRuntime;
using Xunit;

namespace Gizmo86.Core.Tests;

public sealed class PcHealthCandidateFinderTests
{
    private static PcHealthCandidate? Find(bool corruptSetter = false, bool wrongOrder = false)
    {
        const uint imageBase = 0x400000;
        byte[] code = new byte[512];
        byte[] getter = Convert.FromHexString("558BEC51894DFC8B45FC8B80000000008BE55DC3");
        getter.CopyTo(code, 0x10);
        getter.CopyTo(code, 0x40);
        BinaryPrimitives.WriteUInt32LittleEndian(code.AsSpan(0x10 + 12), 0x638);
        BinaryPrimitives.WriteUInt32LittleEndian(code.AsSpan(0x40 + 12), 0x634);
        Convert.FromHexString("558BEC83EC0C894DFC").CopyTo(code, 0x80);
        Convert.FromHexString("3B8234060000").CopyTo(code, 0x90);
        Convert.FromHexString(corruptSetter ? "898838060001" : "898838060000").CopyTo(code, 0xA0);
        byte[] data = new byte[0x200];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0x1D8), imageBase + (wrongOrder ? 0x1040u : 0x1010u));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0x1DC), imageBase + 0x1080);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0x1E0), imageBase + (wrongOrder ? 0x1010u : 0x1040u));
        return PcHealthCandidateFinder.Find([
            new(0x1000, code, true), new(0x2000, data, false)
        ], imageBase).SingleOrDefault();
    }

    [Fact]
    public void FindsRelatedAccessorsWithoutAssumingTheirAddresses()
    {
        var candidate = Assert.IsType<PcHealthCandidate>(Find());
        Assert.Equal(0x2000u, candidate.VtableRva);
        Assert.Equal(0x1010u, candidate.GetterRva);
        Assert.Equal(0x1080u, candidate.SetterRva);
        Assert.Equal(0x1040u, candidate.MaxGetterRva);
        Assert.Equal(0x638u, candidate.CurrentOffset);
        Assert.Equal(0x634u, candidate.MaximumOffset);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void RejectsInconsistentAccessors(bool corruptSetter, bool wrongOrder) =>
        Assert.Null(Find(corruptSetter, wrongOrder));

    [Fact]
    public void RejectsOversizedInput() => Assert.Throws<InvalidDataException>(() =>
        PcHealthCandidateFinder.Inspect(new MemoryStream(new byte[64 * 1024 * 1024 + 1])));
}
