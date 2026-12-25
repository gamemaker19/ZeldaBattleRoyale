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

    public class CreateOrJoinInternetMenu : Menu
    {
        readonly InternetServerInfo server;

        public CreateOrJoinInternetMenu(Menu prevMenu, InternetServerInfo server) : base(prevMenu)
        {
            this.server = server;

            title = "INTERNET MATCH";
            SetDefaultFooter($"^/`: Choose, {Control.MenuSelectPrimary}: Select, {Control.MenuBack}: Back");

            menuOptions.Add(new TransitionMenuOption("Create", CreateMatchMenu));
            menuOptions.Add(new TransitionMenuOption("Join", JoinMatchMenu));
            menuOptions.Add(new TransitionMenuOption("List", ListMatchesMenu));
            cursorY = Math.Clamp(Options.main.lastInternetCreateOrJoinMenuIndex, 0, menuOptions.Count - 1);
        }

        Menu CreateMatchMenu()
        {
            Options.main.lastInternetCreateOrJoinMenuIndex = 0;
            return new CreateOnlineMatchMenu(this, OnlineMatchLocalContext.CreateForInternetHost(server), false, false);
        }

        Menu JoinMatchMenu()
        {
            Options.main.lastInternetCreateOrJoinMenuIndex = 1;
            return new JoinMatchByIdMenu(this, OnlineMatchLocalContext.CreateForInternetJoin(server));
        }

        Menu ListMatchesMenu()
        {
            Options.main.lastInternetCreateOrJoinMenuIndex = 2;
            return new OpenMatchListMenu(this, server);
        }
    }
}
