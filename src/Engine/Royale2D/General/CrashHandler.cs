using System.Text;
using Shared;

namespace Royale2D
{
    // A fatal error whose message already tells the player what to do, so the popup shows just the message without the exception type or stack trace
    public class FatalMessageException(string message, Exception? innerException = null) : Exception(message, innerException);

    public static class CrashHandler
    {
        const int MaxMessageChars = 300;
        const int MaxStackLines = 5;
        const int MaxStackLineChars = 120;

        // Logs the exception, shuts the game down, then blocks on a popup until it's dismissed
        public static void OnFatalException(Exception ex)
        {
            Logger.LogRelease("Fatal error: " + ex);
            // Saved before the popup so the log survives even if the process is killed while it's up
            Logger.SaveLogFile();

            // A popup would hang automated test runs until someone dismisses it
            if (Debug.main?.isRunningTests == true || HasHarnessEnvVar())
            {
                Environment.Exit(2);
            }

            // Before the popup, since the connection stays alive while it's up, leaving everyone else in the match stuck waiting for inputs
            try
            {
                Game.Shutdown(crashed: true);
            }
            catch (Exception shutdownEx)
            {
                Logger.LogRelease("Error during shutdown: " + shutdownEx);
                Logger.SaveLogFile();
            }

            try
            {
                Helpers.ShowErrorModal(Versions.GameName + " - Fatal error", Logger.HideHomeFolder(BuildPopupMessage(ex)));
            }
            catch (Exception popupEx)
            {
                Logger.LogRelease("Could not show fatal error popup: " + popupEx.Message);
            }
        }

        // Harness runs are launched with a ROYALE2D_* env var (i.e. ROYALE2D_TEST_SCENARIOS), which also covers crashes before the harness
        // is set up, like a bad value in the env var itself
        static bool HasHarnessEnvVar()
        {
            foreach (object key in Environment.GetEnvironmentVariables().Keys)
            {
                if (key is string name && name.StartsWith("ROYALE2D_", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        static string BuildPopupMessage(Exception ex)
        {
            if (ex is FatalMessageException) return ex.Message;

            StringBuilder sb = new();
            sb.Append(Truncate(ex.GetType().Name + ": " + ex.Message, MaxMessageChars));

            string[] stackLines = (ex.StackTrace ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (stackLines.Length > 0)
            {
                sb.Append("\n\n");
                for (int i = 0; i < stackLines.Length && i < MaxStackLines; i++)
                {
                    sb.Append(Truncate(stackLines[i], MaxStackLineChars)).Append('\n');
                }
                if (stackLines.Length > MaxStackLines)
                {
                    sb.Append("...\n");
                }
            }

            sb.Append("\nThe game will now close.");
#if !DEBUG
            if (Logger.logFilePath != null)
            {
                sb.Append(" Details were saved to ").Append(Logger.logFilePath.fullPath).Append('.');
            }
#endif
            return sb.ToString();
        }

        static string Truncate(string s, int maxChars)
        {
            return s.Length <= maxChars ? s : s.Substring(0, maxChars) + "...";
        }
    }
}
