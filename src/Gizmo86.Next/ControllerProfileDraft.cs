/// <summary>Per-profile controller and keyboard bindings staged for the next Pitfall launch.</summary>
sealed record ProfileControlsDraft(int[] KeyboardBindings, int[] GamepadBindings,
    string GamepadDevice, int DetectionDeadzonePercent, Dictionary<int, string>? AxisDirections,
    string? GamepadInstanceId = null, int PreviewDeadzonePercent = 20);
