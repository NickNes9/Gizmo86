using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gizmo86.Core.Mods;

// The first visual graph compiles to the same supported position portal used by the launcher.
// Canvas coordinates are editor-only. Runtime behavior is determined by the connected nodes.
public sealed record TriggerNode(string Id, string Kind, float CanvasX, float CanvasY,
    float X = 0, float Y = 0, float Z = 0, float Radius = 3,
    uint DestinationLevel = 0, uint EntranceSelector = 0);
public sealed record TriggerLink(string From, string To);
public sealed record LevelTriggerGraph(uint SourceLevel, TriggerNode[] Nodes, TriggerLink[] Links)
{
    public LevelPortalDefinition Compile()
    {
        if (SourceLevel == 0 || Nodes is not { Length: 2 } || Links is not { Length: 1 } ||
            Nodes.Any(n => n is null || string.IsNullOrWhiteSpace(n.Id) || n.Id.Length > 64 ||
                !float.IsFinite(n.CanvasX) || !float.IsFinite(n.CanvasY) ||
                Math.Abs(n.CanvasX) > 10000 || Math.Abs(n.CanvasY) > 10000) ||
            Nodes.Select(n => n.Id).Distinct(StringComparer.Ordinal).Count() != 2)
            throw new InvalidDataException("A portal graph requires two distinct nodes and one connection.");
        var enter = Nodes.FirstOrDefault(n => n.Kind == "enter-area");
        var travel = Nodes.FirstOrDefault(n => n.Kind == "change-level");
        if (enter is null || travel is null || Links[0] is not { } link ||
            link.From != enter.Id || link.To != travel.Id)
            throw new InvalidDataException("Connect Enter area to Change level.");
        var portal = new LevelPortalDefinition(SourceLevel, travel.DestinationLevel, travel.EntranceSelector,
            enter.X, enter.Y, enter.Z, enter.Radius);
        if (portal.DestinationLevel == 0 || portal.DestinationLevel == SourceLevel)
            throw new InvalidDataException("Choose a different destination level.");
        _ = portal.MakeTrigger();
        return portal;
    }

    public static LevelTriggerGraph Portal(uint source, uint destination, uint entrance, float x = 0, float y = 0,
        float z = 0, float radius = 3) => new(source,
        [new("enter", "enter-area", 30, 45, x, y, z, radius),
         new("travel", "change-level", 290, 45, DestinationLevel: destination, EntranceSelector: entrance)],
        [new("enter", "travel")]);
}
