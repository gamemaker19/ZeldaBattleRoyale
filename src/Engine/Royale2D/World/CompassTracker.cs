using Pathfinding;
using Shared;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // Each compass shows its holder every unopened chest on the map and points them toward the nearest one outside the Twilight,
    // or once used, does the same for field items. Holding compasses in both modes shows both
    public class CompassTracker
    {
        const int ColorCycleFrames = 90;
        static readonly Color ChestBrownColor = new(150, 90, 30);
        static readonly Color GoldColor = new(255, 215, 70);
        static readonly Color GrayColor = new(100, 100, 110);

        readonly World world;
        // In creation order so every client iterates them the same way. Destroyed ones are pruned each frame
        readonly List<FieldItem> fieldItems = [];
        List<CompassChest>? chests;

        record struct CompassChest(NavMeshNode node, WorldSection section, FdPoint pos, Point mainSectionPos);

        public CompassTracker(World world)
        {
            this.world = world;
        }

        public void OnFieldItemCreated(FieldItem fieldItem)
        {
            fieldItems.Add(fieldItem);
        }

        public void Update()
        {
            fieldItems.RemoveAll(fieldItem => fieldItem.isDestroyed);
        }

        public static void OnUseCompass(Character character)
        {
            InventoryItem compass = character.inventory.selectedItem!;
            compass.compassPointsToLoot = !compass.compassPointsToLoot;
            character.PlaySound("cursor");
        }

        public static bool HasCompass(Character character, bool pointsToLoot)
        {
            List<InventoryItem?> items = character.inventory.items;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] is InventoryItem item && item.itemType == ItemType.compass && item.compassPointsToLoot == pointsToLoot) return true;
            }
            return false;
        }

        public static bool ShowsNav(Character character, bool pointsToLoot)
        {
            if (!PlaytestFlags.CompassNavNeedsSelected) return HasCompass(character, pointsToLoot);
            return character.inventory.selectedItem is InventoryItem item && item.itemType == ItemType.compass && item.compassPointsToLoot == pointsToLoot;
        }

        public Color GetChestColor()
        {
            return Fade(ChestBrownColor, GoldColor);
        }

        public Color GetFieldItemColor()
        {
            return Fade(GrayColor, Color.White);
        }

        // Fades back and forth between the two colors
        Color Fade(Color from, Color to)
        {
            int phase = Game.frameCount % ColorCycleFrames;
            float t = 1 - MathF.Abs(phase / (ColorCycleFrames / 2f) - 1);
            return new Color(
                (byte)(from.R + (to.R - from.R) * t),
                (byte)(from.G + (to.G - from.G) * t),
                (byte)(from.B + (to.B - from.B) * t));
        }

        public void RenderMinimapReveals(Minimap minimap)
        {
            bool showChests = HasCompass(world.specCharacter, false);
            bool showFieldItems = HasCompass(world.specCharacter, true);
            if (!showChests && !showFieldItems) return;

            if (showChests) AddMinimapChests(minimap);
            if (showFieldItems) AddMinimapFieldItems(minimap);
            minimap.DrawAddedPixels();
        }

        // Moon pearl mode's pearls already have their own icons
        void AddMinimapFieldItems(Minimap minimap)
        {
            Color color = GetFieldItemColor();
            bool skipPearls = world.IsMoonPearlMode();
            for (int i = 0; i < fieldItems.Count; i++)
            {
                FieldItem fieldItem = fieldItems[i];
                if (fieldItem.isDestroyed || !IsOnOverworldMap(fieldItem.section)) continue;
                if (skipPearls && fieldItem.inventoryItem.itemType == ItemType.moonPearl) continue;
                minimap.AddPixelOnMinimap(fieldItem.section.GetMainSectionPos(fieldItem.pos).ToFloatPoint(), color);
            }
        }

        void AddMinimapChests(Minimap minimap)
        {
            List<CompassChest> unopenedChests = GetUnopenedChests();
            Color color = GetChestColor();
            for (int i = 0; i < unopenedChests.Count; i++)
            {
                minimap.AddPixelOnMinimap(unopenedChests[i].mainSectionPos, color);
            }
        }

        // Opened chests never close again, so they're dropped as they're found
        List<CompassChest> GetUnopenedChests()
        {
            chests ??= GetChests();
            int kept = 0;
            for (int i = 0; i < chests.Count; i++)
            {
                if (!ChestBNEligibility.IsUnopenedChestNode(chests[i].node)) continue;
                chests[kept++] = chests[i];
            }
            chests.RemoveRange(kept, chests.Count - kept);
            return chests;
        }

        // Gambling game chests are paid minigames rather than loot, and sections with no mapping to the overworld have no spot on the map
        List<CompassChest> GetChests()
        {
            List<CompassChest> result = [];
            HashSet<(WorldSection, GridCoords)> seen = [];
            foreach (NavMeshNode node in world.navMesh.nodes)
            {
                if (node.type != NavMeshNodeType.Chest || node.mapSection is not WorldSection section || node.chestCoords is not GridCoords coords) continue;
                if (section.gamblingGameType != GamblingGameType.None) continue;
                if (!IsOnOverworldMap(section)) continue;
                if (!seen.Add((section, coords))) continue;

                FdPoint chestCenter = new FdPoint(Fd.New(coords.j * 8 + 8), Fd.New(coords.i * 8 + 8));
                result.Add(new CompassChest(node, section, chestCenter, section.GetMainSectionPos(chestCenter).ToFloatPoint()));
            }
            return result;
        }

        bool IsOnOverworldMap(WorldSection section)
        {
            return section == world.mainSection || section.mainSectionChildPos != null || section.indoorMappingToMain != null;
        }

        public bool TryGetNearestChest(Character character, out WorldSection section, out FdPoint pos)
        {
            section = world.mainSection;
            pos = default;
            float nearestDistance = float.MaxValue;
            Point charOverworldPos = character.GetOverworldPos().ToFloatPoint();
            List<CompassChest> unopenedChests = GetUnopenedChests();
            for (int i = 0; i < unopenedChests.Count; i++)
            {
                CompassChest chest = unopenedChests[i];
                if (world.storm.IsPosInStorm(chest.pos, chest.section)) continue;

                float distance = chest.mainSectionPos.DistanceTo(charOverworldPos);
                if (distance < nearestDistance)
                {
                    section = chest.section;
                    pos = chest.pos;
                    nearestDistance = distance;
                }
            }
            return nearestDistance != float.MaxValue;
        }

        // Moon pearl mode's pearls already have their own arrows
        public FieldItem? GetNearestFieldItem(Character character)
        {
            FieldItem? nearest = null;
            float nearestDistance = float.MaxValue;
            Point charOverworldPos = character.GetOverworldPos().ToFloatPoint();
            bool skipPearls = world.IsMoonPearlMode();
            for (int i = 0; i < fieldItems.Count; i++)
            {
                FieldItem fieldItem = fieldItems[i];
                if (fieldItem.isDestroyed || !IsOnOverworldMap(fieldItem.section)) continue;
                if (skipPearls && fieldItem.inventoryItem.itemType == ItemType.moonPearl) continue;
                if (world.storm.IsPosInStorm(fieldItem.pos, fieldItem.section)) continue;

                float distance = fieldItem.section.GetMainSectionPos(fieldItem.pos).ToFloatPoint().DistanceTo(charOverworldPos);
                if (distance < nearestDistance)
                {
                    nearest = fieldItem;
                    nearestDistance = distance;
                }
            }
            return nearest;
        }
    }
}
