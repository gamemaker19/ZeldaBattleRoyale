# Logging

How the game, master server and editors log, and every text file they can dump. The player facing versions are the "Errors and Crashes" sections of `docs/how_to_play.html` (game) and `docs/editor/index.html` (editors), and "Logs" in `docs/netplay.html` (master server), so keep them in sync when file names or locations change.

## Folders

- **Release logs**: a `logs` folder. For the game, it's in the save folder (`PathConstants.gameOutputFolderPath`): its folder in Documents if the player chose (or on Mac, allowed) it, otherwise the app folder. The log file's location is fixed once it's created, so on a fresh install the timed flush waits for the save location choice, like other saved files. `SaveLocationMenu` then flushes it into the chosen folder. A crash or exit before the choice still saves it, to the app folder. The master server and editors have no save folder, so they set `Logger.logFolderOverride` to `Logger.GetAppLogFolder()` at startup, the `logs` folder next to their executable. That deliberately avoids `PathConstants`, whose setup creates the game's folder in Documents on Mac.
- **Debug folder** (`PathConstants.debugFolderPath`): the desktop, falling back to the app folder. Dev output. Release builds of the game and master server never write it, but editor scripts that output images or JSON (i.e. palette and tile consolidation scripts, single sprite export) write there in release too.

## Logger (src/Shared/Logger.cs)

The one logging path, shared by the game, master server, editors and tools.

- `Logger.Log`: debug builds only, writes to the console. It's `[Conditional("DEBUG")]`, so release builds drop the call entirely, arguments included (no string building or allocations). Use this for almost everything, including quick temporary logs: prefer it over `Console.WriteLine`, which still runs in release and prints to players' terminals on Mac/Linux if it's forgotten.
- `Logger.LogRelease`: in debug builds, the console, same as `Log`. In release, appended to the session's log file, and also to the console when `releaseLogsToConsole` is set (default on Mac/Linux, where the game is usually launched from a terminal, and off for the master server unless run with `--console-logs`). It's a last resort for failures a player would otherwise have no trace of (crashes, network connect failures, failed saves). Don't add one where fixing the behavior or improving the error text in the UI would do.
- `Logger.WithoutReleaseLogs`: suppresses release logs on the current thread for an expected failure that gets retried, so the caller logs once only if it finally gives up.

Release log file details:

- Never shared between processes: `logs/yyyy-MM-dd_HH-mm-ss.txt`, named after the process start time, with `_2`, `_3`, ... if two instances start in the same second or the session outgrows a file (see Caps). It's created with `CreateNew`, so it never overwrites another file.
- The first line has the program's version (`Logger.programVersion`, set at startup) and the OS.
- Privacy: players attach logs to public bug reports, so the user's home folder is replaced with `%USERPROFILE%` (`~` on Mac/Linux), in the crash popup too, and IP addresses are masked (i.e. `203.0.x.x`). The master server keeps full IPs (`Logger.maskIpAddresses`), since its operator may need them. Never log player names, chat, join tokens or P2P keys.
- Nothing is created if nothing was logged, so a clean session leaves no file.
- Entries are buffered in memory with a `yyyy-MM-dd HH:mm:ss.fff` timestamp and flushed on a timer `LogFileFlushIntervalSeconds` after the first unflushed entry, so the file stays current even if the process is killed. `SaveLogFile` flushes immediately: called on exit, crash, after the save location choice, and by the master server on Ctrl+C or process exit.
- Thread-safe, and logging never throws. A failed write keeps the text buffered and retries on the next flush.
- Caps: past ~5M characters the session continues in a new file, and only its latest 3 are kept, guarding against a runaway log call filling the disk without losing whatever happened last (i.e. a crash). If writes keep failing, the in-memory buffer drops its oldest half past ~2M characters.
- Log files from other sessions are never deleted.

## Crashes

- **Game**: `Program.Main` catches any exception out of the game loop and calls `CrashHandler.OnFatalException`, which release-logs the full exception, flushes the log file, leaves the match and closes the window (so other players aren't stuck waiting while the popup is up), then shows a popup with a truncated message and stack plus the log file path. The popup (`Helpers.ShowErrorModal`) is a message box on Windows and an `osascript` dialog on Mac. Linux just logs it, which also prints to the terminal the game is usually launched from. Automated test runs exit with code 2 instead of showing the popup.
- **Bad mods and missing assets fail fast**: in the game, a problem the player or modder can fix themselves (a broken custom asset or skin, a name clash, missing exports, a corrupt options file) crashes on launch with a `FatalMessageException` rather than being skipped or worked around. A skipped custom asset or a silent fallback gets missed: the modder never finds out why their change didn't show up. The popup shows only its message, without the exception type or stack trace (the log still has them), so where practical the message says what's wrong, which file and how to fix it. Best effort: a plain exception that still crashes on launch is fine where the cause is unclear (i.e. it could be an engine bug, whose stack trace is what's useful). The main thing is failing loudly, preferably up front during startup asset loading rather than later with a confusing error.
- **Background threads**: the game and master server call `Logger.LogUnhandledExceptions` at startup, so an exception nothing caught is logged and saved before the process dies. The editors have their own handlers (below).
- **Relay server** (inside the host's game): a failed request is logged (at most one every 10 seconds, since anyone can send bad ones) and answered with an error reply. A match thread exception is logged and shuts down the match (`RelayServerMatch.ShutDownAfterException`).
- **Master server**: an exception while handling a message is logged, and the server keeps running. A startup failure (i.e. the UDP port in use) is caught by the unhandled exception handler, so it's logged before the server exits.
- **Uncatchable crashes**: native crashes (i.e. an access violation in SFML or another native library) and fatal runtime errors (stack overflow, some out of memory cases) kill the process without reaching any handler, so there's no popup and nothing in the log file. The only trace is the OS's crash records (Event Viewer on Windows, Crash Reports in Console on Mac).
- **Render failures** are logged and the frame is skipped instead of crashing (`Game.cs`).
- **Bot task faults** are logged once per distinct fault (`BotTaskExtensions`).
- **Editors**: `ApplicationExtensions.BindExceptionHandlers` release-logs every unhandled exception (UI thread, other threads, unobserved tasks) and flushes the log file immediately, since the process may be about to die. After initialization, UI thread exceptions show an error prompt and the editor keeps running. Before it, or for a terminating exception, a fatal error prompt with the log file path is shown (skipped with a debugger attached, so it breaks instead). Debug builds write no editor log file, same as the game.

## Other dumps

Debug builds only, in the debug folder:

- `player<id>_desync_state_hash.txt`: written once per match on each client when the relay server reports a desync. Holds the client's state hash and state breakdown for the desync frame, so comparing two players' files shows what diverged. Overwrites the previous one.
- Dev triggered: `r2d_screenshot.png`, `r2d_frametimes*.txt/.csv` (`FrameTimeRecorder`), `replays/<replay>_botstories/` next to saved replays (`BotStory`), `<player>_inputs.txt` and `<player>_inputs_enacted.txt` (`DebugNetcode`), `dump_player_<id>.txt` (`InputSyncer.DumpDebugInputs`), and `diagsessions/` (profiler captures and analyzer reports).

## Adding a new file

Write through `FilePath`/`FolderPath` and `PathConstants`, never a bare relative path. Player facing files go in the save folder, dev output in the debug folder. Anything that can be written repeatedly needs a size cap or a fixed name it overwrites, never an ever-growing set of files. Prefer `Logger.LogRelease` over a new error file. If players may need to find it, add it to the matching "Errors and Crashes" section.
