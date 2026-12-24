using System.Runtime.ExceptionServices;
using Gizmo86.Core.Archives;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class AssetBrowserResizeControllerTests
{
    [Fact]
    public void DragSnapAndWindowResizeKeepTheRealThumbnailGridAndPreferencesWithinAvailableSpace()
    {
        RunOnSta(() =>
        {
            using var host = new OffscreenForm
            {
                ClientSize = new Size(1200, 720),
                FormBorderStyle = FormBorderStyle.None,
                ShowInTaskbar = false,
                Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000)
            };
            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var browserPane = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            using var grid = new AssetThumbnailGrid((_, _, _, _) => null)
            {
                Dock = DockStyle.Fill,
                Visible = true
            };
            grid.SetThumbnailSize(84);
            grid.SetEntries("fixture", "fixture.arc", Enumerable.Range(0, 18)
                .Select(i => new ArcEntry($"asset-{i}", i, 1, 0, 0)).ToArray());
            var divider = new TestPanel { Dock = DockStyle.Right, Width = 6, Margin = Padding.Empty };
            browserPane.Controls.Add(grid);
            browserPane.Controls.Add(divider);
            body.Controls.Add(browserPane, 0, 0);
            body.Controls.Add(new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty }, 1, 0);
            host.Controls.Add(body);

            var resize = new AssetBrowserResizeController(body, browserPane, grid,
                initialWidth: 145, minimumListWidth: 150, minimumListDragWidth: 140, minimumPreviewWidth: 260);
            int savedBrowserWidth = 0;
            int savedColumns = 0;
            resize.LayoutPreferenceChanged += (width, columns) =>
            {
                savedBrowserWidth = width;
                savedColumns = columns;
            };
            bool browserVisible = true;
            bool thumbnailsVisible = true;
            resize.BindToBodyResize(() => browserVisible, () => thumbnailsVisible);
            int pointerX = 0;
            resize.BindDivider(divider, () => thumbnailsVisible, () => pointerX);

            host.Show();
            Application.DoEvents();
            body.PerformLayout();
            Application.DoEvents();

            resize.SnapToColumns(4);
            Assert.Equal(4, grid.VisibleColumnCount);
            Assert.Equal(grid.ClientWidthForColumns(4), grid.ClientSize.Width);

            int betweenColumns = divider.Width + grid.ClientWidthForColumns(2) + 20;
            pointerX = browserPane.Right;
            divider.RaiseMouseDown(new MouseEventArgs(MouseButtons.Left, 1, divider.Width / 2, 1, 0));
            pointerX = betweenColumns;
            divider.RaiseMouseMove(new MouseEventArgs(MouseButtons.None, 0, divider.Width + 20, 1, 0));
            Assert.Equal(betweenColumns, resize.BrowserWidth); // follows the pointer before release
            Assert.Equal(2, grid.VisibleColumnCount);
            divider.RaiseMouseUp(new MouseEventArgs(MouseButtons.Left, 1, divider.Width + 20, 1, 0));
            Assert.Equal(2, grid.VisibleColumnCount);
            // At this many rows WinForms adds the grid's vertical scrollbar. The splitter must
            // account for that chrome as well as the visible divider while keeping two full cards.
            Assert.Equal(grid.ClientWidthForColumns(2), grid.ClientSize.Width);
            Assert.Equal(browserPane.Width, resize.BrowserWidth);
            Assert.True(browserPane.Width - grid.ClientSize.Width >= divider.Width);

            resize.SnapToColumns(5);
            Assert.Equal(5, grid.VisibleColumnCount);
            host.ClientSize = new Size(500, 720);
            Application.DoEvents();
            body.PerformLayout();
            Application.DoEvents();
            Assert.InRange(grid.VisibleColumnCount, 1, 2);
            Assert.Equal(5, resize.PreferredColumnCount);
            Assert.True(browserPane.Width + 260 <= body.ClientSize.Width);

            host.ClientSize = new Size(1200, 720);
            Application.DoEvents();
            body.PerformLayout();
            Application.DoEvents();
            Assert.Equal(5, grid.VisibleColumnCount);
            Assert.Equal(5, resize.PreferredColumnCount);
            Assert.Equal(grid.ClientWidthForColumns(5), grid.ClientSize.Width);

            // The loose-files view replaces the archive browser controls. Reopening the archive
            // page must seed the new controller with the last width and preferred card columns.
            Assert.Equal(resize.BrowserWidth, savedBrowserWidth);
            Assert.Equal(resize.PreferredColumnCount, savedColumns);
            var reopened = new AssetBrowserResizeController(body, browserPane, grid,
                initialWidth: savedBrowserWidth, minimumListWidth: 150, minimumListDragWidth: 140,
                minimumPreviewWidth: 260, initialPreferredColumnCount: savedColumns);
            Assert.Equal(savedBrowserWidth, reopened.BrowserWidth);
            Assert.Equal(savedColumns, reopened.PreferredColumnCount);
            reopened.SnapToColumns(savedColumns);
            Assert.Equal(savedColumns, grid.VisibleColumnCount);

            // Small thumbnails keep at least three columns when the pane is dragged
            // narrower; medium/large thumbnails can still use one when space is tight.
            reopened.SetMinimumThumbnailColumns(3);
            reopened.SnapToColumns(1);
            Assert.Equal(3, grid.VisibleColumnCount);
            reopened.SetMinimumThumbnailColumns(1);
            reopened.SnapToColumns(1);
            Assert.Equal(1, grid.VisibleColumnCount);

            host.Hide();
        });
    }

    static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    sealed class OffscreenForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    sealed class TestPanel : Panel
    {
        public void RaiseMouseDown(MouseEventArgs args) => OnMouseDown(args);
        public void RaiseMouseMove(MouseEventArgs args) => OnMouseMove(args);
        public void RaiseMouseUp(MouseEventArgs args) => OnMouseUp(args);
    }
}
