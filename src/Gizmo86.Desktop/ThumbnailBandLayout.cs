using Avalonia;
using Avalonia.Controls;

namespace Gizmo86.Desktop;

// What the window needs from the thumbnail grid's markup, and the two ranges of entries it can ask
// for from what it finds there.
//
// It is here rather than in CatalogViewModel because reading a realised container is an Avalonia
// question: ItemsControl.GetRealizedContainers and IndexFromContainer are the panel's own account of
// what it has built, and the model is kept free of Avalonia types. The arithmetic below is therefore
// also here, next to the read that feeds it, and neither of them touches a control.
//
// The card's width and height are not written here. They are declared once in MainWindow.axaml, and
// the keys below are how the window finds that declaration: DeclaredWidth is what cuts the entries
// into bands of CardsPerRow, and DeclaredHeight is what a scroll offset is divided by when the grid
// has not built a band to read instead. Both are the layout's own numbers rather than copies of them,
// so there is no second declaration that could disagree.
public static class ThumbnailBandLayout
{
    // The x:Key of each declaration in MainWindow.axaml's Window.Resources. The names are repeated
    // in the markup because a resource key is a string, and
    // TheCardSizeIsDeclaredOnceInTheMarkupSoTheWindowAndTheLayoutReadTheSameNumbers reads both files
    // and fails if the two ever name different keys - which matters because a key nothing declares is
    // indistinguishable here from no declaration at all: the grid would fall back to one card per
    // band and the offset fallback would have no height to divide by.
    public const string WidthKey = "ThumbnailCardWidth";

    public const string HeightKey = "ThumbnailCardHeight";

    // The declared value, or null when the host has no such resource or it is not a usable number -
    // in which case the caller has no number to work from and asks for nothing rather than guessing
    // one. The window's own resources are found from the window because the lookup walks the element
    // it is asked about and its parents.
    public static double? DeclaredWidth(StyledElement host) => Declared(host, WidthKey);

    public static double? DeclaredHeight(StyledElement host) => Declared(host, HeightKey);

    private static double? Declared(StyledElement host, object key) =>
        host.TryGetResource(key, null, out object? value) && value is double size && size > 0
            ? size
            : null;

    // The range the window asks for. The bands the panel has built are the answer whenever it has
    // built any: the offset is not consulted at all in that case, so no height can move the range
    // and there is no number here that the layout has to agree with. The offset is the fallback for
    // the one ask that arrives before anything is built - the mode toggle, a resize, a freshly
    // listed archive - and it is only reachable when the grid has no container to read, which is why
    // declaredBandHeight may be null and why then nothing is asked for.
    public static (int First, int Count) VisibleRange(
        int? firstRealisedBand,
        int? lastRealisedBand,
        int cardsPerBand,
        int entryCount,
        double offsetY,
        double viewportHeight,
        double? declaredBandHeight)
    {
        if (firstRealisedBand is { } first && lastRealisedBand is { } last)
            return RangeOfRealisedBands(first, last, cardsPerBand, entryCount);

        return declaredBandHeight is { } height
            ? RangeFromOffset(offsetY, viewportHeight, height, cardsPerBand, entryCount)
            : (0, 0);
    }

    // The entries a run of realised bands covers, which is the range on screen. Derived from the
    // bands themselves rather than from a height, so nothing here has to agree with the layout: a
    // band the panel has built is asked for whatever its height turns out to be.
    //
    // The band indices are clamped into the bands that exist, because a container left over from a
    // longer list is a real shape - the archive is replaced whole when another one is selected - and
    // a stale container must not read past the end of the entries.
    public static (int First, int Count) RangeOfRealisedBands(int firstBand, int lastBand, int cardsPerBand, int entryCount)
    {
        if (cardsPerBand < 1 || entryCount <= 0 || lastBand < firstBand)
            return (0, 0);

        int bands = BandCount(entryCount, cardsPerBand);
        firstBand = Math.Clamp(firstBand, 0, bands - 1);
        lastBand = Math.Clamp(lastBand, firstBand, bands - 1);
        int first = firstBand * cardsPerBand;
        return (first, Math.Min((lastBand + 1) * cardsPerBand, entryCount) - first);
    }

    // The entries a scroll offset names, for the ask that arrives before the grid has built
    // anything - the mode toggle, a resize, a freshly listed archive. The one place a height is
    // divided, and the height is the band's own declared one, so a layout that gives a band a
    // different height only makes this range approximate for that one ask: the ask after the first
    // layout pass reads the built bands instead. One band beyond the viewport's own, because a
    // scroll can stop between two bands and this is the ask that has to cover the band it stopped in.
    public static (int First, int Count) RangeFromOffset(double offsetY, double viewportHeight, double bandHeight, int cardsPerBand, int entryCount)
    {
        if (bandHeight <= 0 || cardsPerBand < 1 || entryCount <= 0)
            return (0, 0);

        int bands = BandCount(entryCount, cardsPerBand);
        int firstBand = Math.Clamp((int)Math.Floor(Math.Max(0, offsetY) / bandHeight), 0, bands - 1);
        int fitting = Math.Clamp((int)Math.Ceiling(Math.Max(0, viewportHeight) / bandHeight) + 1, 1, bands);

        int first = firstBand * cardsPerBand;
        return (first, Math.Min(fitting * cardsPerBand, entryCount - first));
    }

    private static int BandCount(int entryCount, int cardsPerBand) => (entryCount + cardsPerBand - 1) / cardsPerBand;
}
