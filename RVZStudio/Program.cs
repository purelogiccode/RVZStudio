using Avalonia;
using RVZStudio.services;
using Serilog;

namespace RVZStudio;

/// <summary>
/// Application entry point and Avalonia bootstrap configuration.
/// </summary>
internal static class Program
{
    /// <summary>
    /// Starts the Avalonia desktop application or the detached update helper.
    /// </summary>
    /// <param name="args">Command-line arguments passed to the application.</param>
    /// <remarks>
    /// Initialization code. Don't use any Avalonia, third-party APIs or any
    /// SynchronizationContext-reliant code before AppMain is called: things aren't initialized yet.
    /// </remarks>
    [STAThread]
    public static void Main(string[] args)
    {
        // The detached update helper reuses the application executable with this switch; it
        // must run before Avalonia is initialized so no window or UI thread is created.
        if (UpdateApplier.TryGetManifestPath(args, out var manifestPath))
        {
            ConfigureUpdateHelperLogging();
            try
            {
                Environment.ExitCode = UpdateApplier.Run(manifestPath);
            }
            finally
            {
                Log.CloseAndFlush();
            }

            return;
        }

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Application terminated unexpectedly");
            Log.CloseAndFlush();
            throw;
        }
    }

    /// <summary>
    /// Configures a minimal file logger for the detached update helper process.
    /// </summary>
    private static void ConfigureUpdateHelperLogging()
    {
        try
        {
            var logPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RVZStudio",
                "logs",
                "updater-log-.txt");

            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Information()
                .WriteTo.File(
                    logPath,
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}",
                    rollingInterval: RollingInterval.Day,
                    fileSizeLimitBytes: 10 * 1024 * 1024,
                    rollOnFileSizeLimit: true,
                    retainedFileCountLimit: 3)
                .CreateLogger();
        }
        catch
        {
            // Logging is best effort; the helper reports success through its exit code.
        }
    }

    /// <summary>
    /// Builds the Avalonia application builder. Also used by the visual designer.
    /// </summary>
    /// <returns>The configured <see cref="AppBuilder"/>.</returns>
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Do not use Avalonia's LogToTrace sink: it calls System.Diagnostics.Trace from
            // the WinUI compositor watchdog thread, and a logging failure there (seen in the
            // field as FileNotFoundException inside LogToTrace) is unhandled and terminates
            // the process. Serilog is already configured, and this callback never throws.
            .LogToDelegate(LogAvaloniaMessage);

    /// <summary>
    /// Writes an Avalonia diagnostic message through Serilog.
    /// </summary>
    /// <param name="message">The formatted Avalonia log message.</param>
    /// <remarks>
    /// Avalonia calls its log sink from background render and WinUI composition threads.
    /// Any exception escaping here would take down the process, so logging failures are
    /// swallowed. Messages stay at Debug level so Avalonia's own warnings do not become bug
    /// reports in the Bug Report API.
    /// </remarks>
    internal static void LogAvaloniaMessage(string message)
    {
        try
        {
            Log.Debug("{AvaloniaMessage}", message);
        }
        catch
        {
            // Never let a diagnostic message crash the render/watchdog thread.
        }
    }
}
