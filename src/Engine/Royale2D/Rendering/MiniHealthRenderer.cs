using Shared;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    public static class MiniHealthRenderer
    {
        const int SpriteWidth = 21;
        const int SpriteHeight = 5;
        const int CenterYOffset = 19;
        // Further below allied carets' tips, so the two don't crowd
        const int AllyCenterYOffset = CenterYOffset - 2;
        const int MaxHearts = 10;
        const int MagicMaxWidth = 19;

        static readonly Color EmptyHeartColor = new(0x6f, 0x6f, 0x6f);
        static readonly Color FullHeartColor = new(0xff, 0x00, 0x00);
        static readonly Color HalfHeartColor = new(0xde, 0x8c, 0x8c);
        static readonly Color MagicColor = new(0x20, 0xc0, 0x28);

        // Above the master sword and triforce over a holder, but below alliance carets and item gets
        static readonly ZIndex BarZIndex = new(ZIndex.LayerIndexFxGlobal, 0, 1, 0);
        static readonly ZIndex FillZIndex = new(ZIndex.LayerIndexFxGlobal, 0, 1, 1);

        public static void Render(Drawer drawer, Character character)
        {
            if (!ShouldShow(character)) return;

            Point renderPos = character.GetRenderFloatPos();
            int x = MyMath.Floor(renderPos.x) - SpriteWidth / 2;
            bool isAlly = character.IsAlliedWith(character.world.specCharacter);
            int centerYOffset = isAlly ? AllyCenterYOffset : CenterYOffset;
            int y = MyMath.Floor(renderPos.y) - centerYOffset - SpriteHeight / 2;
            if (isAlly && character.world.IsMoonPearlMode())
            {
                RenderMoonPearlSeconds(drawer, character, MyMath.Floor(renderPos.x), y + SpriteHeight / 2 - 2);
                y += 3;
            }
            Assets.GetSprite("hud_mini_health").Render(drawer, x, y, 0, BarZIndex);

            int health = character.health.value;
            int heartCount = Math.Min(character.health.maxValue / 4, MaxHearts);
            for (int i = 0; i < heartCount; i++)
            {
                int heartHealth = health - i * 4;
                Color color = heartHealth >= 4 ? FullHeartColor : heartHealth > 0 ? HalfHeartColor : EmptyHeartColor;
                drawer.DrawPixel(x + 1 + i * 2, y + 1, color, FillZIndex);
            }

            int magicWidth = character.magic.maxValue > 0 ? MagicMaxWidth * character.magic.value / character.magic.maxValue : 0;
            if (magicWidth > 0)
            {
                drawer.DrawRectWH(x + 1, y + 3, magicWidth, 1, true, MagicColor, 0, zIndex: FillZIndex);
            }
        }

        static string[]? secondsTexts;

        // Moon pearl mode allies also show their pearl's seconds left, the energy their survival hinges on
        static void RenderMoonPearlSeconds(Drawer drawer, Character character, int centerX, int centerY)
        {
            int slot = character.inventory.GetFirstItemSlot(ItemType.moonPearl);
            int seconds = slot == -1 ? 0 : Math.Clamp(character.inventory.items[slot]!.quantity, 0, TrainingMode.MoonPearlSeconds);
            secondsTexts ??= Enumerable.Range(0, TrainingMode.MoonPearlSeconds + 1).Select(s => s.ToString()).ToArray();
            string text = secondsTexts[seconds];

            const int IconWidth = 4;
            const int Gap = 1;
            int textWidth = BitmapFont.FromFontType(FontType.NumberWorld).GetTextWidth(text);
            int left = centerX - (IconWidth + Gap + textWidth) / 2;
            Assets.GetSprite("map_moon_pearl").Render(drawer, left + IconWidth / 2, centerY, 0, BarZIndex);
            drawer.DrawText(text, left + IconWidth + Gap, centerY, AlignX.Left, AlignY.Middle, FontType.NumberWorld, FillZIndex);
        }

        public static bool ShouldShow(Character character)
        {
            Character viewer = character.world.specCharacter;
            if (!character.IsAlive() || (character == viewer && !character.world.IsSpectatingTeammate())) return false;
            // Allies' always show. Enemies' take the pendant of wisdom, or them holding a legendary item
            if (character.IsAlliedWith(viewer)) return true;
            if (character.IsHiddenInBush() || character.magicCapeOn) return false;
            return viewer.inventory.HasItem(ItemType.bluePendant) || (PlaytestFlags.RevealLegendaryHolderHealth && IsRevealedLegendaryHolder(character));
        }

        static bool IsRevealedLegendaryHolder(Character character)
        {
            World world = character.world;
            return world.triforceTracker.IsHolder(character) || world.masterSwordTracker.GetRevealedSwordType(character) != null;
        }
    }
}
