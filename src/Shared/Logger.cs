using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Shared;

public static class Logger
{
    public const string LogFolderName = "logs";
    // New log entries are written to the log file at most this often, so the file stays current even if the process is killed
    public const double LogFileFlushIntervalSeconds = 5;

    // Release builds drop the whole call, so building the message costs nothing there
    [Conditional("DEBUG")]
    public static void Log(string message)
    {
#if DEBUG
        Console.WriteLine(message);
#endif
    }

    [ThreadStatic] static bool releaseLogsSuppressed;

    // Runs action with this thread's release logs kept out of the log file. For expected failures that get retried, where
    // the caller logs once if it finally gives up instead
    public static T WithoutReleaseLogs<T>(Func<T> action)
    {
        bool wasSuppressed = releaseLogsSuppressed;
        releaseLogsSuppressed = true;
        try
        {
            return action();
        }
        finally
        {
            releaseLogsSuppressed = wasSuppressed;
        }
    }

    // Windows game builds have no console, but on Mac/Linux the game is usually launched from a terminal. Console apps like the relay server set this
    public static bool releaseLogsToConsole = !OperatingSystem.IsWindows();

    public static void LogRelease(string message)
    {
#if DEBUG
        Console.WriteLine(message);
#else
        if (releaseLogsSuppressed) return;
        message = HideHomeFolder(message);
        if (maskIpAddresses) message = MaskIpAddresses(message);
        Append(message);
        if (releaseLogsToConsole)
        {
            Console.WriteLine(message);
        }
#endif
    }

    // Program name and version, set at startup. Written at the top of each log file along with the OS
    public static string programVersion = "";

    // Players share their logs publicly in bug reports, and they'd have other players' addresses too. The standalone relay server
    // turns this off, since its operator may need them to deal with abuse
    public static bool maskIpAddresses = true;

    static readonly Regex ipv4Regex = new(@"(?<![\w.]|Version=)(\d{1,3}\.\d{1,3})\.\d{1,3}\.\d{1,3}(?!\w|\.\d)");
    static readonly Regex ipv6Regex = new(@"(?<![\w:.])[0-9A-Fa-f]{0,4}(?::[0-9A-Fa-f]{0,4}){2,8}(?![\w:]|\.\d)");

    // Keeps the first half of IPv4 addresses and the first two groups of IPv6 ones, enough to tell networks apart. Loopback and "any" are kept
    static string MaskIpAddresses(string text)
    {
        text = ipv4Regex.Replace(text, match =>
            IPAddress.TryParse(match.Value, out IPAddress? ip) && !IsLocalOnly(ip) ? match.Groups[1].Value + ".x.x" : match.Value);
        return ipv6Regex.Replace(text, match =>
        {
            // The second try is for a full address with a port after it, without brackets
            if (!IPAddress.TryParse(match.Value, out IPAddress? ip) &&
                !IPAddress.TryParse(match.Value.Substring(0, match.Value.LastIndexOf(':')), out ip)) return match.Value;
            if (ip.AddressFamily != AddressFamily.InterNetworkV6 || IsLocalOnly(ip)) return match.Value;
            byte[] bytes = ip.GetAddressBytes();
            return $"{(bytes[0] << 8) | bytes[1]:x}:{(bytes[2] << 8) | bytes[3]:x}:x:x";
        });
    }

    static bool IsLocalOnly(IPAddress ip)
    {
        return IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any);
    }

    static readonly string homeFolderAlias = OperatingSystem.IsWindows() ? "%USERPROFILE%" : "~";
    static readonly Regex? homeFolderRegex = CreateHomeFolderRegex();

    static Regex? CreateHomeFolderRegex()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('/', '\\');
        if (home.Length <= 3) return null;
        // Paths show up with either slash
        string pattern = string.Join(@"[\\/]", home.Split('/', '\\').Select(Regex.Escape));
        return new Regex(pattern + @"(?!\w)", RegexOptions.IgnoreCase);
    }

    // The home folder's name is often the player's real name. The alias still works when pasted into Explorer or a terminal
    public static string HideHomeFolder(string text)
    {
        return homeFolderRegex?.Replace(text, _ => homeFolderAlias) ?? text;
    }

    // Null uses the save folder's logs folder. Programs without a save folder (relay server, editors) set this at startup
    public static FolderPath? logFolderOverride;

    // The log folder next to the executable. Doesn't touch PathConstants, whose setup can create the game's folder in Documents on Mac
    public static FolderPath GetAppLogFolder()
    {
        return new FolderPath(AppContext.BaseDirectory).AppendFolder(LogFolderName);
    }

    // Last chance to log an exception nothing caught (i.e. on a background thread) before the process dies
    public static void LogUnhandledExceptions()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            LogRelease("Unhandled exception: " + e.ExceptionObject);
            SaveLogFile();
        };
    }

    // Null until something has been written. Each session gets its own files, so they're never shared with another run or instance
    public static FilePath? logFilePath { get; private set; }

    // Writes log entries not yet on disk to this session's file in the logs folder, creating it on the first write.
    // Writes nothing if nothing was logged. Safe to call more than once and from any thread. Does nothing in debug builds
    public static void SaveLogFile()
    {
#if !DEBUG
        // Serializes the periodic flush (thread pool) with explicit saves (exit, crash) so they don't write the file concurrently
        lock (saveLock)
        {
            string text;
            lock (buffer)
            {
                if (buffer.Length == 0) return;
                text = buffer.ToString();
                buffer.Clear();
            }

            if (fileCharsWritten > 0 && fileCharsWritten + text.Length > MaxFileChars)
            {
                logFilePath = null;
                fileCharsWritten = 0;
            }

            try
            {
                // Kept once created, so a failed write retries into the same file instead of claiming another
                logFilePath ??= CreateSessionLogFile();
                string header = fileCharsWritten == 0 ? GetFileHeader() : "";
                logFilePath.AppendAllText(header + text);
                fileCharsWritten += header.Length + text.Length;
                DeleteOldSessionFiles();
            }
            catch
            {
                // Logging must never take the game down. Keep the text so the next save retries it
                lock (buffer)
                {
                    buffer.Insert(0, text);
                    TrimBuffer();
                }
            }
        }
#endif
    }

#if !DEBUG
    // Only reached if writes keep failing, since flushed text leaves memory. Past the max, the oldest half is dropped
    const int MaxBufferChars = 2_000_000;
    // Past this, the session goes on in a new file, keeping only its latest few. Guards against a runaway log call filling the disk, while
    // a long running relay server still logs whatever happened last
    const int MaxFileChars = 5_000_000;
    const int MaxSessionFiles = 3;
    const int MaxSessionFileNameAttempts = 1000;
    // Only files this process created, oldest first
    static readonly Queue<FilePath> sessionFiles = new();
    static int lastSessionFileNumber;
    static readonly StringBuilder buffer = new();
    static int fileCharsWritten;
    static readonly object saveLock = new();
    static readonly Timer flushTimer = new(_ => FlushScheduledLogs());
    static bool flushScheduled;

    static void Append(string message)
    {
        // Called from any thread (game, TCP, match threads), and StringBuilder isn't thread-safe
        lock (buffer)
        {
            buffer.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture)).Append(' ').Append(message).Append('\n');
            TrimBuffer();

            if (!flushScheduled)
            {
                flushScheduled = true;
                flushTimer.Change(TimeSpan.FromSeconds(LogFileFlushIntervalSeconds), Timeout.InfiniteTimeSpan);
            }
        }
    }

    static void TrimBuffer()
    {
        if (buffer.Length > MaxBufferChars)
        {
            buffer.Remove(0, buffer.Length - MaxBufferChars / 2);
            buffer.Insert(0, "[Older log output was dropped]\n");
        }
    }

    static void FlushScheduledLogs()
    {
        lock (buffer)
        {
            flushScheduled = false;
        }

        // Like other saved files, waits for a fresh install's save location choice, since the file can't move once created.
        // Stays buffered until an explicit save (the choice, exit, crash) writes it
        if (logFolderOverride == null && logFilePath == null && !PathConstants.isGameOutputFolderChosen) return;
        SaveLogFile();
    }

    // Named after the session's start time so files sort chronologically. A numbered suffix keeps names unique if
    // two instances start in the same second or a session needs more than one file, and creating with CreateNew means an existing file is
    // never overwritten
    static FilePath CreateSessionLogFile()
    {
        FolderPath logFolder = logFolderOverride ?? PathConstants.gameOutputFolderPath.AppendFolder(LogFolderName);
        string baseName = GetSessionStartTime().ToString("yyyy-MM-dd_HH-mm-ss");
        for (int attempt = 1; attempt <= MaxSessionFileNameAttempts; attempt++)
        {
            // Never goes back to a deleted file's number, so the numbers stay in order
            int i = lastSessionFileNumber + attempt;
            FilePath filePath = logFolder.AppendFile(i == 1 ? baseName + ".txt" : $"{baseName}_{i}.txt");
            if (filePath.TryCreateNew())
            {
                lastSessionFileNumber = i;
                sessionFiles.Enqueue(filePath);
                return filePath;
            }
        }
        throw new IOException("No free log file name for " + baseName);
    }

    static string GetFileHeader()
    {
        return $"{programVersion}, {RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture}\n";
    }

    static void DeleteOldSessionFiles()
    {
        while (sessionFiles.Count > MaxSessionFiles)
        {
            FilePath oldFile = sessionFiles.Dequeue();
            try
            {
                oldFile.Delete();
            }
            catch
            {
                // i.e. open in another program. Just left behind
            }
        }
    }

    static DateTime GetSessionStartTime()
    {
        try
        {
            using Process process = Process.GetCurrentProcess();
            return process.StartTime;
        }
        catch
        {
            return DateTime.Now;
        }
    }
#endif
}
