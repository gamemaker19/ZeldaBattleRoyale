namespace Royale2D
{
    // Tracks the one master sword in the match: its kill count upgrades, and where it is for the minimap
    public class MasterSwordTracker
    {
        // Scaled by the starting player count, so small matches can still level it and big ones don't make it routine
        public readonly int level2Kills;
        public readonly int level3Kills;

        const string GrewToLevel2Text = "The Master Sword grew to level 2";
        const string GrewToLevel3Text = "The Master Sword grew to level 3";

        World world;
        public InventoryItem? item;          // Null until pulled from the pedestal
        public FieldItem? fieldItem;         // The last field item it was dropped as, if any

        public MasterSwordTracker(World world)
        {
            this.world = world;
            int[] chart = PlaytestFlags.MasterSwordLevel2KillsChart;
            // Not counting spectators, which a replay's viewer is one of, or the replay would level the sword at a different kill count
            int playerCount = world.match.players.Count(player => !player.IsSpectator());
            int baseKills = chart[Math.Clamp((playerCount - 1) / 20, 0, chart.Length - 1)];
            level2Kills = world.match.settings.gameModeSettings.masterSwordUpgradeRate switch
            {
                Shared.MasterSwordUpgradeRate.Slow => baseKills * 2,
                Shared.MasterSwordUpgradeRate.Fast => (baseKills + 1) / 2,
                _ => baseKills
            };
            // Like leveling up in an RPG, the next level takes more
            level3Kills = level2Kills + level2Kills * PlaytestFlags.MasterSwordLevel3KillsMultiplier;
        }

        public void OnKill(DamagerType damagerType)
        {
            if (item == null) return;
            ItemType? damagerItem = Damagers.damagers[damagerType].itemType;
            if (damagerItem != ItemType.sword2 && damagerItem != ItemType.sword3 && damagerItem != ItemType.sword4) return;

            item.kills++;
            Shared.GameModeSettings settings = world.match.settings.gameModeSettings;
            if (item.kills == level2Kills)
            {
                if (Items.IsSwitchedOff(settings, ItemType.sword3)) return;
                item.itemType = ItemType.sword3;
                world.hud.AddEventEntry(GrewToLevel2Text);
            }
            else if (item.kills == level3Kills)
            {
                if (Items.IsSwitchedOff(settings, ItemType.sword4)) return;
                item.itemType = ItemType.sword4;
                world.hud.AddEventEntry(GrewToLevel3Text);
            }
        }

        // Dropped, by its holder's death or otherwise. It keeps its level, but kills toward the next start over
        public void OnFieldItemCreated(FieldItem newFieldItem)
        {
            if (item == null || newFieldItem.inventoryItem != item) return;
            fieldItem = newFieldItem;
            item.kills = item.itemType switch
            {
                ItemType.sword4 => level3Kills,
                ItemType.sword3 => level2Kills,
                _ => 0
            };
        }

        // The kills count jumps too, so reaching the old total doesn't announce this again
        public void OnItemUpgraded(InventoryItem upgradedItem)
        {
            if (upgradedItem != item) return;
            bool isLevel3 = item.itemType == ItemType.sword4;
            item.kills = isLevel3 ? level3Kills : level2Kills;
            world.hud.AddEventEntry(isLevel3 ? GrewToLevel3Text : GrewToLevel2Text);
        }

        // False if the sword shouldn't be drawn this frame (lost, or flashed off)
        public bool TryGetMinimapIcon(bool big, out string spriteName, out Point overworldPos, out int frameIndex)
        {
            spriteName = GetSpriteName(big);
            overworldPos = default;
            frameIndex = 0;
            bool held = false;

            if (!IsShownOnMinimap()) return false;
            if (item == null)
            {
                if (world.masterSwordPedestal == null || world.masterSwordPedestal.isPulled) return false;
                overworldPos = world.masterSwordPedestal.section.GetMainSectionPos(world.masterSwordPedestal.pos).ToFloatPoint();
            }
            else if (GetHolder() is Character holder)
            {
                overworldPos = holder.GetOverworldPos().ToFloatPoint();
                held = true;
            }
            else if (fieldItem != null && !fieldItem.isDestroyed)
            {
                overworldPos = fieldItem.section.GetMainSectionPos(fieldItem.pos).ToFloatPoint();
            }
            else
            {
                return false;
            }

            if (held)
            {
                frameIndex = GetHeldFrameIndex();
                return true;
            }
            return (Game.frameCount / 30) % 2 == 0;
        }

        bool IsShownOnMinimap() => world.IsMasterSwordInPedestal() && IsRevealed();

        bool IsRevealed() => PlaytestFlags.GladiatorRevealsMasterSword || !world.IsGladiator();

        // Bots only gang up on a holder the minimap shows
        public Character? GetMinimapShownHolder() => IsShownOnMinimap() ? GetHolder() : null;

        string GetSpriteName(bool big) => GetSpriteName(item?.itemType, big);

        static string GetSpriteName(ItemType? swordType, bool big)
        {
            return swordType switch
            {
                ItemType.sword3 => big ? "map_sword_2_big" : "map_sword_2",
                ItemType.sword4 => big ? "map_sword_3_big" : "map_sword_3",
                _ => big ? "map_sword_big" : "map_sword",
            };
        }

        public int GetHeldFrameIndex() => (Game.frameCount / 4) % 2;

        // Master swords are a prize, so others see who has one. Randomized mode has no tracked sword and can have several, so it checks
        // each character's inventory instead
        public void RenderAboveHolder(Drawer drawer, Character character)
        {
            if (IsAboveHolderHidden(world, character)) return;
            ItemType? swordType = GetRevealedSwordType(character);
            if (swordType == null) return;
            Point renderPos = character.GetRenderFloatPos();
            Assets.GetSprite(GetSpriteName(swordType, true)).Render(drawer, renderPos.x, renderPos.y - HolderSwordYOffset, GetHeldFrameIndex(), ZIndex.FxGlobalAbove);
        }

        // Null if the character holds none, or others aren't shown it
        public ItemType? GetRevealedSwordType(Character character)
        {
            if (!IsRevealed()) return null;
            if (world.IsMasterSwordRandomized()) return GetHeldMasterSwordType(character);
            return IsHolder(character) ? item!.itemType : null;
        }

        // The best master sword tier in the character's slots. Not HasItem, whose debug sword override would count for everyone
        static ItemType? GetHeldMasterSwordType(Character character)
        {
            if (character.IsDying()) return null;
            ItemType? best = null;
            List<InventoryItem?> items = character.inventory.items;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] is not InventoryItem slotItem || !ItemRarityChart.IsMasterSword(slotItem.itemType)) continue;
                if (best == null || slotItem.itemType > best) best = slotItem.itemType;
            }
            return best;
        }

        // Hidden for the viewer themself, and while something else is over the holder's head or showing off: the pull, an item get, the win pose
        public static bool IsAboveHolderHidden(World world, Character character)
        {
            return (character == world.specCharacter && !world.IsSpectatingTeammate())
                || character.charState is MasterSwordPullState or WinState
                || character.inventory.itemGetTime > 0;
        }

        // Just above where the item get animation peaks
        public const int HolderSwordYOffset = 21;

        // Dying/dead characters keep their item list after dropping loot, so skip them or a holder that vanished in a pit would still count.
        // IsAlive isn't enough, since it stays true until the death explosion ends
        public Character? GetHolder()
        {
            // Otherwise a null item would match empty inventory slots
            if (item == null) return null;
            for (int i = 0; i < world.characters.Count; i++)
            {
                if (IsHolder(world.characters[i])) return world.characters[i];
            }
            return null;
        }

        bool IsHolder(Character character)
        {
            if (item == null || character.IsDying()) return false;
            List<InventoryItem?> items = character.inventory.items;
            for (int j = 0; j < items.Count; j++)
            {
                if (items[j] == item) return true;
            }
            return false;
        }
    }
}
