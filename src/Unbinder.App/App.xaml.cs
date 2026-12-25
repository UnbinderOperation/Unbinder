using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Unbinder;

public partial class App : System.Windows.Application
{
    private static readonly object LogLock = new();

    private static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Unbinder",
        "Logs",
        "startup.log");

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        Startup += (_, _) => WriteLog("Application startup event reached.");
        Exit += (_, _) => WriteLog("Application exit event reached.");
        WriteLog("Application process started.");
        WriteLog($"Executable: {Environment.ProcessPath ?? "unknown"}");
        WriteLog($"Runtime: {Environment.Version}");
        WriteLog($"OS: {Environment.OSVersion}");
        WriteLog($"64-bit process: {Environment.Is64BitProcess}");
    }

    private static void OnDispatcherUnhandledException(
        object sender,
        DispatcherUnhandledExceptionEventArgs e)
    {
        WriteLog("UNHANDLED WPF DISPATCHER EXCEPTION", e.Exception);
        // Keep the exception unhandled so normal WPF crash semantics remain intact.
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        WriteLog($"UNHANDLED APPDOMAIN EXCEPTION (terminating: {e.IsTerminating})",
            e.ExceptionObject as Exception);
        if (e.ExceptionObject is not Exception)
            WriteLog(e.ExceptionObject?.ToString() ?? "Unknown non-Exception error object.");
    }

    private static void OnUnobservedTaskException(
        object? sender,
        UnobservedTaskExceptionEventArgs e)
    {
        WriteLog("UNOBSERVED TASK EXCEPTION", e.Exception);
    }

    private static void WriteLog(string message, Exception? exception = null)
    {
        try
        {
            lock (LogLock)
            {
                var directory = Path.GetDirectoryName(LogPath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                using var writer = new StreamWriter(LogPath, append: true);
                writer.WriteLine($"[{DateTimeOffset.Now:O}] {message}");
                if (exception is not null)
                    writer.WriteLine(exception);
            }
        }
        catch
        {
            // Diagnostics must never cause or worsen an application startup failure.
        }
    }
}
