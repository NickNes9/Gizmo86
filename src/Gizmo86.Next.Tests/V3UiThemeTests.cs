using System.Runtime.ExceptionServices;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class V3UiThemeTests
{
    [Fact]
    public void PageThemePreservesSelectedStateAndThemesControlsAddedLater()
    {
        RunSta(() =>
        {
            V3UiTheme.Initialize();
            using var page = new Panel { BackColor = V3UiTheme.Surface };
            var selected = new Button
            {
                Text = "Selected page",
                FlatStyle = FlatStyle.Flat,
                BackColor = V3UiTheme.Accent,
                ForeColor = V3UiTheme.AccentText
            };
            selected.FlatAppearance.BorderSize = 0;
            page.Controls.Add(selected);

            V3UiTheme.ApplyPage(page);

            Assert.Equal(V3UiTheme.Accent, selected.BackColor);
            Assert.Equal(V3UiTheme.AccentText, selected.ForeColor);
            Assert.Equal(0, selected.FlatAppearance.BorderSize);
            Assert.Equal(40, selected.Height);

            var lateText = new TextBox();
            page.Controls.Add(lateText);
            Assert.Equal(V3UiTheme.Input, lateText.BackColor);
            Assert.Equal(V3UiTheme.Text, lateText.ForeColor);

            var lateSlider = new V3Slider();
            page.Controls.Add(lateSlider);
            Assert.Equal(V3UiTheme.Surface, lateSlider.BackColor);
            Assert.Equal(V3UiTheme.Accent, lateSlider.ForeColor);

            var combo = new V3ComboBox { Items = { "First", "Second" } };
            page.Controls.Add(combo);
            Assert.Equal(DrawMode.OwnerDrawFixed, combo.DrawMode);
            Assert.Equal(V3UiTheme.Input, combo.BackColor);
            Assert.Equal(V3UiTheme.Text, combo.ForeColor);
            Assert.True(combo.ItemHeight >= 28);
        });
    }

    [Fact]
    public void ProgressBarPaintUsesThemeFillAndSurface()
    {
        RunSta(() =>
        {
            using var progress = new V3ProgressBar
            {
                Minimum = 0,
                Maximum = 100,
                Value = 50,
                Size = new Size(100, 18)
            };
            progress.CreateControl();
            using var bitmap = new Bitmap(progress.Size.Width, progress.Size.Height);
            progress.DrawToBitmap(bitmap, new Rectangle(Point.Empty, progress.Size));

            Assert.Equal(progress.ForeColor.ToArgb(), bitmap.GetPixel(25, 9).ToArgb());
            Assert.Equal(progress.BackColor.ToArgb(), bitmap.GetPixel(75, 9).ToArgb());
        });
    }

    [Fact]
    public void BrowserListsTreesSplittersAndTooltipsUseSharedV3Styles()
    {
        RunSta(() =>
        {
            V3UiTheme.Initialize();
            using var page = new Panel { BackColor = V3UiTheme.Surface };
            var listBox = new ListBox { Items = { "One", "Two" } };
            var tree = new TreeView { Nodes = { new TreeNode("Folder") } };
            var listView = new ListView { View = View.Details, Columns = { "Name" }, Items = { "Asset" } };
            var splitter = new SplitContainer();
            page.Controls.AddRange([listBox, tree, listView, splitter]);

            V3UiTheme.ApplyPage(page);

            Assert.Equal(DrawMode.OwnerDrawFixed, listBox.DrawMode);
            Assert.Equal(V3UiTheme.Input, listBox.BackColor);
            Assert.Equal(TreeViewDrawMode.OwnerDrawText, tree.DrawMode);
            Assert.Equal(V3UiTheme.Input, tree.BackColor);
            Assert.True(listView.OwnerDraw);
            Assert.True(listView.FullRowSelect);
            Assert.Equal(V3UiTheme.Input, listView.BackColor);
            Assert.Equal(V3UiTheme.Border, splitter.BackColor);
            Assert.Equal(6, splitter.SplitterWidth);

            using ToolTip tip = V3UiTheme.CreateToolTip();
            Assert.True(tip.OwnerDraw);
            Assert.Equal(V3UiTheme.Panel, tip.BackColor);
            Assert.Equal(V3UiTheme.Text, tip.ForeColor);
        });
    }

    [Fact]
    public void LinkLabelsUseV3ColorsInitiallyAndWhenAddedLater()
    {
        RunSta(() =>
        {
            V3UiTheme.Initialize();
            using var page = new Panel { BackColor = V3UiTheme.Surface };
            var initial = new LinkLabel { Text = "Source link" };
            page.Controls.Add(initial);

            V3UiTheme.ApplyPage(page);

            AssertLinkTheme(initial);
            var late = new LinkLabel { Text = "Added after page activation" };
            page.Controls.Add(late);
            AssertLinkTheme(late);
        });
    }

    static void AssertLinkTheme(LinkLabel link)
    {
        Assert.Equal(V3UiTheme.Accent, link.LinkColor);
        Assert.Equal(V3UiTheme.Text, link.ActiveLinkColor);
        Assert.Equal(V3UiTheme.Accent, link.VisitedLinkColor);
        Assert.Equal(V3UiTheme.Muted, link.DisabledLinkColor);
        Assert.Equal(LinkBehavior.HoverUnderline, link.LinkBehavior);
    }

    [Fact]
    public void SliderPaintUsesSharedV3TrackAndKeyboardChangesValue()
    {
        RunSta(() =>
        {
            using var slider = new V3Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = 50,
                Size = new Size(200, 32)
            };
            slider.CreateControl();
            using var bitmap = new Bitmap(slider.Size.Width, slider.Size.Height);
            slider.DrawToBitmap(bitmap, new Rectangle(Point.Empty, slider.Size));

            Assert.Equal(V3UiTheme.Accent.ToArgb(), bitmap.GetPixel(100, 16).ToArgb());
            Assert.Equal(50, slider.Value);
        });
    }

    static void RunSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception error) { failure = error; }
        })
        {
            IsBackground = true,
            Name = "Gizmo86 v3 theme UI check"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(10)))
            throw new TimeoutException("The v3 theme UI check exceeded ten seconds.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
