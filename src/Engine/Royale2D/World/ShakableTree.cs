using Shared;

namespace Royale2D
{
    // A tree tile clump that dashing or rolling into shakes something out of, built at match start by TreePlacer.
    // Item trees sparkle and only drop their item to a boots dash or quake, not a roll. Every other tree rolls for a pickup once, like a pot, with apples in place of hearts and sometimes a swarm of apples or bees. NoApple/NoBee in the clump's name turns those off
    public class ShakableTree
    {
        // Slow enough that drops land within DropCheckTiles of the clump's edge
        static readonly Fd DropSpeed = Fd.New(0, 45);
        static readonly Fd DropStartZ = Fd.New(16);
        // How far outside the clump's edge drops start
        const int DropStartOffset = 6;
        // How far out from the clump's edge a drop's path must be clear
        const int DropCheckTiles = 3;
        const int DropCheckHalfWidth = 6;
        // How far inside the clump's edge the sparkle sits
        const int SparkleInset = 16;
        // Extra height on top of the drop's start height
        const int SparkleRaise = 8;
        static readonly IntPoint[] DropDirs = [new IntPoint(1, 0), new IntPoint(-1, 0), new IntPoint(0, 1), new IntPoint(0, -1)];
        // Chance a rolled apple or bee comes out as a swarm, if no side is blocked
        const int SwarmPercent = 25;
        const int SwarmCount = 8;
        const int SwarmAngleVariance = 15;
        // The start circle's radius, as a percent of the clump's smaller half size
        const int SwarmCirclePercent = 50;
        static readonly Fd SwarmStartZ = Fd.New(8);
        const int SwarmZVariance = 2;
        static readonly Fd SwarmZVel = Fd.New(1, 50);
        // How far past the tree's outline swarm apples land
        const int SwarmMinLandGap = 6;
        const int SwarmMaxLandGap = 14;

        public readonly WorldSectionLayer layer;
        public readonly TileClumpInstance clumpInstance;
        readonly IntPoint dropDir;
        readonly bool allDirsClear;
        bool isItemTree;
        bool hasItem;
        bool pickupRolled;

        ShakableTree(WorldSectionLayer layer, TileClumpInstance clumpInstance, IntPoint dropDir, bool allDirsClear)
        {
            this.layer = layer;
            this.clumpInstance = clumpInstance;
            this.dropDir = dropDir;
            this.allDirsClear = allDirsClear;
        }

        // Null if every direction is blocked, so nothing could ever drop out of it. Drops go the first clear direction
        public static ShakableTree? TryCreate(WorldSectionLayer layer, TileClumpInstance clumpInstance)
        {
            IntPoint? firstClearDir = null;
            bool allDirsClear = true;
            foreach (IntPoint dir in DropDirs)
            {
                if (IsDropBlocked(layer, GetDropStart(clumpInstance, dir), dir)) allDirsClear = false;
                else firstClearDir ??= dir;
            }
            return firstClearDir is IntPoint dropDir ? new ShakableTree(layer, clumpInstance, dropDir, allDirsClear) : null;
        }

        public void MakeItemTree()
        {
            isItemTree = true;
            hasItem = true;
        }

        public bool HasItem() => hasItem;
        public bool IsItemTree() => isItemTree;
        // Whether a roll or dash could still shake a pickup out of it. Every bot reads this, so once anyone bonks a tree, no bot goes for it again
        public bool CanDropPickup() => !isItemTree && !pickupRolled;

        // A bit inside the tree from where the item appears when it drops, raised by its start height
        public FdPoint GetSparklePos()
        {
            IntPoint start = GetDropStart(clumpInstance, dropDir);
            int inset = DropStartOffset + SparkleInset;
            return new FdPoint(start.x - (dropDir.x * inset), start.y - (dropDir.y * inset) - DropStartZ - SparkleRaise);
        }

        public void Shake(Character character, bool allowItem)
        {
            WorldSection section = layer.section;
            IntPoint start = GetDropStart(clumpInstance, dropDir);
            FdPoint startPos = start.ToFdPoint();
            FdPoint vel = dropDir.ToFdPoint() * DropSpeed;

            // Item trees never drop pickups, even once their item is gone
            if (isItemTree)
            {
                if (!hasItem || !allowItem) return;
                hasItem = false;
                section.itemTrees.Remove(this);
                InventoryItem item = section.world.itemRarityChart.CreateChestItem(character, rareOrHigher: false);
                new FieldItem(section, startPos, item, vel, launchUp: true, DropStartZ);
                character.PlaySound("secret");
                return;
            }

            if (pickupRolled) return;
            pickupRolled = true;
            NetcodeSafeRng rng = section.world.match.netcodeSafeRng;
            PickupType? pickupType = section.world.pickupRarityChart.GetRandomPickupType(rng, clumpInstance.tileClump);
            if (pickupType == null) return;

            bool isApple = pickupType == PickupType.heart && !clumpInstance.tileClump.noApple;
            bool canSwarm = isApple || pickupType == PickupType.bee;
            if (canSwarm && allDirsClear && rng.RandomRange(0, 99) < SwarmPercent)
            {
                DropSwarm(section, pickupType.Value, rng);
                return;
            }
            DropPickup(section, pickupType.Value, isApple, startPos, dropDir.ToFdPoint(), vel, DropStartZ);
        }

        // Each one starts on a circle inside the tree and heads straight out from its center. Bees just fly that way. Apples also
        // arc up and down (z) on the way, landing a little past the tree's outline. Some variance in angle, distance and height
        // keeps it from looking too even. They start inside the tree's solid tiles, so they're allowed to move out of walls until first clear
        void DropSwarm(WorldSection section, PickupType pickupType, NetcodeSafeRng rng)
        {
            FdPoint center = clumpInstance.GetCenterPos();
            Fd halfW = Fd.New(clumpInstance.GetPixelWidth()) / 2;
            Fd halfH = Fd.New(clumpInstance.GetPixelHeight()) / 2;
            Fd radius = Fd.Min(halfW, halfH) * SwarmCirclePercent / 100;
            int angleOffset = rng.RandomRange(0, 359);
            for (int n = 0; n < SwarmCount; n++)
            {
                Fd angle = angleOffset + (n * 360 / SwarmCount) + rng.RandomRange(-SwarmAngleVariance, SwarmAngleVariance);
                FdPoint dir = new FdPoint(NetcodeSafeMath.CosD(angle), NetcodeSafeMath.SinD(angle));
                FdPoint pos = center + (dir * radius);

                if (pickupType == PickupType.bee)
                {
                    Actor bee = section.CreatePickup(pickupType, pos, true, dir);
                    AllowEscapingWalls(bee);
                    continue;
                }

                Collectable apple = Collectables.CreateApple(section, pos, true);
                AllowEscapingWalls(apple);
                apple.zComponent.z += SwarmStartZ + rng.RandomRange(-SwarmZVariance, SwarmZVariance);
                apple.zComponent.zVel = SwarmZVel;
                Fd travel = GetEdgeDistance(dir, halfW, halfH) - radius + rng.RandomRange(SwarmMinLandGap, SwarmMaxLandGap);
                apple.AddComponent(new VelComponent(apple, dir * travel / GetAirFrames(apple.zComponent.z, apple.zComponent.zVel)));
            }
        }

        static void AllowEscapingWalls(Actor actor)
        {
            if (actor.GetComponent<ColliderComponent>() is not ColliderComponent cc) return;
            cc.ChangeMoveStrategy(new NormalMoveStrategy(cc) { allowEscapingWall = true, wallEscapeScale = 1, stopEscapingOnceClear = true });
        }

        // How far from the center the clump's outline is in dir
        static Fd GetEdgeDistance(FdPoint dir, Fd halfW, Fd halfH)
        {
            Fd dx = dir.x < 0 ? -dir.x : dir.x;
            Fd dy = dir.y < 0 ? -dir.y : dir.y;
            Fd minComponent = Fd.New(0, 1);
            if (dx < minComponent) return halfH;
            if (dy < minComponent) return halfW;
            return Fd.Min(halfW / dx, halfH / dy);
        }

        // Frames until a launched pickup lands, so its horizontal speed can be picked from how far it should go
        static int GetAirFrames(Fd z, Fd zVel)
        {
            int frames = 0;
            while (z > 0 && frames < 600)
            {
                zVel += ZComponent.Gravity;
                z += zVel;
                frames++;
            }
            return Math.Max(frames, 1);
        }

        static void DropPickup(WorldSection section, PickupType pickupType, bool isApple, FdPoint pos, FdPoint dir, FdPoint vel, Fd startZ)
        {
            Actor pickup = isApple ? Collectables.CreateApple(section, pos, true) : section.CreatePickup(pickupType, pos, true, dir);
            if (pickup is Collectable collectable)
            {
                collectable.zComponent.z += startZ;
                collectable.AddComponent(new VelComponent(collectable, vel));
            }
        }

        // Just outside the clump's edge, at the lower part of the tree for sideways drops
        static IntPoint GetDropStart(TileClumpInstance clump, IntPoint dir)
        {
            int x1 = clump.j1 * 8;
            int x2 = (clump.j2 + 1) * 8;
            int y1 = clump.i1 * 8;
            int y2 = (clump.i2 + 1) * 8;
            int centerX = (x1 + x2) / 2;
            if (dir.x > 0) return new IntPoint(x2 + DropStartOffset, y2 - 8);
            if (dir.x < 0) return new IntPoint(x1 - DropStartOffset, y2 - 8);
            if (dir.y > 0) return new IntPoint(centerX, y2 + DropStartOffset);
            return new IntPoint(centerX, y1 - DropStartOffset);
        }

        // Any solid or off map tile along the drop's path, DropCheckTiles out from the clump's edge
        static bool IsDropBlocked(WorldSectionLayer layer, IntPoint start, IntPoint dir)
        {
            IntPoint back = new IntPoint(start.x - (dir.x * DropStartOffset), start.y - (dir.y * DropStartOffset));
            IntPoint end = new IntPoint(back.x + (dir.x * DropCheckTiles * 8), back.y + (dir.y * DropCheckTiles * 8));
            int x1 = Math.Min(back.x, end.x) - (dir.x == 0 ? DropCheckHalfWidth : 0);
            int x2 = Math.Max(back.x, end.x) + (dir.x == 0 ? DropCheckHalfWidth : 0);
            int y1 = Math.Min(back.y, end.y) - (dir.y == 0 ? DropCheckHalfWidth : 0);
            int y2 = Math.Max(back.y, end.y) + (dir.y == 0 ? DropCheckHalfWidth : 0);
            if (x1 < 0 || y1 < 0) return true;

            for (int i = y1 / 8; i <= (y2 - 1) / 8; i++)
            {
                for (int j = x1 / 8; j <= (x2 - 1) / 8; j++)
                {
                    TileInstance? tile = layer.GetTileInstance(i, j);
                    if (tile == null || tile.Value.hitboxMode != TileHitboxMode.None) return true;
                }
            }
            return false;
        }
    }
}
