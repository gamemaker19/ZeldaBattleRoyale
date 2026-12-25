namespace Royale2D
{
    // Lines a bot up with a shakable tree to bonk it. The BN walks to a spot a little way out from one side of the tree and then walks
    // straight at it, and RollReflex (rolls) or PegasusBootsReflex (dashes) bonk it once in range, since Action presses that would
    // dash only go through from that reflex (see Bot.DropAccidentalDashes)
    public static class BotTreeBonker
    {
        // Between the stand spot's footprint and the tree, so a roll has room to get going before it hits
        const int StandGapTiles = 2;
        // How much of the body has to be beside the tree, across the bonk direction, to count as lined up with it
        const int MinLaneOverlap = 4;

        // The pathfinding coords of the closest walkable spot lined up with a side of the tree, with a clear lane to it, and the way to walk from there
        public static (GridCoords coords, Direction dir)? GetStandCoords(Bot bot, ShakableTree tree)
        {
            Character character = bot.character;
            WorldSectionLayer layer = character.baseLayer;
            TileClumpInstance clump = tree.clumpInstance;
            // The 2x2 footprint centered on the tree across the bonk direction
            int iMid = Math.Max(clump.i1, ((clump.i1 + clump.i2 + 1) / 2) - 1);
            int jMid = Math.Max(clump.j1, ((clump.j1 + clump.j2 + 1) / 2) - 1);
            GridCoords from = character.GetGridCoords();
            (GridCoords, Direction)? best = null;
            int bestDistance = int.MaxValue;
            for (int side = 0; side < 4; side++)
            {
                (GridCoords coords, Direction dir) = GetSideSpot(clump, iMid, jMid, side);
                if (!IsLaneClear(bot, layer, coords, dir)) continue;

                int distance = Math.Abs(coords.i - from.i) + Math.Abs(coords.j - from.j);
                if (distance < bestDistance)
                {
                    best = (coords, dir);
                    bestDistance = distance;
                }
            }
            return best;
        }

        static (GridCoords, Direction) GetSideSpot(TileClumpInstance clump, int iMid, int jMid, int side)
        {
            return side switch
            {
                0 => (new GridCoords(iMid, clump.j1 - StandGapTiles - 2), Direction.Right),
                1 => (new GridCoords(iMid, clump.j2 + 1 + StandGapTiles), Direction.Left),
                2 => (new GridCoords(clump.i1 - StandGapTiles - 2, jMid), Direction.Down),
                _ => (new GridCoords(clump.i2 + 1 + StandGapTiles, jMid), Direction.Up),
            };
        }

        // The stand spot and every footprint between it and the tree
        static bool IsLaneClear(Bot bot, WorldSectionLayer layer, GridCoords coords, Direction dir)
        {
            if (bot.world.storm.IsGridCoordsInStorm(coords, bot.character.section)) return false;

            IntPoint step = Helpers.DirToVec(dir);
            for (int k = 0; k <= StandGapTiles; k++)
            {
                if (!bot.pathfinder.IsWalkable(layer.tileGrid, new GridCoords(coords.i + (step.y * k), coords.j + (step.x * k)))) return false;
            }
            return true;
        }

        // Pixels from the body's front edge to the tree, if the body is lined up with the tree going dir and hasn't passed it
        public static int? GetGapAhead(Character character, ShakableTree tree, Direction dir)
        {
            IntRect body = character.colliderComponent.GetWallColliderBoundingRect();
            TileClumpInstance clump = tree.clumpInstance;
            int x1 = clump.j1 * 8;
            int x2 = (clump.j2 + 1) * 8;
            int y1 = clump.i1 * 8;
            int y2 = (clump.i2 + 1) * 8;

            bool horizontal = dir == Direction.Left || dir == Direction.Right;
            int overlap = horizontal ? Math.Min(body.y2, y2) - Math.Max(body.y1, y1) : Math.Min(body.x2, x2) - Math.Max(body.x1, x1);
            if (overlap < MinLaneOverlap) return null;

            int gap = dir switch
            {
                Direction.Right => x1 - body.x2,
                Direction.Left => body.x1 - x2,
                Direction.Down => y1 - body.y2,
                _ => body.y1 - y2,
            };
            return gap >= 0 ? gap : null;
        }
    }
}
