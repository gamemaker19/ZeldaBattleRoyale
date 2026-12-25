namespace Royale2D
{
    public class FrozenState : CharState
    {
        public const int DefaultFreezeTime = 300;
        const int BobFrames = 20;

        public bool shatter;
        // Frozen while swimming, so it's an ice block on the water that looks like the swimmer
        public bool inWater { get; private set; }
        public int freezeTime { get; }
        public int framesLeft => freezeTime - time;

        public FrozenState(Character character, int freezeTime = DefaultFreezeTime) : base(character)
        {
            this.freezeTime = character.ScaleStatusEffectTime(freezeTime);
            inWater = character.IsOnDeepWater();
            baseSpriteName = inWater ? SwimState.SpriteName : "char_idle";
            // Like swimming, which a bunny can't do
            bunnyImmune = inWater;
            immuneToBurn = true;
            blocksHits = true;
            softCollidable = true;
            canEnterAsBunny = true;
            statusEffect = true;
            enterVoiceSound = "frozen";
        }

        // Shatters a frozen enemy the roll or dash ran into, bonking the attacker off them like off a wall
        public static bool TryShatterByCollision(Character attacker, ActorCollision collision, DamagerType damagerType, FdPoint bonkUnitVec)
        {
            if (!PlaytestFlags.RollAndDashShatterFrozen || collision.other.actor is not Character victim || victim == attacker || victim.charState is not FrozenState) return false;
            if (!victim.damagableComponent.ApplyDamage(Damagers.damagers[damagerType], attacker, collision.mine, bonkUnitVec)) return false;
            attacker.ChangeState(new BonkState(attacker, bonkUnitVec, isSmall: damagerType == DamagerType.rollShatter));
            return true;
        }

        public override void Update()
        {
            base.Update();

            if (inWater)
            {
                SwimState.HoldStill(character);
                // Bobs on the water, a pixel down then back up every third of a second. Drawing only
                character.spriteOffset = new IntPoint(0, (time / BobFrames) % 2);
            }

            // Thaws into a swim when in water, see Character.ChangeState
            if (time > freezeTime)
            {
                character.ChangeState(new IdleState(character));
            }
        }

        public override void RenderUpdate()
        {
            base.RenderUpdate();
            if (time % 120 == 0)
            {
                Point randOffset = new Point(Helpers.RandomRange(-8, 8), Helpers.RandomRange(-8, 8));
                new Anim(character, character.pos + randOffset.ToFdPoint(), "particle_frozen_sparkle");
            }
        }

        // Without shaders the frozen tint can't draw, so a see-through ice block stands in for it
        public override void Render(Drawer drawer)
        {
            base.Render(drawer);
            if (Assets.GetShaderInstance("frozen") != null) return;

            Rect? drawRect = character.GetCurrentDrawRect();
            if (drawRect == null) return;

            const int pad = 1;
            ZIndex zIndex = character.GetRenderZIndex(ZIndex.DrawboxOffsetFrozenFallback);
            SFML.Graphics.Color color = Colors.FrozenFallback;
            color.A = (byte)(color.A * character.alpha);
            drawer.DrawRect(drawRect.Value.x1 - pad, drawRect.Value.y1 - pad, drawRect.Value.x2 + pad, drawRect.Value.y2 + pad,
                true, color, 0, zIndex: zIndex);
        }

        public override void OnEnter()
        {
            base.OnEnter();
            // In water, stays as the swimmer looked instead of hopping
            if (inWater)
            {
                SwimState.SetSwimmerLook(character, true);
            }
            else
            {
                character.ResetComponent(new ZComponent(character, startZ: Fd.New(0, 1), zVel: 1, useGravity: true), out character.zComponent);
            }
            character.PlaySound("ice rod");
        }

        public override void OnExit()
        {
            base.OnExit();
            if (inWater)
            {
                SwimState.SetSwimmerLook(character, false);
                character.spriteOffset = IntPoint.Zero;
            }
            Anim unfreezeAnim = shatter
                ? new Anim(character, character.pos, "particle_ice_break", new AnimOptions { soundName = "rock break", host = character })
                : new Anim(character, character.pos.AddXY(0, character.sprite.frames[0].rect.h / 2 - 4), "particle_melt", new AnimOptions { host = character });
            unfreezeAnim.zLayerOffset = ZIndex.LayerOffsetActorBelow;

            // Neither side can strike first right as the ice comes off
            character.damagableComponent.StartAttackPreventingInvuln(DamagableComponent.RevealInvulnFrames);
        }

        /*
        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }
        */
    }
}
