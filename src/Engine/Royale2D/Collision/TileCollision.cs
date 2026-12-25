using Shared;

namespace Royale2D
{
    public struct TileCollision
    {
        const int OverlapNudgeThreshold = 7;

        public ActorColliderInstance mine;
        public TileColliderInstance other;
        public long sqeuDistance;

        public bool didNudge;

        public TileCollision(ActorColliderInstance mine, TileColliderInstance other)
        {
            this.mine = mine;
            this.other = other;

            sqeuDistance = mine.collider.shape.SqeuDistanceTo(other.collider.shape);
        }

        public bool HitIrtAgainstLeg(TileHitboxMode hitboxMode, FdPoint originalMoveAmount)
        {
            if (hitboxMode == TileHitboxMode.DiagTopLeft)
            {
                return originalMoveAmount.x.sign > 0 || originalMoveAmount.y.sign > 0;
            }
            else if (hitboxMode == TileHitboxMode.DiagTopRight)
            {
                return originalMoveAmount.x.sign < 0 || originalMoveAmount.y.sign > 0;
            }
            else if (hitboxMode == TileHitboxMode.DiagBotLeft)
            {
                return originalMoveAmount.x.sign > 0 || originalMoveAmount.y.sign < 0;
            }
            else if (hitboxMode == TileHitboxMode.DiagBotRight)
            {
                return originalMoveAmount.x.sign < 0 || originalMoveAmount.y.sign < 0;
            }
            else
            {
                return false;
            }
        }

        public NudgeData GetNudgeData(FdPoint originalMoveAmount)
        {
            IntPoint nudgeDir = IntPoint.Zero;
            bool splitXY = false;
            int nudgePriority = 0;
            bool useDiagSpeed = false;
            bool isDiagOnRect = false;
            bool isLedge = false;
            bool useSpeedOfOne = false;

            TileInstance tileInstance = other.tileInstance;
            if (Debug.main != null)
            {
                Debug.main.hitTileCoords = new GridCoords(tileInstance.i, tileInstance.j);
            }
            if (tileInstance.IsLedge()) isLedge = true;

            IntShape myShape = mine.GetWorldShape();
            IntShape otherShape = other.GetWorldShape();

            bool irtAsRect = false;
            // An IRT is just a rect unless we're hitting its hypotenuse, so leg and vertex contacts reuse the rect nudge logic
            if (tileInstance.tileData.IsDiagonalHitbox() && !otherShape.IsRect())
            {
                IntIrt irt = otherShape.GetIrt();
                if (HitIrtAgainstLeg(tileInstance.hitboxMode, originalMoveAmount) || !HitsHypotenuse(myShape, irt))
                {
                    otherShape = GetIrtAsRect(irt, originalMoveAmount);
                    irtAsRect = true;
                }
            }

            if (tileInstance.hitboxMode == TileHitboxMode.FullTile || irtAsRect)
            {
                // Diagonal collision on a rect tile will set splitXY to still move in the direction that works, i.e. if moving down right and hit a tile on the right, move down still
                if (originalMoveAmount.x != 0 && originalMoveAmount.y != 0)
                {
                    nudgeDir = new IntPoint(originalMoveAmount.x.sign, originalMoveAmount.y.sign);
                    splitXY = true;
                    isDiagOnRect = true;
                }
                // Close to tile edge when running into it: nudge player left/right/up/down for a smoother experience
                else
                {
                    int overlapX = myShape.GetOverlapX(otherShape);
                    int overlapY = myShape.GetOverlapY(otherShape);
                    if (overlapX >= 0)
                    {
                        if (overlapX <= OverlapNudgeThreshold && originalMoveAmount.x == 0)
                        {
                            if (myShape.Center().x < otherShape.Center().x && tileInstance.CanNudgeLeft(originalMoveAmount.y.sign))
                            {
                                nudgeDir.x = -1;
                                nudgePriority = 1;
                                useSpeedOfOne = true;
                            }
                            else if (myShape.Center().x > otherShape.Center().x && tileInstance.CanNudgeRight(originalMoveAmount.y.sign))
                            {
                                nudgeDir.x = 1;
                                nudgePriority = 1;
                                useSpeedOfOne = true;
                            }
                        }
                    }
                    if (overlapY >= 0)
                    {
                        if (overlapY <= OverlapNudgeThreshold && originalMoveAmount.y == 0)
                        {
                            if (myShape.Center().y < otherShape.Center().y && tileInstance.CanNudgeUp(originalMoveAmount.x.sign))
                            {
                                nudgeDir.y = -1;
                                nudgePriority = 1;
                                useSpeedOfOne = true;
                            }
                            else if (myShape.Center().y > otherShape.Center().y && tileInstance.CanNudgeDown(originalMoveAmount.x.sign))
                            {
                                nudgeDir.y = 1;
                                nudgePriority = 1;
                                useSpeedOfOne = true;
                            }
                        }
                    }
                }
            }
            else if (tileInstance.hitboxMode == TileHitboxMode.DiagTopLeft)
            {
                if (!(originalMoveAmount.x.sign == -1 && originalMoveAmount.y.sign == -1))
                {
                    if (originalMoveAmount.x.sign == -1)
                    {
                        nudgeDir = new IntPoint(-1, 1);
                        splitXY = originalMoveAmount.y.sign != 0;
                        useDiagSpeed = true;
                    }
                    else if (originalMoveAmount.y.sign == -1)
                    {
                        nudgeDir = new IntPoint(1, -1);
                        splitXY = originalMoveAmount.x.sign != 0;
                        useDiagSpeed = true;
                    }
                }
            }
            else if (tileInstance.hitboxMode == TileHitboxMode.DiagTopRight)
            {
                if (!(originalMoveAmount.x.sign == 1 && originalMoveAmount.y.sign == -1))
                {
                    if (originalMoveAmount.x.sign == 1)
                    {
                        nudgeDir = new IntPoint(1, 1);
                        splitXY = originalMoveAmount.y.sign != 0;
                        useDiagSpeed = true;
                    }
                    else if (originalMoveAmount.y.sign == -1)
                    {
                        nudgeDir = new IntPoint(-1, -1);
                        splitXY = originalMoveAmount.x.sign != 0;
                        useDiagSpeed = true;
                    }
                }
            }
            else if (tileInstance.hitboxMode == TileHitboxMode.DiagBotLeft)
            {
                if (!(originalMoveAmount.x.sign == -1 && originalMoveAmount.y.sign == 1))
                {
                    if (originalMoveAmount.x.sign == -1)
                    {
                        nudgeDir = new IntPoint(-1, -1);
                        splitXY = originalMoveAmount.y.sign != 0;
                        useDiagSpeed = true;
                    }
                    else if (originalMoveAmount.y.sign == 1)
                    {
                        nudgeDir = new IntPoint(1, 1);
                        splitXY = originalMoveAmount.x.sign != 0;
                        useDiagSpeed = true;
                    }
                }
            }
            else if (tileInstance.hitboxMode == TileHitboxMode.DiagBotRight)
            {
                if (!(originalMoveAmount.x.sign == 1 && originalMoveAmount.y.sign == 1))
                {
                    if (originalMoveAmount.x.sign == 1)
                    {
                        nudgeDir = new IntPoint(1, -1);
                        splitXY = originalMoveAmount.y.sign != 0;
                        useDiagSpeed = true;
                    }
                    else if (originalMoveAmount.y.sign == 1)
                    {
                        nudgeDir = new IntPoint(-1, 1);
                        splitXY = originalMoveAmount.x.sign != 0;
                        useDiagSpeed = true;
                    }
                }
            }

            return new NudgeData(nudgeDir, splitXY, nudgePriority, useDiagSpeed, isDiagOnRect, isLedge, useSpeedOfOne);
        }

        // Legs extend from the right angle point in these directions
        static int GetIrtLegDirX(IntIrt irt) => irt.dir == IrtDir.TopLeft || irt.dir == IrtDir.BottomLeft ? 1 : -1;
        static int GetIrtLegDirY(IntIrt irt) => irt.dir == IrtDir.TopLeft || irt.dir == IrtDir.TopRight ? 1 : -1;

        // True if my corner facing the hypotenuse lies within the IRT's span on both axes. Otherwise I'm straddling a leg or pointed vertex, a flat contact
        static bool HitsHypotenuse(IntShape myShape, IntIrt irt)
        {
            IntPoint rightAnglePoint = irt.rightAnglePoint;
            bool withinX = GetIrtLegDirX(irt) == 1 ? myShape.MinX() >= rightAnglePoint.x : myShape.MaxX() <= rightAnglePoint.x;
            bool withinY = GetIrtLegDirY(irt) == 1 ? myShape.MinY() >= rightAnglePoint.y : myShape.MaxY() <= rightAnglePoint.y;
            return withinX && withinY;
        }

        // Moving straight at a pointed vertex from the hypotenuse side, only the point needs clearing (past it the slope takes over),
        // so collapse that axis of the bounding rect onto the point
        static IntRect GetIrtAsRect(IntIrt irt, FdPoint originalMoveAmount)
        {
            IntRect rect = irt.GetBoundingRect();
            if (originalMoveAmount.x == 0 && originalMoveAmount.y.sign == -GetIrtLegDirY(irt))
            {
                rect.x1 = irt.rightAnglePoint.x;
                rect.x2 = irt.rightAnglePoint.x;
            }
            else if (originalMoveAmount.y == 0 && originalMoveAmount.x.sign == -GetIrtLegDirX(irt))
            {
                rect.y1 = irt.rightAnglePoint.y;
                rect.y2 = irt.rightAnglePoint.y;
            }
            return rect;
        }
    }
}
