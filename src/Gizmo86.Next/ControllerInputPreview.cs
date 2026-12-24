using Gizmo86.Desktop;

/// <summary>Stable selection/metering helpers shared by the controller page and its fake-device tests.</summary>
internal static class ControllerInputPreview
{
    internal static (int X, int Y) ReadDpad(ControllerPreviewInput? pov,
        ControllerPreviewInput? horizontal, ControllerPreviewInput? vertical)
    {
        if (pov is { IsActive: true })
        {
            // The capture display starts with a cardinal or diagonal name, followed by raw values.
            string direction = pov.Value.Split(' ', 2)[0];
            return (direction.Contains("left", StringComparison.OrdinalIgnoreCase) ? -1 :
                    direction.Contains("right", StringComparison.OrdinalIgnoreCase) ? 1 : 0,
                direction.Contains("up", StringComparison.OrdinalIgnoreCase) ? -1 :
                    direction.Contains("down", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
        }

        return (AxisSign(horizontal), AxisSign(vertical));

        static int AxisSign(ControllerPreviewInput? input) =>
            input is { IsActive: true, NormalizedValue: double value } && double.IsFinite(value)
                ? Math.Sign(value) : 0;
    }

    public static IReadOnlyList<ControllerPreviewInput> PickDiagramInputs(
        IReadOnlyList<ControllerPreviewInput> inputs, string? selectedKey, int columns)
    {
        int capacity = Math.Clamp(columns, 2, 5) * 2;
        var sampled = inputs.Where(input => input.Kind == "Axis").Take(capacity == 4 ? 2 : 3)
            .Concat(inputs.Where(input => input.Kind == "D-pad").Take(1))
            .Concat(inputs.Where(input => input.Kind == "Button"))
            .Take(capacity).ToList();
        if (sampled.Count < capacity)
            sampled.AddRange(inputs.Where(input => sampled.All(item => item.Key != input.Key))
                .Take(capacity - sampled.Count).ToArray());
        if (inputs.FirstOrDefault(input => input.Key == selectedKey) is { } selected &&
            !sampled.Any(input => input.Key == selected.Key))
        {
            int replaceAt = sampled.FindLastIndex(input => input.Kind == selected.Kind);
            if (replaceAt >= 0) sampled[replaceAt] = selected;
            else if (sampled.Count < capacity) sampled.Add(selected);
            else sampled[^1] = selected;
        }
        return sampled;
    }

    public static DirectInputGamepadDevice? ResolveDevice(
        IReadOnlyList<DirectInputGamepadDevice> connected, string? savedInstanceId, string? legacyName)
    {
        if (Guid.TryParse(savedInstanceId, out Guid savedGuid) && savedGuid != Guid.Empty)
            return connected.FirstOrDefault(device => device.InstanceGuid == savedGuid);

        if (string.IsNullOrWhiteSpace(legacyName))
            return connected.FirstOrDefault();

        DirectInputGamepadDevice[] legacyMatches = connected
            .Where(device => string.Equals(device.Name, legacyName, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        // Old profile drafts only persisted the display name. Migrate that value
        // only when it uniquely identifies a connected device.
        return legacyMatches.Length == 1 ? legacyMatches[0] : null;
    }

    public static IReadOnlyList<ControllerPreviewInput> Reclassify(
        IReadOnlyList<DirectInputGamepadInput> layout,
        IReadOnlyList<DirectInputGamepadInputReading> readings,
        int previewDeadzonePercent)
    {
        double threshold = Math.Clamp(previewDeadzonePercent, 0, 80) / 100.0;
        var byKey = readings.ToDictionary(reading => reading.Key, StringComparer.Ordinal);
        return layout.Select(input =>
        {
            if (!byKey.TryGetValue(input.Key, out DirectInputGamepadInputReading? reading))
                return new ControllerPreviewInput(input.Key, input.Kind, input.Name, "Waiting…", false,
                    input.GamepadInputCode, null, null);

            bool active = input.Kind == "Axis" && reading.NormalizedValue is double value
                ? Math.Abs(value) > threshold
                : reading.IsActive;
            string display = reading.Value;
            if (input.Kind == "Axis" && reading.NormalizedValue is double normalized)
            {
                string direction = normalized < 0 ? "−" : "+";
                display = Math.Abs(normalized) <= threshold
                    ? $"Center ({normalized:+0.00;-0.00;0.00})"
                    : $"{direction} {input.Name} ({normalized:+0.00;-0.00;0.00})";
            }
            return new ControllerPreviewInput(input.Key, input.Kind, input.Name, display, active,
                reading.GamepadInputCode ?? input.GamepadInputCode,
                input.Kind == "Axis" && !active ? null : reading.DirectionLabel, reading.NormalizedValue);
        }).ToArray();
    }

    public static bool TryGetAssignment(ControllerPreviewInput? input, out int code, out string? direction,
        out string reason)
    {
        code = default;
        direction = null;
        if (input is null || input.GamepadInputCode is not int candidate ||
            !Gizmo86.Core.GameSettings.GameInputBindings.IsSupportedGamepadValue(candidate) ||
            candidate is Gizmo86.Core.GameSettings.GameInputBindings.GamepadNone or
                Gizmo86.Core.GameSettings.GameInputBindings.Unbound)
        {
            reason = "This input has no compatible Pitfall binding.";
            return false;
        }

        if (candidate is >= Gizmo86.Core.GameSettings.GameInputBindings.GamepadAxisCodeFirst and
            <= Gizmo86.Core.GameSettings.GameInputBindings.GamepadAxisCodeLast)
        {
            string? canonicalDirection = RecognizeDirection(input.DirectionLabel);
            if (canonicalDirection is null)
            {
                reason = "Move the axis to a cardinal direction first so its direction can be assigned.";
                return false;
            }
            direction = canonicalDirection;
        }
        else if (input.Kind != "Button")
        {
            reason = "This controller input cannot be represented by Pitfall's button bindings.";
            return false;
        }

        code = candidate;
        reason = string.Empty;
        return true;
    }

    public static string? RecognizeDirection(string? label)
    {
        // DirectInput emits U+2212 (e.g. "− Left"). Also accept an ASCII hyphen
        // for older saved drafts; the profile stores the player-facing direction alone.
        if (label is { Length: > 2 } && (label.StartsWith("+ ", StringComparison.Ordinal) ||
            label.StartsWith("- ", StringComparison.Ordinal) ||
            label.StartsWith("− ", StringComparison.Ordinal))) label = label[2..];
        return label is "Left" or "Right" or "Up" or "Down" or "Negative" or "Positive" ? label : null;
    }
}

internal sealed record ControllerPreviewInput(
    string Key, string Kind, string Name, string Value, bool IsActive,
    int? GamepadInputCode, string? DirectionLabel, double? NormalizedValue)
{
    public string DisplayLabel => $"{Name} — {Value}";
}
