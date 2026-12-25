using Shared;

namespace Royale2D
{
    public class NormalMoveStrategy : ColliderMoveStrategy
    {
        public bool allowEscapingWall;
        // For actors spawned inside walls: escaping stops once they're first clear, so walls block them normally from then on
        public bool stopEscapingOnceClear;

        public NormalMoveStrategy(ColliderComponent colliderComponent) : base(colliderComponent)
        {
        }

        protected override void OnBeforeMoveTileCollisionsCleared()
        {
            base.OnBeforeMoveTileCollisionsCleared();
            if (stopEscapingOnceClear) allowEscapingWall = false;
        }

        public override void ApplyMove(FdPoint moveAmount)
        {
            using var moveTileCollisionsContext = moveTileCollisions.Use();
            List<TileCollision> moveTileCollisionsResults = moveTileCollisionsContext.list;
            using var moveActorCollisionsContext = moveActorCollisions.Use();
            List<ActorCollision> moveActorCollisionsResults = moveActorCollisionsContext.list;
            MoveIncremental(moveTileCollisionsResults, moveActorCollisionsResults, moveAmount, allowEscapingWall);

            colliderComponent.SortAndFilterActorCollisions(moveActorCollisionsResults);
            foreach (ActorCollision actorCollision in moveActorCollisionsResults)
            {
                actor.OnActorCollision(actorCollision);
            }
            foreach (TileCollision tileCollision in moveTileCollisionsResults)
            {
                actor.OnTileCollision(tileCollision);
            }
        }
    }
}
