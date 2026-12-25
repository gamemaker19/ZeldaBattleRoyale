namespace Royale2D
{
    public enum OptionGroup
    {
        General,
        Graphics,
        Hud
    }

    public class OptionGroupsMenu : Menu
    {
        public OptionGroupsMenu(Menu prevMenu, bool inGame) : base(prevMenu, inGame)
        {
            title = "OPTIONS";
            SetDefaultFooter($"{Control.MenuSelectPrimary}: Select, {Control.MenuBack}: Back");

            menuOptions.Add(new TransitionMenuOption("General", () => new OptionsMenu(this, OptionGroup.General)));
            menuOptions.Add(new TransitionMenuOption("Graphics", () => new OptionsMenu(this, OptionGroup.Graphics)));
            menuOptions.Add(new TransitionMenuOption("Interface", () => new OptionsMenu(this, OptionGroup.Hud)));
        }
    }
}
