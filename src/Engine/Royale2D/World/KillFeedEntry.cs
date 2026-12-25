namespace Royale2D
{
    public class KillFeedEntry
    {
        const int IconGap = 5;
        const int LetterSpacing = -1;
        // Half scale drops every other pixel unless there are spare output pixels to show it with, i.e. high fidelity at 2x+ (same check as main menu's hq background)
        static float IconScale => Game.highFidelity && MathF.Min((float)Game.windowW / Game.ScreenW, (float)Game.windowH / Game.ScreenH) >= 2 ? 0.5f : 0.75f;

        public int time;
        public string? text;
        public Character? victim;
        public Character? killer;
        // The character a custom text entry is about, if any
        public Character? subject;
        public DamagerType? damagerType;

        public Damager? damager => damagerType != null ? Damagers.damagers[damagerType.Value] : null;

        public KillFeedEntry(string text, Character? subject = null)
        {
            this.text = text;
            this.subject = subject;
        }

        public KillFeedEntry(DamagerType damagerType, Character victim, Character? killer)
        {
            this.damagerType = damagerType;
            this.victim = victim;
            this.killer = killer;

            // With the storm hidden, the darkness itself is what kills
            if (damagerType == DamagerType.storm && victim.world.storm.isHidden)
            {
                text = victim.player.displayName + " was engulfed in darkness";
            }
            else if (damager != null && damager.Value.killFeedVerb != "" && killer != null && killer != victim)
            {
                text = killer.player.displayName + " " + damager.Value.killFeedVerb + " " + victim.player.displayName;
            }
            else if (damager != null && damager.Value.selfKillFeedSuffix != "" && killer == victim)
            {
                text = victim.player.displayName + " " + damager.Value.selfKillFeedSuffix;
            }
            else if (damager != null && damager.Value.killFeedSuffix != "")
            {
                text = victim.player.displayName + " " + damager.Value.killFeedSuffix;
            }
        }

        public bool Involves(Character? character)
        {
            return character != null && (victim == character || killer == character || subject == character);
        }

        bool IsKillByOther => killer != null && victim != killer;

        // Drawn width. The negative letter spacing overlaps each glyph's outline with the next one's, which the last glyph has none of
        public float GetWidth()
        {
            BitmapFont font = BitmapFont.FromFontType(FontType.Small);
            if (text != null)
            {
                return font.GetTextWidth(text, LetterSpacing) - LetterSpacing;
            }
            if (damager == null || victim == null)
            {
                return 0;
            }

            (string spriteName, int frameIndex) = damager.Value.GetKillfeedSpriteAndIndex();
            float spriteWidth = Assets.GetSprite(spriteName).frames[frameIndex].rect.w * IconScale;
            float killerNameWidth = IsKillByOther ? font.GetTextWidth(killer!.player.displayName, LetterSpacing) + IconGap : 0;
            return killerNameWidth + spriteWidth + IconGap + font.GetTextWidth(victim.player.displayName, LetterSpacing) - LetterSpacing;
        }

        public void Render(Drawer drawer, Point pos)
        {
            // Custom text scenario like "Player claimed master sword"
            if (text != null)
            {
                drawer.DrawText(text, pos.x, pos.y, AlignX.Left, AlignY.Middle, fontType: FontType.Small, letterSpacing: LetterSpacing);
            }
            // Scenario 1: player A kills player B. Do [PLAYER A] [DAMAGER ICON] [PLAYER B]
            // Scenario 2: player A kills themself or dies from env damage. Just do [DAMAGER ICON] [PLAYER]
            else if (damager != null && victim != null)
            {
                float killerNameWidth = IsKillByOther ? drawer.DrawText(killer!.player.displayName, pos.x, pos.y, AlignX.Left, AlignY.Middle, fontType: FontType.Small, letterSpacing: LetterSpacing) + IconGap : 0;
                (string spriteName, int frameIndex) = damager.Value.GetKillfeedSpriteAndIndex();
                Sprite sprite = Assets.GetSprite(spriteName);
                float spriteWidth = sprite.frames[frameIndex].rect.w * IconScale;
                float spritePosXOff = killerNameWidth + (spriteWidth / 2);
                float victimPosXOff = spritePosXOff + (spriteWidth / 2) + IconGap;
                // Half a pixel down centers it on the text, where high fidelity has the spare output pixels to show it
                sprite.Render(drawer, pos.x + spritePosXOff, pos.y + 0.5f, frameIndex, overrideXScale: IconScale, overrideYScale: IconScale);
                drawer.DrawText(victim.player.displayName, pos.x + victimPosXOff, pos.y, AlignX.Left, AlignY.Middle, fontType: FontType.Small, letterSpacing: LetterSpacing);
            }
        }
    }
}
