namespace Royale2D
{
    // Opens a submenu with menu right or select, marked by a right chevron
    public class SubmenuMenuOption : MenuOption
    {
        const int ChevronGap = 4;

        Func<Menu> newMenuFunc;

        public SubmenuMenuOption(string text, Func<Menu> newMenuFunc) : base(text)
        {
            this.newMenuFunc = newMenuFunc;
            createSubmenu = newMenuFunc;
        }

        public override void Update()
        {
            base.Update();
            if (Game.input.IsPressed(Control.MenuRight) || Game.input.IsPressed(Control.MenuSelectPrimary))
            {
                Menu.ChangeMenu(newMenuFunc.Invoke());
            }
        }

        public override void Render(Drawer drawer, int x, int y)
        {
            SFML.Graphics.Color? color = textColor;
            float textWidth = drawer.DrawText(text, x, y, fontType: fontType, color: color);
            drawer.DrawText(">", x + textWidth + ChevronGap, y, fontType: fontType, color: color);
        }
    }
}
