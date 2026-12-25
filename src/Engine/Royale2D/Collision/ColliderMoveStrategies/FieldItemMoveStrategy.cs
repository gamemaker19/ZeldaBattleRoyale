using Shared;

namespace Royale2D
{
    // Field items fly/bounce/land like any other ProjMoveStrategy actor, but once at rest on the ground they
    // should also softly spread apart from other field items and shop items they're overlapping, same as idle characters do.
    public class FieldItemMoveStrategy : ProjMoveStrategy
    {
        // Spreads apart from at most this many overlapping field or shop items a frame, the first ones found. Checking every overlap made big piles
        // of dropped items quadratic: each item searched the whole pile every frame
        const int MaxSpreadNeighbors = 5;
        // Only pathological crowds (a pile of dozens of items, or a huge brawl in one spot) reach this many colliders around a resting
        // item. Past it, each item only spreads every CrowdedSpreadInterval frames, staggered, since every item scanning the crowd every
        // frame took most of the main thread. Normal matches never get near it, so their spreading is untouched
        const int CrowdedColliderCount = 48;
        const int CrowdedSpreadInterval = 4;

        FieldItem fieldItem;
        readonly NoAllocList<ActorCollision> softCollisionActorCollisions = new(8);
        readonly NoAllocList<TileCollision> jostleCurrentTileCollisions = new(8);
        // Shared by every field item, since each dropped item had its own and big piles allocated them by the hundred. Main thread only
        static readonly NoAllocList<ColliderComponent> CrowdCheckColliderComponents = new(64);

        public FieldItemMoveStrategy(ColliderComponent colliderComponent, FieldItem fieldItem) : base(colliderComponent)
        {
            this.fieldItem = fieldItem;
        }

        // A jostle hop starts in a wall, so only walls it newly runs into count. Tiles projectiles fly over and ledges never do
        public override void GetIncrementalTileCollisions(List<TileCollision> output, FdPoint moveAmount)
        {
            if (!fieldItem.isJostling)
            {
                base.GetIncrementalTileCollisions(output, moveAmount);
                return;
            }

            GetNewWallCollisions(output, FdPoint.Zero, moveAmount);
            if (output.Count > 0) fieldItem.OnJostleHitWall();
        }

        // Walls the collider at offset runs into moving by moveAmount, leaving out ones it's already in
        public void GetNewWallCollisions(List<TileCollision> output, FdPoint offset, FdPoint moveAmount)
        {
            using var currentTileCollisionsContext = jostleCurrentTileCollisions.Use();
            List<TileCollision> currentTileCollisions = currentTileCollisionsContext.list;
            colliderComponent.GetMainTileCollisions(currentTileCollisions, offset);
            colliderComponent.GetMainTileCollisions(output, offset + moveAmount);
            for (int i = output.Count - 1; i >= 0; i--)
            {
                TileInstance tileInstance = output[i].other.tileInstance;
                if (tileInstance.IsLedge() || ContainsTile(currentTileCollisions, tileInstance)) output.RemoveAt(i);
            }
        }

        static bool ContainsTile(List<TileCollision> tileCollisions, TileInstance tileInstance)
        {
            foreach (TileCollision tileCollision in tileCollisions)
            {
                TileInstance other = tileCollision.other.tileInstance;
                if (other.i == tileInstance.i && other.j == tileInstance.j) return true;
            }
            return false;
        }

        // The stagger comes from position, which every client agrees on, so items in one pile take turns
        bool IsSpreadSkippedForCrowd()
        {
            int stagger = actor.pos.x.intVal + actor.pos.y.intVal;
            if ((uint)(actor.world.frameNum + stagger) % CrowdedSpreadInterval == 0) return false;

            using var nearbyContext = CrowdCheckColliderComponents.Use();
            List<ColliderComponent> nearby = nearbyContext.list;
            actor.section.colliderGrid.GetColliderComponents(nearby, colliderComponent.GetColliderBoundingRect(), actor.section);
            return nearby.Count >= CrowdedColliderCount;
        }

        public override void BounceBack()
        {
            base.BounceBack();
            fieldItem.CancelUpgradeZoneToss();
        }

        public override void ApplyMove(FdPoint moveAmount)
        {
            base.ApplyMove(moveAmount);

            if (!moveAmount.IsZero() || !fieldItem.zComponent.HasLanded())
            {
                return;
            }
            if (IsSpreadSkippedForCrowd()) return;

            using var softCollisionActorCollisionsContext = softCollisionActorCollisions.Use();
            List<ActorCollision> softCollisionActorCollisionsResults = softCollisionActorCollisionsContext.list;
            using var scratchTileCollisionsContext = scratchTileCollisions.Use();
            List<TileCollision> scratchTileCollisionsResults = scratchTileCollisionsContext.list;
            using var scratchActorCollisionsContext = scratchActorCollisions.Use();
            List<ActorCollision> scratchActorCollisionsResults = scratchActorCollisionsContext.list;

            colliderComponent.GetSoftPushWallOverlaps(softCollisionActorCollisionsResults, MaxSpreadNeighbors);
            foreach (ActorCollision actorCollision in softCollisionActorCollisionsResults)
            {
                // Shop items never move, so only this item gets pushed off them
                FdPoint pushAmount = GetSoftCollisionPushAmount(actor.pos, actorCollision.other.actor.pos);
                // FYI we may need to fire events for these MoveIncremental collisions too, otherwise we could miss some
                // Once we do that make sure there are no dup collision events raised
                MoveIncremental(scratchTileCollisionsResults, scratchActorCollisionsResults, new FdPoint(pushAmount.x, 0), false);
                MoveIncremental(scratchTileCollisionsResults, scratchActorCollisionsResults, new FdPoint(0, pushAmount.y), false);
            }
        }
    }
}
