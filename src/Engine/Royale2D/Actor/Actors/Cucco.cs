using Shared;

namespace Royale2D
{
    public class Cucco : Actor
    {
        static readonly Fd PanicSpeed = Fd.New(1, 25);

        const int SwarmHitCount = 32;
        const int SwarmDurationFrames = 480;
        const int SwarmSpawnInterval = 15;
        const int MaxLiftedClucks = 4;
        const int SwarmTriggerRange = SwarmCucco.SwarmRadius;

        int liftedClucks;
        int hitCount;
        Character? swarmTarget;
        WorldSection? swarmSection;
        int swarmFramesLeft;
        int swarmSpawnCooldown;
        bool isPanic;
        Actor? panicSource;
        FdPoint panicFromPos;
        readonly NoAllocList<TileCollision> tileCollisions = new(8);
        public ColliderComponent colliderComponent;
        public ShadowComponent shadowComponent;
        public VelComponent velComponent;
        public DamagerComponent damagerComponent;
        public DamagableComponent damagableComponent;
        public LiftableComponent liftableComponent;
        public ShieldableComponent shieldableComponent;
        public WanderComponent wanderComponent;
        public BoneFormComponent boneFormComponent;
        public BurnableComponent burnableComponent;

        public Cucco(WorldSection section, FdPoint pos) : base(section, pos, "cucco_idle")
        {
            colliderComponent = AddComponent(new ColliderComponent(this, true, true, true));
            shadowComponent = AddComponent(new ShadowComponent(this, ShadowType.Large), true);
            var zComponent = AddComponent(new ZComponent(this, customGravity: -Fd.New(0, 7)));
            velComponent = AddComponent(new VelComponent(this));
            damagerComponent = AddComponent(new DamagerComponent(this, DamagerType.cuccoThrow, null));
            damagableComponent = AddComponent(new DamagableComponent(this));
            liftableComponent = AddComponent(new LiftableComponent(this, zComponent, velComponent, colliderComponent, Fd.New(3, 50), Fd.New(0, 50), false, false));
            liftableComponent.flyOverProjFlyOverTiles = false;
            liftableComponent.landOutsideWalls = true;
            if (Debug.main?.cuccoOneHitFromSwarm == true) hitCount = SwarmHitCount - 1;
            shieldableComponent = AddComponent(new ShieldableComponent(this, null, false, velComponent));
            wanderComponent = AddComponent(new WanderComponent(this, colliderComponent, speed: Fd.New(0, 75), timeToPause: 60, maxStrayDist: 20));
            boneFormComponent = AddComponent(new BoneFormComponent(this, AddComponent(new PoofComponent(this))));
            burnableComponent = AddComponent(new BurnableComponent(this));
        }

        public override string GetSpriteNameToUse()
        {
            return boneFormComponent.GetSpriteName(base.GetSpriteNameToUse());
        }

        // The thrower stays the damager's attacker after it lands, but a landed cucco is neutral again
        public override Character? GetOwnerCharacter()
        {
            return liftableComponent.isThrown ? base.GetOwnerCharacter() : null;
        }

        public override void PreUpdate()
        {
            base.PreUpdate();

            bool wanderWasDisabled = wanderComponent.disabled;
            damagerComponent.disabled = true;
            damagableComponent.disabled = true;
            shadowComponent.disabled = true;
            wanderComponent.disabled = true;
            if (!liftableComponent.isLifted) liftedClucks = 0;
            // A throw's movement passes through ledges and walls past them, which would carry over to walking around after it lands
            if (liftableComponent.CanBeLifted() && colliderComponent.projMoveStrategy != null)
            {
                colliderComponent.ChangeMoveStrategy(new NormalMoveStrategy(colliderComponent));
            }

            if (liftableComponent.isLifted)
            {
                baseSpriteName = "cucco_panic_lifted";
                if (parent != null && (!isPanic || panicSource != parent.parentActor)) StartPanic(parent.parentActor);
                if (liftedClucks < MaxLiftedClucks && PlaySound("cucco", true)) liftedClucks++;
            }
            else if (liftableComponent.isThrown)
            {
                shadowComponent.disabled = false;
                damagerComponent.disabled = !liftableComponent.CanDamage;
                // Thrown while on fire, it sets whoever it hits alight
                damagerComponent.damagerType = burnableComponent.burnTime > 0 ? DamagerType.burningCuccoThrow : DamagerType.cuccoThrow;
                damagerComponent.attacker = liftableComponent.lastThrower;
                shieldableComponent.owner = liftableComponent.lastThrower;
                baseSpriteName = "cucco_fly";
            }
            else if (isPanic)
            {
                damagableComponent.disabled = false;
                baseSpriteName = "cucco_panic";
            }
            else if (wanderComponent.isPaused)
            {
                damagableComponent.disabled = false;
                baseSpriteName = "cucco_idle";
                wanderComponent.disabled = false;
            }
            else
            {
                damagableComponent.disabled = false;
                baseSpriteName = "cucco_move";
                wanderComponent.disabled = false;
            }

            // The old destination is stale after panicking or being carried, and fleeing turned it, so it'd walk back facing away.
            // It wanders around where it ended up, or it'd keep heading back toward its spawn, i.e. into a wall it was thrown over
            if (wanderWasDisabled && !wanderComponent.disabled)
            {
                wanderComponent.origin = pos;
                wanderComponent.SetNextMovePosHelper();
            }
        }

        public override void Update()
        {
            base.Update();
            // Disabled while carried or thrown, but invuln should still run out
            if (damagableComponent.disabled) damagableComponent.Update();
            if (isPanic && liftableComponent.CanBeLifted()) PanicFlee();
            UpdateSwarm();
        }

        // Validated rather than trusted, since a swarming cucco can be destroyed without clearing it
        bool SectionHasOtherSwarm()
        {
            Cucco? other = section.swarmingCucco;
            return other != null && other != this && !other.isDestroyed && other.swarmTarget != null && other.section == section;
        }

        void UpdateSwarm()
        {
            if (swarmTarget == null) return;
            // Being carried into another section ends it too
            if (swarmFramesLeft <= 0 || !swarmTarget.IsAlive() || swarmTarget.isDestroyed || swarmTarget.section != section || section != swarmSection)
            {
                swarmTarget = null;
                if (swarmSection?.swarmingCucco == this) swarmSection.swarmingCucco = null;
                swarmSection = null;
                return;
            }

            swarmFramesLeft--;
            if (swarmSpawnCooldown > 0)
            {
                swarmSpawnCooldown--;
                return;
            }
            swarmSpawnCooldown = SwarmSpawnInterval;
            new SwarmCucco(this, swarmTarget, swarmTarget.GetCenterPos());
        }

        // Runs straight away from whoever scared it, sliding along walls, and calms down once a screen away.
        // No pathfinding, so it can get cornered
        void PanicFlee()
        {
            // Nothing to flee from, i.e. hurt by an ownerless hazard
            if (panicSource == null)
            {
                isPanic = false;
                return;
            }
            if (!panicSource.isDestroyed)
            {
                panicFromPos = panicSource is Character chr ? chr.GetCenterPos() : panicSource.pos;
            }
            if ((pos.x - panicFromPos.x).abs > Game.ClassicScreenW || (pos.y - panicFromPos.y).abs > Game.ScreenH)
            {
                isPanic = false;
                panicSource = null;
                return;
            }

            FdPoint away = pos - panicFromPos;
            FdPoint dir = away.IsZero() ? new FdPoint(xDir, 0) : away.Normalized();
            FdPoint move = dir * PanicSpeed;

            bool inWall = IsInWall();
            // Slides along a wall at full speed, since fleeing almost straight into it would leave a slide too slow to get anywhere
            if (!TryFleeMove(move, inWall) && !TryFleeMove(new FdPoint(PanicSpeed * move.x.sign, 0), inWall) && !TryFleeMove(new FdPoint(0, PanicSpeed * move.y.sign), inWall))
            {
                // Cornered along both axes, so try running sideways
                FdPoint side = new FdPoint(-dir.y, dir.x) * PanicSpeed;
                if (!TryFleeMove(side, inWall)) TryFleeMove(side * -1, inWall);
            }
        }

        bool IsInWall()
        {
            using var tileCollisionsContext = tileCollisions.Use();
            List<TileCollision> tileCollisionsResults = tileCollisionsContext.list;
            colliderComponent.GetMainTileCollisions(tileCollisionsResults, FdPoint.Zero);
            return tileCollisionsResults.Count > 0;
        }

        // Deep water, pits and off the section's grid have no tile colliders, so fleeing would run right over or past them.
        // Only blocks moves onto them from safe ground, so a cucco already on one can still flee off it
        bool IsFleeHazardAt(FdPoint move)
        {
            IntRect rect = colliderComponent.GetWallColliderBoundingRect();
            int dx = (pos.x + move.x).intVal - pos.x.intVal;
            int dy = (pos.y + move.y).intVal - pos.y.intVal;
            for (int i = GridCell(rect.y1 + dy); i <= GridCell(rect.y2 + dy); i++)
            {
                for (int j = GridCell(rect.x1 + dx); j <= GridCell(rect.x2 + dx); j++)
                {
                    TileInstance? tile = baseLayer.GetTileInstance(i, j);
                    if (tile == null) return true;
                    TileData tileData = tile.Value.tileData;
                    if (tileData.HasTag(TileTag.Water) || tileData.HasTag(TileTag.Pit)) return true;
                }
            }
            return false;
        }

        static int GridCell(int pixel) => pixel < 0 ? -1 : pixel / 8;

        bool TryFleeMove(FdPoint move, bool inWall)
        {
            if (move.IsZero()) return false;
            // Every move collides while overlapping a wall (i.e. landed in one), so drift out of it, like WanderComponent
            if (inWall)
            {
                if (colliderComponent.IsCliffDriftBlocked(move)) return false;
                pos += move;
            }
            else if (!TryFleeMoveOnGround(move))
            {
                return false;
            }

            if (move.x < 0) xDir = -1;
            else if (move.x > 0) xDir = 1;
            return true;
        }

        bool TryFleeMoveOnGround(FdPoint move)
        {
            using var tileCollisionsContext = tileCollisions.Use();
            List<TileCollision> tileCollisionsResults = tileCollisionsContext.list;
            colliderComponent.GetMainTileCollisions(tileCollisionsResults, move);
            if (tileCollisionsResults.Count > 0) return false;
            if (IsFleeHazardAt(move) && !IsFleeHazardAt(FdPoint.Zero)) return false;

            IncPos(move);
            return true;
        }

        void StartPanic(Actor? source)
        {
            isPanic = true;
            panicSource = source;
            if (source != null) panicFromPos = source is Character chr ? chr.GetCenterPos() : source.pos;
        }

        public override void OnDamageDealt()
        {
            base.OnDamageDealt();
            PlaySound("cucco");
            colliderComponent.projMoveStrategy?.BounceBack();
        }

        public override void OnDamageReceived(Damager damager, Character? attacker, ActorColliderInstance? attackerAci)
        {
            // Bunnifying (i.e. magic powder) turns it to bones for as long as a character would be a bunny, and doesn't count as a hit
            if (damager.bunnyTime > 0)
            {
                boneFormComponent.Powder(damager.bunnyTime);
                return;
            }

            damagableComponent.hurtInvulnTime = 30;
            if (damager.burnTime > 0) burnableComponent.Burn(damager.burnTime, damager.damagerType, attacker);
            StartPanic(attacker ?? attackerAci?.actor);
            hitCount++;
            // If the section already has a swarm, the count stays maxed so the next hit after it ends summons one
            if (hitCount >= SwarmHitCount && attacker != null && swarmTarget == null && !SectionHasOtherSwarm())
            {
                // Hit from afar (i.e. a burn tick after warping away) does nothing, leaving the next nearby hit to summon it
                if (!IsInSwarmRange(attacker)) hitCount = SwarmHitCount - 1;
                else StartSwarm(attacker);
            }
            PlaySound("cucco");
            PlaySound("enemy hit small");
        }

        bool IsInSwarmRange(Character attacker)
        {
            return attacker.section == section && attacker.GetCenterPos().DistanceTo(pos) <= SwarmTriggerRange;
        }

        void StartSwarm(Character attacker)
        {
            hitCount = 0;
            swarmTarget = attacker;
            swarmFramesLeft = SwarmDurationFrames;
            swarmSpawnCooldown = 0;
            section.swarmingCucco = this;
            swarmSection = section;
        }

        public override void OnShieldBlock()
        {
            colliderComponent.projMoveStrategy?.BounceBack();
        }
    }
}
