namespace Royale2D
{
    public class CreateOfflineMatchMenu : Menu
    {
        const int DefaultBotCount = 30;
        const int DefaultTeamCount = 10;
        const int DefaultTeamSize = 3;
        const string NotEnoughPlayersFooter = "Need at least 2 non-spectators to start.";

        static readonly List<string> TeamSizeOptions = ["2", "3", "4"];
        static readonly List<string> PlayerTeamSizeOptions = ["Same", "1", "2", "3", "4"];

        // The player is always on the first team, with any teammates and all opponents being bots
        static readonly List<(int playerTeamSize, int opponentTeamSize, int opponentTeamCount)> GladiatorTeamStructures =
            [(1, 1, 1), (1, 1, 2), (1, 1, 3), (2, 2, 1), (1, 2, 1), (1, 3, 1)];
        static readonly List<string> GladiatorTeamStructureOptions = GladiatorTeamStructures
            .Select(t => string.Join("v", Enumerable.Repeat(t.opponentTeamSize, t.opponentTeamCount).Prepend(t.playerTeamSize))).ToList();

        GameModeMapPicker picker = new(includeTraining: true);
        readonly MapPreview mapPreview = new();
        bool isTeams;
        bool isSpectator;
        int botCount = DefaultBotCount;
        int teamCount = DefaultTeamCount;
        int opponentTeamSizeIndex = DefaultTeamSize - OfflineMatch.MinOpponentTeamSize;
        int playerTeamSizeIndex;
        int gladiatorTeamStructureIndex;
        Shared.BotDifficulty botDifficulty;
        Shared.GameModeSettings gameModeSettings;

        bool isGladiator => picker.isGladiator;
        bool isTraining => picker.isTraining;
        int opponentTeamSize => opponentTeamSizeIndex + OfflineMatch.MinOpponentTeamSize;
        int playerTeamSize => playerTeamSizeIndex == 0 ? opponentTeamSize : playerTeamSizeIndex;
        int maxTeamCount => isSpectator
            ? Math.Max(OfflineMatch.MinTeamCount, OfflineMatch.MaxBotCount / opponentTeamSize)
            : OfflineMatch.GetMaxTeamCount(opponentTeamSize, playerTeamSize);

        MatchSettings matchSettings => new MatchSettings(picker.mapName, gameModeSettings.Clone())
        {
            botDifficulty = botDifficulty,
            isTeams = isTeams,
            cpuCount = GetMatchSettingsCpuCount(),
            botTeamCount = GetMatchSettingsBotTeamCount(),
            botTeamSize = opponentTeamSize
        };

        public CreateOfflineMatchMenu(Menu? prevMenu) : base(prevMenu)
        {
            title = "CREATE OFFLINE MATCH";
            SetStartPrompt($"{Control.MenuStart}: Start");

            LoadSavedOptions();
            gameModeSettings = GetGameModeSettings();
            BuildMenuOptions();
            UpdateFooter();
        }

        void UpdateFooter()
        {
            mapPreview.SetMap(picker.mapName);
            SetDefaultFooter($"{mapPreview.footerHint}</>: Change, {Control.MenuBack}: Back");
        }

        Shared.GameModeSettings GetGameModeSettings()
        {
            return Assets.GetLastGameModeSettings(picker.mapName, isOnline: false, isTraining);
        }

        void SetGameModeIndex(int index)
        {
            picker.SetGameModeIndex(index);
            gameModeSettings = GetGameModeSettings();
            BuildMenuOptions();
            UpdateFooter();
        }

        void SetMapIndex(int index)
        {
            picker.mapIndex = index;
            gameModeSettings = GetGameModeSettings();
            UpdateFooter();
        }

        void LoadSavedOptions()
        {
            picker.TrySelectMap(Options.main.lastOfflineMapName, Options.main.lastOfflineIsTraining);
            isTeams = Options.main.lastOfflineIsTeams;
            isSpectator = Options.main.lastOfflineIsSpectator;
            botCount = Math.Clamp(Options.main.lastOfflineBotCount, 1, OfflineMatch.MaxBotCount);
            teamCount = Math.Clamp(Options.main.lastOfflineTeamCount, OfflineMatch.MinTeamCount, OfflineMatch.MaxBotCount);
            opponentTeamSizeIndex = Math.Clamp(Options.main.lastOfflineOpponentTeamSizeIndex, 0, TeamSizeOptions.Count - 1);
            playerTeamSizeIndex = Math.Clamp(Options.main.lastOfflinePlayerTeamSizeIndex, 0, PlayerTeamSizeOptions.Count - 1);
            gladiatorTeamStructureIndex = Math.Clamp(Options.main.lastOfflineGladiatorTeamStructureIndex, 0, GladiatorTeamStructures.Count - 1);
            botDifficulty = Options.main.lastOfflineBotDifficulty;
            ClampTeamCount();
        }

        void SaveOptions()
        {
            Options.main.lastOfflineMapName = picker.mapName;
            Options.main.lastOfflineIsTraining = isTraining;
            Options.main.lastOfflineIsTeams = isTeams;
            Options.main.lastOfflineIsSpectator = isSpectator;
            Options.main.lastOfflineBotCount = botCount;
            Options.main.lastOfflineTeamCount = teamCount;
            Options.main.lastOfflineOpponentTeamSizeIndex = opponentTeamSizeIndex;
            Options.main.lastOfflinePlayerTeamSizeIndex = playerTeamSizeIndex;
            Options.main.lastOfflineGladiatorTeamStructureIndex = gladiatorTeamStructureIndex;
            Options.main.lastOfflineBotDifficulty = botDifficulty;
        }

        void BuildMenuOptions()
        {
            menuOptions.Clear();
            // Up to 9 options, which would reach the start prompt at the default spacing
            ySpacing = 17;
            menuOptions.Add(new ListMenuOption("Game Mode: ", picker.gameModeNames, () => picker.gameModeIndex, SetGameModeIndex, wrap: true));
            menuOptions.Add(new ListMenuOption("Map: ", picker.mapDisplayNames, () => picker.mapIndex, SetMapIndex, wrap: true));

            // Always one bot, so custom settings are the only other choice
            if (isTraining)
            {
                menuOptions.Add(CreateCustomSettingsOption());
                cursorY = Math.Min(cursorY, menuOptions.Count - 1);
                return;
            }

            if (isGladiator)
            {
                menuOptions.Add(new ListMenuOption("Team Structure: ", GladiatorTeamStructureOptions, () => gladiatorTeamStructureIndex, (index) => gladiatorTeamStructureIndex = index));
                menuOptions.Add(CreateBotDifficultyOption());
            }
            else
            {
                menuOptions.Add(new BoolMenuOption("Teams: ", () => isTeams, SetTeams));

                if (isTeams)
                {
                    ClampTeamCount();
                    menuOptions.Add(new SliderMenuOption("Team Count: {0}", teamCount, OfflineMatch.MinTeamCount, maxTeamCount, SetTeamCount));
                    menuOptions.Add(new ListMenuOption("Opponent Team Size: ", TeamSizeOptions, () => opponentTeamSizeIndex, SetOpponentTeamSizeIndex));
                    menuOptions.Add(new ListMenuOption("My Team Size: ", PlayerTeamSizeOptions, () => playerTeamSizeIndex, SetPlayerTeamSizeIndex));
                }
                else
                {
                    menuOptions.Add(new SliderMenuOption("Bot Count: {0}", botCount, 1, OfflineMatch.MaxBotCount, (value) => botCount = value));
                }

                menuOptions.Add(CreateBotDifficultyOption());
                menuOptions.Add(new BoolMenuOption("Spectate: ", () => isSpectator, SetSpectator));
            }

            menuOptions.Add(CreateCustomSettingsOption());
            cursorY =Math.Min(cursorY, Math.Max(0, menuOptions.Count - 1));
        }

        SubmenuMenuOption CreateCustomSettingsOption()
        {
            return new SubmenuMenuOption("Custom Settings", () => new CustomSettingsMenu(this, gameModeSettings, picker.mapName, isOnline: false, isTraining))
            {
                isModified = () => !Assets.IsDefaultCustomSettings(picker.mapName, isOnline: false, gameModeSettings)
            };
        }

        ListMenuOption CreateBotDifficultyOption()
        {
            return new ListMenuOption("Bot Difficulty: ", BotDifficulties.MenuOptions, () => (int)botDifficulty, (index) => botDifficulty = (Shared.BotDifficulty)index, wrap: true);
        }

        void SetTeams(bool value)
        {
            if (isTeams == value)
            {
                return;
            }

            isTeams = value;
            BuildMenuOptions();
        }

        void SetSpectator(bool value)
        {
            if (isSpectator == value)
            {
                return;
            }

            isSpectator = value;
            ClampTeamCount();
            BuildMenuOptions();
        }

        void SetTeamCount(int value)
        {
            teamCount = OfflineMatch.ClampTeamCount(value, opponentTeamSize, playerTeamSize);
        }

        void SetOpponentTeamSizeIndex(int index)
        {
            opponentTeamSizeIndex = index;
            ClampTeamCount();
            BuildMenuOptions();
        }

        void SetPlayerTeamSizeIndex(int index)
        {
            playerTeamSizeIndex = index;
            ClampTeamCount();
            BuildMenuOptions();
        }

        void ClampTeamCount()
        {
            teamCount = OfflineMatch.ClampTeamCount(teamCount, opponentTeamSize, playerTeamSize);
        }

        int GetMatchSettingsCpuCount()
        {
            return isTeams ? 0 : botCount;
        }

        int GetMatchSettingsBotTeamCount()
        {
            if (!isTeams)
            {
                return 0;
            }

            return isSpectator ? teamCount : teamCount - 1;
        }

        public override void Update()
        {
            base.Update();

            // Selecting Custom Settings already moved to its submenu
            if (Menu.current != this) return;
            mapPreview.Update(canShow: true);

            if (Game.input.IsPressed(Control.MenuStart))
            {
                if (!isGladiator && !isTraining && GetNonSpectatorPlayerCount() <= 1)
                {
                    ShowTemporaryFooterError(NotEnoughPlayersFooter);
                    return;
                }

                if (picker.TryShowStartPrompts(this, gameModeSettings, isOnline: false, TryStartMatch)) return;
                TryStartMatch();
            }
        }

        public override void Render()
        {
            base.Render();
            mapPreview.Render(drawer);
        }

        protected override void OnLeave()
        {
            mapPreview.UnloadImage();
        }

        // Picks player choice items first if needed
        void TryStartMatch()
        {
            bool isPlaying = isGladiator || isTraining || !isSpectator;
            if (isPlaying && gameModeSettings.spawnItemMode == Shared.SpawnItemMode.PlayerChoice)
            {
                ChangeMenu(new PlayerChoiceItemsMenu(this, gameModeSettings, StartMatch));
                return;
            }

            StartMatch([]);
        }

        void StartMatch(List<Shared.SpawnItem> mainPlayerSpawnItems)
        {
            Game.PlaySound("sword shine 1");
            MusicManager.main.ChangeMusic("");
            SaveOptions();
            Match.current = CreateMatch();
            Match.current.mainPlayer.spawnItems = mainPlayerSpawnItems;
            Match.current.Start();
        }

        Match CreateMatch()
        {
            if (isTraining)
            {
                return OfflineMatch.Create(new MatchSettings(picker.mapName, gameModeSettings.Clone()) { cpuCount = 1, isTraining = true });
            }

            if (isGladiator)
            {
                (int gladiatorPlayerTeamSize, int gladiatorOpponentTeamSize, int gladiatorOpponentTeamCount) = GladiatorTeamStructures[gladiatorTeamStructureIndex];

                // Offline teams need opponent teams of 2+, so 1v1, 1v1v1 and 1v1v1v1 are solo matches
                if (gladiatorOpponentTeamSize == 1)
                {
                    return OfflineMatch.Create(new MatchSettings(picker.mapName, gameModeSettings.Clone()) { cpuCount = gladiatorOpponentTeamCount, botDifficulty = botDifficulty });
                }

                var settings = new MatchSettings(picker.mapName, gameModeSettings.Clone()) { isTeams = true, botDifficulty = botDifficulty };
                return OfflineMatch.Create(settings, gladiatorOpponentTeamCount + 1, gladiatorOpponentTeamSize, gladiatorPlayerTeamSize, isSpectator: false);
            }

            return OfflineMatch.Create(matchSettings, teamCount, opponentTeamSize, playerTeamSize, isSpectator);
        }

        int GetNonSpectatorPlayerCount()
        {
            if (!isTeams)
            {
                return isSpectator ? botCount : botCount + 1;
            }

            if (isSpectator)
            {
                return teamCount * opponentTeamSize;
            }

            return playerTeamSize + ((teamCount - 1) * opponentTeamSize);
        }
    }

    public class CreateOnlineMatchMenu : Menu
    {
        static readonly List<string> BotTeamSizeOptions = ["2", "3", "4"];
        static readonly int MaxBotFillTo = OnlineMatch.GetMaxBotFillTo(isGladiator: false);
        static readonly int MaxGladiatorBotFillTo = OnlineMatch.GetMaxBotFillTo(isGladiator: true);
        static readonly List<string> LanRelayServerModeOptions = ["embedded", "external"];
        // Menu order, which also makes Team Only the default (index 0). Separate from ChatMode's values, which are serialized
        // and whose default (Disabled) keeps chat off in offline matches
        static readonly List<ChatMode> ChatModeOrder = [ChatMode.TeamOnly, ChatMode.Global, ChatMode.Disabled];
        static readonly List<string> ChatModeOptions = ["Team Only", "Global", "Disabled"];

        OnlineMatchLocalContext localContext;
        GameModeMapPicker picker = new(includeTraining: false);
        readonly MapPreview mapPreview = new();
        bool isTeams;
        bool isOver;
        bool isEditing;
        int lanRelayServerModeIndex;
        int botCount;
        int botTeamCount;
        int botTeamSizeIndex;
        int gladiatorBotFillTo;
        int chatModeIndex;
        bool isP2P = true;
        bool isPrivate;
        string matchName = defaultMatchName;
        Shared.BotDifficulty botDifficulty;
        Shared.GameModeSettings gameModeSettings;

        static string defaultMatchName => Options.main.playerName + "'s Match";
        bool isGladiator => picker.isGladiator;
        int botTeamSize => botTeamSizeIndex + OfflineMatch.MinOpponentTeamSize;
        int maxBotTeamCount => Math.Max(0, OfflineMatch.MaxBotCount / botTeamSize);

        string primaryActionText => isOver ? "Create" : inGame ? "Restart" : "Create";
        MatchSettings? originalSettings;

        // Sent as MatchSettings.botFillTo, which the match turns into bots at the start. Null means cpuCount is used
        int? botFillTo => isGladiator ? gladiatorBotFillTo : isTeams ? null : botCount;

        MatchSettings matchSettings
        {
            get
            {
                MatchSettings? currentSettings = inGame || isEditing ? Match.current?.settings : null;
                MatchSettings settings = new MatchSettings(picker.mapName, gameModeSettings.Clone(), currentSettings?.matchId ?? 0)
                {
                    botDifficulty = botDifficulty,
                    isTeams = isTeams,
                    cpuCount = GetMatchSettingsCpuCount(),
                    botFillTo = botFillTo,
                    botTeamCount = isTeams && !isGladiator ? botTeamCount : 0,
                    botTeamSize = botTeamSize,
                    networkMode = localContext.mode == CreateOrJoinMenuMode.Internet ? MatchNetworkMode.Internet : MatchNetworkMode.Lan,
                    chatMode = ChatModeOrder[chatModeIndex],
                    isP2P = isP2P,
                    matchName = matchName,
                    // LAN joins by ip take the server's first listed match, so a LAN match must never be hidden
                    isPrivate = isPrivate && localContext.mode == CreateOrJoinMenuMode.Internet
                };

                if (currentSettings != null)
                {
                    settings.delayFrames = currentSettings.delayFrames;
                    settings.maxDelayFrames = currentSettings.maxDelayFrames;
                    if (isEditing)
                    {
                        settings.rngSeed = currentSettings.rngSeed;
                    }
                }

                return settings;
            }
        }

        // Editing's footer takes two lines to fit save/discard
        public CreateOnlineMatchMenu(Menu? prevMenu, OnlineMatchLocalContext localContext, bool inGame, bool isOver, bool isEditing = false) :
            base(prevMenu, inGame, twoLineFooter: isEditing)
        {
            this.localContext = localContext;
            this.isOver = isOver;
            this.isEditing = isEditing;
            int defaultBotTeamSize = NetcodeConfig.DebugTeamSize <= 0 ? NetcodeConfig.DefaultTeamSize : NetcodeConfig.DebugTeamSize;
            botTeamSizeIndex = Math.Clamp(defaultBotTeamSize, OfflineMatch.MinOpponentTeamSize, OfflineMatch.MaxTeamSize) - OfflineMatch.MinOpponentTeamSize;
            LoadSavedOptions();

            MatchSettings? currentSettings = inGame || isEditing ? Match.current?.settings : null;
            if (currentSettings != null)
            {
                picker.TrySelectMap(currentSettings.mapName);
                isTeams = currentSettings.isTeams;
                int currentBotFillTo = currentSettings.botFillTo ?? currentSettings.cpuCount + ((Match.current as OnlineMatch)?.GetNonSpectatorHumanCount() ?? 0);
                if (isGladiator)
                {
                    gladiatorBotFillTo = Math.Clamp(currentBotFillTo, 0, MaxGladiatorBotFillTo);
                }
                else
                {
                    botCount = Math.Clamp(currentBotFillTo, 0, MaxBotFillTo);
                }
                int currentBotTeamSize = Math.Clamp(currentSettings.botTeamSize, OfflineMatch.MinOpponentTeamSize, OfflineMatch.MaxTeamSize);
                botTeamSizeIndex = currentBotTeamSize - OfflineMatch.MinOpponentTeamSize;
                botTeamCount = Math.Clamp(currentSettings.botTeamCount, 0, maxBotTeamCount);
                chatModeIndex = Math.Max(ChatModeOrder.IndexOf(currentSettings.chatMode), 0);
                isP2P = currentSettings.isP2P;
                isPrivate = currentSettings.isPrivate;
                botDifficulty = currentSettings.botDifficulty;
                matchName = currentSettings.matchName;
            }
            gameModeSettings = currentSettings != null && currentSettings.mapName == picker.mapName
                ? currentSettings.gameModeSettings.Clone()
                : Assets.GetLastGameModeSettings(picker.mapName, isOnline: true);

            title = GetTitle();
            if (isEditing)
            {
                originalSettings = currentSettings;
                EnableSaveDiscard();
            }
            else
            {
                SetStartPrompt($"{Control.MenuStart}: {primaryActionText}");
            }

            BuildMenuOptions();
            UpdateFooter();
        }

        void UpdateFooter()
        {
            mapPreview.SetMap(picker.mapName);
            SetDefaultFooter(isEditing
                ? $"{mapPreview.footerHint}</>: Change,\n{SaveDiscardFooter}"
                : $"{mapPreview.footerHint}</>: Change, {Control.MenuBack}: Back");
        }

        void LoadSavedOptions()
        {
            if (inGame || isEditing)
            {
                return;
            }

            picker.TrySelectMap(Options.main.lastOnlineMapName);
            isTeams = Options.main.lastOnlineIsTeams;
            botCount = Math.Clamp(Options.main.lastOnlineBotCount, 0, MaxBotFillTo);
            botTeamSizeIndex = Math.Clamp(Options.main.lastOnlineBotTeamSizeIndex, 0, BotTeamSizeOptions.Count - 1);
            gladiatorBotFillTo = Math.Clamp(Options.main.lastOnlineGladiatorBotFillTo, 0, MaxGladiatorBotFillTo);
            botTeamCount = Math.Clamp(Options.main.lastOnlineBotTeamCount, 0, maxBotTeamCount);
            lanRelayServerModeIndex = Math.Clamp(Options.main.lastLanRelayServerModeIndex, 0, LanRelayServerModeOptions.Count - 1);
            chatModeIndex = Math.Clamp(Options.main.lastOnlineChatModeIndex, 0, ChatModeOptions.Count - 1);
            isP2P = Options.main.lastOnlineIsP2P;
            isPrivate = Options.main.lastOnlineIsPrivate;
            botDifficulty = Options.main.lastOnlineBotDifficulty;
            if (CanChangeLanRelayServerMode())
            {
                localContext = OnlineMatchLocalContext.CreateForLanHost((LanRelayServerMode)lanRelayServerModeIndex);
            }
        }

        void SaveOptions()
        {
            Options.main.lastOnlineMapName = picker.mapName;
            Options.main.lastOnlineIsTeams = isTeams;
            Options.main.lastOnlineBotCount = botCount;
            Options.main.lastOnlineBotTeamCount = botTeamCount;
            Options.main.lastOnlineBotTeamSizeIndex = botTeamSizeIndex;
            Options.main.lastOnlineGladiatorBotFillTo = gladiatorBotFillTo;
            Options.main.lastLanRelayServerModeIndex = lanRelayServerModeIndex;
            Options.main.lastOnlineChatModeIndex = chatModeIndex;
            Options.main.lastOnlineIsP2P = isP2P;
            Options.main.lastOnlineIsPrivate = isPrivate;
            Options.main.lastOnlineBotDifficulty = botDifficulty;
        }

        void BuildMenuOptions()
        {
            menuOptions.Clear();
            // Up to 8 options, which would reach the start prompt at the default spacing
            ySpacing = 16;
            menuOptions.Add(new ListMenuOption("Game Mode: ", picker.gameModeNames, () => picker.gameModeIndex, SetGameModeIndex, wrap: true));
            menuOptions.Add(new ListMenuOption("Map: ", picker.mapDisplayNames, () => picker.mapIndex, SetMapIndex, wrap: true));
            menuOptions.Add(new BoolMenuOption("Teams: ", () => isTeams, SetTeams));
            if (isGladiator)
            {
                // Bots even out the teams in teams mode
                menuOptions.Add(CreateBotFillToOption(gladiatorBotFillTo, MaxGladiatorBotFillTo, (value) => gladiatorBotFillTo = value));
            }
            else if (isTeams)
            {
                ClampBotTeamCount();
                menuOptions.Add(new SliderMenuOption("Bot Team Count: {0}", botTeamCount, 0, maxBotTeamCount, SetBotTeamCount));
                menuOptions.Add(new ListMenuOption("Bot Team Size: ", BotTeamSizeOptions, () => botTeamSizeIndex, SetBotTeamSizeIndex));
            }
            else
            {
                menuOptions.Add(CreateBotFillToOption(botCount, MaxBotFillTo, (value) => botCount = value));
            }
            menuOptions.Add(new ListMenuOption("Bot Difficulty: ", BotDifficulties.MenuOptions, () => (int)botDifficulty, (index) => botDifficulty = (Shared.BotDifficulty)index, wrap: true));
            menuOptions.Add(new SubmenuMenuOption("Netplay Settings", CreateNetplaySettingsMenu));
            menuOptions.Add(new SubmenuMenuOption("Custom Settings", () => new CustomSettingsMenu(this, gameModeSettings, picker.mapName, isOnline: true))
            {
                isModified = () => !Assets.IsDefaultCustomSettings(picker.mapName, isOnline: true, gameModeSettings)
            });
            cursorY = Math.Min(cursorY, Math.Max(0, menuOptions.Count - 1));
        }

        // Filling to 1 adds nothing over 0, since a match needs at least 2 to start
        static SliderMenuOption CreateBotFillToOption(int value, int maxValue, Action<int> setValue)
        {
            return new SliderMenuOption("Bot Fill To: {0}", value, 0, maxValue, setValue,
                isValueAllowed: (fillTo) => fillTo != 1,
                getValueLabel: (fillTo) => fillTo == 0 ? "No bots" : null);
        }

        void SetGameModeIndex(int index)
        {
            picker.SetGameModeIndex(index);
            gameModeSettings = Assets.GetLastGameModeSettings(picker.mapName, isOnline: true);
            BuildMenuOptions();
            UpdateFooter();
        }

        void SetMapIndex(int index)
        {
            picker.mapIndex = index;
            gameModeSettings = Assets.GetLastGameModeSettings(picker.mapName, isOnline: true);
            UpdateFooter();
        }

        NetplaySettingsMenu CreateNetplaySettingsMenu()
        {
            string originalMatchName = matchName;
            int originalChatModeIndex = chatModeIndex;
            int originalLanRelayServerModeIndex = lanRelayServerModeIndex;
            bool originalIsP2P = isP2P;
            bool originalIsPrivate = isPrivate;
            NetplaySettingsMenu menu = new NetplaySettingsMenu(this,
                hasChanges: () => matchName != originalMatchName || isPrivate != originalIsPrivate || chatModeIndex != originalChatModeIndex ||
                    lanRelayServerModeIndex != originalLanRelayServerModeIndex || isP2P != originalIsP2P,
                discard: () =>
                {
                    matchName = originalMatchName;
                    isPrivate = originalIsPrivate;
                    chatModeIndex = originalChatModeIndex;
                    if (lanRelayServerModeIndex != originalLanRelayServerModeIndex) SetLanRelayServerModeIndex(originalLanRelayServerModeIndex);
                    isP2P = originalIsP2P;
                });

            List<MenuOption> options = menu.menuOptions;
            // Only internet servers have a match list to show the name in
            if (localContext.mode == CreateOrJoinMenuMode.Internet)
            {
                MenuOption matchNameOption = null!;
                matchNameOption = new TransitionMenuOption(GetMatchNameOptionText(menu), () => CreateMatchNameMenu(menu, matchNameOption))
                {
                    helpText = "Shown next to the match ID in the match list. Players still join with the ID."
                };
                options.Add(matchNameOption);
                // Fixed once the match exists, since its id was picked for it
                if (!isEditing && !inGame)
                {
                    options.Add(new BoolMenuOption("Private: ", () => isPrivate, (value) => isPrivate = value)
                    {
                        helpText = "Hidden from the match list with a random ID, so only players you give the ID to can join."
                    });
                }
            }
            options.Add(new ListMenuOption("Chat: ", ChatModeOptions, () => chatModeIndex, (index) => chatModeIndex = index)
            {
                helpText = "Who players can send messages to: just their team, everyone, or no one."
            });
            if (CanChangeLanRelayServerMode())
            {
                options.Add(new ListMenuOption("Relay Server Mode: ", LanRelayServerModeOptions, () => lanRelayServerModeIndex, SetLanRelayServerModeIndex)
                {
                    helpText = "Embedded runs the relay server inside your game. External uses a standalone one on this computer."
                });
            }
            options.Add(new BoolMenuOption("Direct Connections: ", () => isP2P, (value) => isP2P = value)
            {
                helpText = "Players also send inputs straight to each other, which lowers lag. Shares IP addresses."
            });
            return menu;
        }

        string GetMatchNameOptionText(Menu menu)
        {
            string text = "Match Name: " + matchName;
            BitmapFont font = BitmapFont.FromFontType(FontType.Normal);
            int maxWidth = Game.ClassicScreenW - 20 - menu.startPos.x;
            return font.GetTextWidth(text) > maxWidth ? font.Ellipsize(text, maxWidth) : text;
        }

        EnterTextMenu CreateMatchNameMenu(Menu netplaySettingsMenu, MenuOption matchNameOption)
        {
            return new EnterTextMenu(netplaySettingsMenu, "MATCH NAME", "Enter a match name:", NetcodeConfig.MaxMatchNameLength, (text) =>
            {
                string sanitized = MatchSettings.SanitizeMatchName(text);
                matchName = sanitized == "" ? defaultMatchName : sanitized;
                matchNameOption.text = GetMatchNameOptionText(netplaySettingsMenu);
                ChangeMenu(netplaySettingsMenu);
            }) { text = matchName };
        }

        bool CanChangeLanRelayServerMode()
        {
            return !isEditing && !inGame && localContext.mode == CreateOrJoinMenuMode.Lan;
        }

        void SetLanRelayServerModeIndex(int index)
        {
            lanRelayServerModeIndex = index;
            localContext = OnlineMatchLocalContext.CreateForLanHost((LanRelayServerMode)lanRelayServerModeIndex);
        }

        void SetTeams(bool value)
        {
            if (isTeams == value)
            {
                return;
            }

            isTeams = value;
            BuildMenuOptions();
        }

        void SetBotTeamCount(int value)
        {
            botTeamCount = Math.Clamp(value, 0, maxBotTeamCount);
        }

        void SetBotTeamSizeIndex(int index)
        {
            botTeamSizeIndex = index;
            ClampBotTeamCount();
            BuildMenuOptions();
        }

        void ClampBotTeamCount()
        {
            botTeamCount = Math.Clamp(botTeamCount, 0, maxBotTeamCount);
        }

        int GetMatchSettingsCpuCount()
        {
            // Ignored when botFillTo is set
            return botFillTo == null ? botTeamCount * botTeamSize : 0;
        }

        public override void Update()
        {
            // Saving goes to a refreshed lobby menu, so this is handled before base back goes to the old one
            if (isEditing && Game.input.IsPressed(Control.MenuBack))
            {
                if (HasChanges()) SubmitOnlineMatch();
                else ChangeMenu(prevMenu);
                return;
            }

            base.Update();

            // Selecting Custom Settings already moved to its submenu
            if (Menu.current != this) return;
            mapPreview.Update(canShow: true);

            if (!isEditing && Game.input.IsPressed(Control.MenuStart))
            {
                if (picker.TryShowStartPrompts(this, gameModeSettings, isOnline: true, SubmitOnlineMatch)) return;
                SubmitOnlineMatch();
            }
        }

        public override void Render()
        {
            base.Render();
            mapPreview.Render(drawer);
        }

        protected override void OnLeave()
        {
            mapPreview.UnloadImage();
        }

        protected override bool HasChanges()
        {
            if (originalSettings == null) return false;
            MatchSettings settings = matchSettings;
            return settings.mapName != originalSettings.mapName ||
                settings.isTeams != originalSettings.isTeams ||
                settings.cpuCount != originalSettings.cpuCount ||
                settings.botTeamCount != originalSettings.botTeamCount ||
                settings.botTeamSize != originalSettings.botTeamSize ||
                settings.chatMode != originalSettings.chatMode ||
                settings.isP2P != originalSettings.isP2P ||
                settings.botFillTo != originalSettings.botFillTo ||
                settings.botDifficulty != originalSettings.botDifficulty ||
                settings.matchName != originalSettings.matchName ||
                !settings.gameModeSettings.ValueEquals(originalSettings.gameModeSettings);
        }

        string GetTitle()
        {
            if (!inGame)
            {
                return isEditing ? "EDIT MATCH" : "CREATE ONLINE MATCH";
            }
            else
            {
                if (isOver) return "CREATE NEW MATCH";
                else return "RESTART MATCH";
            }
        }

        void SubmitOnlineMatch()
        {
            try
            {
                SaveOptions();
                if (isEditing)
                {
                    if (Match.current is OnlineMatch editingOnlineMatch)
                    {
                        MatchSettings settings = matchSettings;
                        AssetChecksums.Stamp(settings);
                        editingOnlineMatch.matchTcpClient.SendTcpRequest<bool>(new ChangeMatchSettingsRequest(editingOnlineMatch.settings.matchId, settings, editingOnlineMatch.mainPlayer.id, OnlineMatch.JoinToken));
                        editingOnlineMatch.settings = settings;
                        if (!settings.isTeams)
                        {
                            SetNonSpectatorAlliancesToPlayerIds(editingOnlineMatch);
                        }
                        // Editing only opens from the lobby, which always has a back menu
                        ChangeMenu(new MatchLobbyMenu(prevMenu!.prevMenu!, editingOnlineMatch));
                    }
                    return;
                }

                if (Match.current is OnlineMatch currentOnlineMatch)
                {
                    Func<OnlineMatch> restartMatch = currentOnlineMatch.BeginRestart(matchSettings);
                    // The old match is gone by now, so a failed restart goes back to creating a match from the main menu
                    var errorBackMenu = new CreateOnlineMatchMenu(new MainMenu(), localContext, false, false);
                    ChangeMenu(new OnlineMatchConnectMenu(restartMatch, errorBackMenu, new MainMenu(), title));
                    return;
                }

                MatchSettings createSettings = matchSettings;
                ChangeMenu(new OnlineMatchConnectMenu(() => OnlineMatch.Create(localContext, createSettings), this, inGame ? new MainMenu() : this, title));
            }
            catch (Exception ex)
            {
                ChangeMenu(MessageMenu.CreateErrorMenu(this, title, ex.Message));
            }
        }

        void SetNonSpectatorAlliancesToPlayerIds(OnlineMatch match)
        {
            for (int i = 0; i < match.players.Count; i++)
            {
                SyncedPlayerData player = match.players[i];
                if (!player.IsSpectator())
                {
                    player.alliance = player.id;
                }
            }
        }
    }

    // The create online match menu's netplay options. They edit that menu's state directly, so its options are built there
    public class NetplaySettingsMenu : Menu
    {
        Func<bool> hasChanges;
        Action discard;

        public NetplaySettingsMenu(Menu prevMenu, Func<bool> hasChanges, Action discard) : base(prevMenu)
        {
            this.hasChanges = hasChanges;
            this.discard = discard;
            title = "NETPLAY SETTINGS";
            SetDefaultFooter($"</>: Change, {SaveDiscardFooter}");
            EnableSaveDiscard();
        }

        protected override bool HasChanges()
        {
            return hasChanges();
        }

        protected override void OnDiscard()
        {
            discard();
        }
    }
}
