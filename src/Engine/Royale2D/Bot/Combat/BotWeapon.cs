namespace Royale2D
{
    // Declared in the order bots prefer them when more than one can hit right now
    public enum BotWeaponRole
    {
        // Sends out a helper to start the fight with, i.e. a bottled bee
        Summon,
        Defense,
        Melee,
        Stun,
        Ranged
    }

    // A usable weapon and where it is. slot is -1 for the equipped sword, LiftedSlot for something carried, RollSlot for a roll
    public readonly struct BotWeaponSlot
    {
        public const int LiftedSlot = -2;
        public const int RollSlot = -3;

        public readonly BotWeapon weapon;
        public readonly int slot;
        public readonly int value;

        public BotWeaponSlot(BotWeapon weapon, int slot, int value)
        {
            this.weapon = weapon;
            this.slot = slot;
            this.value = value;
        }
    }

    // How a bot uses one kind of attack: where it hits, what it costs, and when it's worth using
    public class BotWeapon
    {
        // Null for the equipped sword, which is swung with the attack button rather than from an item slot
        public readonly ItemType? itemType;
        public readonly BotWeaponRole role;
        public readonly bool needsLineOfSight;
        readonly int magicCost;
        readonly bool usesArrows;
        readonly bool needsSword;
        public readonly bool usedOnFrozen;
        readonly bool onlyAlongsideOtherAttack;
        // For weapons whose cost changes, i.e. the cane only costs magic to make a block, not split it
        readonly Func<Character, int>? getMagicCost;
        readonly Func<Character, BotHitZones> getZones;
        readonly Func<Character, Character, bool>? canUseOn;
        readonly Func<CharState, bool>? holdsAimDuring;

        public BotWeapon(
            ItemType? itemType,
            BotWeaponRole role,
            Func<Character, BotHitZones> getZones,
            bool needsLineOfSight = false,
            int magicCost = 0,
            bool usesArrows = false,
            bool needsSword = false,
            bool usedOnFrozen = false,
            bool onlyAlongsideOtherAttack = false,
            Func<Character, int>? getMagicCost = null,
            Func<Character, Character, bool>? canUseOn = null,
            Func<CharState, bool>? holdsAimDuring = null)
        {
            this.getMagicCost = getMagicCost;
            this.usedOnFrozen = usedOnFrozen;
            this.onlyAlongsideOtherAttack = onlyAlongsideOtherAttack;
            this.itemType = itemType;
            this.role = role;
            this.getZones = getZones;
            this.needsLineOfSight = needsLineOfSight;
            this.magicCost = magicCost;
            this.usesArrows = usesArrows;
            this.needsSword = needsSword;
            this.canUseOn = canUseOn;
            this.holdsAimDuring = holdsAimDuring;
        }

        // A stun or defense alone never finishes anyone, so it doesn't count as having a way to attack, and neither does one only used alongside another
        public bool dealsDamage => (role == BotWeaponRole.Melee || role == BotWeaponRole.Ranged) && !onlyAlongsideOtherAttack;
        public bool usesMagic => magicCost > 0;

        public BotHitZones GetZones(Character user)
        {
            return getZones(user);
        }

        // Whatever the target, i.e. has the arrows, magic, or the sword a medallion is cast with
        public bool CanUse(Character user)
        {
            if (needsSword && user.inventory.SwordLevel() == 0) return false;
            int cost = getMagicCost?.Invoke(user) ?? magicCost;
            return (!usesArrows || user.arrows.value > 0) && (cost == 0 || user.magic.value >= cost);
        }

        public bool CanUseOn(Character user, Character target)
        {
            if (target.charState is FrozenState && !usedOnFrozen) return false;
            return canUseOn?.Invoke(user, target) ?? true;
        }

        // For attacks that read the aim partway through, so the bot has to keep holding it after pressing
        public bool HoldsAimDuring(CharState state)
        {
            return holdsAimDuring?.Invoke(state) ?? false;
        }
    }
}
