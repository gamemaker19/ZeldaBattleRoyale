namespace Royale2D
{
    public class CreateOrJoinLanMenu : Menu
    {
        public CreateOrJoinLanMenu(Menu prevMenu) : base(prevMenu)
        {
            title = "LAN MATCH";
            SetDefaultFooter($"^/`: Choose, {Control.MenuSelectPrimary}: Select, {Control.MenuBack}: Back");

            menuOptions.Add(new TransitionMenuOption("Create", CreateMatchMenu));
            menuOptions.Add(new TransitionMenuOption("Join", JoinMatchMenu));
            cursorY = Math.Clamp(Options.main.lastLanCreateOrJoinMenuIndex, 0, menuOptions.Count - 1);
        }

        Menu CreateMatchMenu()
        {
            Options.main.lastLanCreateOrJoinMenuIndex = 0;
            return new CreateOnlineMatchMenu(this, OnlineMatchLocalContext.CreateForLanHost(), false, false);
        }

        Menu JoinMatchMenu()
        {
            Options.main.lastLanCreateOrJoinMenuIndex = 1;
            return new JoinMatchByIpMenu(this);
        }
    }
}
