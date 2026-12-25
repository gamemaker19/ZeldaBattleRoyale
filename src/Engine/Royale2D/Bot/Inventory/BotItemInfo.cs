namespace Royale2D
{
    public enum BotSlotReservation
    {
        None,
        HeartPiece,
        Melee
    }

    // Items in the same non-None line are upgrades of each other, ordered by tier
    public enum BotItemLine
    {
        None,
        Sword,
        Shield,
        Mail,
        Bow,
        Glove,
        Boomerang
    }

    // How a bot values an ItemType and how it competes for inventory slots. How bots attack with it is in BotWeapons
    public readonly struct BotItemInfo
    {
        public readonly int value;
        public readonly bool ignore;
        public readonly BotSlotReservation reservation;
        public readonly BotItemLine line;
        public readonly int tier;
        // Never dropped to make room once held
        public readonly bool neverEvict;
        readonly Func<Character, int>? valueFunc;

        // Holds the reserved melee slot. Not every melee weapon does: the lamp attacks in melee but doesn't fill the slot
        public bool isReservedMelee => reservation == BotSlotReservation.Melee;

        // valueFunc is for items whose worth depends on the bot's state, and replaces value when set
        public BotItemInfo(int value, BotSlotReservation reservation = BotSlotReservation.None, BotItemLine line = BotItemLine.None, int tier = 0, bool ignore = false, Func<Character, int>? valueFunc = null, bool neverEvict = false)
        {
            this.value = value;
            this.neverEvict = neverEvict;
            this.reservation = reservation;
            this.line = line;
            this.tier = tier;
            this.ignore = ignore;
            this.valueFunc = valueFunc;
        }

        public int GetValue(Character character)
        {
            return valueFunc?.Invoke(character) ?? value;
        }

        public bool Supersedes(BotItemInfo other)
        {
            return line != BotItemLine.None && line == other.line && tier > other.tier;
        }
    }
}
