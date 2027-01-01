using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Unbinder;

public partial class App : System.Windows.Application
{
    private static readonly object LogLock = new();

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetDllDirectory(string? lpPathName);
    private static bool _crashDialogShown;

    private static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Unbinder",
        "Logs",
        "startup.log");

    public App()
    {
        ConfigureNativeLibraryDirectory();
        ConfigureManagedLibraryDirectory();
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        Startup += (_, _) => WriteLog("Application startup event reached.");
        Exit += (_, _) => WriteLog("Application exit event reached.");
        WriteLog("Application process started.");
        WriteLog($"Executable: {Environment.ProcessPath ?? "unknown"}");
        WriteLog($"App version: {Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown"}");
        WriteLog($"Runtime: {Environment.Version}");
        WriteLog($"OS: {Environment.OSVersion}");
        WriteLog($"64-bit process: {Environment.Is64BitProcess}");
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // The loading animation now runs inside the welcome window. This avoids
        // creating a separate modal splash window before the actual app UI.
        var welcome = new WelcomeWindow();
        if (welcome.ShowDialog() != true)
        {
            Shutdown();
            return;
        }

        var mainWindow = new MainWindow(welcome.AuthSession, welcome.CreatorName, accessChosen: true);
        MainWindow = mainWindow;
        mainWindow.Show();
    }

    private static void ConfigureNativeLibraryDirectory()
    {
        var nativeDirectory = Path.Combine(AppContext.BaseDirectory, "dlls");
        if (!Directory.Exists(nativeDirectory))
            return;

        if (!SetDllDirectory(nativeDirectory))
        {
            var error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            WriteLog($"Could not configure native DLL directory '{nativeDirectory}'. Win32 error: {error}.");
        }
        else
        {
            WriteLog($"Native DLL directory configured: {nativeDirectory}");
        }
    }

    private static void ConfigureManagedLibraryDirectory()
    {
        var managedDirectory = Path.Combine(AppContext.BaseDirectory, "libs");
        if (!Directory.Exists(managedDirectory))
            return;

        AssemblyLoadContext.Default.Resolving += (_, assemblyName) =>
        {
            if (string.IsNullOrWhiteSpace(assemblyName.Name))
                return null;

            var candidate = Path.Combine(managedDirectory, assemblyName.Name + ".dll");
            return File.Exists(candidate)
                ? AssemblyLoadContext.Default.LoadFromAssemblyPath(candidate)
                : null;
        };

        WriteLog($"Managed dependency directory configured: {managedDirectory}");
    }

    private static void OnDispatcherUnhandledException(
        object sender,
        DispatcherUnhandledExceptionEventArgs e)
    {
        WriteLog("UNHANDLED WPF DISPATCHER EXCEPTION", e.Exception);
        ShowCrashReportOptions(e.Exception);
        // Keep normal crash behavior; don't continue with potentially corrupted UI state.
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        WriteLog($"UNHANDLED APPDOMAIN EXCEPTION (terminating: {e.IsTerminating})",
            e.ExceptionObject as Exception);
        if (e.ExceptionObject is Exception exception)
            ShowCrashReportOptions(exception);
        else
            WriteLog(e.ExceptionObject?.ToString() ?? "Unknown non-Exception error object.");
    }

    private static void OnUnobservedTaskException(
        object? sender,
        UnobservedTaskExceptionEventArgs e)
    {
        WriteLog("UNOBSERVED TASK EXCEPTION", e.Exception);
    }

    private static void ShowCrashReportOptions(Exception exception)
    {
        if (_crashDialogShown)
            return;

        _crashDialogShown = true;
        var report = CreateCrashReport(exception);
        try
        {
            var choice = MessageBox.Show(
                "Unbinder encountered an unexpected error and will close.\n\n" +
                "A diagnostic report containing the exception, stack trace, app/runtime versions, " +
                "and operating system details can help us investigate. The report is not sent anywhere automatically.\n\n" +
                "YES: Save report to a file\nNO: Copy report to clipboard\nCANCEL: Close without exporting",
                "Unbinder - Crash Report",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Error);

            if (choice == MessageBoxResult.Yes)
            {
                var dialog = new SaveFileDialog
                {
                    Title = "Save Unbinder crash report",
                    FileName = $"Unbinder-crash-{DateTime.Now:yyyyMMdd-HHmmss}.txt",
                    Filter = "Text report (*.txt)|*.txt",
                    DefaultExt = ".txt",
                    AddExtension = true
                };

                if (dialog.ShowDialog() == true)
                {
                    File.WriteAllText(dialog.FileName, report);
                    MessageBox.Show("Crash report saved. You can attach it when reporting the bug.",
                        "Unbinder", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            else if (choice == MessageBoxResult.No)
            {
                Clipboard.SetText(report);
                MessageBox.Show("Crash report copied to the clipboard. It has not been sent.",
                    "Unbinder", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception dialogException)
        {
            WriteLog("Could not display or export crash report options.", dialogException);
        }
    }

    private static string CreateCrashReport(Exception exception)
    {
        return
            "Unbinder Crash Report" + Environment.NewLine +
            $"Time: {DateTimeOffset.Now:O}" + Environment.NewLine +
            $"App version: {Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown"}" + Environment.NewLine +
            $"Runtime: {Environment.Version}" + Environment.NewLine +
            $"OS: {Environment.OSVersion}" + Environment.NewLine +
            $"64-bit process: {Environment.Is64BitProcess}" + Environment.NewLine +
            $"Executable: {Environment.ProcessPath ?? "unknown"}" + Environment.NewLine +
            Environment.NewLine +
            "Exception and stack trace:" + Environment.NewLine +
            exception;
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
            // Diagnostics must never cause or worsen application startup failures.
        }
    }
}
