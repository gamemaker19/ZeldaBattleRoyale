using Shared;

namespace Royale2D
{
    // Runs a blocking online match create/join off the main thread so the game keeps rendering while it connects, which can take
    // several seconds (e.g. when a UDP handshake packet is lost). No back option while connecting, since a match that finished
    // connecting after the menu was left would need cleaning up
    public class OnlineMatchConnectMenu : Menu
    {
        public override bool isRestorable => false;
        public MenuPos messagePos = new MenuPos(Game.HalfClassicScreenW, 116);
        readonly Task<OnlineMatch> connectTask;
        readonly Menu errorBackMenu;
        readonly Menu lobbyPrevMenu;

        public OnlineMatchConnectMenu(Func<OnlineMatch> connect, Menu errorBackMenu, Menu lobbyPrevMenu, string title) : base(null, errorBackMenu.inGame)
        {
            this.title = title;
            this.errorBackMenu = errorBackMenu;
            this.lobbyPrevMenu = lobbyPrevMenu;
            connectTask = Task.Run(connect);
        }

        public override void Update()
        {
            base.Update();
            if (!connectTask.IsCompleted)
            {
                return;
            }

            if (connectTask.Status == TaskStatus.RanToCompletion)
            {
                OnlineMatch onlineMatch = connectTask.Result;
                Match.current = onlineMatch;
                ChangeMenu(new MatchLobbyMenu(lobbyPrevMenu, onlineMatch));
                return;
            }

            Exception? exception = connectTask.Exception?.GetBaseException();
            Logger.LogRelease($"{title} failed: {exception}");
            ChangeMenu(MessageMenu.CreateErrorMenu(errorBackMenu, title, exception?.Message ?? "Failed to connect."));
        }

        public override void Render()
        {
            base.Render();
            drawer.DrawText("Connecting...", messagePos.x, messagePos.y, alignX: AlignX.Center);
        }
    }
}
