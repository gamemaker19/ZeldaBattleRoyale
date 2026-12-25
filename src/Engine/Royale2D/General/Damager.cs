namespace Royale2D
{
    public struct Damager
    {
        public DamagerType damagerType;
        public string name;
        public int damage;
        public bool flinch;
        public bool selfDamage;
        public bool stun;
        public int freezeTime;
        public int burnTime;
        public int bunnyTime;
        public ItemType? itemType;
        public string killFeedSpriteName;   // Only used if itemType is null, since that's a convenient wrapper
        public int killFeedSpriteIndex;     // Only used if itemType is null
        public string killFeedSuffix;       // If set, overrides killFeedSpriteName
        public string selfKillFeedSuffix;   // Like killFeedSuffix, but only when the victim is their own killer
        public string killFeedVerb;         // If set, a kill by someone else reads "Killer verb Victim"
        public int damageCooldown;
        public bool hitFrozen;
        public bool cutsGrass;
        // Shoves the victim back with a short hurt state, for hits that deal no damage
        public bool knockback;
        public bool breaksCrackedWalls;
        // Also breaks rocks and super cracked walls
        public bool isSuperBlast;
        // Rolling doesn't dodge it
        public bool hitsRolling;

        public bool isArrow => itemType is ItemType.bow or ItemType.silverBow;
        public bool meltsFrozen => burnTime > 0;

        public Damager(
            DamagerType damagerType,
            string name,
            // Internally damage is an int and each quarter heart is 1 damage. But to make damage values easier to visualize in code, damageStr is in decimal, i.e. "1.5" = 1 and a half hearts
            // (We're not using decimal because of the risk of netcode safety issues with that data type)
            string damageStr,
            bool selfDamage = false,
            ItemType? item = null,
            string killFeedSpriteName = "",
            int killFeedSpriteIndex = 0,
            bool flinch = true,
            bool stun = false,
            int freezeTime = 0,
            int burnTime = 0,
            int bunnyTime = 0,
            int damageCooldown = 0,
            bool hitFrozen = false,
            string killFeedSuffix = "",
            bool cutsGrass = false,
            bool knockback = false,
            string selfKillFeedSuffix = "",
            bool breaksCrackedWalls = false,
            bool isSuperBlast = false,
            string killFeedVerb = "",
            bool hitsRolling = false)
        {
            this.killFeedVerb = killFeedVerb;
            this.damagerType = damagerType;
            this.name = name;
            this.damage = GetDamageFromStr(damageStr);
            this.selfDamage = selfDamage;
            this.flinch = flinch;
            this.stun = stun;
            this.freezeTime = freezeTime;
            this.burnTime = burnTime;
            this.bunnyTime = bunnyTime;
            this.itemType = item;
            this.killFeedSpriteName = killFeedSpriteName;
            this.killFeedSpriteIndex = killFeedSpriteIndex;
            this.damageCooldown = damageCooldown;
            this.hitFrozen = hitFrozen;
            this.killFeedSuffix = killFeedSuffix;
            this.selfKillFeedSuffix = selfKillFeedSuffix;
            this.cutsGrass = cutsGrass;
            this.knockback = knockback;
            this.breaksCrackedWalls = breaksCrackedWalls;
            this.isSuperBlast = isSuperBlast;
            this.hitsRolling = hitsRolling;
        }

        public static int GetDamageFromStr(string damageStr)
        {
            string[] damagePieces = damageStr.Split('.');
            int wholeDamagePart = int.Parse(damagePieces[0]);
            string decimalDamagePart = damagePieces.Length > 1 ? damagePieces[1] : "";
            int damage = (wholeDamagePart * 4);
            if (decimalDamagePart == "25") damage += 1;
            else if (decimalDamagePart == "5" || decimalDamagePart == "50") damage += 2;
            else if (decimalDamagePart == "75") damage += 3;
            else if (decimalDamagePart == "" || decimalDamagePart == "0") damage += 0;
            else throw new Exception("Invalid damage string: " + damageStr);
            return damage;
        }

        public (string, int) GetKillfeedSpriteAndIndex()
        {
            if (itemType != null)
            {
                return ("hud_item", Items.items[itemType.Value].hudSpriteIndex);
            }
            return (killFeedSpriteName, killFeedSpriteIndex);
        }
    }
}
