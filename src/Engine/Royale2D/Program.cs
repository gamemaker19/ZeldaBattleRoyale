using System.Diagnostics;
using System.Text.Json;
using Shared;

namespace Royale2D
{
    class Program
    {
        static void Main(string[] args)
        {
            Logger.programVersion = $"{Versions.GameName} {Versions.EngineVersion}";
            // The try/catch below only covers the main thread
            Logger.LogUnhandledExceptions();
#if DEBUG
            int? matchTestsExitCode = MatchTestOrchestrator.TryRun(args);
            if (matchTestsExitCode != null)
            {
                Environment.Exit(matchTestsExitCode.Value);
            }
#endif

            try
            {
                UseAppBundleResourcesAsWorkingDirectory();
                InternetServersMenu.CreateDefaultServersFileIfMissing();
                EngineLaunchArgs? engineLaunchArgs = GetEngineLaunchArgs(args);
#if DEBUG
                var debug = new Debug(engineLaunchArgs);
                if (!debug.ignoreDebugInDebug)
                {
                    Debug.main = debug;
                }
#endif

                if (Debugger.IsAttached)
                {
                    Logger.Log("DEBUGGING");
                }

                if (!CheckGpuSupport())
                {
                    return;
                }

                Game.Init();

                Game.StartGameLoop();
#if DEBUG
                // A match test window closed by hand exits with its result, or fails if it had none, rather than exiting 0 like a pass
                if (Debug.main?.matchTestRunner is { isAutomated: true } runner)
                {
                    Environment.ExitCode = runner.exitCodeIfClosed;
                }
#endif
            }
            catch (Exception ex)
            {
                CrashHandler.OnFatalException(ex);
            }
            finally
            {
                Logger.SaveLogFile();
            }
        }

        // Apps launched from Finder start in "/", so point relative paths (assets, bundled files) at the bundle's Contents/Resources
        static void UseAppBundleResourcesAsWorkingDirectory()
        {
            if (!OperatingSystem.IsMacOS())
            {
                return;
            }

            FolderPath resourcesFolder = new FolderPath(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources")));
            if (resourcesFolder.Exists())
            {
                Directory.SetCurrentDirectory(resourcesFolder.fullPath);
            }
        }

        // Tileset and spritesheet atlases are packed up to this size
        const uint MinimumTextureSize = 1024;

        // Returns false if this GPU can't run the game, after telling the player why. Must run before any textures are created
        static bool CheckGpuSupport()
        {
            return CheckGpuSupport(SFML.Graphics.Texture.MaximumSize);
        }

        static bool CheckGpuSupport(uint maxTextureSize)
        {
            if (maxTextureSize >= MinimumTextureSize)
            {
                return true;
            }

            string message = $"Your graphics card reported a maximum texture size of {maxTextureSize}x{maxTextureSize}, but {Versions.GameName} needs at least {MinimumTextureSize}x{MinimumTextureSize}.";
            Helpers.ShowErrorModal(Versions.GameName + " - Unsupported graphics card", message);
            return false;
        }

        static EngineLaunchArgs? GetEngineLaunchArgs(string[] args)
        {
            if (args.Length == 0)
            {
                return null;
            }

            try
            {
                return JsonHelpers.DeserializeJson<EngineLaunchArgs>(args[0]);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
