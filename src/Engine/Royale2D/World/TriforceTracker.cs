namespace Royale2D
{
    // Reveals every triforce in the match to everyone, on the map and over holders' heads. There can be several, found or from spawn items,
    // unless limited to one. Drawn in the same spot as the master sword's icons, but under them
    public class TriforceTracker
    {
        static readonly ZIndex AboveHolderZIndex = new ZIndex(ZIndex.LayerIndexFxGlobal, 0, 0, -1);

        World world;
        // In creation order so every client iterates them the same way. Destroyed ones are pruned each frame
        List<FieldItem> fieldItems = [];

        public TriforceTracker(World world)
        {
            this.world = world;
        }

        public void OnFieldItemCreated(FieldItem fieldItem)
        {
            if (fieldItem.inventoryItem.itemType == ItemType.triforce) fieldItems.Add(fieldItem);
        }

        public IReadOnlyList<FieldItem> GetFieldItems() => fieldItems;

        public void Update()
        {
            if (fieldItems.Count > 0) fieldItems.RemoveAll(fieldItem => fieldItem.isDestroyed);
        }

        public void RenderMinimapIcons(Minimap minimap, bool big)
        {
            string spriteName = big ? "map_triforce_big" : "map_triforce";
            for (int i = 0; i < world.characters.Count; i++)
            {
                Character character = world.characters[i];
                if (!IsHolder(character)) continue;
                minimap.DrawSpriteOnMinimap(spriteName, character.GetOverworldPos().ToFloatPoint(), SFML.Graphics.Color.White, world.masterSwordTracker.GetHeldFrameIndex());
            }

            if ((Game.frameCount / 30) % 2 != 0) return;
            for (int i = 0; i < fieldItems.Count; i++)
            {
                FieldItem fieldItem = fieldItems[i];
                if (fieldItem.isDestroyed) continue;
                minimap.DrawSpriteOnMinimap(spriteName, fieldItem.section.GetMainSectionPos(fieldItem.pos).ToFloatPoint(), SFML.Graphics.Color.White);
            }
        }

        public void RenderAboveHolder(Drawer drawer, Character character)
        {
            if (!IsHolder(character) || MasterSwordTracker.IsAboveHolderHidden(world, character)) return;
            Point renderPos = character.GetRenderFloatPos();
            Assets.GetSprite("map_triforce_big").Render(drawer, renderPos.x, renderPos.y - MasterSwordTracker.HolderSwordYOffset, world.masterSwordTracker.GetHeldFrameIndex(), AboveHolderZIndex);
        }

        // Leaves out spawn item triforces, since several players can start with one
        public bool IsFoundOnMapHolder(Character character)
        {
            return IsHolder(character) && HoldsFoundOnMapTriforce(character);
        }

        static bool HoldsFoundOnMapTriforce(Character character)
        {
            List<InventoryItem?> items = character.inventory.items;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] is { itemType: ItemType.triforce, foundOnMap: true }) return true;
            }
            return false;
        }

        // Spawn item holders have no real position until they drop in
        public bool IsHolder(Character character)
        {
            return character.battleBusData.dropped && !character.IsDying() && character.inventory.HasTriforce();
        }
    }
}
