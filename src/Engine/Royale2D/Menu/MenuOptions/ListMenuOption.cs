namespace Royale2D
{
    public class ListMenuOption : MenuOption
    {
        protected Func<int> getIndex;
        private Action<int> setIndex;
        // Kept apart from the base options so the base's left/right cycling doesn't also run
        protected List<string> listOptions;
        // Wraps past either end instead of stopping, i.e. so a two-option list toggles with either left or right
        private bool wrap;
        // Greyed out and can't be changed
        protected bool disabled;
        protected static readonly SFML.Graphics.Color DisabledColor = new(128, 128, 128);

        public ListMenuOption(string text, List<string> options, Func<int> getIndex, Action<int> setIndex, bool wrap = false, bool disabled = false) : base(text)
        {
            this.getIndex = getIndex;
            this.setIndex = setIndex;
            listOptions = options;
            this.wrap = wrap;
            this.disabled = disabled;
        }

        public override void Update()
        {
            base.Update();
            if (disabled) return;
            int currentIndex = getIndex();
            if (Game.input.IsPressed(Control.MenuLeft))
            {
                int newIndex = wrap ? Menu.WrapIndex(currentIndex, -1, listOptions.Count, Control.MenuLeft) : Math.Max(0, currentIndex - 1);
                if (newIndex != currentIndex) setIndex(newIndex);
            }
            else if (Game.input.IsPressed(Control.MenuRight))
            {
                int newIndex = wrap ? Menu.WrapIndex(currentIndex, 1, listOptions.Count, Control.MenuRight) : Math.Min(listOptions.Count - 1, currentIndex + 1);
                if (newIndex != currentIndex) setIndex(newIndex);
            }
        }

        public override void Render(Drawer drawer, int x, int y)
        {
            drawer.DrawText(text + listOptions[getIndex()], x, y, fontType: fontType, color: disabled ? DisabledColor : textColor);
        }
    }

}
