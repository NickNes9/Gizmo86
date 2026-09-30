namespace Gizmo86.Desktop;

// The folder the window opens on, taken from the command line instead of the native folder picker.
//
// The picker is a modal native dialog, which is the right control for a person and the wrong one for
// anything else: it cannot be driven from a script, and it cannot be driven from a test. Naming a
// folder on the command line makes the app scriptable on all three desktop systems, and it is what
// lets the catalog be pointed at a real install and watched without a human in the loop.
//
// Only the Game Data tab takes a folder this way. The Files tab keeps its picker, because that tab
// browses any folder rather than a game install, and a path argument that means "the game" and a
// path argument that means "any folder" would be two arguments to remember.
public static class StartupPath
{
    // The first argument that is not a switch, or null. Avalonia takes its own switches, and those
    // are handed to it rather than treated as a path, so a leading '-' is what distinguishes them -
    // the rule is the dash, not any particular switch name. A bare "--" is skipped as well, so that
    // the usual convention of writing one before an application's own arguments does not make the
    // separator itself the folder to open. The cost of that choice is that a switch's own value,
    // which follows its flag with no separator, is taken as a path: "--flag value" opens "value".
    // Every switch this application understands is a bare flag, so nothing it is given trips on this;
    // a switch from elsewhere that took a bare value would, and there is no way to tell one from a
    // folder without knowing the switch.
    public static string? From(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        foreach (string arg in args)
        {
            if (arg.Length == 0)
                continue;
            if (arg == "--")
                continue;
            if (arg[0] == '-')
                continue;
            return arg;
        }

        return null;
    }
}
