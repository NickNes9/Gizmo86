internal static class SettingsPageCatalog
{
    public const string GameAndProfiles = "Game and profiles";
    public const string Display = "Display";
    public const string Controls = "Controls";
    public const string Advanced = "Advanced";

    public static IReadOnlyList<string> Pages { get; } =
    [
        GameAndProfiles,
        Display,
        Controls,
        Advanced
    ];

    public static IReadOnlyList<string> NavigationOrder(IEnumerable<IEnumerable<string>> workflows) =>
        workflows.SelectMany(pages => pages).Distinct(StringComparer.Ordinal).ToArray();
}
