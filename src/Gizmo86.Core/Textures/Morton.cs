namespace Gizmo86.Core.Textures;

// Byte-pixel (Morton/Z-order) layout shared by the BytePalette and RGBA32 formats.
// Ported from the Helco reference ZOrder2DIndex, including the tall-texture transpose.
public static class Morton
{
    public static int ToPayloadIndex(int scanlineIndex, int width, int height)
    {
        int x = scanlineIndex % width;
        int y = scanlineIndex / width;
        if (height > width)
            (x, y) = (y, x);
        return (int)ZOrder2D((uint)x, (uint)y);
    }

    private static uint ZOrder2D(uint x, uint y)
    {
        x = (x | (x << 8)) & 0x00FF00FF;
        x = (x | (x << 4)) & 0x0F0F0F0F;
        x = (x | (x << 2)) & 0x33333333;
        x = (x | (x << 1)) & 0x55555555;

        y = (y | (y << 8)) & 0x00FF00FF;
        y = (y | (y << 4)) & 0x0F0F0F0F;
        y = (y | (y << 2)) & 0x33333333;
        y = (y | (y << 1)) & 0x55555555;
        return x | (y << 1);
    }
}
