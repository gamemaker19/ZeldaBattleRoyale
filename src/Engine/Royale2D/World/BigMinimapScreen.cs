namespace Royale2D
{
    public abstract class BigMinimapScreen
    {
        public World world;
        public int gridWidth;
        public int gridHeight;
        public Minimap minimap;
        readonly DropLandingResolver dropLandingResolver;
        MapTilePreview? tilePreview;
        const int DropSnapThresholdTiles = 2;

        public List<Character> characters => world.characters;
        // Whether drop tiles marked as flute-only count, on top of the ones everything can drop at
        protected virtual bool allowsFluteOnlyDropTiles => false;

        public BigMinimapScreen(World world, Storm storm, MinimapSpriteData minimapSpriteData, string renderTextureName)
        {
            this.world = world;

            gridWidth = world.mainSection.gridWidth;
            gridHeight = world.mainSection.gridHeight;
            dropLandingResolver = new(this);

            minimap = new Minimap(
                mapWidth: world.mainSection.pixelWidth,
                mapHeight: world.mainSection.pixelHeight,
                minimapWidth: Game.ClassicScreenW,
                minimapHeight: Game.ScreenH,
                startX: minimapSpriteData.scaledTopLeftX,
                startY: minimapSpriteData.scaledTopLeftY,
                endX: minimapSpriteData.scaledBottomRightX,
                endY: minimapSpriteData.scaledBottomRightY,
                storm,
                renderTextureName,
                useBigIcons: true);
        }

        // The minimap is drawn centered in the screen, at the classic width
        protected Point GetScreenPos(Point mapPos) => minimap.GetMinimapPos(mapPos).AddXY(Game.ClassicOffsetX, 0);

        // Main section px per frame the cursor moves at while the tile preview is held
        protected const int ZoomedCursorSpeedPx = 2;

        // Gameplay controls, since the landing screens' cursors move in the simulation. The full screen map uses them too, to match
        protected const string ZoomControl = Control.Attack;
        protected const string ZoomText = $"{ZoomControl} (hold): Zoom";

        // Drawing is local only, so it reads the local input even where the zoomed cursor speed reads the synced one
        protected void RenderTilePreviewIfHeld(Drawer drawer, Point mapPos, string zoomControl)
        {
            if (Menu.current != null || !Game.input.IsHeld(zoomControl)) return;
            tilePreview ??= new MapTilePreview(world);
            tilePreview.Render(drawer, mapPos, GetScreenPos(mapPos));
        }

        public bool CanLand(int i, int j)
        {
            return dropLandingResolver.TryFindDroppableTile(i, j, DropSnapThresholdTiles, out _, out _);
        }

        // Unlike CanLand, doesn't snap to a nearby tile
        public bool CanDropAt(int i, int j)
        {
            return dropLandingResolver.TryFindDroppableTile(i, j, 0, out _, out _);
        }

        public bool TryGetDroppableTile(int i, int j, out int dropI, out int dropJ)
        {
            return dropLandingResolver.TryFindDroppableTile(i, j, DropSnapThresholdTiles, out dropI, out dropJ);
        }

        public bool TryGetDroppableTileWithin(int i, int j, int maxDistance, out int dropI, out int dropJ)
        {
            return dropLandingResolver.TryFindDroppableTile(i, j, maxDistance, out dropI, out dropJ);
        }

        public bool TrySnapToDroppableTile(BattleBusData battleBusData)
        {
            if (TryGetDroppableTile(battleBusData.dropI, battleBusData.dropJ, out int i, out int j))
            {
                battleBusData.dropIFd = i;
                battleBusData.dropJFd = j;
                return true;
            }

            return false;
        }

        public void MoveToNearestDroppableTile(BattleBusData battleBusData)
        {
            if (dropLandingResolver.TryFindDroppableTile(battleBusData.dropI, battleBusData.dropJ, int.MaxValue, out int i, out int j))
            {
                battleBusData.dropIFd = i;
                battleBusData.dropJFd = j;
                return;
            }

            throw new InvalidOperationException("No droppable tile found. This should never happen unless map is misconfigured.");
        }

        public bool TryGetLandingSectionAndGridCoords(int i, int j, out WorldSection section, out int sectionI, out int sectionJ)
        {
            return dropLandingResolver.TryGetLandingSectionAndGridCoords(i, j, out section, out sectionI, out sectionJ);
        }

        // Reverse of TryGetLandingSectionAndGridCoords: given grid coords local to a section (e.g. copied while
        // playing/editing that section directly), find the raw main-grid coords used by the minimap/battle bus.
        public bool TryGetRawMapCoords(WorldSection section, int sectionI, int sectionJ, out int rawI, out int rawJ)
        {
            return dropLandingResolver.TryGetRawMapCoords(section, sectionI, sectionJ, out rawI, out rawJ);
        }

        public bool InBounds(int i, int j)
        {
            return i >= 0 && i < gridHeight && j >= 0 && j < gridWidth;
        }

        sealed class DropLandingResolver
        {
            // A landed character's 16x16 wall collider spans 2x2 tiles from the drop tile (see Character.GetDropLandingPos)
            const int LandingFootprintTiles = 2;

            readonly BigMinimapScreen screen;
            readonly int[] queue;
            readonly int[] distances;
            readonly int[] visitedSearchIds;
            int searchId;

            public DropLandingResolver(BigMinimapScreen screen)
            {
                this.screen = screen;
                int gridCellCount = screen.gridWidth * screen.gridHeight;
                queue = new int[gridCellCount];
                distances = new int[gridCellCount];
                visitedSearchIds = new int[gridCellCount];
            }

            public bool TryFindDroppableTile(int startI, int startJ, int maxDistance, out int dropI, out int dropJ)
            {
                dropI = startI;
                dropJ = startJ;
                if (!screen.InBounds(startI, startJ))
                {
                    return false;
                }

                if (CanDropAt(startI, startJ))
                {
                    return true;
                }

                BeginSearch();
                int queueHead = 0;
                int queueTail = 0;
                int startIndex = GetIndex(startI, startJ);
                queue[queueTail++] = startIndex;
                distances[startIndex] = 0;
                visitedSearchIds[startIndex] = searchId;

                while (queueHead < queueTail)
                {
                    int index = queue[queueHead++];
                    int distance = distances[index];
                    if (distance >= maxDistance)
                    {
                        continue;
                    }

                    int i = index / screen.gridWidth;
                    int j = index - (i * screen.gridWidth);
                    if (TryVisitNeighbor(i - 1, j, distance + 1, ref queueTail, out dropI, out dropJ)
                        || TryVisitNeighbor(i + 1, j, distance + 1, ref queueTail, out dropI, out dropJ)
                        || TryVisitNeighbor(i, j - 1, distance + 1, ref queueTail, out dropI, out dropJ)
                        || TryVisitNeighbor(i, j + 1, distance + 1, ref queueTail, out dropI, out dropJ))
                    {
                        return true;
                    }
                }

                dropI = startI;
                dropJ = startJ;
                return false;
            }

            bool TryVisitNeighbor(int i, int j, int distance, ref int queueTail, out int dropI, out int dropJ)
            {
                dropI = i;
                dropJ = j;
                if (!screen.InBounds(i, j))
                {
                    return false;
                }

                int index = GetIndex(i, j);
                if (visitedSearchIds[index] == searchId)
                {
                    return false;
                }

                if (CanDropAt(i, j))
                {
                    return true;
                }

                visitedSearchIds[index] = searchId;
                distances[index] = distance;
                queue[queueTail++] = index;
                return false;
            }

            bool CanDropAt(int i, int j)
            {
                return TryGetLandingSectionAndGridCoords(i, j, out WorldSection section, out int sectionI, out int sectionJ)
                    // Landing under something drawn above the character (i.e. a roof or tree canopy) would hide them, so disallow it
                    && !section.IsCoveredByTopLayer(sectionI, sectionJ, LandingFootprintTiles);
            }

            public bool TryGetLandingSectionAndGridCoords(int i, int j, out WorldSection section, out int sectionI, out int sectionJ)
            {
                section = screen.world.mainSection;
                sectionI = i;
                sectionJ = j;
                if (!screen.InBounds(i, j))
                {
                    return false;
                }

                return screen.world.TryGetDropSectionAt(i, j, screen.allowsFluteOnlyDropTiles, out section, out sectionI, out sectionJ);
            }

            public bool TryGetRawMapCoords(WorldSection section, int sectionI, int sectionJ, out int rawI, out int rawJ)
            {
                if (section == screen.world.mainSection)
                {
                    rawI = sectionI;
                    rawJ = sectionJ;
                    return true;
                }

                if (section.mainSectionChildPos != null)
                {
                    rawI = sectionI + section.mainSectionChildPos.Value.i;
                    rawJ = sectionJ + section.mainSectionChildPos.Value.j;
                    return true;
                }

                rawI = 0;
                rawJ = 0;
                return false;
            }

            int GetIndex(int i, int j)
            {
                return (i * screen.gridWidth) + j;
            }

            void BeginSearch()
            {
                searchId++;
                if (searchId != int.MaxValue)
                {
                    return;
                }

                Array.Clear(visitedSearchIds, 0, visitedSearchIds.Length);
                searchId = 1;
            }
        }
    }
}
