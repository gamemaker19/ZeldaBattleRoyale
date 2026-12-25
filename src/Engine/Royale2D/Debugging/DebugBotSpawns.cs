using Shared;

namespace Royale2D
{
    public enum DebugSpawnLayout
    {
        // Where the quick start puts everyone (debugSpot, or the battle bus)
        QuickStart,
        // In pairs spread across lightworld, see PairwiseFightSpots
        PairwiseFightSpots,
        // Packed into a tight grid around the quick start spot, overlapping
        Crowd,
        // In a row going right from the quick start spot, far enough apart to see each one's overhead icons
        Row,
    }

    // Where bots spawn and what they start with, for the stress test templates (TemplatePairwiseFights, TemplateCrowdBrawl)
    public partial class Debug
    {
        public DebugSpawnLayout debugSpawnLayout;
        // Bots get these in spawn order, wrapping around. Slots in order like debugItems. Null leaves inventories alone
        public List<List<ItemType?>>? debugBotLoadouts;

        const int CrowdColumns = 10;
        // Pixels between neighbors, less than a character's width so they start overlapping
        const int CrowdSpacing = 4;

        const int RowSpacing = 40;

        // Walkable lightworld main section spots in DebugSpot format, at least ~48 tiles apart. Picked once from the navmesh's largest
        // connected area by farthest point sampling, so nothing searches for spots at runtime. Each is a navmesh node's top left
        // tile, and nodes are a walkable 2x2 tile block, so a pair's second bot spawns one tile right of the first
        public static readonly string[] PairwiseFightSpots =
        [
            "308,275,main", "16,158,main", "489,24,main", "89,487,main", "476,498,main",
            "243,26,main", "278,492,main", "495,299,main", "150,321,main", "375,133,main",
            "177,173,main", "410,384,main", "483,180,main", "268,381,main", "371,23,main",
            "139,12,main", "184,442,main", "276,155,main", "409,255,main", "362,471,main",
            "496,415,main", "170,90,main", "223,281,main", "309,82,main", "93,180,main",
            "450,109,main", "336,353,main", "331,208,main", "143,235,main", "191,370,main",
            "308,15,main", "208,500,main", "309,425,main", "411,181,main", "249,208,main",
            "490,239,main", "368,297,main", "417,491,main", "418,57,main", "253,104,main",
            "154,492,main", "444,429,main", "235,423,main", "276,316,main", "186,41,main",
            "499,124,main", "501,349,main", "420,335,main", "361,86,main", "446,295,main",
        ];

        // Bots get these in order, wrapping around, so a pair's two bots have different ones. Slots in order like debugItems
        public static readonly List<List<ItemType?>> DefaultPairwiseFightLoadouts =
        [
            [ItemType.sword1],
            [ItemType.bow],
            [ItemType.sword2, ItemType.shield2],
            [ItemType.bombs],
            [ItemType.firerod],
            [ItemType.icerod],
            [ItemType.hammer],
            [ItemType.boomerang],
            [ItemType.hookshot, ItemType.sword1],
            [ItemType.caneOfSomaria],
            [ItemType.caneOfBryana],
            [ItemType.sword1, ItemType.powder],
            [ItemType.sword1, ItemType.lamp],
            [ItemType.sword3, ItemType.shield3],
            [ItemType.silverBow],
            [ItemType.magicBoomerang],
            [ItemType.sword1, ItemType.ether],
            [ItemType.sword1, ItemType.bombos],
            [ItemType.sword1, ItemType.quake],
            [ItemType.superBomb],
        ];

        // Every bot the same, so runs are predictable. Golden swords kill quickly, and each death drops all 5 as field items
        public static readonly List<List<ItemType?>> CrowdBrawlLoadouts =
        [
            [ItemType.sword4, ItemType.sword4, ItemType.sword4, ItemType.sword4, ItemType.sword4],
        ];

        // spawnIndex counts characters in spawn order, spectators excluded
        public void ApplyDebugBotSpawn(Character character, int spawnIndex)
        {
            switch (debugSpawnLayout)
            {
                case DebugSpawnLayout.PairwiseFightSpots:
                    // Characters past the spots' capacity reuse them from the start
                    ParseDebugSpot(PairwiseFightSpots[spawnIndex / 2 % PairwiseFightSpots.Length], out string sectionName, out IntPoint pos);
                    if (character.section.name != sectionName)
                    {
                        throw new InvalidOperationException($"Pairwise fight spots must be in the section characters spawn in ({character.section.name}), not {sectionName}");
                    }
                    SetDebugSpawnPos(character, pos.ToFdPoint().AddXY(spawnIndex % 2 * 8, 0));
                    break;
                case DebugSpawnLayout.Crowd:
                    int halfWidth = (CrowdColumns - 1) * CrowdSpacing / 2;
                    int column = spawnIndex % CrowdColumns;
                    int row = spawnIndex / CrowdColumns;
                    SetDebugSpawnPos(character, quickStartPos.ToFdPoint().AddXY(column * CrowdSpacing - halfWidth, row * CrowdSpacing - halfWidth));
                    break;
                case DebugSpawnLayout.Row:
                    SetDebugSpawnPos(character, quickStartPos.ToFdPoint().AddXY(spawnIndex * RowSpacing, 0));
                    break;
            }

            if (debugBotLoadouts != null && debugBotLoadouts.Count > 0)
            {
                SetDebugInventory(character, debugBotLoadouts[spawnIndex % debugBotLoadouts.Count]);
            }
        }

        static void SetDebugSpawnPos(Character character, FdPoint pos)
        {
            character.pos = pos;
            character.battleBusData.dropPos = pos;
        }

        // Slots in order, null is an empty slot. Stackable items start with a quantity of 99, like debug start items
        public static void SetDebugInventory(Character character, List<ItemType?> items)
        {
            // Indexer reassignment only, see the threading note on Inventory.items
            for (int i = 0; i < character.inventory.items.Count; i++)
            {
                ItemType? itemType = i < items.Count ? items[i] : null;
                character.inventory.items[i] = itemType == null ? null : TrainingMode.CreateFullInventoryItem(itemType.Value);
            }
            character.inventory.selectedItemIndex = 0;
            character.inventory.StopItemGet();
        }
    }
}
