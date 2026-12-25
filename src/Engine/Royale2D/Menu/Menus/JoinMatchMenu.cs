using System.Net;

namespace Royale2D
{
    public class JoinMatchByIdMenu : EnterTextMenu
    {
        OnlineMatchLocalContext localContext;
        public JoinMatchByIdMenu(Menu prevMenu, OnlineMatchLocalContext localContext) :
            base(prevMenu, "JOIN MATCH", "Enter match ID:", 10, null)
        {
            this.localContext = localContext;
            submitAction = OnSubmit;
        }

        public void OnSubmit(string input)
        {
            if (!int.TryParse(input.Trim(), out int matchId) || matchId <= 0)
            {
                ChangeMenu(MessageMenu.CreateErrorMenu(this, title, "Enter a positive match ID number."));
                return;
            }

            OnlineMatchLocalContext joinLocalContext = localContext;
            ChangeMenu(new OnlineMatchConnectMenu(() => OnlineMatch.Join(matchId, joinLocalContext), this, this, title));
        }
    }

    // LAN matches join by IP because there's no dedicated relay server concept in this mode; one LAN machine hosts a relay server with a single match within or alongside the game client
    public class JoinMatchByIpMenu : EnterTextMenu
    {
        public JoinMatchByIpMenu(Menu prevMenu) : this(prevMenu, null)
        {
        }

        public JoinMatchByIpMenu(Menu prevMenu, string? relayServerIp) :
            base(prevMenu, "JOIN MATCH", relayServerIp == null ? "Enter LAN IP Address:" : "Enter match ID:", 45, null)
        {
            if (relayServerIp == null)
            {
                text = Options.main.lastLanJoinIp;
            }
            submitAction = OnSubmit;
        }

        public void OnSubmit(string input)
        {
            string ip = input.Trim();
            Options.main.lastLanJoinIp = ip;
            ChangeMenu(new OnlineMatchConnectMenu(() => OnlineMatch.JoinFirstOpenMatch(OnlineMatchLocalContext.CreateForLanJoin(ip)), this, this, title));
        }
    }
}
