namespace Royale2D
{
    public class JoinMatchByIdMenu : EnterTextMenu
    {
        readonly InternetServerInfo server;
        public JoinMatchByIdMenu(Menu prevMenu, InternetServerInfo server) :
            base(prevMenu, "JOIN MATCH", "Enter match ID:", 10, null)
        {
            this.server = server;
            submitAction = OnSubmit;
        }

        public void OnSubmit(string input)
        {
            if (!int.TryParse(input.Trim(), out int matchId) || matchId <= 0)
            {
                ChangeMenu(MessageMenu.CreateErrorMenu(this, title, "Enter a positive match ID number."));
                return;
            }

            OnlineMatchLocalContext localContext = OnlineMatchLocalContext.CreateForInternetJoin(server, matchId);
            ChangeMenu(new OnlineMatchConnectMenu(() => OnlineMatch.Join(localContext), this, this, title));
        }
    }

    // The host's game runs a relay server with a single match, so its IP is all that's needed to join
    public class JoinMatchByIpMenu : EnterTextMenu
    {
        public JoinMatchByIpMenu(Menu prevMenu) :
            base(prevMenu, "JOIN MATCH", "Enter LAN IP Address:", 45, null)
        {
            text = Options.main.lastLanJoinIp;
            submitAction = OnSubmit;
        }

        public void OnSubmit(string input)
        {
            string ip = input.Trim();
            Options.main.lastLanJoinIp = ip;
            ChangeMenu(new OnlineMatchConnectMenu(() => OnlineMatch.Join(OnlineMatchLocalContext.CreateForLanJoin(ip)), this, this, title));
        }
    }
}
