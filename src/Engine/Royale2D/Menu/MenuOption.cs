namespace Royale2D
{
    public class MenuOption
    {
        public string text;
        public Action selectAction;
        public Action<string>? selectActionWithOption = null;
        // Set by options that open a submenu, so InGameMenuMemory can reopen it
        public Func<Menu?>? createSubmenu;

        // Only used by main menu right now, think of an ECS and/or builder pattern here...
        public List<string> options = new List<string>();
        public int selectedOptionIndex;
        public int time;
        public bool active;
        public FontType fontType = FontType.Normal;
        // Drawn in Colors.ModifiedSetting while true, i.e. when a setting differs from its default
        public Func<bool>? isModified;
        // Shown in a box at the bottom of the menu while this option is highlighted. Up to 3 lines once wrapped
        public string helpText = "";
        protected SFML.Graphics.Color? textColor => isModified?.Invoke() == true ? Colors.ModifiedSetting : null;

        public MenuOption AddOptions(List<string> options)
        {
            this.options = options;
            return this;
        }

        public MenuOption(string text, List<string>? options = null)
        {
            this.text = text;
            selectAction = () => { };
            this.options = options ?? new List<string>();
        }

        public MenuOption(string text, Action updateAction)
        {
            this.text = text;
            this.selectAction = updateAction;
        }

        const int CaretGap = 4;

        public virtual void Render(Drawer drawer, int x, int y)
        {
            drawer.DrawText(text, x, y, fontType: fontType, color: textColor);
            if (options.Count > 0 && active)
            {
                int xPos = 180;
                string optionText = options[selectedOptionIndex];
                float optionTextWidth = drawer.DrawText(optionText, xPos, y, alignX: AlignX.Center, fontType: fontType);
                if (options.Count > 1 && time % 60 < 30)
                {
                    float halfWidth = optionTextWidth / 2;
                    drawer.DrawText("<", xPos - halfWidth - CaretGap, y, alignX: AlignX.Right, fontType: fontType);
                    drawer.DrawText(">", xPos + halfWidth + CaretGap, y, alignX: AlignX.Left, fontType: fontType);
                }
            }
        }

        public virtual void Update()
        {
            if (Game.input.IsPressed(Control.MenuSelectPrimary))
            {
                if (selectActionWithOption != null && options.Count > 0)
                {
                    selectActionWithOption.Invoke(options[selectedOptionIndex]);
                }
                else
                {
                    selectAction.Invoke();
                }
            }

            if (options.Count > 0)
            {
                if (Game.input.IsPressed(Control.MenuLeft))
                {
                    selectedOptionIndex = Menu.WrapIndex(selectedOptionIndex, -1, options.Count, Control.MenuLeft);
                }
                else if (Game.input.IsPressed(Control.MenuRight))
                {
                    selectedOptionIndex = Menu.WrapIndex(selectedOptionIndex, 1, options.Count, Control.MenuRight);
                }
            }

            time++;
        }
    }
}
