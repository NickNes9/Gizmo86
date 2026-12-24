using Gizmo86.Desktop;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class ControllerInputPreviewTests
{
    [Fact]
    public void FirstDeviceIsSelectedOnlyWhenThereIsNoSavedPreference()
    {
        var first = new DirectInputGamepadDevice(Guid.NewGuid(), "Xbox");
        var second = new DirectInputGamepadDevice(Guid.NewGuid(), "Adapter");
        Assert.Null(ControllerInputPreview.ResolveDevice([], null, ""));
        Assert.Equal(first, ControllerInputPreview.ResolveDevice([first, second], null, ""));
        Assert.Equal(second, ControllerInputPreview.ResolveDevice([first, second], null, second.Name));
        Assert.Null(ControllerInputPreview.ResolveDevice([first], second.InstanceGuid.ToString(), second.Name));
    }

    [Fact]
    public void DpadDisplaysBothAxesAndPrefersAnActivePovHat()
    {
        var left = new ControllerPreviewInput("x", "Axis", "PVX", "− PVX", true, 4, "− Left", -1);
        var down = new ControllerPreviewInput("y", "Axis", "PVY", "+ PVY", true, 5, "+ Down", 1);
        var hat = new ControllerPreviewInput("hat", "D-pad", "Hat", "Up-right (PVX=+100%, PVY=-100%)",
            true, null, null, null);
        Assert.Equal((-1, 1), ControllerInputPreview.ReadDpad(null, left, down));
        Assert.Equal((1, -1), ControllerInputPreview.ReadDpad(hat, left, down));
        Assert.Equal((0, 1), ControllerInputPreview.ReadDpad(hat with { IsActive = false },
            left with { IsActive = false }, down));
    }

    [Fact]
    public void DiagramShowsACompactSubsetAndKeepsManuallySelectedCustomInputVisible()
    {
        var raw = Enumerable.Range(0, 6).Select(i => Input($"axis{i}", "Axis"))
            .Concat(Enumerable.Range(0, 3).Select(i => Input($"hat{i}", "D-pad")))
            .Concat(Enumerable.Range(0, 22).Select(i => Input($"button{i}", "Button"))).ToArray();

        var diagram = ControllerInputPreview.PickDiagramInputs(raw, "button20", 4);

        Assert.Equal(8, diagram.Count);
        Assert.Contains(diagram, input => input.Key == "button20");
        Assert.Equal(3, diagram.Count(input => input.Kind == "Axis"));
        Assert.Single(diagram.Where(input => input.Kind == "D-pad"));
        Assert.Equal(31, raw.Length);

        static ControllerPreviewInput Input(string key, string kind) => new(key, kind, key, "", false, null, null, null);
    }

    [Fact]
    public void SavedGuidWinsOverDuplicateNamesAndReconnectsWithoutChangingIdentity()
    {
        Guid targetId = Guid.NewGuid();
        var connected = new[]
        {
            new DirectInputGamepadDevice(Guid.NewGuid(), "USB Gamepad"),
            new DirectInputGamepadDevice(targetId, "USB Gamepad")
        };

        Assert.Equal(targetId, ControllerInputPreview.ResolveDevice(connected, targetId.ToString("D"), "USB Gamepad")?.InstanceGuid);
        Assert.Null(ControllerInputPreview.ResolveDevice(connected.Take(1).ToArray(), targetId.ToString("D"), "USB Gamepad"));
        Assert.Equal(targetId, ControllerInputPreview.ResolveDevice(
            [new DirectInputGamepadDevice(targetId, "USB Gamepad")], targetId.ToString("D"), "USB Gamepad")?.InstanceGuid);
    }

    [Fact]
    public void LegacyNameMigratesOnlyWhenItIdentifiesOneConnectedDevice()
    {
        var unique = new[] { new DirectInputGamepadDevice(Guid.NewGuid(), "Adapter Controller") };
        Assert.Equal(unique[0], ControllerInputPreview.ResolveDevice(unique, null, "adapter controller"));

        var ambiguous = new[]
        {
            new DirectInputGamepadDevice(Guid.NewGuid(), "Adapter Controller"),
            new DirectInputGamepadDevice(Guid.NewGuid(), "Adapter Controller")
        };
        Assert.Null(ControllerInputPreview.ResolveDevice(ambiguous, null, "Adapter Controller"));
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(25, true)]
    public void PreviewDeadzoneChangesAxisHighlightWithoutChangingButtonOrPovState(int axisPercent, bool expectedAxisActive)
    {
        var layout = new DirectInputGamepadInput[]
        {
            new("lx", "Axis", "LX", 1),
            new("button", "Button", "Button 1", 11),
            new("pov", "D-pad", "POV 1", null)
        };
        // These are synthetic readings from the fake device; no controller or game is opened.
        var readings = new DirectInputGamepadInputReading[]
        {
            new("lx", "Right", true, 1, "Right", axisPercent / 100.0),
            new("button", "Pressed", true, 11),
            new("pov", "Up", true, 4, "Up")
        };

        var preview = ControllerInputPreview.Reclassify(layout, readings, 20);

        Assert.Equal(expectedAxisActive, preview.Single(input => input.Key == "lx").IsActive);
        Assert.True(preview.Single(input => input.Key == "button").IsActive);
        Assert.True(preview.Single(input => input.Key == "pov").IsActive);
        string axisValue = preview.Single(input => input.Key == "lx").Value;
        Assert.Contains(expectedAxisActive ? "LX" : "Center", axisValue);
        var axis = preview.Single(input => input.Key == "lx");
        Assert.Equal(expectedAxisActive,
            ControllerInputPreview.TryGetAssignment(axis, out _, out _, out _));
    }

    [Fact]
    public void SelectedPhysicalButtonCanBeAssignedWithoutChangingItsInputCode()
    {
        var input = new ControllerPreviewInput("b0", "Button", "Button 1", "Pressed", true, 11, null, null);

        Assert.True(ControllerInputPreview.TryGetAssignment(input, out int code, out string? direction, out string reason));

        Assert.Equal(11, code);
        Assert.Null(direction);
        Assert.Empty(reason);
    }

    [Theory]
    [InlineData("+ Right", "Right")]
    [InlineData("- Left", "Left")]
    [InlineData("- Up", "Up")]
    [InlineData("+ Down", "Down")]
    [InlineData(null, null)]
    public void AxisAssignmentRequiresAnObservedDirection(string? observedDirection, string? expectedDirection)
    {
        var input = new ControllerPreviewInput("lx", "Axis", "LX", "Centered", false, 1,
            observedDirection, 0);

        Assert.Equal(expectedDirection is not null,
            ControllerInputPreview.TryGetAssignment(input, out int code, out string? direction, out string reason));
        if (expectedDirection is not null)
        {
            Assert.Equal(1, code);
            Assert.Equal(expectedDirection, direction);
            Assert.Empty(reason);
        }
        else
        {
            Assert.Contains("Move the axis", reason);
        }
    }

    [Theory]
    [InlineData("− Left", "Left")]
    [InlineData("− Up", "Up")]
    [InlineData("− Negative", "Negative")]
    [InlineData("+ Right", "Right")]
    public void DirectInputSignedAxisLabelsRemainAssignable(string capturedDirection, string expectedDirection)
    {
        var layout = new[] { new DirectInputGamepadInput("axis", "Axis", "Stick axis", 1) };
        var reading = new[] { new DirectInputGamepadInputReading("axis", capturedDirection, true, 1,
            capturedDirection, capturedDirection.StartsWith("− ", StringComparison.Ordinal) ? -1 : 1) };

        ControllerPreviewInput input = ControllerInputPreview.Reclassify(layout, reading, 20).Single();

        Assert.True(ControllerInputPreview.TryGetAssignment(input, out int code, out string? direction, out string reason), reason);
        Assert.Equal(1, code);
        Assert.Equal(expectedDirection, direction);
    }

    [Fact]
    public void PovCardinalDirectionUsesCapturedAxisButDiagonalRemainsUnsupported()
    {
        var layout = new[] { new DirectInputGamepadInput("pov", "D-pad", "POV 1 (PVX/PVY)", null) };
        var cardinal = ControllerInputPreview.Reclassify(layout,
            [new DirectInputGamepadInputReading("pov", "Up", true, 5, "- Up")], 20).Single();
        var diagonal = ControllerInputPreview.Reclassify(layout,
            [new DirectInputGamepadInputReading("pov", "Up-right", true, null, null)], 20).Single();

        Assert.Equal(5, cardinal.GamepadInputCode);
        Assert.True(ControllerInputPreview.TryGetAssignment(cardinal, out int code, out string? direction, out _));
        Assert.Equal(5, code);
        Assert.Equal("Up", direction);
        Assert.Null(diagonal.GamepadInputCode);
        Assert.False(ControllerInputPreview.TryGetAssignment(diagonal, out _, out _, out _));
    }
}
