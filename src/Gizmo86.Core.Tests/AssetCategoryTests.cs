using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

// The category/archive mapping is not derivable - the game truncates archive names to eight
// characters, so "Animations" is animatio.arc and "Fonts" keeps its plural and all five letters.
// It also has to survive the casing and language prefixes the four platform trees use.
public class AssetCategoryTests
{
    [Theory]
    [InlineData("levels.arc", "Levels")]
    [InlineData("ANIMATIO.ARC", "Animations")]
    [InlineData("animatio", "Animations")]
    [InlineData("audiostr.arc", "AudioStreams")]
    [InlineData("characte.arc", "Characters")]
    [InlineData("fonts.arc", "Fonts")]
    [InlineData("quickdat.arc", "QuickDatas")]
    [InlineData("particle.arc", "ParticleTypes")]
    [InlineData("textures.arc", "Textures")]
    [InlineData("shaders.arc", "Shaders")]
    [InlineData("binaries.arc", "Binaries")]
    [InlineData("datasets.arc", "Datasets")]
    [InlineData("movies.arc", "Movies")]
    [InlineData("samples.arc", "Samples")]
    [InlineData("scripts.arc", "Scripts")]
    [InlineData("sounds.arc", "Sounds")]
    [InlineData("models.arc", "Models")]
    public void ResolvesTheShippedCategoryNamesFromTheirArchiveNames(string fileName, string expected)
    {
        Assert.Equal(expected, AssetCategory.ForArchiveFileName(fileName));
    }

    [Theory]
    [InlineData("f_textur.arc", "Textures")]
    [InlineData("g_datase.arc", "Datasets")]
    [InlineData("s_shader.arc", "Shaders")]
    [InlineData("i_quickd.arc", "QuickDatas")]
    [InlineData("f_sample.arc", "Samples")]
    [InlineData("f_movies.arc", "Movies")]
    public void ResolvesAWiiLanguageVariantToItsBaseCategory(string fileName, string expected)
    {
        // The five shipped languages, each a single-letter prefix on the same eight-character
        // stems. Without this the Wii tree contributes names under a category nothing can match.
        Assert.Equal(expected, AssetCategory.ForArchiveFileName(fileName));
    }

    [Theory]
    [InlineData("Splash.arc")]   // a 512x512 BMP
    [InlineData("brush.arc")]    // a 64x64 BMP
    [InlineData("damp.arc")]     // Targa 2.0
    [InlineData("fade.arc")]     // Targa 2.0
    [InlineData("index.ind")]
    [InlineData("")]
    [InlineData(null)]
    public void DoesNotInventACategoryForSomethingThatIsNotAnArchive(string? fileName)
    {
        Assert.Null(AssetCategory.ForArchiveFileName(fileName));
    }

    [Fact]
    public void DoesNotStripALetterOffACategoryWhoseStemIsARealOne()
    {
        // A naive single-letter strip would turn "sounds.arc" into "ounds", so the known stems
        // are checked before the prefix rule applies.
        Assert.Equal("Sounds", AssetCategory.ForArchiveFileName("sounds.arc"));
        Assert.Equal("Scripts", AssetCategory.ForArchiveFileName("scripts.arc"));
    }

    [Fact]
    public void RoundTripsEveryCategoryThroughItsArchiveName()
    {
        foreach ((string name, string archive) in AssetCategory.All)
            Assert.Equal(name, AssetCategory.ForArchiveFileName(AssetCategory.ArchiveFileNameFor(name)));
    }

    [Fact]
    public void TheTableHoldsTheSixteenShippedCategoriesAndNothingElse()
    {
        Assert.Equal(16, AssetCategory.All.Count);
    }

    [Fact]
    public void RefusesACategoryItDoesNotKnow()
    {
        Assert.Null(AssetCategory.ArchiveFileNameFor("NotACategory"));
        Assert.Null(AssetCategory.ArchiveFileNameFor(null));
    }
}
