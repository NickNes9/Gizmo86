namespace Gizmo86.Core.Control;

public static class GizmoControlProtocol
{
    public const string PipeName = "gizmo86-control-v1";
}

public sealed record GizmoControlRequest(
    string Command,
    GizmoControlConfiguration? Configuration = null,
    string? MessageText = null,
    int? DurationSeconds = null,
    string? InventoryOperation = null,
    string? InventoryItemId = null,
    string? TimerTarget = null,
    string? TimerOperation = null,
    string? ResourceOperation = null,
    int? HealthCurrent = null,
    int? HealthMaximum = null);

public sealed record GizmoControlResponse(
    bool Success,
    string Message,
    object? Details = null);

public sealed record GizmoControlConfiguration(
    string? InstallRoot = null,
    GizmoControlGameSettings? Settings = null,
    GizmoControlCheats? Cheats = null,
    bool LaunchAfterApply = false);

public sealed record GizmoControlGameSettings(
    int? Distance = null,
    string? Resolution = null,
    string? VideoScaling = null,
    string? Presentation = null,
    float? FovScale = null,
    bool? SkipIntro = null,
    bool? ModernHudCorners = null,
    bool? ShowFpsCounter = null,
    GizmoControlGraphics? Graphics = null,
    IReadOnlyDictionary<int, int>? KeyboardBindings = null,
    IReadOnlyDictionary<int, int>? GamepadBindings = null,
    string? GamepadDevice = null,
    int? FrameLimitFps = null,
    bool? VSync = null);

public sealed record GizmoControlGraphics(
    bool? FullScreenAntiAliasing = null,
    bool? DetailedShadows = null,
    bool? HiResWater = null,
    bool? EnableFog = null,
    bool? Particles = null,
    bool? HighQualityModels = null,
    bool? EnableDistanceClipping = null);

public sealed record GizmoControlCheats(
    string? Character = null,
    string? Speed = null,
    bool? BottomlessCanteen = null,
    bool? Hyperpunch = null,
    // Legacy compatibility only. Apply ignores this; Stink Bomb follows live inventory ownership.
    bool? StinkBombs = null,
    bool? Pitfall1 = null,
    bool? Pitfall2 = null,
    int? SpeedPercent = null,
    string? ObjectGravity = null);
