using Gizmo86.Core.Packages;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class LiveModPackageTests : IDisposable
{
    private readonly string _package = Path.Combine(Path.GetTempPath(), $"live_{Guid.NewGuid():N}.TNT");

    public void Dispose()
    {
        if (File.Exists(_package))
            File.Delete(_package);
    }

    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [LooseTreeFact]
    public void APackageCarriesATextureThatStillDecodes()
    {
        // The container's claim is that it is transparent, and that claim is exact: the bytes read
        // back are the bytes written, with no tolerance and no re-encoding. That is asserted first,
        // because it is the part this task is actually about.
        //
        // The second half is the reason the ticket exists: a package holds a *usable* asset rather
        // than arbitrary bytes. That half cannot be exact, because re-encoding a game-authored
        // file is lossy-but-close - a BC1 encoder is not a bijective inverse of a decoder for
        // blocks a different compressor authored. Measured on this exact file by
        // LiveTxflParityTests.QuickclawRoundTripIsStableAndHeaderIdentityHolds: worst per-channel
        // delta 28, mean 0.2921 over 196,608 RGB samples, with the endpoints themselves round
        // tripping exactly. The budgets come from ReencodeBudget, which LiveTxflParityTests also
        // uses: the two tests answer different questions about the same lossy encode, so sharing
        // the numbers is what stops them drifting apart rather than a comment claiming they cannot.
        var fixture = GameFixture.Discover();
        byte[] source = File.ReadAllBytes(Path.Combine(fixture.LooseTree!, "textures", "quickclaw_body"));
        TxflTexture original = TxflCodec.Decode(source);

        byte[] replacement = TxflCodec.EncodeDxt1(
            original.Rgba32, original.Header.Width, original.Header.Height, "quickclaw_body");
        var fingerprint = new ModGameFingerprint(Hash, Hash, []);

        ModPackageWriter.Build(
            _package, "Live check", "TestAuthor", "1.0.0", fingerprint,
            [new ModPackageAsset("textures", "quickclaw_body", source, replacement)]);

        ModPackageContents contents = ModPackageReader.Read(_package);
        ModAssetEntry entry = Assert.Single(contents.Manifest.Assets);
        byte[] payload = contents.PayloadFor(entry);

        // Exact. The container did not alter one byte.
        Assert.Equal(replacement, payload);

        TxflTexture restored = TxflCodec.Decode(payload);
        Assert.Equal(original.Header.Width, restored.Header.Width);
        Assert.Equal(original.Header.Height, restored.Header.Height);
        Assert.Equal(TxflPixelFormat.Dxt1, restored.Header.Format);
        Assert.Equal("quickclaw_body", restored.Header.Name);

        long worst = 0, total = 0;
        int samples = 0;
        for (int i = 0; i < original.Rgba32.Length; i += 4) // skip alpha: 255 on both sides
        {
            for (int channel = 0; channel < 3; channel++)
            {
                int delta = Math.Abs(original.Rgba32[i + channel] - restored.Rgba32[i + channel]);
                worst = Math.Max(worst, delta);
                total += delta;
                samples++;
            }
        }

        Assert.True(worst <= ReencodeBudget.WorstPerChannel, $"The packaged texture differs from the original by up to {worst} per channel (budget {ReencodeBudget.WorstPerChannel}).");
        Assert.True((double)total / samples <= ReencodeBudget.MeanPerChannel, $"Packaged texture mean channel error {(double)total / samples:F4} exceeds the {ReencodeBudget.MeanPerChannel} budget.");
    }
}
