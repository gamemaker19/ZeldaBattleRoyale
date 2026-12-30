namespace Royale2D
{
    public class OptionsMenu : Menu
    {
        private readonly bool originalFullScreen;
        private readonly int originalWindowScale;
        private readonly bool originalWindowIntegerScaling;
        private readonly bool originalFullScreenIntegerScaling;
        private readonly bool originalHighFidelity;
        private readonly bool originalRenderAt30Fps;
        private readonly bool originalShowFps;
        readonly bool originalSharpSmallText;
        private readonly int originalSoundVolume;
        private readonly int originalMusicVolume;
        private readonly string originalPlayerName;
        readonly bool originalLongConnectWaitTime;
        private readonly bool originalDisableShaders;
        private readonly bool originalDisableSkins;
        private readonly bool originalDisableTileAnimations;
        readonly ParticleSetting originalParticles;
        readonly int originalSelectedItemBoxStyle;
        readonly string originalHudLayout;
        private readonly bool originalHideSpectateHelpText;
        readonly bool originalSpectateWideView;
        readonly bool originalSaveAllReplays;
        private readonly bool originalItemHotkeysUseItem;
        readonly bool originalSwapItemsWhenFull;
        private readonly bool originalShowBotDebugText;
        readonly bool originalShowGameActionsMenu;
        readonly bool originalShowRollMeter;
        readonly bool originalShowStatusMeter;
        readonly bool originalShowInputDelay;
        readonly bool originalSkinVoices;
        readonly bool originalEmoteHidesSword;
        readonly OnlineChatSetting originalOnlineChat;
        private readonly BotPathfindingThreads originalBotPathfindingThreads;
        private readonly bool originalBotThrottling;
        private MenuOption? playerNameOption;

        public OptionsMenu(Menu prevMenu, OptionGroup optionGroup) : base(prevMenu)
        {
            title = optionGroup == OptionGroup.General ? "GENERAL" : optionGroup == OptionGroup.Graphics ? "GRAPHICS" : "INTERFACE";
            SetDefaultFooter($"</>: Change, {SaveDiscardFooter}");
            EnableSaveDiscard();

            originalFullScreen = Options.main.fullScreen;
            originalWindowScale = Options.main.windowScale;
            originalWindowIntegerScaling = Options.main.windowIntegerScaling;
            originalFullScreenIntegerScaling = Options.main.fullScreenIntegerScaling;
            originalHighFidelity = Options.main.highFidelity;
            originalRenderAt30Fps = Options.main.renderAt30Fps;
            originalShowFps = Options.main.showFps;
            originalSharpSmallText = Options.main.sharpSmallText;
            originalSoundVolume = Options.main.soundVolume;
            originalMusicVolume = Options.main.musicVolume;
            originalPlayerName = Options.main.playerName;
            originalLongConnectWaitTime = Options.main.longConnectWaitTime;
            originalDisableShaders = Options.main.disableShaders;
            originalDisableSkins = Options.main.disableSkins;
            originalDisableTileAnimations = Options.main.disableTileAnimations;
            originalParticles = Options.main.particles;
            originalSelectedItemBoxStyle = Options.main.selectedItemBoxStyle;
            originalHudLayout = Options.main.hudLayout;
            originalHideSpectateHelpText = Options.main.hideSpectateHelpText;
            originalSpectateWideView = Options.main.spectateWideView;
            originalSaveAllReplays = Options.main.saveAllReplays;
            originalItemHotkeysUseItem = Options.main.itemHotkeysUseItem;
            originalSwapItemsWhenFull = Options.main.swapItemsWhenFull;
            originalShowBotDebugText = Options.main.showBotDebugText;
            originalShowGameActionsMenu = Options.main.showGameActionsMenu;
            originalShowRollMeter = Options.main.showRollMeter;
            originalShowStatusMeter = Options.main.showStatusMeter;
            originalShowInputDelay = Options.main.showInputDelay;
            originalSkinVoices = Options.main.skinVoices;
            originalEmoteHidesSword = Options.main.emoteHidesSword;
            originalOnlineChat = Options.main.onlineChat;
            originalBotPathfindingThreads = Options.main.botPathfindingThreads;
            originalBotThrottling = Options.main.botThrottling;

            if (optionGroup == OptionGroup.General)
            {
                AddGeneralOptions();
            }
            else if (optionGroup == OptionGroup.Graphics)
            {
                AddGraphicsOptions();
            }
            else
            {
                AddHudOptions();
            }

            SetSmallMenuOptionsText();
            SpreadOptionsToFillScreen();
        }

        void AddGeneralOptions()
        {
            // The name is only read when a match is created, so it can't be changed for a match already in progress
            if (!inGame)
            {
                playerNameOption = new TransitionMenuOption(GetPlayerNameText(), CreatePlayerNameMenu) { helpText = "Your name other players see in online matches." };
                menuOptions.Add(playerNameOption);
            }

            menuOptions.Add(new SliderMenuOption("Sound Volume: {0}", Options.main.soundVolume, 0, 100, (sliderValue) => { Options.main.soundVolume = sliderValue; }) { helpText = "Volume of sound effects." });
            menuOptions.Add(new SliderMenuOption("Music Volume: {0}", Options.main.musicVolume, 0, 100, (sliderValue) => { Options.main.musicVolume = sliderValue; }) { helpText = "Volume of the music." });
            menuOptions.Add(new ListMenuOption("Item Hotkeys: ", Options.ItemHotkeysOptions, () => Options.main.itemHotkeysUseItem ? 1 : 0, (index) => { Options.main.itemHotkeysUseItem = index == 1; }, wrap: true)
            {
                helpText = "With Select + Use, pressing an item hotkey (1-5 by default) also uses that item."
            });
            menuOptions.Add(new BoolMenuOption("Swap When Full: ", () => Options.main.swapItemsWhenFull, (value) => { Options.main.swapItemsWhenFull = value; })
            {
                helpText = "Picking up or buying an item with a full inventory tosses your selected item. Takes effect next match."
            });
            menuOptions.Add(new BoolMenuOption("Skin Voices: ", () => Options.main.skinVoices, (value) => { Options.main.skinVoices = value; }) { helpText = "Plays the voices skins come with instead of the usual ones." });
            menuOptions.Add(new BoolMenuOption("Emote Sword: ", () => !Options.main.emoteHidesSword, (value) => { Options.main.emoteHidesSword = !value; }) { helpText = "Homage setting to show sword during the emote's spin. Off by default so it's not mistaken for a spin attack." });
            menuOptions.Add(new BoolMenuOption("Save All Replays: ", () => Options.main.saveAllReplays, (value) => { Options.main.saveAllReplays = value; })
            {
                helpText = "Keeps the replay of every match you finish or die in, instead of only the last one."
            });
            menuOptions.Add(new ListMenuOption("Online Chat: ", Options.OnlineChatOptions, () => (int)Options.main.onlineChat, (index) => { Options.main.onlineChat = (OnlineChatSetting)index; }, wrap: true)
            {
                helpText = "Hides text chat, or text chat and voice commands, from you in online matches. You also can't send what's hidden."
            });
            menuOptions.Add(new ListMenuOption("Connect Wait Time: ", Options.ConnectWaitTimeOptions, () => Options.main.longConnectWaitTime ? 1 : 0, (index) => { Options.main.longConnectWaitTime = index == 1; }, wrap: true)
            {
                helpText = "How long to wait when connecting to online matches. Try Long if connecting fails on a slow connection."
            });
            menuOptions.Add(new ListMenuOption("Bot CPU Cores: ", Options.BotPathfindingThreadsOptions, () => (int)Options.main.botPathfindingThreads,
                (index) => { Options.main.botPathfindingThreads = (BotPathfindingThreads)index; }, wrap: true)
            {
                helpText = "How many CPU cores bots can use. Single is slowest. Too many can also add lag in big matches. Takes effect next match."
            });
            menuOptions.Add(new BoolMenuOption("Bot Throttling: ", () => Options.main.botThrottling, (value) => { Options.main.botThrottling = value; })
            {
                helpText = "Bots react less when your computer can't keep up. Turning it off can lower the framerate in big matches."
            });
        }

        void AddGraphicsOptions()
        {
            if (Game.CanUseFullScreen)
            {
                menuOptions.Add(new BoolMenuOption("Full Screen: ", () => Options.main.fullScreen,
                    (value) =>
                    {
                        Options.main.fullScreen = value;
                        Game.OnFullScreenChange();
                    }) { helpText = "Play in full screen instead of a window." });
            }
            // Sizes that don't fit the screen aren't offered
            List<string> windowScaleOptions = Options.WindowScaleOptions.Take((int)Game.maxWindowScale).ToList();
            menuOptions.Add(new ListMenuOption("Window Scale: ", windowScaleOptions, () => (int)Game.windowScale - 1,
                (index) =>
                {
                    Options.main.windowScale = index;
                    Game.OnWindowScaleChange();
                }) { helpText = "Window size, as a multiple of the SNES resolution. Bigger sizes need more graphics power." });
            menuOptions.Add(new ListMenuOption("Windowed Scaling: ", Options.ScalingOptions, () => Options.main.windowIntegerScaling ? 1 : 0,
                (index) => { Options.main.windowIntegerScaling = index == 1; }, wrap: true)
            {
                helpText = "Fill makes the game as big as the window allows. Integer scales by whole numbers only."
            });
            if (Game.CanUseFullScreen)
            {
                menuOptions.Add(new ListMenuOption("Full Screen Scaling: ", Options.ScalingOptions, () => Options.main.fullScreenIntegerScaling ? 1 : 0,
                    (index) => { Options.main.fullScreenIntegerScaling = index == 1; }, wrap: true)
                {
                    helpText = "Fill makes the game as big as the screen allows. Integer scales by whole numbers only."
                });
            }
            menuOptions.Add(new BoolMenuOption("High Fidelity: ", () => Options.main.highFidelity, (value) => { Options.main.highFidelity = value; }) { helpText = "Whether to draw HUD/menu elements at your window's full resolution. Needed for zoomed out or widescreen matches." });
            menuOptions.Add(new ListMenuOption("Render Framerate: ", Options.FrameRateOptions, () => Options.main.renderAt30Fps ? 1 : 0,
                (index) =>
                {
                    Options.main.renderAt30Fps = index == 1;
                    Game.ApplyFrameRateLimit(Game.window);
                }, wrap: true) { helpText = "How many frames per second the game draws. Set to 30 if your computer can't keep up with 60." });
            menuOptions.Add(new BoolMenuOption("Show Framerate: ", () => Options.main.showFps, (value) => { Options.main.showFps = value; }) { helpText = "Shows the framerate on screen." });
            menuOptions.Add(new BoolMenuOption("Tile Animations: ", () => !Options.main.disableTileAnimations, (value) => { Options.main.disableTileAnimations = !value; }) { helpText = "Animates tiles like water. Turning it off can help slower computers." });
            menuOptions.Add(new ListMenuOption("Particles: ", Options.ParticlesOptions, () => (int)Options.main.particles, (index) => { Options.main.particles = (ParticleSetting)index; }, wrap: true)
            {
                helpText = "Sets amount of particles drawn for certain effects. Lowering it can improve performance."
            });

            // Skins are only loaded at startup, so this only applies from the next launch
            menuOptions.Add(new BoolMenuOption("Disable Skins: ", () => Options.main.disableSkins, (value) => { Options.main.disableSkins = value; }) { helpText = "Shows everyone as the default skin. Uses less memory and starts faster. Applies on next launch." });

            // Shaders are only loaded at startup, so this can't do anything on systems without shader support and only applies from the next launch
            if (Game.shadersSupported)
            {
                menuOptions.Add(new BoolMenuOption("Disable Shaders: ", () => Options.main.disableShaders, (value) => { Options.main.disableShaders = value; }) { helpText = "Turns off effects like mail colors. Try it if you see graphics glitches. Applies on next launch." });
            }
        }

        void AddHudOptions()
        {
            menuOptions.Add(new ListMenuOption("Small Text: ", Options.SmallTextOptions, () => Options.main.sharpSmallText ? 1 : 0,
                (index) => { Options.main.sharpSmallText = index == 1; }, wrap: true)
            {
                helpText = "Sharp is more detailed, but less polished in some areas. Needs High Fidelity and at least 2x window size."
            });
            menuOptions.Add(new ListMenuOption("HUD Layout: ", HudLayouts.all.Select(layout => layout.name).ToList(), () => HudLayouts.currentIndex,
                (index) => { Options.main.hudLayout = HudLayouts.all[index].id; }, wrap: true)
            {
                helpText = HudLayouts.GetErrorText() ?? "Where things on the HUD go. Wide spreads it to the edges of a wide window or screen."
            });
            int itemBoxStyleCount = Assets.GetSprite("hud_item_box_selected").frames.Count;
            menuOptions.Add(new SliderMenuOption("Item Box Style: {0}", Options.main.selectedItemBoxStyle, 1, itemBoxStyleCount, (sliderValue) => { Options.main.selectedItemBoxStyle = sliderValue; }, wrap: true)
            {
                helpText = "The look of the box around your selected item."
            });
            menuOptions.Add(new BoolMenuOption("Roll Meter: ", () => Options.main.showRollMeter, (value) => { Options.main.showRollMeter = value; }) { helpText = "Shows a meter under your character while your roll recharges." });
            menuOptions.Add(new BoolMenuOption("Status Meter: ", () => Options.main.showStatusMeter, (value) => { Options.main.showStatusMeter = value; }) { helpText = "Shows bars under your character for how long you stay stunned, frozen or transformed." });
            menuOptions.Add(new BoolMenuOption("Show Input Delay: ", () => Options.main.showInputDelay, (value) => { Options.main.showInputDelay = value; }) { helpText = "Shows your current input delay in online matches, in frames (60 per second) and milliseconds." });
            menuOptions.Add(new BoolMenuOption("Game Actions Menu: ", () => Options.main.showGameActionsMenu, (value) => { Options.main.showGameActionsMenu = value; })
            {
                helpText = "Adds big map, emote, voice commands and bot takeover to the in-game menu, for controllers with few buttons."
            });
            menuOptions.Add(new BoolMenuOption("Spectate Wide View: ", () => Options.main.spectateWideView, (value) => { Options.main.spectateWideView = value; })
            {
                helpText = "Lets you zoom out while spectating, widening the view to your screen once zoomed out. Needs High Fidelity."
            });
            menuOptions.Add(new BoolMenuOption("Spectate Help Text: ", () => !Options.main.hideSpectateHelpText, (value) => { Options.main.hideSpectateHelpText = !value; }) { helpText = "Shows control hints on screen while spectating." });
            menuOptions.Add(new BoolMenuOption("Bot Info: ", () => Options.main.showBotDebugText, (value) => { Options.main.showBotDebugText = value; }) { helpText = "Shows each bot's difficulty and what it's doing over its head, in matches and replays. For devs debugging bots." });
        }

        public override void Update()
        {
            base.Update();

            // Left/right also open the name entry, like other options change with them
            bool isOnPlayerName = Menu.current == this && playerNameOption != null && menuOptions[cursorY] == playerNameOption;
            if (isOnPlayerName && (Game.input.IsFreshPressed(Control.MenuLeft) || Game.input.IsFreshPressed(Control.MenuRight)))
            {
                ChangeMenu(CreatePlayerNameMenu());
            }
        }

        public override void OnBack()
        {
            if (HasChanges())
            {
                Options.main.SaveToFile();
            }

            // The base menu goes to prevMenu right after this, so route through a message first when shaders or skins were toggled, since those only apply after a restart
            bool shadersChanged = Options.main.disableShaders != originalDisableShaders;
            bool skinsChanged = Options.main.disableSkins != originalDisableSkins;
            if (prevMenu != null && (shadersChanged || skinsChanged))
            {
                prevMenu = CreateRestartRequiredMenu(prevMenu, shadersChanged, skinsChanged);
            }
        }

        public static MessageMenu CreateRestartRequiredMenu(Menu nextMenu, bool shadersChanged, bool skinsChanged)
        {
            string restartOptionsText = shadersChanged && skinsChanged ? "Disable Shaders and Disable Skins options" : shadersChanged ? "Disable Shaders option" : "Disable Skins option";
            return new MessageMenu(nextMenu, "OPTIONS", "", restartOptionsText + " require game reset.");
        }

        // Options apply as they're changed, so discarding restores the originals and re-applies the ones with side effects
        protected override void OnDiscard()
        {
            bool fullScreenChanged = Options.main.fullScreen != originalFullScreen;
            bool windowScaleChanged = Options.main.windowScale != originalWindowScale;
            bool frameRateChanged = Options.main.renderAt30Fps != originalRenderAt30Fps;

            Options.main.fullScreen = originalFullScreen;
            Options.main.windowScale = originalWindowScale;
            Options.main.windowIntegerScaling = originalWindowIntegerScaling;
            Options.main.fullScreenIntegerScaling = originalFullScreenIntegerScaling;
            Options.main.highFidelity = originalHighFidelity;
            Options.main.renderAt30Fps = originalRenderAt30Fps;
            Options.main.showFps = originalShowFps;
            Options.main.sharpSmallText = originalSharpSmallText;
            Options.main.soundVolume = originalSoundVolume;
            Options.main.musicVolume = originalMusicVolume;
            Options.main.playerName = originalPlayerName;
            Options.main.longConnectWaitTime = originalLongConnectWaitTime;
            Options.main.disableShaders = originalDisableShaders;
            Options.main.disableSkins = originalDisableSkins;
            Options.main.disableTileAnimations = originalDisableTileAnimations;
            Options.main.particles = originalParticles;
            Options.main.selectedItemBoxStyle = originalSelectedItemBoxStyle;
            Options.main.hudLayout = originalHudLayout;
            Options.main.hideSpectateHelpText = originalHideSpectateHelpText;
            Options.main.spectateWideView = originalSpectateWideView;
            Options.main.saveAllReplays = originalSaveAllReplays;
            Options.main.itemHotkeysUseItem = originalItemHotkeysUseItem;
            Options.main.swapItemsWhenFull = originalSwapItemsWhenFull;
            Options.main.showBotDebugText = originalShowBotDebugText;
            Options.main.showGameActionsMenu = originalShowGameActionsMenu;
            Options.main.showRollMeter = originalShowRollMeter;
            Options.main.showStatusMeter = originalShowStatusMeter;
            Options.main.showInputDelay = originalShowInputDelay;
            Options.main.skinVoices = originalSkinVoices;
            Options.main.emoteHidesSword = originalEmoteHidesSword;
            Options.main.onlineChat = originalOnlineChat;
            Options.main.botPathfindingThreads = originalBotPathfindingThreads;
            Options.main.botThrottling = originalBotThrottling;

            if (fullScreenChanged) Game.OnFullScreenChange();
            if (windowScaleChanged) Game.OnWindowScaleChange();
            if (frameRateChanged) Game.ApplyFrameRateLimit(Game.window);
        }

        private static string GetPlayerNameText()
        {
            return "Player Name: " + Options.main.playerName;
        }

        private Menu CreatePlayerNameMenu()
        {
            return new PlayerNameMenu(this, OnPlayerNameSubmitted);
        }

        private void OnPlayerNameSubmitted()
        {
            if (playerNameOption != null)
            {
                playerNameOption.text = GetPlayerNameText();
            }

            ChangeMenu(this);
        }

        protected override bool HasChanges()
        {
            return Options.main.fullScreen != originalFullScreen ||
                Options.main.windowScale != originalWindowScale ||
                Options.main.windowIntegerScaling != originalWindowIntegerScaling ||
                Options.main.fullScreenIntegerScaling != originalFullScreenIntegerScaling ||
                Options.main.highFidelity != originalHighFidelity ||
                Options.main.renderAt30Fps != originalRenderAt30Fps ||
                Options.main.showFps != originalShowFps ||
                Options.main.sharpSmallText != originalSharpSmallText ||
                Options.main.soundVolume != originalSoundVolume ||
                Options.main.musicVolume != originalMusicVolume ||
                Options.main.playerName != originalPlayerName ||
                Options.main.longConnectWaitTime != originalLongConnectWaitTime ||
                Options.main.disableShaders != originalDisableShaders ||
                Options.main.disableSkins != originalDisableSkins ||
                Options.main.disableTileAnimations != originalDisableTileAnimations ||
                Options.main.particles != originalParticles ||
                Options.main.selectedItemBoxStyle != originalSelectedItemBoxStyle ||
                Options.main.hudLayout != originalHudLayout ||
                Options.main.hideSpectateHelpText != originalHideSpectateHelpText ||
                Options.main.spectateWideView != originalSpectateWideView ||
                Options.main.saveAllReplays != originalSaveAllReplays ||
                Options.main.itemHotkeysUseItem != originalItemHotkeysUseItem ||
                Options.main.swapItemsWhenFull != originalSwapItemsWhenFull ||
                Options.main.showBotDebugText != originalShowBotDebugText ||
                Options.main.showGameActionsMenu != originalShowGameActionsMenu ||
                Options.main.showRollMeter != originalShowRollMeter ||
                Options.main.showStatusMeter != originalShowStatusMeter ||
                Options.main.showInputDelay != originalShowInputDelay ||
                Options.main.skinVoices != originalSkinVoices ||
                Options.main.emoteHidesSword != originalEmoteHidesSword ||
                Options.main.onlineChat != originalOnlineChat ||
                Options.main.botPathfindingThreads != originalBotPathfindingThreads ||
                Options.main.botThrottling != originalBotThrottling;
        }
    }
}
