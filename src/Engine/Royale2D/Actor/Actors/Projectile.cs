using Shared;

namespace Royale2D
{
    public enum ProjDestroyType
    {
        HitEnemy,
        HitWall,
        Blocked
    }

    public class Projectile : Actor
    {
        public Character owner;
        string fadeSprite;
        string fadeSound;
        bool destroyOnHit = true;
        bool destroyOnAnimOver;
        public int range;
        public ColliderComponent colliderComponent;
        public DamagerComponent damagerComponent;
        public VelComponent velComponent;
        // Path length since it was fired or last reflected
        Fd distTravelled;
        int damagerActivationFramesLeft;
        readonly NoAllocList<TileCollision> tileCollisions = new(8);

        public Projectile(
            Character owner,
            string spriteName,
            string fadeSprite,
            string fadeSound,
            Fd speed,
            int range,
            DamagerType damagerType,
            bool directional = false,
            FdPoint? overridePos = null,
            Direction? overrideDir = null,
            WorldSection? overrideSection = null,
            bool destroyOnHit = true,
            bool destroyOnAnimOver = false,
            bool energyBased = false,
            int damagerActivationFrames = 0
        ) : base(overrideSection ?? owner.section, overridePos ?? owner.GetFirstPOI(), spriteName)
        {
            if (directional)
            {
                AddComponent(new DirectionComponent(this, overrideDir ?? owner.dir));
            }
            RefreshSprite();
            colliderComponent = AddComponent(new ColliderComponent(this, true, true));
            colliderComponent.ChangeMoveStrategy(new ProjMoveStrategy(colliderComponent, Debug.main?.projFlyAboveOffLedges == true));
            damagerComponent = AddComponent(new DamagerComponent(this, damagerType, owner));
            damagerActivationFramesLeft = damagerActivationFrames;
            if (damagerActivationFramesLeft > 0) damagerComponent.disabled = true;

            FdPoint vel = overrideDir != null ? Helpers.DirToFdVec(overrideDir.Value) * speed : owner.directionComponent.ForwardFdVec(speed);
            velComponent = AddComponent(new VelComponent(this, vel: vel));

            AddComponent(new ShieldableComponent(this, owner, energyBased, velComponent));

            this.owner = owner;
            this.fadeSprite = fadeSprite;
            this.fadeSound = fadeSound;
            this.destroyOnHit = destroyOnHit;
            this.destroyOnAnimOver = destroyOnAnimOver;
            this.range = range;
        }

        // A reflected shot gets its full range again on the way back
        public void ResetRange()
        {
            distTravelled = default;
        }

        public override void Update()
        {
            base.Update();

            if (damagerActivationFramesLeft > 0)
            {
                damagerActivationFramesLeft--;
                if (damagerActivationFramesLeft == 0) damagerComponent.disabled = false;
            }

            distTravelled += deltaPos.Magnitude();
            if (distTravelled > range)
            {
                DestroySelf();
                return;
            }

            if (destroyOnAnimOver && spriteInstance.sprite.wrapMode == WrapMode.Once && spriteInstance.IsAnimOver())
            {
                DestroySelf();
                return;
            }
        }

        public override void RenderUpdate()
        {
            base.RenderUpdate();
            if (IsSilverArrow())
            {
                SparkleParticle.SpawnTrail(this, "sword_sparkle", 5);
            }
        }

        public override void OnDamageDealt()
        {
            base.OnDamageDealt();
            if (destroyOnHit)
            {
                DestroySelfHelper(ProjDestroyType.HitEnemy);
            }
        }

        public override void OnTileCollision(TileCollision collision)
        {
            using var tileCollisionsContext = tileCollisions.Use();
            List<TileCollision> tileCollisionsResults = tileCollisionsContext.list;
            base.OnTileCollision(collision);
            TileInstance tileInstance = collision.other.tileInstance;

            if (!tileInstance.IsLedge() && destroyOnHit)
            {
                colliderComponent.GetMainTileCollisions(tileCollisionsResults, FdPoint.Zero);
                if (tileCollisionsResults.Count == 0)
                {
                    pos += velComponent.vel.Normalized() * 3;
                }

                DestroySelfHelper(ProjDestroyType.HitWall);
            }
        }

        public void DestroySelfHelper(ProjDestroyType destroyType)
        {
            if (sprite.name.Contains("arrow"))
            {
                if (destroyType == ProjDestroyType.HitEnemy)
                {
                    DestroySelf();
                }
                else if (destroyType == ProjDestroyType.HitWall)
                {
                    DestroySelf(GetStuckSprite(), "arrow_hit_wall");
                }
                else if (destroyType == ProjDestroyType.Blocked)
                {
                    DestroySelf(() =>
                    {
                        string bounceSprite = IsSilverArrow() ? "arrow_bounce_silver" : "arrow_bounce";
                        new Anim(this, GetRenderPos(), bounceSprite, new AnimOptions 
                        { 
                            direction = GetComponent<DirectionComponent>()?.direction,
                            soundName = "tink",
                            vel = velComponent.vel * -Fd.New(0, 75),
                            fadeTime = 0.25f,
                        });
                    });
                }
            }
            else
            {
                DestroySelf(fadeSprite, fadeSound);
            }
        }

        // For arrows. The stuck anim rides along with the parent and goes away with it
        public void StickInto(ParentComponent parentComponent)
        {
            DestroySelf(() =>
            {
                FdPoint stuckPos = GetRenderPos() + velComponent.vel.Normalized() * 3;
                var stuckAnim = new Anim(this, stuckPos, GetStuckSprite(), new AnimOptions
                {
                    direction = GetComponent<DirectionComponent>()?.direction,
                    soundName = "arrow_hit_wall",
                });
                parentComponent.AddChild(stuckAnim, ParentPosition.Center, posOffset: stuckPos - parentComponent.actor.GetRenderPos());
            });
        }

        string GetStuckSprite() => IsSilverArrow() ? "arrow_stuck_silver" : "arrow_stuck";
        bool IsSilverArrow() => damagerComponent.damagerType is DamagerType.silverArrow or DamagerType.chargedSilverArrow;
        // The rest of its range, since it breaks on walls
        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            int remainingRange = (range - distTravelled).intVal;
            botDangerZones.Add(BotDangerZones.GetSweptRect(this, colliderComponent.GetColliderBoundingRect(), velComponent.vel, remainingRange, true), damagerComponent);
        }

        public override void OnShieldBlock()
        {
            DestroySelfHelper(ProjDestroyType.Blocked);
        }
    }

    public class Projectiles
    {
        public const int DefaultRange = 128; // 192;

        // Charged arrows fly faster but keep the same range
        public static Projectile CreateArrowProj(Character character, bool charged = false) => 
            new Projectile(character, "arrow", "", "", speed: charged ? Fd.New(3, 75) : 3, range: DefaultRange, charged ? DamagerType.chargedArrow : DamagerType.arrow, directional: true);

        public static Projectile CreateSilverArrowProj(Character character, bool charged = false) =>
            new Projectile(character, "arrow_silver", "", "", speed: charged ? Fd.New(3, 75) : 3, range: DefaultRange, charged ? DamagerType.chargedSilverArrow : DamagerType.silverArrow, directional: true);

        public static Projectile CreateFireRodProj(Character character) => 
            new Projectile(character, "fire_rod_proj", "flame_burn", "fire", speed: 4, range: DefaultRange, DamagerType.fireRod, energyBased: true);

        public static Projectile CreateIceRodProj(Character character) => 
            new Projectile(character, "ice_rod_proj", "ice_rod_hit", "", speed: 2, range: DefaultRange, DamagerType.iceRod, energyBased: true);

        public static Projectile CreateLampProj(Character character, FdPoint overridePos) => 
            new LampProj(character, overridePos);

        public static Projectile CreatePowderProj(Character character) => new MagicPowderProj(character);

        // Delayed so the beam doesn't hit first over the sword swing when both connect at once, otherwise the master sword
        // confusingly does 0.5 hearts sometimes
        public static Projectile CreateSwordBeamProj(Character character, DamagerType damagerType) =>
            new Projectile(character, "sword_beam_proj","sword_beam_break", "", speed: 4, range: DefaultRange, damagerType, energyBased: true, damagerActivationFrames: 3);

        // Spawned from the block, which can be in a different section than the character who splits it
        public static Projectile CreateCaneBlockProj(Character character, CaneBlock caneBlock, Direction overrideDir) =>
            new Projectile(character, "somaria_proj", "sword_beam_break", "", speed: 4, range: DefaultRange, DamagerType.caneBlockProj, directional: true, energyBased: true, overridePos: caneBlock.pos, overrideDir: overrideDir, overrideSection: caneBlock.section);
    }
}
