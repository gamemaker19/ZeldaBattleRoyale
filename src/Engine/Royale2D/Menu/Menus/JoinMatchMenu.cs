namespace Royale2D
{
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
