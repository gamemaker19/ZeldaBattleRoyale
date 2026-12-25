using Shared;

namespace Royale2D
{
    // Picks a debug template from environment variables instead of RunDebugScenario, so automated runs (i.e. an AI agent profiling a stress
    // test) never have to edit AdHocDebugScenarios.cs or Program.cs. e.g.
    //   ROYALE2D_DEBUG_SCENARIO=CrowdBrawl:99      (also PairwiseFights:<bots>, OfflineWithBots:<bots>)
    //   ROYALE2D_DEBUG_SCENARIO=MatchTest:PerfCrowdedMatch   (any match test, see OnlinePerfMatchTests. This host launches the other windows, and all exit when done)
    //   ROYALE2D_FRAME_TIMES=5,10                  (optional: skip 5 sim seconds, record 10, then write the frame times and close the game)
    //   ROYALE2D_UNLIMITED_FPS=1                   (optional: no vsync or frame cap, so fps and Display time show GPU load instead of the 60 cap)
    //   ROYALE2D_WIDE_VIEW=2,2560x1080             (optional: camera zoom and Allow Widescreen, in a window of that size. Needs High Fidelity)
    //   ROYALE2D_WIDE_VIEW=2,fullscreen            (same, but full screen like the option, at the desktop's resolution)
    public partial class Debug
    {
        public const string LaunchScenarioEnvVar = "ROYALE2D_DEBUG_SCENARIO";
        public const string LaunchFrameTimesEnvVar = "ROYALE2D_FRAME_TIMES";
        public const string LaunchUnlimitedFpsEnvVar = "ROYALE2D_UNLIMITED_FPS";
        public const string LaunchWideViewEnvVar = "ROYALE2D_WIDE_VIEW";

        bool closeGameAfterFrameTimes;

        bool TryRunLaunchScenario()
        {
            string? value = Environment.GetEnvironmentVariable(LaunchScenarioEnvVar);
            if (string.IsNullOrWhiteSpace(value)) return false;

            string? frameTimes = Environment.GetEnvironmentVariable(LaunchFrameTimesEnvVar);
            if (!string.IsNullOrWhiteSpace(frameTimes))
            {
                string[] pieces = frameTimes.Split(',', StringSplitOptions.TrimEntries);
                if (pieces.Length != 2 || !int.TryParse(pieces[0], out int skipSeconds) || !int.TryParse(pieces[1], out int recordSeconds))
                {
                    throw new ArgumentException($"{LaunchFrameTimesEnvVar} must be \"<skip sim seconds>,<record sim seconds>\", not \"{frameTimes}\"");
                }
                frameTimeRecordSkipSeconds = skipSeconds;
                frameTimeRecordSeconds = recordSeconds;
                closeGameAfterFrameTimes = true;
            }

            if (Environment.GetEnvironmentVariable(LaunchUnlimitedFpsEnvVar) == "1") unlimitedFPS = true;

            string? wideView = Environment.GetEnvironmentVariable(LaunchWideViewEnvVar);
            if (!string.IsNullOrWhiteSpace(wideView))
            {
                string[] pieces = wideView.Split([',', 'x'], StringSplitOptions.TrimEntries);
                bool isFullScreen = pieces.Length == 2 && pieces[1] == "fullscreen";
                uint width = 0, height = 0;
                if (!float.TryParse(pieces[0], System.Globalization.CultureInfo.InvariantCulture, out float zoom)
                    || (!isFullScreen && (pieces.Length != 3 || !uint.TryParse(pieces[1], out width) || !uint.TryParse(pieces[2], out height))))
                {
                    throw new ArgumentException($"{LaunchWideViewEnvVar} must be \"<camera zoom>,<window width>x<window height>\" or \"<camera zoom>,fullscreen\", not \"{wideView}\"");
                }
                forceCameraZoom = zoom;
                forceWidescreen = true;
                if (isFullScreen)
                {
                    forceFullScreen = true;
                }
                else
                {
                    windowWidth = width;
                    windowHeight = height;
                }
            }

            string[] nameAndArg = value.Split(':', StringSplitOptions.TrimEntries);
            string name = nameAndArg[0];
            int botCount = nameAndArg.Length > 1 && int.TryParse(nameAndArg[1], out int parsed) ? parsed : 99;
            switch (name)
            {
                case "CrowdBrawl": TemplateCrowdBrawl(botCount); break;
                case "PairwiseFights": TemplatePairwiseFights(botCount); break;
                case "OfflineWithBots": TemplateTestOfflineWithBots(botCount); break;
                // The windows this host launches inherit the env vars, so each runs the same test and records its own frame times
                case "MatchTest" when nameAndArg.Length > 1: TemplateRunMatchTest(nameAndArg[1], automated: true); break;
                default: throw new ArgumentException($"{LaunchScenarioEnvVar} has unknown scenario \"{value}\". Use CrowdBrawl, PairwiseFights, OfflineWithBots or MatchTest:<test name>");
            }

            Logger.Log($"Debug scenario from {LaunchScenarioEnvVar}: {value}");
            return true;
        }
    }
}
