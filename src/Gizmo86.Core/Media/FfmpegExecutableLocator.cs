namespace Gizmo86.Core.Media;

/// <summary>Finds an FFmpeg installation without requiring Gizmo to redistribute it.</summary>
public static class FfmpegExecutableLocator
{
    public static string? Find()
    {
        string executable = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        string appPath = Path.Combine(AppContext.BaseDirectory, "tools", executable);
        if (File.Exists(appPath)) return appPath;

        string? path = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(path))
        {
            foreach (string directory in path.Split(Path.PathSeparator,
                         StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try
                {
                    string candidate = Path.Combine(directory, executable);
                    if (File.Exists(candidate)) return candidate;
                }
                catch (ArgumentException) { }
                catch (PathTooLongException) { }
            }
        }

        if (!OperatingSystem.IsWindows()) return null;

        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local)) return null;
        string packages = Path.Combine(local, "Microsoft", "WinGet", "Packages");
        try
        {
            foreach (string package in Directory.EnumerateDirectories(packages, "Gyan.FFmpeg*"))
            foreach (string install in Directory.EnumerateDirectories(package, "ffmpeg*"))
            {
                string candidate = Path.Combine(install, "bin", executable);
                if (File.Exists(candidate)) return candidate;
                foreach (string nested in Directory.EnumerateDirectories(install, "ffmpeg*"))
                {
                    candidate = Path.Combine(nested, "bin", executable);
                    if (File.Exists(candidate)) return candidate;
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }
}
