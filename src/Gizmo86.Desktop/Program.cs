using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

namespace Gizmo86.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        StartupFailureReporter.RegisterUnhandledExceptionLogging();

        try
        {
            Run(args);
        }
        catch (Exception exception)
        {
            StartupFailureReporter.Report(exception, "startup");
            Environment.ExitCode = 1;
        }
    }

    private static void Run(string[] args)
    {
        var lifetime = new ClassicDesktopStyleApplicationLifetime
        {
            Args = args,
            ShutdownMode = ShutdownMode.OnLastWindowClose,
        };

        AppBuilder.Configure<Application>()
            .UsePlatformDetect()
            .AfterSetup(builder => builder.Instance?.Styles.Add(new FluentTheme()))
            .SetupWithLifetime(lifetime);

        lifetime.MainWindow = new MainWindow(StartupPath.From(lifetime.Args));
        lifetime.Start(args);
    }
}
