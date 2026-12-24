using System.Numerics;
using Gizmo86.Core.Models;
using Xunit;

public sealed class LocalMapTerrainClassifierTests
{
    [Theory]
    [InlineData("river_water_02.dds", "Water")]
    [InlineData("jungle_leaf_a.txfl", "Vegetation")]
    [InlineData("jungle_rt_temple_stone_floor_02", "Structure")]
    [InlineData("mud_path_01.dds", "Soil")]
    [InlineData("cave_rock_04.dds", "Rock")]
    [InlineData("temple_tile_03.dds", "Structure")]
    [InlineData("tex_0057_1.txfl", "Unknown")]
    public void TextureNamesMapToConservativeTerrainClasses(string name, string expected) =>
        Assert.Equal(expected, LocalMapTerrainClassifier.Classify(name).ToString());

    [Fact]
    public void UnknownNamesAreNotGuessedAsAConcreteTerrain()
    {
        Assert.Equal(LocalMapTerrainClass.Unknown, LocalMapTerrainClassifier.Classify(null));
        Assert.Equal(LocalMapTerrainClass.Unknown, LocalMapTerrainClassifier.Classify("texture_0008"));
        Assert.Equal(LocalMapTerrainClass.Unknown, LocalMapTerrainClassifier.Classify("a_ws-waterfallfog"));
    }

    [Fact]
    public void NamedWaterShaderCanColorGeometryWithoutADecodedTexture()
    {
        var part = new SurfacePart(42, [Vector3.Zero, Vector3.UnitX, Vector3.UnitY], [], [0, 1, 2]);
        var source = new ModelSurface("fixture", [part], new Dictionary<uint, SurfaceTexture>())
        {
            MaterialNames = new Dictionary<uint, string> { [42] = "river_water_surface" }
        };
        SurfaceTexture color = LocalMapTerrainClassifier.Apply(source).Textures[42];
        var water = LocalMapTerrainClassifier.Legend.Single(entry => entry.Category == LocalMapTerrainClass.Water).Color;
        Assert.Equal(new byte[] { water.R, water.G, water.B, 255 }, color.Rgba);
        Assert.Same(part, Assert.Single(source.Parts));
        Assert.Empty(source.Textures);
    }

    [Fact]
    public void ColorizedSurfaceKeepsGeometryAndAssignsOnePaletteColorPerMaterial()
    {
        var positions = new[] { Vector3.Zero, Vector3.UnitX, Vector3.UnitY };
        var part = new SurfacePart(0x1234, positions, [], [0, 1, 2]);
        var texture = new SurfaceTexture("jungle_leaf_a", 1, 1, [1, 2, 3, 255]);
        var source = new ModelSurface("fixture", [part], new Dictionary<uint, SurfaceTexture> { [0x1234] = texture });

        ModelSurface result = LocalMapTerrainClassifier.Apply(source);

        Assert.Same(part, Assert.Single(result.Parts));
        SurfaceTexture recolored = result.Textures[0x1234];
        Assert.Equal("jungle_leaf_a", recolored.Name);
        Assert.Equal(1, recolored.Width);
        Assert.Equal(1, recolored.Height);
        Assert.Equal(LocalMapTerrainClassifier.Legend.Single(item => item.Category == LocalMapTerrainClass.Vegetation).Color.ToArgb() & 0x00FFFFFF,
            System.Drawing.Color.FromArgb(recolored.Rgba[0], recolored.Rgba[1], recolored.Rgba[2]).ToArgb() & 0x00FFFFFF);
    }
}
