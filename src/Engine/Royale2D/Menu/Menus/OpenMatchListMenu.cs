namespace Royale2D
{
    // Lists the master server's matches that haven't started. The list is fetched off the main thread so the game keeps rendering
    public class OpenMatchListMenu : Menu
    {
        const string Title = "MATCH LIST";
        const int RightMargin = 20;
        public MenuPos messagePos = new MenuPos(Game.HalfClassicScreenW, 116);
        readonly InternetServerInfo server;
        Task<List<OpenMatchInfo>>? fetchTask;
        string message = "";

        public OpenMatchListMenu(Menu prevMenu, InternetServerInfo server) : base(prevMenu)
        {
            this.server = server;
            title = Title;
            maxVisibleOptions = 8;
            StartFetch();
        }

        void StartFetch()
        {
            menuOptions.Clear();
            cursorY = 0;
            message = "Loading...";
            SetDefaultFooter($"{Control.MenuBack}: Back");
            fetchTask = Task.Run(() => MasterServerClient.GetOpenMatches(server.host, Options.main.GetRequestTimeoutSeconds()));
        }

        public override void Update()
        {
            if (fetchTask != null && fetchTask.IsCompleted)
            {
                Task<List<OpenMatchInfo>> completedTask = fetchTask;
                fetchTask = null;
                if (completedTask.Status != TaskStatus.RanToCompletion)
                {
                    string error = completedTask.Exception?.GetBaseException().Message ?? "Failed to get matches.";
                    ChangeMenu(MessageMenu.CreateErrorMenu(prevMenu!, Title, error));
                    return;
                }
                ShowMatches(completedTask.Result);
            }
            else if (fetchTask == null && Game.input.IsPressed(Control.MenuSelectSecondary))
            {
                StartFetch();
            }
            base.Update();
        }

        void ShowMatches(List<OpenMatchInfo> openMatches)
        {
            message = openMatches.Count == 0 ? "No open matches." : "";
            BitmapFont font = BitmapFont.FromFontType(FontType.Normal);
            int maxTextWidth = Game.ClassicScreenW - RightMargin - startPos.x;
            foreach (OpenMatchInfo openMatch in openMatches)
            {
                int matchId = openMatch.matchId;
                string text = $"{MatchSettings.GetDisplayName(matchId, openMatch.matchName)} ({openMatch.playerCount})";
                if (font.GetTextWidth(text) > maxTextWidth) text = font.Ellipsize(text, maxTextWidth);
                menuOptions.Add(new MenuOption(text, () => JoinMatch(matchId)));
            }
            string joinFooter = menuOptions.Count > 0 ? $"{Control.MenuSelectPrimary}: Join, " : "";
            SetDefaultFooter($"{joinFooter}{Control.MenuSelectSecondary}: Refresh, {Control.MenuBack}: Back");
        }

        void JoinMatch(int matchId)
        {
            OnlineMatchLocalContext localContext = OnlineMatchLocalContext.CreateForInternetJoin(server, matchId);
            // Back from an error re-fetches the list, since the failed match has likely started or closed
            Menu errorBackMenu = new OpenMatchListMenu(prevMenu!, server);
            ChangeMenu(new OnlineMatchConnectMenu(() => OnlineMatch.Join(localContext), errorBackMenu, prevMenu!, Title));
        }

        public override void Render()
        {
            base.Render();
            if (message != "")
            {
                drawer.DrawText(message, messagePos.x, messagePos.y, alignX: AlignX.Center);
            }
        }
    }
}
