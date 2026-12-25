using Shared;

namespace Royale2D
{
    public abstract class ColliderMoveStrategy
    {
        public ColliderComponent colliderComponent;
        // Fraction of each step taken while already stuck in tiles, when escaping is allowed. At 1 or more it moves through them at full speed
        public Fd wallEscapeScale = Fd.New(0, 10);

        public Actor actor => colliderComponent.actor;
        protected readonly NoAllocList<TileCollision> moveTileCollisions = new(8);
        protected readonly NoAllocList<ActorCollision> moveActorCollisions = new(8);
        protected readonly NoAllocList<TileCollision> scratchTileCollisions = new(8);
        protected readonly NoAllocList<ActorCollision> scratchActorCollisions = new(8);
        readonly NoAllocList<TileCollision> beforeMoveTileCollisions = new(8);
        readonly NoAllocList<ActorCollision> beforeMoveActorCollisions = new(8);
        readonly NoAllocList<ActorCollision> currentActorCollisions = new(8);
        readonly NoAllocList<FdPoint> positiveIncMoveAmounts = new(8);
        readonly NoAllocList<Collider> wallColliders = new(8);

        public ColliderMoveStrategy(ColliderComponent colliderComponent)
        {
            this.colliderComponent = colliderComponent;
        }

        public virtual void ApplyMove(FdPoint moveAmount)
        {
        }

        // Shared "soft collision" push used to slowly spread apart actors (characters, field items) that are
        // resting on top of each other instead of hard-blocking or leaving them permanently stacked.
        protected static FdPoint GetSoftCollisionPushAmount(FdPoint myPos, FdPoint otherPos)
        {
            Fd dist = otherPos.DistanceTo(myPos);
            Fd modifier = Fd.Clamp(1 - (dist / 16), 0, 1);
            return otherPos.DirTo(myPos).Normalized() * Fd.New(0, 50) * modifier;
        }

        public virtual void GetIncrementalTileCollisions(List<TileCollision> output, FdPoint moveAmount)
        {
            using var wallCollidersContext = wallColliders.Use();
            List<Collider> wallCollidersResults = wallCollidersContext.list;
            output.Clear();
            colliderComponent.GetWallColliders(wallCollidersResults);
            colliderComponent.GetTileCollisions(output, moveAmount, wallCollidersResults);
        }

        // COLLISION double check negative x/y values actually work
        // Moves the actor one pixel at a time, preventing "teleportation past collisions" issues, and allowing us to detect order of hits (like shields first)
        public void MoveIncremental(List<TileCollision> output, List<ActorCollision> outputActorCollisions, FdPoint moveAmount, bool allowEscapingWall)
        {
            using var beforeMoveTileCollisionsContext = beforeMoveTileCollisions.Use();
            List<TileCollision> beforeMoveTileCollisionsResults = beforeMoveTileCollisionsContext.list;
            using var beforeMoveActorCollisionsContext = beforeMoveActorCollisions.Use();
            List<ActorCollision> beforeMoveActorCollisionsResults = beforeMoveActorCollisionsContext.list;
            output.Clear();
            outputActorCollisions.Clear();
            if (moveAmount == FdPoint.Zero)
            {
                colliderComponent.GetAllActorCollisions(outputActorCollisions, FdPoint.Zero);
                return;
            }

            if (allowEscapingWall)
            {
                GetIncrementalTileCollisions(beforeMoveTileCollisionsResults, FdPoint.Zero);
                if (beforeMoveTileCollisionsResults.Count > 0)
                {
                    OnBeforeMoveTileCollisions(beforeMoveTileCollisionsResults);
                }
                else
                {
                    OnBeforeMoveTileCollisionsCleared();
                }
                colliderComponent.GetAllActorCollisions(beforeMoveActorCollisionsResults, FdPoint.Zero);
            }

            int xSign = moveAmount.x.sign;
            int ySign = moveAmount.y.sign;
            Fd x = moveAmount.x.abs;
            Fd y = moveAmount.y.abs;

            if (x <= 1 && y <= 1)
            {
                MoveIncrementalStep(output, outputActorCollisions, new FdPoint(x * xSign, y * ySign), allowEscapingWall, beforeMoveTileCollisionsResults, beforeMoveActorCollisionsResults);
                return;
            }

            // Determine the ratio and max component
            Fd ratio = Fd.Min(x, y) / Fd.Max(x, y);
            bool xIsLarger = x > y;

            // The size of the steps to take
            Fd stepSizeX = xIsLarger ? 1 : ratio;
            Fd stepSizeY = xIsLarger ? ratio : 1;

            int infinteLoopGuard = 0;
            while (x > 0 || y > 0)
            {
                Fd nextStepX = Fd.Min(stepSizeX, x);
                Fd nextStepY = Fd.Min(stepSizeY, y);

                if (x > 0 && nextStepX <= 0) nextStepX = Fd.New(0, 1);
                if (y > 0 && nextStepY <= 0) nextStepY = Fd.New(0, 1);

                if (!MoveIncrementalStep(output, outputActorCollisions, new FdPoint(nextStepX * xSign, nextStepY * ySign), allowEscapingWall, beforeMoveTileCollisionsResults, beforeMoveActorCollisionsResults))
                {
                    break;
                }

                x -= nextStepX;
                y -= nextStepY;

                infinteLoopGuard++; if (infinteLoopGuard > 10000) throw new Exception("MoveIncremental: infinite loop");
            }
        }

        bool MoveIncrementalStep(List<TileCollision> output, List<ActorCollision> outputActorCollisions, FdPoint incMoveAmount, bool allowEscapingWall, List<TileCollision> beforeMoveTileResults, List<ActorCollision> beforeMoveActorResults)
        {
            using var currentActorCollisionsContext = currentActorCollisions.Use();
            List<ActorCollision> currentActorCollisionsResults = currentActorCollisionsContext.list;
            GetIncrementalTileCollisions(output, incMoveAmount);
            if (output.Count > 0)
            {
                // If already stuck in tiles (colliding with em before) move slowly so player can get out of them
                if (allowEscapingWall && beforeMoveTileResults.Count > 0)
                {
                    actor.pos += GetWallEscapeStep(incMoveAmount);
                    return wallEscapeScale >= 1;
                }
                return false;
            }

            // IMPORTANT: the order of actorCollisions returned is important, the first hits come first, this tells OnCollision event system to do the first one first
            // so that if say an arrow hits two players, it only hits the closer one it hits first, destroys itself, and doesn't hit two players at once
            colliderComponent.GetAllActorCollisions(currentActorCollisionsResults, incMoveAmount);
            for (int i = 0; i < currentActorCollisionsResults.Count; i++)
            {
                ActorCollision currentActorCollision = currentActorCollisionsResults[i];
                if (!ActorCollisionsContainEqualTo(outputActorCollisions, currentActorCollision))
                {
                    outputActorCollisions.Add(currentActorCollision);
                }
            }

            // Allow actor to move if already colliding with it in the first place (like if inside somaria block)
            if (HasBlockingActorCollision(outputActorCollisions, allowEscapingWall, beforeMoveActorResults))
            {
                return false;
            }

            actor.pos += incMoveAmount;
            return true;
        }

        // At least the smallest step on each axis being moved, or slow movers (i.e. a swimmer whose momentum was just stopped by the wall)
        // round down to no step at all and stay stuck in the tile for good
        FdPoint GetWallEscapeStep(FdPoint incMoveAmount)
        {
            FdPoint step = incMoveAmount * wallEscapeScale;
            if (step.x == 0 && incMoveAmount.x != 0) step.x = Fd.New(0, 1) * incMoveAmount.x.sign;
            if (step.y == 0 && incMoveAmount.y != 0) step.y = Fd.New(0, 1) * incMoveAmount.y.sign;
            return step;
        }

        protected virtual void OnBeforeMoveTileCollisions(List<TileCollision> tileCollisions)
        {
        }

        protected virtual void OnBeforeMoveTileCollisionsCleared()
        {
        }

        private static bool ActorCollisionsContainEqualTo(List<ActorCollision> actorCollisions, ActorCollision actorCollision)
        {
            for (int i = 0; i < actorCollisions.Count; i++)
            {
                if (actorCollisions[i].EqualTo(actorCollision))
                {
                    return true;
                }
            }

            return false;
        }

        bool HasBlockingActorCollision(List<ActorCollision> actorCollisions, bool allowEscapingWall, List<ActorCollision> beforeMoveActorResults)
        {
            for (int i = 0; i < actorCollisions.Count; i++)
            {
                ActorCollision actorCollision = actorCollisions[i];
                if (!actorCollision.BlockMovement())
                {
                    continue;
                }

                if (!allowEscapingWall || !ActorCollisionsContainEqualTo(beforeMoveActorResults, actorCollision))
                {
                    return true;
                }
            }

            return false;
        }

        protected void GetIncMoveAmounts(List<FdPoint> output, FdPoint moveAmount)
        {
            using var positiveIncMoveAmountsContext = positiveIncMoveAmounts.Use();
            List<FdPoint> positiveIncMoveAmountsResults = positiveIncMoveAmountsContext.list;
            output.Clear();
            int xSign = moveAmount.x.sign;
            int ySign = moveAmount.y.sign;
            GetIncMoveAmountsPositive(positiveIncMoveAmountsResults, new FdPoint(moveAmount.x.abs, moveAmount.y.abs));
            for (int i = 0; i < positiveIncMoveAmountsResults.Count; i++)
            {
                FdPoint positiveIncMoveAmount = positiveIncMoveAmountsResults[i];
                output.Add(new FdPoint(positiveIncMoveAmount.x * xSign, positiveIncMoveAmount.y * ySign));
            }
        }

        protected void GetIncMoveAmountsPositive(List<FdPoint> output, FdPoint moveAmount)
        {
            output.Clear();
            Fd x = moveAmount.x;
            Fd y = moveAmount.y;

            if (x <= 1 && y <= 1)
            {
                output.Add(new FdPoint(x, y));
                return;
            }

            // Determine the ratio and max component
            Fd ratio = Fd.Min(x, y) / Fd.Max(x, y);
            bool xIsLarger = x > y;

            // The size of the steps to take
            Fd stepSizeX = xIsLarger ? 1 : ratio;
            Fd stepSizeY = xIsLarger ? ratio : 1;

            int infinteLoopGuard = 0;
            while (x > 0 || y > 0)
            {
                Fd nextStepX = Fd.Min(stepSizeX, x);
                Fd nextStepY = Fd.Min(stepSizeY, y);

                if (x > 0 && nextStepX <= 0) nextStepX = Fd.New(0, 1);
                if (y > 0 && nextStepY <= 0) nextStepY = Fd.New(0, 1);

                output.Add(new FdPoint(nextStepX, nextStepY));
                x -= nextStepX;
                y -= nextStepY;

                infinteLoopGuard++; if (infinteLoopGuard > 10000) throw new Exception("GetIncMoveAmountsPositive: infinite loop");
            }
        }
    }
}
