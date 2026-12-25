namespace Royale2D
{
    // Picks the sparkling dig spots hiding a chest item at match start. Each spot is one of the same 16x16 blocks the shovel digs,
    // kept by the section it's in. Only the shovel changes diggable tiles, so a spot's block stays diggable until it's dug
    public static class DigSpotPlacer
    {
        const int MaxSpots = 32;
        // Keeps maps with little diggable ground from being carpeted in spots
        const int MinBlocksPerSpot = 32;
        const int RngSeedSalt = 0x51F3C;

        public static void PlaceSpots(World world)
        {
            List<(WorldSection section, GridCoords coords)> candidates = [];
            foreach (WorldSection section in world.sections)
            {
                CollectCandidates(section, candidates);
            }

            // Its own seeded RNG so this doesn't shift the gameplay RNG, and every client rolls the same spots
            NetcodeSafeRng rng = new NetcodeSafeRng(world.match.settings.rngSeed ^ RngSeedSalt);
            int spotCount = Math.Min(MaxSpots, candidates.Count / MinBlocksPerSpot);
            for (int n = 0; n < spotCount; n++)
            {
                int pick = rng.RandomRange(n, candidates.Count - 1);
                (WorldSection section, GridCoords coords) spot = candidates[pick];
                candidates[pick] = candidates[n];
                spot.section.digSpots.Add(spot.coords);
            }
        }

        static void CollectCandidates(WorldSection section, List<(WorldSection section, GridCoords coords)> candidates)
        {
            // Outdoors, only where the battle bus or flute can land. Other sections (i.e. caves) don't have drop tiles
            bool requireDropTile = section == section.world.mainSection || section.mainSectionChildPos != null;
            for (int i = 0; i < section.gridHeight; i += ShovelState.DigBlockTiles)
            {
                for (int j = 0; j < section.gridWidth; j += ShovelState.DigBlockTiles)
                {
                    var coords = new GridCoords(i, j);
                    if (!ShovelState.IsDigBlockDiggable(section.baseLayer, coords)) continue;
                    if (requireDropTile && !section.dropData.IsDropTile(Shared.GridCoords.GetHashCode(i, j), allowFluteOnly: true)) continue;
                    // The sparkles would be hidden under a roof or canopy
                    if (section.IsCoveredByTopLayer(i, j, ShovelState.DigBlockTiles)) continue;
                    if (IsUnderChildSection(section, i, j, ShovelState.DigBlockTiles, ShovelState.DigBlockTiles)) continue;
                    candidates.Add((section, coords));
                }
            }
        }

        // Main's tiles under a child section aren't where players walk, since the child section replaces them
        public static bool IsUnderChildSection(WorldSection section, int i1, int j1, int rows, int cols)
        {
            World world = section.world;
            if (section != world.mainSection) return false;

            for (int i = i1; i < i1 + rows; i++)
            {
                for (int j = j1; j < j1 + cols; j++)
                {
                    if (world.GetMainOrChildSectionAt(i, j) != section) return true;
                }
            }

            return false;
        }

        public static void RenderMinimapDots(World world, Minimap minimap, bool big)
        {
            foreach (WorldSection section in world.sections)
            {
                foreach (GridCoords coords in section.digSpots)
                {
                    FdPoint mainSectionPos = section.GetMainSectionPos(ShovelState.GetDigBlockCenter(coords));
                    minimap.DrawDotOnMinimap(mainSectionPos.ToFloatPoint(), big ? 3 : 2, SFML.Graphics.Color.Yellow);
                }
            }
        }
    }
}
