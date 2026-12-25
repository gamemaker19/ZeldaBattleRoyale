using Shared;

namespace Royale2D
{
    public class SpinAttackState : CharState
    {
        int particleTime;
        bool spinParticleEnd;
        protected FdPoint clangVel = FdPoint.Zero;

        public SpinAttackState(Character character, ItemType? swungSword) : base(character)
        {
            baseSpriteName = "char_spin";
            softCollidable = true;
            disableFlipX = true;
            idleOnAnimEnd = true;
            this.swungSword = swungSword;
            damagerType = SwordSwingState.GetSwordSpinDamagerType(swungSword);
            enterVoiceSound = "spin";
        }

        // Extra room around the spin, since a bot standing right at its edge gets clipped
        const int BotDangerMargin = 6;
        // Per sword level, since the sprites hold each sword's hitboxes under its own tag. Built on first use, since they read
        // sprite data that isn't loaded yet when this class initializes
        static readonly Lazy<IntRect?>[] spinHitboxUnions =
        [
            new(() => BotHitZones.GetAllDirsHitboxUnion("char_spin", "sword1")),
            new(() => BotHitZones.GetAllDirsHitboxUnion("char_spin", "sword2")),
            new(() => BotHitZones.GetAllDirsHitboxUnion("char_spin", "sword3")),
            new(() => BotHitZones.GetAllDirsHitboxUnion("char_spin", "sword4")),
        ];

        public override void Update()
        {
            base.Update();
        }

        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            AddSpinBotDanger(botDangerZones, character, swungSword);
        }

        // The whole area the spin sweeps over, not just where the sword is this frame
        public static void AddSpinBotDanger(BotDangerZones botDangerZones, Character character, ItemType? swungSword)
        {
            if (SwordSwingState.GetSwordSpinDamagerType(swungSword) is not DamagerType damagerType
                || GetSpinHitboxUnion(swungSword) is not IntRect union)
            {
                return;
            }

            IntPoint pos = character.pos.ToIntPoint();
            botDangerZones.AddMelee(BotDangerZones.Expand(union.AddXY(pos.x, pos.y), BotDangerMargin), character, damagerType);
        }

        // Everywhere the whole spin can hit, relative to the spinner's pos
        public static IntRect? GetSpinHitboxUnion(ItemType? swungSword)
        {
            if (SwordSwingState.GetSwordDamagerType(swungSword) is not DamagerType swordType) return null;
            return spinHitboxUnions[swordType - DamagerType.sword1].Value;
        }

        protected float GetSpinParticleStartAngle()
        {
            return character.directionComponent.direction switch
            {
                Direction.Up => 90,
                Direction.Down => 270,
                Direction.Right => 180,
                _ => 0,
            };
        }

        public override void RenderUpdate()
        {
            float startAngle = GetSpinParticleStartAngle();
            Point offset;
            float animTime = MyMath.ClampMin((character.totalFrameTime - 6) / 60f, 0);
            float totalAnimTime = (character.sprite.GetAnimDuration() - 6) / 60f;
            offset.x = 20 * MyMath.CosD(startAngle + 420 * (animTime / totalAnimTime));
            offset.y = 20 * MyMath.SinD(startAngle + 420 * (animTime / totalAnimTime));

            particleTime++;
            if (particleTime > 3)
            {
                Point origin = character.pos.ToFloatPoint();
                FdPoint animPos = (origin + offset).ToFdPoint();
                particleTime = 0;
                SparkleParticle.Spawn(character, animPos, "spin_particle");
                if (!once)
                {
                    once = true;
                    new Anim(character, animPos, "spin_particle_start");
                    character.PlaySound("spin attack");
                }
                if (!spinParticleEnd && animTime / totalAnimTime >= 1)
                {
                    spinParticleEnd = true;
                    new Anim(character, animPos, "spin_particle_end");
                }
            }
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);

            if (clangVel.IsZero() && collision.IsMeleeBlock())
            {
                clangVel = StartMeleeBlock(collision) * 2;
                character.ResetComponent(new VelComponent(character, clangVel, isCharPush: true), out character.velComponent);
            }
        }

        public override void OnEnter()
        {
            base.OnEnter();
            character.burnableComponent.Extinguish();
        }

        public override void OnExit()
        {
            base.OnExit();
            character.ResetComponent(new VelComponent(character), out character.velComponent);
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is SpinAttackChargeState;
        }
    }
}
