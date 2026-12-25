namespace Royale2D
{
    public class Damagers
    {
        public static Dictionary<DamagerType, Damager> damagers = new Dictionary<DamagerType, Damager>();
        public static Dictionary<ItemType, int> mainItemDamages = [];

        public static void Init()
        {
            bool spinPlusHalfHeart = PlaytestFlags.SpinAttackDamage == ChargedDamageMode.PlusHalfHeart;
            bool chargedArrowPlusHalfHeart = PlaytestFlags.ChargedArrowDamage == ChargedDamageMode.PlusHalfHeart;
            damagers[DamagerType.debug] = new Damager(DamagerType.debug, "debug", "0.5");
            damagers[DamagerType.debugKill] = new Damager(DamagerType.debugKill, "debug kill", "1000", hitsRolling: true);
            damagers[DamagerType.bomb] = new Damager(DamagerType.bomb, "bomb", "1", item: ItemType.bombs, selfDamage: true, hitFrozen: true, breaksCrackedWalls: true, hitsRolling: PlaytestFlags.BombBlastsHitRolling);
            damagers[DamagerType.superBomb] = new Damager(DamagerType.superBomb, "super bomb", "2", item: ItemType.superBomb, selfDamage: true, hitFrozen: true, breaksCrackedWalls: true, isSuperBlast: true, hitsRolling: PlaytestFlags.SuperBombBlastsHitRolling);
            damagers[DamagerType.landMine] = new Damager(DamagerType.landMine, "land mine", "1", item: ItemType.bombs, selfDamage: true, hitFrozen: true, breaksCrackedWalls: true, hitsRolling: PlaytestFlags.BombBlastsHitRolling);
            damagers[DamagerType.boomerang] = new Damager(DamagerType.boomerang, "boomerang", "0", item: ItemType.boomerang, stun: true);
            damagers[DamagerType.storm] = new Damager(DamagerType.storm, "storm", "0.5", damageCooldown: 60, flinch: false, hitFrozen: true, killFeedSuffix: "was engulfed in Twilight", hitsRolling: true);
            damagers[DamagerType.stormBunnifier] = new Damager(DamagerType.stormBunnifier, "storm bunnifier", "0", bunnyTime: BunnyComponent.StormBunnyTime, hitsRolling: true);
            damagers[DamagerType.hookshot] = new Damager(DamagerType.hookshot, "hookshot", "0", item: ItemType.hookshot, stun: true);
            damagers[DamagerType.arrow] = new Damager(DamagerType.arrow, "arrow", "0.5", item: ItemType.bow);
            damagers[DamagerType.silverArrow] = new Damager(DamagerType.silverArrow, "arrow_silver", "1", item: ItemType.silverBow);
            damagers[DamagerType.chargedArrow] = new Damager(DamagerType.chargedArrow, "charged arrow", "1", item: ItemType.bow);
            damagers[DamagerType.chargedSilverArrow] = new Damager(DamagerType.chargedSilverArrow, "charged arrow_silver", chargedArrowPlusHalfHeart ? "1.5" : "2", item: ItemType.silverBow);
            damagers[DamagerType.sword1] = new Damager(DamagerType.sword1, "sword 1", "0.5", item: ItemType.sword1, cutsGrass: true);
            damagers[DamagerType.sword2] = new Damager(DamagerType.sword2, "sword 2", "1", item: ItemType.sword2, cutsGrass: true);
            damagers[DamagerType.sword3] = new Damager(DamagerType.sword3, "sword 3", "1.5", item: ItemType.sword3, cutsGrass: true);
            damagers[DamagerType.sword4] = new Damager(DamagerType.sword4, "sword 4", "2", item: ItemType.sword4, cutsGrass: true);
            damagers[DamagerType.fist] = new Damager(DamagerType.fist, "fist", "0", flinch: false, knockback: true);
            damagers[DamagerType.hammer] = new Damager(DamagerType.hammer, "hammer", "1", item: ItemType.hammer, hitFrozen: true);
            damagers[DamagerType.spinAttack1] = new Damager(DamagerType.spinAttack1, "spin attack 1", "1", item: ItemType.sword1, cutsGrass: true);
            damagers[DamagerType.spinAttack2] = new Damager(DamagerType.spinAttack2, "spin attack 2", spinPlusHalfHeart ? "1.5" : "2", item: ItemType.sword2, cutsGrass: true);
            damagers[DamagerType.spinAttack3] = new Damager(DamagerType.spinAttack3, "spin attack 3", spinPlusHalfHeart ? "2" : "3", item: ItemType.sword3, cutsGrass: true);
            damagers[DamagerType.spinAttack4] = new Damager(DamagerType.spinAttack4, "spin attack 4", spinPlusHalfHeart ? "2.5" : "4", item: ItemType.sword4, cutsGrass: true);
            // Named like the spin attack, so its hit cooldowns are shared with it
            bool hurricanePlusHalfHeart = PlaytestFlags.HurricaneSpinDamage == ChargedDamageMode.PlusHalfHeart;
            damagers[DamagerType.hurricaneSpin1] = new Damager(DamagerType.hurricaneSpin1, "spin attack 1", "1", item: ItemType.sword1, cutsGrass: true);
            damagers[DamagerType.hurricaneSpin2] = new Damager(DamagerType.hurricaneSpin2, "spin attack 2", hurricanePlusHalfHeart ? "1.5" : "2", item: ItemType.sword2, cutsGrass: true);
            damagers[DamagerType.hurricaneSpin3] = new Damager(DamagerType.hurricaneSpin3, "spin attack 3", hurricanePlusHalfHeart ? "2" : "3", item: ItemType.sword3, cutsGrass: true);
            damagers[DamagerType.hurricaneSpin4] = new Damager(DamagerType.hurricaneSpin4, "spin attack 4", hurricanePlusHalfHeart ? "2.5" : "4", item: ItemType.sword4, cutsGrass: true);
            damagers[DamagerType.dashAttack1] = new Damager(DamagerType.dashAttack1, "dash attack 1", "0.5", item: ItemType.sword1, cutsGrass: true);
            damagers[DamagerType.dashAttack2] = new Damager(DamagerType.dashAttack2, "dash attack 2", "1", item: ItemType.sword2, cutsGrass: true);
            damagers[DamagerType.dashAttack3] = new Damager(DamagerType.dashAttack3, "dash attack 3", "1.5", item: ItemType.sword3, cutsGrass: true);
            damagers[DamagerType.dashAttack4] = new Damager(DamagerType.dashAttack4, "dash attack 4", "2", item: ItemType.sword4, cutsGrass: true);
            damagers[DamagerType.swordBeam2] = new Damager(DamagerType.swordBeam2, "sword beam 2", "0.5", item: ItemType.sword2);
            damagers[DamagerType.swordBeam3] = new Damager(DamagerType.swordBeam3, "sword beam 3", "0.5", item: ItemType.sword3);
            damagers[DamagerType.swordBeam4] = new Damager(DamagerType.swordBeam4, "sword beam 4", "0.5", item: ItemType.sword4);
            damagers[DamagerType.fireRod] = new Damager(DamagerType.fireRod, "fire rod", "0.5", item: ItemType.firerod, burnTime: BurnableComponent.DefaultBurnTime);
            damagers[DamagerType.iceRod] = new Damager(DamagerType.iceRod, "ice rod", "0", item: ItemType.icerod, freezeTime: FrozenState.DefaultFreezeTime);
            // Only used for hit eligibility checks, QuakeState applies its effects directly
            damagers[DamagerType.quake] = new Damager(DamagerType.quake, "quake", "0", item: ItemType.quake, hitsRolling: true);
            damagers[DamagerType.ether] = new Damager(DamagerType.ether, "ether", "0", item: ItemType.ether, freezeTime: FrozenState.DefaultFreezeTime * 2, hitsRolling: PlaytestFlags.EtherHitsRolling);
            damagers[DamagerType.lamp] = new Damager(DamagerType.lamp, "lamp", "0.5", item: ItemType.lamp, burnTime: BurnableComponent.DefaultBurnTime);
            damagers[DamagerType.bushfire] = damagers[DamagerType.lamp] with { damagerType = DamagerType.bushfire, name = "bushfire", selfDamage = true };
            damagers[DamagerType.magicPowder] = new Damager(DamagerType.magicPowder, "magic powder", "0", item: ItemType.powder, bunnyTime: 240);
            damagers[DamagerType.bombosFlame] = new Damager(DamagerType.bombosFlame, "bombos flame", "1", item: ItemType.bombos, burnTime: BurnableComponent.GetBurnTime(4));
            damagers[DamagerType.bombosExplosion] = new Damager(DamagerType.bombosExplosion, "bombos explosion", "2", item: ItemType.bombos, burnTime: BurnableComponent.GetBurnTime(2), hitsRolling: PlaytestFlags.BombosBlastsHitRolling);
            damagers[DamagerType.rollShatter] = new Damager(DamagerType.rollShatter, "roll shatter", "0.5", hitFrozen: true, killFeedVerb: "shattered", killFeedSuffix: "was shattered");
            damagers[DamagerType.dashShatter] = new Damager(DamagerType.dashShatter, "dash shatter", "1", hitFrozen: true, killFeedVerb: "shattered", killFeedSuffix: "was shattered");
            damagers[DamagerType.bryanaRing] = new Damager(DamagerType.bryanaRing, "bryana ring", "0.5", item: ItemType.caneOfBryana);
            damagers[DamagerType.water] = new Damager(DamagerType.water, "water", "0.5", killFeedSuffix: "drowned", hitsRolling: true);
            damagers[DamagerType.pit] = new Damager(DamagerType.pit, "pit", "1", flinch: false, killFeedSuffix: "fell into a pit", hitsRolling: true);
            damagers[DamagerType.spikes] = new Damager(DamagerType.spikes, "spikes", "0.5", damageCooldown: 60, flinch: false, killFeedSuffix: "was impaled on spikes", hitsRolling: true);
            damagers[DamagerType.cactus] = new Damager(DamagerType.cactus, "cactus", "0.5", flinch: false, killFeedSuffix: "was impaled by cactus needles", hitsRolling: true);
            damagers[DamagerType.caneBlock] = new Damager(DamagerType.caneBlock, "cane block", "0.5", false, item: ItemType.caneOfSomaria);
            damagers[DamagerType.caneBlockProj] = new Damager(DamagerType.caneBlockProj, "cane block proj", "0.5", false, item: ItemType.caneOfSomaria);
            damagers[DamagerType.bee] = new Damager(DamagerType.bee, "bee", "0.5", killFeedSpriteName: "hud_killfeed_misc", killFeedSpriteIndex: 6);
            damagers[DamagerType.neutralBee] = new Damager(DamagerType.neutralBee, "neutral bee", "0.5", killFeedSuffix: "was slain by a bee");
            damagers[DamagerType.cuccoSwarm] = new Damager(DamagerType.cuccoSwarm, "cucco swarm", "0.5", selfDamage: true, killFeedSpriteName: "hud_killfeed_misc", killFeedSpriteIndex: 5, selfKillFeedSuffix: "chickened out");
            damagers[DamagerType.cuccoThrow] = new Damager(DamagerType.cuccoThrow, "cucco", "0.5", killFeedSpriteName: "hud_killfeed_misc", killFeedSpriteIndex: 5);
            damagers[DamagerType.burningCuccoThrow] = damagers[DamagerType.cuccoThrow] with { damagerType = DamagerType.burningCuccoThrow, name = "burning cucco", burnTime = BurnableComponent.GetBurnTime(1) };
            damagers[DamagerType.bush] = new Damager(DamagerType.bush, "bush", "0.5", killFeedSpriteName: "hud_killfeed_misc", killFeedSpriteIndex: 0);
            damagers[DamagerType.burningBush] = damagers[DamagerType.bush] with { damagerType = DamagerType.burningBush, name = "burning bush", burnTime = BurnableComponent.GetBurnTime(1) };
            damagers[DamagerType.pot] = new Damager(DamagerType.pot, "pot", "1", killFeedSpriteName: "hud_killfeed_misc", killFeedSpriteIndex: 3);
            damagers[DamagerType.sign] = new Damager(DamagerType.sign, "sign", "1", killFeedSpriteName: "hud_killfeed_misc", killFeedSpriteIndex: 4);
            damagers[DamagerType.rockSmallGray] = new Damager(DamagerType.rockSmallGray, "rock gray small", "1", killFeedSpriteName: "hud_killfeed_misc", killFeedSpriteIndex: 1, hitFrozen: true);
            damagers[DamagerType.rockBigGray] = new Damager(DamagerType.rockBigGray, "rock gray big", "1.5", killFeedSpriteName: "hud_killfeed_misc", killFeedSpriteIndex: 1, hitFrozen: true);
            damagers[DamagerType.rockSmallBlack] = new Damager(DamagerType.rockSmallBlack, "rock black small", "1.5", killFeedSpriteName: "hud_killfeed_misc", killFeedSpriteIndex: 2, hitFrozen: true);
            damagers[DamagerType.rockBigBlack] = new Damager(DamagerType.rockBigBlack, "rock black big", "2", killFeedSpriteName: "hud_killfeed_misc", killFeedSpriteIndex: 2, hitFrozen: true);

            // An item's main damage is its first damager in DamagerType order, i.e. a sword's slash over its spin attack
            foreach (DamagerType damagerType in Enum.GetValues<DamagerType>())
            {
                if (damagers.TryGetValue(damagerType, out Damager damager) && damager.itemType is ItemType itemType)
                {
                    mainItemDamages.TryAdd(itemType, damager.damage);
                }
            }
            // Bombos' flames are listed first, but its explosions are the main attack
            mainItemDamages[ItemType.bombos] = damagers[DamagerType.bombosExplosion].damage;
        }
    }
}
