namespace Royale2D
{
    public class InventoryItem
    {
        public ItemType itemType;
        public int quantity = 1;
        // Granted on first collection only, so dropping and re-collecting can't farm them
        public int bundledArrows;
        public int kills;   // Only used by the master sword, see MasterSwordTracker
        public bool foundOnMap;     // Only used by the triforce, to tell the one from loot apart from spawn items
        // Only used by heart containers, which only heal their first holder
        public bool lootClaimed;
        public bool birdActive;     // Only used by the flute
        public bool compassPointsToLoot;    // Only used by the compass, which otherwise points to chests

        public Item item => Items.items[itemType];

        public InventoryItem(ItemType itemType, int? count = null)
        {
            this.itemType = itemType;
            this.quantity = count ?? item.startQuantity;
        }
    }
}
