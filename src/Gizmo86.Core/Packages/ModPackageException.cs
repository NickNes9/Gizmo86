namespace Gizmo86.Core.Packages;

// The single error type for anything wrong with a .TNT package: unreadable container, bad
// manifest, or a payload that does not match its recorded hash. Distinct from an IOException,
// which means the file could not be read at all rather than that its contents are wrong.
public sealed class ModPackageException : Exception
{
    public ModPackageException(string message) : base(message)
    {
    }

    public ModPackageException(string message, Exception inner) : base(message, inner)
    {
    }
}
