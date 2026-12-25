using System.Text;
using Shared;

namespace Royale2D
{
    // The analysis text file saved next to a flagged match's replay. Agents studying the match add their notes under its last heading
    public static class BotDeathReport
    {
        // How far before an incident to start watching the replay
        const int ReplayLeadFrames = 20 * 60;

        // m:ss of world time, which is also the replay's time
        public static string Time(int frame)
        {
            int seconds = Math.Max(0, frame) / 60;
            return $"{seconds / 60}:{seconds % 60:00}";
        }

        public static string Build(BotDeathTracker tracker, BotDeathConfig config, int seed, string replayPath, FolderPath storiesFolder)
        {
            World world = tracker.world;
            StringBuilder text = new();
            text.AppendLine($"# Bot death review: {Path.GetFileName(replayPath)}");
            text.AppendLine();
            text.AppendLine($"- Replay: {replayPath}");
            text.AppendLine($"- Bot stories: {storiesFolder.fullPath}");
            text.AppendLine($"- Seed {seed}, {config.bots} bots{(config.smart ? ", all smart" : "")}, {config.map}, {(world.IsMoonPearlMode() ? "moon pearl mode" : "battle royale")}, " +
                $"{(config.circle != null ? $"twilight start circle {config.circle}, " : "")}" +
                $"ended at {Time(world.frameNum)}{(world.gameMode.IsOver() ? "" : " (cut off, not over)")}");
            string causes = string.Join(", ", tracker.deathsByCause.OrderByDescending(pair => pair.Value).Select(pair => $"{pair.Key} {pair.Value}"));
            text.AppendLine($"- {tracker.deaths} deaths: {(causes == "" ? "none" : causes)}");
            text.AppendLine($"- Times are m:ss of replay time. Each incident's watch time is {ReplayLeadFrames / 60}s before it started");
            if (config.alive != null) text.AppendLine($"- alive:{config.alive}: only incidents with {config.alive} or fewer alive are flagged");

            List<BotDeathIncident> flagged = tracker.incidents.Where(incident => incident.isFlagged).OrderBy(incident => incident.frame).ToList();
            List<BotDeathIncident> notFlagged = tracker.incidents.Where(incident => !incident.isFlagged).OrderBy(incident => incident.frame).ToList();
            text.AppendLine();
            text.AppendLine($"## Flagged ({flagged.Count})");
            for (int i = 0; i < flagged.Count; i++)
            {
                AppendIncident(text, $"{i + 1}.", flagged[i]);
            }

            text.AppendLine();
            text.AppendLine($"## Not flagged ({notFlagged.Count})");
            foreach (BotDeathIncident incident in notFlagged)
            {
                text.AppendLine($"- {incident.Describe()}");
            }

            text.AppendLine();
            text.AppendLine("## Agent notes");
            text.AppendLine();
            return text.ToString();
        }

        static void AppendIncident(StringBuilder text, string number, BotDeathIncident incident)
        {
            text.AppendLine();
            text.AppendLine($"### {number} {incident.type}: \"{incident.botName}\" at {Time(incident.frame)}, {incident.verdict}");
            text.AppendLine($"- Watch from {Time(incident.sinceFrame - ReplayLeadFrames)}. Story: {incident.storyFileName}");
            foreach (string detail in incident.details)
            {
                text.AppendLine($"- {detail}");
            }
        }
    }
}
