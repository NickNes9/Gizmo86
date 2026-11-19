using System.Runtime.InteropServices;

namespace Gizmo86.Desktop;

/// <summary>
/// Leaves a useful local diagnostic when the portable desktop app fails before its main window
/// is available. The app is short-lived in this case, so otherwise the failure can look like a
/// launch button that did nothing.
/// </summary>
internal static class StartupFailureReporter
{
    private const uint MessageBoxOk = 0x00000000;
    private const uint MessageBoxIconError = 0x00000010;

    internal static void RegisterUnhandledExceptionLogging()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
        {
            Exception exception = eventArgs.ExceptionObject as Exception
                ?? new InvalidOperationException(Convert.ToString(eventArgs.ExceptionObject)
                    ?? "An unknown fatal error occurred.");
            Report(exception, "unhandled");
        };
    }

    internal static void Report(Exception exception, string stage)
    {
        string? logPath = null;
        try
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Gizmo86",
                "logs");
            Directory.CreateDirectory(directory);
            logPath = Path.Combine(directory, "startup.log");
            string entry = $"[{DateTimeOffset.Now:O}] stage={stage}{Environment.NewLine}" +
                exception + Environment.NewLine + Environment.NewLine;
            File.AppendAllText(logPath, entry);
        }
        catch
        {
            // Reporting must not replace the original startup failure.
        }

        string message = "Gizmo86 could not finish starting." + Environment.NewLine +
            "The diagnostic log is saved at:" + Environment.NewLine +
            (logPath ?? "%LOCALAPPDATA%\\Gizmo86\\logs\\startup.log") + Environment.NewLine +
            Environment.NewLine + exception.Message;
        try
        {
            if (OperatingSystem.IsWindows())
                _ = MessageBoxW(IntPtr.Zero, message, "Gizmo86 startup error",
                    MessageBoxOk | MessageBoxIconError);
            else
                Console.Error.WriteLine(message);
        }
        catch
        {
            Console.Error.WriteLine(message);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "MessageBoxW")]
    private static extern int MessageBoxW(IntPtr window, string text, string caption, uint type);
}
