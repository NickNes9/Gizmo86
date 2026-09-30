using Avalonia;
using Avalonia.Controls;

namespace Gizmo86.Desktop.Controls;

/// <summary>Gives an image the largest square viewport that fits the remaining preview pane.</summary>
public sealed class SquarePreviewSurface : Decorator
{
    protected override Size MeasureOverride(Size availableSize)
    {
        double side = Math.Min(availableSize.Width, availableSize.Height);
        if (!double.IsFinite(side) || side < 0)
        {
            Child?.Measure(availableSize);
            return Child?.DesiredSize ?? default;
        }

        var square = new Size(side, side);
        Child?.Measure(square);
        return square;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double side = Math.Min(finalSize.Width, finalSize.Height);
        if (Child is not null && side >= 0)
            Child.Arrange(new Rect((finalSize.Width - side) / 2, (finalSize.Height - side) / 2, side, side));
        return finalSize;
    }
}
