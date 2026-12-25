namespace Royale2D
{
    public class MessageMenu : Menu
    {
        public override bool isRestorable => false;
        // The menu box's inside spans x 22-235 and y 41-212, these leave some room inside its border
        const int MaxTextWidth = 200;
        const int ContentTop = 48;
        const int ContentBottom = 208;
        const int CaptionMessageGap = 8;

        public string caption;
        public string message;
        public Menu nextMenu;
        // Runs after going to nextMenu
        public Action? onContinue;
        FontType captionFontType = FontType.Normal;
        FontType messageFontType;
        int captionY;
        int messageY;

        // The message is wrapped to fit, switching to small text if it's too long and cutting it off if even that overflows.
        // smallText forces the message's font either way instead
        public MessageMenu(Menu nextMenu, string title, string caption, string message, bool? smallText = null) : base(null, nextMenu.inGame)
        {
            this.nextMenu = nextMenu;
            this.title = title;
            this.caption = caption;
            this.message = message;
            if (BitmapFont.FromFontType(FontType.Normal).GetTextWidth(caption) > MaxTextWidth)
            {
                captionFontType = FontType.Small;
                this.caption = BitmapFont.FromFontType(FontType.Small).Ellipsize(caption, MaxTextWidth);
            }
            LayoutMessage(smallText switch
            {
                true => [FontType.Small],
                false => [FontType.Normal],
                null => [FontType.Normal, FontType.Small],
            });
            SetDefaultFooter($"{Control.MenuSelectPrimary}: Continue");
        }

        public static MessageMenu CreateErrorMenu(Menu nextMenu, string title, string errorMessage)
        {
            return new MessageMenu(nextMenu, title, "( ERROR )", errorMessage);
        }

        // The caption and message are centered vertically together in the menu box
        // Uses the first font the message fits in, otherwise cuts it off in the last one
        void LayoutMessage(FontType[] fontTypes)
        {
            int captionHeight = caption == "" ? 0 : BitmapFont.FromFontType(captionFontType).charHeight + CaptionMessageGap;
            int top = ContentTop + captionHeight;
            foreach (FontType fontType in fontTypes)
            {
                BitmapFont font = BitmapFont.FromFontType(fontType);
                List<string> lines = font.WrapText(message, MaxTextWidth);
                int lineHeight = font.charHeight + Drawer.DefaultLineSpacing;
                int maxLines = (ContentBottom - top + Drawer.DefaultLineSpacing) / lineHeight;
                if (lines.Count > maxLines && fontType != fontTypes[^1]) continue;

                if (lines.Count > maxLines)
                {
                    lines.RemoveRange(maxLines, lines.Count - maxLines);
                    lines[^1] = font.Ellipsize(lines[^1], MaxTextWidth);
                }

                int height = captionHeight + (lines.Count * lineHeight) - Drawer.DefaultLineSpacing;
                captionY = ContentTop + ((ContentBottom - ContentTop - height) / 2);
                messageY = captionY + captionHeight;
                messageFontType = fontType;
                message = string.Join("\n", lines);
                return;
            }
        }

        public override void Update()
        {
            base.Update();
            if (Game.input.IsPressed(Control.MenuSelectPrimary))
            {
                ChangeMenu(nextMenu);
                onContinue?.Invoke();
            }
        }

        public override void Render()
        {
            base.Render();
            if (caption != "") drawer.DrawText(caption, Game.HalfClassicScreenW, captionY, alignX: AlignX.Center, fontType: captionFontType);
            drawer.DrawText(message, Game.HalfClassicScreenW, messageY, alignX: AlignX.Center, fontType: messageFontType);
        }
    }

}
