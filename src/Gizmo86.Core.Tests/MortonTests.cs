using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class MortonTests
{
    [Theory]
    // Hand-computed Z-order for 2x2: scanline 0=(0,0)->0, 1=(1,0)->1, 2=(0,1)->2, 3=(1,1)->3
    [InlineData(0, 2, 2, 0)]
    [InlineData(1, 2, 2, 1)]
    [InlineData(2, 2, 2, 2)]
    [InlineData(3, 2, 2, 3)]
    // 4x4: scanline 0=(0,0)->0; 1=(1,0)->1; 2=(2,0)->4; 3=(3,0)->5;
    // 4=(0,1): bits x=0, y=01b -> 0b0010=2; 5=(1,1): x=01b,y=01b -> 0b0011=3;
    // 8=(0,2): bits y=10b -> 0b1000=8; 9=(1,2): x=01b,y=10b -> 0b1001=9
    [InlineData(4, 4, 4, 2)]
    [InlineData(5, 4, 4, 3)]
    [InlineData(8, 4, 4, 8)]
    [InlineData(9, 4, 4, 9)]
    public void SquareMapsKnownVectors(int scanline, int width, int height, int expected)
    {
        Assert.Equal(expected, Morton.ToPayloadIndex(scanline, width, height));
    }

    [Fact]
    public void TallTextureTransposesXY()
    {
        // width 4, height 8 (tall). Scanline s=(x=1, y=2). height>width so (x,y)->(y,x)=(2,1).
        // Z-order of (2,1): x=10b,y=01b -> bit0=x0,1=y1,2=x1 -> 0b110 = 6.
        Assert.Equal(6, Morton.ToPayloadIndex(1 + 2 * 4, 4, 8));
    }

    [Fact]
    public void DeinterleaveRoundTripsOnGrid()
    {
        foreach (int width in new[] { 2, 4, 8, 16, 32 })
        {
            foreach (int height in new[] { 1, 3, 8, 16, 40 })
            {
                // On a square or tall grid every scanline appears exactly once.
                var seen = new System.Collections.Generic.HashSet<int>();
                for (int i = 0; i < width * height; i++)
                    seen.Add(Morton.ToPayloadIndex(i, width, height));
                Assert.Equal(width * height, seen.Count);
            }
        }
    }

    [Theory]
    // Square, tall (transpose active), and wide (transpose path exercised by its absence)
    // grids, plus non-power-of-two sizes where the row/column bases stop aligning with a
    // simple interleave. Every (width, height) pair must give ToPayloadIndex and the
    // table-built index the same answer for every pixel.
    [InlineData(2, 2)]
    [InlineData(4, 4)]
    [InlineData(7, 7)]
    [InlineData(4, 8)]
    [InlineData(3, 9)]
    [InlineData(16, 4)]
    [InlineData(9, 3)]
    [InlineData(5, 6)]
    [InlineData(6, 5)]
    [InlineData(1, 1)]
    public void BuildTableMatchesToPayloadIndexForEveryPixel(int width, int height)
    {
        MortonTable table = Morton.BuildTable(width, height);

        for (int scanline = 0; scanline < width * height; scanline++)
        {
            int x = scanline % width;
            int y = scanline / width;
            Assert.Equal(
                Morton.ToPayloadIndex(scanline, width, height),
                table.RowBases[y] | table.ColumnBases[x]);
        }
    }
}
