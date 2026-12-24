namespace Gizmo86.Next;

internal enum PitfallProcessLookupState
{
    NotRunning,
    Running,
    Unknown
}

internal sealed record PitfallProcessCandidate(
    int ProcessId,
    string ProcessName,
    string? ExecutablePath,
    string? WindowTitle,
    bool HasExited,
    string? InspectionError);

internal readonly record struct PitfallProcessLookup(
    PitfallProcessLookupState State,
    int? ProcessId,
    string Message)
{
    public bool MayBeRunning => State != PitfallProcessLookupState.NotRunning;

    public static PitfallProcessLookup Classify(string expectedExecutable,
        IEnumerable<PitfallProcessCandidate> candidates, string? enumerationError = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedExecutable);
        ArgumentNullException.ThrowIfNull(candidates);
        if (enumerationError is not null)
            return Unknown(null, $"Windows could not inspect running processes ({enumerationError}).");

        string expectedPath = Path.GetFullPath(expectedExecutable);
        string expectedName = Path.GetFileNameWithoutExtension(expectedPath);
        var uncertain = new List<PitfallProcessCandidate>();
        PitfallProcessCandidate? otherInstallation = null;
        foreach (PitfallProcessCandidate candidate in candidates)
        {
            if (candidate.HasExited || !string.Equals(candidate.ProcessName, expectedName,
                    StringComparison.OrdinalIgnoreCase)) continue;
            bool reportsPitfallTitle = string.Equals(candidate.WindowTitle,
                "PitFall - The Lost Expedition", StringComparison.OrdinalIgnoreCase);

            if (candidate.ExecutablePath is { Length: > 0 } actualPath && candidate.InspectionError is null)
            {
                try
                {
                    if (string.Equals(Path.GetFullPath(actualPath), expectedPath,
                            StringComparison.OrdinalIgnoreCase))
                        return new(PitfallProcessLookupState.Running, candidate.ProcessId,
                            "The selected Pitfall executable is running.");
                    // The other copy can write shared settings before its title appears.
                    if (reportsPitfallTitle || string.Equals(Path.GetFileName(actualPath), Path.GetFileName(expectedPath),
                            StringComparison.OrdinalIgnoreCase))
                        otherInstallation ??= candidate;
                    continue;
                }
                catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
                {
                    uncertain.Add(candidate with { InspectionError = error.Message });
                    continue;
                }
            }

            uncertain.Add(candidate);
        }

        if (otherInstallation is not null)
            return Unknown(otherInstallation.ProcessId,
                "A different Pitfall installation is running or starting.");
        if (uncertain.Count == 0)
            return new(PitfallProcessLookupState.NotRunning, null, "No matching Pitfall process was found.");

        PitfallProcessCandidate? titled = uncertain.FirstOrDefault(candidate =>
            string.Equals(candidate.WindowTitle, "PitFall - The Lost Expedition", StringComparison.OrdinalIgnoreCase));
        string reason = titled is not null
                ? $"A process reports a main window titled ‘{titled.WindowTitle}’, but Windows did not let Gizmo verify its executable."
                : "A process with Pitfall’s executable name exists, but Windows did not let Gizmo verify its executable.";
        if (titled?.InspectionError is { Length: > 0 } titleError) reason += $" ({titleError})";
        else if (uncertain[0].InspectionError is { Length: > 0 } error) reason += $" ({error})";
        return Unknown(titled?.ProcessId ?? uncertain[0].ProcessId, reason);
    }

    private static PitfallProcessLookup Unknown(int? processId, string reason) =>
        new(PitfallProcessLookupState.Unknown, processId,
            $"{reason} Gizmo blocked launch, native settings writes, live inventory actions, and exit requests. Close Pitfall yourself, then refresh.");
}
