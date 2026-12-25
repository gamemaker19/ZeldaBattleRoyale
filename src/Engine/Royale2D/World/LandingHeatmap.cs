using Shared;

namespace Royale2D
{
    // Bot-only battle bus landing preference. Cells near chests (and the master sword) are up to MaxWeight times as likely to be picked,
    // capped low so bots don't pile into one area. Indoor chests count where their section maps onto the overworld. In moon pearl mode the
    // first drop's pearls scale that up near them and down to MinWeight far from them
    public class LandingHeatmap
    {
        public const float MaxWeight = 5;
        public const int CellTiles = 8;
        // 3 screen widths out from each chest
        const float ChestRadiusTiles = 96;
        // 2 screen widths out from the landable cell nearest the master sword
        const float MasterSwordRadiusTiles = 64;
        // Only moon pearl mode goes below 1x, away from the pearls
        public const float MinWeight = 1 / MaxWeight;
        // 1.5 screen widths
        const float PearlRadiusTiles = 48;
        // Indoor chests take longer to reach. Ones within this many tiles of walking from the overworld get IndoorChestWeight, farther ones
        // less, by how many times farther they are
        const float IndoorChestWeight = 0.5f;
        const float IndoorFullWeightDistanceTiles = 16;

        public readonly int cellRows;
        public readonly int cellCols;
        // Heat from 0 to 1 while building, then the final weights
        readonly float[] weights;

        public LandingHeatmap(World world)
        {
            WorldSection mainSection = world.mainSection;
            cellRows = (mainSection.gridHeight + CellTiles - 1) / CellTiles;
            cellCols = (mainSection.gridWidth + CellTiles - 1) / CellTiles;
            weights = new float[cellRows * cellCols];

            foreach ((float i, float j, float weight) in GetChests(world))
            {
                AddFalloff(i, j, ChestRadiusTiles, (cell, falloff) => weights[cell] += weight * falloff);
            }
            bool[] landableCells = GetLandableCells(world);
            NormalizeToLandableMax(landableCells);

            // Applied on top of the chests so the sword's pull is the same on every map, however many chests are near it. Max instead of
            // add, so it doesn't stack with nearby chests past the cap
            if (world.masterSwordPedestal is MasterSwordPedestal masterSword && TryGetNearestLandableCell(landableCells, GetMainGridPos(masterSword.section, masterSword.pos), out int swordRow, out int swordCol))
            {
                AddFalloff((swordRow + 0.5f) * CellTiles, (swordCol + 0.5f) * CellTiles, MasterSwordRadiusTiles, (cell, falloff) => weights[cell] = Math.Max(weights[cell], falloff));
            }

            for (int k = 0; k < weights.Length; k++)
            {
                weights[k] = 1 + weights[k] * (MaxWeight - 1);
            }

            if (world.moonPearlSpawner is MoonPearlSpawner spawner && spawner.nextDropCoords.Count > 0) ApplyPearls(spawner.nextDropCoords);
        }

        // In moon pearl mode, the first drop's pearls land about when bots do. Scales each cell by the nearest one: up to MaxWeight times
        // at a pearl, 1x at PearlRadiusTiles, down to MinWeight times at twice that and beyond
        void ApplyPearls(List<GridCoords> pearls)
        {
            for (int row = 0; row < cellRows; row++)
            {
                float i = (row + 0.5f) * CellTiles;
                for (int col = 0; col < cellCols; col++)
                {
                    float j = (col + 0.5f) * CellTiles;
                    float minDistSquared = float.MaxValue;
                    foreach (GridCoords pearl in pearls)
                    {
                        float di = pearl.i - i;
                        float dj = pearl.j - j;
                        minDistSquared = Math.Min(minDistSquared, di * di + dj * dj);
                    }
                    float t = Math.Clamp(1 - MathF.Sqrt(minDistSquared) / PearlRadiusTiles, -1, 1);
                    int cell = row * cellCols + col;
                    weights[cell] = Math.Clamp(weights[cell] * MathF.Pow(MaxWeight, t), MinWeight, MaxWeight);
                }
            }
        }

        public float GetWeight(int i, int j)
        {
            return GetCellWeight(i / CellTiles, j / CellTiles);
        }

        public float GetCellWeight(int row, int col)
        {
            return weights[row * cellCols + col];
        }

        // Calls apply(cell index, falloff) for each cell whose center is within radius, falloff going from 1 at the center to 0 at the radius
        void AddFalloff(float i, float j, float radiusTiles, Action<int, float> apply)
        {
            float radiusSquared = radiusTiles * radiusTiles;
            int minRow = Math.Max(0, (int)((i - radiusTiles) / CellTiles));
            int maxRow = Math.Min(cellRows - 1, (int)((i + radiusTiles) / CellTiles));
            int minCol = Math.Max(0, (int)((j - radiusTiles) / CellTiles));
            int maxCol = Math.Min(cellCols - 1, (int)((j + radiusTiles) / CellTiles));
            for (int row = minRow; row <= maxRow; row++)
            {
                float di = i - (row + 0.5f) * CellTiles;
                for (int col = minCol; col <= maxCol; col++)
                {
                    float dj = j - (col + 0.5f) * CellTiles;
                    float distSquared = di * di + dj * dj;
                    if (distSquared >= radiusSquared) continue;
                    apply(row * cellCols + col, 1 - MathF.Sqrt(distSquared) / radiusTiles);
                }
            }
        }

        // Scaled against the best cell bots can land in, so it gets the full weight even when an undroppable cell scores higher. Those are clamped
        void NormalizeToLandableMax(bool[] landableCells)
        {
            float maxScore = 0;
            for (int k = 0; k < weights.Length; k++)
            {
                if (landableCells[k] && weights[k] > maxScore) maxScore = weights[k];
            }
            for (int k = 0; k < weights.Length; k++)
            {
                weights[k] = maxScore > 0 ? Math.Min(1, weights[k] / maxScore) : 0;
            }
        }

        // Searches outward ring by ring, since the sword can sit deep in undroppable ground (i.e. lightworld's woods) or right next to droppable ground
        bool TryGetNearestLandableCell(bool[] landableCells, (float i, float j) pos, out int bestRow, out int bestCol)
        {
            int startRow = Math.Clamp((int)(pos.i / CellTiles), 0, cellRows - 1);
            int startCol = Math.Clamp((int)(pos.j / CellTiles), 0, cellCols - 1);
            bestRow = -1;
            bestCol = -1;
            int bestDistSquared = int.MaxValue;
            int maxRing = Math.Max(cellRows, cellCols);
            for (int ring = 0; ring <= maxRing; ring++)
            {
                // Every cell on a later ring is at least this far away
                if (ring * ring > bestDistSquared) break;

                for (int row = startRow - ring; row <= startRow + ring; row++)
                {
                    if (row < 0 || row >= cellRows) continue;
                    bool isEdgeRow = row == startRow - ring || row == startRow + ring;
                    for (int col = startCol - ring; col <= startCol + ring; col += isEdgeRow || ring == 0 ? 1 : ring * 2)
                    {
                        if (col < 0 || col >= cellCols) continue;
                        int distSquared = (row - startRow) * (row - startRow) + (col - startCol) * (col - startCol);
                        if (distSquared >= bestDistSquared || !landableCells[row * cellCols + col]) continue;
                        bestDistSquared = distSquared;
                        bestRow = row;
                        bestCol = col;
                    }
                }
            }
            return bestRow != -1;
        }

        // Built from the drop tile lists instead of checking every tile, since World.TryGetDropSectionAt loops over all sections per tile
        bool[] GetLandableCells(World world)
        {
            bool[] landableCells = new bool[weights.Length];
            foreach (int hash in world.mainSection.dropData.dropTileCoordHashes)
            {
                Shared.GridCoords coords = Shared.GridCoords.FromHashCode(hash);
                MarkLandable(landableCells, coords.i, coords.j);
            }

            foreach (WorldSection section in world.sections)
            {
                if (section.mainSectionChildPos is not { } childPos) continue;
                foreach (int hash in section.dropData.dropTileCoordHashes)
                {
                    Shared.GridCoords coords = Shared.GridCoords.FromHashCode(hash);
                    int i = coords.i + childPos.i;
                    int j = coords.j + childPos.j;
                    if (IsCellLandable(landableCells, i, j)) continue;
                    // Confirms this child is the section showing at that tile
                    if (world.TryGetDropSectionAt(i, j, false, out _, out _, out _)) MarkLandable(landableCells, i, j);
                }
            }
            return landableCells;
        }

        void MarkLandable(bool[] landableCells, int i, int j)
        {
            if (TryGetCellIndex(i, j, out int cell)) landableCells[cell] = true;
        }

        bool IsCellLandable(bool[] landableCells, int i, int j)
        {
            return TryGetCellIndex(i, j, out int cell) && landableCells[cell];
        }

        bool TryGetCellIndex(int i, int j, out int cell)
        {
            int row = i / CellTiles;
            int col = j / CellTiles;
            cell = row * cellCols + col;
            return i >= 0 && j >= 0 && row < cellRows && col < cellCols;
        }

        static List<(float i, float j, float weight)> GetChests(World world)
        {
            Dictionary<NavMeshNode, float> indoorDistances = GetIndoorTravelDistances(world);
            List<(float i, float j, float weight)> chests = [];
            foreach (NavMeshNode node in world.navMesh.nodes)
            {
                if (node.type != NavMeshNodeType.Chest || node.mapSection is not WorldSection section) continue;
                // Bots don't pay to play gambling games
                if (section.gamblingGameType != GamblingGameType.None) continue;
                // Sections with no mapping to the overworld have no meaningful position on it
                if (section != world.mainSection && section.mainSectionChildPos == null && section.indoorMappingToMain == null) continue;

                float weight = 1;
                if (IsIndoors(world, section))
                {
                    // Bots can't reach it either
                    if (!indoorDistances.TryGetValue(node, out float distance)) continue;
                    weight = IndoorChestWeight * Math.Min(1, IndoorFullWeightDistanceTiles / Math.Max(1, distance));
                }

                GridCoords coords = node.chestCoords ?? node.coords;
                (float i, float j) = GetMainGridPos(section, new FdPoint(Fd.New(coords.j * 8 + 8), Fd.New(coords.i * 8 + 8)));
                chests.Add((i, j, weight));
            }
            return chests;
        }

        // Child sections sit right on the overworld, so only sections reached through an entrance count as indoors
        static bool IsIndoors(World world, WorldSection section)
        {
            return section != world.mainSection && section.mainSectionChildPos == null;
        }

        // Nav mesh travel distance in tiles from the nearest overworld entrance to each indoor node, so chests deep in a dungeon (even
        // several sections in) count as farther. Linked entrances in different sections are the same doorway, so crossing one is free
        static Dictionary<NavMeshNode, float> GetIndoorTravelDistances(World world)
        {
            Dictionary<NavMeshNode, float> distances = [];
            PriorityQueue<NavMeshNode, float> queue = new();
            foreach (NavMeshNode node in world.navMesh.nodes)
            {
                if (node.type != NavMeshNodeType.Entrance || node.mapSection is not WorldSection section || IsIndoors(world, section)) continue;
                distances[node] = 0;
                queue.Enqueue(node, 0);
            }

            while (queue.TryDequeue(out NavMeshNode? node, out float distance))
            {
                if (distance > distances[node]) continue;
                foreach (NavMeshNode neighbor in node.neighbors)
                {
                    // Overworld travel is already covered by the heatmap's falloff
                    if (neighbor.mapSection is not WorldSection neighborSection || !IsIndoors(world, neighborSection)) continue;

                    float step = neighborSection == node.mapSection ? GetDistance(node.coords, neighbor.coords) : 0;
                    float neighborDistance = distance + step;
                    if (distances.TryGetValue(neighbor, out float best) && best <= neighborDistance) continue;
                    distances[neighbor] = neighborDistance;
                    queue.Enqueue(neighbor, neighborDistance);
                }
            }
            return distances;
        }

        static float GetDistance(GridCoords a, GridCoords b)
        {
            float di = a.i - b.i;
            float dj = a.j - b.j;
            return MathF.Sqrt(di * di + dj * dj);
        }

        static (float i, float j) GetMainGridPos(WorldSection section, FdPoint pos)
        {
            FdPoint mainPos = section.GetMainSectionPos(pos);
            return (mainPos.y.floatVal / 8, mainPos.x.floatVal / 8);
        }
    }
}
