using Royale2D;
using Shared;
using System.Collections;

namespace Royale2D
{
    public enum RarityTier
    {
        VeryCommon,
        Common,
        // Only for chest odds, so heart pieces can have their own percent. Everywhere else (shops, visuals) it's Common
        HeartPiece,
        Uncommon,
        Rare,
        VeryRare
    }

    // Only exists so the chart's collection initializer can tell a percent from a weight. { item, 2 } and { item, 20 }
    // would both hit Add(ItemType, int), so Percent(20) returns this type to route to the percent overload instead
    public struct SpawnPercent
    {
        public int value;
    }

    // Decides which items can spawn randomly (chests, shops) and how often. Items not listed never spawn randomly
    public class ItemRarityChart
    {
        // Tier % = share of all rolls. Within a tier: Percent(x) takes exactly x% of the tier,
        // a number is a weight that splits the tier's leftover %, blank = weight 1
        // Examples:
        // 20% of the whole rarity tier:
        // -> { ItemType.sword1, Percent(20) }, 
        // Potfill with weight 2 of the remaining after all percentages have been added up:
        // -> { ItemType.lamp, 2 },
        // Default is potfill with value of 1:
        // -> ItemType.boomerang,
        public static readonly ItemRarityChart main = new()
        {
            [RarityTier.VeryCommon] = new(percent: 34)
            {
                { ItemType.sword1, Percent(25) },
                { ItemType.lamp, Percent(25) },
                ItemType.boomerang,
                ItemType.redRupee,
                ItemType.arrows10,
                ItemType.emptyBottle,
                ItemType.net,
                ItemType.powerGlove,
                ItemType.shield1,
                ItemType.mushroom,
                ItemType.compass,
                ItemType.bottledFish,
            },
            [RarityTier.Common] = new(percent: 22)
            {
                { ItemType.bow, Percent(25) },
                ItemType.bombs,
                ItemType.greenPotion,
                ItemType.powder,
                ItemType.shovel,
                ItemType.bottledBee,
                ItemType.bottledCookedFish,
                ItemType.bookOfMudora,
                ItemType.titansMitt,
                ItemType.flippers,
            },
            [RarityTier.HeartPiece] = new(percent: 25)
            {
                ItemType.heartPiece,
            },
            [RarityTier.Uncommon] = new(percent: 11)
            {
                ItemType.shield2,
                ItemType.magicBoomerang,
                ItemType.rupees50,
                ItemType.arrows30,
                ItemType.hammer,
                ItemType.redPotion,
                ItemType.firerod,
                ItemType.hookshot,
                ItemType.icerod,
                ItemType.cape,
                ItemType.caneOfSomaria,
                ItemType.sword2,
            },
            [RarityTier.Rare] = new(percent: 5)
            {
                ItemType.silverBow,
                ItemType.blueMail,
                ItemType.bluePotion,
                ItemType.pegasusBoots,
                ItemType.magicMirror,
                ItemType.ether,
                ItemType.quake,
                ItemType.sword3,
                ItemType.bluePendant,
                ItemType.greenPendant,
                ItemType.moonPearl,
                ItemType.superBomb,
            },
            [RarityTier.VeryRare] = new(percent: 3)
            {
                ItemType.shield3,
                ItemType.redMail,
                ItemType.rupees100,
                ItemType.heartContainer,
                ItemType.bombos,
                ItemType.flute,
                ItemType.caneOfBryana,
                ItemType.bottledFairy,
                ItemType.sword4,
                ItemType.redPendant
            },
        };

        public const RarityTier BigChestMinTier = RarityTier.Uncommon;

        // Supports a "pity" chest roll mechanic: chests in a row an unarmed character can open without a weapon before the next one is guaranteed to give one from pityItems.
        // Null turns the pity off
        public static readonly int? ChestPityMisses = 4;
        const int PityBowMinArrows = 10;
        const int PityLampMinMagicPercent = 75;
        static readonly ItemType[] pityItems = [ItemType.sword1, ItemType.bow, ItemType.lamp];

        const int TierCount = (int)RarityTier.VeryRare + 1;
        readonly RarityTierItems?[] tiers = new RarityTierItems?[TierCount];

        public static SpawnPercent Percent(int value)
        {
            return new SpawnPercent { value = value };
        }

        public RarityTierItems this[RarityTier tier]
        {
            get => tiers[(int)tier] ?? throw new Exception($"ItemRarityChart: {tier} isn't defined");
            set => tiers[(int)tier] = value;
        }

        public void Init()
        {
            int tierPercentSum = 0;
            HashSet<ItemType> seen = [];
            for (int i = 0; i < TierCount; i++)
            {
                RarityTierItems? tierItems = tiers[i];
                if (tierItems == null) continue;

                foreach (ItemType itemType in tierItems)
                {
                    if (!seen.Add(itemType)) throw new Exception($"ItemRarityChart: {itemType} is listed more than once");
                }

                tierItems.ComputeRollWeights((RarityTier)i);
                tierPercentSum += tierItems.percent;
            }

            if (tierPercentSum != 100) throw new Exception($"ItemRarityChart: tier percents add up to {tierPercentSum}, must be 100");
        }

        // The main chart with the match's item switch applied. Items keep their chart entry when left at their default frequency,
        // and get the default weight in their new tier otherwise. Items with their own percent or tier (i.e. sword1, heart piece)
        // stay put and scale it instead, since the default weight would make them far rarer than their default.
        // Emptied tiers can't roll, which spreads their share over the rest
        public static ItemRarityChart CreateForMatch(GameModeSettings settings)
        {
            var chart = new ItemRarityChart();
            for (int i = 0; i < TierCount; i++)
            {
                if (main.tiers[i] is not RarityTierItems mainTier) continue;
                if (i == (int)RarityTier.HeartPiece)
                {
                    int multiplierPercent = GetScaleMultiplierPercent(settings, ItemType.heartPiece);
                    RarityTierItems heartPieceTier = mainTier.CloneWhere(_ => multiplierPercent > 0);
                    heartPieceTier.percent = multiplierPercent > 0 ? Math.Max(1, mainTier.percent * multiplierPercent / 100) : 0;
                    chart.tiers[i] = heartPieceTier;
                    continue;
                }

                RarityTierItems tier = mainTier.CloneWhere(itemType => mainTier.HasPercent(itemType) ?
                    GetScaleMultiplierPercent(settings, itemType) > 0 : GetFrequency(settings, itemType) == GetDefaultFrequency(itemType));
                foreach (ItemType itemType in mainTier)
                {
                    if (mainTier.HasPercent(itemType)) tier.ScalePercent(itemType, GetScaleMultiplierPercent(settings, itemType));
                }
                chart.tiers[i] = tier;
            }

            foreach (Item item in Items.orderedItems)
            {
                ItemFrequency frequency = GetFrequency(settings, item.itemType);
                if (frequency == ItemFrequency.Off || frequency == ItemFrequency.SpawnOnly || frequency == GetDefaultFrequency(item.itemType)) continue;
                if (IsScaledInPlace(item.itemType)) continue;
                chart[ToTier(frequency)].Add(item.itemType);
            }

            for (int i = 0; i < TierCount; i++)
            {
                if (chart.tiers[i] is not RarityTierItems tierItems) continue;
                tierItems.PrepareForMatch();
                tierItems.ComputeRollWeights((RarityTier)i);
            }
            return chart;
        }

        static bool IsScaledInPlace(ItemType itemType)
        {
            return itemType == ItemType.heartPiece || main.tiers.Any(tier => tier?.HasPercent(itemType) == true);
        }

        // By how many steps the item switch moved the item from its default, i.e. one step rarer halves it. 0 for off
        static int GetScaleMultiplierPercent(GameModeSettings settings, ItemType itemType)
        {
            ItemFrequency frequency = GetFrequency(settings, itemType);
            if (frequency == ItemFrequency.Off || frequency == ItemFrequency.SpawnOnly) return 0;
            int stepsRarer = (int)frequency - (int)GetDefaultFrequency(itemType);
            return stepsRarer switch
            {
                < 0 => 150,
                0 => 100,
                1 => 50,
                2 => 25,
                3 => 10,
                _ => 5
            };
        }

        public static bool IsMasterSword(ItemType itemType)
        {
            return itemType == ItemType.sword2 || itemType == ItemType.sword3 || itemType == ItemType.sword4;
        }

        public static ItemFrequency GetFrequency(GameModeSettings settings, ItemType itemType)
        {
            if (settings.masterSwordMode != MasterSwordMode.Randomized && IsMasterSword(itemType)) return ItemFrequency.Off;
            if (settings.moonPearlMode && itemType == ItemType.moonPearl) return ItemFrequency.Off;
            if (Debug.main?.debugItemsOff.Contains(itemType) == true) return ItemFrequency.Off;
            return settings.GetItemFrequencyOverride(itemType) ?? GetDefaultFrequency(itemType);
        }

        public static ItemFrequency GetDefaultFrequency(ItemType itemType)
        {
            return main.GetTier(itemType) switch
            {
                RarityTier.VeryCommon => ItemFrequency.VeryCommon,
                RarityTier.Common => ItemFrequency.Common,
                RarityTier.Uncommon => ItemFrequency.Uncommon,
                RarityTier.Rare => ItemFrequency.Rare,
                RarityTier.VeryRare => ItemFrequency.VeryRare,
                // Not in the chart, so it never spawns randomly
                null => ItemFrequency.Off,
                RarityTier tier => throw new Exception($"ItemRarityChart: {tier} has no item frequency")
            };
        }

        static RarityTier ToTier(ItemFrequency frequency)
        {
            return frequency switch
            {
                ItemFrequency.VeryCommon => RarityTier.VeryCommon,
                ItemFrequency.Common => RarityTier.Common,
                ItemFrequency.Uncommon => RarityTier.Uncommon,
                ItemFrequency.Rare => RarityTier.Rare,
                ItemFrequency.VeryRare => RarityTier.VeryRare,
                _ => throw new Exception($"ItemRarityChart: {frequency} has no tier")
            };
        }

        public bool CanSpawnAtOrAbove(RarityTier minTier)
        {
            for (int i = (int)minTier; i < TierCount; i++)
            {
                if (GetTierPercent(i) > 0) return true;
            }
            return false;
        }

        // A big chest's uncommon-or-rarer drop is left out of the pity, which only goes by its other drop
        public InventoryItem CreateChestItem(Character finder, bool rareOrHigher)
        {
            InventoryItem? inventoryItem = TryCreateDebugChestItem();
            if (inventoryItem == null && !rareOrHigher && ChestPityMisses is int pityMisses && !finder.inventory.HasAttackingWeapon())
            {
                if (finder.chestsWithoutWeapon >= pityMisses && TryGetPityItem(finder) is ItemType pityItemType)
                {
                    inventoryItem = new InventoryItem(pityItemType);
                    finder.chestsWithoutWeapon = 0;
                }
                else
                {
                    // Even if this one gives a weapon, since the count resets once it's held
                    finder.chestsWithoutWeapon++;
                }
            }

            if (inventoryItem == null)
            {
                if (!CanSpawnAtOrAbove(RarityTier.VeryCommon))
                {
                    // The item switch turned everything off
                    inventoryItem = new InventoryItem(ItemType.greenRupee);
                }
                else
                {
                    // Falls back to any tier if the item switch emptied every big chest tier
                    bool useBigChestMinTier = rareOrHigher && CanSpawnAtOrAbove(BigChestMinTier);
                    Item randomItem = GetRandomItem(finder.rng, useBigChestMinTier ? BigChestMinTier : RarityTier.VeryCommon);
                    inventoryItem = new InventoryItem(randomItem.itemType);
                }
            }

            return OnItemFound(finder, inventoryItem);
        }

        // For crystal drops, so no rupees or arrows since crystals drop their own. Falls back to the nearest more common tier
        // that can roll when the item switch emptied this one
        public InventoryItem CreateTierItem(Character finder, RarityTier tier)
        {
            InventoryItem inventoryItem = new InventoryItem(ItemType.greenRupee);
            for (int i = (int)tier; i >= 0; i--)
            {
                if (GetTierPercent(i) == 0) continue;
                if (TryGetRandomNonCurrencyItemInTier(finder.rng, (RarityTier)i) is not Item item) continue;
                inventoryItem = new InventoryItem(item.itemType);
                break;
            }
            return OnItemFound(finder, inventoryItem);
        }

        Item? TryGetRandomNonCurrencyItemInTier(NetcodeSafeRng rng, RarityTier tier)
        {
            RarityTierItems tierItems = this[tier];
            int total = 0;
            for (int i = 0; i < tierItems.items.Count; i++)
            {
                if (!IsRupeesOrArrows(tierItems.items[i].itemType)) total += tierItems.rollWeights[i];
            }
            if (total == 0) return null;

            int roll = rng.RandomRange(0, total - 1);
            for (int i = 0; i < tierItems.items.Count; i++)
            {
                if (IsRupeesOrArrows(tierItems.items[i].itemType)) continue;
                if (roll < tierItems.rollWeights[i]) return tierItems.items[i];
                roll -= tierItems.rollWeights[i];
            }
            throw new Exception("ItemRarityChart: item roll out of range");
        }

        static bool IsRupeesOrArrows(ItemType itemType)
        {
            return itemType is ItemType.greenRupee or ItemType.blueRupee or ItemType.redRupee or ItemType.rupees20 or ItemType.rupees50
                or ItemType.rupees100 or ItemType.rupees300 or ItemType.arrows10 or ItemType.arrows30;
        }

        InventoryItem OnItemFound(Character finder, InventoryItem inventoryItem)
        {
            if (inventoryItem.itemType == ItemType.triforce)
            {
                inventoryItem.foundOnMap = true;
                if (finder.world.match.settings.gameModeSettings.limitOneTriforce)
                {
                    RemoveFromRolls(ItemType.triforce);
                    finder.world.hud.AddEventEntry(finder.player.displayName + " found the Triforce", finder);
                    foreach (Character character in finder.world.characters)
                    {
                        character.charMusic.SetTriforceMusic();
                    }
                }
            }
            inventoryItem.bundledArrows = inventoryItem.item.chestArrows;
            return inventoryItem;
        }

        // Null if none qualify, i.e. the item switch turned them all off, leaving the pity for a later chest
        ItemType? TryGetPityItem(Character finder)
        {
            Span<ItemType> choices = stackalloc ItemType[pityItems.Length];
            int count = 0;
            foreach (ItemType itemType in pityItems)
            {
                if (CanGivePityItem(finder, itemType)) choices[count++] = itemType;
            }
            if (count == 0) return null;
            return choices[finder.rng.RandomRange(0, count - 1)];
        }

        // Only items chests can give this match, and a bow or lamp only when it'd have enough uses to fight with
        bool CanGivePityItem(Character finder, ItemType itemType)
        {
            if (GetTier(itemType) == null) return false;
            return itemType switch
            {
                ItemType.bow => finder.arrows.GetTargetValue() + Items.items[ItemType.bow].chestArrows >= PityBowMinArrows,
                ItemType.lamp => finder.magic.GetTargetValue() * 100 >= finder.magic.maxValue * PityLampMinMagicPercent,
                _ => true,
            };
        }

        // For the rest of the match. Only for a match's own chart, never the main one. A tier this empties stops rolling, like in CreateForMatch
        public void RemoveFromRolls(ItemType itemType)
        {
            for (int i = 0; i < TierCount; i++)
            {
                if (tiers[i] is not RarityTierItems tierItems) continue;
                tierItems.Remove(itemType);
                tierItems.PrepareForMatch();
                tierItems.ComputeRollWeights((RarityTier)i);
            }
        }

        public static InventoryItem? TryCreateDebugChestItem()
        {
            if (Debug.main?.TryConsumeNextChestItemType(out ItemType debugItemType) == true)
            {
                return new InventoryItem(debugItemType);
            }

            return null;
        }

        public Item GetRandomItem(NetcodeSafeRng rng, RarityTier minTier = RarityTier.VeryCommon)
        {
            int total = 0;
            for (int i = (int)minTier; i < TierCount; i++)
            {
                total += GetTierPercent(i);
            }
            if (total == 0) throw new Exception($"ItemRarityChart: no tiers at or above {minTier} can spawn");

            int roll = rng.RandomRange(0, total - 1);
            for (int i = (int)minTier; i < TierCount; i++)
            {
                int tierPercent = GetTierPercent(i);
                if (roll < tierPercent) return GetRandomItemInTier(rng, (RarityTier)i);
                roll -= tierPercent;
            }
            throw new Exception("ItemRarityChart: tier roll out of range");
        }

        public Item GetRandomItemInTier(NetcodeSafeRng rng, RarityTier tier)
        {
            RarityTierItems tierItems = this[tier];
            if (tierItems.totalRollWeight == 0) throw new Exception($"ItemRarityChart: {tier} has nothing that can spawn");

            int roll = rng.RandomRange(0, tierItems.totalRollWeight - 1);
            for (int i = 0; i < tierItems.items.Count; i++)
            {
                if (roll < tierItems.rollWeights[i]) return tierItems.items[i];
                roll -= tierItems.rollWeights[i];
            }
            throw new Exception("ItemRarityChart: item roll out of range");
        }

        public RarityTier? GetTier(ItemType itemType)
        {
            for (int i = 0; i < TierCount; i++)
            {
                RarityTierItems? tierItems = tiers[i];
                if (tierItems != null && tierItems.Contains(itemType)) return (RarityTier)i == RarityTier.HeartPiece ? RarityTier.Common : (RarityTier)i;
            }
            return null;
        }

        public void PrintOddsReport()
        {
            int bigChestTotal = 0;
            for (int i = (int)BigChestMinTier; i < TierCount; i++)
            {
                bigChestTotal += GetTierPercent(i);
            }

            Console.WriteLine("Item spawn odds (any chest / big chest bonus slot):");
            for (int i = 0; i < TierCount; i++)
            {
                RarityTierItems? tierItems = tiers[i];
                if (tierItems == null || tierItems.totalRollWeight == 0) continue;

                RarityTier tier = (RarityTier)i;
                Console.WriteLine($"{tier} ({tierItems.percent}%)");
                for (int j = 0; j < tierItems.items.Count; j++)
                {
                    double shareOfTier = tierItems.rollWeights[j] / (double)tierItems.totalRollWeight;
                    double overall = tierItems.percent * shareOfTier;
                    double bigChest = tier >= BigChestMinTier ? 100.0 * tierItems.percent / bigChestTotal * shareOfTier : 0;
                    Console.WriteLine($"  {tierItems.items[j].name}: {overall:0.00}% / {bigChest:0.00}%");
                }
            }
        }

        int GetTierPercent(int tierIndex)
        {
            return tiers[tierIndex]?.percent ?? 0;
        }
    }

    public class RarityTierItems : IEnumerable<ItemType>
    {
        struct Entry
        {
            public ItemType itemType;
            // In basis points of the tier, so scaling a percent stays exact
            public int? basisPoints;
            public int weight;
        }

        const int FullTier = 10000;

        public int percent;
        public List<Item> items = [];
        public List<int> rollWeights = [];  // In basis points of the tier
        public int totalRollWeight;
        List<Entry> entries = [];

        public RarityTierItems(int percent)
        {
            this.percent = percent;
        }

        public void Add(ItemType itemType)
        {
            Add(itemType, 1);
        }

        public void Add(ItemType itemType, int weight)
        {
            entries.Add(new Entry { itemType = itemType, weight = weight });
        }

        public void Add(ItemType itemType, SpawnPercent spawnPercent)
        {
            entries.Add(new Entry { itemType = itemType, basisPoints = spawnPercent.value * 100 });
        }

        // Called per frame, so it doesn't foreach over this class, whose iterator allocates
        public bool Contains(ItemType itemType)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].itemType == itemType) return true;
            }
            return false;
        }

        public bool HasPercent(ItemType itemType)
        {
            return entries.Any(entry => entry.itemType == itemType && entry.basisPoints != null);
        }

        public void ScalePercent(ItemType itemType, int multiplierPercent)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                Entry entry = entries[i];
                if (entry.itemType != itemType || entry.basisPoints is not int basisPoints) continue;
                entry.basisPoints = Math.Max(1, basisPoints * multiplierPercent / 100);
                entries[i] = entry;
            }
        }

        public void Remove(ItemType itemType)
        {
            entries.RemoveAll(entry => entry.itemType == itemType);
        }

        public RarityTierItems CloneWhere(Func<ItemType, bool> keep)
        {
            var clone = new RarityTierItems(percent);
            clone.entries = entries.Where(entry => keep(entry.itemType)).ToList();
            return clone;
        }

        // The main chart's tiers are valid as written, but the item switch can empty a tier, or remove all the weighted items
        // that split a tier's leftover percent. The remaining percents then become weights so they keep their relative odds
        public void PrepareForMatch()
        {
            if (entries.Count == 0)
            {
                percent = 0;
                return;
            }

            if (entries.All(entry => entry.basisPoints != null) && entries.Sum(entry => entry.basisPoints!.Value) != FullTier)
            {
                entries = entries.Select(entry => new Entry { itemType = entry.itemType, weight = Math.Max(1, entry.basisPoints!.Value) }).ToList();
            }
        }

        public void ComputeRollWeights(RarityTier tier)
        {
            int explicitTotal = 0;
            int weightTotal = 0;
            foreach (Entry entry in entries)
            {
                if (entry.basisPoints is int bp)
                {
                    if (bp < 0) throw new Exception($"ItemRarityChart: {entry.itemType} has a negative percent");
                    explicitTotal += bp;
                }
                else
                {
                    if (entry.weight <= 0) throw new Exception($"ItemRarityChart: {entry.itemType} weight must be above 0, remove it from the chart instead");
                    weightTotal += entry.weight;
                }
            }

            if (explicitTotal > FullTier) throw new Exception($"ItemRarityChart: {tier} explicit percents add up to {explicitTotal / 100}%, over 100%");
            int leftover = FullTier - explicitTotal;
            if (weightTotal > 0 && leftover == 0) throw new Exception($"ItemRarityChart: {tier} explicit percents use up 100%, so its weighted items could never spawn");
            if (weightTotal == 0 && leftover > 0 && entries.Count > 0) throw new Exception($"ItemRarityChart: {tier} explicit percents add up to {explicitTotal / 100}%, must be 100% when there are no weighted items");

            items.Clear();
            rollWeights.Clear();
            totalRollWeight = 0;
            foreach (Entry entry in entries)
            {
                int rollWeight = entry.basisPoints is int bp ? bp : entry.weight * leftover / weightTotal;
                items.Add(Items.items[entry.itemType]);
                rollWeights.Add(rollWeight);
                totalRollWeight += rollWeight;
            }

            if (percent > 0 && totalRollWeight == 0) throw new Exception($"ItemRarityChart: {tier} is {percent}% but has nothing that can spawn");
        }

        public IEnumerator<ItemType> GetEnumerator()
        {
            foreach (Entry entry in entries)
            {
                yield return entry.itemType;
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
