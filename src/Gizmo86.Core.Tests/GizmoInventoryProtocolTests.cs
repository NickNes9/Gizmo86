using System.Text;
using Gizmo86.Core.Control;

namespace Gizmo86.Core.Tests;

public sealed class GizmoInventoryProtocolTests
{
    [Fact]
    public void RequestUsesFixedFrameAndNineItemAllowlist()
    {
        Guid id = Guid.Parse("01234567-89ab-cdef-0123-456789abcdef");
        foreach (GizmoInventoryItem item in GizmoInventoryProtocol.Items)
        {
            string body = Encoding.ASCII.GetString(GizmoInventoryProtocol.EncodeRequest(id, 1, 2, item.Id, true));
            Assert.Equal(91, body.Length);
            Assert.Equal("GIZMO86ITEM1\n0123456789abcdef0123456789abcdef\n0000000000000001\n0000000000000002\nA\n" + item.Hash.ToString("X8") + "\n", body);
        }
        Assert.Equal(9, GizmoInventoryProtocol.Items.Select(item => item.Hash).Distinct().Count());
        Assert.Equal(0x55A51DABu, GizmoInventoryProtocol.FindItem("stink-bomb")?.Hash);
        Assert.Throws<ArgumentException>(() => GizmoInventoryProtocol.EncodeRequest(id, 1, 2, "unknown", true));
        Assert.Throws<ArgumentOutOfRangeException>(() => GizmoInventoryProtocol.EncodeRequest(id, 2, 1, "canteen", true));
    }

    [Fact]
    public void RemovalHasItsOwnOperation()
    {
        string body = Encoding.ASCII.GetString(GizmoInventoryProtocol.EncodeRequest(Guid.NewGuid(), 1, 2, "canteen", false));
        Assert.Equal('R', body[80]);
    }

    [Theory]
    [InlineData("REJECTED")]
    [InlineData("EXPIRED")]
    [InlineData("VERIFY_FAILED")]
    public void FailedRemoveCannotConfirmTheDefaultFalseOwnership(string status)
    {
        Assert.False(GizmoInventoryProtocol.ConfirmsOwnership(new(status, 0x55A51DAB, false, 0), false));
    }

    [Fact]
    public void AppliedOwnershipMustMatchTheRequestedChange()
    {
        Assert.True(GizmoInventoryProtocol.ConfirmsOwnership(new("APPLIED", 1, false, 0), false));
        Assert.True(GizmoInventoryProtocol.ConfirmsOwnership(new("APPLIED", 1, true, 1), true));
        Assert.False(GizmoInventoryProtocol.ConfirmsOwnership(new("APPLIED", 1, true, 1), false));
    }

    [Theory]
    [InlineData(true, 'U')]
    [InlineData(false, 'P')]
    public void SelectorRequestsUseDistinctModeOperations(bool manual, char operation)
    {
        string body = Encoding.ASCII.GetString(GizmoInventoryProtocol.EncodeSelectorRequest(Guid.NewGuid(), 1, 2, manual));
        Assert.Equal(operation, body[80]);
        Assert.Equal("00000000", body.Substring(82, 8));
    }

    [Fact]
    public void ResultMustMatchRequestIdentityItemAndCompleteFrame()
    {
        Guid id = Guid.NewGuid();
        string body = $"GIZMO86ITEM1\n{id:N}\nAPPLIED\nE51C8F72\n1\n4\nEND\n";
        Assert.True(GizmoInventoryProtocol.TryDecodeResult(body, id, 0xE51C8F72, out GizmoInventoryResult? result));
        Assert.Equal(new GizmoInventoryResult("APPLIED", 0xE51C8F72, true, 4), result);
        Assert.False(GizmoInventoryProtocol.TryDecodeResult(body, Guid.NewGuid(), 0xE51C8F72, out _));
        Assert.False(GizmoInventoryProtocol.TryDecodeResult(body, id, 0x915AA574, out _));
        Assert.False(GizmoInventoryProtocol.TryDecodeResult(body + "extra", id, 0xE51C8F72, out _));
        Assert.False(GizmoInventoryProtocol.TryDecodeResult(body.Replace("APPLIED", "SUCCESS"), id, 0xE51C8F72, out _));
        Assert.False(GizmoInventoryProtocol.TryDecodeResult(body.Replace("\n4\n", "\n10\n"), id, 0xE51C8F72, out _));
    }
}
