using SFML.Graphics;
using Pathfinding;
using Shared;

namespace Royale2D
{
    // The world ONLY exists when the match starts, not when waiting in lobby
    public class World
    {
        public List<WorldSection> sections = new List<WorldSection>();
        // Filled at load and only read after, so pathfinding threads can look up which section a searched grid belongs to
        public readonly Dictionary<TileData[,], WorldSection> sectionsByBaseTileGrid = [];
        public int frameNum;   // Never change manually. Should only be modified by Update()
        public bool steppedThisTick;   // Whether Update() ran this WorldHost tick, which already updates viewer state
        public Storm storm;
        public Tips tips;
        // Both null when the map has no minimaps, which only Gladiator maps can leave out
        public BattleBusScreen? battleBusScreen;
        public FluteScreen? fluteScreen;
        public FullscreenMap? fullscreenMap;
        public MapMarkers mapMarkers;
        public GameMode gameMode;
        public DamageResolver damageResolver;
        public MasterSwordPedestal? masterSwordPedestal;
        public MasterSwordTracker masterSwordTracker;
        public MoonPearlTracker moonPearlTracker;
        public TriforceTracker triforceTracker;
        public CompassTracker compassTracker;
        // Only in moon pearl mode
        public MoonPearlSpawner? moonPearlSpawner;
        // Only in battle royale outside moon pearl mode
        public CrystalDropSpawner? crystalDropSpawner;
        public ItemRarityChart itemRarityChart;
        public PickupRarityChart pickupRarityChart;
        public ShopWares shopWares;
        public NavMeshNode? masterSwordEndNodeCache;
        // Field items placed in the map (i.e. swords in the woods), each with the footprint to stand on to pick it up and the closest nav mesh
        // node to that, for PlacedFieldItemBN. Filled once on load, leaving out any with nowhere to stand. A placed item that's picked up is
        // gone for good, since dropping it again makes a new FieldItem
        public readonly List<(FieldItem item, GridCoords pickupCoords, NavMeshNode node)> placedFieldItems = [];
        public List<BotBed> botBeds = [];
        // Bots going for the master sword, see GetMasterSwordBNEligibility. Bot state, only meaningful on the bot input owner
        public readonly List<Character> masterSwordRushers = [];
        // Rushers that joined past the cap because an enemy was pulling, dropped once the pull ends
        public readonly List<Character> masterSwordPullJoiners = [];
        public readonly BotCrystalMemory botCrystalMemory = new();
        // Which bots go for dropped legendary items, see LegendaryItemBN. Bot state, only meaningful on the bot input owner
        public readonly LegendaryDropChase legendaryDropChase;
        // Null unless mono-skin is on
        public readonly string? monoSkinName;
        // Rolled at match start (GetMasterSwordBNEligibility.RollMaxRushers)
        public int maxMasterSwordRushers;
        public SoundManager soundManager = new SoundManager();
        public IBotWorkScheduler botWorkScheduler;
        public BotPrioritizer botPrioritizer;
        public BotUpdater botUpdater;
        public BotGovernor botGovernor;
        public PathfinderNoAllocObjectPool pathfinderNoAllocObjectPool = new();
        public List<Character> characters = new List<Character>();
        public List<Character> squadLeads = new List<Character>();
        public List<MirrorPortal> mirrorPortals = new List<MirrorPortal>();

        // Notes on these two character variables: mainCharacter is the local human player's character, null when the local player is a spectator (spectators get no character).
        // specCharacter is always set, and is the same as mainCharacter when not spectating. When dead, mainCharacter is the (dead) player's character, and specCharacter is whatever character is being spectated.
        // Characters are not removed when dead, this vastly simplifies a lot of the code
        public Character? mainCharacter;
        public Character specCharacter;

        public bool startedSpecAfterDeath;
        public HUD hud;
        public Camera camera;

        public bool freeLookEnabled;
        public Point freeLookPos;
        public WorldSection freeLookSection = null!;
        public string freeLookBaseMusic = "";
        public bool freeLookBaseIsSectionMusic;
        const float FreeLookPanSpeed = 2f; // px/frame

        // Local only: replay viewers and spectators with no teammate left can zoom, starting at the match's camera size
        float? viewerZoom;

        public ChatInput chatInput = new ChatInput();
        public readonly VoiceCommandMenu voiceCommandMenu = new();

        public WorldSection mainSection;

        public WorldHost worldHost;
        public Match match => worldHost.match;
        public MapWorkspace map => worldHost.map;
        // Cached since map.name allocates a new string each call
        readonly bool isDarkWorld;
        public bool IsDarkWorld() => isDarkWorld;
        public bool IsMasterSwordRandomized() => match.settings.gameModeSettings.masterSwordMode == Shared.MasterSwordMode.Randomized;
        public bool IsMasterSwordInPedestal() => match.settings.gameModeSettings.masterSwordMode == Shared.MasterSwordMode.Default;
        public bool IsGladiator() => map.mapModel.gameMode == Shared.GameModeType.Gladiator;
        public bool IsMoonPearlMode() => match.settings.gameModeSettings.moonPearlMode;
        public bool AreEnemiesOnMinimap() => IsMoonPearlMode() && gameMode.GetCharactersLeft() <= PlaytestFlags.MoonPearlEnemiesOnMinimapPlayersLeft;
        public Shared.BotDifficulty GetBotDifficultySetting() => Debug.main?.forceBotDifficulty ?? match.settings.botDifficulty;
        // Null outside of training
        public readonly TrainingMode? training;
        public readonly TrainingHotkeys trainingHotkeys;
        // Characters start the match already landed instead of on the battle bus screen
        public bool SkipsBattleBus() => Debug.main?.skipBattleBus == true || IsGladiator();

        public EntranceSystem entranceSystem;
        public NavMesh navMesh;

        public TextureManager textureManager;
        public MinimapSpriteData minimapSpriteData = null!;
        public MinimapSpriteData minimapSmallSpriteData = null!;

        public Dictionary<int, TileData> tileDatas;
        public Dictionary<string, TileClump> tileClumps;
        readonly System.Text.StringBuilder stateHashSb = new();
        readonly System.Security.Cryptography.IncrementalHash stateHashMd5 = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.MD5);
        public Dictionary<string, Texture> textures = new();
        public Dictionary<int, TileAnimation> tileAnimations = new();

        public void RenderMinimap(Drawer drawer)
        {
            minimapSpriteData.Render(drawer, Game.ClassicOffsetX, 0);
        }

        // An arena that fits on one screen is always fully in view, so a map of it would only repeat the screen
        public bool HasInGameMap()
        {
            return mainSection.pixelWidth > Game.ClassicScreenW || mainSection.pixelHeight > Game.ScreenH;
        }

        public bool IsOfflineOrBotInputOwner() => match is OfflineMatch || (match is OnlineMatch om && om.isBotInputOwner);

        public World(WorldHost worldHost)
        {
            this.worldHost = worldHost;
            isDarkWorld = map.name == "darkworld";
            training = match.settings.isTraining ? new TrainingMode(this) : null;
            trainingHotkeys = new TrainingHotkeys(this);
            mapMarkers = new MapMarkers(this);

            textureManager = new();
            BotPathfindingThreads pathfindingThreads = Options.main.botPathfindingThreads;
            botWorkScheduler = IsOfflineOrBotInputOwner() && pathfindingThreads != BotPathfindingThreads.Single && Debug.main?.singleThreadedPathfinding != true
                ? new ThreadedBotWorkScheduler(ThreadedBotWorkScheduler.GetWorkerCount(pathfindingThreads))
                : new ImmediateBotWorkScheduler(this);
            botPrioritizer = new(this);
            botUpdater = new(this);
            botGovernor = new(this);
            masterSwordTracker = new(this);
            moonPearlTracker = new(this);
            triforceTracker = new(this);
            compassTracker = new(this);
            legendaryDropChase = new(this);
            // Default on a map without a pedestal would leave no master sword at all. Menus already prevent it, but settings can come from
            // anywhere (presets, replays, hand-edited files). Deterministic, since every client has the same map
            if (!Assets.HasMasterSwordPedestal(map.name) && IsMasterSwordInPedestal()) match.settings.gameModeSettings.masterSwordMode = Shared.MasterSwordMode.Randomized;
            // Before sections, since they roll their shop wares on creation
            itemRarityChart = ItemRarityChart.CreateForMatch(match.settings.gameModeSettings);
            shopWares = ShopWares.main.CreateForMatch(itemRarityChart);
            pickupRarityChart = PickupRarityChart.CreateForMatch(match.settings.gameModeSettings);
            // After the settings fixes above, since tips are picked by the settings
            tips = new Tips(this, match.netcodeSafeRng, map.mapModel.tips);

            Assets.LoadMapAssets(map);
            monoSkinName = match.GetMonoSkinName();
            Assets.LoadMatchSkins(match.players.Select(player => player.skin));

            // Map files can be encoded exports, so they're read through ExportedFile
            LoadMinimaps();

            tileDatas = ExportedFile.DeserializeJson<Dictionary<int, TileData>>(map.tilesetFilePath);

            // Loaded even with tile animations disabled, since the option can be turned on mid-match (TileLayerRenderer checks it)
            List<TileAnimationModel> tileAnimationModels = ExportedFile.DeserializeJson<List<TileAnimationModel>>(map.tileAnimationFilePath);

            foreach (TileData tile in tileDatas.Values)
            {
                tile.InitRuntimeFields();

                if (tileAnimations.TryGetValue(tile.id, out TileAnimation? animation))
                {
                    tile.tileAnimation = animation;
                    continue;
                }

                TileAnimationModel? model = tileAnimationModels.FirstOrDefault(m => m.tileIds.Contains(tile.id));
                if (model == null) continue;

                tile.tileAnimation = new(tile.id, tileDatas, model);
                tileAnimations[tile.id] = tile.tileAnimation;
            }

            List<TileClump> tileClumpsList = ExportedFile.DeserializeJson<List<TileClump>>(map.tileClumpFilePath);
            tileClumps = new Dictionary<string, TileClump>();
            foreach (TileClump tileClump in tileClumpsList)
            {
                tileClumps.Add(tileClump.name, tileClump);
                tileClump.Init(tileDatas);
            }
            foreach (TileClump tileClump in tileClumpsList)
            {
                tileClump.InitWalkableOnceOpened(tileClumps, tileDatas);
            }
            PathfindingDataInitializer.InitTileClumpTypesForNav(tileDatas, tileClumpsList);

            // Loaded before sections since their layer renderers need tile textures
            LoadTilesetTextures();

            // Sorted since file system enumeration order differs across OSes, and section order drives update order and world-creation RNG draws
            var mapSectionFilePaths = ExportedFile.GetFiles(map.mapSectionFolderPath, true, "json");
            // Names include the subfolder (e.g. "cave/cave4") to match the editor, which nav mesh and zone data reference
            string GetSectionName(FilePath path) => path.GetRelativeFilePath(map.mapSectionFolderPath).fullPathNoExt;
            mapSectionFilePaths.Sort((a, b) => string.CompareOrdinal(GetSectionName(a), GetSectionName(b)));

            // Populate map sections
            var mapSections = new List<MapSectionModel>();
            foreach (FilePath mapSectionFilePath in mapSectionFilePaths)
            {
                MapSectionModel mapSection = ExportedFile.DeserializeJson<MapSectionModel>(mapSectionFilePath);
                mapSection = (mapSection with
                {
                    name = GetSectionName(mapSectionFilePath)
                }).Normalized();
                mapSections.Add(mapSection);
                var worldSection = new WorldSection(this, mapSection);
                sections.Add(worldSection);
                if (worldSection.name == "main")
                {
                    mainSection = worldSection;
                }
                masterSwordPedestal = masterSwordPedestal ?? worldSection.actors.FirstOrDefault(a => a is MasterSwordPedestal) as MasterSwordPedestal;
            }

            if (mainSection == null)
            {
                throw new Exception($"Map {map.name} has no map section called \"main\". There must be one that represents the main outdoor section you drop into from the \"battle bus\".");
            }

            foreach (WorldSection section in sections)
            {
                sectionsByBaseTileGrid[section.baseLayer.tileGrid] = section;
            }

            navMesh = NavMesh.FromWorkspace(map, sections);
            foreach (WorldSection section in sections)
            {
                section.InitNavMeshNodeCache(navMesh.nodes.Where(node => node.mapSection == section));
            }
            InitMasterSwordEndNodeCache();
            InitFairyNodeActors();
            InitPlacedFieldItems();
            botBeds = BotBed.FindAll(this);

            entranceSystem = new(mapSections);

            // Populate indoor coordinate mappings to main for each non-main section
            foreach (WorldSection mapSection in sections)
            {
                // If the map section is a child of main section, automatically create an indoor mapping for it
                if (mapSection.mainSectionChildPos != null)
                {
                    mapSection.indoorMappingToMain = new GridRect(
                        mapSection.mainSectionChildPos.Value.i,
                        mapSection.mainSectionChildPos.Value.j,
                        mapSection.mainSectionChildPos.Value.i + mapSection.gridHeight - 1,
                        mapSection.mainSectionChildPos.Value.j + mapSection.gridWidth - 1
                    );
                }
            }

            // A rect outside main needs its own section mapped first, so repeat until nothing more resolves
            List<Entrance> unappliedEntrances = entranceSystem.entrances.Where(e => e.indoorMappingRect != null).ToList();
            while (unappliedEntrances.RemoveAll(TryApplyIndoorMapping) > 0) { }

            maxMasterSwordRushers = GetMasterSwordBNEligibility.RollMaxRushers(match);

            foreach (SyncedPlayerData player in match.players)
            {
                if (player.IsSpectator()) continue;

                WorldSection quickStartSection = Debug.main?.skipBattleBus == true && Debug.main.quickStartSection.IsSet()
                    ? sections.First(section => section.name == Debug.main.quickStartSection)
                    : mainSection;

                Character character = new Character(quickStartSection, player.id);
                characters.Add(character);
                if (player.id == match.mainPlayerId)
                {
                    mainCharacter = character;
                    ChangeSpecChar(character);
                }

                if (Debug.main?.skipBattleBus == true)
                {
                    character.battleBusData.dropped = true;
                    int offX = player.id * 1;
                    int offY = 0;
                    character.pos = Debug.main.quickStartPos.ToFdPoint().AddXY(offX, offY);
                    character.battleBusData.dropSection = quickStartSection;
                    character.battleBusData.dropPos = character.pos;
                    character.ChangeState(new IdleState(character));
                }

                // First, so rupees and arrows from spawn items add on top
                training?.OnCharacterCreated(character);
                GiveSpawnItems(character);
                Debug.main?.ApplyDebugBotSpawn(character, characters.Count - 1);
                if (character.inventory.HasTriforce())
                {
                    if (match.settings.gameModeSettings.limitOneTriforce) itemRarityChart.RemoveFromRolls(ItemType.triforce);
                    // For debug items, which are placed directly instead of being added like spawn items
                    character.inventory.GrantTriforceBoosts(instant: true);
                }
                if (IsMoonPearlMode()) GiveMoonPearlModePearl(character);
            }

            BotDifficulties.AssignStartDifficulties(characters, GetBotDifficultySetting());

            if (IsGladiator() && Debug.main?.skipBattleBus != true)
            {
                SpawnAtSpawnPoints();
            }

            if (match.mainPlayer.IsSpectator())
            {
                startedSpecAfterDeath = true;
                for (int i = 0; i < characters.Count; i++)
                {
                    Character character = characters[i];
                    if (!character.player.disconnected)
                    {
                        ChangeSpecChar(character);
                        break;
                    }
                }
            }

            AssertCharactersMatchPlayers();
            InitSquadLeads();
            // After the squad leads, since followers aren't picked
            GetMasterSwordBNEligibility.PickStartRushers(this);

            if (specCharacter == null) throw new Exception("specCharacter was null");

            if (!IsGladiator()) DigSpotPlacer.PlaceSpots(this);
            TreePlacer.PlaceTrees(this);
            storm = new Storm(this);
            if (IsMoonPearlMode()) moonPearlSpawner = new MoonPearlSpawner(this);
            else if (!IsGladiator()) crystalDropSpawner = new CrystalDropSpawner(this);
            if (IsGladiator())
            {
                // There's no drop, so training's storm closes in on where the main character spawns
                if (training != null && mainCharacter != null) storm.CenterScheduleOn(mainCharacter.section.GetMainSectionPos(mainCharacter.pos));
                storm.EndBattleBusPhase();
                if (training == null) countdownFrames = CountdownTexts.Length * 60;
            }
            else if (training != null && SkipsBattleBus() && mainCharacter != null)
            {
                // Nobody lands when the bus is skipped, so do what landing would have: close in on the main character and end the bus phase
                storm.CenterScheduleOn(mainCharacter.section.GetMainSectionPos(mainCharacter.pos));
                storm.EndTrainingBattleBusPhase();
            }
            if (!IsGladiator()) battleBusScreen = new BattleBusScreen(this, storm);
            // Gladiator maps can skip drop tiles, leaving the bird nowhere to land
            if (!IsGladiator() || HasDropTiles()) fluteScreen = new FluteScreen(this, storm);
            if (HasInGameMap()) fullscreenMap = new FullscreenMap(this, storm);
            gameMode = new GameMode(this);
            damageResolver = new DamageResolver(this);

            camera = new Camera(specCharacter.pos.ToFloatPoint(), specCharacter.section, match.settings.gameModeSettings.allowCustomAspect);
            hud = new HUD(specCharacter, storm);

            if (Debug.main != null && specCharacter != null)
            {
                Debug.main.addDebugActors?.Invoke(mainSection, specCharacter.pos);
            }

            // This is repeated, but it exists to remove the constructor's unset NRT error
            if (specCharacter == null) throw new Exception("specCharacter was null");

            botWorkScheduler.Start();
        }

        void LoadMinimaps()
        {
            MinimapSpriteData minimap = ExportedFile.DeserializeJson<MinimapSpriteData>(map.minimapFilePath);
            minimap.Init(Assets.MapAssetPrefix + "minimap", map.minimapImageFilePath);
            minimap.sprite.alignment = Alignment.TopLeft;
            minimapSpriteData = minimap;

            MinimapSpriteData minimapSmall = ExportedFile.DeserializeJson<MinimapSpriteData>(map.minimapSmallFilePath);
            minimapSmall.Init(Assets.MapAssetPrefix + "minimap_small", map.minimapSmallImageFilePath);
            minimapSmall.sprite.alignment = Alignment.BotRight;
            Texture minimapSmallTexture = minimapSmall.sprite!.texture!;
            if (MathF.Round(minimapSmallTexture.Size.X * minimapSmall.overrideScaleX) != 75 || MathF.Round(minimapSmallTexture.Size.Y * minimapSmall.overrideScaleY) != 75)
            {
                throw new Exception($"Minimap small image must be 75x75 pixels after overrideScale.");
            }
            minimapSmallSpriteData = minimapSmall;
        }

        // Uses the map's spawn config for the team setup. Setups without one (i.e. a lone player) use the spawn points in map order,
        // shared if there are more players than points
        void SpawnAtSpawnPoints()
        {
            List<SpawnPoint> spawnPoints = mainSection.spawnPoints;
            if (spawnPoints.Count == 0)
            {
                throw new Exception($"Gladiator map {map.name} has no {InstanceType.SpawnPoint} instances in its main section.");
            }

            // Smallest teams first to match the spawn config key order
            List<List<Character>> teams = characters
                .GroupBy(character => match.settings.isTeams ? character.alliance : character.player.id)
                .OrderBy(team => team.Count()).ThenBy(team => team.Key)
                .Select(team => team.ToList())
                .ToList();

            List<SpawnPoint> positions = spawnPoints;
            string key = Shared.SpawnConfigs.GetKey(teams.Select(team => team.Count));
            if (map.mapModel.spawnConfigs != null && map.mapModel.spawnConfigs.TryGetValue(key, out string? value))
            {
                positions = Shared.SpawnConfigs.GetPositionNames(value)
                    .Select(name => spawnPoints.FirstOrDefault(spawnPoint => spawnPoint.name == name)
                        ?? throw new Exception($"Gladiator map {map.name} spawn config \"{key}\" uses unknown spawn point \"{name}\"."))
                    .ToList();
            }

            int index = 0;
            foreach (List<Character> team in teams)
            {
                foreach (Character character in team)
                {
                    SpawnAtSpawnPoint(character, positions[index % positions.Count]);
                    index++;
                }
            }
        }

        void SpawnAtSpawnPoint(Character character, SpawnPoint spawnPoint)
        {
            character.pos = spawnPoint.pos;
            character.battleBusData.dropped = true;
            character.battleBusData.dropSection = mainSection;
            character.battleBusData.dropPos = character.pos;
            character.directionComponent.Change(spawnPoint.direction);
            character.ChangeState(new IdleState(character));
        }

        // Fixed spawn items for everyone, a random curated preset under the rarity limit for each player in randomized mode, or in player choice mode each player's
        // own picks, with a trimmed preset for bots. Slots past the max choice items (in player choice mode) or the inventory are skipped, as are
        // slots debug items already filled. Quantity items
        // get their start quantity, and immediate ones are granted right away, leaving their slot empty. A respawn gives the same ones again,
        // except master swords and the triforce, since the dropped ones are still out there
        void GiveSpawnItems(Character character, bool isRespawn = false)
        {
            Shared.GameModeSettings settings = match.settings.gameModeSettings;
            bool isFixed = settings.spawnItemMode == Shared.SpawnItemMode.Fixed;
            bool isRandomized = settings.spawnItemMode == Shared.SpawnItemMode.Randomized;
            List<Shared.SpawnItem> spawnItems = isRespawn ? character.givenSpawnItems
                : isFixed ? settings.spawnItems
                : isRandomized ? GetRandomPresetSpawnItems(settings)
                : character.player.isBot ? GetBotSpawnItems(settings)
                : character.player.spawnItems;
            character.givenSpawnItems = spawnItems;
            int maxSlots = isFixed || isRandomized ? Shared.GameModeSettings.MaxSpawnItems : settings.maxChoiceItems;

            Inventory inventory = character.inventory;
            bool canHaveTriforce = !settings.limitOneTriforce || character.player.id == GetSpawnTriforcePlayerId(settings);
            foreach (Shared.SpawnItem spawnItem in spawnItems)
            {
                if (spawnItem.itemType == ItemType.triforce && !canHaveTriforce) continue;
                if (spawnItem.slot >= maxSlots || spawnItem.slot >= Inventory.ActiveSlotCount || inventory.items[spawnItem.slot] != null) continue;
                if (isRespawn && (ItemRarityChart.IsMasterSword(spawnItem.itemType) || spawnItem.itemType == ItemType.triforce)) continue;
                var inventoryItem = new InventoryItem(spawnItem.itemType);
                if (inventoryItem.item.immediate)
                {
                    inventory.ApplyImmediateItem(inventoryItem, instant: true);
                    continue;
                }
                inventoryItem.bundledArrows = inventoryItem.item.chestArrows;
                inventory.AddItem(inventoryItem, spawnItem.slot, instant: true);
            }
        }

        // Of the players who would start with a triforce, the lowest numbered one on the first team. Null if none would
        byte? GetSpawnTriforcePlayerId(Shared.GameModeSettings settings)
        {
            bool isFixed = settings.spawnItemMode == Shared.SpawnItemMode.Fixed;
            if (!isFixed && settings.spawnItemMode != Shared.SpawnItemMode.PlayerChoice) return null;
            return match.players
                .Where(player => !player.IsSpectator() && (isFixed ? settings.spawnItems : player.spawnItems).Any(spawnItem => spawnItem.itemType == ItemType.triforce))
                .OrderBy(player => player.alliance).ThenBy(player => player.id)
                .FirstOrDefault()?.id;
        }

        // Back to how the character started the match, at full health and magic. The inventory was already emptied by the death
        public void GiveRespawnLoadout(Character character)
        {
            character.inventory.ResetForRespawn();
            training?.OnCharacterCreated(character);
            GiveSpawnItems(character, isRespawn: true);
            if (IsMoonPearlMode()) GiveMoonPearlModePearl(character);
            character.health.Empty();
            character.health.AddImmediate(character.health.maxValue);
            character.magic.Empty();
            character.magic.AddImmediate(character.magic.maxValue);
        }

        public bool IsRespawnIfBotsRemainOn() => match.settings.gameModeSettings.respawnIfBotsRemain;

        public bool AnyBotsCompeting(bool includeDiedThisFrame = false)
        {
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                if (!character.player.isBot) continue;
                if (character.IsCompeting()) return true;
                if (includeDiedThisFrame && character.charState is DieState dieState && dieState.enterFrame == frameNum) return true;
            }
            return false;
        }

        const string AllBotsDefeatedText = "All bots have been defeated.";

        public void OnCharacterDied(Character character)
        {
            if (IsRespawnIfBotsRemainOn() && character.player.isBot && !AnyBotsCompeting())
            {
                hud.AddEventEntry(AllBotsDefeatedText);
                // Like a blue potion for everyone left, plus their moon pearl in moon pearl mode. Ones mid respawn get it all when they respawn
                for (int i = 0; i < characters.Count; i++)
                {
                    Character other = characters[i];
                    if (other.IsDying()) continue;
                    other.health.FillMax();
                    other.magic.FillMax();
                    if (IsMoonPearlMode()) other.inventory.RefillMoonPearl(GetStartMoonPearlSeconds());
                }
            }
        }

        const int BotSpawnItemSeedSalt = 0x1735;
        NetcodeSafeRng? botSpawnItemRng;
        List<Item>? botSpawnItemChoices;

        // A random preset, as in randomized mode, keeping only what a player could pick. Master swords are left out, since there's only meant
        // to be one, and so is the triforce. A left out item becomes the best lower tier of its line a bot can have (i.e. the fighter's sword
        // for the master sword). Past the max choice items, the lowest priority ones are dropped
        List<Shared.SpawnItem> GetBotSpawnItems(Shared.GameModeSettings settings)
        {
            botSpawnItemChoices ??= Items.GetPlayerChoiceItems(settings).Where(item => !ItemRarityChart.IsMasterSword(item.itemType) && item.itemType != ItemType.triforce).ToList();
            botSpawnItemRng ??= new NetcodeSafeRng(match.settings.rngSeed ^ BotSpawnItemSeedSalt);

            List<ItemType> items = [];
            foreach (ItemType presetItem in PickRandomPreset(settings, botSpawnItemRng))
            {
                if (GetAllowedBotSpawnItem(presetItem) is ItemType itemType) items.Add(itemType);
            }
            int? bowValue = items.Where(itemType => BotItemInfos.Get(itemType).line == BotItemLine.Bow).Select(itemType => (int?)BotItemInfos.Get(itemType).value).Max();
            return items.OrderByDescending(itemType => GetBotSpawnItemPriority(itemType, bowValue))
                .Take(settings.maxChoiceItems)
                .Select((itemType, slot) => new Shared.SpawnItem { slot = slot, itemType = itemType })
                .ToList();
        }

        ItemType? GetAllowedBotSpawnItem(ItemType itemType)
        {
            if (botSpawnItemChoices!.Any(item => item.itemType == itemType)) return itemType;
            BotItemInfo info = BotItemInfos.Get(itemType);
            return botSpawnItemChoices!.Where(item => info.Supersedes(BotItemInfos.Get(item.itemType))).MaxBy(item => BotItemInfos.Get(item.itemType).tier)?.itemType;
        }

        // A melee weapon first, then by base value. Arrows tie with the bow, so a preset's arrows (listed right after its bow) stay with it
        static int GetBotSpawnItemPriority(ItemType itemType, int? bowValue)
        {
            BotItemInfo info = BotItemInfos.Get(itemType);
            if (info.isReservedMelee) return 1000 + info.value;
            if (bowValue != null && itemType is ItemType.arrows10 or ItemType.arrows30) return bowValue.Value;
            return info.value;
        }

        const int RandomPresetSeedSalt = 0x5e7;
        NetcodeSafeRng? randomPresetRng;

        List<Shared.SpawnItem> GetRandomPresetSpawnItems(Shared.GameModeSettings settings)
        {
            randomPresetRng ??= new NetcodeSafeRng(match.settings.rngSeed ^ RandomPresetSeedSalt);
            ItemType[] preset = PickRandomPreset(settings, randomPresetRng);
            bool noMasterSwords = settings.masterSwordMode == Shared.MasterSwordMode.Disabled;
            return preset.Select(itemType => noMasterSwords && ItemRarityChart.IsMasterSword(itemType) ? ItemType.sword1 : itemType)
                .Select((itemType, slot) => new Shared.SpawnItem { slot = slot, itemType = itemType }).ToList();
        }

        // Takes its own rng off the match seed, so it doesn't shift gameplay rolls. Skips presets with more heart containers than the max hearts
        // leave room for, unless every preset has too many
        static ItemType[] PickRandomPreset(Shared.GameModeSettings settings, NetcodeSafeRng rng)
        {
            List<ItemType[]> presets = RandomSpawnItemPresets.GetPresets(settings.rarityLimit);
            int roomForHeartContainers = settings.GetClampedMaxHearts() - settings.GetClampedStartHearts();
            List<ItemType[]> fittingPresets = presets.Where(preset => preset.Count(itemType => itemType == ItemType.heartContainer) <= roomForHeartContainers).ToList();
            if (fittingPresets.Count > 0) presets = fittingPresets;
            return presets[rng.RandomRange(0, presets.Count - 1)];
        }

        // Main section grid coords to the child section drawn there, if any, else the main section
        public WorldSection GetMainOrChildSectionAt(int i, int j)
        {
            for (int sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
            {
                WorldSection section = sections[sectionIndex];
                if (section.mainSectionChildPos == null)
                {
                    continue;
                }

                GridCoords sectionGridCoordsTopLeft = section.mainSectionChildPos.Value;
                int sectionI = i - sectionGridCoordsTopLeft.i;
                int sectionJ = j - sectionGridCoordsTopLeft.j;
                if (sectionI < 0 || sectionI >= section.gridHeight || sectionJ < 0 || sectionJ >= section.gridWidth)
                {
                    continue;
                }

                if (section.baseTileGrid[sectionI, sectionJ].id != 0)
                {
                    return section;
                }
            }

            return mainSection;
        }

        bool HasDropTiles()
        {
            return sections.Any(s => (s == mainSection || s.mainSectionChildPos != null) &&
                (s.dropData.dropTileCoordHashes.Count > 0 || s.dropData.fluteDropTileCoordHashes.Count > 0));
        }

        // Where a drop (battle bus, flute bird, moon pearl) at main section grid coords lands, and whether it can. Uses the drop tiles of
        // whichever section is drawn there, so a main section drop tile under a child section (i.e. Death Mountain's walls) doesn't count
        public bool TryGetDropSectionAt(int i, int j, bool allowFluteOnly, out WorldSection section, out int sectionI, out int sectionJ)
        {
            section = GetMainOrChildSectionAt(i, j);
            sectionI = i;
            sectionJ = j;
            if (section.mainSectionChildPos is GridCoords childPos)
            {
                sectionI -= childPos.i;
                sectionJ -= childPos.j;
            }

            if (section == mainSection && mainSection.dropData.IsDropTile(Shared.GridCoords.GetHashCode(i, j), allowFluteOnly)) return true;
            if (section != mainSection && section.dropData.IsDropTile(Shared.GridCoords.GetHashCode(sectionI, sectionJ), allowFluteOnly)) return true;

            section = mainSection;
            sectionI = i;
            sectionJ = j;
            return false;
        }

        int GetStartMoonPearlSeconds()
        {
            return training != null ? TrainingMode.MoonPearlSeconds : Debug.main?.moonPearlStartSeconds ?? match.settings.gameModeSettings.GetStartPearlSeconds();
        }

        // Always the last slot, replacing any spawn item there except a triforce, which moves to another slot, replacing the next spawn
        // item if they're all full. Spawn item pearls elsewhere are removed, since only one is allowed
        void GiveMoonPearlModePearl(Character character)
        {
            Inventory inventory = character.inventory;
            for (int slot = inventory.GetFirstItemSlot(ItemType.moonPearl); slot != -1; slot = inventory.GetFirstItemSlot(ItemType.moonPearl))
            {
                inventory.items[slot] = null;
            }

            int pearlSlot = Inventory.ActiveSlotCount - 1;
            InventoryItem? replacedItem = inventory.items[pearlSlot];
            inventory.items[pearlSlot] = new InventoryItem(ItemType.moonPearl, GetStartMoonPearlSeconds());
            if (replacedItem?.itemType == ItemType.triforce)
            {
                int triforceSlot = inventory.ClaimCollectSlot(ItemType.triforce);
                inventory.items[triforceSlot != -1 ? triforceSlot : pearlSlot - 1] = replacedItem;
            }
        }

        // Characters must be exactly the non-spectator players, in player order. Replays rely on this to recreate the recorded match's characters, or they desync
        void AssertCharactersMatchPlayers()
        {
            int characterIndex = 0;
            for (int i = 0; i < match.players.Count; i++)
            {
                SyncedPlayerData player = match.players[i];
                if (player.IsSpectator()) continue;

                if (characterIndex >= characters.Count || characters[characterIndex].playerId != player.id)
                {
                    throw new Exception("World characters don't match the match's non-spectator players.");
                }
                characterIndex++;
            }

            if (characterIndex != characters.Count)
            {
                throw new Exception("World characters don't match the match's non-spectator players.");
            }
        }

        // Queued by a menu (i.e. the inventory menu) and sent as the main character's next synced input, with its argument (see SyncedInputReader)
        public string? mainCharControlToPressNextFrame;
        public int mainCharControlArgNextFrame;
        Dictionary<int, SyncedInputReader> playerInputsNac = new();
        public Dictionary<int, SyncedInputReader> GetPlayerInputs()
        {
            playerInputsNac.Clear();
            foreach (Character character in characters)
            {
                string? overrideControlToPress = null;
                int overrideArg = 0;
                IInputReader? inputSource = character.GetLocalInputSource();
                // The player's own presses come before a takeover bot's, so they're never lost to it
                if (character.IsMainChar() && mainCharControlToPressNextFrame != null)
                {
                    overrideControlToPress = mainCharControlToPressNextFrame;
                    overrideArg = mainCharControlArgNextFrame;
                    mainCharControlToPressNextFrame = null;
                    mainCharControlArgNextFrame = 0;
                    // The menu that queued this may have closed this same frame, so the select key would otherwise leak into gameplay (i.e. an attack that preempts an emote)
                    inputSource = null;
                }
                else if (character.IsMainChar() && Game.input.IsPressed(Control.BotTakeover))
                {
                    overrideControlToPress = Control.BotTakeover;
                }
                else if (inputSource is BotInputs { argControl: string botArgControl } botInputs)
                {
                    overrideControlToPress = botArgControl;
                    overrideArg = botInputs.arg;
                }
                playerInputsNac[character.playerId] = new SyncedInputReader(inputSource, overrideControlToPress, overrideArg);
            }
            // Dropped if there was no main character to send it, i.e. they died with it queued. Left queued, it would keep an offline
            // world stepping with a menu open (see WorldHost.IsMenuPaused)
            mainCharControlToPressNextFrame = null;
            mainCharControlArgNextFrame = 0;

            // Spectators have no character, but online their input stream still has to be sent (i.e. it can carry the bot inputs if they're the host)
            if (mainCharacter == null)
            {
                playerInputsNac[match.mainPlayerId] = new SyncedInputReader(new FrameInput(0));
            }
            return playerInputsNac;
        }

        bool TryApplyIndoorMapping(Entrance entrance)
        {
            WorldSection entranceSection = sections.First(s => s.name == entrance.sectionName);
            bool isInMain = entranceSection.name == "main";
            if (!isInMain && entranceSection.indoorMappingToMain == null) return false;

            WorldSection mappedSection = sections.First(s => s.name == entrance.linkedEntrance!.sectionName);
            if (mappedSection.indoorMappingToMain != null)
            {
                throw new Exception("Map section " + mappedSection.name + " has more than one indoor mapping.");
            }

            GridRect gridRect = entrance.indoorMappingRect!.Value;
            mappedSection.indoorMappingToMain = isInMain ? gridRect : entranceSection.MapGridRectToMain(gridRect);
            return true;
        }

        void LoadTilesetTextures()
        {
            Dictionary<string, (byte[] pixels, uint width)> imagePixels = [];
            List<FilePath> tilesetImages = ExportedFile.GetFiles(map.tilesetFolderPath, true, "png");
            foreach (FilePath path in tilesetImages)
            {
                using SFML.Graphics.Image image = new SFML.Graphics.Image(ExportedFile.ReadAllBytes(path));
                textures.Add(path.fileNameNoExt, new Texture(image));
                imagePixels.Add(path.fileNameNoExt, (image.Pixels, image.Size.X));
            }

            foreach (TileData tile in tileDatas.Values)
            {
                string textureName = tile.imageFileName.Split('.')[0];
                tile.texture = textures[textureName];
                (byte[] pixels, uint width) = imagePixels[textureName];
                tile.opaqueMask = GetOpaqueMask(pixels, width, tile.imageTopLeftPos);
                tile.isTransparent = tile.opaqueMask == 0;
            }
        }

        public void DisposeTilesetTextures()
        {
            foreach (Texture texture in textures.Values)
            {
                texture.Dispose();
            }
            textures.Clear();
        }

        static ulong GetOpaqueMask(byte[] rgbaPixels, uint imageWidth, IntPoint topLeft)
        {
            ulong mask = 0;
            for (int y = 0; y < 8; y++)
            {
                for (int x = 0; x < 8; x++)
                {
                    if (rgbaPixels[((topLeft.y + y) * imageWidth + topLeft.x + x) * 4 + 3] != 0)
                    {
                        mask |= 1UL << (y * 8 + x);
                    }
                }
            }
            return mask;
        }

        // Per player rather than per character so spectator disconnects are announced too
        readonly HashSet<byte> announcedDisconnectPlayerIds = new();
        void AnnounceDisconnects()
        {
            for (int i = 0; i < match.players.Count; i++)
            {
                SyncedPlayerData player = match.players[i];
                if (player.disconnected && announcedDisconnectPlayerIds.Add(player.id))
                {
                    hud.AddEventEntry(MatchDisconnectMessages.GetKillFeedText(player), isExternal: true);
                }
            }
        }

        public void Update(int frameNum, Dictionary<int, SyncedInputReader> playerIdToInputsThisFrame)
        {
            this.frameNum = frameNum;
            steppedThisTick = true;
            // Online, peers stop waiting on a character's inputs once NoMoreInputs is true and fill the missing frames blank, so every client
            // must ignore them from then on, even the frames it did receive
            bool isCountdown = countdownFrames > 60;
            Helpers.DecClampZero(ref countdownFrames);
            foreach (Character character in characters)
            {
                character.input = !character.NoMoreInputs() && playerIdToInputsThisFrame.TryGetValue(character.playerId, out SyncedInputReader input)
                    ? (isCountdown ? input.WithOnlyItemSelect() : input)
                    : new SyncedInputReader(new FrameInput(0));
                if (character.input.IsPressed(Control.BotTakeover))
                {
                    character.ToggleBotTakeover();
                }
            }

            AnnounceDisconnects();

            // Only worth recording for online matches - this is purely for desync investigation
            // (dumping enacted vs synced inputs), which doesn't apply to offline/replay matches,
            // but the per-frame recording cost (formatting every character's FrameInput to a
            // string) was being paid unconditionally regardless of match type.
            if (Debug.main != null && match is OnlineMatch)
            {
                Debug.main.RecordEnactedInputs(frameNum, playerIdToInputsThisFrame, characters);
            }

            botWorkScheduler.Update();
            botPrioritizer.Update();

            // Visual only, but ticked per step rather than per render so tile animation speed doesn't depend on frame rate
            foreach (TileAnimation tileAnimation in tileAnimations.Values)
            {
                tileAnimation.Update();
            }

            foreach (WorldSection section in sections)
            {
                section.Update();
            }
            damageResolver.Resolve();
            if (!gameMode.IsOver() && !isCountdown) moonPearlSpawner?.Update();
            if (!gameMode.IsOver() && !isCountdown) crystalDropSpawner?.Update();
            moonPearlTracker.Update();
            triforceTracker.Update();
            compassTracker.Update();
            UpdateSquadLeads();

            soundManager.Update(camera);
            MusicManager.main.duckAmount = soundManager.GetMusicDuckAmount(camera);

            hud.UpdateAlertTimers();
            UpdateViewerState();

            if (Debug.main?.freezeStorm != true && training?.stormSpeed != TrainingStormSpeed.Paused && !gameMode.IsOver() && !isCountdown) storm.Update();
            battleBusScreen?.Update();
            fluteScreen?.Update();
            gameMode.Update();

            // Last, see BotUpdater
            botUpdater.Update();
            botGovernor.Update();

            if (Debug.main != null)
            {
                Debug.main.frameAdvance = false;
            }
        }

        // Characters are frozen while it counts down 3, 2, 1 a second each, then BATTLE! shows for a second as they're released
        static readonly string[] CountdownTexts = ["BATTLE!", "1", "2", "3"];
        int countdownFrames;

        public string? GetCountdownText() => countdownFrames > 0 ? CountdownTexts[(countdownFrames - 1) / 60] : null;

        public void UpdateViewerState()
        {
            UpdateCamera();
            hud.Update();
        }

        // Once no teammate is left to feed info to, the view doesn't matter for fairness, so the viewer picks the zoom
        public bool CanChangeZoom() => Game.CanZoomOut() && IsSpectatingWide();

        bool IsSpectatingWide() => Options.main.spectateWideView && (match is ReplayMatch || (mainCharacter?.IsAlive() != true && CanUseFreeLook()));

        void UpdateViewerZoomInput()
        {
            if (Menu.current != null || chatInput.active || voiceCommandMenu.active || freeLookEnabled || !CanChangeZoom()) return;

            float[] zooms = Shared.GameModeSettings.CameraZooms;
            int index = Shared.GameModeSettings.GetCameraZoomIndex(viewerZoom ?? GetMatchZoom());
            if (Game.input.IsPressed(Control.Up)) index--;
            else if (Game.input.IsPressed(Control.Down)) index++;
            viewerZoom = zooms[Math.Clamp(index, 0, zooms.Length - 1)];
        }

        float GetMatchZoom() => Shared.GameModeSettings.SnapCameraZoom(match.settings.gameModeSettings.cameraZoom);

        void UpdateCameraSize()
        {
            if (!Game.CanZoomOut()) camera.zoom = 1;
            else camera.zoom = CanChangeZoom() ? viewerZoom ?? GetMatchZoom() : GetMatchZoom();
            // At 1x the view keeps the match's aspect, so a match without widescreen doesn't widen
            camera.spectateWidescreen = IsSpectatingWide() && camera.zoom != 1;
        }

        public void UpdateCamera()
        {
            UpdateCameraSize();
            camera.enabled = freeLookEnabled || specCharacter.battleBusData.dropped;
            Point camTargetPos = freeLookEnabled ? freeLookPos : specCharacter.GetCamPos();
            WorldSection camSection = freeLookEnabled ? freeLookSection : specCharacter.section;
            camera.Update(camTargetPos, camSection, freeLookEnabled ? null : specCharacter);
            if (freeLookEnabled)
            {
                freeLookPos = camera.unshakenPos;
            }
        }

        bool CanToggleMinimap()
        {
            return HasInGameMap() && specCharacter.battleBusData.dropped && !specCharacter.fluteScreenData.isInFluteScreen;
        }

        public bool CanOpenFullscreenMap()
        {
            return CanToggleMinimap() && !freeLookEnabled && !gameMode.IsOver();
        }

        // Keep in step with which screen Render draws
        public bool IsBigMinimapScreenShown()
        {
            if (freeLookEnabled) return false;
            return (!specCharacter.battleBusData.dropped && battleBusScreen != null)
                || (specCharacter.fluteScreenData.isInFluteScreen && fluteScreen != null)
                || fullscreenMap?.isOpen == true;
        }

        public void Render()
        {
            // Free look keeps the spectated character, who can enter the flute screen meanwhile, so it always shows the world
            if (freeLookEnabled)
            {
                camera.Render();
            }
            else if (!specCharacter.battleBusData.dropped && battleBusScreen != null)
            {
                battleBusScreen.Render(Game.hudDrawer);
            }
            else if (specCharacter.fluteScreenData.isInFluteScreen && fluteScreen != null)
            {
                fluteScreen.Render(Game.hudDrawer);
            }
            else if (fullscreenMap?.isOpen == true)
            {
                fullscreenMap.Render(Game.hudDrawer);
            }
            else
            {
                camera.Render();
            }

            hud.Render(Game.hudDrawer);

            // Dims the match under the in-game menu, which draws on the menu drawer above this one
            if (Menu.current?.inGame == true)
            {
                Game.hudDrawer.DrawRect(0, 0, Game.ScreenW, Game.ScreenH, true, InGameMenuDimColor, 0);
            }
        }

        static readonly SFML.Graphics.Color InGameMenuDimColor = new(0, 0, 0, 128);
        bool menuWasOpenLastCheck;
        public readonly InGameMenuMemory menuMemory = new();
        public readonly ParticlePool particlePool = new();

        // Nothing in this method should be updating game state that impacts match outcome, or else desyncs could happen.
        public void UpdateNonSyncedInputs()
        {
            // If the in-game menu just closed this frame, the key that closed it (e.g. MenuBack) is still "pressed" and
            // would otherwise immediately trigger world controls below that share the same key (e.g. leaving the match)
            bool menuJustClosed = menuWasOpenLastCheck && Menu.current == null;
            menuWasOpenLastCheck = Menu.current != null;
            if (menuJustClosed)
            {
                return;
            }

            // Chat input takes over all world input while active - block everything else below until it closes.
            if (chatInput.active)
            {
                chatInput.Update(match);
                return;
            }

            if (voiceCommandMenu.active)
            {
                voiceCommandMenu.Update(this);
                return;
            }

            if (frameNum > 0 && Game.input.IsPressed(Control.Menu))
            {
                if (fullscreenMap?.isOpen == true && Menu.current == null)
                {
                    fullscreenMap.Close();
                }
                else if (Menu.current == null)
                {
                    // The match over menus differ, so it starts fresh then
                    Menu.ChangeMenu(gameMode.IsOver() ? new InGameMainMenu(this) : menuMemory.Restore(this));
                }
                else if (!Menu.current.blocksMenuClose && !Menu.changedThisUpdate)
                {
                    menuMemory.Remember(Menu.current);
                    Menu.ChangeMenu(null);
                }
            }

            if (Menu.current == null)
            {
                if (Game.input.IsPressed(Control.ChatTeam) && match.CanOpenChat(teammatesOnly: true))
                {
                    chatInput.Activate(teammatesOnly: true);
                }
                else if (Game.input.IsPressed(Control.ChatAll) && match.CanOpenChat(teammatesOnly: false))
                {
                    chatInput.Activate(teammatesOnly: false);
                }
                else if (fullscreenMap?.isOpen != true)
                {
                    voiceCommandMenu.UpdateOpen(this);
                }
            }

            // Changes the world directly, which only training (offline, never a replay) and debug world hotkeys allow
            if (Menu.current == null && !chatInput.active && !voiceCommandMenu.active)
            {
                trainingHotkeys.Update();
            }

            // The live match over screen's controls share free look's keys, but replays keep spectating controls to the end
            if (freeLookEnabled && gameMode.IsOver() && match is not ReplayMatch)
            {
                ExitFreeLook();
            }

            bool canToggleMinimap = CanToggleMinimap();
            if (fullscreenMap != null)
            {
                fullscreenMap.UpdateInput(canToggleMinimap, canOpen: CanOpenFullscreenMap());
                // The full screen map takes over the controls it shares with spectating and menus below
                if (fullscreenMap.isOpen) return;
            }
            else if (Menu.current == null && canToggleMinimap && Game.input.IsPressed(Control.Map))
            {
                hud.ToggleMap();
            }

            UpdateViewerZoomInput();

            if (gameMode.IsOver() && match is not ReplayMatch)
            {
                if (ShouldShowEndOfMatchSaveReplayOption() && Menu.current == null && Game.input.IsPressed(Control.MenuSelectSecondary))
                {
                    ReplayMenuActions.OpenSaveReplayMenu(this, null);
                    return;
                }

                if (CanHostCreateNewMatch() && Menu.current == null && Game.input.IsPressed(Control.MenuSelectPrimary))
                {
                    Menu.ChangeMenu(GetCreateOnlineMatchMenu(new InGameMainMenu(this)));
                    return;
                }

                if (gameMode.ShowOverLeave() && Menu.current == null && Game.input.IsPressed(Control.MenuBack))
                {
                    match.Leave("", true);
                    return;
                }

                if (Menu.current == null && mainCharacter?.IsAlive() != true)
                {
                    if (Game.input.IsPressed(Control.Left)) SetNextSpecChar(-1);
                    else if (Game.input.IsPressed(Control.Right)) SetNextSpecChar(1);
                }
                return;
            }

            if (Menu.current == null)
            {
                if (mainCharacter?.IsAlive() != true)
                {
                    if (!startedSpecAfterDeath)
                    {
                        if (match is OfflineMatch && Game.input.IsPressed(Control.MenuBack))
                        {
                            match.Leave("", true);
                            return;
                        }
                        if (Game.input.IsPressed(Control.MenuSelectPrimary))
                        {
                            startedSpecAfterDeath = true;
                            SetFirstSpecCharAfterDeath();
                        }
                    }
                    else if (freeLookEnabled)
                    {
                        if (Game.input.IsPressed(Control.MenuSelectPrimary))
                        {
                            ExitFreeLook();
                        }
                        else
                        {
                            // Scaled with zoom so it pans as fast across the screen as at classic size
                            float speed = (Game.input.IsHeld(Control.MenuSelectSecondary) ? FreeLookPanSpeed * 4f : FreeLookPanSpeed) * camera.zoom;
                            float dx = 0;
                            float dy = 0;
                            if (Game.input.IsHeld(Control.Left)) dx -= speed;
                            if (Game.input.IsHeld(Control.Right)) dx += speed;
                            if (Game.input.IsHeld(Control.Up)) dy -= speed;
                            if (Game.input.IsHeld(Control.Down)) dy += speed;
                            if (dx != 0 || dy != 0)
                            {
                                freeLookPos = freeLookPos.AddXY(dx, dy);
                            }
                        }
                    }
                    else if (CanEnterFreeLook() && Game.input.IsPressed(Control.MenuSelectPrimary))
                    {
                        EnterFreeLook();
                    }
                    else if (Game.input.IsPressed(Control.Left))
                    {
                        SetNextSpecChar(-1);
                    }
                    else if (Game.input.IsPressed(Control.Right))
                    {
                        SetNextSpecChar(1);
                    }
                    else if (Debug.main?.ShouldAutoCycleSpectate(specCharacter) == true)
                    {
                        SetNextSpecChar(1);
                    }
                }
            }
        }

        public CreateOnlineMatchMenu GetCreateOnlineMatchMenu(Menu prevMenu)
        {
            if (match is not OnlineMatch onlineMatch)
            {
                throw new Exception("Only online matches can be restarted");
            }

            return new CreateOnlineMatchMenu(prevMenu, onlineMatch.localContext, true, CanHostCreateNewMatch());
        }

        public bool CanHostCreateNewMatch()
        {
            return gameMode.ShowOverLeave() && match is OnlineMatch om && om.isHost;
        }

        public bool ShouldShowInGameSaveReplayOption()
        {
            return match.CanSaveReplay() && (!gameMode.IsOver() || !match.savedReplayAfterMatchEnd);
        }

        public bool ShouldShowEndOfMatchSaveReplayOption()
        {
            return match.CanSaveReplay() && gameMode.ShowOverLeave() && !match.savedReplayAfterMatchEnd;
        }

        public Character? GetSquadLead(Character character)
        {
            if (!match.settings.isTeams)
            {
                return null;
            }

            return GetSquadLead(character.alliance);
        }

        void InitSquadLeads()
        {
            squadLeads.Clear();
            if (!match.settings.isTeams)
            {
                return;
            }

            for (int i = 0; i < characters.Count; i++)
            {
                characters[i].isSquadLead = false;
            }

            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                if (!HasSquadLead(character.alliance))
                {
                    AssignSquadLead(character.alliance);
                }
            }
        }

        Character? GetSquadLead(int alliance)
        {
            for (int i = 0; i < squadLeads.Count; i++)
            {
                Character squadLead = squadLeads[i];
                if (squadLead.alliance != alliance)
                {
                    continue;
                }

                if (IsValidSquadLeadCandidate(squadLead, alliance) && !ShouldReplaceBotSquadLeadWithHuman(squadLead))
                {
                    return squadLead;
                }

                squadLead.isSquadLead = false;
                squadLeads.RemoveAt(i);
                break;
            }

            return AssignSquadLead(alliance);
        }

        void UpdateSquadLeads()
        {
            if (!match.settings.isTeams)
            {
                return;
            }

            for (int i = squadLeads.Count - 1; i >= 0; i--)
            {
                Character squadLead = squadLeads[i];
                if (IsValidSquadLeadCandidate(squadLead, squadLead.alliance) && !ShouldReplaceBotSquadLeadWithHuman(squadLead))
                {
                    continue;
                }

                squadLead.isSquadLead = false;
                squadLeads.RemoveAt(i);
            }

            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                if (IsValidSquadLeadCandidate(character, character.alliance) && !HasSquadLead(character.alliance))
                {
                    AssignSquadLead(character.alliance);
                }
            }
        }

        Character? AssignSquadLead(int alliance)
        {
            Character? squadLead = FindSquadLeadCandidate(alliance, preferHuman: true);
            squadLead ??= FindSquadLeadCandidate(alliance, preferHuman: false);
            if (squadLead == null)
            {
                return null;
            }

            squadLead.isSquadLead = true;
            squadLeads.Add(squadLead);
            return squadLead;
        }

        Character? FindSquadLeadCandidate(int alliance, bool preferHuman)
        {
            for (int i = 0; i < characters.Count; i++)
            {
                Character candidate = characters[i];
                if (preferHuman && candidate.player.isBot)
                {
                    continue;
                }

                if (!preferHuman && !candidate.player.isBot)
                {
                    continue;
                }

                if (IsValidSquadLeadCandidate(candidate, alliance))
                {
                    return candidate;
                }
            }

            return null;
        }

        bool HasSquadLead(int alliance)
        {
            for (int i = 0; i < squadLeads.Count; i++)
            {
                if (squadLeads[i].alliance == alliance)
                {
                    return true;
                }
            }

            return false;
        }

        bool IsValidSquadLeadCandidate(Character character, int alliance)
        {
            return character.alliance == alliance
                && !character.player.disconnected
                && !character.isDestroyed
                && !character.IsDying()
                && character.IsAlive();
        }

        bool ShouldReplaceBotSquadLeadWithHuman(Character squadLead)
        {
            return squadLead.player.isBot
                && FindSquadLeadCandidate(squadLead.alliance, preferHuman: true) != null;
        }

        // Each of the map's fairies goes to the closest fountain node of its kind in its section. Bottled fairies come later, so are never linked
        void InitFairyNodeActors()
        {
            foreach (WorldSection section in sections)
            {
                foreach (Actor actor in section.actors)
                {
                    NavMeshNodeType? type = actor is BigFairy ? NavMeshNodeType.BigFairy : actor is Fairy ? NavMeshNodeType.Fairy : null;
                    if (type == null) continue;

                    NavMeshNode? closest = null;
                    LongFd closestDistanceSq = default;
                    foreach (NavMeshNode node in navMesh.nodes)
                    {
                        if (node.type != type || node.mapSection != section) continue;

                        LongFd distanceSq = node.coords.ToNavMeshNodeFdPoint().SqeuDistanceTo(actor.pos);
                        if (closest == null || distanceSq < closestDistanceSq)
                        {
                            closest = node;
                            closestDistanceSq = distanceSq;
                        }
                    }
                    if (closest == null) continue;

                    if (closest.fairyActors.Count == 0) navMesh.fairyNodes.Add(closest);
                    closest.fairyActors.Add(actor);
                }
            }
        }

        // Every field item on load came from the map's instances
        void InitPlacedFieldItems()
        {
            TilePathfinder pathfinder = new(IsDefaultTilePathable, null, null);
            foreach (WorldSection section in sections)
            {
                foreach (Actor actor in section.actors)
                {
                    if (actor is not FieldItem fieldItem) continue;

                    FdPoint renderPos = fieldItem.GetRenderPos();
                    GridCoords itemTile = new(renderPos.y.intVal / 8, renderPos.x.intVal / 8);
                    if (BotItemTargeter.GetWalkableFootprintOver(pathfinder, section.baseLayer.tileGrid, itemTile) is not GridCoords pickupCoords) continue;
                    if (section.baseLayer.FindClosestNode(pathfinder, pickupCoords, Bot.FindClosestNodeToCharacterMaxVisitedTiles) is NavMeshNode node)
                    {
                        placedFieldItems.Add((fieldItem, pickupCoords, node));
                    }
                }
            }
        }

        void InitMasterSwordEndNodeCache()
        {
            if (masterSwordPedestal == null)
            {
                return;
            }

            TilePathfinder pathfinder = new(
                IsDefaultTilePathable,
                null,
                null);

            masterSwordEndNodeCache = masterSwordPedestal.baseLayer.FindClosestNode(
                pathfinder,
                GetMasterSwordTipGridCoords(masterSwordPedestal),
                Bot.TryFindNodePathToMasterSwordMaxVisitedTiles);
        }

        public GridCoords GetMasterSwordTipGridCoords(MasterSwordPedestal masterSword)
        {
            return new GridCoords((masterSword.pos.y.intVal / 8) - 1, (masterSword.pos.x.intVal / 8) - 1);
        }

        public void ChangeSpecChar(Character newSpecChar)
        {
            specCharacter = newSpecChar;
            if (hud != null)
            {
                hud.character = newSpecChar;
            }
        }

        public bool IsSpectatingTeammate()
        {
            return match.settings.isTeams && mainCharacter is Character player && player != specCharacter
                && !player.IsAlive() && player.IsAlliedWith(specCharacter);
        }

        // Prefers the killer, otherwise the closest candidate (same section first)
        void SetFirstSpecCharAfterDeath()
        {
            Character deadChar = specCharacter;
            if (deadChar.charState is DieState dieState && dieState.killer is Character killer
                && killer != deadChar && IsValidSpecCandidate(killer) && DevConsole.PassesSpecFilter(killer))
            {
                ChangeSpecChar(killer);
                return;
            }

            Character? closest = null;
            bool closestInSameSection = false;
            float closestDist = float.MaxValue;
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                if (character == deadChar || !IsValidSpecCandidate(character) || !DevConsole.PassesSpecFilter(character))
                {
                    continue;
                }

                bool inSameSection = character.section == deadChar.section;
                if (closestInSameSection && !inSameSection) continue;

                float dist = inSameSection ? character.pos.DistanceTo(deadChar.pos).floatVal : float.MaxValue;
                if (closest == null || (inSameSection && !closestInSameSection) || dist < closestDist)
                {
                    closest = character;
                    closestInSameSection = inSameSection;
                    closestDist = dist;
                }
            }

            if (closest != null)
            {
                ChangeSpecChar(closest);
            }
        }

        public void SetNextSpecChar(int dir)
        {
            int aliveCount = 0;
            int currentSpecAliveIndex = -1;
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                if (!IsValidSpecCandidate(character) || !DevConsole.PassesSpecFilter(character))
                {
                    continue;
                }

                if (character == specCharacter)
                {
                    currentSpecAliveIndex = aliveCount;
                }
                aliveCount++;
            }

            if (aliveCount == 0) return;

            int specIndex = currentSpecAliveIndex + dir;
            if (specIndex < 0) specIndex = aliveCount - 1;
            if (specIndex >= aliveCount) specIndex = 0;

            int aliveIndex = 0;
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                if (!IsValidSpecCandidate(character) || !DevConsole.PassesSpecFilter(character))
                {
                    continue;
                }

                if (aliveIndex == specIndex)
                {
                    ChangeSpecChar(character);
                    return;
                }
                aliveIndex++;
            }
        }

        public bool HasOtherSpecCandidate()
        {
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                if (character != specCharacter && IsValidSpecCandidate(character) && DevConsole.PassesSpecFilter(character)) return true;
            }
            return false;
        }

        // True when free-look / spectating other alliances can't leak useful info:
        // solo/FFA modes, true spectators, or no living teammate left to feed.
        public bool CanUseFreeLook()
        {
            return !match.settings.isTeams || match.mainPlayer.IsSpectator() || !MainPlayerAllianceHasAliveCharacter();
        }

        // Dead players in team modes can spectate their teammates only if one is still alive, prevents feeding info
        bool IsValidSpecCandidate(Character character)
        {
            if (!character.IsAlive())
            {
                return false;
            }

            if (CanUseFreeLook())
            {
                return true;
            }

            return character.alliance == match.mainPlayer.alliance;
        }

        // Off the battle bus and flute screens, i.e. the camera is showing the character in the world
        public static bool IsInWorldView(Character character)
        {
            return character.battleBusData.dropped && !character.fluteScreenData.isInFluteScreen;
        }

        public bool CanEnterFreeLook()
        {
            return CanUseFreeLook() && IsInWorldView(specCharacter);
        }

        void EnterFreeLook()
        {
            // Defensive no-op: the bus and flute screens leave the character at a stale position that free look would start from
            if (!CanEnterFreeLook())
            {
                return;
            }

            freeLookEnabled = true;
            freeLookPos = camera.unshakenPos;
            freeLookSection = specCharacter.section;
            freeLookBaseMusic = specCharacter.charMusic.GetFreeLookBaseMusic(out freeLookBaseIsSectionMusic);
        }

        void ExitFreeLook()
        {
            freeLookEnabled = false;
            Character? closest = GetClosestSpecCandidate(freeLookPos, freeLookSection);
            if (closest != null)
            {
                ChangeSpecChar(closest);
            }
        }

        Character? GetClosestSpecCandidate(Point pos, WorldSection section)
        {
            Character? closest = null;
            float closestDist = float.MaxValue;
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                // Characters on the bus or flute screen sit at stale positions that aren't meant to be viewed
                if (character.section != section || !IsValidSpecCandidate(character) || !IsInWorldView(character))
                {
                    continue;
                }

                float dist = pos.DistanceTo(character.GetCamPos());
                if (dist < closestDist)
                {
                    closestDist = dist;
                    closest = character;
                }
            }
            return closest;
        }

        bool MainPlayerAllianceHasAliveCharacter()
        {
            int alliance = match.mainPlayer.alliance;
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                if (character.alliance == alliance && character.IsAlive())
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsDefaultTilePathable(TileData tile, GridCoords coords)
        {
            return !tile.HasTag(TileTag.Pit)
                && (tile.hitboxMode == TileHitboxMode.None || tile.tileClumpTypeForNav == TileClumpTypeForNav.Door);
        }

        public string GetStateHash()
        {
            BuildStateHashString();
            return stateHashSb.ToString();
        }

        // Same result as HashStateString(GetStateHash()), without building the full state string
        public string GetStateHashDigest()
        {
            BuildStateHashString();
            foreach (ReadOnlyMemory<char> chunk in stateHashSb.GetChunks())
            {
                stateHashMd5.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(chunk.Span));
            }
            Span<byte> hashBytes = stackalloc byte[16];
            stateHashMd5.GetHashAndReset(hashBytes);
            return Convert.ToHexString(hashBytes);
        }

        void BuildStateHashString()
        {
            stateHashSb.Clear();
            stateHashSb
                .Append("characters:")
                .AppendFormatted(characters.Count)
                .Append('\n');
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                stateHashSb
                    .Append("character ")
                    .AppendFormatted(character.playerId)
                    .Append(": pos=")
                    .AppendFormatted(character.pos.x.GetInternalVal())
                    .Append(',')
                    .AppendFormatted(character.pos.y.GetInternalVal())
                    .Append(" sprite=")
                    .Append(character.sprite.name)
                    .Append(" rupees=")
                    .AppendFormatted(character.rupees.value)
                    .Append(" arrows=")
                    .AppendFormatted(character.arrows.value)
                    .Append(" selectedItemIndex=")
                    .AppendFormatted(character.inventory.selectedItemIndex)
                    .Append(" inventory=");

                for (int itemIndex = 0; itemIndex < character.inventory.items.Count; itemIndex++)
                {
                    InventoryItem? item = character.inventory.items[itemIndex];
                    if (itemIndex > 0)
                    {
                        stateHashSb.Append(',');
                    }

                    if (item == null)
                    {
                        stateHashSb.Append('_');
                    }
                    else
                    {
                        stateHashSb
                            .AppendFormatted((int)item.itemType)
                            .Append(':')
                            .Append(item.item.name)
                            .Append('x')
                            .AppendFormatted(item.quantity);
                    }
                }

                stateHashSb.Append('\n');
            }

            stateHashSb
                .Append("storm: center=")
                .AppendFormatted(storm.currentStormCenter.x.GetInternalVal())
                .Append(',')
                .AppendFormatted(storm.currentStormCenter.y.GetInternalVal())
                .Append(" radius=")
                .AppendFormatted(storm.currentStormRadius.GetInternalVal())
                .Append(" time=")
                .AppendFormatted(storm.stormTimeInFrames)
                .Append(" phase=")
                .AppendFormatted(storm.stormPhase)
                .Append(" state=")
                .Append(storm.isStormWait ? "wait" : "move")
                .Append(" battleBus=")
                .Append(storm.isBattleBusPhase ? "true" : "false")
                .Append('\n')
                .Append("actors:")
                .AppendFormatted(GetActorCount())
                .Append('\n');
        }

        public static string HashStateString(string stateHash)
        {
            ReadOnlySpan<byte> stateHashBytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(stateHash.AsSpan());
            Span<byte> hashBytes = stackalloc byte[16];
            System.Security.Cryptography.MD5.HashData(stateHashBytes, hashBytes);
            return Convert.ToHexString(hashBytes);
        }

        int GetActorCount()
        {
            int actorCount = 0;
            for (int i = 0; i < sections.Count; i++)
            {
                actorCount += sections[i].actors.Count;
            }

            return actorCount;
        }
    }
}
