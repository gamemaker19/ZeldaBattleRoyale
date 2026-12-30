using Shared;
using System.Text.RegularExpressions;

namespace Royale2D
{
    // Single runs pathfinding on the main thread, where the bots' frame budget covers it
    public enum BotPathfindingThreads { Single, Low, Normal, High }
    public enum ParticleSetting { Off, Low, Normal }
    public enum OnlineChatSetting { Disabled, VoiceCommandsOnly, Enabled }

    public class Options
    {
        public string skin = "";
        public List<string> favoriteSkins = [];
        public SkinSort skinSort;

        #region general settings
        public const string DefaultPlayerName = "player1";
        public string playerName = DefaultPlayerName;
        public int soundVolume = 100;
        public int musicVolume = 100;
        // For slow connections: waits longer for the relay server's replies (TCP) and for the match connection to open (UDP)
        public bool longConnectWaitTime;
        public static readonly List<string> ConnectWaitTimeOptions = ["Normal", "Long"];
        public int GetTcpTimeoutSeconds() => longConnectWaitTime ? 10 : 4;
        public int GetUdpTimeoutSeconds() => longConnectWaitTime ? 20 : 10;
        public bool hideSpectateHelpText;
        // Auto saves each match under its own name instead of over lastreplay.bin
        public bool saveAllReplays;
        // While spectating or watching a replay, the view can zoom, and when zoomed out widens to the window even if the match doesn't allow widescreen
        public bool spectateWideView = true;
        // Each bot's mode, difficulty and behavior over it, in any match. Replays use what the replay recorded
        public bool showBotDebugText;
        // Item hotkeys (1-5) also use the item they select. See ItemHotkeyUseInputReader
        public bool itemHotkeysUseItem;
        public static readonly List<string> ItemHotkeysOptions = ["Select", "Select + Use"];
        // Picking up or buying an item with no room tosses the selected item to make room. Read when a match's players are created, so it
        // applies from the next match
        public bool swapItemsWhenFull = PlaytestFlags.SwapItemsWhenFullOnByDefault;
        // Adds a menu of optional controls to the in-game menu, for controllers with few buttons. See GameActionsMenu
        public bool showGameActionsMenu;
        public bool showRollMeter;
        public bool showStatusMeter;
        public bool showInputDelay;
        // Skins play their own sounds instead of the usual character sounds
        public bool skinVoices = PlaytestFlags.SkinVoicesOnByDefault;
        // The spin emote draws no sword, and its end sparkle comes from the hand, so new players don't mistake it for a spin attack
        public bool emoteHidesSword = true;
        // Only hides chat for this player, who also can't send what they don't see. See Match.ShowsTextChat
        public OnlineChatSetting onlineChat = OnlineChatSetting.Enabled;
        public static readonly List<string> OnlineChatOptions = ["Disabled", "Voice Commands Only", "Enabled"];

        // How many cores bot pathfinding may use, leaving the rest for the game, the OS and anything else running (i.e. streaming).
        // Bots only run on the machine controlling them, so it's a local setting rather than a match rule. Read when a match's world
        // is created, so changing it applies from the next match. See ThreadedBotWorkScheduler.GetWorkerCount
        public BotPathfindingThreads botPathfindingThreads = BotPathfindingThreads.Normal;
        public static readonly List<string> BotPathfindingThreadsOptions = ["Single", "Low", "Normal", "High"];
        // Off, bots never skip updates and the smart bot count stays fixed, however slow the frames get. See BotUpdater and BotGovernor
        public bool botThrottling = true;
        #endregion

        #region video settings
        public bool fullScreen = false;
        public bool showFps;
        // Small text is the menu font at half scale, which needs high fidelity to be readable
        public bool sharpSmallText;
        public static readonly List<string> SmallTextOptions = ["Default", "Sharp"];
        
        public int windowScale = 4;
        public static readonly List<string> WindowScaleOptions = ["1x", "2x", "3x", "4x", "5x", "6x", "7x", "8x"];
        public uint GetWindowScale() => (uint)windowScale + 1;

        // Scales the game by whole numbers only, so every pixel is the same size, with black bars taking up the rest of the window
        public bool windowIntegerScaling = true;
        public bool fullScreenIntegerScaling;
        public static readonly List<string> ScalingOptions = ["Fill", "Integer"];

        // Off renders at native 256x224 (least VRAM/fill-rate). On draws straight onto the window at its native resolution, see Game.highFidelity
        public bool highFidelity = true;

        // Renders at 30 FPS while the simulation keeps running at 60 (two steps per rendered frame), for machines that can't hold 60
        public bool renderAt30Fps;
        public static readonly List<string> FrameRateOptions = ["60", "30"];

        // Read once at startup, so changing it applies on the next launch
        public bool disableShaders;

        // The notice that the system doesn't support shaders is shown only once, since the player can't fix it
        public bool shownNoShaderSupportNotice;

        // Read once at startup, so changing it applies on the next launch
        public bool disableSkins;

        public bool disableTileAnimations;

        public ParticleSetting particles = ParticleSetting.Normal;
        public static readonly List<string> ParticlesOptions = ["Off", "Low", "Normal"];

        // 1-based frame of hud_item_box_selected
        public int selectedItemBoxStyle = 1;

        // HudLayout.id. Kept even if that layout is missing, so it comes back if its file does
        public string hudLayout = HudLayouts.DefaultId;
        #endregion

        #region hidden menu state
        public int lastBattleRoyaleModeIndex;
        public int lastLanCreateOrJoinMenuIndex;
        public int lastInternetCreateOrJoinMenuIndex;
        public int lastInternetServerIndex;
        public string lastLanJoinIp = "";
        public bool lastControlsIsController;

        public string lastOfflineMapName = "";
        public bool lastOfflineIsTraining;
        public bool lastOfflineIsTeams;
        public bool lastOfflineIsSpectator;
        public int lastOfflineBotCount = 30;
        public int lastOfflineTeamCount = 10;
        public int lastOfflineOpponentTeamSizeIndex = 1;
        public int lastOfflinePlayerTeamSizeIndex;
        public int lastOfflineGladiatorTeamStructureIndex;
        public BotDifficulty lastOfflineBotDifficulty;

        public string lastOnlineMapName = "";
        public bool lastOnlineIsTeams;
        public int lastOnlineBotCount = NetcodeConfig.DefaultCpuCount;
        public int lastOnlineBotTeamCount = NetcodeConfig.DefaultCpuCount / NetcodeConfig.DefaultTeamSize;
        public int lastOnlineBotTeamSizeIndex = NetcodeConfig.DefaultTeamSize - OfflineMatch.MinOpponentTeamSize;
        public int lastOnlineGladiatorBotFillTo;
        public int lastLanRelayServerModeIndex;
        public int lastOnlineChatModeIndex;
        public bool lastOnlineIsP2P = true;
        public bool lastOnlineIsPrivate;
        public BotDifficulty lastOnlineBotDifficulty;

        // Only read and written through Assets.GetLastGameModeSettings and the methods next to it, which pick the keys
        public Dictionary<string, GameModeSettings> lastCustomSettings = [];
        public bool seenMoonPearlModeMessage;
        public bool seenOotViewMessage;
        public bool seenEnableRollPrompt;
        // Player choice spawn items, offline and online
        public List<SpawnItem> lastPlayerChoiceItems = [];
        #endregion

        static FilePath filePath => PathConstants.gameOutputFolderPath.AppendFile(PathConstants.OptionsFileName);

        static Options? _main;
        static bool _isFirstLaunch;

        // True when there was no options file yet the first time options were loaded, i.e. the game has never been launched here before
        public static bool isFirstLaunch
        {
            get
            {
                _ = main;
                return _isFirstLaunch;
            }
        }

        public static Options main
        {
            get
            {
                if (_main == null)
                {
                    _isFirstLaunch = !filePath.Exists();
                    string text;
                    try
                    {
                        text = filePath.Exists() ? File.ReadAllText(filePath.fullPath) : "";
                    }
                    catch (Exception ex)
                    {
                        // Falling back to the defaults would overwrite the player's file on the next save
                        throw new FatalMessageException($"Your options file '{filePath.fullPath}' couldn't be read. Make sure no other program is using it and launch the game again.", ex);
                    }
                    if (string.IsNullOrEmpty(text))
                    {
                        _main = new Options();
                    }
                    else
                    {
                        try
                        {
                            _main = JsonHelpers.DeserializeJson<Options?>(text) ?? throw new Exception("options.txt is null");
                            if (_main.HasInvalidValues()) throw new Exception("options.txt has out of range values");
                        }
                        catch (Exception ex)
                        {
                            throw new FatalMessageException($"Your options file '{filePath.fullPath}' is corrupted, or no longer works with this version. Please delete it and launch the game again.", ex);
                        }
                    }

                    _main.Validate();
                }

                return _main;
            }
        }

        public bool SaveToFile()
        {
            try
            {
                JsonHelpers.SerializeToJsonFile(filePath, this);
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogRelease("Failed to save options: " + ex.Message);
                return false;
            }
        }

        public void Validate()
        {
            playerName = SanitizePlayerName(playerName);
            lastLanJoinIp ??= "";
            lastOfflineMapName ??= "";
            lastOnlineMapName ??= "";
            lastCustomSettings ??= [];
            lastPlayerChoiceItems ??= [];
            lastPlayerChoiceItems.RemoveAll(item => item == null);
            foreach (string mapName in lastCustomSettings.Where(pair => pair.Value == null).Select(pair => pair.Key).ToList())
            {
                lastCustomSettings.Remove(mapName);
            }

            lastBattleRoyaleModeIndex = Math.Clamp(lastBattleRoyaleModeIndex, 0, 2);
            lastLanCreateOrJoinMenuIndex = Math.Clamp(lastLanCreateOrJoinMenuIndex, 0, 1);
            lastInternetCreateOrJoinMenuIndex = Math.Clamp(lastInternetCreateOrJoinMenuIndex, 0, 2);
            lastInternetServerIndex = Math.Max(0, lastInternetServerIndex);
            lastOfflineBotCount = Math.Clamp(lastOfflineBotCount, 1, OfflineMatch.MaxBotCount);
            lastOfflineTeamCount = Math.Clamp(lastOfflineTeamCount, OfflineMatch.MinTeamCount, OfflineMatch.MaxBotCount);
            lastOfflineOpponentTeamSizeIndex = Math.Clamp(lastOfflineOpponentTeamSizeIndex, 0, OfflineMatch.MaxTeamSize - OfflineMatch.MinOpponentTeamSize);
            lastOfflinePlayerTeamSizeIndex = Math.Clamp(lastOfflinePlayerTeamSizeIndex, 0, OfflineMatch.MaxTeamSize);
            lastOnlineBotCount = Math.Clamp(lastOnlineBotCount, 0, OfflineMatch.MaxBotCount);
            lastOnlineBotTeamCount = Math.Clamp(lastOnlineBotTeamCount, 0, OfflineMatch.MaxBotCount);
            lastOnlineBotTeamSizeIndex = Math.Clamp(lastOnlineBotTeamSizeIndex, 0, OfflineMatch.MaxTeamSize - OfflineMatch.MinOpponentTeamSize);
            lastLanRelayServerModeIndex = Math.Clamp(lastLanRelayServerModeIndex, 0, 1);
            lastOnlineChatModeIndex = Math.Clamp(lastOnlineChatModeIndex, 0, 2);
            if (!Enum.IsDefined(botPathfindingThreads)) botPathfindingThreads = BotPathfindingThreads.Normal;
            if (!Enum.IsDefined(particles)) particles = ParticleSetting.Normal;
            if (!Enum.IsDefined(onlineChat)) onlineChat = OnlineChatSetting.Enabled;
            selectedItemBoxStyle = Math.Max(1, selectedItemBoxStyle);
            hudLayout ??= HudLayouts.DefaultId;
            favoriteSkins ??= [];
        }

        // Values the menus index lists with, so out of range ones (a hand-edited file) would crash later instead of on launch
        public bool HasInvalidValues()
        {
            return windowScale < 0 || windowScale >= WindowScaleOptions.Count ||
                soundVolume < 0 || soundVolume > 100 || musicVolume < 0 || musicVolume > 100 ||
                !Enum.IsDefined(skinSort) || !Enum.IsDefined(lastOfflineBotDifficulty) || !Enum.IsDefined(lastOnlineBotDifficulty);
        }

        // Trims, replaces anything but printable ASCII with "?" to prevent possible issues, and enforces the max length. Never returns an empty name
        public static string SanitizePlayerName(string? name)
        {
            name = Regex.Replace((name ?? "").Trim(), @"[^\u0020-\u007E]+", "?");
            if (name.Length > NetcodeConfig.MaxPlayerNameLength)
            {
                name = name.Substring(0, NetcodeConfig.MaxPlayerNameLength).TrimEnd();
            }

            return name.Length == 0 ? DefaultPlayerName : name;
        }

        public PlayerRequestData getPlayerRequestData()
        {
            return new PlayerRequestData(playerName, skin, swapItemsWhenFull);
        }
    }
}
