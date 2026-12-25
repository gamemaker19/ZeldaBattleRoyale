namespace Royale2D
{
    public class Dialog
    {
        const int MaxLinesPerPage = 3;
        // The hud_text_box sprite's inside, less the 2px the lines start in from its left edge (see assets/gui/huds), and the same on the right
        const int MaxLineWidth = 176;

        public List<string> pages;

        public Dialog(params string[] pagesParams)
        {
            pages = Paginate(pagesParams);
        }

        // Wraps each page to the text box's width, by the font's own glyph widths, and splits one still too tall for the box into more
        // pages, between sentences where it can. Text with line breaks written in keeps them, and is only split between its lines
        public static List<string> Paginate(params string[] pageTexts)
        {
            BitmapFont font = BitmapFont.FromFontType(FontType.Normal);
            List<string> pages = [];
            foreach (string pageText in pageTexts)
            {
                string text = pageText.TrimEnd();
                if (text.Contains('\n'))
                {
                    AddPages(pages, font.WrapText(text, MaxLineWidth));
                    continue;
                }

                string page = "";
                foreach (string sentence in SplitSentences(text))
                {
                    string joined = page.Length == 0 ? sentence : page + " " + sentence;
                    if (page.Length == 0 || font.WrapText(joined, MaxLineWidth).Count <= MaxLinesPerPage)
                    {
                        page = joined;
                        continue;
                    }
                    AddPages(pages, font.WrapText(page, MaxLineWidth));
                    page = sentence;
                }
                AddPages(pages, font.WrapText(page, MaxLineWidth));
            }
            return pages;
        }

        static void AddPages(List<string> pages, List<string> lines)
        {
            foreach (string[] pageLines in lines.Chunk(MaxLinesPerPage))
            {
                pages.Add(string.Join('\n', pageLines));
            }
        }

        static List<string> SplitSentences(string text)
        {
            List<string> sentences = [];
            int start = 0;
            for (int i = 0; i < text.Length - 1; i++)
            {
                if (text[i] is '.' or '!' or '?' && text[i + 1] == ' ')
                {
                    sentences.Add(text[start..(i + 1)]);
                    start = i + 2;
                }
            }
            sentences.Add(text[start..]);
            return sentences;
        }
    }

    // Deliberately no "in use" lock: any number of characters can talk to the same source at once, since all dialog state is
    // per character. A lock would let one player block an NPC (i.e. a shop) for everyone else by idling in its dialog
    public class DialogSourceComponent : Component
    {
        public Dialog dialog;

        public DialogSourceComponent(Actor actor, Dialog dialog) : base(actor)
        {
            this.dialog = dialog;
        }
    }
}
