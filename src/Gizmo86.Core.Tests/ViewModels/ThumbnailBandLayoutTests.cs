using System.Globalization;
using System.Xml.Linq;
using Avalonia.Controls;
using Gizmo86.Desktop;
using Gizmo86.Desktop.ViewModels;

namespace Gizmo86.Core.Tests.ViewModels;

// The window's read of the thumbnail grid, and the two ranges of entries that read can produce.
//
// These are the cases behind the band height being stated once. A band's realised height is the
// height the band declares plus whatever the item template around it contributes, and a window that
// worked the visible range out by dividing the scroll offset by its own copy of that number would
// drift from the layout and leave bands nobody ever asked for - a grey cell rather than a failure.
// So the range comes from the bands the panel says it has built, the declared height is only what
// the one ask before any band exists can divide by, and both numbers come from the markup rather
// than from this repository's memory of it.
public sealed class ThumbnailBandLayoutTests
{
    [Fact]
    public void TheRealisedBandRangeIsEveryEntryOfThoseBandsAndNothingBeforeOrAfter()
    {
        const int cardsPerBand = 6;
        const int entryCount = 50;                        // nine bands, the last one holding two

        // The top of the list: the first four bands, which is what a grid that has just been laid out
        // has built.
        Assert.Equal((0, 24), ThumbnailBandLayout.RangeOfRealisedBands(0, 3, cardsPerBand, entryCount));

        // One band in the middle, which is what a scroll of a few pixels realises.
        Assert.Equal((18, 6), ThumbnailBandLayout.RangeOfRealisedBands(3, 3, cardsPerBand, entryCount));

        // Down to the short last band, whose count is the entries left rather than a full band. A
        // range that returned a full band here would read past the end of the list and ask the model
        // for rows that are not there.
        Assert.Equal((48, 2), ThumbnailBandLayout.RangeOfRealisedBands(8, 8, cardsPerBand, entryCount));
        Assert.Equal((42, 8), ThumbnailBandLayout.RangeOfRealisedBands(7, 8, cardsPerBand, entryCount));

        // A container left over from a longer list - the archive is replaced whole when another one
        // is selected - is clamped into the bands that exist rather than read past the end.
        Assert.Equal((48, 2), ThumbnailBandLayout.RangeOfRealisedBands(11, 40, cardsPerBand, entryCount));
        Assert.Equal((0, 6), ThumbnailBandLayout.RangeOfRealisedBands(-4, -1, cardsPerBand, entryCount));

        // A run that is empty, a list that is empty and a card count that is not a count all ask for
        // nothing, which is what the window does with a range of zero.
        Assert.Equal((0, 0), ThumbnailBandLayout.RangeOfRealisedBands(4, 3, cardsPerBand, entryCount));
        Assert.Equal((0, 0), ThumbnailBandLayout.RangeOfRealisedBands(0, 0, cardsPerBand, 0));
        Assert.Equal((0, 0), ThumbnailBandLayout.RangeOfRealisedBands(0, 0, 0, entryCount));
    }

    [Fact]
    public void TheOffsetRangeIsOnlyTheAskThatArrivesBeforeAnyBandHasBeenBuilt()
    {
        const int cardsPerBand = 6;
        const int entryCount = 50;
        // A band height that is not the one the markup declares, because this test is about the
        // arithmetic and has nothing to say about what a band measures. Nothing here can pass by
        // agreeing with MainWindow.axaml, which is the point of the declaration being read from
        // there rather than restated in a test.
        const double bandHeight = 100;

        // The bands the viewport holds, and one spare so a scroll that stops between two bands is
        // covered even though the grid has not built them yet. This is the arithmetic the container
        // read replaced, kept for the one case the container read cannot answer.
        Assert.Equal((0, 24), ThumbnailBandLayout.RangeFromOffset(0, 280, bandHeight, cardsPerBand, entryCount));
        Assert.Equal((18, 24), ThumbnailBandLayout.RangeFromOffset(300, 280, bandHeight, cardsPerBand, entryCount));

        // An offset inside a band floors to the band that contains it, so the first entry asked for
        // is the first of that band rather than one in the middle of it - 300 and 340 are the same
        // band, 400 is the one after.
        Assert.Equal((18, 24), ThumbnailBandLayout.RangeFromOffset(340, 280, bandHeight, cardsPerBand, entryCount));
        Assert.Equal((24, 24), ThumbnailBandLayout.RangeFromOffset(400, 280, bandHeight, cardsPerBand, entryCount));

        // Past the end of the list, and at a viewport that holds more bands than are left.
        Assert.Equal((48, 2), ThumbnailBandLayout.RangeFromOffset(99_999, 280, bandHeight, cardsPerBand, entryCount));
        Assert.Equal((0, 50), ThumbnailBandLayout.RangeFromOffset(0, 99_999, bandHeight, cardsPerBand, entryCount));

        // A negative offset is a scroller that has been dragged past its own start, and an empty
        // viewport is a grid that has not been laid out: both are answered from the top of the list.
        Assert.Equal((0, 6), ThumbnailBandLayout.RangeFromOffset(-50, 0, bandHeight, cardsPerBand, entryCount));

        // No declared height means no arithmetic, and the window asks for nothing rather than
        // inventing a number to divide by.
        Assert.Equal((0, 0), ThumbnailBandLayout.RangeFromOffset(0, 280, 0, cardsPerBand, entryCount));
        Assert.Equal((0, 0), ThumbnailBandLayout.RangeFromOffset(0, 280, bandHeight, cardsPerBand, 0));
        Assert.Equal((0, 0), ThumbnailBandLayout.RangeFromOffset(0, 280, bandHeight, 0, entryCount));
    }

    [Fact]
    public void TheBandsThePanelHasBuiltAreTheAnswerAndTheOffsetOnlySpeaksWhenThereAreNone()
    {
        const int cardsPerBand = 6;
        const int entryCount = 50;
        const double bandHeight = 100;              // the arithmetic's own height, as above

        // Bands 3 and 4 built, with an offset that would name a completely different part of the
        // list and a declared height to divide it by. The offset is not consulted, so the range is
        // the two bands whatever the layout has done with heights - which is the whole of why the
        // declared height is a fallback rather than a number to keep in step.
        Assert.Equal((18, 12), ThumbnailBandLayout.VisibleRange(3, 4, cardsPerBand, entryCount, 99_999, 280, bandHeight));
        // The same with no declared height at all: the read does not need one.
        Assert.Equal((18, 12), ThumbnailBandLayout.VisibleRange(3, 4, cardsPerBand, entryCount, 99_999, 280, null));

        // One band built at the top: the offset would say band 7, the container says band 0.
        Assert.Equal((0, 6), ThumbnailBandLayout.VisibleRange(0, 0, cardsPerBand, entryCount, 700, 280, bandHeight));

        // Nothing built, which is the ask that arrives before the first layout pass. Then the
        // declared height is all there is, and the offset names the band.
        Assert.Equal((0, 24), ThumbnailBandLayout.VisibleRange(null, null, cardsPerBand, entryCount, 0, 280, bandHeight));
        Assert.Equal((18, 24), ThumbnailBandLayout.VisibleRange(null, null, cardsPerBand, entryCount, 340, 280, bandHeight));
        Assert.Equal((24, 24), ThumbnailBandLayout.VisibleRange(null, null, cardsPerBand, entryCount, 400, 280, bandHeight));

        // Nothing built and nothing declared: the window has no number and no container, so it asks
        // for nothing rather than for a guess.
        Assert.Equal((0, 0), ThumbnailBandLayout.VisibleRange(null, null, cardsPerBand, entryCount, 700, 280, null));

        // A half-read pair of indices - which is what a container that is not in this list would
        // produce - is not a band range, and the offset takes over rather than a negative count
        // reaching the model.
        Assert.Equal((0, 24), ThumbnailBandLayout.VisibleRange(2, null, cardsPerBand, entryCount, 0, 280, bandHeight));
        Assert.Equal((0, 0), ThumbnailBandLayout.VisibleRange(null, 2, cardsPerBand, entryCount, 0, 280, null));
    }

    [Fact]
    public void TheDeclaredCardSizeIsReadFromTheMarkupAndIsAbsentWhenNothingDeclaresIt()
    {
        var host = new Border();
        var resources = new ResourceDictionary();

        // Nothing declared: no number to work from, which the window turns into asking for nothing
        // rather than a default that might be the wrong one.
        host.Resources = resources;
        Assert.Null(ThumbnailBandLayout.DeclaredWidth(host));
        Assert.Null(ThumbnailBandLayout.DeclaredHeight(host));

        // Declared, and read back by the key the code names. The values are not the ones the markup
        // uses, so this cannot pass by restating them: it is the lookup that is under test, and the
        // markup's own values are what the last test reads.
        resources.Add(ThumbnailBandLayout.WidthKey, 137d);
        resources.Add(ThumbnailBandLayout.HeightKey, 61d);
        Assert.Equal(137d, ThumbnailBandLayout.DeclaredWidth(host));
        Assert.Equal(61d, ThumbnailBandLayout.DeclaredHeight(host));

        // A declaration that is not a usable size is no declaration: zero would divide a viewport by
        // itself, and the entry count is floored at one instead.
        resources[ThumbnailBandLayout.HeightKey] = 0d;
        Assert.Null(ThumbnailBandLayout.DeclaredHeight(host));
    }

    [Fact]
    public void TheCardSizeIsDeclaredOnceInTheMarkupSoTheWindowAndTheLayoutReadTheSameNumbers()
    {
        // The markup, read as markup. A resource key is a string in XAML and a constant in C#, so
        // the two files name the same keys and this is where that is checked: the window asks for
        // the size by key, and a key the markup does not declare leaves it with nothing to work
        // from, which the case above shows is not a number it can fall back on.
        XDocument markup = XDocument.Load(MainWindowMarkup());
        XElement root = markup.Root!;
        XNamespace avalonia = root.Name.Namespace;
        XNamespace xaml = XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml");

        XElement[] declared = [.. root.Element(avalonia + "Window.Resources")!.Elements(xaml + "Double")];
        Assert.Equal(
            [ThumbnailBandLayout.WidthKey, ThumbnailBandLayout.HeightKey,
                nameof(CatalogViewModel.ThumbnailContentWidth), nameof(CatalogViewModel.ThumbnailImageHeight)],
            declared.Select(d => d.Attribute(xaml + "Key")!.Value).ToArray());
        // A usable number, read back rather than restated, so this test cannot pin a value the
        // markup is free to change.
        Assert.All(declared, d => Assert.True(
            double.TryParse(d.Value, CultureInfo.InvariantCulture, out double size) && size > 0,
            $"{d.Attribute(xaml + "Key")!.Value} is not a usable size."));

        // The card, found by what makes it the card: it is the button that carries the row it
        // stands for. Every dimension it declares is one of the two declarations above.
        XElement card = markup.Descendants(avalonia + "Button").Single(b => b.Attribute("CommandParameter") is not null);
        Assert.Equal(Reference(ThumbnailBandLayout.WidthKey), card.Attribute("Width")!.Value);
        // No height of its own: the horizontal StackPanel gives it the band's cross-axis extent, so
        // the card cannot be a different height from the band that holds it.
        Assert.Null(card.Attribute("Height"));

        // The band, found by the cells it holds, and the band is what declares the height the
        // offset fallback divides by. Card and band take it from one declaration.
        XElement band = markup.Descendants(avalonia + "ItemsControl").Single(i => i.Attribute("ItemsSource")?.Value == "{Binding Cells}");
        Assert.Equal(Reference(ThumbnailBandLayout.HeightKey), band.Attribute("Height")!.Value);

        // And inside the band template, nowhere is a size written as a number. This is the assertion
        // that would fail if a card's height or a band's height were typed back in beside the
        // resource, which is the drift this whole arrangement exists to make impossible. What is left
        // inside a card is its content - the box the image is drawn in - which the card's extent
        // contains rather than the other way round, since a control with a declared height is
        // arranged at that height whatever its content asks for.
        XElement bandTemplate = band.Ancestors().Where(a => a.Name == avalonia + "DataTemplate").Last();
        HashSet<XElement> insideACard = [.. card.DescendantsAndSelf()];
        string[] sized = ["Width", "Height", "MinWidth", "MinHeight", "MaxWidth", "MaxHeight"];

        Assert.Empty(
            bandTemplate.DescendantsAndSelf()
                .Where(e => !insideACard.Contains(e))
                .SelectMany(e => e.Attributes())
                .Where(a => sized.Contains(a.Name.LocalName) && !a.Value.StartsWith('{'))
                .Select(a => $"{a.Parent!.Name.LocalName}.{a.Name.LocalName}={a.Value}"));
    }

    // The shape a DynamicResource for one of the two keys takes in the markup. Written here rather
    // than read out of the file, so the test above cannot pass by comparing the markup with itself:
    // if Avalonia's markup extension changed its name, the card's own assertion would fail.
    private static string Reference(string key) => $"{{DynamicResource {key}}}";

    // The window's markup, found by walking up from the test's own output directory to the solution
    // and back down to the project that owns it. Fails rather than skips: a drift guard that could
    // quietly not run is not a drift guard.
    private static string MainWindowMarkup()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Gizmo86.sln")))
            directory = directory.Parent;

        Assert.NotNull(directory);
        string path = Path.Combine(directory!.FullName, "src", "Gizmo86.Desktop", "MainWindow.axaml");
        Assert.True(File.Exists(path), $"{path} is missing, so the card size is declared nowhere this test can see.");
        return path;
    }
}
