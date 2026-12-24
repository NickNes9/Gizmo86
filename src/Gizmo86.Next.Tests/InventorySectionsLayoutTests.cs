using System.Drawing;
using System.Windows.Forms;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class InventorySectionsLayoutTests
{
    [Theory]
    [InlineData("stink-bomb", true, false)]
    [InlineData("STINK-BOMB", true, false)]
    [InlineData("torch", false, false)]
    [InlineData("custom-item", true, true)]
    public void StinkBombGroupsWithOriginalItemsWithoutChangingCandidateMetadata(
        string id, bool isCandidate, bool expectedCustomSection)
    {
        Assert.Equal(expectedCustomSection, InventorySectionsLayout.IsCustomItem(id, isCandidate));
    }

    [Fact]
    public void SectionsStackWithHorizontalDividerAtFullAvailableWidth()
    {
        using var original = new Panel { Name = "original", Dock = DockStyle.Top, AutoSize = true };
        using var custom = new Panel { Name = "custom", Dock = DockStyle.Top, AutoSize = true };
        Color expectedDivider = Color.FromArgb(70, 84, 102);

        using TableLayoutPanel groups = InventorySectionsLayout.Create(original, custom, expectedDivider, 1, 8);

        Assert.Equal(1, groups.ColumnCount);
        Assert.Equal(3, groups.RowCount);
        Assert.True(groups.AutoSize);
        Assert.Same(original, groups.GetControlFromPosition(0, 0));
        var divider = Assert.IsType<Panel>(groups.GetControlFromPosition(0, 1));
        Assert.Equal(expectedDivider, divider.BackColor);
        Assert.Equal("Divider between original and custom items", divider.AccessibleName);
        Assert.Same(custom, groups.GetControlFromPosition(0, 2));
    }

    [Theory]
    [InlineData(0, 8, "dividerThickness")]
    [InlineData(1, -1, "verticalPadding")]
    public void RejectsInvalidDividerMeasurements(int thickness, int padding, string parameter)
    {
        using var original = new Panel();
        using var custom = new Panel();

        var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
            InventorySectionsLayout.Create(original, custom, Color.Gray, thickness, padding));

        Assert.Equal(parameter, error.ParamName);
    }
}
