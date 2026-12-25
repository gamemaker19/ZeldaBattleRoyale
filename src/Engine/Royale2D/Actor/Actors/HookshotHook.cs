using Shared;

namespace Royale2D
{
    public class HookshotHook : Actor
    {
        public const int MaxReach = 121;

        public bool reverseDir;
        public bool returnedToUser;
        public FdPoint origin;
        public FdPoint origVel;
        public Character owner;
        public Actor? fetchedActor;
        public bool hooked;
        public Fd distTravelled;
        public Fd maxDistToTravel;
        public Fd maxDist;
        public int frames;
        FdPoint pullDir;
        FdPoint pullDest;
        public FdPoint pullStartPos;

        public ColliderComponent colliderComponent;
        public DamagerComponent damagerComponent;
        public DirectionComponent directionComponent;
        public VelComponent velComponent;
        public ShieldableComponent shieldableComponent;
        readonly NoAllocList<TileCollision> tileCollisions = new(8);
        readonly NoAllocList<ActorCollision> actorCollisions = new(8);

        public HookshotHook(Character owner, FdPoint pos) :
            base(owner, pos, DirectionComponent.GetSpriteName(owner.dir, "hookshot_hook", false))
        {
            directionComponent = AddComponent(new DirectionComponent(this, owner.dir));
            FdPoint vel = directionComponent.ForwardFdVec(4);
            velComponent = AddComponent(new VelComponent(this, vel));

            colliderComponent = AddComponent(new ColliderComponent(this, false, true));
            // Turning back stops it from hitting walls, which must not affect others in flight
            colliderComponent.UnshareColliders();
            damagerComponent = AddComponent(new DamagerComponent(this, DamagerType.hookshot, owner));
            shieldableComponent = AddComponent(new ShieldableComponent(this, owner, false, velComponent));
            
            // Unlike other projectiles, always flies above off ledges instead of hitting things below
            colliderComponent.ChangeMoveStrategy(new ProjMoveStrategy(colliderComponent, true));
            colliderComponent.collideWithHookableTiles = true;

            // 11 chains spaced exactly 11px apart at full length (see maxChains in Render)
            maxDist = MaxReach;
            maxDistToTravel = maxDist;
            
            origVel = vel;
            pullDir = directionComponent.ForwardFdVec(1);
            origin = pos;
            this.owner = owner;
        }

        public override void Update()
        {
            base.Update();
            frames++;

            if (fetchedActor != null)
            {
                fetchedActor.pos = pos;
            }
            distTravelled += origVel.Magnitude();
            if (!reverseDir)
            {
                if (distTravelled > maxDistToTravel)
                {
                    DoReverseDir();
                }
            }
            else if (!hooked && distTravelled > maxDistToTravel)
            {
                returnedToUser = true;
            }
        }

        // The rest of its reach on the way out, since walls stop it, then the way back to the owner
        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            IntRect hitbox = colliderComponent.GetColliderBoundingRect();
            IntRect rect;
            if (hooked) rect = BotDangerZones.GetSweptRect(this, hitbox, FdPoint.Zero, 0, false);
            else if (!reverseDir) rect = BotDangerZones.GetSweptRect(this, hitbox, origVel, (maxDistToTravel - distTravelled).intVal, true);
            else rect = BotDangerZones.GetSweptRect(this, hitbox, origin - pos, pos.DistanceTo(origin).intVal, false);
            botDangerZones.Add(rect, damagerComponent);
        }

        public void MoveOwner()
        {
            Fd remaining = Dot(pullDest - owner.pos, pullDir);
            Fd step = Fd.Min(origVel.Magnitude(), remaining);
            if (step > 0)
            {
                FdPoint moveAmount = pullDir * step;
                owner.pos += moveAmount;
                origin += moveAmount;
            }
            if (step >= remaining)
            {
                returnedToUser = true;
            }
        }

        // "Backstep" algorithm: from where a full pull would land, back up one pixel at a time until the owner overlaps nothing.
        // If no free spot is found in front of the owner, there's no pull
        FdPoint GetBackstepPullDest(FdPoint fullPullDest)
        {
            FdPoint candidate = fullPullDest;
            while (OwnerBlockedAt(candidate))
            {
                FdPoint next = candidate - pullDir;
                if (Dot(next - owner.pos, pullDir) <= 0) return owner.pos;
                candidate = next;
            }
            return candidate;
        }

        // No-op check, nothing moves. Wall colliders are forced on since the hookshot state disables them for the pull itself
        bool OwnerBlockedAt(FdPoint candidatePos)
        {
            using var tileCollisionsContext = tileCollisions.Use();
            List<TileCollision> tileCollisionsResults = tileCollisionsContext.list;
            using var actorCollisionsContext = actorCollisions.Use();
            List<ActorCollision> actorCollisionsResults = actorCollisionsContext.list;

            ColliderComponent ownerCC = owner.colliderComponent;
            FdPoint offset = candidatePos - owner.pos;
            bool oldDisableWallCollider = ownerCC.disableWallCollider;
            ownerCC.disableWallCollider = false;

            ownerCC.GetMainTileCollisions(tileCollisionsResults, offset);
            bool blocked = tileCollisionsResults.Count > 0;
            if (!blocked)
            {
                ownerCC.GetMainActorCollisions(actorCollisionsResults, offset);
                for (int i = 0; i < actorCollisionsResults.Count; i++)
                {
                    if (actorCollisionsResults[i].BlockMovement())
                    {
                        blocked = true;
                        break;
                    }
                }
            }

            ownerCC.disableWallCollider = oldDisableWallCollider;
            return blocked;
        }

        static Fd Dot(FdPoint a, FdPoint b) => (a.x * b.x) + (a.y * b.y);

        public override void Render(Drawer drawer)
        {
            base.Render(drawer);

            int maxChains = 11; // Max number of chains at max length

            float xDist = Math.Abs((origin.x - pos.x).floatVal);
            float yDist = Math.Abs((origin.y - pos.y).floatVal);
            int numChainsX = (int)Math.Round(maxChains * (xDist / maxDist.floatVal));
            int numChainsY = (int)Math.Round(maxChains * (yDist / maxDist.floatVal));
            float xIncDist = numChainsX == 0 ? 0 : Math.Sign(origVel.x.floatVal) * xDist / numChainsX;
            float yIncDist = numChainsY == 0 ? 0 : Math.Sign(origVel.y.floatVal) * yDist / numChainsY;
            int numChains = Math.Max(numChainsX, numChainsY);

            for (int i = 0; i < numChains; i++)
            {
                float chainX = origin.x.floatVal + (xIncDist * i);
                float chainY = origin.y.floatVal + (yIncDist * i);

                ZIndex zIndex = GetRenderZIndex(overrideYPos: (int)chainY);
                Assets.GetSprite("hookshot_chain").Render(drawer, chainX, chainY, 0, zIndex);
            }
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);
            if (reverseDir) return;

            Actor actor = collision.other.actor;
            if ((actor is Collectable || actor is FieldItem)
                && Fetching.CanFetch(owner, this, damagerComponent, actor, origVel, (maxDistToTravel - distTravelled).intVal))
            {
                fetchedActor = actor;
                (actor as FieldItem)?.CancelUpgradeZoneToss();
                DoReverseDir();
                return;
            }
        }

        public override void OnTileCollision(TileCollision collision)
        {
            base.OnTileCollision(collision);
            if (reverseDir) return;
            
            if (collision.other.tileInstance.tileData.hasHookableTag)
            {
                Hook();
            }
            else
            {
                Anim fade = new Anim(this, pos, "particle_hookshot");
                PlaySound("tink");
                DoReverseDir();
                return;
            }
        }

        public override void OnDamageDealt()
        {
            base.OnDamageDealt();
            if (reverseDir) return;

            DoReverseDir();
        }

        // Tinks off an enemy that's only immune (invuln, damage cooldown, Bryana ring) instead of flying through it. Allies, intangible
        // characters and bush hiders are still passed through
        public override void OnDamageRejected(Actor victim)
        {
            base.OnDamageRejected(victim);
            if (reverseDir) return;
            if (victim is not Character character || character == owner || owner.IsAlliedWith(character)) return;
            if (character.IsDying() || character.charState.IsIntangible() || character.IsHiddenInBush()) return;

            new Anim(this, pos, "particle_hookshot");
            if (character.charState is not StunState) PlaySound("tink");
            DoReverseDir();
        }

        public void DoReverseDir()
        {
            if (reverseDir) return;

            shieldableComponent.disabled = true;

            maxDistToTravel = distTravelled;
            distTravelled = 0;
            reverseDir = true;
            velComponent.vel *= -1;

            foreach (Collider c in colliderComponent.globalColliders)
            {
                c.isWallCollider = false;
            }
        }

        public void Hook()
        {
            Fd hookDist = Dot(pos - origin, pullDir);
            DoReverseDir();
            hooked = true;
            // c.stateManager.actorState.isInvincible = true;
            velComponent.vel = FdPoint.Zero;
            pullStartPos = owner.pos;
            pullDest = GetBackstepPullDest(owner.pos + (pullDir * (hookDist + 12)));
        }

        public void OnRemove()
        {
            if (fetchedActor != null)
            {
                fetchedActor.pos = owner.pos;
            }
        }

        public override void OnShieldBlock()
        {
            DoReverseDir();
        }
    }
}
