using Color = SFML.Graphics.Color;

namespace Royale2D
{
    public class PlayerListMenu : Menu
    {
        const int MaxRowCount = 16;
        const int LineHeight = 9;
        const int TextLetterSpacing = -1;
        const int HighPingThreshold = 100;
        const int MediumPingThreshold = 50;

        struct PlayerListRow
        {
            public string name;
            public byte id;
            public bool isSpec;
            public bool isLocal;
            public string status;
            public ushort? relayPing;
            public ushort? directPing;
        }

        static readonly Comparison<PlayerListRow> RowComparison = (a, b) =>
        {
            int specCompare = a.isSpec.CompareTo(b.isSpec);
            return specCompare != 0 ? specCompare : a.id.CompareTo(b.id);
        };

        // Where the name column starts. The host's starts further in so the fairy cursor fits inside the panel's border,
        // while everyone else's name column takes that space
        const int NameX = 30;
        const int HostNameX = 46;

        // The top of the two header lines
        public int headerY = 44;
        public MenuPos specColumnPos = new MenuPos(110, 0);
        public MenuPos statusColumnPos = new MenuPos(134, 0);
        public MenuPos relayPingColumnPos = new MenuPos(166, 0);
        public MenuPos directPingColumnPos = new MenuPos(200, 0);

        OnlineMatch match;
        List<PlayerListRow> rows = [];
        System.Text.StringBuilder pingTextSb = new();
        // What the footer was last built for, null before the first build
        bool? footerIsHost;

        public PlayerListMenu(Menu prevMenu, OnlineMatch match) : base(prevMenu, true)
        {
            this.match = match;
            title = "PLAYER LIST";
            startPos = new MenuPos(NameX, headerY + 2 * LineHeight);
            ySpacing = LineHeight;
            cursorYOffset = 2;

            RefreshRows();
            UpdateHostControls();
        }

        public override void Update()
        {
            UpdateHostControls();
            base.Update();
            RefreshRows();
        }

        // The host can change mid-match, i.e. when the host leaves
        void UpdateHostControls()
        {
            bool isHost = match.isHost;
            areOptionsReadOnly = !isHost;
            startPos.x = isHost ? HostNameX : NameX;
            if (footerIsHost == isHost) return;
            footerIsHost = isHost;
            SetDefaultFooter(isHost ? $"^/`: Choose, {Control.MenuSelectPrimary}: Kick/Mute, {Control.MenuBack}: Back" : $"{Control.MenuBack}: Back");
        }

        void OpenPlayerActions(byte playerId)
        {
            if (!match.isHost) return;
            if (playerId == match.mainPlayerId)
            {
                ShowTemporaryFooterError("You can't kick or mute yourself.");
                return;
            }
            if (match.players.FirstOrDefault(p => p.id == playerId) is SyncedPlayerData player)
            {
                ChangeMenu(new HostPlayerActionsMenu(this, match, player));
            }
        }

        void RefreshRows()
        {
            rows.Clear();
            for (int i = 0; i < match.players.Count; i++)
            {
                SyncedPlayerData player = match.players[i];
                if (player.isBot || player.disconnected)
                {
                    continue;
                }

                bool isLocal = player.id == match.mainPlayerId;
                rows.Add(new PlayerListRow
                {
                    name = player.name,
                    id = player.id,
                    isSpec = IsSpec(player),
                    isLocal = isLocal,
                    status = match.GetPlayerStatusText(player),
                    relayPing = player.ping,
                    directPing = isLocal ? null : match.udpInputSyncPeer?.GetDirectPing(player.id)
                });
            }

            rows.Sort(RowComparison);

            // Empty options the cursor moves over, while Render draws the rows themselves
            menuOptions.Clear();
            for (int i = 0; i < rows.Count && i < MaxRowCount; i++)
            {
                byte playerId = rows[i].id;
                menuOptions.Add(new MenuOption("", () => OpenPlayerActions(playerId)));
            }
            cursorY = Math.Clamp(cursorY, 0, Math.Max(0, menuOptions.Count - 1));
        }

        bool IsSpec(SyncedPlayerData player)
        {
            if (player.IsSpectator())
            {
                return true;
            }

            Character? character = match.GetCharacterByPlayerId(player.id);
            return character != null && !character.IsAlive();
        }

        public override void Render()
        {
            base.Render();

            int specX = specColumnPos.x;
            int statusX = statusColumnPos.x;
            int relayPingX = relayPingColumnPos.x;
            int directPingX = directPingColumnPos.x;
            bool showDirectPing = match.settings.isP2P;
            if (!showDirectPing)
            {
                // Spread out over the missing column's space
                specX += 12;
                statusX += 22;
                relayPingX = directPingX;
            }

            // One line headers sit centered against the two line ping headers
            int oneLineHeaderY = headerY + LineHeight / 2;
            DrawSmallText("Name", startPos.x, oneLineHeaderY, Color.White);
            DrawSmallText("Spec", specX, oneLineHeaderY, Color.White);
            DrawSmallText("Status", statusX, oneLineHeaderY, Color.White);
            if (showDirectPing)
            {
                DrawSmallText("Ping", relayPingX, headerY, Color.White);
                DrawSmallText("(Relay)", relayPingX, headerY + LineHeight, Color.White);
                DrawSmallText("Ping", directPingX, headerY, Color.White);
                DrawSmallText("(DC)", directPingX, headerY + LineHeight, Color.White);
            }
            else
            {
                DrawSmallText("Ping", relayPingX, oneLineHeaderY, Color.White);
            }

            int rowCount = Math.Min(rows.Count, MaxRowCount);
            for (int i = 0; i < rowCount; i++)
            {
                PlayerListRow row = rows[i];
                int y = startPos.y + i * LineHeight;
                Color textColor = row.isLocal ? Color.Green : Color.White;

                DrawSmallText(row.name, startPos.x, y, textColor);
                DrawSmallText(Helpers.BoolToYesNo(row.isSpec), specX, y, textColor);
                DrawSmallText(row.status, statusX, y, textColor);
                DrawPing(row.relayPing, relayPingX, y, textColor);
                if (showDirectPing) DrawPing(row.directPing, directPingX, y, textColor, row.isLocal ? "Self" : "None");
            }
        }

        // A dash for a ping not measured yet
        void DrawPing(ushort? ping, int x, int y, Color defaultColor, string noPingText = "-")
        {
            pingTextSb.Clear();
            Color color = defaultColor;
            if (ping == null)
            {
                pingTextSb.Append(noPingText);
            }
            else
            {
                pingTextSb.AppendFormatted(ping.Value);
                if (ping.Value > HighPingThreshold)
                {
                    color = Color.Red;
                }
                else if (ping.Value > MediumPingThreshold)
                {
                    color = Color.Yellow;
                }
            }

            drawer.DrawText(pingTextSb, x, y, fontType: FontType.Small, letterSpacing: TextLetterSpacing, color: color);
        }

        void DrawSmallText(string text, int x, int y, Color color)
        {
            drawer.DrawText(text, x, y, fontType: FontType.Small, letterSpacing: TextLetterSpacing, color: color);
        }
    }
}
