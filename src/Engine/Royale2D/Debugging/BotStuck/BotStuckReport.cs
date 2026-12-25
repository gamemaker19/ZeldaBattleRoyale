using System.Globalization;

namespace Royale2D
{
    // Builds the end of run report from a BotStuckTracker. The RESULT line is key=value pairs for BotStuckOrchestrator to parse
    public static class BotStuckReport
    {
        const int TopCount = 5;
        // Spots are grouped by this many tiles
        const int SpotGroupTiles = 4;

        public static List<string> Build(BotStuckTracker tracker, int seed, BotStuckConfig config)
        {
            int nowFrame = tracker.world.frameNum;
            List<BotStuckIncident> incidents = tracker.incidents;
            double botMinutes = tracker.botMinutes;
            double per10BotMin = botMinutes > 0 ? incidents.Count / botMinutes * 10 : 0;
            double stuckSeconds = incidents.Sum(incident => incident.GetDurationFrames(nowFrame)) / 60.0;

            List<string> lines = [];
            string typeCounts = string.Join(" ", Enum.GetValues<BotStuckType>().Select(type => $"{type}={incidents.Count(i => i.type == type)}"));
            lines.Add($"RUN seed={seed} bots={config.bots} seconds={config.seconds} botMinutes={F(botMinutes)} incidents={incidents.Count} " +
                $"per10BotMin={F(per10BotMin)} stuckSeconds={F(stuckSeconds)} {typeCounts}");

            foreach (BotStuckIncident incident in incidents.OrderBy(i => i.type).ThenBy(i => i.sinceFrame))
            {
                lines.Add($"INCIDENT {incident.Describe(nowFrame)}");
            }

            foreach (var group in incidents
                .GroupBy(i => (i.section, i: i.y / 8 / SpotGroupTiles, j: i.x / 8 / SpotGroupTiles))
                .OrderByDescending(g => g.Count()).Take(TopCount))
            {
                int i = group.Key.i * SpotGroupTiles + SpotGroupTiles / 2;
                int j = group.Key.j * SpotGroupTiles + SpotGroupTiles / 2;
                lines.Add($"TOP spot={i},{j},{group.Key.section.name} incidents={group.Count()} types={string.Join(",", group.Select(x => x.type).Distinct())}");
            }

            foreach (var group in incidents.GroupBy(i => i.GetMainBehavior()).OrderByDescending(g => g.Count()).Take(TopCount))
            {
                lines.Add($"TOP behavior={group.Key} incidents={group.Count()} types={string.Join(",", group.Select(x => x.type).Distinct())}");
            }

            lines.Add($"RESULT per10BotMin={F(per10BotMin)} incidents={incidents.Count} botMinutes={F(botMinutes)} stuckSeconds={F(stuckSeconds)} {typeCounts}");
            return lines;
        }

        public static string F(double value)
        {
            return value.ToString("0.00", CultureInfo.InvariantCulture);
        }
    }
}
