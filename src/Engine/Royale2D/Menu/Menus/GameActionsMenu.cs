namespace Royale2D
{
    // Optional controls as menu options, for controllers without enough buttons to bind them. Picking one closes the menu, and
    // the menu memory reopens it on the same option
    public class GameActionsMenu : Menu
    {
        World world;

        public GameActionsMenu(Menu prevMenu, World world) : base(prevMenu)
        {
            this.world = world;
            title = "GAME ACTIONS";
            SetDefaultFooter($"^/`: Choose, {Control.MenuSelectPrimary}: Select, {Control.MenuBack}: Back");

            menuOptions.Add(new MenuOption("Big Map", OpenBigMap));
            menuOptions.Add(new MenuOption("Emote", () => PressControl(Control.Emote)));
            if (world.match.settings.isTeams)
            {
                menuOptions.Add(new MenuOption("Voice Movement", () => OpenVoiceCommands(VoiceCommandGroup.Movement)));
                menuOptions.Add(new MenuOption("Voice Needs", () => OpenVoiceCommands(VoiceCommandGroup.Needs)));
                menuOptions.Add(new MenuOption("Voice Combat", () => OpenVoiceCommands(VoiceCommandGroup.Combat)));
            }
            menuOptions.Add(new MenuOption("Bot Takeover", () => PressControl(Control.BotTakeover)));
        }

        void PressControl(string control)
        {
            if (world.match is ReplayMatch || world.mainCharacter?.IsCompeting() != true)
            {
                ShowTemporaryFooterError("Can't do that now");
                return;
            }

            if (world.mainCharControlToPressNextFrame != null) return;
            world.mainCharControlToPressNextFrame = control;
            Close();
        }

        void OpenBigMap()
        {
            if (world.fullscreenMap == null || !world.CanOpenFullscreenMap())
            {
                ShowTemporaryFooterError("Can't open the map now");
                return;
            }

            Close();
            world.fullscreenMap.Open();
        }

        void OpenVoiceCommands(VoiceCommandGroup group)
        {
            if (!VoiceCommandMenu.CanOpen(world))
            {
                ShowTemporaryFooterError("Can't use voice commands now");
                return;
            }

            Close();
            world.voiceCommandMenu.Open(group);
        }

        void Close()
        {
            world.menuMemory.Remember(this);
            ChangeMenu(null);
        }
    }
}
