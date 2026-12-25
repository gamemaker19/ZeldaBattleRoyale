namespace Royale2D
{
    public static class Items
    {
        public static Dictionary<ItemType, Item> items = new Dictionary<ItemType, Item>();
        // Explicitly ordered for RNG picks, since Dictionary enumeration order isn't guaranteed and would desync if it ever differed
        public static List<Item> orderedItems = [];

        // Items shown in item switch and spawn item pickers. Green mail is what everyone already wears, and minigame prize only rupees
        // aren't worth switching or picking. Immediate ones (rupees, arrows) are granted at spawn instead of taking a slot
        public static List<Item> GetPoolItems(Shared.GameModeSettings settings)
        {
            return orderedItems
                .Where(item => item.itemType != ItemType.greenMail && !IsMinigamePrizeRupee(item.itemType))
                .OrderBy(item => GetPoolSortKey(item.itemType))
                .ToList();
        }

        // A few single items moved so groups (pendants, bows, canes, bottles) don't wrap rows in the 10 wide spawn item grid
        static int GetPoolSortKey(ItemType itemType)
        {
            ItemType? placeBefore = itemType switch
            {
                ItemType.pegasusBoots => ItemType.greenPendant,
                ItemType.hookshot => ItemType.bow,
                ItemType.cape => ItemType.caneOfSomaria,
                ItemType.bookOfMudora => ItemType.greenRupee,
                _ => null
            };
            return placeBefore is ItemType before ? (int)before * 2 - 1 : (int)itemType * 2;
        }

        // Rupees only won from minigames like the chest and gambling games, and not in the rarity chart
        static bool IsMinigamePrizeRupee(ItemType itemType)
        {
            return itemType is ItemType.greenRupee or ItemType.blueRupee or ItemType.rupees20 or ItemType.rupees300;
        }

        // Player choice picks, by humans or the bot randomizer, also leave out items the item switch turns off or the rarity limit excludes.
        // Fixed spawn items don't
        public static List<Item> GetPlayerChoiceItems(Shared.GameModeSettings settings)
        {
            // Heart items do nothing when everyone spawns at max hearts
            bool atMaxHearts = settings.GetClampedStartHearts() >= settings.GetClampedMaxHearts();
            return GetPoolItems(settings)
                .Where(item => IsPlayerChoiceAllowed(settings, ItemRarityChart.GetFrequency(settings, item.itemType)))
                .Where(item => !atMaxHearts || (item.itemType != ItemType.heartContainer && item.itemType != ItemType.heartPiece))
                .ToList();
        }

        // Turned off in the item switch, not just absent by default. Nothing should transform an item into, or create, one that's
        // switched off. Default master sword mode hides and ignores master sword overrides, since those
        // swords come from the pedestal and its upgrades, so a stale one left over from Randomized doesn't count. Its upgrade setting decides instead
        public static bool IsSwitchedOff(Shared.GameModeSettings settings, ItemType itemType)
        {
            if (settings.masterSwordMode == Shared.MasterSwordMode.Disabled && ItemRarityChart.IsMasterSword(itemType)) return true;
            if (settings.masterSwordMode == Shared.MasterSwordMode.Default && ItemRarityChart.IsMasterSword(itemType))
            {
                return itemType switch
                {
                    ItemType.sword3 => settings.masterSwordUpgrade == Shared.MasterSwordUpgrade.Disabled,
                    ItemType.sword4 => settings.masterSwordUpgrade != Shared.MasterSwordUpgrade.Default,
                    _ => false
                };
            }
            return settings.GetItemFrequencyOverride(itemType) == Shared.ItemFrequency.Off;
        }

        // For items the map itself places or sells. Spawn only ones can still be made mid-match, but not found lying around or in shops
        public static bool CanBePlacedOnMap(Shared.GameModeSettings settings, ItemType itemType)
        {
            return !IsSwitchedOff(settings, itemType) && ItemRarityChart.GetFrequency(settings, itemType) != Shared.ItemFrequency.SpawnOnly;
        }

        static bool IsPlayerChoiceAllowed(Shared.GameModeSettings settings, Shared.ItemFrequency frequency)
        {
            if (frequency == Shared.ItemFrequency.SpawnOnly) return true;
            if (frequency == Shared.ItemFrequency.Off) return false;
            return settings.rarityLimit == Shared.RarityLimit.None || (int)frequency <= (int)settings.rarityLimit;
        }

        public static void Init()
        {
            items[ItemType.sword1] = new Item(ItemType.sword1, 0, "Fighter's Sword", useAction: (c) => c.ChangeState(new SwordSwingState(c, ItemType.sword1)), isPassive: true, powderItem: PlaytestFlags.PowderSwapsSwordAndShield ? ItemType.shield1 : null);
            items[ItemType.sword2] = new Item(ItemType.sword2, 1, "Master Sword", useAction: (c) => c.ChangeState(new SwordSwingState(c, ItemType.sword2)), isPassive: true);
            items[ItemType.sword3] = new Item(ItemType.sword3, 2, "Tempered Sword", useAction: (c) => c.ChangeState(new SwordSwingState(c, ItemType.sword3)), isPassive: true, upgradeZoneItem: ItemType.sword4);
            items[ItemType.sword4] = new Item(ItemType.sword4, 3, "Golden Sword", useAction: (c) => c.ChangeState(new SwordSwingState(c, ItemType.sword4)), isPassive: true);
            items[ItemType.shield1] = new Item(ItemType.shield1, 4, "Fighter's Shield", useAction: (c) => c.ChangeState(new UseShieldState(c, ItemType.shield1)), upgradeZoneItem: ItemType.shield2, powderItem: PlaytestFlags.PowderSwapsSwordAndShield ? ItemType.sword1 : null);
            items[ItemType.shield2] = new Item(ItemType.shield2, 5, "Magic Shield", useAction: (c) => c.ChangeState(new UseShieldState(c, ItemType.shield2)));
            items[ItemType.shield3] = new Item(ItemType.shield3, 6, "Mirror Shield", useAction: (c) => c.ChangeState(new UseShieldState(c, ItemType.shield3)));
            items[ItemType.greenMail] = new Item(ItemType.greenMail, 7, "Green Mail", isPassive: true);
            items[ItemType.blueMail] = new Item(ItemType.blueMail, 8, "Blue Mail", isPassive: true, upgradeZoneItem: ItemType.redMail);
            items[ItemType.redMail] = new Item(ItemType.redMail, 9, "Red Mail", isPassive: true);
            items[ItemType.greenPendant] = new Item(ItemType.greenPendant, 45, "Pendant of Courage", isPassive: true);
            items[ItemType.bluePendant] = new Item(ItemType.bluePendant, 46, "Pendant of Wisdom", isPassive: true);
            items[ItemType.redPendant] = new Item(ItemType.redPendant, 47, "Pendant of Power", isPassive: true);
            items[ItemType.powerGlove] = new Item(ItemType.powerGlove, 11, "Power Glove", isPassive: true, upgradeZoneItem: ItemType.titansMitt);
            items[ItemType.titansMitt] = new Item(ItemType.titansMitt, 12, "Titan's Mitt", isPassive: true);
            items[ItemType.flippers] = new Item(ItemType.flippers, 13, "Flippers", isPassive: true);
            items[ItemType.moonPearl] = new Item(ItemType.moonPearl, 14, "Moon Pearl", true, 10, startQuantity: 10);
            items[ItemType.pegasusBoots] = new Item(ItemType.pegasusBoots, 10, "Pegasus Boots", isPassive: true);
            items[ItemType.bombs] = new Item(ItemType.bombs, 20, "Bombs", true, 30, useAction: Bomb.OnUseBomb, startQuantity: 10, getUseError: Bomb.GetBombUseError);
            items[ItemType.superBomb] = new Item(ItemType.superBomb, 63, "Super Bomb", true, 3, showSingleQuantity: false, useAction: Bomb.OnUseSuperBomb, getUseError: Bomb.GetBombUseError, hudSpriteIndex: 68);
            items[ItemType.bow] = new Item(ItemType.bow, 16, "Bow", useAction: (c) => c.ChangeState(new BowState(c, false)), chestArrows: 5, upgradeZoneItem: ItemType.silverBow);
            items[ItemType.silverBow] = new Item(ItemType.silverBow, 17, "Silver Bow", useAction: (c) => c.ChangeState(new BowState(c, true)), chestArrows: 5);
            items[ItemType.boomerang] = new Item(ItemType.boomerang, 18, "Boomerang", useAction: (c) => c.ChangeState(new BoomerangState(c, false)), upgradeZoneItem: ItemType.magicBoomerang);
            items[ItemType.magicBoomerang] = new Item(ItemType.magicBoomerang, 19, "Magic Boomerang", useAction: (c) => c.ChangeState(new BoomerangState(c, true)));
            items[ItemType.hookshot] = new Item(ItemType.hookshot, 21, "Hookshot", useAction: (c) => c.ChangeState(new HookshotState(c)));
            items[ItemType.firerod] = new Item(ItemType.firerod, 23, "Fire Rod", useAction: (c) => c.ChangeState(new FireRodState(c)), powderItem: ItemType.icerod);
            items[ItemType.icerod] = new Item(ItemType.icerod, 24, "Ice Rod", useAction: (c) => c.ChangeState(new IceRodState(c)), powderItem: ItemType.firerod);
            items[ItemType.hammer] = new Item(ItemType.hammer, 29, "Hammer", useAction: (c) => c.ChangeState(new HammerState(c)));
            items[ItemType.net] = new Item(ItemType.net, 32, "Net", useAction: (c) => c.ChangeState(new BugNetState(c)));
            items[ItemType.lamp] = new Item(ItemType.lamp, 28, "Lamp", useAction: (c) => c.ChangeState(new LampState(c)));
            items[ItemType.caneOfSomaria] = new Item(ItemType.caneOfSomaria, 34, "Cane of Somaria", useAction: (c) => c.ChangeState(new CaneOfSomariaState(c)));
            items[ItemType.caneOfBryana] = new Item(ItemType.caneOfBryana, 35, "Cane of Bryana", useAction: CaneOfBryanaState.OnUse);
            items[ItemType.cape] = new Item(ItemType.cape, 36, "Cape", useAction: CapeState.OnUse);
            items[ItemType.powder] = new Item(ItemType.powder, 38, "Magic Powder", useAction: (c) => c.ChangeState(new MagicPowderState(c)));
            items[ItemType.mushroom] = new Item(ItemType.mushroom, 22, "Mushroom", true, 3, showSingleQuantity: false, useAction: UseMushroom, usableAsBunny: true);
            items[ItemType.ether] = new Item(ItemType.ether, 25, "Ether", useAction: (c) => c.ChangeState(new EtherState(c)), powderItem: ItemType.quake);
            items[ItemType.quake] = new Item(ItemType.quake, 26, "Quake", useAction: (c) => c.ChangeState(new QuakeState(c)), powderItem: ItemType.ether);
            items[ItemType.bombos] = new Item(ItemType.bombos, 27, "Bombos", useAction: (c) => c.ChangeState(new BombosState(c)));
            items[ItemType.emptyBottle] = new Item(ItemType.emptyBottle, 39, "Empty Bottle", upgradeZoneItem: ItemType.greenPotion);
            items[ItemType.bottledFairy] = new Item(ItemType.bottledFairy, 40, "Bottled Fairy", itemToBecome: ItemType.emptyBottle, useAction: Fairy.OnUseBottledFairy, powderItem: ItemType.bottledBee);
            items[ItemType.bottledBee] = new Item(ItemType.bottledBee, 44, "Bottled Bee", itemToBecome: ItemType.emptyBottle, useAction: Bee.OnUseBottledBee);
            items[ItemType.bottledFish] = new Item(ItemType.bottledFish, 66, "Bottled Fish", itemToBecome: ItemType.emptyBottle, useAction: UseBottledFish, getUseError: GetHealUseError, usableAsBunny: true, hudSpriteIndex: 72, holdToUse: true);
            items[ItemType.bottledCookedFish] = new Item(ItemType.bottledCookedFish, 67, "Bottled Fish (Cooked)", itemToBecome: ItemType.emptyBottle, useAction: UseBottledCookedFish, getUseError: GetHealUseError, usableAsBunny: true, hudSpriteIndex: 73, holdToUse: true);
            items[ItemType.greenPotion] = new Item(ItemType.greenPotion, 41, "Green Potion", shopSpriteIndex: 58, itemToBecome: ItemType.emptyBottle, useAction: (c) => c.ChangeState(new PotionState(c, true, false)), getUseError: c => GetPotionUseError(c, true, false));
            items[ItemType.redPotion] = new Item(ItemType.redPotion, 42, "Red Potion", shopSpriteIndex: 57, itemToBecome: ItemType.emptyBottle, useAction: (c) => c.ChangeState(new PotionState(c, false, true)), getUseError: c => GetPotionUseError(c, false, true), powderItem: ItemType.greenPotion);
            items[ItemType.bluePotion] = new Item(ItemType.bluePotion, 43, "Blue Potion", shopSpriteIndex: 59, itemToBecome: ItemType.emptyBottle, useAction: (c) => c.ChangeState(new PotionState(c, true, true)), getUseError: c => GetPotionUseError(c, true, true));
            items[ItemType.flute] = new Item(ItemType.flute, 31, "Flute", useAction: (c) => c.ChangeState(new FluteState(c, c.inventory.selectedItem!)));
            items[ItemType.shovel] = new Item(ItemType.shovel, 30, "Shovel", useAction: (c) => c.ChangeState(new ShovelState(c)));
            items[ItemType.magicMirror] = new Item(ItemType.magicMirror, 37, "Magic Mirror", useAction: (c) => c.ChangeState(new MagicMirrorState(c)), usableAsBunny: true);
            items[ItemType.compass] = new Item(ItemType.compass, 65, "Compass", useAction: CompassTracker.OnUseCompass, hudSpriteIndex: 70);
            items[ItemType.bookOfMudora] = new Item(ItemType.bookOfMudora, 33, "Book of Mudora", useAction: (c) => c.ChangeState(new ReadBookState(c)));
            items[ItemType.heartPiece] = new Item(ItemType.heartPiece, 48, "Heart Piece", true, 400, showSingleQuantity: false, useAction: UseHeartPiece, getUseError: GetHealUseError, usableAsBunny: true, holdToUse: true);
            items[ItemType.heartContainer] = new Item(ItemType.heartContainer, 49, "Heart Container", isPassive: true);
            items[ItemType.greenRupee] = new Item(ItemType.greenRupee, 62, "Green Rupee", false, 1, true, hudSpriteIndex: 60);
            items[ItemType.blueRupee] = new Item(ItemType.blueRupee, 50, "Blue Rupee", false, 1, true, hudSpriteIndex: 61);
            items[ItemType.redRupee] = new Item(ItemType.redRupee, 51, "Red Rupee", false, 1, true, hudSpriteIndex: 62);
            items[ItemType.rupees20] = new Item(ItemType.rupees20, 60, "20 Rupees", false, 1, true);
            items[ItemType.rupees50] = new Item(ItemType.rupees50, 61, "50 Rupees", false, 1, true, hudSpriteIndex: 63);
            items[ItemType.rupees100] = new Item(ItemType.rupees100, 53, "100 Rupees", false, 1, true, hudSpriteIndex: 64);
            items[ItemType.rupees300] = new Item(ItemType.rupees300, 54, "300 Rupees", false, 1, true, hudSpriteIndex: 65);
            items[ItemType.arrows10] = new Item(ItemType.arrows10, 55, "10 Arrows", false, 1, true, hudSpriteIndex: 66);
            items[ItemType.arrows30] = new Item(ItemType.arrows30, 56, "30 Arrows", false, 1, true, hudSpriteIndex: 67);
            // (CUT FROM FINAL GAME) - with Roll off, a passive item that lets its holder roll anyway
            //items[ItemType.rollScroll] = new Item(ItemType.rollScroll, 68, "Roll Scroll", isPassive: true, hudSpriteIndex: 74);
            items[ItemType.triforce] = new Item(ItemType.triforce, 64, "Triforce", isPassive: true, hudSpriteIndex: 69);
            SetDescriptions();

            orderedItems = items.Values.OrderBy(item => item.itemType).ToList();

            ItemRarityChart.main.Init();
            ShopWares.main.Init();
        }

        // Rupees and arrows are collected immediately and green mail is never given out, so they never sit in the inventory and need none
        static void SetDescriptions()
        {
            items[ItemType.sword1].description = "The basic sword.";
            items[ItemType.sword2].description = "The Blade of Evil's Bane. Shoots beams at full health.";
            items[ItemType.sword3].description = "A stronger, upgraded Master Sword.";
            items[ItemType.sword4].description = "The strongest, fully-upgraded Master Sword.";
            items[ItemType.shield1].description = "A basic shield that blocks ordinary attacks and projectiles.";
            items[ItemType.shield2].description = "An improved shield that also blocks magic projectiles.";
            items[ItemType.shield3].description = "The best shield. Reflects magic projectiles back at the caster!";
            items[ItemType.blueMail].description = "Reduces damage received by half a heart.";
            items[ItemType.redMail].description = "The strongest mail. Reduces damage received by one heart.";
            items[ItemType.greenPendant].description = "Reduces stun, freeze and hurt effects.";
            items[ItemType.bluePendant].description = "See enemy health and magic.";
            items[ItemType.redPendant].description = "Grants the Hurricane Spin ability.";
            items[ItemType.powerGlove].description = "Lift gray rocks.";
            items[ItemType.titansMitt].description = "A better Power Glove. Lift gray and black rocks.";
            items[ItemType.flippers].description = "Swim in deep water.";
            items[ItemType.moonPearl].description = "Shields you from the Twilight while it lasts.";
            items[ItemType.pegasusBoots].description = "Dash at high speed. Dash into rock piles to break them.";
            items[ItemType.bombs].description = "Damage enemies or open cracked walls.";
            items[ItemType.superBomb].description = "A big bomb that deals more damage and can destroy more things.";
            items[ItemType.bow].description = "Fire arrows from a distance.";
            items[ItemType.silverBow].description = "Fire stronger silver arrows.";
            items[ItemType.boomerang].description = "Stun enemies or grab pickups from afar.";
            items[ItemType.magicBoomerang].description = "A faster, farther-flying boomerang.";
            items[ItemType.hookshot].description = "Pull yourself to things or pull things to you. Stun enemies.";
            items[ItemType.firerod].description = "Shoot fireballs.";
            items[ItemType.icerod].description = "Shoot freezing ice.";
            items[ItemType.hammer].description = "Powerful melee weapon. Can also pound stakes.";
            items[ItemType.net].description = "Catch bees, fairies and fish in empty bottles.";
            items[ItemType.lamp].description = "Damage foes with fire at close range.";
            items[ItemType.caneOfSomaria].description = "Create blocks.";
            items[ItemType.caneOfBryana].description = "Surround yourself with a protective barrier.";
            items[ItemType.cape].description = "Turn invisible.";
            items[ItemType.powder].description = "Sprinkle it to transform things.";
            items[ItemType.mushroom].description = "Eat it to transform into a helpless form. If already transformed, restores you back.";
            items[ItemType.ether].description = "Cast a spell that calls down an icy storm.";
            items[ItemType.quake].description = "Cast a spell that shakes the ground and shocks enemies.";
            items[ItemType.bombos].description = "Cast a spell that summons fiery blasts.";
            items[ItemType.emptyBottle].description = "Holds potions, fairies, bees and fish.";
            items[ItemType.bottledFairy].description = "A fairy saved for later. Revives you on death.";
            items[ItemType.bottledBee].description = "A bee saved for later. Unleash it to sting foes!";
            items[ItemType.bottledFish].description = "A deliciously fresh catch. Eat it to restore half a heart.";
            items[ItemType.bottledCookedFish].description = "A fish cooked to perfection. Eat it to restore one heart.";
            items[ItemType.greenPotion].description = "Restores magic.";
            items[ItemType.redPotion].description = "Restores health.";
            items[ItemType.bluePotion].description = "Restores health and magic.";
            items[ItemType.flute].description = "Call a bird to fly you across the map.";
            items[ItemType.shovel].description = "Dig for buried treasure.";
            items[ItemType.magicMirror].description = "Warp away to safety.";
            items[ItemType.compass].description = "Reveals unopened chests and dropped loot and leads to ones nearby.";
            items[ItemType.bookOfMudora].description = "Read a random tip. Each page read refills a little magic.";
            items[ItemType.heartPiece].description = "Collect 4 in your inventory for one Heart Container.";
            items[ItemType.heartContainer].description = "Raises your max health by 1 heart while held.";
            //items[ItemType.rollScroll].description = "Grants the forbidden technique of rolling.";
            items[ItemType.triforce].description = "The Golden Power. The ultimate treasure.";
        }

        public static readonly int HeartPieceHeal = Damager.GetDamageFromStr("0.5");
        public static readonly int BottledFishHeal = Damager.GetDamageFromStr("0.5");
        public static readonly int BottledCookedFishHeal = Damager.GetDamageFromStr("1");

        static void UseHeartPiece(Character character)
        {
            character.PlaySound("heart");
            character.health.AddOverTime(HeartPieceHeal, showHealGlow: true);
        }

        static void UseBottledFish(Character character)
        {
            UseFishHeal(character, BottledFishHeal);
        }

        static void UseBottledCookedFish(Character character)
        {
            UseFishHeal(character, BottledCookedFishHeal);
        }

        // Heals at once, like a recovery heart
        static void UseFishHeal(Character character, int amount)
        {
            character.PlaySound("heart");
            character.health.AddImmediate(amount);
        }

        const int MushroomFrames = 60 * 5;

        // Turning back grants protection from transforming, which another mushroom ends
        static void UseMushroom(Character character)
        {
            character.PlaySound("mushroom");
            BunnyComponent bunny = character.bunnyComponent;
            if (bunny.isBunny)
            {
                bunny.Unbunnify();
                bunny.transformProtectionTime = MushroomFrames;
            }
            else
            {
                bunny.transformProtectionTime = 0;
                bunny.Bunnify(MushroomFrames, null);
            }
        }

        // Counts healing still being added, so spamming it can't waste items on overheal
        static string? GetHealUseError(Character character)
        {
            if (IsFullCountingPending(character.health)) return "Health is full";
            return null;
        }

        // A blue potion is only refused when both are full, since it still refills whichever isn't
        static string? GetPotionUseError(Character character, bool restoresMagic, bool restoresHealth)
        {
            bool healthFull = !restoresHealth || IsFullCountingPending(character.health);
            bool magicFull = !restoresMagic || IsFullCountingPending(character.magic);
            if (!healthFull || !magicFull) return null;
            if (restoresHealth && restoresMagic) return "Health and magic are full";
            return restoresHealth ? "Health is full" : "Magic is full";
        }

        static bool IsFullCountingPending(Stat stat)
        {
            return stat.value + Math.Max(stat.amountToAdd, 0) >= stat.maxValue;
        }
    }
}
