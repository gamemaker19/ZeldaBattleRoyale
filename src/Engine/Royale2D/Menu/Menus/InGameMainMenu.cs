using Shared;

namespace Royale2D
{
    public class InGameMainMenu : Menu
    {
        World world;
        const string LeaveMatchOption = "Leave Match";
        const string ExitReplayOption = "Exit Replay";

        public InGameMainMenu(World world) : base(null, true)
        {
            this.world = world;
            title = "MENU";
            SetDefaultFooter($"^/`: Choose, {Control.MenuSelectPrimary}: Select");

            if (world.training is TrainingMode training)
            {
                menuOptions.Add(new TransitionMenuOption("Training Menu", () => new TrainingMenu(this, world, training)));
            }
            // Tossing rupees, arrows and part of a stack is done from here too
            if (world.mainCharacter?.IsAlive() == true)
            {
                Character mainCharacter = world.mainCharacter;
                menuOptions.Add(new TransitionMenuOption("Inventory", () => new InventoryMenu(this, mainCharacter)));
            }
            if (Options.main.showGameActionsMenu)
            {
                menuOptions.Add(new TransitionMenuOption("Game Actions", () => new GameActionsMenu(this, world)));
            }

            if (world.match is OnlineMatch onlineMatch)
            {
                menuOptions.Add(new TransitionMenuOption("Player List", () => new PlayerListMenu(this, onlineMatch)));
            }
            if (world.match is ReplayMatch || world.match.IsChatEnabled())
            {
                menuOptions.Add(new TransitionMenuOption("Chat/Event Log", () => new ChatLogMenu(this, world.match)));
            }
            if (world.match is not OnlineMatch && world.ShouldShowInGameSaveReplayOption())
            {
                menuOptions.Add(new MenuOption("Save Replay", () => ReplayMenuActions.OpenSaveReplayMenu(world, this)));
            }

            // Not online, where the menu doesn't pause the match
            if (world.match is OfflineMatch or ReplayMatch)
            {
                menuOptions.Add(new TransitionMenuOption("Options", () => new OptionGroupsMenu(this, true)));
                menuOptions.Add(ControlsMenu.CreateTransitionMenuOption(this, inGame));
            }
            if (world.match is OnlineMatch currentOnlineMatch)
            {
                menuOptions.Add(new TransitionMenuOption("Match Options", () => new MatchOptionsMenu(this, world, currentOnlineMatch)));
            }
            menuOptions.Add(new TransitionMenuOption(GetLeaveOptionText(), ToLeaveMatchConfirmationMenu));
        }

        string GetLeaveOptionText()
        {
            return world.match is ReplayMatch ? ExitReplayOption : LeaveMatchOption;
        }

        Menu ToLeaveMatchConfirmationMenu()
        {
            string confirmationTitle = world.match is ReplayMatch
                ? "Are you sure you want to exit replay?"
                : "Are you sure you want to leave?";
            if (world.match is OnlineMatch onlineMatch && onlineMatch.isHost && onlineMatch.localContext.inProcRelayServer)
            {
                confirmationTitle += "\nThis will end the match for everyone.";
            }

            return new ConfirmationMenu(this, LeaveMatch, confirmationTitle);
        }

        void LeaveMatch()
        {
            Match.current?.Leave("", true);
        }

        public override void Update()
        {
            if (Game.input.IsPressed(Control.MenuBack))
            {
                world.menuMemory.Remember(this);
                ChangeMenu(null);
                return;
            }

            base.Update();
        }
    }

    // Online only. Pausing and restarting are only there for the host
    public class MatchOptionsMenu : Menu
    {
        const string RestartMatchOption = "Restart Match";
        const string CreateNewMatchOption = "Create New Match";
        World world;
        OnlineMatch onlineMatch;
        MenuOption? createMatchMenuOption;
        MenuOption? pauseMenuOption;

        public MatchOptionsMenu(Menu prevMenu, World world, OnlineMatch onlineMatch) : base(prevMenu, true)
        {
            this.world = world;
            this.onlineMatch = onlineMatch;
            title = "MATCH OPTIONS";
            SetDefaultFooter($"^/`: Choose, {Control.MenuSelectPrimary}: Select, {Control.MenuBack}: Back");
            if (onlineMatch.isHost)
            {
                createMatchMenuOption = new TransitionMenuOption(GetCreateMatchMenuOptionText(world), () => world.GetCreateOnlineMatchMenu(this));
                menuOptions.Add(createMatchMenuOption);
                UpdatePauseOptionShown();
            }
            // Options isn't available online, but hiding chat can't wait until after the match
            menuOptions.Add(new ListMenuOption("Chat: ", Options.OnlineChatOptions, () => (int)Options.main.onlineChat, SetOnlineChat, wrap: true)
            {
                selectAction = () => SetOnlineChat(((int)Options.main.onlineChat + 1) % Options.OnlineChatOptions.Count)
            });
            menuOptions.Add(new ListMenuOption("Extra Input Delay: ", OnlineMatch.ExtraDelayFramesOptions, () => onlineMatch.extraDelayFrames, (index) => { onlineMatch.extraDelayFrames = index; }, wrap: true)
            {
                selectAction = () => { onlineMatch.extraDelayFrames = (onlineMatch.extraDelayFrames + 1) % OnlineMatch.ExtraDelayFramesOptions.Count; },
                helpText = "Raise it if the match often waits for you. Adds input lag to you only, in frames."
            });
            if (world.ShouldShowInGameSaveReplayOption())
            {
                menuOptions.Add(new MenuOption("Save Replay", () => ReplayMenuActions.OpenSaveReplayMenu(world, this)));
            }
            cursorY = 0;
        }

        void SetOnlineChat(int index)
        {
            Options.main.onlineChat = (OnlineChatSetting)index;
            Options.main.SaveToFile();
        }

        // Pause isn't needed once the match is over, so it's removed then. It stays while paused so the match can always be unpaused
        void UpdatePauseOptionShown()
        {
            bool canTogglePause = onlineMatch.isPaused || onlineMatch.CanPause();
            if (canTogglePause && pauseMenuOption == null)
            {
                pauseMenuOption = new MenuOption(GetPauseMenuOptionText(), TogglePause);
                menuOptions.Insert(0, pauseMenuOption);
                if (menuOptions.Count > 1) cursorY++;
            }
            else if (!canTogglePause && pauseMenuOption != null)
            {
                menuOptions.Remove(pauseMenuOption);
                pauseMenuOption = null;
                if (cursorY > 0) cursorY--;
            }
        }

        string GetPauseMenuOptionText()
        {
            return onlineMatch.isPaused ? "Unpause Game" : "Pause Game";
        }

        void TogglePause()
        {
            if (onlineMatch.isPaused)
            {
                onlineMatch.SetPaused(false);
            }
            else if (onlineMatch.CanPause())
            {
                onlineMatch.SetPaused(true);
            }
            ChangeMenu(null);
        }

        // Restart becomes create new once the match is over
        static string GetCreateMatchMenuOptionText(World world)
        {
            return world.CanHostCreateNewMatch() ? CreateNewMatchOption : RestartMatchOption;
        }

        public override void Update()
        {
            if (createMatchMenuOption != null)
            {
                UpdatePauseOptionShown();
                if (pauseMenuOption != null) pauseMenuOption.text = GetPauseMenuOptionText();
                createMatchMenuOption.text = GetCreateMatchMenuOptionText(world);
            }
            base.Update();
        }
    }
}
