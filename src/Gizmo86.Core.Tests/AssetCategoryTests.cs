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
        // The four .arc images are not archives, so this table must not claim them: it maps
        // archive file names to the category the archive holds, and there is no table to read.
        // They are filed under Images by ForStandaloneImageFileName below instead, and the
        // catalog still reports no category for any of them.
        Assert.Null(AssetCategory.ForArchiveFileName(fileName));
    }

    [Theory]
    [InlineData("brush.arc")]
    [InlineData("Splash.arc")]
    [InlineData("SPLASH.ARC")]
    [InlineData("damp.arc")]
    [InlineData("fade.arc")]
    [InlineData("brush")]        // bare stem, as ForArchiveFileName accepts
    public void FilesTheDataDirectoryHoldsThatAreNotArchivesGetTheImagesCategory(string fileName)
    {
        Assert.Equal(AssetCategory.ImagesCategory, AssetCategory.ForStandaloneImageFileName(fileName));
    }

    [Theory]
    [InlineData("textures.arc")]
    [InlineData("textures")]
    [InlineData("junk.arc")]
    [InlineData("index.ind")]
    [InlineData("")]
    [InlineData(null)]
    public void NothingElseInTheDataDirectoryIsAStandaloneImage(string? fileName)
    {
        // The bound on the table above. Widened to every .arc the catalog could not read, a
        // corrupt archive would come back as a raw copy under a category, indistinguishable from
        // a file the game ships.
        Assert.Null(AssetCategory.ForStandaloneImageFileName(fileName));
    }

    [Fact]
    public void TheImagesCategoryIsNotOneOfTheSixteenArchiveCategories()
    {
        // "Images" is filed by name, not by archive, so it is deliberately outside the table the
        // other sixteen come from: ArchiveFileNameFor must not invent an archive for it.
        Assert.Equal("Images", AssetCategory.ImagesCategory);
        Assert.Null(AssetCategory.ArchiveFileNameFor(AssetCategory.ImagesCategory));
        Assert.DoesNotContain(AssetCategory.All, pair => pair.Name == AssetCategory.ImagesCategory);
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
