namespace Royale2D
{
    public class Item
    {
        public ItemType itemType;
        public int spriteIndex;
        public int shopSpriteIndex;
        // hud_item frame, for items whose field_item and hud_item frames differ
        public int hudSpriteIndex;
        public bool usesQuantity;
        public int maxQuantity = 1;
        public bool immediate;
        public string name = "";
        // Shown in the help box of the inventory and spawn item menus. Kept short (up to 3 lines), matching the website's item index cards
        public string description = "";
        public Action<Character>? useAction;
        // Shown instead of using the item, and nothing is consumed, i.e. healing at full health
        public Func<Character, string?>? getUseError;
        public ItemType? itemToBecome;
        public int startQuantity = 1;
        public int chestArrows;
        // Whether a field item of this shows its quantity when it's just 1
        public bool showSingleQuantity;
        // Works without being selected, so it gets the passive inventory slot first. Empty bottles aren't, since the net turns them into usable items
        public bool isPassive;
        // What this comes back as when tossed into an upgrade zone. Null comes back unchanged
        public ItemType? upgradeZoneItem;
        // What this turns into on the ground when sprayed with magic powder. Null isn't affected
        public ItemType? powderItem;
        // Can be used in helpless form, which blocks every other item
        public bool usableAsBunny;
        // Only used once the item key is held for a moment, which any hit interrupts
        public bool holdToUse;

        public Item(ItemType itemType, int spriteIndex, string name, bool usesQuantity = false, int maxQuantity = 1, bool immediate = false, Action<Character>? useAction = null, ItemType? itemToBecome = null, int? shopSpriteIndex = null, int startQuantity = 1, int chestArrows = 0, bool showSingleQuantity = true, Func<Character, string?>? getUseError = null, int? hudSpriteIndex = null, bool isPassive = false, ItemType? upgradeZoneItem = null, ItemType? powderItem = null, bool usableAsBunny = false, bool holdToUse = false)
        {
            this.usableAsBunny = usableAsBunny;
            this.holdToUse = holdToUse;
            this.showSingleQuantity = showSingleQuantity;
            this.startQuantity = startQuantity;
            this.chestArrows = chestArrows;
            this.itemType = itemType;
            this.spriteIndex = spriteIndex;
            this.name = name;
            this.usesQuantity = usesQuantity;
            this.maxQuantity = maxQuantity;
            this.immediate = immediate;
            this.useAction = useAction;
            this.getUseError = getUseError;
            this.itemToBecome = itemToBecome;
            this.shopSpriteIndex = shopSpriteIndex ?? spriteIndex;
            this.hudSpriteIndex = hudSpriteIndex ?? spriteIndex;
            this.isPassive = isPassive;
            this.upgradeZoneItem = upgradeZoneItem;
            this.powderItem = powderItem;
        }
    }
}
