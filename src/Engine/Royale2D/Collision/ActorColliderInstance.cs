namespace Royale2D
{
    public struct ActorColliderInstance
    {
        public Collider collider;
        public ColliderComponent colliderComponent;
        public FdPoint moveAmount;
        public Actor actor => colliderComponent.actor;
        public string debugString = "";

        public ActorColliderInstance(Collider collider, ColliderComponent colliderComponent, FdPoint? moveAmount = null)
        {
            this.collider = collider;
            this.colliderComponent = colliderComponent;
            this.moveAmount = moveAmount ?? FdPoint.Zero;

#if DEBUG
            //debugString = collider.tags;
            //if (debugString == "") debugString = actor.spriteName;
            //if (collider.GetDebugString() != "") debugString += "(" + collider.GetDebugString() + ")";
#endif
        }

        public IntShape GetWorldShape()
        {
            return collider.GetActorWorldShape(actor, moveAmount);
        }

        // myShape is this instance's GetWorldShape(), passed in so a caller checking against many others only works it out once
        public ActorCollision? CheckActorCollision(ActorColliderInstance other, IntShape myShape, ref int maxCharToCharCollisions, ref int maxCharToFieldItemCollisions)
        {
            if (colliderComponent.disabled || other.colliderComponent.disabled) return null;
            if (colliderComponent.flyingAbove || other.colliderComponent.flyingAbove) return null;

            // Characters carry many colliders (wall, hurtbox, sword, shield...), so with lots of characters packed into a small space,
            // checking every pair gets expensive. Only pairs that gameplay cares about are allowed through, and soft collisions are capped.
            // Caveat: any char-to-char interaction outside these pairings is silently dropped before reaching OnActorCollision.
            // Sword clashes (damager vs damager) were broken this way, so add an exemption here when adding new kinds of interactions
            bool isCharToCharCollision = false;
            if (actor is Character && other.actor is Character)
            {
                if (collider.isWallCollider && !other.collider.isWallCollider) return null;
                if (!collider.isWallCollider && other.collider.isWallCollider) return null;
                // Sword vs sword or shield, for melee blocks
                bool isMeleeBlockPair = collider.isDamager && collider.isBlocker && other.collider.isBlocker;
                if (!isMeleeBlockPair)
                {
                    if (!collider.isDamager && other.collider.isDamagable) return null;
                    if (collider.isDamager && !other.collider.isDamagable) return null;
                }

                isCharToCharCollision = collider.isWallCollider && other.collider.isWallCollider;
                if (isCharToCharCollision && maxCharToCharCollisions > 2) return null;
                // Characters without wall collision (i.e. ledge jumping, hookshot pulling) aren't solid, so they neither soft push nor get pushed
                if (isCharToCharCollision && (colliderComponent.disableWallCollider || other.colliderComponent.disableWallCollider)) return null;
            }

            bool isFieldItemCollision = false;
            if (actor is Character && other.actor is FieldItem)
            {
                if (!collider.isWallCollider) return null;
                //if (maxCharToFieldItemCollisions > 10) return null;
                isFieldItemCollision = true;
            }

            IntShape theirShape = other.GetWorldShape();

            if (MySpatial.ShapesIntersect(myShape, theirShape))
            {
                if (isCharToCharCollision) maxCharToCharCollisions++;
                if (isFieldItemCollision) maxCharToFieldItemCollisions++;
                return new ActorCollision(this, other);
            }

            return null;
        }

        public TileCollision? CheckTileCollision(TileColliderInstance other)
        {
            if (colliderComponent.disabled == true) return null;
            TileData tileData = other.tileInstance.tileData;
            if (colliderComponent.ignoreProjFlyOverTiles && tileData.hasProjFlyOverTag && !(colliderComponent.collideWithHookableTiles && tileData.hasHookableTag))
            {
                return null;
            }
            if (colliderComponent.ignoreWaterfallSlopeTiles && tileData.hasWaterfallSlopeTag) return null;

            IntShape myShape = GetWorldShape();
            IntShape theirShape = other.GetWorldShape();

            if (MySpatial.ShapesIntersect(myShape, theirShape))
            {
                return new TileCollision(this, other);
            }

            return null;
        }
    }
}
