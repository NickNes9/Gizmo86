namespace Gizmo86.Next;

internal readonly record struct SourceContainerExtent(string Path, long Offset, long Size);

/// <summary>Per-branch limits for following containers embedded in other containers.</summary>
internal sealed record SourceContainerNavigation(int Depth, IReadOnlyList<SourceContainerExtent> Ancestors)
{
    public const int MaximumDepth = 8;
    public static SourceContainerNavigation Root { get; } = new(0, []);

    public bool TryEnter(SourceContainerExtent extent, out SourceContainerNavigation child, out string? diagnostic)
    {
        child = this;
        if (Ancestors.Any(parent => SameExtent(parent, extent)))
        {
            diagnostic = "This container points back to an extent already opened in its parent chain; navigation stopped to prevent a cycle.";
            return false;
        }
        if (Depth >= MaximumDepth)
        {
            diagnostic = $"Nested containers are limited to {MaximumDepth} levels; this container was not opened.";
            return false;
        }

        child = new(Depth + 1, [.. Ancestors, extent]);
        diagnostic = null;
        return true;
    }

    private static bool SameExtent(SourceContainerExtent left, SourceContainerExtent right) =>
        left.Offset == right.Offset && left.Size == right.Size &&
        StringComparer.OrdinalIgnoreCase.Equals(left.Path, right.Path);
}
