using Shared;

namespace Royale2D
{
    // The speech bubble over a character who just used a voice command. Only their allies see it, so it can't give them away to enemies
    public static class VoiceBubbleRenderer
    {
        // Tail tip, just over the head. Covers the alliance caret and mini health bar while it shows
        const int TailTipYOffset = 14;
        const int TailHeight = 2;
        const int BoxHeight = 9;
        const int PaddingX = 2;
        // Above everything else over a character's head: alliance carets, mini health bars and anything drawn over a holder
        static readonly ZIndex BoxZIndex = new(ZIndex.LayerIndexFxGlobal, ZIndex.LayerOffsetEverythingAbove + 1, 0, 0);
        static readonly ZIndex TextZIndex = new(ZIndex.LayerIndexFxGlobal, ZIndex.LayerOffsetEverythingAbove + 1, 0, 1);

        public static void Render(Drawer drawer, Character character)
        {
            if (character.voiceBubbleFramesLeft <= 0 || character.lastVoiceCommand is not VoiceCommand command || character.player.muted || !character.world.match.ShowsVoiceCommands()) return;
            if (!character.IsAlive() || !character.IsAlliedWith(character.world.specCharacter)) return;

            // Unrounded like the character's sprite, so it moves with them instead of snapping a pixel behind
            Point renderPos = character.GetRenderFloatPos();
            float centerX = renderPos.x;
            float tailTipY = renderPos.y - TailTipYOffset;
            float boxBottom = tailTipY - TailHeight;
            int textWidth = BitmapFont.FromFontType(FontType.Small).GetTextWidth(command.text, letterSpacing: -1);
            int boxWidth = textWidth + PaddingX * 2;
            float boxLeft = centerX - boxWidth / 2;

            drawer.DrawRectWH(boxLeft, boxBottom - BoxHeight, boxWidth, BoxHeight, true, ChatInput.BoxColor, 0, zIndex: BoxZIndex);
            drawer.DrawPolygon(
                [
                    new Point(centerX, tailTipY),
                    new Point(centerX - TailHeight, boxBottom),
                    new Point(centerX + TailHeight, boxBottom)
                ],
                ChatInput.BoxColor,
                fill: true,
                BoxZIndex);
            drawer.DrawText(command.text, boxLeft + PaddingX, boxBottom - BoxHeight + 1, AlignX.Left, fontType: FontType.Small, zIndex: TextZIndex, letterSpacing: -1);
        }
    }
}
