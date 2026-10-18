using System.Security.Cryptography;
using System.Text;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Tests;

public sealed class AssetInspectionTests
{
    [Fact]
    public void HashCoversWholeFileWhileDisplayIsBounded()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(new string('a', 100_000));
        using var stream = new MemoryStream(bytes);
        var result = AssetInspection.Read(stream, TestContext.Current.CancellationToken);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), result.Sha256);
        Assert.Contains("Showing first 4,096 of 100,000 bytes", result.Hex);
        Assert.StartsWith(new string('a', 4096), result.Text);
        Assert.True(result.Hex.Length < 30_000);
    }

    [Fact]
    public void Utf8PrefixSplitDoesNotMisclassifyTextAsBinary()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(new string('a', 4095) + "é rest");
        using var stream = new MemoryStream(bytes);
        var result = AssetInspection.Read(stream, TestContext.Current.CancellationToken);
        Assert.StartsWith(new string('a', 4095), result.Text);
        Assert.DoesNotContain("unknown encoding", result.Text);
    }

    [Fact]
    public void BinaryDataDoesNotAppearAsEditableText()
    {
        using var stream = new MemoryStream(new byte[] { 0, 1, 2, 255 });
        var result = AssetInspection.Read(stream, TestContext.Current.CancellationToken);
        Assert.Contains("Binary data — no format-specific text view is registered.", result.Text);
    }
}
