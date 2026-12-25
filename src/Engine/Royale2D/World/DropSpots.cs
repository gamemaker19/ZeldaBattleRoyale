using Shared;

namespace Royale2D
{
    // Where things fall from the sky (moon pearls, crystal drops): battle bus drop tiles with a clear 2x2 landing spot well away from walls,
    // rolled with their own seeded RNG so they don't shift the gameplay RNG, and every client rolls the same spots
    public class DropSpots
    {
        // Same as a landing character's, so nothing lands under a roof or canopy that would hide it
        const int LandingFootprintTiles = 2;
        const int WallClearanceTiles = 8;
        // About two screens apart
        const int ScatterMinDistTiles = 64;
        const int ScatterAttempts = 30;
        const int MaxRolls = 2000;
        const int NearbyRadiusTiles = WallClearanceTiles * 2;
        const long NearbyRadiusSq = (long)NearbyRadiusTiles * NearbyRadiusTiles;
        const int NearbyAttempts = 100;

        readonly World world;
        readonly NetcodeSafeRng rng;
        // Top left tiles of 2x2 landing spots in main section grid coords: battle bus drop tiles in the main section or its child sections,
        // in (i, j) order unless it fell back to spots that aren't clear
        readonly List<GridCoords> dropCoords;
        // Every drop tile, clear or not, in (i, j) order. Empty if there are no clear spots
        readonly List<GridCoords> anyCoords = [];
        readonly List<GridCoords> nearbyCandidates = [];
        // The less ideal drop tiles, only used by RollLoosened
        readonly List<GridCoords> nearWallCoords = [];
        readonly List<GridCoords> roofedCoords = [];
        // Reused by RollLoosened
        readonly List<GridCoords> looseCandidates = [];

        public bool isEmpty => dropCoords.Count == 0;

        public DropSpots(World world, int rngSeedSalt)
        {
            this.world = world;
            rng = new NetcodeSafeRng(world.match.settings.rngSeed ^ rngSeedSalt);
            dropCoords = CollectDropCoords(world, anyCoords, nearWallCoords, roofedCoords);
        }

        // Rolling clear spots directly favors big open areas, so this rolls any drop tile, making each area as likely as its size,
        // then a random clear spot near it. Drop tiles with no clear spot nearby are rerolled. Null if the drop tile isn't allowed, which skips
        // the nearby search when most of the map isn't (i.e. a late safe zone). The caller still checks the clear spot
        GridCoords? RollCandidate(Func<GridCoords, bool>? isAllowed)
        {
            if (anyCoords.Count == 0) return dropCoords[rng.RandomRange(0, dropCoords.Count - 1)];

            for (int attempt = 0; attempt < NearbyAttempts; attempt++)
            {
                GridCoords raw = anyCoords[rng.RandomRange(0, anyCoords.Count - 1)];
                if (isAllowed != null && !isAllowed(raw)) return null;
                nearbyCandidates.Clear();
                for (int i = raw.i - NearbyRadiusTiles; i <= raw.i + NearbyRadiusTiles; i++)
                {
                    for (int k = LowerBound(dropCoords, i, raw.j - NearbyRadiusTiles); k < dropCoords.Count; k++)
                    {
                        GridCoords candidate = dropCoords[k];
                        if (candidate.i != i || candidate.j > raw.j + NearbyRadiusTiles) break;
                        long di = candidate.i - raw.i;
                        long dj = candidate.j - raw.j;
                        if (di * di + dj * dj <= NearbyRadiusSq) nearbyCandidates.Add(candidate);
                    }
                }
                if (nearbyCandidates.Count > 0) return nearbyCandidates[rng.RandomRange(0, nearbyCandidates.Count - 1)];
            }
            return dropCoords[rng.RandomRange(0, dropCoords.Count - 1)];
        }

        static int LowerBound(List<GridCoords> sortedCoords, int i, int j)
        {
            int lo = 0;
            int hi = sortedCoords.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                GridCoords coords = sortedCoords[mid];
                if (coords.i < i || (coords.i == i && coords.j < j)) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        // Tries for a spot isAllowed accepts, at least ScatterMinDistTiles from the last lookback spots in rolledCoords, falling back to
        // the farthest allowed candidate tried on maps or zones too small for it. Null if no roll was allowed. Never call it when isEmpty
        public GridCoords? RollScattered(List<GridCoords> rolledCoords, int lookback, Func<GridCoords, bool>? isAllowed = null, bool requireScattered = false)
        {
            int recentStart = Math.Max(0, rolledCoords.Count - lookback);
            GridCoords? best = null;
            long bestMinDistSq = -1;
            int allowedTried = 0;
            // Keeps rolling past rejected spots so a small allowed area (i.e. a late safe zone) still gets ScatterAttempts candidates to scatter
            for (int roll = 0; roll < MaxRolls && allowedTried < ScatterAttempts; roll++)
            {
                if (RollCandidate(isAllowed) is not GridCoords candidate) continue;
                if (isAllowed != null && !isAllowed(candidate)) continue;
                allowedTried++;

                long minDistSq = GetMinDistSq(candidate, rolledCoords, recentStart);
                if (minDistSq >= ScatterMinDistSq) return candidate;
                if (!requireScattered && minDistSq > bestMinDistSq)
                {
                    best = candidate;
                    bestMinDistSq = minDistSq;
                }
            }
            return best;
        }

        // Like RollScattered, but never returns a spot isAllowed rejects unless no drop tile at all is allowed. If rolls miss (i.e. a tiny late
        // safe zone), every spot is checked, giving up one goal at a time: wall clearance, then scattering, then not landing under a roof.
        // With nothing allowed, it's the spot closest to target. Only spots within searchRadiusTiles of target (i.e. the safe zone's center and
        // radius) are checked, so the full checks stay cheap. Never call it when isEmpty
        public GridCoords RollLoosened(List<GridCoords> rolledCoords, int lookback, Func<GridCoords, bool> isAllowed, GridCoords target, int searchRadiusTiles)
        {
            if (RollScattered(rolledCoords, lookback, isAllowed, requireScattered: true) is GridCoords rolled) return rolled;

            var search = new LooseSearch(rolledCoords, Math.Max(0, rolledCoords.Count - lookback), isAllowed, target, (long)searchRadiusTiles * searchRadiusTiles);
            if (TryPickAllowed(dropCoords, null, search, requireScattered: true) is GridCoords ideal) return ideal;
            if (TryPickAllowed(dropCoords, nearWallCoords, search, requireScattered: true) is GridCoords nearWall) return nearWall;
            if (TryPickAllowed(dropCoords, nearWallCoords, search, requireScattered: false) is GridCoords unscattered) return unscattered;
            if (TryPickAllowed(roofedCoords, null, search, requireScattered: false) is GridCoords roofed) return roofed;

            GridCoords closest = dropCoords[0];
            long closestDistSq = long.MaxValue;
            FindClosest(dropCoords, target, ref closest, ref closestDistSq);
            FindClosest(nearWallCoords, target, ref closest, ref closestDistSq);
            FindClosest(roofedCoords, target, ref closest, ref closestDistSq);
            return closest;
        }

        readonly record struct LooseSearch(List<GridCoords> rolledCoords, int recentStart, Func<GridCoords, bool> isAllowed, GridCoords target, long searchRadiusSq);

        // A random one of the allowed spots in both lists
        GridCoords? TryPickAllowed(List<GridCoords> coords, List<GridCoords>? moreCoords, LooseSearch search, bool requireScattered)
        {
            looseCandidates.Clear();
            AddAllowed(coords, search, requireScattered);
            if (moreCoords != null) AddAllowed(moreCoords, search, requireScattered);
            if (looseCandidates.Count == 0) return null;
            return looseCandidates[rng.RandomRange(0, looseCandidates.Count - 1)];
        }

        void AddAllowed(List<GridCoords> coords, LooseSearch search, bool requireScattered)
        {
            foreach (GridCoords candidate in coords)
            {
                if (GetDistSqFromCenter(candidate, search.target) > search.searchRadiusSq) continue;
                if (requireScattered && GetMinDistSq(candidate, search.rolledCoords, search.recentStart) < ScatterMinDistSq) continue;
                if (search.isAllowed(candidate)) looseCandidates.Add(candidate);
            }
        }

        const long ScatterMinDistSq = (long)ScatterMinDistTiles * ScatterMinDistTiles;

        static long GetMinDistSq(GridCoords candidate, List<GridCoords> rolledCoords, int recentStart)
        {
            long minDistSq = long.MaxValue;
            for (int i = recentStart; i < rolledCoords.Count; i++)
            {
                long di = candidate.i - rolledCoords[i].i;
                long dj = candidate.j - rolledCoords[i].j;
                minDistSq = Math.Min(minDistSq, di * di + dj * dj);
            }
            return minDistSq;
        }

        static void FindClosest(List<GridCoords> coords, GridCoords target, ref GridCoords closest, ref long closestDistSq)
        {
            foreach (GridCoords candidate in coords)
            {
                long distSq = GetDistSqFromCenter(candidate, target);
                if (distSq >= closestDistSq) continue;
                closest = candidate;
                closestDistSq = distSq;
            }
        }

        // From the center of the 2x2 landing spot
        static long GetDistSqFromCenter(GridCoords coords, GridCoords target)
        {
            long di = coords.i + LandingFootprintTiles / 2 - target.i;
            long dj = coords.j + LandingFootprintTiles / 2 - target.j;
            return di * di + dj * dj;
        }

        // Only called on spots from this class's lists: drop tiles, or main section spawn points on maps without any
        public (WorldSection section, GridCoords sectionCoords) GetSectionAndCoords(GridCoords mainCoords)
        {
            world.TryGetDropSectionAt(mainCoords.i, mainCoords.j, false, out WorldSection section, out int sectionI, out int sectionJ);
            return (section, new GridCoords(sectionI, sectionJ));
        }

        static List<GridCoords> CollectDropCoords(World world, List<GridCoords> anyCoords, List<GridCoords> nearWallCoords, List<GridCoords> roofedCoords)
        {
            List<GridCoords> dropCoords = [];
            Dictionary<WorldSection, int[,]> wallCountsBySection = [];
            WorldSection mainSection = world.mainSection;
            for (int i = 0; i < mainSection.gridHeight; i++)
            {
                for (int j = 0; j < mainSection.gridWidth; j++)
                {
                    if (!world.TryGetDropSectionAt(i, j, false, out WorldSection section, out int sectionI, out int sectionJ)) continue;
                    anyCoords.Add(new GridCoords(i, j));
                    if (section.IsCoveredByTopLayer(sectionI, sectionJ, LandingFootprintTiles))
                    {
                        roofedCoords.Add(new GridCoords(i, j));
                        continue;
                    }
                    if (!wallCountsBySection.TryGetValue(section, out int[,]? wallCounts))
                    {
                        wallCounts = GetWallCounts(section);
                        wallCountsBySection[section] = wallCounts;
                    }
                    if (IsNearWall(section, wallCounts, sectionI, sectionJ)) nearWallCoords.Add(new GridCoords(i, j));
                    else dropCoords.Add(new GridCoords(i, j));
                }
            }

            // A map too cramped for any wall clearance still gets drops
            if (dropCoords.Count == 0)
            {
                anyCoords.Clear();
                dropCoords.AddRange(nearWallCoords);
            }

            // Gladiator maps without minimaps don't need drop tiles, so drops land on their spawn points
            if (dropCoords.Count == 0)
            {
                foreach (SpawnPoint spawnPoint in mainSection.spawnPoints)
                {
                    dropCoords.Add(new GridCoords(Math.Max(0, (spawnPoint.pos.y.intVal / 8) - 1), Math.Max(0, (spawnPoint.pos.x.intVal / 8) - 1)));
                }
            }
            return dropCoords;
        }

        // Well away from walls so the minimap makes it clear where something will drop, instead of a spot right by a wall
        // leaving it unclear which side of it (i.e. up a cliff or inside a building) it's on
        static bool IsNearWall(WorldSection section, int[,] wallCounts, int i, int j)
        {
            int top = i - WallClearanceTiles;
            int left = j - WallClearanceTiles;
            int bottom = i + LandingFootprintTiles + WallClearanceTiles;
            int right = j + LandingFootprintTiles + WallClearanceTiles;
            if (top < 0 || left < 0 || bottom > section.gridHeight || right > section.gridWidth) return true;
            return wallCounts[bottom, right] - wallCounts[top, right] - wallCounts[bottom, left] + wallCounts[top, left] > 0;
        }

        // Summed area table: [i, j] is the number of wall tiles above and left of tile (i, j), so any rectangle's count is 4 lookups
        static int[,] GetWallCounts(WorldSection section)
        {
            TileData[,] tileGrid = section.baseTileGrid;
            int[,] wallCounts = new int[section.gridHeight + 1, section.gridWidth + 1];
            for (int i = 0; i < section.gridHeight; i++)
            {
                for (int j = 0; j < section.gridWidth; j++)
                {
                    int isWall = tileGrid[i, j].hitboxMode != TileHitboxMode.None ? 1 : 0;
                    wallCounts[i + 1, j + 1] = isWall + wallCounts[i, j + 1] + wallCounts[i + 1, j] - wallCounts[i, j];
                }
            }

            return wallCounts;
        }
    }
}
