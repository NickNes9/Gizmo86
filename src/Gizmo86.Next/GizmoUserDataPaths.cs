/// <summary>Locations for Gizmo-owned user data, optionally redirected for isolated runs.</summary>
internal static class GizmoUserDataPaths
{
    public const string OverrideEnvironmentVariable = "GIZMO86_USER_DATA_DIR";

    public static bool HasIsolatedOverride =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(OverrideEnvironmentVariable));

    public static string Root
    {
        get
        {
            string? configured = Environment.GetEnvironmentVariable(OverrideEnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(configured))
            {
                if (!Path.IsPathFullyQualified(configured))
                    throw new InvalidOperationException($"{OverrideEnvironmentVariable} must be an absolute folder path.");
                return Path.TrimEndingDirectorySeparator(Path.GetFullPath(configured));
            }

            return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }
    }

    public static string NextRoot => Path.Combine(Root, "Gizmo86.Next");

    public static string NextFile(params string[] parts) => Path.Combine([NextRoot, .. parts]);

    public static string GizmoFile(params string[] parts) => Path.Combine([Root, "Gizmo86", .. parts]);
}
