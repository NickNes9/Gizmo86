namespace Gizmo86.Core.Models;

/// <summary>Applies an explicitly resolved model-to-rig skin-palette offset.</summary>
public static class ModelSkinPaletteRemapper
{
    public static SurfacePart[] Apply(SurfacePart[] parts, CharacterRig rig, int paletteOffset)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(rig);
        if (paletteOffset == 0) return parts;

        var remapped = new SurfacePart[parts.Length];
        for (int partIndex = 0; partIndex < parts.Length; partIndex++)
        {
            SurfacePart part = parts[partIndex];
            if (part.Skinning is not { } skinning)
            {
                remapped[partIndex] = part;
                continue;
            }

            int[] palette = new int[skinning.BonePalette.Length];
            for (int paletteIndex = 0; paletteIndex < palette.Length; paletteIndex++)
            {
                int sourceIndex = skinning.BonePalette[paletteIndex];
                if (sourceIndex < 0)
                {
                    palette[paletteIndex] = sourceIndex;
                    continue;
                }

                int targetIndex = checked(sourceIndex + paletteOffset);
                if (targetIndex < 0 || targetIndex >= rig.Bones.Count)
                    throw new InvalidDataException(
                        $"Skin palette offset {paletteOffset} maps part {partIndex} bone {sourceIndex} outside rig '{rig.Name}' ({rig.Bones.Count} joints).");
                palette[paletteIndex] = targetIndex;
            }

            remapped[partIndex] = part with
            {
                Skinning = skinning with { BonePalette = palette }
            };
        }

        return remapped;
    }
}
