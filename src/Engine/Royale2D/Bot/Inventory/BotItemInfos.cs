namespace Royale2D
{
    public static class BotItemInfos
    {
        const int LampMaxValue = 30;
        public const int HeartContainerHealBonus = 55;

        static readonly BotItemInfo[] infos = Build();

        public static BotItemInfo Get(ItemType itemType)
        {
            return infos[(int)itemType];
        }

        static BotItemInfo[] Build()
        {
            BotItemInfo[] table = new BotItemInfo[Enum.GetValues<ItemType>().Length];
            // Anything not listed below is not used by bots yet, so they leave it alone
            Array.Fill(table, new BotItemInfo(0, ignore: true));

            table[(int)ItemType.triforce] = new(140);

            // sword2-4 are all the master sword (it levels up with kills), the most valuable item when the triforce is off
            table[(int)ItemType.sword4] = new(130, BotSlotReservation.Melee, line: BotItemLine.Sword, tier: 4);
            table[(int)ItemType.sword3] = new(120, BotSlotReservation.Melee, line: BotItemLine.Sword, tier: 3);
            table[(int)ItemType.sword2] = new(110, BotSlotReservation.Melee, line: BotItemLine.Sword, tier: 2);
            table[(int)ItemType.sword1] = new(25, BotSlotReservation.Melee, line: BotItemLine.Sword, tier: 1);
            table[(int)ItemType.hammer] = new(75, BotSlotReservation.Melee);

            table[(int)ItemType.silverBow] = new(85, line: BotItemLine.Bow, tier: 2);
            table[(int)ItemType.bow] = new(70, line: BotItemLine.Bow, tier: 1);
            table[(int)ItemType.lamp] = new(LampMaxValue, valueFunc: GetLampValue);
            table[(int)ItemType.magicBoomerang] = new(45, line: BotItemLine.Boomerang, tier: 2);
            table[(int)ItemType.boomerang] = new(35, line: BotItemLine.Boomerang, tier: 1);
            table[(int)ItemType.firerod] = new(70);
            table[(int)ItemType.icerod] = new(55);
            table[(int)ItemType.hookshot] = new(30);
            table[(int)ItemType.powder] = new(30);
            table[(int)ItemType.bombs] = new(30);
            table[(int)ItemType.superBomb] = new(45);
            table[(int)ItemType.magicMirror] = new(30);
            table[(int)ItemType.cape] = new(40);
            table[(int)ItemType.caneOfSomaria] = new(60);
            table[(int)ItemType.caneOfBryana] = new(65);
            table[(int)ItemType.bombos] = new(60);
            table[(int)ItemType.quake] = new(50);
            table[(int)ItemType.ether] = new(50);

            table[(int)ItemType.heartContainer] = new(40, valueFunc: GetHeartContainerValue);
            table[(int)ItemType.heartPiece] = new(65, BotSlotReservation.HeartPiece);

            table[(int)ItemType.bottledFairy] = new(90);
            table[(int)ItemType.bottledBee] = new(45);
            table[(int)ItemType.bottledFish] = new(20, valueFunc: GetBottledFishValue);
            table[(int)ItemType.bottledCookedFish] = new(25, valueFunc: GetBottledCookedFishValue);
            table[(int)ItemType.bluePotion] = new(50, valueFunc: GetBluePotionValue);
            table[(int)ItemType.redPotion] = new(40, valueFunc: GetRedPotionValue);
            table[(int)ItemType.greenPotion] = new(15, valueFunc: GetGreenPotionValue);

            table[(int)ItemType.redMail] = new(50, line: BotItemLine.Mail, tier: 3);
            table[(int)ItemType.blueMail] = new(40, line: BotItemLine.Mail, tier: 2);
            table[(int)ItemType.shield3] = new(40, line: BotItemLine.Shield, tier: 3);
            table[(int)ItemType.shield2] = new(35, line: BotItemLine.Shield, tier: 2);
            table[(int)ItemType.shield1] = new(20, line: BotItemLine.Shield, tier: 1);

            table[(int)ItemType.moonPearl] = new(80, valueFunc: GetMoonPearlValue);
            table[(int)ItemType.greenPendant] = new(40);
            // Never dropped, since a bot that swam somewhere (i.e. an island or a cave behind a waterfall) may only get back out by swimming
            table[(int)ItemType.flippers] = new(20, neverEvict: true);
            table[(int)ItemType.pegasusBoots] = new(20);
            table[(int)ItemType.shovel] = new(25);
            table[(int)ItemType.mushroom] = new(20);
            table[(int)ItemType.bookOfMudora] = new(15, valueFunc: GetBookOfMudoraValue);
            table[(int)ItemType.titansMitt] = new(25, line: BotItemLine.Glove, tier: 2);
            table[(int)ItemType.powerGlove] = new(20, line: BotItemLine.Glove, tier: 1);

            table[(int)ItemType.arrows30] = new(10);
            table[(int)ItemType.arrows10] = new(8);
            table[(int)ItemType.rupees300] = new(8);
            table[(int)ItemType.rupees100] = new(6);
            table[(int)ItemType.rupees50] = new(5);
            table[(int)ItemType.rupees20] = new(4);
            table[(int)ItemType.redRupee] = new(3);
            table[(int)ItemType.blueRupee] = new(2);
            table[(int)ItemType.greenRupee] = new(1);

            return table;
        }

        // Scales with the bot's magic, and is worth nothing once it can't afford a swing
        static int GetLampValue(Character character)
        {
            int magic = character.magic.value;
            if (magic < LampState.MagicCost)
            {
                return 0;
            }

            return Math.Max(1, LampMaxValue * magic / Math.Max(1, character.magic.maxValue));
        }

        // The max health a container adds matters less the more of it there already is. Holding more than the max hearts cap uses
        // makes every one free to toss, so they go first. A container that would heal on pickup is worth HeartContainerHealBonus on top
        static int GetHeartContainerValue(Character character)
        {
            if (character.inventory.HasSurplusHeartContainers()) return 1;
            return Math.Max(10, 40 - 5 * character.inventory.CountHeartContainers());
        }

        // Potions are worth more to a bot that's low on what they refill
        static int GetRedPotionValue(Character character)
        {
            return IsLowOnHealth(character) ? 90 : 40;
        }

        static int GetBottledFishValue(Character character)
        {
            return IsLowOnHealth(character) ? 40 : 20;
        }

        static int GetBottledCookedFishValue(Character character)
        {
            return IsLowOnHealth(character) ? 50 : 25;
        }

        // Only read by bots whose attacks all run on magic (see ReadBookBN)
        static int GetBookOfMudoraValue(Character character)
        {
            return UsesMagic(character) ? 15 : 5;
        }

        static int GetGreenPotionValue(Character character)
        {
            if (!UsesMagic(character)) return 15;
            return IsLowOnMagic(character) ? 70 : 30;
        }

        static int GetBluePotionValue(Character character)
        {
            return IsLowOnHealth(character) || IsLowOnMagic(character) ? 95 : 50;
        }

        // Moon pearl mode runs on pearl time, so a pearl matters more there. Picking one up when low is weighted on top in
        // BotInventoryManager.GetPickupScore, so a held pearl running out never counts as worth more
        static int GetMoonPearlValue(Character character)
        {
            return character.world.IsMoonPearlMode() ? 100 : 80;
        }

        const int LowMoonPearlSeconds = 40;

        public static bool IsLowOnMoonPearl(Character character)
        {
            int slot = character.inventory.GetFirstItemSlot(ItemType.moonPearl);
            return slot == -1 || character.inventory.items[slot]!.quantity < LowMoonPearlSeconds;
        }

        // Low enough that a pearl comes before a fight
        const int CriticalMoonPearlSeconds = 15;

        public static bool IsCriticallyLowOnMoonPearl(Character character)
        {
            int slot = character.inventory.GetFirstItemSlot(ItemType.moonPearl);
            return slot != -1 && character.inventory.items[slot]!.quantity < CriticalMoonPearlSeconds;
        }

        public static bool IsLowOnHealth(Character character)
        {
            return character.health.value <= character.health.maxValue / 2;
        }

        // Only counts if the bot holds something that runs on magic, otherwise refilling it does nothing for it
        public static bool IsLowOnMagic(Character character)
        {
            return character.magic.value <= character.magic.maxValue / 4 && UsesMagic(character);
        }

        public static bool UsesMagic(Character character)
        {
            for (int i = 0; i < character.inventory.items.Count; i++)
            {
                InventoryItem? item = character.inventory.items[i];
                if (item != null && BotWeapons.Get(item.itemType)?.usesMagic == true)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
