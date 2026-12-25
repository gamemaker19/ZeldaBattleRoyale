namespace Royale2D
{
    public class ConfirmationMenu : Menu
    {
        public override bool isRestorable => false;

        public ConfirmationMenu(Menu? prevMenu, Action confirmAction, string topLine) : base(prevMenu)
        {
            title = "CONFIRM ACTION";
            this.topLine = topLine;
            startPos.y = 80;
            SetDefaultFooter($"^/`: Choose, {Control.MenuSelectPrimary}: Select, {Control.MenuBack}: No");

            menuOptions.Add(new MenuOption("Yes", confirmAction));
            menuOptions.Add(new MenuOption("No", GoBack));
        }

        void GoBack()
        {
            ChangeMenu(prevMenu);
        }
    }
}
