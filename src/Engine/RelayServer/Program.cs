using Shared;

namespace Royale2D
{
    class Program
    {
        const string ConsoleLogsArg = "--console-logs";
        const string MaxMatchesArg = "--max-matches";

        static void Main(string[] args)
        {
#if DEBUG
            // Debug builds always log to the console and never to a file
            bool consoleLogs = true;
#else
            bool consoleLogs = args.Contains(ConsoleLogsArg);
#endif
            Logger.programVersion = $"{Versions.AppId} relay server {Versions.RelayServerVersion}";
            Logger.maskIpAddresses = false;
            Logger.releaseLogsToConsole = consoleLogs;
            Logger.logFolderOverride = Logger.GetAppLogFolder();
            Logger.LogUnhandledExceptions();
            if (!consoleLogs)
            {
                // A crash should still be visible in the window, not just in the log file
                AppDomain.CurrentDomain.UnhandledException += (_, e) => Console.WriteLine("Unhandled exception: " + e.ExceptionObject);
            }
            // Ctrl+C is handled below, but closing the console window or a service stop only raises this
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Logger.SaveLogFile();

            int maxMatches = RelayServer.DefaultMaxMatches;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == ConsoleLogsArg) continue;
                if (args[i] == MaxMatchesArg)
                {
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out int value) && value > 0)
                    {
                        maxMatches = value;
                        i++;
                    }
                    else
                    {
                        Console.WriteLine($"{MaxMatchesArg} needs a positive number after it. Using the default of {RelayServer.DefaultMaxMatches}.");
                    }
                    continue;
                }
                Console.WriteLine($"Unknown argument \"{args[i]}\" ignored. The options are {ConsoleLogsArg} and {MaxMatchesArg} <number>.");
            }
            PrintStartupNotice(consoleLogs);

            var relayServer = new RelayServer(false, maxMatches);
            string runningMessage = $"Running {Versions.AppId} relay server, version {Versions.RelayServerVersion}, with up to {maxMatches} matches " +
                $"(UDP ports {RelayServer.baseUdpPort}-{RelayServer.baseUdpPort + maxMatches - 1}). Press Ctrl+C to stop.";
            Logger.LogRelease(runningMessage);
            if (!consoleLogs) Console.WriteLine(runningMessage);

            using ManualResetEventSlim exitSignal = new ManualResetEventSlim(false);
            Console.CancelKeyPress += (_, eventArgs) =>
            {
                eventArgs.Cancel = true;
                relayServer.Disconnect(MatchDisconnectMessages.ServerShutdownReason);
                Logger.SaveLogFile();
                exitSignal.Set();
            };

            exitSignal.Wait();
            GC.KeepAlive(relayServer);
        }

        static void PrintStartupNotice(bool consoleLogs)
        {
            if (!consoleLogs)
            {
                Console.WriteLine($"Logs are saved to {Logger.GetAppLogFolder().fullPath}, in a new file each run named after its start time. " +
                    $"To also show them here, run with {ConsoleLogsArg}.");
            }
            else if (OperatingSystem.IsWindows())
            {
                // QuickEdit mode pauses all console output while text is selected, which blocks any thread that logs, matches included
                Console.WriteLine("WARNING: don't click or select text in this window while matches are running. On Windows, selecting text pauses the " +
                    "server's logging, which can freeze matches until the selection ends. If the title bar says \"Select\", press Esc to resume.");
            }
        }
    }
}
