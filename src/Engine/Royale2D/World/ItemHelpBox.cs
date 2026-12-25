using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // While the item help control is held, a full width band in the middle of the screen with an item's icon, name, rarity,
    // description and damage: the field item Action would pick up, or else the selected item
    public class ItemHelpBox
    {
        static readonly Color BackdropColor = new(0, 0, 0, 160);
        const int Padding = 5;
        const int IconSize = 16;
        const int IconToNameGap = 4;
        const int LineGap = 3;
        const int DescriptionLineHeight = 8;
        const string DamageLabel = "Damage:";
        const int DamageLabelToHeartsGap = 3;
        const int HeartSpacing = 8;
        // Wrapped once per description, so it keeps the classic width rather than rewrapping when the screen changes
        const int DescriptionMaxWidth = Game.ClassicScreenW - 24;

        // Wrapped once per description rather than every frame
        string wrappedDescription = "";
        BitmapFont? wrappedDescriptionFont;
        List<string> descriptionLines = [];

        public void Render(Drawer drawer, Character character)
        {
            if (!Game.input.IsHeld(Control.ItemHelp) || Menu.current != null) return;
            World world = character.world;
            if (world.gameMode.IsOver() || character.charState is DeathState or UninitializedState) return;
            // Not while spectating someone else after dying
            if (world.mainCharacter?.charState is DeathState) return;
            if (world.fullscreenMap?.isOpen == true || character.fluteScreenData.isInFluteScreen || !character.battleBusData.dropped) return;
            if (GetShownItem(character) is not InventoryItem inventoryItem) return;

            string description = inventoryItem.item.description;
            BitmapFont descriptionFont = BitmapFont.FromFontType(FontType.Small);
            if (description != wrappedDescription || descriptionFont != wrappedDescriptionFont)
            {
                wrappedDescription = description;
                wrappedDescriptionFont = descriptionFont;
                descriptionLines = description == "" ? [] : descriptionFont.WrapText(description, DescriptionMaxWidth);
            }
            (string text, Color color)? rarity = InventoryMenu.GetRarity(world, inventoryItem);
            int damage = Damagers.mainItemDamages.GetValueOrDefault(inventoryItem.item.itemType);

            // The damage row is one more line under the description
            int lineCount = descriptionLines.Count + (damage > 0 ? 1 : 0);
            int height = Padding + IconSize + (rarity != null ? LineGap + DescriptionLineHeight : 0)
                + (lineCount > 0 ? LineGap + (lineCount * DescriptionLineHeight) : 0) + Padding;
            int top = Game.HalfScreenH - (height / 2);
            drawer.DrawRect(0, top, Game.ScreenW, top + height, true, BackdropColor, 0, zIndex: ZIndex.UIGlobal);

            // The icon and name are centered together on one row
            string name = CollectFieldItemPA.GetItemName(world, inventoryItem.item);
            int nameWidth = BitmapFont.FromFontType(FontType.Normal).GetTextWidth(name);
            int rowLeft = Game.HalfScreenW - ((IconSize + IconToNameGap + nameWidth) / 2);
            int rowCenterY = top + Padding + (IconSize / 2);
            Assets.GetSprite("hud_item").Render(drawer, rowLeft + (IconSize / 2), rowCenterY, HUD.GetItemSpriteIndex(character, inventoryItem), ZIndex.UIGlobal);
            drawer.DrawText(name, rowLeft + IconSize + IconToNameGap, rowCenterY, AlignX.Left, AlignY.Middle, zIndex: ZIndex.UIGlobal);

            int y = top + Padding + IconSize + LineGap;
            if (rarity is (string rarityText, Color rarityColor))
            {
                drawer.DrawText(rarityText, Game.HalfScreenW, y, AlignX.Center, zIndex: ZIndex.UIGlobal, fontType: FontType.Small, color: rarityColor);
                y += DescriptionLineHeight + LineGap;
            }
            for (int i = 0; i < descriptionLines.Count; i++)
            {
                drawer.DrawText(descriptionLines[i], Game.HalfScreenW, y + (i * DescriptionLineHeight), AlignX.Center, zIndex: ZIndex.UIGlobal, fontType: FontType.Small);
            }
            if (damage > 0)
            {
                RenderDamage(drawer, damage, Game.HalfScreenW, y + (descriptionLines.Count * DescriptionLineHeight), ZIndex.UIGlobal);
            }
        }

        // "Damage:" followed by a full heart per 4 damage and a half heart for any remainder, centered together
        public static void RenderDamage(Drawer drawer, int damage, int centerX, int y, ZIndex zIndex)
        {
            int heartCount = (damage + 3) / 4;
            int textWidth = BitmapFont.FromFontType(FontType.Small).GetTextWidth(DamageLabel);
            int left = centerX - ((textWidth + DamageLabelToHeartsGap + (heartCount * HeartSpacing) - 1) / 2);
            drawer.DrawText(DamageLabel, left, y, AlignX.Left, zIndex: zIndex, fontType: FontType.Small);

            Sprite heartSprite = Assets.GetSprite("hud_heart");
            int heartsLeft = left + textWidth + DamageLabelToHeartsGap;
            for (int i = 0; i < heartCount; i++)
            {
                // Frame 0 = full, 1 = half
                int frame = (i + 1) * 4 <= damage ? 0 : 1;
                heartSprite.Render(drawer, heartsLeft + (i * HeartSpacing), y, frame, zIndex);
            }
        }

        static InventoryItem? GetShownItem(Character character)
        {
            if (character.charState is IdleState { collectableFieldItem: FieldItem fieldItem } && !fieldItem.isDestroyed)
            {
                return fieldItem.inventoryItem;
            }
            return character.inventory.selectedItem;
        }
    }
}
