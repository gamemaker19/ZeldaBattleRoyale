using Shared;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace Editor;

public static class ApplicationExtensions
{
    // Until the editor is fully initialized, exceptions are still fatal (the app would be in a half-initialized state), but are always shown first
    static bool initialized;
    static Exception? lastReportedException;

    public static void BindExceptionHandlers(this Application application)
    {
        Logger.logFolderOverride = Logger.GetAppLogFolder();
        Logger.programVersion = $"{Versions.ShortGameName} editor {Versions.EditorVersion}";

        // Handle exceptions thrown on the main UI thread.
        application.DispatcherUnhandledException += App_DispatcherUnhandledException;

        // Handle exceptions thrown on non-UI threads.
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;

        // Handle exceptions thrown in tasks
        TaskScheduler.UnobservedTaskException += (sender, e) =>
        {
            e.SetObserved();
            LogException(e.Exception);
            Prompt.ShowError($"UnobservedTaskException: {e.Exception.Message}");
        };
    }

    // Saved immediately, since the process may be about to die
    static void LogException(Exception ex)
    {
        Logger.LogRelease(ex.ToString());
        Logger.SaveLogFile();
    }

    public static void MarkInitialized()
    {
        initialized = true;
    }

    private static void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogException(e.Exception);
        if (initialized)
        {
            // Prevent default unhandled exception processing
            e.Handled = true;
            Prompt.ShowError($"An unhandled exception occurred: {e.Exception.Message}");
        }
        else
        {
            ShowFatalError(e.Exception);
        }
    }

    private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is not Exception ex || ex == lastReportedException) return;

        LogException(ex);
        if (e.IsTerminating)
        {
            ShowFatalError(ex);
        }
        else
        {
            Prompt.ShowError($"A non-UI thread exception occurred: {ex.Message}");
        }
    }

    private static void ShowFatalError(Exception ex)
    {
        lastReportedException = ex;
        // In local dev with a debugger, let it break on the exception instead of hiding it behind a prompt
        if (Debugger.IsAttached) return;
        string logFileText = Logger.logFilePath != null ? $"\n\nDetails were saved to {Logger.logFilePath.fullPath}." : "";
        Prompt.ShowError($"A fatal error occurred and the editor will now close:\n\n{ex}{logFileText}", "Fatal Error");
    }
}
