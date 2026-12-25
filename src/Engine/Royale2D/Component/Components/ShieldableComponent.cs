namespace Royale2D
{
    public class ShieldableComponent : Component
    {
        // Energy based projectiles are unblockable by blue shield, blocked by red shield and reflected by mirror shields
        // Non-energy based projectiles are blocked by all shields
        public bool energyBased;

        public VelComponent velComponent;
        public Character? owner;
        public int reflectCount;
        const int MaxReflects = 4;
        // So a projectile that survives a block, like a boomerang, passes by the blocker instead of re-blocking or hitting them every frame
        const int BlockerCooldownFrames = 30;
        List<(Actor blocker, int frameNum)>? recentBlockers;

        public ShieldableComponent(Actor actor, Character? owner, bool energyBased, VelComponent velComponent) : base(actor)
        {
            this.owner = owner;
            this.energyBased = energyBased;
            this.velComponent = velComponent;
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);

            int shieldBlockType = ShieldBlockType(collision);
            if (shieldBlockType == 1)
            {
                AddRecentBlocker(collision.other.actor);
                actor.PlaySound(collision.other.actor is CaneBlock ? "tink" : "ding");
                actor.OnShieldBlock();
            }
            else if (shieldBlockType == 2)
            {
                actor.PlaySound("ding");
                // Reflecting makes the reflector the owner, which already can't block or be hit by it, so only an actual block starts a cooldown
                if (reflectCount >= MaxReflects)
                {
                    AddRecentBlocker(collision.other.actor);
                    actor.OnShieldBlock();
                    return;
                }

                reflectCount++;
                velComponent.vel *= -1;
                if (GetComponent<DirectionComponent>() is DirectionComponent directionComponent)
                {
                    directionComponent.Change(Helpers.OppositeDir(directionComponent.direction));
                }
                if (actor is Projectile projectile) projectile.ResetRange();
                // The reflector now owns it, so it can't re-reflect off them, but the original shooter's mirror shield can reflect it back
                Character reflector = (Character)collision.other.actor;
                owner = reflector;
                if (GetComponent<DamagerComponent>() is DamagerComponent dc)
                {
                    dc.attacker = reflector;
                }
            }
            else if (ShouldBodyBlock(collision))
            {
                AddRecentBlocker(collision.other.actor);
                actor.PlaySound("tink");
                actor.OnShieldBlock();
            }
        }

        void AddRecentBlocker(Actor blocker)
        {
            recentBlockers ??= new(2);
            for (int i = 0; i < recentBlockers.Count; i++)
            {
                if (recentBlockers[i].blocker == blocker)
                {
                    recentBlockers[i] = (blocker, actor.world.frameNum);
                    return;
                }
            }
            recentBlockers.Add((blocker, actor.world.frameNum));
        }

        // Neither blocked by nor able to damage an actor that blocked it recently
        public bool IsOnBlockerCooldown(Actor other)
        {
            if (recentBlockers == null) return false;
            foreach ((Actor blocker, int frameNum) in recentBlockers)
            {
                if (blocker == other) return actor.world.frameNum - frameNum < BlockerCooldownFrames;
            }
            return false;
        }

        // 0 = no block, 1 = block, 2 = reflect
        public int ShieldBlockType(ActorCollision collision)
        {
            if (!collision.mine.collider.isBlockable) return 0;
            if (IsOnBlockerCooldown(collision.other.actor)) return 0;
            if (ShouldCaneBlockBlock(collision)) return 1;

            if (collision.other.actor is Character chr && chr != owner)
            {
                if (IsNetReflect(collision)) return 2;

                string tags = collision.other.collider.tags;

                if (chr.ShieldBlocksTravel(velComponent.vel))
                {
                    // Blue shield can only block non energy-based
                    if (tags.Contains("shield1") && !energyBased) return 1;
                    // Mirror shield will reflect energy-based
                    if (tags.Contains("shield3") && energyBased) return 2;
                    // Both red and mirror shield will block non energy-based and energy-based
                    if (tags.Contains("shield2") || tags.Contains("shield3")) return 1;
                }
            }
            return 0;
        }

        // A bug net swing reflects energy-based projectiles straight back like a mirror shield, on frames tagged "reflect"
        bool IsNetReflect(ActorCollision collision)
        {
            if (!energyBased || !collision.other.collider.HasTag("net") || collision.other.actor is not Character chr) return false;
            return !velComponent.vel.IsZero() && chr.spriteInstance.GetCurrentFrame().tags == "reflect";
        }

        // Only the block's wall collider counts, since its z collider overlaps the same area and would block twice in one frame
        public bool ShouldCaneBlockBlock(ActorCollision collision)
        {
            if (!collision.mine.collider.isBlockable || !collision.other.collider.isWallCollider) return false;
            if (collision.other.actor is not CaneBlock block || !block.liftableComponent.CanBeLifted()) return false;
            // Stationary projectiles (lamp flame, powder) and liftables that aren't currently thrown aren't really projectiles
            if (velComponent.vel.IsZero()) return false;
            if (actor.GetComponent<LiftableComponent>() is LiftableComponent lc && !lc.isThrown) return false;
            if (owner != null && owner.IsAlliedWith(block.owner)) return PlaytestFlags.CaneBlockBlocksAlliedProjectiles;
            return true;
        }

        // Characters whose state blocks hits (i.e. frozen) block projectiles from any direction
        public bool ShouldBodyBlock(ActorCollision collision)
        {
            if (!collision.mine.collider.isDamager || !collision.other.collider.isDamagable) return false;
            if (collision.other.actor is not Character chr || chr == owner) return false;
            if (IsOnBlockerCooldown(chr)) return false;
            if (collision.mine.actor.GetComponent<DamagerComponent>() is DamagerComponent dc) return chr.BlocksHit(dc.damager);
            return chr.charState.blocksHits;
        }
    }
}
