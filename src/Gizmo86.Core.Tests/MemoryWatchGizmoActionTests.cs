using System.Text.Json;
using Gizmo86.Core.Memory;

namespace Gizmo86.Core.Tests;

public sealed class MemoryWatchGizmoActionTests
{
    [Fact]
    public void Gizmo_action_is_written_as_a_correlatable_memory_session_event()
    {
        DateTimeOffset at = DateTimeOffset.Parse("2026-10-14T12:34:56.789Z");
        var action = new MemoryWatchGizmoAction(
            "live_cheats_apply", "completed", "applied", "correlation-123", at, 4321,
            @"D:\Games\Pitfall\PITFALL The Lost Expedition.exe",
            new { character = "Nicole", previousCharacter = "Pitfall Harry" });
        using var writer = new StringWriter();

        MemoryWatchActionEventWriter.Write(writer, watchedProcessId: 4321, action);

        using JsonDocument document = JsonDocument.Parse(writer.ToString());
        JsonElement root = document.RootElement;
        Assert.Equal("gizmo_action", root.GetProperty("kind").GetString());
        Assert.Equal("Gizmo86", root.GetProperty("source").GetString());
        Assert.Equal("live_cheats_apply", root.GetProperty("action").GetString());
        Assert.Equal("completed", root.GetProperty("stage").GetString());
        Assert.Equal("applied", root.GetProperty("outcome").GetString());
        Assert.Equal("correlation-123", root.GetProperty("correlationId").GetString());
        Assert.Equal(4321, root.GetProperty("targetProcessId").GetInt32());
        Assert.Equal(4321, root.GetProperty("watchedProcessId").GetInt32());
        Assert.Equal(at, root.GetProperty("at").GetDateTimeOffset());
        Assert.Equal("Nicole", root.GetProperty("details").GetProperty("character").GetString());
    }
}
