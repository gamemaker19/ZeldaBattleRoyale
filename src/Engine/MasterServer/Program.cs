using Shared;

namespace Royale2D
{
    class Program
    {
        const string ConsoleLogsArg = "--console-logs";

        static void Main(string[] args)
        {
#if DEBUG
            // Debug builds always log to the console and never to a file
            bool consoleLogs = true;
#else
            bool consoleLogs = args.Contains(ConsoleLogsArg);
#endif
            Logger.programVersion = $"{Versions.AppId} master server v{Versions.MasterServerVersion}";
            Logger.maskIpAddresses = false;
            Logger.releaseLogsToConsole = consoleLogs;
            Logger.logFolderOverride = Logger.GetAppLogFolder();
            Logger.LogUnhandledExceptions();
            if (!consoleLogs)
            {
                // A crash should still be visible in the window, not just in the log file
                AppDomain.CurrentDomain.UnhandledException += (_, e) => Console.WriteLine("Unhandled exception: " + e.ExceptionObject);
                Console.WriteLine($"Logs are saved to {Logger.GetAppLogFolder().fullPath}. To also show them here, run with {ConsoleLogsArg}.");
            }
            // Ctrl+C is handled below, but closing the console window or a service stop only raises this
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Logger.SaveLogFile();

            var masterServer = new MasterServer();
            string runningMessage = $"Running {Versions.AppId} master server v{Versions.MasterServerVersion} on UDP port {MasterServerProtocol.UdpPort}. Press Ctrl+C to stop.";
            Logger.LogRelease(runningMessage);
            if (!consoleLogs) Console.WriteLine(runningMessage);

            Console.CancelKeyPress += (_, eventArgs) =>
            {
                eventArgs.Cancel = true;
                masterServer.Stop();
            };
            masterServer.Run();
            Logger.SaveLogFile();
        }
    }
}
