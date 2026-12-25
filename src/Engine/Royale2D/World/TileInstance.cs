using Shared;

namespace Royale2D
{
    public struct TileInstance : IEquatable<TileInstance>
    {
        // If you change this or the ledge height rules (GetLineLedgeHeight, GetLedgeHeightTileInfo), change the bot pathfinder's
        // ledge jump copy of them too: TilePathfinder.TryGetLedgeJumpNeighbor/HasLedgeWayTile in src/Pathfinding (engine and map editor)
        const int MaxNonSlopeLedgeHeightTiles = 3;

        public int i;
        public int j;
        public WorldSectionLayer layer;
        public TileData tileData;
        public Collider? collider => tileData.collider;
        public TileHitboxMode hitboxMode => tileData.hitboxMode;
        public bool IsLedge() => tileData.HasLedgeTag();
        public TileAnimation? tileAnimation => tileData.tileAnimation;

        public TileInstance(WorldSectionLayer layer, TileData tileData, int i, int j)
        {
            this.layer = layer;
            this.tileData = tileData;
            this.i = i;
            this.j = j;
        }

        public void Render(Drawer drawer)
        {
            if (Debug.main != null && Debug.main.showHitboxes == true && collider != null)
            {
                var color = Colors.DebugBlue;
                if (i == Debug.main.hitTileCoords?.i && j == Debug.main.hitTileCoords?.j) color = Colors.DebugRed;
                drawer.DrawPolygon(collider.GetTileInstanceWorldShape(this).GetPoints(), color, true, ZIndex.UIGlobal);
            }
        }

        /*
        // Need for this is eliminated with tags, a more generic system
        public TileClumpInstance? GetTileClumpInstanceFromName(params string[] tileClumpNames)
        {
            string key = new GridCoords(i, j).ToString();
            if (layer.tileClumpInstanceCache.ContainsKey(key))
            {
                TileClumpInstance tileClumpInstance = layer.tileClumpInstanceCache[key];
                if (tileClumpNames.Contains(tileClumpInstance.tileClump.name))
                {
                    return tileClumpInstance;
                }
            }
            return null;
        }
        */

        public TileClumpInstance? GetTileClumpInstanceFromTag(string tag)
        {
            int key = Helpers.GetIJHashCode(i, j);
            if (layer.tileClumpInstanceCache.TryGetValue(key, out TileClumpInstance tileClumpInstance))
            {
                if (tileClumpInstance.tileClump.HasTag(tag))
                {
                    return tileClumpInstance;
                }
            }
            return null;
        }

        public TileClumpInstance? GetTileClumpInstanceFromTag(List<string> tags)
        {
            int key = Helpers.GetIJHashCode(i, j);
            if (layer.tileClumpInstanceCache.TryGetValue(key, out TileClumpInstance tileClumpInstance))
            {
                if (tileClumpInstance.tileClump.HasAnyTag(tags))
                {
                    return tileClumpInstance;
                }
            }
            return null;
        }

        public TileClumpInstance? GetTileClumpInstanceFromNamePrefix(string namePrefix)
        {
            int key = Helpers.GetIJHashCode(i, j);
            if (layer.tileClumpInstanceCache.TryGetValue(key, out TileClumpInstance tileClumpInstance))
            {
                if (tileClumpInstance.tileClump.name.StartsWith(namePrefix))
                {
                    return tileClumpInstance;
                }
            }
            return null;
        }

        /*
        public Point GetCenterPos()
        {
            return new Point((j * 8) + 4, (i * 8) + 4);
        }
        */

        public IntPoint GetWorldCenterPos()
        {
            return new IntPoint((j * 8) + 4, (i * 8) + 4);
        }

        public IntPoint GetLedgeDir()
        {
            IntPoint dir;
            
            if (tileData.HasTag(TileTag.LedgeLeft)) dir = new IntPoint(-1, 0);
            else if (tileData.HasTag(TileTag.LedgeRight)) dir = new IntPoint(1, 0);
            else if (tileData.HasTag(TileTag.LedgeUp)) dir = new IntPoint(0, -1);
            else if (tileData.HasTag(TileTag.LedgeDown)) dir = new IntPoint(0, 1);
            else if (tileData.HasTag(TileTag.LedgeUpLeft)) dir = new IntPoint(-1, -1);
            else if (tileData.HasTag(TileTag.LedgeUpRight)) dir = new IntPoint(1, -1);
            else if (tileData.HasTag(TileTag.LedgeDownLeft)) dir = new IntPoint(-1, 1);
            else if (tileData.HasTag(TileTag.LedgeDownRight)) dir = new IntPoint(1, 1);
            else
            {
                return IntPoint.Zero;
            }

            return dir;
        }

        public bool CanNudgeLeft(int yDir)
        {
            TileInstance? td1 = layer.GetTileInstance(i, j - 1);
            TileInstance? td2 = layer.GetTileInstance(i, j - 2);
            if (yDir == 1 && td1?.hitboxMode == TileHitboxMode.DiagTopRight || yDir == -1 && td1?.hitboxMode == TileHitboxMode.DiagBotRight) return false;
            return td1?.hitboxMode != TileHitboxMode.FullTile && td2?.hitboxMode == TileHitboxMode.None;
        }

        public bool CanNudgeRight(int yDir)
        {
            TileInstance? td1 = layer.GetTileInstance(i, j + 1);
            TileInstance? td2 = layer.GetTileInstance(i, j + 2);
            if (yDir == 1 && td1?.hitboxMode == TileHitboxMode.DiagTopLeft || yDir == -1 && td1?.hitboxMode == TileHitboxMode.DiagBotLeft) return false;
            return td1?.hitboxMode != TileHitboxMode.FullTile && td2?.hitboxMode == TileHitboxMode.None;
        }

        public bool CanNudgeUp(int xDir)
        {
            TileInstance? td1 = layer.GetTileInstance(i - 1, j);
            TileInstance? td2 = layer.GetTileInstance(i - 2, j);
            if (xDir == 1 && td1?.hitboxMode == TileHitboxMode.DiagBotLeft || xDir == -1 && td1?.hitboxMode == TileHitboxMode.DiagBotRight) return false;
            return td1?.hitboxMode != TileHitboxMode.FullTile && td2?.hitboxMode == TileHitboxMode.None;
        }

        public bool CanNudgeDown(int xDir)
        {
            TileInstance? td1 = layer.GetTileInstance(i + 1, j);
            TileInstance? td2 = layer.GetTileInstance(i + 2, j);
            if (xDir == 1 && td1?.hitboxMode == TileHitboxMode.DiagTopLeft || xDir == -1 && td1?.hitboxMode == TileHitboxMode.DiagTopRight) return false;
            return td1?.hitboxMode != TileHitboxMode.FullTile && td2?.hitboxMode == TileHitboxMode.None;
        }

        // Returns the number of collision tiles in the xDir and yDir specified assuming this TileInstance is a ledge tile, or 0 if the ledge can't be used.
        // Slope tiles going the ledge's way directly past the ledge are unlimited, but from the first other tile on, every tile (slopes included) counts toward a max.
        // On straight ledges, a non-solid tile followed by a ledge going the same way counts as two slope tiles.
        // Ledge height contributor tiles count as slopes, and layers above the ledge's extend the scan. A ledge's number tag skips the scan
        public int GetTileLedgeHeight(int xDir, int yDir)
        {
            if (tileData.customLedgeTiles > 0) return tileData.customLedgeTiles;
            return GetLineLedgeHeight(i, j, xDir, yDir);
        }

        // Max ledge height over every tile line the body covers past a straight ledge, so a longer slope beside the ledge tile counts.
        // Lines that can't be used (0) don't drag it down
        public int GetFootprintLedgeHeight(IntRect bodyRect)
        {
            IntPoint ledgeDir = GetLedgeDir();
            if (ledgeDir.IsZero()) return 0;
            if (tileData.customLedgeTiles > 0 || (ledgeDir.x != 0 && ledgeDir.y != 0)) return GetTileLedgeHeight(ledgeDir.x, ledgeDir.y);

            bool isVertical = ledgeDir.y != 0;
            int start = isVertical ? FloorToTile(bodyRect.x1) : FloorToTile(bodyRect.y1);
            int end = isVertical ? FloorToTile(bodyRect.x2 - 1) : FloorToTile(bodyRect.y2 - 1);
            int maxHeight = 0;
            for (int line = start; line <= end; line++)
            {
                int height = isVertical ? GetLineLedgeHeight(i, line, 0, ledgeDir.y) : GetLineLedgeHeight(line, j, ledgeDir.x, 0);
                maxHeight = Math.Max(maxHeight, height);
            }
            return maxHeight;
        }

        static int FloorToTile(int pixel) => pixel >= 0 ? pixel / 8 : ((pixel + 1) / 8) - 1;

        int GetLineLedgeHeight(int startI, int startJ, int xDir, int yDir)
        {
            int height = 0;
            int nonSlopeStreakTiles = 0;
            bool slopeStreakBroken = false;
            if (xDir == 0 && yDir == 0)
            {
                throw new Exception("xDir and yDir cannot both be 0");
                // return Point.zero;
            }

            while (true)
            {
                GetLedgeHeightTileInfo(startI + yDir, startJ + xDir, Math.Sign(xDir), Math.Sign(yDir), out bool solidTileFound, out bool isSlope);
                if (!solidTileFound)
                {
                    bool isStraight = xDir == 0 || yDir == 0;
                    IntPoint dir = new IntPoint(Math.Sign(xDir), Math.Sign(yDir));
                    if (!isStraight || !HasLedgeWithDir(startI + yDir + dir.y, startJ + xDir + dir.x, dir)) break;
                    if (slopeStreakBroken)
                    {
                        nonSlopeStreakTiles += 2;
                        if (nonSlopeStreakTiles > MaxNonSlopeLedgeHeightTiles) return 0;
                    }
                    xDir += 2 * Math.Sign(xDir);
                    yDir += 2 * Math.Sign(yDir);
                    height += 2;
                    continue;
                }

                if (!isSlope) slopeStreakBroken = true;
                if (slopeStreakBroken)
                {
                    nonSlopeStreakTiles++;
                    if (nonSlopeStreakTiles > MaxNonSlopeLedgeHeightTiles) return 0;
                }

                xDir += Math.Sign(xDir);
                yDir += Math.Sign(yDir);
                height++;
            }

            return height;
        }

        // Layers above the ledge's are treated as part of its layer. Only slopes going down the ledge's way count as slopes,
        // or a hillside running alongside the ledge would make the jump fly across the whole hill.
        // Mirrored by TilePathfinder.HasLedgeWayTile, so change both together
        void GetLedgeHeightTileInfo(int tileI, int tileJ, int ledgeDirX, int ledgeDirY, out bool solidTileFound, out bool isSlope)
        {
            solidTileFound = false;
            isSlope = false;
            List<WorldSectionLayer> layers = layer.section.layers;
            for (int layerIndex = layer.layerIndex; layerIndex < layers.Count; layerIndex++)
            {
                TileInstance? tileInstance = layers[layerIndex].GetTileInstance(tileI, tileJ);
                if (tileInstance == null) continue;
                TileData tileData = tileInstance.Value.tileData;
                bool isLedgeHeightContributor = tileData.HasTag(TileTag.LedgeHeightContributor);
                if (tileInstance.Value.collider != null || isLedgeHeightContributor) solidTileFound = true;
                bool slopesLedgeWay = (tileData.slopeDir.x * ledgeDirX) + (tileData.slopeDir.y * ledgeDirY) > 0;
                if (slopesLedgeWay || isLedgeHeightContributor) isSlope = true;
            }
        }

        bool HasLedgeWithDir(int tileI, int tileJ, IntPoint ledgeDir)
        {
            List<WorldSectionLayer> layers = layer.section.layers;
            for (int layerIndex = layer.layerIndex; layerIndex < layers.Count; layerIndex++)
            {
                TileInstance? tileInstance = layers[layerIndex].GetTileInstance(tileI, tileJ);
                if (tileInstance != null && tileInstance.Value.GetLedgeDir() == ledgeDir) return true;
            }
            return false;
        }

        public bool CanLedgeJump()
        {
            IntPoint ledgeDir = GetLedgeDir();
            if (ledgeDir.IsZero()) return false;
            int tileHeight = GetTileLedgeHeight(ledgeDir.x, ledgeDir.y);
            if (tileHeight <= 0) return false;
            return true;
        }

        public bool Equals(TileInstance other)
        {
            return i == other.i && j == other.j && layer == other.layer;
        }

        public override bool Equals(object? obj)
        {
            return obj is TileInstance other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(i, j, layer);
        }
    }
}
