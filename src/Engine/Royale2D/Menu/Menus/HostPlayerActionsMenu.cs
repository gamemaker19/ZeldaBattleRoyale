namespace Royale2D
{
    // The host's kick and mute options for one player, from the lobby or the in-game player list
    public class HostPlayerActionsMenu : Menu
    {
        public override bool isRestorable => false;

        readonly OnlineMatch match;
        readonly byte playerId;
        readonly string playerName;
        readonly MenuOption muteOption;

        public HostPlayerActionsMenu(Menu prevMenu, OnlineMatch match, SyncedPlayerData player) : base(prevMenu)
        {
            this.match = match;
            playerId = player.id;
            playerName = player.name;
            title = "PLAYER OPTIONS";
            startPos.y = 80;
            SetTopLine(playerName);
            SetDefaultFooter($"^/`: Choose, {Control.MenuSelectPrimary}: Select, {Control.MenuBack}: Back");

            muteOption = new MenuOption(GetMuteText(player), ToggleMute);
            menuOptions.Add(muteOption);
            menuOptions.Add(new TransitionMenuOption("Kick", () => new ConfirmationMenu(this, Kick, $"Kick {playerName} from the match?")));
        }

        // Ids are reused in the lobby, so the name is checked too, in case the player left and someone else took their id
        SyncedPlayerData? GetPlayer()
        {
            SyncedPlayerData? player = match.players.FirstOrDefault(p => p.id == playerId);
            return player != null && player.name == playerName && !player.disconnected ? player : null;
        }

        static string GetMuteText(SyncedPlayerData player)
        {
            return player.muted ? "Unmute" : "Mute";
        }

        void ToggleMute()
        {
            if (GetPlayer() is not SyncedPlayerData player) return;
            match.SendHostCommand(playerId, player.muted ? HostCommand.Unmute : HostCommand.Mute);
        }

        void Kick()
        {
            // Confirming can take a while, so the player or the host may have changed since
            if (GetPlayer() != null && match.isHost) match.SendHostCommand(playerId, HostCommand.Kick);
            ChangeMenu(prevMenu);
        }

        public override void Update()
        {
            // The player left, or the host left and this client isn't the host anymore
            if (GetPlayer() is not SyncedPlayerData player || !match.isHost || Match.current != match)
            {
                ChangeMenu(prevMenu);
                return;
            }

            // Updates once the relay server's match sync confirms the change
            muteOption.text = GetMuteText(player);
            base.Update();
        }
    }
}
