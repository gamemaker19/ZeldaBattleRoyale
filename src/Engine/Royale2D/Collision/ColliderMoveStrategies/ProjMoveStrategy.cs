using Shared;

namespace Royale2D
{
    // Despite the name this is not actually just for projectiles but anything with projectile-like movement (field items, pickups, etc)
    // This can include things with gravity (thrown bombs, liftables, etc) and things without gravity (arrows, boomerangs, etc)
    // and handles common behavior like flying off ledges without colliding into tiles thereafter, bouncing off walls, etc.
    public class ProjMoveStrategy : ColliderMoveStrategy
    {
        // A special flag that should only be set to true on demand when you want to signify this collider to stop registering any tile collisions
        // until it ends up in a position where it's not colliding with any tiles
        bool hitWallLastFrame;
        int hitDist;
        bool bouncedWall;
        int? offLedgeLine;
        bool offLedgeLineIsRow;
        int offLedgeLineSign;
        // Still over the drop of a ledge it flew off. Bouncing off a cliff's base and back down its slopes doesn't count
        public bool isOverLedgeDrop;
        readonly NoAllocList<TileCollision> mainTileCollisions = new(8);

        // If this is true, then the projectile going off a ledge in its direction puts it above everything (tiles and actors), keeping its height while the ground changes under it.
        // Slopes act like ramps: each run of rows/columns its leading edge enters with slopes facing the move direction raises its height above
        // ground by 1 (ground drops away), otherwise passing a run facing against it lowers it by 1 (ground rises). Back at 0 it's at ground height,
        // so it regrounds: collides normally again, except with the tiles at or behind the line it regrounded on
        readonly bool flyAboveOffLedges;
        public bool flyingAbove;
        int heightAboveGround;
        bool heightAboveGroundRose;
        // 1 while the leading edge is in consecutive lines of slopes facing the move direction, -1 for ones facing against it, else 0
        int slopeRunDir;
        int? lastLeadLine;
        int lastLeadSign;
        bool lastLeadIsRow;
        // Only ever flies once. After regrounding, ledges are always ignored, and so is every tile at or behind the line it regrounded on
        bool hasFlown;
        int? regroundLine;
        bool regroundLineIsRow;
        int regroundLineSign;
        readonly NoAllocList<Collider> slopeColliders = new(8);
        readonly NoAllocList<GridCoords> slopeGridCoords = new(8);

        public ProjMoveStrategy(ColliderComponent colliderComponent, bool flyAboveOffLedges = false) : base(colliderComponent)
        {
            this.flyAboveOffLedges = flyAboveOffLedges;
        }

        IntRect? GetAnyColliderRect(FdPoint moveAmount)
        {
            using var slopeCollidersContext = slopeColliders.Use();
            List<Collider> slopeCollidersResults = slopeCollidersContext.list;
            colliderComponent.GetAllColliders(slopeCollidersResults);
            foreach (Collider collider in slopeCollidersResults)
            {
                IntShape shape = collider.GetActorWorldShape(actor, moveAmount);
                if (shape.IsRect()) return shape.GetRect();
            }
            return null;
        }

        public override void ApplyMove(FdPoint moveAmount)
        {
            using var moveTileCollisionsContext = moveTileCollisions.Use();
            List<TileCollision> moveTileCollisionsResults = moveTileCollisionsContext.list;
            using var moveActorCollisionsContext = moveActorCollisions.Use();
            List<ActorCollision> moveActorCollisionsResults = moveActorCollisionsContext.list;
            MoveIncremental(moveTileCollisionsResults, moveActorCollisionsResults, moveAmount, false);

            foreach (TileCollision tileCollision in moveTileCollisionsResults)
            {
                actor.OnTileCollision(tileCollision);
            }

            if (moveActorCollisionsResults.Count > 0)
            {
                colliderComponent.SortAndFilterActorCollisions(moveActorCollisionsResults);
                foreach (ActorCollision actorCollision in moveActorCollisionsResults)
                {
                    actor.OnActorCollision(actorCollision);
                }
            }
        }

        public void CheckHitWallLastFrame()
        {
            using var mainTileCollisionsContext = mainTileCollisions.Use();
            List<TileCollision> mainTileCollisionsResults = mainTileCollisionsContext.list;
            colliderComponent.GetMainTileCollisions(mainTileCollisionsResults, FdPoint.Zero);
            hitWallLastFrame = false;
            for (int i = 0; i < mainTileCollisionsResults.Count; i++)
            {
                if (!mainTileCollisionsResults[i].other.tileInstance.IsLedge())
                {
                    hitWallLastFrame = true;
                    return;
                }
            }
        }

        public override void GetIncrementalTileCollisions(List<TileCollision> output, FdPoint moveAmount)
        {
            output.Clear();
            if (flyingAbove)
            {
                if (!UpdateHeightAboveGround(moveAmount)) return;
                StopFlyingAbove();
            }

            colliderComponent.GetMainTileCollisions(output, moveAmount);
            int? ledgeLine = RemoveNonBlockingTiles(output, moveAmount, out bool touchesLedge, out bool touchesPastLedge);
            bool goingOffLedge = ledgeLine != null;
            bool isRowMove = moveAmount.y.abs >= moveAmount.x.abs;
            int moveSign = isRowMove ? moveAmount.y.sign : moveAmount.x.sign;
            VelComponent? velComponent = actor.GetComponent<VelComponent>();
            ZComponent? zComponent = actor.GetComponent<ZComponent>();
            // Grounded actors (i.e. landed field items soft pushed into a ledge's base) stay on their layer
            bool isGrounded = zComponent != null && zComponent.HasLanded();
            if (touchesLedge && !isGrounded) actor.renderOneLayerUp = true;

            if (flyAboveOffLedges)
            {
                if (goingOffLedge && !hasFlown)
                {
                    StartFlyingAbove(moveAmount, ledgeLine!.Value, isRowMove, moveSign);
                    output.Clear();
                    return;
                }
                goingOffLedge = false;
            }

            if (goingOffLedge && offLedgeLine == null)
            {
                offLedgeLine = ledgeLine;
                offLedgeLineIsRow = isRowMove;
                offLedgeLineSign = moveSign;
                isOverLedgeDrop = !bouncedWall;
            }
            else if (offLedgeLine != null && !goingOffLedge && !touchesPastLedge)
            {
                offLedgeLine = null;
                isOverLedgeDrop = false;
            }

            // Bouncing off walls behavior for things with both z- and vel-components
            if (!hitWallLastFrame && !bouncedWall && output.Count > 0 && velComponent != null && velComponent.vel.IsNonZero() && zComponent != null && zComponent.useGravity)
            {
                hitDist++;  // This will be incremented once per pixel of movement
                int hitDistBeforeBounce = 6;
                if (velComponent.vel.x != 0 && velComponent.vel.y == 0) hitDistBeforeBounce = 8;
                if (velComponent.vel.x == 0 && velComponent.vel.y > 0) hitDistBeforeBounce = 2;
                if (velComponent.vel.x == 0 && velComponent.vel.y < 0) hitDistBeforeBounce = 16;

                // Bounce now if a wall thinner than the allowed sink in (i.e. one tile wide) would be cleared before the bounce kicks in
                if (hitDist > hitDistBeforeBounce || !HitsWall(moveAmount * (hitDistBeforeBounce - hitDist + 2), moveAmount))
                {
                    hitWallLastFrame = true;
                    BounceBack();
                    // We immediately return results here because we need to return to the callers of this function that we in fact hit something to get it to stop this very frame.
                    // Otherwise the position would increment an extra frame resulting in some inaccuracy in the "hitDistBeforeBounce" system above
                    return;
                }
                else
                {
                    output.Clear();
                    return;
                }
            }

            // For as long as hitWallLastFrame=true, collisions are ignored UNTIL we are no longer colliding with any tile, this enforces that UNTIL
            if (output.Count == 0) hitWallLastFrame = false;

            // And this ignores any collisions if hitWallLastFrame is still true
            if (hitWallLastFrame) output.Clear();
        }

        // Which touched tiles block (and bounce) it:
        // - Ledges and slopes facing the move direction never block
        // - Going off a ledge, tiles at or past its line (the drop it falls past) don't block until it's clear of them. Tiles before
        //   the line still do, i.e. a one-tile wall in front of a ledge
        // - After regrounding from flying above, tiles at or behind the reground line don't block
        // Returns the line of a ledge facing the move direction, if touched
        int? RemoveNonBlockingTiles(List<TileCollision> collisions, FdPoint moveDir, out bool touchesLedge, out bool touchesPastLedge)
        {
            touchesLedge = false;
            touchesPastLedge = false;
            bool isRowMove = moveDir.y.abs >= moveDir.x.abs;
            int moveSign = isRowMove ? moveDir.y.sign : moveDir.x.sign;
            int? ledgeLine = null;
            for (int i = collisions.Count - 1; i >= 0; i--)
            {
                TileInstance tileInstance = collisions[i].other.tileInstance;
                bool isSlopeLedge = !tileInstance.IsLedge() && tileInstance.tileData.SlopeMatchesMoveDir(moveDir);
                if (!tileInstance.IsLedge() && !isSlopeLedge) continue;

                touchesLedge = true;
                if (isSlopeLedge || tileInstance.tileData.LedgeMatchesMoveDir(moveDir))
                {
                    // Furthest back matching ledge line, so every slope line past the ledge gets counted. A slope ledge counts its own line too
                    int line = isRowMove ? tileInstance.i : tileInstance.j;
                    if (isSlopeLedge) line -= moveSign;
                    if (ledgeLine == null || (line - ledgeLine.Value) * moveSign < 0) ledgeLine = line;
                }
                collisions.RemoveAt(i);
            }

            int? pastLine = offLedgeLine ?? (flyAboveOffLedges ? null : ledgeLine);
            bool pastLineIsRow = offLedgeLine != null ? offLedgeLineIsRow : isRowMove;
            int pastLineSign = offLedgeLine != null ? offLedgeLineSign : moveSign;
            for (int i = collisions.Count - 1; i >= 0; i--)
            {
                TileInstance tileInstance = collisions[i].other.tileInstance;
                if (pastLine != null && ((pastLineIsRow ? tileInstance.i : tileInstance.j) - pastLine.Value) * pastLineSign >= 0)
                {
                    touchesPastLedge = true;
                    collisions.RemoveAt(i);
                }
                else if (regroundLine != null && ((regroundLineIsRow ? tileInstance.i : tileInstance.j) - regroundLine.Value) * regroundLineSign <= 0)
                {
                    collisions.RemoveAt(i);
                }
            }
            return ledgeLine;
        }

        bool HitsWall(FdPoint offset, FdPoint moveDir, bool onlyAhead = false)
        {
            using var mainTileCollisionsContext = mainTileCollisions.Use();
            List<TileCollision> mainTileCollisionsResults = mainTileCollisionsContext.list;
            colliderComponent.GetMainTileCollisions(mainTileCollisionsResults, offset);
            RemoveNonBlockingTiles(mainTileCollisionsResults, moveDir, out _, out _);
            foreach (TileCollision tileCollision in mainTileCollisionsResults)
            {
                if (!onlyAhead || IsAhead(tileCollision.other.tileInstance, moveDir)) return true;
            }
            return false;
        }

        // Whether the tile's center is past the actor's position in moveDir
        bool IsAhead(TileInstance tileInstance, FdPoint moveDir)
        {
            Fd dx = (tileInstance.j * 8) + 4 - actor.pos.x;
            Fd dy = (tileInstance.i * 8) + 4 - actor.pos.y;
            return (dx * moveDir.x) + (dy * moveDir.y) > 0;
        }

        // Any wall ahead of the actor's position, between the collider and the spot height pixels below it, for something about to move
        // in moveDir. Walls behind it (i.e. one the thrower's back is to) don't count
        public bool HitsWallBelow(Fd height, FdPoint moveDir)
        {
            for (int y = 0; y <= height.intVal; y++)
            {
                if (HitsWall(new FdPoint(0, y), moveDir, true)) return true;
            }
            return false;
        }

        void StartFlyingAbove(FdPoint moveAmount, int ledgeLine, bool isRow, int sign)
        {
            flyingAbove = true;
            hasFlown = true;
            colliderComponent.flyingAbove = true;
            heightAboveGround = 0;
            heightAboveGroundRose = false;
            slopeRunDir = 0;
            // Track lines from the ledge itself, not the leading edge, which may already be past slope lines (i.e. fired right at the edge)
            lastLeadLine = ledgeLine;
            lastLeadIsRow = isRow;
            lastLeadSign = sign;
            UpdateHeightAboveGround(moveAmount);
        }

        void StopFlyingAbove()
        {
            flyingAbove = false;
            colliderComponent.flyingAbove = false;
            regroundLine = lastLeadLine;
            regroundLineIsRow = lastLeadIsRow;
            regroundLineSign = lastLeadSign;
        }

        // Row (or column) index of the leading edge along the move axis
        static int GetLeadLine(IntRect rect, bool isRow, int sign)
        {
            int edge = isRow ? (sign > 0 ? rect.y2 - 1 : rect.y1) : (sign > 0 ? rect.x2 - 1 : rect.x1);
            return edge >= 0 ? edge / 8 : ((edge + 1) / 8) - 1;
        }

        // Returns true when the height above ground comes back down to 0. Uses any collider, since hookshots and boomerangs
        // turn their wall colliders off once they reverse
        bool UpdateHeightAboveGround(FdPoint moveAmount)
        {
            using var slopeGridCoordsContext = slopeGridCoords.Use();
            List<GridCoords> slopeGridCoordsResults = slopeGridCoordsContext.list;

            int xSign = moveAmount.x.sign;
            int ySign = moveAmount.y.sign;
            if (xSign == 0 && ySign == 0) return false;

            IntRect? rectOrNull = GetAnyColliderRect(moveAmount);
            if (rectOrNull == null) return false;
            IntRect rect = rectOrNull.Value;

            bool isRow = moveAmount.y.abs >= moveAmount.x.abs;
            int sign = isRow ? ySign : xSign;
            int line = GetLeadLine(rect, isRow, sign);

            // First step, or the direction changed (i.e. a hookshot/boomerang reversing): restart line tracking from here
            if (lastLeadLine == null || isRow != lastLeadIsRow || sign != lastLeadSign)
            {
                lastLeadLine = line;
                lastLeadIsRow = isRow;
                lastLeadSign = sign;
                slopeRunDir = 0;
                return false;
            }
            WorldSectionLayer layer = actor.baseLayer;
            Helpers.GetOverlappingGridCoords(slopeGridCoordsResults, layer.tileGrid, rect, 8);

            // Every line from the last counted one up to the leading edge's, in case more than one was passed
            while ((line - lastLeadLine.Value) * sign > 0)
            {
                int nextLine = lastLeadLine.Value + sign;
                lastLeadLine = nextLine;

                bool hasSameDirSlope = false;
                bool hasOppositeDirSlope = false;
                foreach (GridCoords gridCoords in slopeGridCoordsResults)
                {
                    if ((isRow ? gridCoords.i : gridCoords.j) != nextLine) continue;
                    IntRect tileRect = new IntRect(gridCoords.j * 8, gridCoords.i * 8, (gridCoords.j + 1) * 8, (gridCoords.i + 1) * 8);
                    if (MySpatial.GetIntersectArea(rect, tileRect) <= 0) continue;

                    IntPoint slopeDir = layer.tileGrid[gridCoords.i, gridCoords.j].slopeDir;
                    int dot = (slopeDir.x * xSign) + (slopeDir.y * ySign);
                    if (dot > 0) hasSameDirSlope = true;
                    else if (dot < 0) hasOppositeDirSlope = true;
                }

                int lineSlopeDir = hasSameDirSlope ? 1 : hasOppositeDirSlope ? -1 : 0;
                if (lineSlopeDir == slopeRunDir) continue;

                // A cliff face is one height step however many lines it's drawn with (i.e. 4 for south facing, 1 for north facing),
                // so a run of slope lines counts once. Ground rising only lowers it once the face is passed, so it regrounds on top
                if (slopeRunDir == -1)
                {
                    heightAboveGround--;
                    if (heightAboveGroundRose && heightAboveGround <= 0)
                    {
                        lastLeadLine = nextLine - sign;
                        return true;
                    }
                }
                if (lineSlopeDir == 1)
                {
                    heightAboveGround++;
                    heightAboveGroundRose = true;
                }
                slopeRunDir = lineSlopeDir;
            }

            return false;
        }

        public virtual void BounceBack()
        {
            if (bouncedWall) return;
            bouncedWall = true;
            if (actor.GetComponent<VelComponent>() is VelComponent velComponent)
            {
                velComponent.vel *= Fd.New(0, -50);
            }
        }
    }
}
