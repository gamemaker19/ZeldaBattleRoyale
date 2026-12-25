using Shared;

namespace Royale2D
{
    // A real death, out of the match for good
    public class DieState : DeathState
    {
        public int enterFrame;

        public DieState(Character character, DamagerType damagerType, Character? killer, bool vanish = false) : base(character, damagerType, killer, vanish)
        {
        }

        public override void OnEnter()
        {
            enterFrame = character.world.frameNum;
            base.OnEnter();
            character.world.gameMode.SetPlace(character);
            character.world.OnCharacterDied(character);
        }
    }

    // Everything a death looks and plays like, shared by real deaths and fake ones that respawn (see RespawnState)
    public abstract class DeathState : CharState
    {
        Actor? enemyExplosion;
        public int state;
        bool vanish;
        // Ones the death disabled, so a respawn turns back on only those
        protected readonly List<Component> disabledComponents = [];

        public DamagerType killDamagerType;
        public Character? killer;

        // vanish is for deaths like drowning/falling into a pit, where the character should never be
        // visible again (just the explosion), and drops no loot, as opposed to a normal visible death
        protected DeathState(Character character, DamagerType damagerType, Character? killer, bool vanish) : base(character)
        {
            baseSpriteName = "char_hurt";
            immuneToBurn = true;
            banPickups = true;
            intangible = true;
            noLowHpSound = true;
            canEnterAsBunny = true;
            bunnyImmune = true;
            this.vanish = vanish;
            killDamagerType = damagerType;
            this.killer = killer;
            // Death holds the character's height (see OnEnter), so keep the camera where it was instead of jerking to the ground position
            camFollowsZ = character.charState.camFollowsZ;
            if (vanish) visible = false;
            enterSound = "enemy dies";
            enterVoiceSound = "die";
        }

        public override void Update()
        {
            base.Update();

            if (state == 0)
            {
                if (enemyExplosion != null && enemyExplosion.frameIndex >= 6)
                {
                    enemyExplosion.DestroySelf();
                    // character.DestroySelf();
                    visible = false;
                    for (int i = 0; i < character.components.Count; i++)
                    {
                        Component component = character.components[i];
                        if (!component.disabled) disabledComponents.Add(component);
                        component.disabled = true;
                    }
                    state = 1;
                }
            }
        }

        public override void OnEnter()
        {
            base.OnEnter();

            // Die in place when killed mid-air (i.e. bonk, ledge jump): stop all movement, and hold the current height instead of falling
            character.ResetComponent(new VelComponent(character), out character.velComponent);
            ZComponent zComponent = character.zComponent;
            zComponent.zVel = 0;
            zComponent.zAcc = 0;
            zComponent.useGravity = false;
            if (zComponent.z > 0) character.renderAirborneAbove = true;

            // Owned actors that outlive their states. State-owned ones like the hookshot hook clean up in their state's OnExit
            character.DestroyBoomerangs();
            character.BreakCaneBlocks();
            if (character.bryanaRing is BryanaRing bryanaRing) character.parentComponent.RemoveChild(bryanaRing, true);

            // Drawn at the character's height, so it'd y-sort by that raised position and land behind the character without this
            enemyExplosion = new Anim(character, character.GetRenderPos(), "enemy_explosion");
            if (character.renderAirborneAbove) enemyExplosion.renderFxAbove = true;
            else enemyExplosion.renderYOverride = character.pos.y.intVal + 1;
            if (!vanish)
            {
                DropLoot();
            }
            // Vanish deaths lose everything too, just without dropping it
            character.inventory.Empty();

            character.world.hud.AddKillFeedEntry(new KillFeedEntry(killDamagerType, character, killer));
            character.deaths++;
            // Self-kills (i.e. own bomb or cucco swarm) aren't kills
            if (killer != null && killer != character)
            {
                killer.kills++;
                character.world.masterSwordTracker.OnKill(killDamagerType);
            }
        }

        void DropLoot()
        {
            // Loot starts at the character's height and falls from there, so its ground position excludes the height's render offset
            Fd z = character.zComponent.z;
            FdPoint lootPos = character.GetRenderPos().AddXY(0, z);

            foreach (InventoryItem? item in character.inventory.items)
            {
                if (item != null)
                {
                    FieldItem fieldItem = new FieldItem(character, lootPos, item, GetRandomLootDir(), true, extraStartZ: z);
                }
            }

            if (character.rupees.value > 0)
            {
                Collectables.CreateRupeeLoot(character, lootPos, GetRandomLootDir(), (int)character.rupees.value, extraStartZ: z);
            }

            if (character.arrows.value > 0)
            {
                Collectables.CreateArrowLoot(character, lootPos, GetRandomLootDir(), (int)character.arrows.value, extraStartZ: z);
            }
        }

        public override bool CanChangeTo(CharState newState)
        {
            return false;
        }

        FdPoint GetRandomLootDir()
        {
            int angle = character.rng.RandomRange(0, 360);
            return new FdPoint(NetcodeSafeMath.CosD(angle), NetcodeSafeMath.SinD(angle));
        }
    }
}
