using System.Drawing;
using System.Numerics;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Models;

internal enum LocalMapTerrainClass
{
    Water,
    Vegetation,
    Soil,
    Rock,
    Structure,
    Unknown
}

internal sealed record LocalMapTerrainLegendEntry(LocalMapTerrainClass Category, string Label, Color Color);

internal static class LocalMapTerrainClassifier
{
    internal static IReadOnlyList<LocalMapTerrainLegendEntry> Legend { get; } =
    [
        new(LocalMapTerrainClass.Water, "Water", Color.FromArgb(48, 127, 180)),
        new(LocalMapTerrainClass.Vegetation, "Vegetation", Color.FromArgb(87, 151, 91)),
        new(LocalMapTerrainClass.Soil, "Soil", Color.FromArgb(177, 133, 79)),
        new(LocalMapTerrainClass.Rock, "Rock", Color.FromArgb(137, 146, 151)),
        new(LocalMapTerrainClass.Structure, "Structure", Color.FromArgb(202, 177, 108)),
        new(LocalMapTerrainClass.Unknown, "Unknown", Color.FromArgb(105, 112, 121))
    ];

    internal static LocalMapTerrainClass Classify(string? textureName)
    {
        if (string.IsNullOrWhiteSpace(textureName)) return LocalMapTerrainClass.Unknown;
        string name = Path.GetFileNameWithoutExtension(textureName).ToLowerInvariant();
        // Effects and collision helpers do not establish a terrain surface.
        if (ContainsAny(name, "fog", "collision", "helper", "debug")) return LocalMapTerrainClass.Unknown;
        if (ContainsAny(name, "water", "river", "stream", "lake", "pond", "falls")) return LocalMapTerrainClass.Water;
        if (ContainsAny(name, "temple", "brick", "tile", "ruin", "masonry", "carved", "structure"))
            return LocalMapTerrainClass.Structure;
        if (ContainsAny(name, "grass", "leaf", "leaves", "tree", "plant", "fern", "vine", "bush", "flower"))
            return LocalMapTerrainClass.Vegetation;
        if (ContainsAny(name, "sand", "dirt", "soil", "mud", "earth", "ground", "path"))
            return LocalMapTerrainClass.Soil;
        if (ContainsAny(name, "rock", "stone", "cliff", "cave", "mountain", "granite"))
            return LocalMapTerrainClass.Rock;
        return LocalMapTerrainClass.Unknown;
    }

    internal static bool HasWaterSurface(ModelSurface source) =>
        source.Parts.Any(part => part.Triangles.Length >= 3 &&
            !source.HiddenMaterialIds.Contains(part.MaterialId) &&
            MaterialClass(source, part.MaterialId) == LocalMapTerrainClass.Water);

    private static LocalMapTerrainClass MaterialClass(ModelSurface source, uint materialId)
    {
        string? textureName = source.Textures.TryGetValue(materialId, out SurfaceTexture? texture)
            ? texture.Name : null;
        LocalMapTerrainClass category = Classify(textureName);
        if (category == LocalMapTerrainClass.Unknown && source.MaterialNames.TryGetValue(materialId, out string? shaderName))
            category = Classify(shaderName);
        return category;
    }

    internal static ModelSurface Apply(ModelSurface source, IReadOnlyList<PcWaterSurface>? waterSurfaces = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var textures = new Dictionary<uint, SurfaceTexture>();
        foreach (uint materialId in source.Parts.Select(part => part.MaterialId).Distinct())
        {
            string? textureName = source.Textures.TryGetValue(materialId, out SurfaceTexture? texture)
                ? texture.Name
                : null;
            LocalMapTerrainClass category = MaterialClass(source, materialId);
            Color color = Legend.First(entry => entry.Category == category).Color;
            textures[materialId] = new SurfaceTexture(textureName ?? $"Unknown material {materialId:X8}", 1, 1,
                [color.R, color.G, color.B, 255]);
        }
        if (waterSurfaces is not { Count: > 0 }) return source with { Textures = textures };
        // Use a material ID unused by this model. The generated planes are
        // map-only representations of authored water object bounds.
        uint waterId = uint.MaxValue;
        while (textures.ContainsKey(waterId) || source.HiddenMaterialIds.Contains(waterId) ||
            source.CollisionMaterialIds.Contains(waterId)) waterId--;
        Color water = Legend.First(item => item.Category == LocalMapTerrainClass.Water).Color;
        textures[waterId] = new SurfaceTexture("authored_water", 1, 1, [water.R, water.G, water.B, 255]);
        var parts = source.Parts.ToList();
        foreach (PcWaterSurface patch in waterSurfaces)
        {
            Vector3 center = patch.Center;
            float halfWidth = patch.Width * .5f, halfLength = patch.Length * .5f;
            parts.Add(new SurfacePart(waterId,
                [new(center.X - halfWidth, center.Y - halfLength, center.Z),
                 new(center.X + halfWidth, center.Y - halfLength, center.Z),
                 new(center.X + halfWidth, center.Y + halfLength, center.Z),
                 new(center.X - halfWidth, center.Y + halfLength, center.Z)],
                [Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY],
                [0, 1, 2, 0, 2, 3]));
        }
        return source with { Textures = textures, Parts = parts.ToArray() };
    }

    static bool ContainsAny(string value, params string[] tokens) =>
        tokens.Any(token => value.Contains(token, StringComparison.Ordinal));
}
