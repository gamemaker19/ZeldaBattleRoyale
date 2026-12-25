using Shared;

namespace Royale2D
{
    // Finds the shakable tree clumps at match start and picks which sparkling ones hide a chest item. See ShakableTree
    public static class TreePlacer
    {
        const int MaxItemTrees = 24;
        // Keeps maps with few trees from having most of them sparkle
        const int MinTreesPerItemTree = 10;
        const int RngSeedSalt = 0x7EE51;

        public static void PlaceTrees(World world)
        {
            if (!HasTreeClump(world)) return;

            List<ShakableTree> itemTreeCandidates = [];
            List<TileClumpInstance> clumpInstances = [];
            foreach (WorldSection section in world.sections)
            {
                foreach (WorldSectionLayer layer in section.layers)
                {
                    CollectTreeClumpInstances(layer, clumpInstances);
                    foreach (TileClumpInstance clumpInstance in clumpInstances)
                    {
                        if (HasAdjacentCollisionTile(layer, clumpInstance)) continue;
                        ShakableTree? tree = ShakableTree.TryCreate(layer, clumpInstance);
                        if (tree == null) continue;
                        layer.shakableTrees[Helpers.GetIJHashCode(clumpInstance.i1, clumpInstance.j1)] = tree;
                        section.shakableTrees.Add(tree);
                        if (!DigSpotPlacer.IsUnderChildSection(section, clumpInstance.i1, clumpInstance.j1, clumpInstance.GetTileHeight(), clumpInstance.GetTileWidth()))
                        {
                            itemTreeCandidates.Add(tree);
                        }
                    }
                }
            }

            if (world.IsGladiator()) return;

            // Its own seeded RNG so this doesn't shift the gameplay RNG, and every client picks the same trees
            NetcodeSafeRng rng = new NetcodeSafeRng(world.match.settings.rngSeed ^ RngSeedSalt);
            int itemTreeCount = Math.Min(MaxItemTrees, itemTreeCandidates.Count / MinTreesPerItemTree);
            for (int n = 0; n < itemTreeCount; n++)
            {
                int pick = rng.RandomRange(n, itemTreeCandidates.Count - 1);
                ShakableTree tree = itemTreeCandidates[pick];
                itemTreeCandidates[pick] = itemTreeCandidates[n];
                tree.MakeItemTree();
                tree.layer.section.itemTrees.Add(tree);
            }
        }

        // Any solid tile in the ring around the clump, i.e. trees packed next to other trees. These never drop anything
        static bool HasAdjacentCollisionTile(WorldSectionLayer layer, TileClumpInstance clump)
        {
            for (int i = clump.i1 - 1; i <= clump.i2 + 1; i++)
            {
                for (int j = clump.j1 - 1; j <= clump.j2 + 1; j++)
                {
                    bool isInside = i >= clump.i1 && i <= clump.i2 && j >= clump.j1 && j <= clump.j2;
                    if (isInside) continue;
                    if (layer.GetTileInstance(i, j) is TileInstance tile && tile.hitboxMode != TileHitboxMode.None) return true;
                }
            }
            return false;
        }

        static bool HasTreeClump(World world)
        {
            foreach (TileClump tileClump in world.tileClumps.Values)
            {
                if (tileClump.HasTag(TileClumpTags.Tree)) return true;
            }
            return false;
        }

        // Sorted, since the cache's enumeration order isn't guaranteed to match across clients
        static void CollectTreeClumpInstances(WorldSectionLayer layer, List<TileClumpInstance> output)
        {
            output.Clear();
            foreach ((int key, TileClumpInstance clumpInstance) in layer.tileClumpInstanceCache)
            {
                if (!clumpInstance.tileClump.HasTag(TileClumpTags.Tree)) continue;
                // The cache has an entry for each of the clump's tiles, so only its top left one counts
                if (key != Helpers.GetIJHashCode(clumpInstance.i1, clumpInstance.j1)) continue;
                output.Add(clumpInstance);
            }
            output.Sort((a, b) => a.i1 != b.i1 ? a.i1.CompareTo(b.i1) : a.j1.CompareTo(b.j1));
        }

        public static void RenderMinimapDots(World world, Minimap minimap, bool big)
        {
            foreach (WorldSection section in world.sections)
            {
                foreach (ShakableTree tree in section.itemTrees)
                {
                    FdPoint mainSectionPos = section.GetMainSectionPos(tree.clumpInstance.GetCenterPos());
                    minimap.DrawDotOnMinimap(mainSectionPos.ToFloatPoint(), big ? 3 : 2, SFML.Graphics.Color.Green);
                }
            }
        }
    }
}
