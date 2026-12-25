namespace Royale2D
{
    public class BunnyComponent : Component
    {
        const float SweatYOffset = -12;
        // Reapplied every frame while in the storm
        public const int StormBunnyTime = 5;

        public int bunnyTime;
        // What bunnyTime was last set to, so the status meter can show how much is left
        public int bunnyStartTime;
        // Blocks bunnifying, even from the storm (i.e. after a mushroom turns you back)
        public int transformProtectionTime;
        public Character? bunnifier;
        public PoofComponent poofComponent;
        public string baseSpriteName;
        public SpriteInstance sweatSpriteInstance = new SpriteInstance("bunny_sweat");

        public WorldSection section => actor.section;
        public bool isBunny => bunnyTime > 0;

        public BunnyComponent(Actor actor, PoofComponent poofComponent, string baseSpriteName) : base(actor)
        {
            this.poofComponent = poofComponent;
            this.baseSpriteName = baseSpriteName;
        }

        public override void Update()
        {
            base.Update();
            if (transformProtectionTime > 0) transformProtectionTime--;
            if (bunnyTime > 0)
            {
                sweatSpriteInstance.Update();
                bunnyTime--;
                if (bunnyTime == 0)
                {
                    bunnyTime = 0;
                    poofComponent.Unpoof();
                }
            }

            if (actor is Npc npc)
            {
                if (npc.GetStormForm().isMonster) Bunnify(StormBunnyTime, null);
            }
            else if (IsUnderStormEffect() && !(actor is Character chr && chr.inventory.TryDrainMoonPearl()))
            {
                Bunnify(StormBunnyTime, null);
                if (GetComponent<DamagableComponent>() is DamagableComponent damagableComponent)
                {
                    damagableComponent.ApplyDamage(Damagers.damagers[DamagerType.storm], null, null);
                }
            }
        }

        public override void Render(Drawer drawer)
        {
            base.Render(drawer);
            // NPCs that can still be talked to shouldn't look distressed
            if (isBunny && actor is not Npc { isTalkable: true })
            {
                Point renderPos = actor.GetRenderFloatPos(shake: true);
                sweatSpriteInstance.Render(drawer, renderPos.x, renderPos.y + SweatYOffset, actor.GetRenderZIndex(ZIndex.DrawboxOffsetBunnySweat));
            }
        }

        public void Bunnify(int bunnyTime, Character? bunnifier, bool keepLonger = false)
        {
            if (transformProtectionTime > 0) return;
            if (actor is Character immuneChr && immuneChr.charState.bunnyImmune) return;
            if (actor is Character couragedChr) bunnyTime = couragedChr.ScaleStatusEffectTime(bunnyTime);
            if (keepLonger && this.bunnyTime >= bunnyTime) return;
            if (this.bunnyTime == 0)
            {
                poofComponent.Poof();
                sweatSpriteInstance.Reset();
            }
            // FYI without keepLonger this overwrites the remaining bunny time, so a shorter bunnify cuts a longer one short.
            // Callers that reapply every frame make this matter most: the storm calls Bunnify(5) every frame on anyone inside it,
            // so walking into the storm with 240 frames of magic powder bunny left drops it to 5, and it wears off soon after leaving
            this.bunnyTime = bunnyTime;
            bunnyStartTime = bunnyTime;
            this.bunnifier = bunnifier;
            if (actor is Character chr && !chr.charState.canEnterAsBunny)
            {
                chr.ChangeState(new IdleState(chr));
            }
        }

        // Includes the whole dark world in moon pearl mode, where the storm is unavoidable
        public bool IsUnderStormEffect() => section.world.storm.IsPosUnderStormEffect(actor.GetRenderPos(), section);

        // Not in the storm, where turning back would be undone the next frame
        public bool CanAllyPowderUnbunnify() => isBunny && !IsUnderStormEffect();

        public void Unbunnify()
        {
            if (bunnyTime == 0) return;
            bunnyTime = 0;
            bunnifier = null;
            poofComponent.Unpoof();
        }
    }
}
