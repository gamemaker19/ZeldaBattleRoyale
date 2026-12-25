using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // Under the viewed character while a status effect lasts, when the status meter option is on. One dark gray bar per status,
    // stacked downward, with a colored line inside that drains leftward as it wears off. Drawn over the roll meter
    public static class StatusMeterRenderer
    {
        const float Width = 16;
        const float BarHeight = 3;
        const float FillMaxWidth = Width - 2;
        const float TopYOffset = 13;
        // Stacked bars share a border row
        const float BarSpacing = BarHeight - 1;

        public static readonly Color BackgroundColor = new(0x40, 0x40, 0x40);
        static readonly Color StunColor = new(0xa0, 0x48, 0xe8);
        static readonly Color FrozenColor = new(0x88, 0xd8, 0xf8);
        static readonly Color BunnyColor = new(0xf8, 0x88, 0xc8);

        static readonly ZIndex BackgroundZIndex = new(ZIndex.LayerIndexFxGlobal, 0, 1, 3);
        static readonly ZIndex FillZIndex = new(ZIndex.LayerIndexFxGlobal, 0, 1, 4);

        public static void Render(Drawer drawer, Character character)
        {
            if (!Options.main.showStatusMeter || character != character.world.specCharacter || !character.IsAlive()) return;

            // Unrounded like the character's own sprite, so the two move together
            Point renderPos = character.GetRenderFloatPos();
            float x = renderPos.x - Width / 2;
            float y = renderPos.y + TopYOffset;

            if (character.charState is StunState stun)
            {
                RenderBar(drawer, x, ref y, stun.framesLeft, stun.stunTime, StunColor);
            }
            else if (character.charState is FrozenState frozen)
            {
                RenderBar(drawer, x, ref y, frozen.framesLeft, frozen.freezeTime, FrozenColor);
            }

            // The storm keeps rebunnifying anyone in it, so there's nothing to count down there
            BunnyComponent bunny = character.bunnyComponent;
            if (bunny.isBunny && bunny.bunnyStartTime > BunnyComponent.StormBunnyTime)
            {
                RenderBar(drawer, x, ref y, bunny.bunnyTime, bunny.bunnyStartTime, BunnyColor);
            }
        }

        static void RenderBar(Drawer drawer, float x, ref float y, int framesLeft, int totalFrames, Color color)
        {
            drawer.DrawRectWH(x, y, Width, BarHeight, true, BackgroundColor, 0, zIndex: BackgroundZIndex);
            // Whole pixels, so the line drains a pixel at a time and only empties as the status ends
            float fillWidth = totalFrames > 0 ? MathF.Ceiling(FillMaxWidth * Math.Clamp(framesLeft, 0, totalFrames) / totalFrames) : 0;
            if (fillWidth > 0)
            {
                drawer.DrawRectWH(x + 1, y + 1, fillWidth, 1, true, color, 0, zIndex: FillZIndex);
            }
            y += BarSpacing;
        }
    }
}
