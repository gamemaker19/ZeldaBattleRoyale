using Pathfinding;
using Shared;

namespace Royale2D
{
    // Runs pathfinding on ThreadedBotWorkScheduler's worker thread when it's the active scheduler; otherwise runs inline.
    // The bot story's pathfinder log is rented inside the query itself, so a job dropped when the scheduler stops never touches the story
    public static class BotPathfindingQueries
    {
        static PathfinderLog? RentStoryPathfinderLog(Bot bot, string debugIdentifier, string sectionName)
        {
            BotStoryPathfinding detail = BotStory.GetPathfindingDetail();
            return detail == BotStoryPathfinding.None ? null : bot.story.RentPathfinderLog(debugIdentifier, sectionName, detail);
        }

        // Resolves to whether the search gave up at maxVisitedNodes
        public static ValueTask<bool> FindBestPathAsync(
            this TilePathfinder pathfinder,
            Bot bot,
            string debugIdentifier,
            string sectionName,
            List<GridCoords> path,
            TileData[,] tileGrid,
            GridCoords start,
            GridCoords end,
            int maxVisitedNodes)
        {
            if (bot.world.botWorkScheduler is ThreadedBotWorkScheduler threaded)
            {
                return new ValueTask<bool>(threaded.RunAsync(bot, pathfinder.noAllocCache, () => FindBestPath(pathfinder, bot, debugIdentifier, sectionName, path, tileGrid, start, end, maxVisitedNodes)));
            }

            return new ValueTask<bool>(FindBestPath(pathfinder, bot, debugIdentifier, sectionName, path, tileGrid, start, end, maxVisitedNodes));
        }

        static bool FindBestPath(TilePathfinder pathfinder, Bot bot, string debugIdentifier, string sectionName, List<GridCoords> path, TileData[,] tileGrid, GridCoords start, GridCoords end, int maxVisitedNodes)
        {
            PathfinderLog? log = RentStoryPathfinderLog(bot, debugIdentifier, sectionName);
            bool reachedMaxVisited = pathfinder.WithLog(log).FindBestPath(path, tileGrid, start, end, maxVisitedNodes);
            if (log != null) bot.story.EndPathfind(log);
            return reachedMaxVisited;
        }

        public static ValueTask<GridCoords?> FindNearestTileAsync(
            this TilePathfinder pathfinder,
            Bot bot,
            string debugIdentifier,
            string sectionName,
            TileData[,] tileGrid,
            GridCoords start,
            Func<GridCoords, bool> predicate,
            int maxVisitedTiles,
            Func<GridCoords, bool>? canEnter = null)
        {
            if (bot.world.botWorkScheduler is ThreadedBotWorkScheduler threaded)
            {
                return new ValueTask<GridCoords?>(threaded.RunAsync(bot, pathfinder.noAllocCache, () => FindNearestTile(pathfinder, bot, debugIdentifier, sectionName, tileGrid, start, predicate, maxVisitedTiles, canEnter)));
            }

            return new ValueTask<GridCoords?>(FindNearestTile(pathfinder, bot, debugIdentifier, sectionName, tileGrid, start, predicate, maxVisitedTiles, canEnter));
        }

        static GridCoords? FindNearestTile(TilePathfinder pathfinder, Bot bot, string debugIdentifier, string sectionName, TileData[,] tileGrid, GridCoords start, Func<GridCoords, bool> predicate, int maxVisitedTiles, Func<GridCoords, bool>? canEnter)
        {
            PathfinderLog? log = RentStoryPathfinderLog(bot, debugIdentifier, sectionName);
            GridCoords? result = pathfinder.WithLog(log).FindNearestTile(tileGrid, start, predicate, maxVisitedTiles, canEnter);
            if (log != null) bot.story.EndPathfind(log);
            return result;
        }

        public static ValueTask FindBestPathAsync(
            this NodePathfinder pathfinder,
            Bot bot,
            string debugIdentifier,
            List<NavMeshNode> path,
            NavMeshNode start,
            NavMeshNode end,
            Func<NavMeshNode, double>? getCostToNode = null,
            Func<NavMeshNode, bool>? isNodePathable = null,
            Func<NavMeshNode, NavMeshNode, bool>? isLinkPathable = null)
        {
            if (bot.world.botWorkScheduler is ThreadedBotWorkScheduler threaded)
            {
                return new ValueTask(threaded.RunAsync(bot, pathfinder.noAllocCache, () => FindBestPath(pathfinder, bot, debugIdentifier, path, start, end, getCostToNode, isNodePathable, isLinkPathable)));
            }

            FindBestPath(pathfinder, bot, debugIdentifier, path, start, end, getCostToNode, isNodePathable, isLinkPathable);
            return ValueTask.CompletedTask;
        }

        static void FindBestPath(NodePathfinder pathfinder, Bot bot, string debugIdentifier, List<NavMeshNode> path, NavMeshNode start, NavMeshNode end, Func<NavMeshNode, double>? getCostToNode, Func<NavMeshNode, bool>? isNodePathable, Func<NavMeshNode, NavMeshNode, bool>? isLinkPathable)
        {
            PathfinderLog? log = RentStoryPathfinderLog(bot, debugIdentifier, "");
            pathfinder.WithLog(log).FindBestPath(path, start, end, getCostToNode, isNodePathable, isLinkPathable);
            if (log != null) bot.story.EndPathfind(log);
        }

        public static ValueTask FindPathToNearestNodeAsync(
            this NodePathfinder pathfinder,
            Bot bot,
            string debugIdentifier,
            List<NavMeshNode> path,
            NavMeshNode start,
            Func<NavMeshNode, bool> predicate,
            Func<NavMeshNode, double>? getCostToNode = null,
            Func<NavMeshNode, bool>? isNodePathable = null,
            Func<NavMeshNode, NavMeshNode, bool>? isLinkPathable = null)
        {
            if (bot.world.botWorkScheduler is ThreadedBotWorkScheduler threaded)
            {
                return new ValueTask(threaded.RunAsync(bot, pathfinder.noAllocCache, () => FindPathToNearestNode(pathfinder, bot, debugIdentifier, path, start, predicate, getCostToNode, isNodePathable, isLinkPathable)));
            }

            FindPathToNearestNode(pathfinder, bot, debugIdentifier, path, start, predicate, getCostToNode, isNodePathable, isLinkPathable);
            return ValueTask.CompletedTask;
        }

        static void FindPathToNearestNode(NodePathfinder pathfinder, Bot bot, string debugIdentifier, List<NavMeshNode> path, NavMeshNode start, Func<NavMeshNode, bool> predicate, Func<NavMeshNode, double>? getCostToNode, Func<NavMeshNode, bool>? isNodePathable, Func<NavMeshNode, NavMeshNode, bool>? isLinkPathable)
        {
            PathfinderLog? log = RentStoryPathfinderLog(bot, debugIdentifier, "");
            pathfinder.WithLog(log).FindPathToNearestNode(path, start, predicate, getCostToNode, isNodePathable, isLinkPathable);
            if (log != null) bot.story.EndPathfind(log);
        }
    }
}
