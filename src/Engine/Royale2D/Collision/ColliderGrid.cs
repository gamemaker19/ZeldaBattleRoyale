using Shared;

namespace Royale2D
{
    // Used for efficient actor collision checking
    // Every collider is re-added each frame, even if it didn't move, so a cell's order always matches actor update order. Collision caps and
    // distance ties depend on that order, and skipping still colliders would make it depend on grid history instead. Not a HashSet since
    // its iteration order is not netcode safe
    public class ColliderGrid
    {
        public const int CellSize = 48;

        public Dictionary<GridCoords, List<ColliderComponent>> grid;
        public int width;
        public int height;
        readonly NoAllocList<GridCoords> queryGridCoords = new();
        // Bumped per query, and stamped on each collider the query outputs, so a collider spanning several cells is only output once.
        // This replaced output.Contains, which was quadratic in how many colliders share the cells (i.e. a big pile of dropped items took
        // most of the main thread). Shared by every grid, so a collider that moved sections can't match a stale stamp. Main thread only,
        // like the queryGridCoords this already borrows
        static long lastQueryStamp;

        public ColliderGrid(WorldSection worldSection)
        {
            grid = new Dictionary<GridCoords, List<ColliderComponent>>();
            width = MyMath.DivideRoundUp(worldSection.pixelWidth, CellSize);
            height = MyMath.DivideRoundUp(worldSection.pixelHeight, CellSize);
        }

        public void GetColliderComponents(List<ColliderComponent> output, IntRect myWorldRect, WorldSection section)
        {
            using var queryGridCoordsContext = queryGridCoords.Use();
            List<GridCoords> queryGridCoordsResults = queryGridCoordsContext.list;
            output.Clear();
            long queryStamp = ++lastQueryStamp;
            Helpers.GetOverlappingGridCoords(queryGridCoordsResults, width, height, myWorldRect, CellSize);
            foreach (GridCoords gridCoord in queryGridCoordsResults)
            {
                List<ColliderComponent>? currentCCs = grid.GetValueOrDefault(gridCoord);
                if (currentCCs != null)
                {
                    foreach (ColliderComponent cc in currentCCs)
                    {
                        if (cc.gridQueryStamp == queryStamp) continue;
                        cc.gridQueryStamp = queryStamp;
                        output.Add(cc);
                    }
                }
            }
        }

        public void UpdateInGrid(ColliderComponent colliderComponent, WorldSection section)
        {
            using var queryGridCoordsContext = queryGridCoords.Use();
            List<GridCoords> queryGridCoordsResults = queryGridCoordsContext.list;
            // Clear out current actor data in grid
            RemoveFromGrid(colliderComponent);

            IntRect boundingRect = colliderComponent.GetColliderBoundingRect();
            Helpers.GetOverlappingGridCoords(queryGridCoordsResults, width, height, boundingRect, CellSize);
            foreach (GridCoords gridCoord in queryGridCoordsResults)
            {
                List<ColliderComponent>? ccs = grid.GetValueOrDefault(gridCoord);
                if (ccs == null)
                {
                    ccs = [];
                    grid[gridCoord] = ccs;
                }

                ccs.Add(colliderComponent);
                colliderComponent.gridCoords.Add(gridCoord);
            }
        }

        public void RemoveFromGrid(ColliderComponent colliderComponent)
        {
            foreach (GridCoords gridCoord in colliderComponent.gridCoords)
            {
                List<ColliderComponent>? ccs = grid.GetValueOrDefault(gridCoord);
                if (ccs != null)
                {
                    ccs.Remove(colliderComponent);
                    /*
                    // If we do this every time, we force re-allocations every frame in `ccs = []` line above
                    if (ccs.Count == 0)
                    {
                        grid.Remove(gridCoord);
                    }
                    */
                }
                
            }
            colliderComponent.gridCoords.Clear();
        }

        public void DrawDebug(Drawer drawer)
        {
            Rect screenRect = drawer.GetScreenRect();
            for (int i = 0; i < height; i++)
            {
                for (int j = 0; j < width; j++)
                {
                    float x = j * CellSize;
                    float y = i * CellSize;

                    if (x < screenRect.x1 - CellSize || x > screenRect.x2 || y < screenRect.y1 - CellSize || y > screenRect.y2)
                    {
                        continue;
                    }

                    drawer.DrawRectWH(x, y, CellSize, CellSize, true, Colors.DebugGreen, 1, Colors.DebugRed);
                    GridCoords gc = new GridCoords(i, j);
                    drawer.DrawText((grid.GetValueOrDefault(gc)?.Count() ?? 0).ToString(), x, y, fontType: FontType.Small);
                }
            }
        }
    }
}
