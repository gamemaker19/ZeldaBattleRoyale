using Shared;

namespace Royale2D
{
    // Decides what drops from bushes, pots, shoveling, etc
    public class PickupRarityChart
    {
        // Rolled first. If it hits, nothing drops and the chart below is skipped
        public const int NothingPercent = 75;

        public const int ShovelNothingPercent = 80;

        // Overrides NothingPercent for tile clumps with these tags. Only these clumps drop pickups when lifted, broken or shaken
        public static readonly List<(string tileClumpTag, int nothingPercent)> tileClumpNothingPercents =
        [
            (TileClumpTags.Pot, 25),
            (TileClumpTags.Tree, 25),
            (TileClumpTags.Rock, 25),
            (TileClumpTags.RockPile, 25),
            (TileClumpTags.Bush, 70),
            (TileClumpTags.TallGrass, 80),
        ];

        // Potfill: each pickup's chance is its weight divided by the sum of all weights
        public static readonly List<(PickupType type, int weight)> defaultChart =
        [
            (PickupType.greenRupee, GetWeight(ItemFrequency.VeryCommon)),
            (PickupType.arrows, GetWeight(ItemFrequency.Common)),
            (PickupType.heart, GetWeight(ItemFrequency.Common)),
            (PickupType.smallMagic, GetWeight(ItemFrequency.Common)),
            (PickupType.blueRupee, GetWeight(ItemFrequency.Uncommon)),
            (PickupType.redRupee, GetWeight(ItemFrequency.VeryRare)),
            (PickupType.largeMagic, GetWeight(ItemFrequency.VeryRare)),
            (PickupType.fairy, GetWeight(ItemFrequency.VeryRare)),
            (PickupType.bee, GetWeight(ItemFrequency.VeryRare)),
        ];

        // Shown in the pickup switch, in order
        public static readonly List<(PickupType type, string name)> switchablePickups =
        [
            (PickupType.heart, "Hearts"),
            (PickupType.smallMagic, "Small Magic Jar"),
            (PickupType.largeMagic, "Large Magic Jar"),
            (PickupType.fairy, "Fairies"),
            (PickupType.bee, "Bees"),
            (PickupType.arrows, "Arrows"),
            (PickupType.greenRupee, "Green Rupee"),
            (PickupType.blueRupee, "Blue Rupee"),
            (PickupType.redRupee, "Red Rupee"),
        ];

        readonly List<(PickupType type, int weight)> chart;
        readonly int totalWeight;
        readonly int beeWeight;

        PickupRarityChart(List<(PickupType type, int weight)> chart)
        {
            this.chart = chart;
            foreach ((PickupType type, int weight) in chart)
            {
                totalWeight += weight;
                if (type == PickupType.bee) beeWeight += weight;
            }
        }

        // The default chart with the match's pickup switch applied
        public static PickupRarityChart CreateForMatch(GameModeSettings settings)
        {
            List<(PickupType type, int weight)> chart = [];
            foreach ((PickupType type, int defaultWeight) in defaultChart)
            {
                int weight = settings.GetPickupFrequencyOverride(type) is ItemFrequency frequency ? GetWeight(frequency) : defaultWeight;
                if (weight > 0) chart.Add((type, weight));
            }
            return new PickupRarityChart(chart);
        }

        public static int GetWeight(ItemFrequency frequency)
        {
            return frequency switch
            {
                ItemFrequency.Off => 0,
                ItemFrequency.VeryCommon => 30,
                ItemFrequency.Common => 20,
                ItemFrequency.Uncommon => 7,
                ItemFrequency.Rare => 3,
                ItemFrequency.VeryRare => 1,
                _ => throw new Exception($"PickupRarityChart: {frequency} has no weight")
            };
        }

        public static ItemFrequency GetDefaultFrequency(PickupType pickupType)
        {
            int weight = defaultChart.Find(entry => entry.type == pickupType).weight;
            for (ItemFrequency frequency = ItemFrequency.Off; frequency <= ItemFrequency.VeryRare; frequency++)
            {
                if (GetWeight(frequency) == weight) return frequency;
            }
            throw new Exception($"PickupRarityChart: {pickupType}'s default weight {weight} has no item frequency");
        }

        public bool CanDrop(PickupType pickupType)
        {
            if (Debug.main?.forcePickupType is PickupType forcedPickupType) return forcedPickupType == pickupType;
            foreach ((PickupType type, int _) in chart)
            {
                if (type == pickupType) return true;
            }
            return false;
        }

        public static bool HasTileClumpNothingPercent(TileClump tileClump)
        {
            return GetTileClumpNothingPercent(tileClump) != null;
        }

        public PickupType? GetRandomPickupType(NetcodeSafeRng rng, TileClump? tileClump = null, int? nothingPercentOverride = null)
        {
            if (Debug.main?.forcePickupType is PickupType forcedPickupType) return forcedPickupType;

            int nothingPercent = nothingPercentOverride ?? (tileClump != null ? GetTileClumpNothingPercent(tileClump) : null) ?? NothingPercent;
            if (rng.RandomRange(0, 99) < nothingPercent) return null;

            // Bees only come out of bushes, grass and trees
            bool allowBee = tileClump != null && !tileClump.noBee && (tileClump.HasTag(TileClumpTags.Bush) || tileClump.HasTag(TileClumpTags.TallGrass) || tileClump.HasTag(TileClumpTags.Tree));
            int total = allowBee ? totalWeight : totalWeight - beeWeight;
            if (total == 0) return null;

            int roll = rng.RandomRange(0, total - 1);
            foreach ((PickupType type, int weight) in chart)
            {
                if (type == PickupType.bee && !allowBee) continue;
                if (roll < weight) return type;
                roll -= weight;
            }
            throw new Exception("PickupRarityChart: roll out of range");
        }

        static int? GetTileClumpNothingPercent(TileClump tileClump)
        {
            foreach ((string tileClumpTag, int nothingPercent) in tileClumpNothingPercents)
            {
                if (tileClump.HasTag(tileClumpTag)) return nothingPercent;
            }
            return null;
        }

        public static int GetRandomArrowAmount(NetcodeSafeRng rng)
        {
            int roll = rng.RandomRange(1, 10);
            if (roll <= 5) return 1;
            if (roll <= 8) return 4;
            return 8;
        }
    }
}
