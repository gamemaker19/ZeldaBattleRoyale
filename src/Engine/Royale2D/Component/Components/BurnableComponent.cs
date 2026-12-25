using Shared;

namespace Royale2D
{
    public class BurnableComponent : Component
    {
        public const int DamageInterval = 120;
        // Slightly over one damage interval so a full burn is guaranteed its one tick
        public const int DefaultBurnTime = 126;
        public static readonly int TickDamage = Damager.GetDamageFromStr("0.5");

        public SpriteInstance burnSpriteInstance;
        public int burnTime;
        public int burnFrames;
        public Character? arsonist;
        public DamagerType? damagerType;

        public BurnableComponent(Actor actor) : base(actor)
        {
            burnSpriteInstance = new SpriteInstance("flame_burn");
        }

        public override void Update()
        {
            base.Update();

            if (burnTime > 0)
            {
                if (IsInWater())
                {
                    Extinguish();
                    return;
                }

                burnSpriteInstance.Update();
                burnTime--;
                burnFrames++;

                if (burnFrames % DamageInterval == 0 && damagerType != null && actor.GetComponent<DamagableComponent>() is DamagableComponent dc)
                {
                    Damager damager = Damagers.damagers[damagerType.Value];

                    // We want to re-use the same base damager as the original projectile, but we don't want it to re-burn again every time it applies burn damage
                    damager.damage = TickDamage;
                    damager.burnTime = 0;
                    damager.flinch = false;
                    damager.damageCooldown = 0;

                    if (dc.ApplyDamage(damager, arsonist, null) && actor is Character character)
                    {
                        TryIgniteTouchingGrass(character);
                    }
                }
            }
        }

        // The burn tick that just hurt them is what lights it, so this fire is spared from hitting them again
        void TryIgniteTouchingGrass(Character character)
        {
            ColliderComponent colliderComponent = character.colliderComponent;
            if (!character.zComponent.HasLanded() || colliderComponent.disabled || colliderComponent.disableWallCollider) return;

            if (actor.baseLayer.GetTileClumpAt(character.GetCenterPos(), TileClumpTags.TallGrass) is TileClumpInstance grass)
            {
                IgniteClump(grass)?.Spare(character);
            }
        }

        // Whoever set the character alight gets the credit for what they spread it to
        public TileFire? IgniteClump(TileClumpInstance clump)
        {
            return actor.baseLayer.TryIgniteTileClump(clump, arsonist ?? (Character)actor);
        }

        bool IsInWater()
        {
            if (GetComponent<ZComponent>() is ZComponent zComponent && !zComponent.HasLanded()) return false;
            if (GetComponent<ColliderComponent>() is not ColliderComponent colliderComponent) return false;
            return colliderComponent.IsInTileWithTag(TileTag.ShallowWater) || colliderComponent.IsInTileWithTag(TileTag.Water);
        }

        public void OnSwordSwing()
        {
            Extinguish();
        }

        public void Extinguish()
        {
            burnTime = 0;
        }

        public override void Render(Drawer drawer)
        {
            base.Render(drawer);
            if (burnTime > 0)
            {
                Point renderPos = actor.GetRenderFloatPos(shake: true);
                burnSpriteInstance.Render(drawer, renderPos.x, renderPos.y, actor.GetRenderZIndex(ZIndex.DrawboxOffsetBurn));
            }
        }

        public static int GetBurnTime(int ticks) => DefaultBurnTime + DamageInterval * (ticks - 1);

        public void Burn(int burnTime, DamagerType damagerType, Character? arsonist)
        {
            if (actor is Character chr && chr.charState.immuneToBurn) return;
            burnFrames = 0;
            this.burnTime = burnTime;
            this.damagerType = damagerType;
            this.arsonist = arsonist;
        }
    }
}
