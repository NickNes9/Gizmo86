namespace Gizmo86.Core.Packages;

public static class ModPackage
{
    // App-managed ZIP package. The game is not known to load this extension directly.
    public const string Extension = ".TNT";
    public const int SchemaVersion = 1;
    public const string ManifestEntryName = "manifest.json";
    public const string PayloadDirectory = "payloads/";

    public static string PayloadEntryName(string sha256) => PayloadDirectory + sha256;
}
