using Gizmo86.Core.Audio;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Tests;

// The audio provider's contract is the part worth pinning: it claims one format, it never claims
// the other audio format the detector knows about, and it reports facts rather than pretending to
// produce a picture. A provider that quietly began claiming VAG audio would return "could not be
// read" for files whose codec this project does not have, which reads as the user's file being
// broken.
public sealed class GebAudioPreviewProviderTests
{
    private static byte[] Pcm(int channels = 1, uint rate = 16000, int dataBytes = 32)
    {
        var bytes = new byte[44 + dataBytes];
        "RIFF"u8.CopyTo(bytes);
        BitConverter.GetBytes((uint)(bytes.Length - 8)).CopyTo(bytes, 4);
        "WAVE"u8.CopyTo(bytes.AsSpan(8));
        "fmt "u8.CopyTo(bytes.AsSpan(12));
        BitConverter.GetBytes(16u).CopyTo(bytes, 16);
        BitConverter.GetBytes((ushort)1).CopyTo(bytes, 20);
        BitConverter.GetBytes((ushort)channels).CopyTo(bytes, 22);
        BitConverter.GetBytes(rate).CopyTo(bytes, 24);
        BitConverter.GetBytes(rate * channels * 2).CopyTo(bytes, 28);
        BitConverter.GetBytes((ushort)(channels * 2)).CopyTo(bytes, 32);
        BitConverter.GetBytes((ushort)16).CopyTo(bytes, 34);
        "data"u8.CopyTo(bytes.AsSpan(36));
        BitConverter.GetBytes((uint)dataBytes).CopyTo(bytes, 40);
        return bytes;
    }

    private static AssetFormat Wave => new(AssetKind.Audio, GebAudioPreviewProvider.FormatName, null);

    [Fact]
    public void ClaimsTheWaveFormat()
    {
        Assert.True(new GebAudioPreviewProvider().CanPreview(Wave));
    }

    [Fact]
    public void DoesNotClaimThePlayStationAudioFormat()
    {
        // The detector reports PlayStation VAG audio as AssetKind.Audio too. Keying on the kind
        // would claim it, and this reader cannot decode it - so the provider keys on the name.
        var vag = new AssetFormat(AssetKind.Audio, "Sony VAG audio", "The PC edition uses a different codec.");

        Assert.False(new GebAudioPreviewProvider().CanPreview(vag));
    }

    [Fact]
    public async Task ReportsTheContainersOwnFactsAndNoImage()
    {
        var request = new PreviewRequest(Pcm(), "003970b6.geb", Wave);

        PreviewResult result = await new GebAudioPreviewProvider().LoadAsync(request, TestContext.Current.CancellationToken);

        // Undecodable, not Ready: there is no image, and the seam's image fields stay null so a
        // pane cannot read a missing picture as a zero-sized one.
        Assert.Equal(PreviewResultKind.Undecodable, result.Kind);
        Assert.Null(result.Png);
        Assert.Null(result.Width);
        Assert.Null(result.Height);
        Assert.NotNull(result.Detail);
        Assert.Contains("16-bit PCM", result.Detail);
    }

    [Fact]
    public async Task SaysSoWhenTheBytesAreNotAudioAtAll()
    {
        var request = new PreviewRequest("this is not a wave file"u8.ToArray(), "mystery.geb", Wave);

        PreviewResult result = await new GebAudioPreviewProvider().LoadAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(PreviewResultKind.Undecodable, result.Kind);
        Assert.Contains("not a RIFF/WAVE container", result.Detail);
    }
}