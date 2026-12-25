using Shared;

namespace Royale2D
{
    public struct ShopWare
    {
        public ItemType itemType;
        public int price;
        public RarityTier tier;
    }

    // What random shop slots can sell and for how much. Each tier sells everything in the same ItemRarityChart tier, minus NeverSold
    // Tier percent = chance a slot rolls that tier. A shop never has two wares from the same tier
    public class ShopWares
    {
        public static readonly ShopWares main = new()
        {
            [RarityTier.VeryCommon] = new(percent: 45, price: 20),
            [RarityTier.Common] = new(percent: 30, price: 40),
            [RarityTier.Uncommon] = new(percent: 15, price: 60),
            [RarityTier.Rare] = new(percent: 7, price: 100),
            [RarityTier.VeryRare] = new(percent: 3, price: 200),
        };

        // Chest items random shops never sell
        static readonly ItemType[] NeverSold =
        [
            ItemType.redRupee,
            ItemType.rupees50,
            ItemType.rupees100,
            ItemType.rupees300,
            ItemType.moonPearl,  // Exploitable, and breaks moon pearl mode, if sold in shops
            ItemType.triforce,
        ];

        const int TierCount = (int)RarityTier.VeryRare + 1;
        readonly ShopWareTier?[] tiers = new ShopWareTier?[TierCount];

        public ShopWareTier this[RarityTier tier]
        {
            get => tiers[(int)tier] ?? throw new Exception($"ShopWares: {tier} isn't defined");
            set => tiers[(int)tier] = value;
        }

        // Must run after ItemRarityChart.Init
        public void Init()
        {
            int percentSum = 0;
            foreach (ShopWareTier? tier in tiers)
            {
                if (tier == null) continue;
                percentSum += tier.percent;
                tier.items.Clear();
            }
            if (percentSum != 100) throw new Exception($"ShopWares: tier percents add up to {percentSum}, must be 100");

            AddItemsFrom(ItemRarityChart.main);
        }

        // Same tier percents and prices, selling the match's chart with its item switch applied
        public ShopWares CreateForMatch(ItemRarityChart chart)
        {
            var shopWares = new ShopWares();
            for (int i = 0; i < TierCount; i++)
            {
                if (tiers[i] is ShopWareTier tier) shopWares.tiers[i] = new ShopWareTier(tier.percent, tier.price);
            }
            shopWares.AddItemsFrom(chart);
            return shopWares;
        }

        void AddItemsFrom(ItemRarityChart chart)
        {
            // Chart order, so which item a roll picks stays deterministic
            for (int i = 0; i < TierCount; i++)
            {
                RarityTierItems chartTier = chart[(RarityTier)i];
                for (int j = 0; j < chartTier.items.Count; j++)
                {
                    ItemType itemType = chartTier.items[j].itemType;
                    // Zero weight means the item can't spawn from chests either
                    if (chartTier.rollWeights[j] == 0 || NeverSold.Contains(itemType)) continue;
                    // GetTier folds chest-only tiers (heart pieces) into the tier they show as everywhere else
                    RarityTier shopTier = chart.GetTier(itemType)!.Value;
                    ShopWareTier? tier = tiers[(int)shopTier];
                    if (tier == null) throw new Exception($"ShopWares: {itemType} is {shopTier} in ItemRarityChart, which has no shop tier");
                    tier.items.Add(itemType);
                }
            }
        }

        // Shop items with no properties set are random. Set ones ("<item name>,<price>") are curated by the map
        public static bool IsRandomShopItem(InstanceModel instance)
        {
            return instance.instanceType == InstanceType.ShopItem && instance.properties.Unset();
        }

        // Each ware rolls a different tier, then a random item in it. Returned most common tier first,
        // so shops read cheapest to most expensive left to right. Returns fewer than count if it runs out of tiers
        public List<ShopWare> GetRandomWares(NetcodeSafeRng rng, int count)
        {
            List<ShopWare> wares = [];
            for (int n = 0; n < count; n++)
            {
                int totalPercent = 0;
                for (int i = 0; i < TierCount; i++)
                {
                    if (IsTierAvailable(i, wares)) totalPercent += tiers[i]!.percent;
                }
                if (totalPercent == 0) break;

                int roll = rng.RandomRange(0, totalPercent - 1);
                int tierIndex = 0;
                for (int i = 0; i < TierCount; i++)
                {
                    if (!IsTierAvailable(i, wares)) continue;
                    if (roll < tiers[i]!.percent)
                    {
                        tierIndex = i;
                        break;
                    }
                    roll -= tiers[i]!.percent;
                }

                ShopWareTier tier = tiers[tierIndex]!;
                wares.Add(new ShopWare
                {
                    itemType = tier.items[rng.RandomRange(0, tier.items.Count - 1)],
                    price = tier.price,
                    tier = (RarityTier)tierIndex
                });
            }

            wares.Sort((a, b) => a.tier.CompareTo(b.tier));
            return wares;
        }

        bool IsTierAvailable(int tierIndex, List<ShopWare> wares)
        {
            ShopWareTier? tier = tiers[tierIndex];
            if (tier == null || tier.items.Count == 0) return false;
            foreach (ShopWare ware in wares)
            {
                if ((int)ware.tier == tierIndex) return false;
            }
            return true;
        }
    }

    public class ShopWareTier
    {
        public int percent;
        public int price;
        public List<ItemType> items = [];

        public ShopWareTier(int percent, int price)
        {
            this.percent = percent;
            this.price = price;
        }
    }
}
