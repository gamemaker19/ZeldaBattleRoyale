using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // Under the viewed character while their roll recharges, when the roll meter option is on. A dark gray ring with a yellow
    // one inside it that wraps clockwise from the top as the cooldown runs out
    public static class RollMeterRenderer
    {
        const float OuterRadius = 5.5f;
        const float InnerRadius = 3f;
        const float FillOuterRadius = 4.75f;
        const float FillInnerRadius = 3.5f;
        const float CenterYOffset = 20;

        static readonly Color BackgroundColor = new(0x40, 0x40, 0x40);
        static readonly Color FillColor = new(0xf8, 0xd8, 0x30);

        static readonly ZIndex BackgroundZIndex = new(ZIndex.LayerIndexFxGlobal, 0, 1, 1);
        static readonly ZIndex FillZIndex = new(ZIndex.LayerIndexFxGlobal, 0, 1, 2);
        static readonly ZIndex ArrowZIndex = new(ZIndex.LayerIndexFxGlobal, 0, 1, 0);
        const float ArrowHalfSize = 2.5f;

        // Reused every frame, which works since only the viewed character's meter draws
        static readonly RingArcDrawable background = new();
        static readonly RingArcDrawable fill = new();
        static readonly List<Point> arrowPoints = [];

        public static void Render(Drawer drawer, Character character)
        {
            if (!Options.main.showRollMeter || character != character.world.specCharacter || !character.IsAlive()) return;

            int cooldownFrames = RollState.GetCooldownFrames(character);
            int elapsedFrames = character.world.frameNum - character.rollExitFrame;
            if (elapsedFrames >= cooldownFrames) return;

            // Unrounded like the character's own sprite, so the two move together
            Point renderPos = character.GetRenderFloatPos();
            float centerX = renderPos.x;
            float centerY = renderPos.y + CenterYOffset;

            background.Set(centerX, centerY, InnerRadius, OuterRadius, 1, BackgroundColor);
            drawer.DrawDrawable(background, BackgroundZIndex);

            float progress = (float)Math.Max(elapsedFrames, 0) / cooldownFrames;
            if (progress > 0)
            {
                fill.Set(centerX, centerY, FillInnerRadius, FillOuterRadius, progress, FillColor);
                drawer.DrawDrawable(fill, FillZIndex);
            }

            // Arrowhead at the top pointing clockwise, so the ring reads as a roll
            float arrowY = centerY - (OuterRadius + InnerRadius) / 2;
            arrowPoints.Clear();
            arrowPoints.Add(new Point(centerX - ArrowHalfSize + 1, arrowY - ArrowHalfSize));
            arrowPoints.Add(new Point(centerX + ArrowHalfSize, arrowY));
            arrowPoints.Add(new Point(centerX - ArrowHalfSize + 1, arrowY + ArrowHalfSize));
            drawer.DrawPolygon(arrowPoints, BackgroundColor, true, ArrowZIndex);
        }
    }
}
