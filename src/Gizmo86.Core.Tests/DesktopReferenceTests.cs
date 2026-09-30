using Gizmo86.Desktop;

namespace Gizmo86.Core.Tests;

// The one thing this file exists to establish: the test project can reference the Avalonia
// desktop project and construct its view models headlessly. Everything in the catalog browser
// is tested through Gizmo86.Core.Tests, and that only works if this reference resolves. If it
// does not, the fallback is a separate Gizmo86.Desktop.Tests project or moving the view model
// into a class library - decide then, not after a view model is built on top of it.
public class DesktopReferenceTests
{
    [Fact]
    public void TheDesktopViewModelIsReachableAndAvaloniaFree()
    {
        var model = new MainWindowViewModel();
        Assert.NotNull(model);
        // If CatalogViewModel has landed by the time this runs, construct it too - the point is
        // that neither type needs a running Avalonia application to be built.
    }
}
