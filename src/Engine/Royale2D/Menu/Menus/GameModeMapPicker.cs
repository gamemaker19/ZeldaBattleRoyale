using Shared;

namespace Royale2D
{
    // The create match menus' game mode and map choices. Map game modes are only listed if they have a map, and their map list only has
    // that game mode's maps. Training (offline only) comes last and lists every map
    public class GameModeMapPicker
    {
        public List<GameModeType> gameModes;
        public List<string> gameModeNames;
        public int gameModeIndex;
        public List<string> mapNames = [];
        public List<string> mapDisplayNames = [];
        public int mapIndex;
        readonly bool includeTraining;

        public string mapName => mapNames[mapIndex];
        public bool isTraining => includeTraining && gameModeIndex == gameModes.Count;
        // The picked map's own game mode, which training keeps too (i.e. gladiator spawn points)
        public GameModeType mapGameMode => Assets.maps[mapName].mapModel.gameMode;
        public bool isGladiator => !isTraining && mapGameMode == GameModeType.Gladiator;

        public GameModeMapPicker(bool includeTraining)
        {
            this.includeTraining = includeTraining;
            gameModes = Enum.GetValues<GameModeType>().Where(gameMode => Assets.maps.Values.Any(map => map.mapModel.gameMode == gameMode)).ToList();
            gameModeNames = gameModes.Select(GetDisplayName).ToList();
            // A faux game mode: shown as one in the UI, but not a GameModeType. It's MatchSettings.isTraining on top of the map's own game mode,
            // since every map supports it and still needs its own mode's rules (i.e. battle bus or gladiator spawn points)
            if (includeTraining) gameModeNames.Add("Training");
            SetGameModeIndex(0);
        }

        // Replaces the map lists, so menu options showing them need rebuilding
        public void SetGameModeIndex(int index)
        {
            gameModeIndex = index;
            bool training = isTraining;
            mapNames = Assets.maps.Where(pair => training || pair.Value.mapModel.gameMode == gameModes[index])
                .OrderBy(pair => GetMapSortPriority(pair.Key))
                .ThenBy(pair => pair.Value.displayName, StringComparer.OrdinalIgnoreCase)
                .Select(pair => pair.Key)
                .ToList();
            mapDisplayNames = mapNames.Select(name => Assets.maps[name].displayName).ToList();
            mapIndex = 0;
        }

        // Switches to the map's game mode too, or training. Does nothing if the map no longer exists
        public void TrySelectMap(string mapName, bool training = false)
        {
            if (!Assets.maps.TryGetValue(mapName, out MapWorkspace? map)) return;
            SetGameModeIndex(training && includeTraining ? gameModes.Count : gameModes.IndexOf(map.mapModel.gameMode));
            mapIndex = mapNames.IndexOf(mapName);
        }

        // Anything to show before starting a match, i.e. the first time: the map's intro message, then the enable roll prompt. Each returns
        // to the menu and runs onContinue once done. False if there was nothing to show
        public bool TryShowStartPrompts(Menu menu, GameModeSettings settings, bool isOnline, Action onContinue)
        {
            if (TryShowMapIntroMessage(menu, () => { if (!TryShowEnableRollPrompt(menu, settings, isOnline, onContinue)) onContinue(); })) return true;
            return TryShowEnableRollPrompt(menu, settings, isOnline, onContinue);
        }

        // Skipped for players who already turned roll off, or another of the map's less authentic defaults (i.e. dark world's
        // moon pearl mode, oot's bigger camera view), since they already know their way around Custom Settings
        bool TryShowEnableRollPrompt(Menu menu, GameModeSettings settings, bool isOnline, Action onContinue)
        {
            if (isTraining || Options.main.seenEnableRollPrompt) return false;
            GameModeSettings defaults = Assets.GetDefaultGameModeSettings(mapName, isOnline);
            if (settings.disableRoll || (defaults.moonPearlMode && !settings.moonPearlMode) || settings.cameraZoom < defaults.cameraZoom ||
                (defaults.allowCustomAspect && !settings.allowCustomAspect))
            {
                Options.main.seenEnableRollPrompt = true;
                Options.main.SaveToFile();
                return false;
            }

            Menu.ChangeMenu(new EnableRollMenu(menu, (enable) =>
            {
                Options.main.seenEnableRollPrompt = true;
                Options.main.SaveToFile();
                if (!enable)
                {
                    settings.disableRoll = true;
                    Assets.DisableRollInAllLastGameModeSettings();
                }
                Menu.ChangeMenu(menu);
                onContinue();
            }));
            return true;
        }

        // Explains a map's special defaults the first time a match on it is started.
        // Moon pearl mode's isn't shown in training, where the pearl never runs out
        bool TryShowMapIntroMessage(Menu menu, Action onContinue)
        {
            MessageMenu messageMenu;
            if (!isTraining && mapName == "darkworld" && !Options.main.seenMoonPearlModeMessage)
            {
                Options.main.seenMoonPearlModeMessage = true;
                messageMenu = CreateMoonPearlIntroMenu(menu);
            }
            else if (mapName == "oot" && !Options.main.seenOotViewMessage)
            {
                Options.main.seenOotViewMessage = true;
                messageMenu = CreateOotViewIntroMenu(menu);
            }
            else return false;
            Options.main.SaveToFile();
            messageMenu.onContinue = onContinue;
            Menu.ChangeMenu(messageMenu);
            return true;
        }

        public static MessageMenu CreateMoonPearlIntroMenu(Menu nextMenu)
        {
            return new MessageMenu(nextMenu, "MOON PEARL MODE", "",
                "Dark World map enables a special gameplay option by default: 'Moon Pearl Mode'.\n\n" +
                "There is no Twilight in this mode. Instead, you must constantly collect Moon Pearls, which drop periodically from the sky, to survive the Dark World's twisted atmosphere.\n\n" +
                "You can change it to the standard Twilight in Custom Settings.");
        }

        public static MessageMenu CreateOotViewIntroMenu(Menu nextMenu)
        {
            return new MessageMenu(nextMenu, "LARGE CAMERA VIEW", "",
                "Ocarina of Time map enables special camera options by default: 1.5x Camera Size, and Allow Widescreen.\n\n" +
                "You can change these in Custom Settings, under Bonus Settings.\n\n" +
                "(Players with High Fidelity off still see the SNES screen size.)");
        }

        // Maps listed here come first in this order, then the rest alphabetically
        static readonly string[] MapOrder = ["lightworld", "darkworld", "oot", "towertop", "pyramid", "grove", "iceberg", "temple", "ranch"];

        static int GetMapSortPriority(string mapName)
        {
            int index = Array.IndexOf(MapOrder, mapName);
            return index >= 0 ? index : MapOrder.Length;
        }

        static string GetDisplayName(GameModeType gameMode)
        {
            return gameMode switch
            {
                GameModeType.BattleRoyale => "Battle Royale",
                GameModeType.Gladiator => "Gladiator",
                _ => throw new Exception($"No display name for game mode {gameMode}")
            };
        }
    }
}
