namespace Royale2D
{
    public class Collectables
    {
        public const int HeartHealthGain = 4;
        public const int SmallMagicGain = 4;
        public const string HeartSprite = "pickup_heart";
        public const string SmallMagicSprite = "pickup_magic_small";

        public static Collectable CreateGreenRupee(WorldSection section, FdPoint pos, bool launchUp)
        {
            return new Collectable(section, pos, "pickup_rupee_green", launchUp, rupeeGain: 1);
        }

        public static Collectable CreateBlueRupee(WorldSection section, FdPoint pos, bool launchUp)
        {
            return new Collectable(section, pos, "pickup_rupee_blue", launchUp, rupeeGain: 5);
        }

        public static Collectable CreateRedRupee(WorldSection section, FdPoint pos, bool launchUp)
        {
            return new Collectable(section, pos, "pickup_rupee_red", launchUp, rupeeGain: 20);
        }

        public static Collectable CreateArrow(WorldSection section, FdPoint pos, bool launchUp, int amount)
        {
            return new Collectable(section, pos, "pickup_arrow", launchUp, showQuantity: true, arrowGain: amount);
        }

        public static Collectable CreateArrowLoot(Actor creator, FdPoint pos, FdPoint unitVelDir, int amount, Fd extraStartZ = default)
        {
            var arrowLoot = new Collectable(creator, pos, "pickup_arrow", true, unitVelDir: unitVelDir, showQuantity: true, shouldFade: false, arrowGain: amount, extraStartZ: extraStartZ);
            arrowLoot.GetComponent<CollectableComponent>()!.mustLandBeforeCollect = true;
            return arrowLoot;
        }

        public static Collectable CreateRupeeLoot(Actor creator, FdPoint pos, FdPoint unitVelDir, int amount, Fd extraStartZ = default)
        {
            var rupeeLoot = new Collectable(creator, pos, "pickup_rupee_green", true, unitVelDir: unitVelDir, showQuantity: true, shouldFade: false, rupeeGain: amount, extraStartZ: extraStartZ);
            rupeeLoot.frameSpeed = 0;
            rupeeLoot.GetComponent<CollectableComponent>()!.mustLandBeforeCollect = true;
            return rupeeLoot;
        }

        // Falls straight down rather than drifting, so it lands with the rest of the loot
        public static Collectable CreateHeartLoot(Actor creator, FdPoint pos, FdPoint unitVelDir, Fd extraStartZ = default)
        {
            var heartLoot = new Collectable(creator, pos, HeartSprite, true, unitVelDir: unitVelDir, shouldFade: false, healthGain: HeartHealthGain, extraStartZ: extraStartZ);
            heartLoot.GetComponent<CollectableComponent>()!.mustLandBeforeCollect = true;
            return heartLoot;
        }

        public static Collectable CreateLargeMagicLoot(Actor creator, FdPoint pos, FdPoint unitVelDir, Fd extraStartZ = default)
        {
            var magicLoot = new Collectable(creator, pos, "pickup_magic_large", true, unitVelDir: unitVelDir, shouldFade: false, magicGain: -1, extraStartZ: extraStartZ);
            magicLoot.GetComponent<CollectableComponent>()!.mustLandBeforeCollect = true;
            return magicLoot;
        }

        public static Collectable CreateHeart(WorldSection section, FdPoint pos, bool launchUp)
        {
            return new Collectable(section, pos, HeartSprite, launchUp, healthGain: HeartHealthGain, drift: true);
        }

        // A heart that falls straight down instead of drifting, dropped by trees in place of hearts
        public static Collectable CreateApple(WorldSection section, FdPoint pos, bool launchUp)
        {
            return new Collectable(section, pos, "pickup_apple", launchUp, healthGain: HeartHealthGain);
        }

        public static Collectable CreateSmallMagic(WorldSection section, FdPoint pos, bool launchUp)
        {
            return new Collectable(section, pos, SmallMagicSprite, launchUp, magicGain: SmallMagicGain);
        }

        public static Collectable CreateLargeMagic(WorldSection section, FdPoint pos, bool launchUp)
        {
            return new Collectable(section, pos, "pickup_magic_large", launchUp, magicGain: -1);
        }
    }
}
