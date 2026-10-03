using Gizmo86.Core.Audio;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Tests;

// The catalog browser picks exactly one preview provider and holds it for the life of the
// view model, so a provider that claims only wave audio would never see a .geb while a texture
// entry was selected, and audio would silently fall back to "nothing in this build renders a
// RIFF/WAVE audio". These tests pin the router's job: given a format, hand back the provider
// that can read it, and hand back the texture provider for everything else so existing behaviour
// is untouched.
public sealed class PreviewProviderRouterTests
{
    [Fact]
    public void WaveAudioGoesToTheAudioReader()
    {
        IPreviewProvider provider = PreviewProviderRouter.Select(new AssetFormat(AssetKind.Audio, "RIFF/WAVE audio", null));

        Assert.IsType<GebAudioPreviewProvider>(provider);
    }

    [Theory]
    [InlineData(AssetKind.Texture, "TXFL texture")]
    [InlineData(AssetKind.Texture, "GameCube TXFL texture")]
    [InlineData(AssetKind.Image, "PNG image")]
    [InlineData(AssetKind.Image, "BMP image")]
    public void EverythingElseKeepsTheTextureProvider(AssetKind kind, string name)
    {
        IPreviewProvider provider = PreviewProviderRouter.Select(new AssetFormat(kind, name, null));

        Assert.IsType<TexturePreviewProvider>(provider);
    }

    [Fact]
    public void PlayStationAudioDoesNotGoToTheWaveReader()
    {
        // The detector reports VAG audio as AssetKind.Audio. Routing it to a reader that cannot
        // decode it would produce "this build cannot read these bytes" for a codec this project
        // does not have, which reads as the user's file being broken.
        IPreviewProvider provider = PreviewProviderRouter.Select(
            new AssetFormat(AssetKind.Audio, "Sony VAG audio", "The PC edition uses a different codec."));

        Assert.IsType<TexturePreviewProvider>(provider);
        Assert.False(provider.CanPreview(new AssetFormat(AssetKind.Audio, "Sony VAG audio", null)));
    }

    [Fact]
    public void TheRoutedWaveProviderClaimsWaveAndNothingElse()
    {
        IPreviewProvider provider = PreviewProviderRouter.Select(new AssetFormat(AssetKind.Audio, "RIFF/WAVE audio", null));

        Assert.True(provider.CanPreview(new AssetFormat(AssetKind.Audio, "RIFF/WAVE audio", null)));
        Assert.False(provider.CanPreview(new AssetFormat(AssetKind.Texture, "TXFL texture", null)));
    }
}