namespace Royale2D
{
    // Every moon pearl on the ground in a moon pearl mode match, for the minimap and bots
    public class MoonPearlTracker
    {
        World world;
        // In creation order so every client iterates them the same way. Destroyed ones are pruned each frame
        public List<FieldItem> fieldItems = [];

        public MoonPearlTracker(World world)
        {
            this.world = world;
        }

        public void OnFieldItemCreated(FieldItem fieldItem)
        {
            if (fieldItem.inventoryItem.itemType == ItemType.moonPearl && world.IsMoonPearlMode()) fieldItems.Add(fieldItem);
        }

        public void Update()
        {
            fieldItems.RemoveAll(fieldItem => fieldItem.isDestroyed);
        }

        static readonly string[] SecondsTexts = Enumerable.Range(0, Inventory.MoonPearlLowSeconds + 1).Select(seconds => seconds.ToString()).ToArray();

        // Above the alliance caret, mini health bar, master sword and triforce, which can all share the spot over a head
        static readonly ZIndex AboveHolderZIndex = new(ZIndex.LayerIndexFxGlobal, ZIndex.LayerOffsetEverythingAbove, 1, 0);
        static readonly ZIndex AboveHolderTextZIndex = new(ZIndex.LayerIndexFxGlobal, ZIndex.LayerOffsetEverythingAbove, 1, 1);

        // A low pearl's icon and seconds left over its holder's head, where the master sword's icon goes. In moon pearl mode it only
        // warns the viewer about their own pearl. Otherwise it shows over anyone whose pearl is draining in the storm, so foes can be seen running out.
        // A spectated teammate already shows their seconds on the mini health bar.
        public void RenderAboveHolder(Drawer drawer, Character character)
        {
            if (world.IsMoonPearlMode() ? character != world.specCharacter || world.IsSpectatingTeammate() : !IsShownDraining(character)) return;
            if (!character.battleBusData.dropped || character.IsDying()) return;
            if (character.charState is MasterSwordPullState or WinState || character.inventory.itemGetTime > 0) return;

            int slot = character.inventory.GetFirstItemSlot(ItemType.moonPearl);
            if (slot == -1) return;
            int seconds = character.inventory.items[slot]!.quantity;
            if (seconds > Inventory.MoonPearlLowSeconds || seconds < 0) return;

            Point renderPos = character.GetRenderFloatPos();
            float y = renderPos.y - MasterSwordTracker.HolderSwordYOffset;
            Assets.GetSprite("field_item").Render(drawer, renderPos.x, y, Items.items[ItemType.moonPearl].spriteIndex, AboveHolderZIndex);
            drawer.DrawText(SecondsTexts[seconds], renderPos.x, y - 1, AlignX.Center, AlignY.Middle, FontType.NumberWorld, AboveHolderTextZIndex);
        }

        bool IsShownDraining(Character character)
        {
            if (!character.inventory.isMoonPearlProtecting) return false;
            return character.IsAlliedWith(world.specCharacter) || !character.IsHiddenInBush();
        }

        // Fades out as the pearl drains, never fully invisible
        const int MinMinimapAlpha = 64;

        public void RenderMinimapIcons(Minimap minimap, bool big)
        {
            if ((Game.frameCount / 30) % 2 != 0) return;

            string spriteName = big ? "map_moon_pearl_big" : "map_moon_pearl";
            foreach (FieldItem fieldItem in fieldItems)
            {
                if (fieldItem.isDestroyed) continue;
                int quantity = Math.Clamp(fieldItem.inventoryItem.quantity, 0, Inventory.MoonPearlModeMaxQuantity);
                byte alpha = (byte)(MinMinimapAlpha + ((255 - MinMinimapAlpha) * quantity / Inventory.MoonPearlModeMaxQuantity));
                minimap.DrawSpriteOnMinimap(spriteName, fieldItem.section.GetMainSectionPos(fieldItem.pos).ToFloatPoint(), new SFML.Graphics.Color(255, 255, 255, alpha));
            }
        }
    }
}
