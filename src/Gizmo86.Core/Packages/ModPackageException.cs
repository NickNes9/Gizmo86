namespace Gizmo86.Core.Packages;

// The single error type for anything wrong with a .TNT package: unreadable container, bad
// manifest, or a payload that does not match its recorded hash. Distinct from an IOException,
// which means the file could not be read at all rather than that its contents are wrong - with
// one deliberate exception. A package read from a Stream wraps an IOException as InnerException,
// because a read that faults or truncates partway through is a damaged package and should read
// as one. A package read from a path does not: the file is opened outside the reader's guard, so
// a missing or unreadable file surfaces as FileNotFoundException or IOException and keeps its
// own identity.
public sealed class ModPackageException : Exception
{
    public ModPackageException(string message) : base(message)
    {
    }

    public ModPackageException(string message, Exception inner) : base(message, inner)
    {
    }
}
