using Shared;

namespace Royale2D
{
    /*
    SPEC:
    This class is used by bots to determine inventory management and prioritization, i.e. the "brains" behind a loadout.
    Stuff like actual movement to the item, item inputs, etc. should NOT be in this class.
    Here are the rules for bot inventory management:
    - Bots should always reserve a slot for piece of heart and always try to collect them. They should never drop this slot if it exists and always try to make room for it.
    - Bots should always reserve a slot for a melee weapon and always try to collect one if not exists. They should never drop this slot if it exists and always try to make room for it. However, they are allowed to, and should always, swap for a better melee weapon, so they may temporarily break this rule to drop their existing one if so.
    - Related to above: certain items are upgrades of another. This should be encodified somehow, so that if a bot has the lower tier, they toss and swap it out
    - For certain item types that are simply collectables, bots should always try to pick them up, since there will be no slot issues
    - For certain items, bots should ignore picking them up (i.e. not implemented to use intelligently yet)
    - Other than the above rules, bots will toss lowest value item and pick up highest nearby as a general rule until their inventory is full.
    - Bots vacuum up any non-ignored item into spare slots no matter how low its priority. Reserved slots stay open until filled.
    - Copies of held items (and lower tiers of held upgrades) rank far below fresh items, and are only taken into spare slots, never by tossing something.
    */
    public class BotInventoryManager
    {
        // Large enough that a missing heart piece or melee weapon beats any other nearby pickup
        const int ReservedSlotPickupBonus = 100;

        // Copies and lower tiers of held items rank well below fresh items, but are still taken if there's spare room
        const int RedundantPickupValueDivisor = 4;

        const int LowMoonPearlPickupBonus = 50;

        readonly Bot bot;
        readonly NoAllocList<BotWeaponSlot> weaponSlots = new(6);

        Character character => bot.character;
        Inventory inventory => character.inventory;

        public BotInventoryManager(Bot bot)
        {
            this.bot = bot;
        }

        // Has a weapon that fills the reserved melee slot. The lamp doesn't count since it runs on magic
        bool HasReservedMeleeWeapon()
        {
            return inventory.HasSword() || inventory.HasItem(ItemType.hammer);
        }

        // Has something that can damage right now, i.e. with the arrows or magic it needs. A stun alone doesn't count
        public bool HasAttackingWeapon()
        {
            // Bunnies can't swing or use items
            return !character.bunnyComponent.isBunny && (inventory.HasAttackingWeapon() || bot.clearBlockingStateReflex.IsHoldingLiftedWeapon());
        }

        public bool CanAttackFrozen(Character target)
        {
            using var slotsContext = weaponSlots.Use();
            List<BotWeaponSlot> slots = slotsContext.list;
            FillUsableWeapons(slots);
            for (int i = 0; i < slots.Count; i++)
            {
                // Can't roll into an ice block in the water
                if (slots[i].weapon == BotWeapons.roll && target.charState is FrozenState { inWater: true }) continue;
                if (slots[i].weapon.usedOnFrozen)
                {
                    return true;
                }
            }
            return false;
        }

        // Every weapon the bot can use right now, in the order it prefers them: by role, then by value
        public void FillUsableWeapons(List<BotWeaponSlot> slots)
        {
            slots.Clear();
            // Bunnies can't swing or use items
            if (character.bunnyComponent.isBunny)
            {
                return;
            }

            // Nothing else can be used while carrying
            if (character.charState is LiftState)
            {
                if (bot.clearBlockingStateReflex.IsHoldingLiftedWeapon()) slots.Add(new BotWeaponSlot(BotWeapons.lifted, BotWeaponSlot.LiftedSlot, 0));
                return;
            }

            if (inventory.SwordLevel() > 0)
            {
                AddSorted(slots, new BotWeaponSlot(BotWeapons.sword, -1, GetEquippedSwordValue()));
            }

            for (int i = 0; i < Inventory.ActiveSlotCount; i++)
            {
                InventoryItem? item = inventory.items[i];
                if (item == null)
                {
                    continue;
                }

                BotWeapon? weapon = BotWeapons.Get(item.itemType);
                if (weapon != null && weapon.CanUse(character))
                {
                    AddSorted(slots, new BotWeaponSlot(weapon, i, GetItemValue(item.itemType)));
                }
            }

            // Last of the melee weapons, since it does the least. Dumb bots don't roll
            if (PlaytestFlags.RollAndDashShatterFrozen && bot.isSmart && !RollState.IsDisabled(character))
            {
                AddSorted(slots, new BotWeaponSlot(BotWeapons.roll, BotWeaponSlot.RollSlot, int.MinValue));
            }
        }

        static void AddSorted(List<BotWeaponSlot> slots, BotWeaponSlot slot)
        {
            int index = slots.Count;
            while (index > 0 && IsPreferred(slot, slots[index - 1]))
            {
                index--;
            }
            slots.Insert(index, slot);
        }

        static bool IsPreferred(BotWeaponSlot a, BotWeaponSlot b)
        {
            return a.weapon.role != b.weapon.role ? a.weapon.role < b.weapon.role : a.value > b.value;
        }

        public bool CanCollect(InventoryItem item)
        {
            return TryGetCollectPlan(item, out _);
        }

        public bool NeedsDropBeforeCollect(InventoryItem item)
        {
            return TryGetCollectPlan(item, out int slotToDrop) && slotToDrop != -1;
        }

        public int GetPickupScore(InventoryItem item)
        {
            BotItemInfo info = BotItemInfos.Get(item.itemType);
            if (info.ignore)
            {
                return 0;
            }

            int value = GetCandidateValue(item);
            if (IsRedundant(item, info))
            {
                value /= RedundantPickupValueDivisor;
            }
            if (FillsReservation(info))
            {
                value += ReservedSlotPickupBonus;
            }
            if (item.itemType == ItemType.moonPearl && character.world.IsMoonPearlMode() && BotItemInfos.IsLowOnMoonPearl(character))
            {
                value += LowMoonPearlPickupBonus;
            }

            // Anything not ignored is still worth grabbing if there's room, so never score it as nothing
            return Math.Max(1, value);
        }

        public int GetItemValue(ItemType itemType)
        {
            return BotItemInfos.Get(itemType).GetValue(character);
        }

        public int GetCandidateValue(InventoryItem candidate)
        {
            int value = GetItemValue(candidate.itemType);
            if (candidate.itemType == ItemType.heartContainer && inventory.WouldHealFromHeartContainer(candidate))
            {
                value += BotItemInfos.HeartContainerHealBonus;
            }
            return value;
        }

        // How well equipped the character is overall, used by BotPrioritizer to pick far away bots to make smart.
        // Rupees and arrows are weighted low so they mostly break ties instead of outranking actual items
        public int GetInventoryScore()
        {
            // POPULATION
            const int RupeesPerPoint = 20;
            const int ArrowsPerPoint = 10;

            int score = 0;
            for (int i = 0; i < inventory.items.Count; i++)
            {
                InventoryItem? item = inventory.items[i];
                if (item == null)
                {
                    continue;
                }

                BotItemInfo info = BotItemInfos.Get(item.itemType);
                if (!info.ignore)
                {
                    score += info.GetValue(character);
                }
            }

            return score + character.rupees.value / RupeesPerPoint + character.arrows.value / ArrowsPerPoint;
        }

        // slotToDrop is the slot to toss first, or -1 if the item can be collected as is
        public bool TryGetCollectPlan(InventoryItem candidate, out int slotToDrop)
        {
            slotToDrop = -1;
            BotItemInfo info = BotItemInfos.Get(candidate.itemType);
            // A heart container past the max hearts cap adds nothing
            if (info.ignore || inventory.IsSingleStackFull(candidate.itemType)
                || (candidate.itemType == ItemType.heartContainer && !inventory.CanGainHeartContainerHealth()))
            {
                return false;
            }

            if (inventory.CanCollectWithoutEmptySlot(candidate))
            {
                return true;
            }

            bool redundant = IsRedundant(candidate, info);
            int lowerTierSlot = redundant ? -1 : GetLowerTierSlot(info);
            // An upgrade is kept alongside the lower tier when there's room to spare past the reserved slots, and tosses it otherwise
            if (lowerTierSlot != -1)
            {
                bool hasSpareRoom = inventory.IsPassiveSlotOpenFor(candidate.itemType) || CountEmptySlots() >= GetEmptySlotsNeeded(info);
                if (!hasSpareRoom) slotToDrop = lowerTierSlot;
                return true;
            }

            // Collecting goes to the open passive slot, where a copy would just shut out a better item
            if (inventory.IsPassiveSlotOpenFor(candidate.itemType))
            {
                return !redundant;
            }

            bool fillsReservation = FillsReservation(info);
            int evictionsNeeded = GetEmptySlotsNeeded(info) - CountEmptySlots();
            if (evictionsNeeded <= 0)
            {
                return true;
            }

            // A copy is only worth taking with spare room, never worth tossing something for
            if (redundant)
            {
                return false;
            }

            // The lamp can run out of magic, so it never takes the place of a melee weapon that fills the reserved slot
            bool protectMelee = !info.isReservedMelee && BotWeapons.Get(candidate.itemType)?.role == BotWeaponRole.Melee;
            if (!TryGetLowestValueEvictableSlot(protectMelee, out int evictSlot))
            {
                return false;
            }

            // Making room for a reserved slot is forced. Everything else has to be worth strictly more than every item it takes
            // to toss, checked up front so a bot never tosses something and then finds it can't finish the swap
            if (!fillsReservation && CountEvictableBelow(GetCandidateValue(candidate), protectMelee) < evictionsNeeded)
            {
                return false;
            }

            slotToDrop = evictSlot;
            return true;
        }

        // The held lower tier that collecting this upgrade swaps out first (see TryGetCollectPlan), or null if it's not an upgrade of anything held
        public InventoryItem? GetLowerTierItemToSwap(InventoryItem candidate)
        {
            BotItemInfo info = BotItemInfos.Get(candidate.itemType);
            if (info.ignore || inventory.CanCollectWithoutEmptySlot(candidate) || IsRedundant(candidate, info))
            {
                return null;
            }

            int lowerTierSlot = GetLowerTierSlot(info);
            return lowerTierSlot == -1 ? null : inventory.items[lowerTierSlot];
        }

        public bool IsRedundant(InventoryItem item)
        {
            return IsRedundant(item, BotItemInfos.Get(item.itemType));
        }

        // A copy of something the bot already holds, or a lower tier of something it holds. Stackables, immediate items and heart
        // containers (each one adds a heart) never count
        bool IsRedundant(InventoryItem candidate, BotItemInfo info)
        {
            if (candidate.item.usesQuantity || candidate.item.immediate || candidate.itemType == ItemType.heartContainer)
            {
                return false;
            }

            if (inventory.HasNaturally(candidate.itemType))
            {
                return true;
            }

            for (int i = 0; i < inventory.items.Count; i++)
            {
                InventoryItem? held = inventory.items[i];
                if (held != null && (held.itemType == candidate.itemType || BotItemInfos.Get(held.itemType).Supersedes(info)))
                {
                    return true;
                }
            }

            return false;
        }

        // The lowest tier held slot that the candidate is an upgrade of, or -1
        int GetLowerTierSlot(BotItemInfo info)
        {
            int lowerTierSlot = -1;
            int lowerTier = 0;
            for (int i = 0; i < Inventory.ActiveSlotCount; i++)
            {
                InventoryItem? held = inventory.items[i];
                if (held == null)
                {
                    continue;
                }

                BotItemInfo heldInfo = BotItemInfos.Get(held.itemType);
                if (info.Supersedes(heldInfo) && (lowerTierSlot == -1 || heldInfo.tier < lowerTier))
                {
                    lowerTierSlot = i;
                    lowerTier = heldInfo.tier;
                }
            }

            return lowerTierSlot;
        }

        bool FillsReservation(BotItemInfo info)
        {
            return info.reservation == BotSlotReservation.HeartPiece
                || info.reservation == BotSlotReservation.Melee && !HasReservedMeleeWeapon();
        }

        // The item's own slot, plus one held open for each reservation it doesn't fill that's still unfilled
        int GetEmptySlotsNeeded(BotItemInfo info)
        {
            if (FillsReservation(info)) return 1;

            int reservedUnfilled = 0;
            if (info.reservation != BotSlotReservation.HeartPiece && inventory.GetFirstItemSlot(ItemType.heartPiece) == -1
                && !Items.IsSwitchedOff(character.world.match.settings.gameModeSettings, ItemType.heartPiece))
            {
                reservedUnfilled++;
            }
            if (info.reservation != BotSlotReservation.Melee && !HasReservedMeleeWeapon())
            {
                reservedUnfilled++;
            }
            return 1 + reservedUnfilled;
        }

        int CountEmptySlots()
        {
            int count = 0;
            for (int i = 0; i < Inventory.ActiveSlotCount; i++)
            {
                if (inventory.items[i] == null)
                {
                    count++;
                }
            }
            // A full inventory with an open passive slot frees an active slot on collect, by moving a passive item there
            if (inventory.GetPassiveShiftSlot() != -1) count++;
            return count;
        }

        bool TryGetLowestValueEvictableSlot(bool protectMelee, out int slot)
        {
            slot = -1;
            int value = 0;
            int meleeCount = CountMeleeWeapons();
            int gloveCount = CountGloves();

            for (int i = 0; i < Inventory.ActiveSlotCount; i++)
            {
                InventoryItem? item = inventory.items[i];
                if (item == null || inventory.IsActive(item))
                {
                    continue;
                }

                BotItemInfo info = BotItemInfos.Get(item.itemType);
                if (info.neverEvict || info.reservation == BotSlotReservation.HeartPiece || info.isReservedMelee && (protectMelee || meleeCount <= 1)
                    || info.line == BotItemLine.Glove && gloveCount <= 1)
                {
                    continue;
                }

                int itemValue = info.GetValue(character);
                if (slot == -1 || itemValue < value)
                {
                    slot = i;
                    value = itemValue;
                }
            }

            return slot != -1;
        }

        // Same protection rules as TryGetLowestValueEvictableSlot, but counting how many items could be tossed in total
        int CountEvictableBelow(int value, bool protectMelee)
        {
            int count = 0;
            int meleeBelow = 0;
            int glovesBelow = 0;
            for (int i = 0; i < Inventory.ActiveSlotCount; i++)
            {
                InventoryItem? item = inventory.items[i];
                if (item == null || inventory.IsActive(item))
                {
                    continue;
                }

                BotItemInfo info = BotItemInfos.Get(item.itemType);
                if (info.neverEvict || info.reservation == BotSlotReservation.HeartPiece || info.isReservedMelee && protectMelee || info.GetValue(character) >= value)
                {
                    continue;
                }

                if (info.isReservedMelee)
                {
                    meleeBelow++;
                }
                else if (info.line == BotItemLine.Glove)
                {
                    glovesBelow++;
                }
                else
                {
                    count++;
                }
            }

            // At least one melee weapon and one glove always stay
            return count + Math.Min(meleeBelow, Math.Max(CountMeleeWeapons() - 1, 0)) + Math.Min(glovesBelow, Math.Max(CountGloves() - 1, 0));
        }

        // A bot that lifted its way somewhere (i.e. a rock over a cave entrance, or one of two rocks across a path) may only get back
        // out by lifting, so the last glove never gets tossed to make room
        int CountGloves()
        {
            int count = 0;
            for (int i = 0; i < inventory.items.Count; i++)
            {
                InventoryItem? item = inventory.items[i];
                if (item != null && BotItemInfos.Get(item.itemType).line == BotItemLine.Glove)
                {
                    count++;
                }
            }
            return count;
        }

        int CountMeleeWeapons()
        {
            int count = Debug.main?.sword != null ? 1 : 0;
            for (int i = 0; i < inventory.items.Count; i++)
            {
                InventoryItem? item = inventory.items[i];
                if (item != null && BotItemInfos.Get(item.itemType).isReservedMelee)
                {
                    count++;
                }
            }
            return count;
        }

        int GetEquippedSwordValue()
        {
            return inventory.SwordLevel() switch
            {
                4 => GetItemValue(ItemType.sword4),
                3 => GetItemValue(ItemType.sword3),
                2 => GetItemValue(ItemType.sword2),
                1 => GetItemValue(ItemType.sword1),
                _ => 0
            };
        }
    }
}
