namespace Gizmo86.Desktop.ViewModels;

// One fixed-height row of thumbnail cards, and the reason the thumbnail grid is a virtualized list
// of these rather than a wrap panel of one item per entry.
//
// Avalonia.Controls 12.1.3 exposes VirtualizingStackPanel and VirtualizingCarouselPanel and no
// virtualizing wrap layout, so a grid whose item is one card realises a card per entry and keeps it:
// a cell that is never detached from the visual tree never releases its decoded bitmap. Banding puts
// CardsPerRow entries in each item, so the number of realised cards is a function of the viewport
// rather than of the archive.
//
// The cells are the same CatalogEntryRow objects the details list shows, not copies. The bands for
// the largest archive on the installed game - 3,584 entries - are 3,584 references and no second
// copy of any entry.
public sealed class ThumbnailBand
{
    public ThumbnailBand(IReadOnlyList<CatalogEntryRow> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        Cells = cells;
    }

    public IReadOnlyList<CatalogEntryRow> Cells { get; }
}
