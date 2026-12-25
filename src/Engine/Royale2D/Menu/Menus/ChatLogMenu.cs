namespace Royale2D
{
    // Doesn't use Menu's maxVisibleOptions scrolling: that scrolls by keeping a cursor in view over menuOptions, whereas
    // this is a cursorless list of raw text lines (custom letter spacing) that scrolls the view directly
    public class ChatLogMenu : Menu
    {
        const int LetterSpacing = -1;
        const int LineHeight = 9;
        const int VisibleLineCount = 15;
        const int MatchTimeY = 47;

        Match match;
        List<string> lines = new List<string>();
        int lastKnownChatLogCount = -1;
        int scrollOffset;

        public MenuPos upCaretPos = new MenuPos(Game.HalfClassicScreenW, 54);
        public MenuPos downCaretPos = new MenuPos(Game.HalfClassicScreenW, 206);

        int MaxScrollOffset => Math.Max(0, lines.Count - VisibleLineCount);

        public ChatLogMenu(Menu prevMenu, Match match) : base(prevMenu, true)
        {
            this.match = match;
            title = "CHAT/EVENT LOG";
            SetDefaultFooter($"^/`: Scroll, {Control.MenuBack}: Back");
            startPos = new MenuPos(26, 66);
            areOptionsReadOnly = true;

            RefreshLines();
        }

        public override void Update()
        {
            base.Update();

            RefreshLines();
            UpdateScroll();
        }

        void UpdateScroll()
        {
            if (Game.input.IsPressed(Control.MenuUp))
            {
                ScrollBy(-1);
            }
            else if (Game.input.IsPressed(Control.MenuDown))
            {
                ScrollBy(1);
            }
        }

        void ScrollBy(int direction)
        {
            int newScrollOffset = Math.Clamp(scrollOffset + direction, 0, MaxScrollOffset);
            if (newScrollOffset != scrollOffset)
            {
                scrollOffset = newScrollOffset;
                Game.PlaySound("cursor");
            }
        }

        void RefreshLines()
        {
            if (match.chatLog.Count == lastKnownChatLogCount)
            {
                return;
            }

            // Opens on the newest lines at the bottom, and stays there as new ones come in unless scrolled up
            bool wasAtBottom = lastKnownChatLogCount == -1 || scrollOffset == MaxScrollOffset;
            lastKnownChatLogCount = match.chatLog.Count;

            lines.Clear();
            for (int i = 0; i < match.chatLog.Count; i++)
            {
                ChatFeedEntry entry = match.chatLog[i];
                // Lobby chat has no match time
                string text = entry.frameNumber < 0 ? entry.text : Helpers.FormatFrameTime(entry.frameNumber) + " - " + entry.text;
                lines.AddRange(BitmapFont.FromFontType(FontType.Small).WrapText(text, Game.ClassicScreenW - (startPos.x * 2), LetterSpacing));
            }

            scrollOffset = wasAtBottom ? MaxScrollOffset : Math.Min(scrollOffset, MaxScrollOffset);
        }

        public override void Render()
        {
            base.Render();

            int matchFrame = match.GetCurrentReplayFrameNumber();
            if (matchFrame >= 0)
            {
                drawer.DrawText("Match time: " + Helpers.FormatFrameTime(matchFrame), Game.HalfClassicScreenW, MatchTimeY, AlignX.Center, AlignY.Middle, fontType: FontType.Small);
            }

            if (lines.Count == 0)
            {
                drawer.DrawText("No chat messages or events yet.", Game.HalfClassicScreenW, startPos.y, AlignX.Center, fontType: FontType.Small);
                return;
            }

            for (int i = 0; i < VisibleLineCount; i++)
            {
                int lineIndex = scrollOffset + i;
                if (lineIndex >= lines.Count)
                {
                    break;
                }

                drawer.DrawText(lines[lineIndex], startPos.x, startPos.y + i * LineHeight, fontType: FontType.Small, letterSpacing: LetterSpacing);
            }

            DrawScrollCarets(upCaretPos.x, upCaretPos.y, downCaretPos.y, scrollOffset > 0, scrollOffset < MaxScrollOffset);
        }
    }
}
