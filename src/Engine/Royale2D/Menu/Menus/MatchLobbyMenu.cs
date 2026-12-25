using Shared;

using Color = SFML.Graphics.Color;

namespace Royale2D
{
    public class MatchLobbyMenu : Menu
    {
        const string StartMatchErrorTitle = "Couldn't start match.";
        const string ChangeTeamErrorTitle = "Couldn't change team.";
        const int MaxPlayerLineHeight = 12;
        const int MinPlayerLineHeight = 7;
        const int HeaderLineHeight = 10;
        const int PlayerListBottomY = 199;

        // Chat overlays the bottom of the player list, the input box resting on the start prompt and the feed stacked above it
        const int ChatX = 22;
        const int ChatWidth = 214;
        const int ChatInputY = PlayerListBottomY - ChatInput.BoxHeight;
        const int ChatLineHeight = 9;
        // Above the player list's skin sprites, which draw at UIGlobal
        static readonly ZIndex ChatZIndex = ZIndex.FromLayerIndex(ZIndex.LayerIndexUIGlobal, ZIndex.LayerOffsetEverythingAbove);
        readonly ChatInput chatInput = new();
        readonly MapPreview mapPreview = new();

        public MenuPos matchIdPos;
        public MenuPos matchInfoPos;
        public MenuPos headerEndX;
        const int HeaderTextGap = 8;
        readonly string serverText;

        public MenuPos topLeftHeaderPos;
        public MenuPos header1X;
        public MenuPos middleHeaderX;
        public MenuPos endHeaderX;

        public OnlineMatch match;
        public bool isHost => match.isHost;
        int autoStartRetryFrames;
        const int AutoStartRetryDelayFrames = 30;
        // What the footer was last built for, null before the first build
        (bool isHost, bool isTeams, bool chatActive, bool chatEnabled, bool hasMapPreview)? footerState;

        // Two-line footer for host controls. It's declared up front since the host can change while the lobby is open
        public MatchLobbyMenu(Menu prevMenu, OnlineMatch match) : base(prevMenu, twoLineFooter: true)
        {
            this.match = match;
            title = "MATCH LOBBY";

            mapPreview.SetMap(match.settings.mapName);
            UpdateFooter();

            // Default is (40,50)
            startPos = new MenuPos(35, 83);

            matchIdPos = new MenuPos(24, 43);
            matchInfoPos = new MenuPos(matchIdPos.x, matchIdPos.y + HeaderLineHeight);
            headerEndX = new MenuPos(234, 0);

            BitmapFont font = BitmapFont.FromFontType(FontType.Small);
            int maxServerTextWidth = headerEndX.x - matchIdPos.x - font.GetTextWidth("Match Id: " + match.settings.matchId) - HeaderTextGap;
            serverText = match.lobbyServerText;
            if (font.GetTextWidth(serverText) > maxServerTextWidth) serverText = font.Ellipsize(serverText, maxServerTextWidth);

            topLeftHeaderPos = new MenuPos(28, 67);
            header1X = new MenuPos(130, 0);
            middleHeaderX = new MenuPos(165, 0);
            endHeaderX = new MenuPos(Game.ClassicScreenW - 50, 0);

            UpdateMatchOptions();
        }

        public override void Update()
        {
            // The relay server starts the match once everyone has submitted
            if (match.choosingSpawnItems && !match.started)
            {
                ChangeMenu(match.mainPlayer.IsSpectator() ? new SpawnItemsWaitingMenu(match) : new OnlineChoiceItemsMenu(match));
                return;
            }

            // While the chat box is open, input capture hides every control from the rest of the lobby
            UpdateChat();
            // A dev console command can leave the lobby
            if (current != this) return;
            // The host can change the map while the lobby is open
            mapPreview.SetMap(match.settings.mapName);
            mapPreview.Update(canShow: !chatInput.active);
            // The relay server has started the match, so leaving now would leave the others without a host. Its start sync arrives shortly
            if (match.startRequested) return;

            // Handled before base back, which would leave right away
            if (Game.input.IsPressed(Control.MenuBack))
            {
                string confirmationTitle = "Are you sure you want to leave?";
                if (isHost && match.localContext.inProcRelayServer)
                {
                    confirmationTitle += "\nThis will close the lobby for everyone.";
                }
                ChangeMenu(new ConfirmationMenu(this, LeaveLobby, confirmationTitle));
                return;
            }

            base.Update();
            UpdateFooter();
            UpdateMatchOptions();
            TryAutoStartMatch();

            if (match.isHost && !match.started && !match.startRequested)
            {
                if (Game.input.IsFreshPressed(Control.MenuLeft))
                {
                    ChangeSelectedPlayerAlliance(-1);
                }
                else if (Game.input.IsFreshPressed(Control.MenuRight))
                {
                    ChangeSelectedPlayerAlliance(1);
                }

                if (Game.input.IsPressed(Control.MenuStart))
                {
                    StartMatch();
                    return;
                }
                else if (Game.input.IsPressed(Control.MenuSelectSecondary))
                {
                    ChangeMenu(new CreateOnlineMatchMenu(this, match.localContext, false, false, true));
                    return;
                }
            }
        }

        System.Text.StringBuilder matchIdTextSb = new();
        System.Text.StringBuilder mapTextSb = new();
        System.Text.StringBuilder botCountTextSb = new();
        public override void Render()
        {
            base.Render();

            drawer.DrawText(matchIdTextSb.Clear().Append("Match Id: ").AppendFormatted(match.settings.matchId), matchIdPos.x, matchIdPos.y, fontType: FontType.Small);
            if (serverText != "")
            {
                drawer.DrawText(serverText, headerEndX.x, matchIdPos.y, fontType: FontType.Small, alignX: AlignX.Right);
            }
            drawer.DrawText(mapTextSb.Concat("Map: ", Assets.maps.TryGetValue(match.settings.mapName, out MapWorkspace? map) ? map.displayName : match.settings.mapName), matchInfoPos.x, matchInfoPos.y, fontType: FontType.Small);
            drawer.DrawText(botCountTextSb.Clear().Append("Bots: ").AppendFormatted(GetBotCount()), headerEndX.x, matchInfoPos.y, fontType: FontType.Small, alignX: AlignX.Right);
            drawer.DrawText("Player", topLeftHeaderPos.x, topLeftHeaderPos.y, fontType: FontType.Small);
            drawer.DrawText(GetAllianceHeader(), header1X.x, topLeftHeaderPos.y, fontType: FontType.Small);
            drawer.DrawText("Status", middleHeaderX.x, topLeftHeaderPos.y, fontType: FontType.Small);
            drawer.DrawText("Ping", endHeaderX.x, topLeftHeaderPos.y, fontType: FontType.Small);
            RenderChat();
            mapPreview.Render(drawer);
        }

        void RenderChat()
        {
            List<ChatFeedEntry> feed = match.chatFeed.entries;
            for (int i = 0; i < feed.Count; i++)
            {
                int y = ChatInputY - ((feed.Count - i) * ChatLineHeight);
                drawer.DrawRectWH(ChatX, y, ChatWidth, ChatLineHeight, true, ChatInput.BoxColor, 0, zIndex: ChatZIndex);
                drawer.DrawText(feed[i].text, ChatX + 2, y + 1, AlignX.Left, fontType: FontType.Small, zIndex: ChatZIndex, letterSpacing: -1);
            }

            if (chatInput.active)
            {
                chatInput.Render(drawer, new Point(ChatX, ChatInputY), ChatWidth, ChatZIndex);
            }
        }

        void UpdateChat()
        {
            match.chatFeed.Update();

            if (chatInput.active)
            {
                // The host can turn chat off while it's open
                if (!IsChatEnabled()) chatInput.Deactivate();
                else chatInput.Update(match);
            }
            else if (IsChatEnabled() && Game.input.IsPressed(Control.ChatAll))
            {
                chatInput.Activate(teammatesOnly: false);
            }
        }

        // The lobby only has all chat
        bool IsChatEnabled()
        {
            return match.CanOpenChat(teammatesOnly: false);
        }

        // Covers every way out of the lobby (the match starting, spawn item picks, leaving, being kicked by a disconnect or the
        // match ending), so the box never outlives the lobby or comes back open when returning to it
        protected override void OnLeave()
        {
            chatInput.Deactivate();
            mapPreview.UnloadImage();
        }

        void LeaveLobby()
        {
            if (!match.started)
            {
                Match.current?.Leave("", false);
            }
            ChangeMenu(prevMenu);
        }

        public void UpdateMatchOptions()
        {
            menuOptions.Clear();
            foreach (SyncedPlayerData player in match.players)
            {
                menuOptions.Add(new LobbyPlayerMenuOption(player, this));
            }

            UpdatePlayerLineHeight();
            cursorY = Math.Min(cursorY, Math.Max(0, menuOptions.Count - 1));
        }

        void UpdatePlayerLineHeight()
        {
            int playerCount = Math.Max(1, match.players.Count);
            int availableHeight = Math.Max(MinPlayerLineHeight, PlayerListBottomY - startPos.y);
            int adaptiveLineHeight = availableHeight / playerCount;

            ySpacing = Math.Clamp(adaptiveLineHeight, MinPlayerLineHeight, MaxPlayerLineHeight);
            cursorYOffset = Math.Max(0, (ySpacing - 8) / 2);
        }

        string GetAllianceHeader()
        {
            return match.settings.isTeams ? "Team" : "Spec";
        }

        // Rebuilt only when what it shows changes: the host can change, the host can edit the match, and the chat box opens and closes
        void UpdateFooter()
        {
            bool chatEnabled = IsChatEnabled();
            var state = (isHost, match.settings.isTeams, chatInput.active, chatEnabled, mapPreview.hasPreview);
            if (footerState == state)
            {
                return;
            }
            footerState = state;

            areOptionsReadOnly = !isHost;

            // Enter sends the message, so the start prompt is hidden too
            if (chatInput.active)
            {
                SetDefaultFooter("Enter: Send, Esc: Cancel");
                SetStartPrompt("");
                return;
            }

            string mapHint = mapPreview.footerHint;
            string chatHint = chatEnabled ? $"{Control.ChatAll}: Chat, " : "";
            if (isHost)
            {
                SetDefaultFooter($"</>: {GetAllianceHeader()}, {Control.MenuSelectPrimary}: Kick/Mute, {Control.MenuSelectSecondary}: Edit Match,\n{mapHint}{chatHint}{Control.MenuBack}: Leave");
                SetStartPrompt($"{Control.MenuStart}: Start");
            }
            else
            {
                SetDefaultFooter($"{mapHint}{chatHint}{Control.MenuBack}: Leave");
                SetStartPrompt("");
            }
        }

        // Returns false if the match didn't start
        bool StartMatch(bool showError = true)
        {
            if (match.GetCantStartReason() is string cantStartReason)
            {
                ShowTemporaryFooterError(cantStartReason);
                return false;
            }

            try
            {
                Logger.Log("Initiating request to relay server to start the match as host.");
                match.matchTcpClient.SendTcpRequest<bool>(new StartMatchRequest(match.settings.matchId, match.mainPlayer.id, OnlineMatch.JoinToken));
                // The host starts from the relay server's sync like clients. In player choice mode that waits until everyone picks their items
                if (match.settings.gameModeSettings.spawnItemMode == SpawnItemMode.PlayerChoice) match.choosingSpawnItems = true;
                else match.startRequested = true;
                return true;
            }
            catch (Exception ex)
            {
                if (showError) ChangeMenu(MessageMenu.CreateErrorMenu(this, StartMatchErrorTitle, ex.Message));
                else Logger.Log("Failed to start the match, will retry: " + ex.Message);
                return false;
            }
        }

        void TryAutoStartMatch()
        {
            if (!match.isHost || match.started || match.startRequested)
            {
                return;
            }

            int autoStartPlayerCount = Debug.main?.autoStartPlayerCount ?? 0;
            if (autoStartPlayerCount <= 0 || match.players.Count < autoStartPlayerCount)
            {
                return;
            }

            if (autoStartRetryFrames > 0)
            {
                autoStartRetryFrames--;
                return;
            }

            // Players count as joined before their relay UDP connection is up, which the relay server needs before it will start, so keep retrying
            if (!StartMatch(showError: false))
            {
                autoStartRetryFrames = AutoStartRetryDelayFrames;
            }
        }

        int GetBotCount()
        {
            return match.GetLightweightBotCount();
        }

        public void OpenPlayerActions(SyncedPlayerData player)
        {
            if (!isHost || match.startRequested) return;
            if (player.id == match.mainPlayerId)
            {
                ShowTemporaryFooterError("You can't kick or mute yourself.");
                return;
            }
            ChangeMenu(new HostPlayerActionsMenu(this, match, player));
        }

        SyncedPlayerData? GetSelectedPlayer()
        {
            if (cursorY < 0 || cursorY >= match.players.Count)
            {
                return null;
            }

            return match.players[cursorY];
        }

        void ChangeSelectedPlayerAlliance(int direction)
        {
            SyncedPlayerData? player = GetSelectedPlayer();
            if (player == null)
            {
                return;
            }

            int alliance = match.settings.isTeams
                ? GetNextTeamAlliance(player, direction)
                : GetNextSpecAlliance(player);

            if (alliance == player.alliance)
            {
                return;
            }

            try
            {
                match.matchTcpClient.SendTcpRequest<bool>(new ChangePlayerAllianceRequest(match.settings.matchId, player.id, alliance, match.mainPlayer.id, OnlineMatch.JoinToken));
                player.alliance = alliance;
            }
            catch (Exception ex)
            {
                ChangeMenu(MessageMenu.CreateErrorMenu(this, ChangeTeamErrorTitle, ex.Message));
            }
        }

        int GetNextTeamAlliance(SyncedPlayerData player, int direction)
        {
            int currentIndex = player.IsSpectator()
                ? match.players.Count
                : Math.Clamp(player.alliance, 0, Math.Max(0, match.players.Count - 1));
            int nextIndex = Math.Clamp(currentIndex + direction, 0, match.players.Count);
            return nextIndex == match.players.Count ? SyncedPlayerData.SpectatorAlliance : nextIndex;
        }

        int GetNextSpecAlliance(SyncedPlayerData player)
        {
            return player.IsSpectator() ? player.id : SyncedPlayerData.SpectatorAlliance;
        }
    }

    public class LobbyPlayerMenuOption : MenuOption
    {
        SyncedPlayerData player;
        MatchLobbyMenu matchLobbyMenu;
        SpriteInstance skinSprite;
        public LobbyPlayerMenuOption(SyncedPlayerData player, MatchLobbyMenu matchLobbyMenu) :
            base("   " + player.name)
        {
            this.player = player;
            this.matchLobbyMenu = matchLobbyMenu;
            skinSprite = new SpriteInstance("char_map_dungeon");
            fontType = FontType.Small;
            selectAction = () => matchLobbyMenu.OpenPlayerActions(player);
        }

        System.Text.StringBuilder allianceTextSb = new();
        System.Text.StringBuilder pingTextSb = new();
        public override void Render(Drawer drawer, int x, int y)
        {
            Color textColor = player.id == matchLobbyMenu.match.mainPlayerId ? Color.Green : Color.White;
            drawer.DrawText(text, x, y, fontType: fontType, color: textColor);

            Skin skin = Assets.GetSkin(player.skin);
            skinSprite.Render(drawer, x, y + 5, ZIndex.UIGlobal, overrideTexture: skin.previewTexture, overrideSourceRect: skin.GetPreviewSourceRect(skinSprite.sprite.name));

            drawer.DrawText(GetAllianceText(), matchLobbyMenu.header1X.x, y, fontType: FontType.Small, color: textColor);
            drawer.DrawText(matchLobbyMenu.match.GetPlayerStatusText(player), matchLobbyMenu.middleHeaderX.x, y, fontType: FontType.Small, color: textColor);
            pingTextSb.Clear();
            if (player.ping != null)
            {
                pingTextSb.AppendFormatted(player.ping.Value);
            }
            else
            {
                pingTextSb.Append('-');
            }
            drawer.DrawText(pingTextSb, matchLobbyMenu.endHeaderX.x, y, fontType: FontType.Small, color: textColor);
        }

        System.Text.StringBuilder GetAllianceText()
        {
            allianceTextSb.Clear();
            if (!matchLobbyMenu.match.settings.isTeams)
            {
                return allianceTextSb.Append(Helpers.BoolToYesNo(player.IsSpectator()));
            }

            if (player.IsSpectator())
            {
                return allianceTextSb.Append("spec");
            }

            return allianceTextSb.AppendFormatted(player.alliance + 1);
        }
    }
}
