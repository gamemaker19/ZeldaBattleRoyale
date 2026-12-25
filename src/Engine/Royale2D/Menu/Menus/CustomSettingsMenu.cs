using Shared;

namespace Royale2D
{
    // Edits the create match menu's game mode settings in place
    public class CustomSettingsMenu : Menu
    {
        public static readonly List<string> OffOnOptions = ["Off", "On"];

        GameModeSettings settings;
        GameModeSettings defaults;
        string mapName;
        bool isOnline;
        bool hasMasterSwordPedestal;
        // Online only, except in debug builds for testing offline. Training always respawns
        bool canRespawnIfBotsRemain;
        bool isTraining;
        List<StormConfig> stormConfigs;
        bool isBattleRoyale;

        public CustomSettingsMenu(Menu prevMenu, GameModeSettings settings, string mapName, bool isOnline, bool isTraining = false) : base(prevMenu, twoLineFooter: true)
        {
            this.settings = settings;
            this.isTraining = isTraining;
            this.mapName = mapName;
            this.isOnline = isOnline;
            defaults = Assets.GetDefaultGameModeSettings(mapName, isOnline);
            hasMasterSwordPedestal = Assets.HasMasterSwordPedestal(mapName);
            canRespawnIfBotsRemain = !isTraining && (isOnline || Debug.IsDebugBuild);
            stormConfigs = Assets.maps[mapName].mapModel.stormConfigs;
            isBattleRoyale = Assets.maps[mapName].mapModel.gameMode == GameModeType.BattleRoyale;
            title = "CUSTOM SETTINGS";
            ySpacing = 19;
            SetDefaultFooter($"</>: Change, {Control.MenuSelectSecondary}: Reset to Default,\n{SaveDiscardFooter}");
            EnableSaveDiscard(settings);
            BuildMenuOptions();
        }

        public override void Update()
        {
            base.Update();
            if (Menu.current == this && Game.input.IsPressed(Control.MenuSelectSecondary)) ConfirmResetToDefault();
        }

        void BuildMenuOptions()
        {
            menuOptions.Clear();
            menuOptions.Add(new ListMenuOption("Rolling: ", OffOnOptions, () => settings.disableRoll ? 0 : 1, (index) => settings.disableRoll = index == 0, wrap: true)
            {
                isModified = () => settings.disableRoll != defaults.disableRoll
            });
            menuOptions.Add(new SubmenuMenuOption("Game Mode Settings", () => new GameModeSettingsMenu(this, settings, defaults, stormConfigs, isBattleRoyale, isTraining))
            {
                isModified = () => GameModeSettingsMenu.IsModified(settings, defaults, stormConfigs)
            });
            menuOptions.Add(new SubmenuMenuOption("Master Sword Settings", () => new MasterSwordSettingsMenu(this, settings, defaults, hasMasterSwordPedestal))
            {
                isModified = () => MasterSwordSettingsMenu.IsModified(settings, defaults)
            });
            menuOptions.Add(new SubmenuMenuOption("Item Switch", () => new ItemSwitchMenu(this, settings, defaults))
            {
                isModified = () => !settings.itemFrequencyOverrides.SequenceEqual(defaults.itemFrequencyOverrides)
            });
            menuOptions.Add(new SubmenuMenuOption("Pickup Switch", () => new PickupSwitchMenu(this, settings, defaults))
            {
                isModified = () => !settings.pickupFrequencyOverrides.SequenceEqual(defaults.pickupFrequencyOverrides)
            });
            menuOptions.Add(new SubmenuMenuOption("Spawn Settings", () => new SpawnSettingsMenu(this, settings, defaults, isBattleRoyale))
            {
                isModified = () => SpawnSettingsMenu.IsModified(settings, defaults)
            });
            menuOptions.Add(new SubmenuMenuOption("Bonus Settings", () => new BonusSettingsMenu(this, settings, defaults, canRespawnIfBotsRemain))
            {
                isModified = () => BonusSettingsMenu.IsModified(settings, defaults)
            });
            menuOptions.Add(PresetsMenuOption.Create(CreatePresetListMenu));
            cursorY = Math.Min(cursorY, Math.Max(0, menuOptions.Count - 1));
        }

        public override void OnBack()
        {
            if (HasChanges()) Assets.SaveLastGameModeSettings(mapName, isOnline, isTraining, settings);
        }

        void ConfirmResetToDefault()
        {
            if (settings.ValueEquals(defaults) && Assets.GetLastGameModeSettings(mapName, isOnline, isTraining).ValueEquals(defaults))
            {
                ShowTemporaryFooterError("Already at default settings.");
                return;
            }

            ConfirmationMenu confirmationMenu = new ConfirmationMenu(this, ResetToDefault, "Reset custom settings to default?\nMost are shared with other maps.");
            confirmationMenu.blocksMenuClose = true;
            ChangeMenu(confirmationMenu);
        }

        // Saved immediately, so discarding afterwards doesn't bring back the old settings
        void ResetToDefault()
        {
            settings.CopyFrom(defaults);
            Assets.ResetLastGameModeSettings(mapName, isOnline, isTraining);
            EnableSaveDiscard(settings);
            BuildMenuOptions();
            ChangeMenu(this);
        }

        PresetListMenu<CustomSettingsPreset> CreatePresetListMenu(bool isSaving)
        {
            return new PresetListMenu<CustomSettingsPreset>(this, Presets.customSettings, isSaving, () => new CustomSettingsPreset { settings = settings.Clone() }, LoadPreset);
        }

        // Presets are global, so this map's pedestal rule still applies. Discarding afterwards brings back the settings from before
        void LoadPreset(CustomSettingsPreset preset)
        {
            settings.CopyFrom(preset.settings);
            if (!hasMasterSwordPedestal && settings.masterSwordMode == MasterSwordMode.Default) settings.masterSwordMode = MasterSwordMode.Randomized;
            if (!canRespawnIfBotsRemain) settings.respawnIfBotsRemain = false;
            if (isTraining) settings.startPearlEnergy = defaults.startPearlEnergy;
            // Hidden outside battle royale, so a preset saved there can't turn it on unseen
            if (!isBattleRoyale) settings.spawnWithPassiveSlot = defaults.spawnWithPassiveSlot;
            // Its presets are made for gladiator
            if (isBattleRoyale && settings.spawnItemMode == SpawnItemMode.Randomized) settings.spawnItemMode = defaults.spawnItemMode;
            BuildMenuOptions();
        }
    }

    public class GameModeSettingsMenu : Menu
    {
        static readonly CrystalDropRate[] CrystalDropRateOptions = [CrystalDropRate.Off, CrystalDropRate.Low, CrystalDropRate.Normal, CrystalDropRate.High];
        static readonly List<string> CrystalDropRateNames = CrystalDropRateOptions.Select(rate => rate.ToString()).ToList();
        static readonly PearlDropRate[] PearlDropRateOptions = [PearlDropRate.Low, PearlDropRate.Normal, PearlDropRate.High];
        static readonly List<string> PearlDropRateNames = PearlDropRateOptions.Select(rate => rate.ToString()).ToList();
        static readonly List<string> StartPearlEnergyNames = GameModeSettings.StartPearlEnergies.Select(energy => energy.ToString()).ToList();

        GameModeSettings settings;
        GameModeSettings mapDefaults;
        List<StormConfig> stormConfigs;
        List<string> stormConfigNames;
        // Twilight start circle and crystal drops are battle royale only
        bool isBattleRoyale;
        bool isTraining;
        // Deferred to Update since options can't be rebuilt while one is still being updated
        bool needsRebuild;

        public GameModeSettingsMenu(Menu prevMenu, GameModeSettings settings, GameModeSettings mapDefaults, List<StormConfig> stormConfigs, bool isBattleRoyale, bool isTraining) : base(prevMenu)
        {
            this.settings = settings;
            this.mapDefaults = mapDefaults;
            this.stormConfigs = stormConfigs;
            stormConfigNames = stormConfigs.Select(config => config.name).ToList();
            this.isBattleRoyale = isBattleRoyale;
            this.isTraining = isTraining;
            title = "GAME MODE SETTINGS";
            SetDefaultFooter($"</>: Change, {SaveDiscardFooter}");
            EnableSaveDiscard(settings);
            BuildMenuOptions();
        }

        public static bool IsModified(GameModeSettings settings, GameModeSettings defaults, List<StormConfig> stormConfigs)
        {
            return settings.moonPearlMode != defaults.moonPearlMode ||
                GetStormConfigIndex(settings, stormConfigs) != GetStormConfigIndex(defaults, stormConfigs) ||
                (!settings.moonPearlMode && GetStormStartCircle(settings, stormConfigs) != GetStormStartCircle(defaults, stormConfigs)) ||
                settings.crystalDropRate != defaults.crystalDropRate ||
                (settings.moonPearlMode && settings.pearlDropRate != defaults.pearlDropRate) ||
                (settings.moonPearlMode && settings.startPearlEnergy != defaults.startPearlEnergy);
        }

        public override void Update()
        {
            base.Update();
            if (needsRebuild)
            {
                needsRebuild = false;
                BuildMenuOptions();
            }
        }

        void BuildMenuOptions()
        {
            menuOptions.Clear();
            menuOptions.Add(new ListMenuOption("Moon Pearl Mode: ", CustomSettingsMenu.OffOnOptions, () => settings.moonPearlMode ? 1 : 0, SetMoonPearlModeIndex, wrap: true)
            {
                isModified = () => settings.moonPearlMode != mapDefaults.moonPearlMode
            });
            if (settings.moonPearlMode)
            {
                menuOptions.Add(new ListMenuOption("Pearl Drops: ", PearlDropRateNames, () => Array.IndexOf(PearlDropRateOptions, settings.pearlDropRate), (index) => settings.pearlDropRate = PearlDropRateOptions[index], wrap: true)
                {
                    isModified = () => settings.pearlDropRate != mapDefaults.pearlDropRate
                });
                // Training has its own much longer lasting pearl
                if (!isTraining)
                {
                    menuOptions.Add(new ListMenuOption("Pearl Start Energy: ", StartPearlEnergyNames, () => Array.IndexOf(GameModeSettings.StartPearlEnergies, settings.startPearlEnergy),
                        (index) => settings.startPearlEnergy = GameModeSettings.StartPearlEnergies[index], wrap: true)
                    {
                        isModified = () => settings.startPearlEnergy != mapDefaults.startPearlEnergy
                    });
                }
            }
            // Moon pearl mode's storm ignores the preset
            if (stormConfigNames.Count > 1 && !settings.moonPearlMode)
            {
                menuOptions.Add(new ListMenuOption("Twilight Speed: ", stormConfigNames, () => GetStormConfigIndex(settings, stormConfigs), SetStormConfigIndex, wrap: true)
                {
                    isModified = () => GetStormConfigIndex(settings, stormConfigs) != GetStormConfigIndex(mapDefaults, stormConfigs)
                });
            }
            int circleCount = GetStormCircleCount(settings, stormConfigs);
            if (isBattleRoyale && !settings.moonPearlMode && circleCount > 1)
            {
                List<string> circleOptions = Enumerable.Range(GameModeSettings.MinStormStartCircle, circleCount).Select(circle => circle.ToString()).ToList();
                menuOptions.Add(new ListMenuOption("Twilight Start Circle: ", circleOptions, () => GetStormStartCircle(settings, stormConfigs) - GameModeSettings.MinStormStartCircle,
                    (index) => settings.stormStartCircle = index + GameModeSettings.MinStormStartCircle, wrap: true)
                {
                    isModified = () => GetStormStartCircle(settings, stormConfigs) != GetStormStartCircle(mapDefaults, stormConfigs)
                });
            }
            if (isBattleRoyale && !settings.moonPearlMode)
            {
                menuOptions.Add(new ListMenuOption("Crystal Drops: ", CrystalDropRateNames, () => Array.IndexOf(CrystalDropRateOptions, settings.crystalDropRate), (index) => settings.crystalDropRate = CrystalDropRateOptions[index], wrap: true)
                {
                    isModified = () => settings.crystalDropRate != mapDefaults.crystalDropRate
                });
            }
            cursorY = Math.Min(cursorY, Math.Max(0, menuOptions.Count - 1));
        }

        // The pearl drop, twilight and crystal drop rows below it appear or vanish
        void SetMoonPearlModeIndex(int index)
        {
            settings.moonPearlMode = index == 1;
            needsRebuild = true;
        }

        // The start circle row's choices depend on the preset's circle count
        void SetStormConfigIndex(int index)
        {
            settings.stormConfigName = stormConfigNames[index];
            needsRebuild = true;
        }

        // A saved name this map lacks, i.e. from another gladiator arena, is kept but shown as Default
        static int GetStormConfigIndex(GameModeSettings settings, List<StormConfig> stormConfigs)
        {
            int index = stormConfigs.FindIndex(config => config.name == settings.stormConfigName);
            return index >= 0 ? index : Math.Max(0, stormConfigs.FindIndex(config => config.name == StormConfig.DefaultName));
        }

        static int GetStormCircleCount(GameModeSettings settings, List<StormConfig> stormConfigs)
        {
            return stormConfigs.Count == 0 ? 0 : stormConfigs[GetStormConfigIndex(settings, stormConfigs)].shrinkSecondsByCircle.Length;
        }

        // Capped at the preset's circle count, the same way the storm caps it
        static int GetStormStartCircle(GameModeSettings settings, List<StormConfig> stormConfigs)
        {
            return Math.Max(GameModeSettings.MinStormStartCircle, Math.Min(settings.stormStartCircle, GetStormCircleCount(settings, stormConfigs)));
        }
    }

    public class MasterSwordSettingsMenu : Menu
    {
        static readonly List<MasterSwordMode> MasterSwordModeOptions = [MasterSwordMode.Default, MasterSwordMode.Randomized, MasterSwordMode.Disabled];
        static readonly List<MasterSwordMode> MasterSwordModeOptionsWithoutPedestal = [MasterSwordMode.Randomized, MasterSwordMode.Disabled];
        static readonly List<string> MasterSwordUpgradeNames = ["Default", "L2 Only", "Disabled"];
        static readonly MasterSwordUpgradeRate[] MasterSwordUpgradeRateOptions = [MasterSwordUpgradeRate.Slow, MasterSwordUpgradeRate.Normal, MasterSwordUpgradeRate.Fast];
        // How fast it grows, so Slow (twice the kills) is 0.5x
        static readonly List<string> MasterSwordUpgradeRateNames = ["0.5x", "1x", "2x"];

        GameModeSettings settings;
        GameModeSettings mapDefaults;
        bool hasMasterSwordPedestal;
        // Deferred to Update since options can't be rebuilt while one is still being updated
        bool needsRebuild;

        public MasterSwordSettingsMenu(Menu prevMenu, GameModeSettings settings, GameModeSettings mapDefaults, bool hasMasterSwordPedestal) : base(prevMenu)
        {
            this.settings = settings;
            this.mapDefaults = mapDefaults;
            this.hasMasterSwordPedestal = hasMasterSwordPedestal;
            title = "MASTER SWORD SETTINGS";
            SetDefaultFooter($"</>: Change, {SaveDiscardFooter}");
            EnableSaveDiscard(settings);
            BuildMenuOptions();
        }

        public static bool IsModified(GameModeSettings settings, GameModeSettings defaults)
        {
            return settings.masterSwordMode != defaults.masterSwordMode ||
                (settings.masterSwordMode == MasterSwordMode.Default && settings.masterSwordUpgrade != defaults.masterSwordUpgrade) ||
                (HasMasterSwordUpgradeRate(settings) && settings.masterSwordUpgradeRate != defaults.masterSwordUpgradeRate);
        }

        // Randomized master swords don't level by kills, and Item Switch already controls their upgrades
        static bool HasMasterSwordUpgradeRate(GameModeSettings settings)
        {
            return settings.masterSwordMode == MasterSwordMode.Default && settings.masterSwordUpgrade != MasterSwordUpgrade.Disabled;
        }

        public override void Update()
        {
            base.Update();
            if (needsRebuild)
            {
                needsRebuild = false;
                BuildMenuOptions();
            }
        }

        void BuildMenuOptions()
        {
            menuOptions.Clear();
            menuOptions.Add(new ListMenuOption("Master Sword Mode: ", GetMasterSwordModeNames(), () => Math.Max(0, GetMasterSwordModeOptions().IndexOf(settings.masterSwordMode)), SetMasterSwordModeIndex, wrap: true)
            {
                isModified = () => settings.masterSwordMode != mapDefaults.masterSwordMode
            });
            if (settings.masterSwordMode == MasterSwordMode.Default)
            {
                menuOptions.Add(new ListMenuOption("Master Sword Growth: ", MasterSwordUpgradeNames, () => (int)settings.masterSwordUpgrade, SetMasterSwordUpgradeIndex, wrap: true)
                {
                    isModified = () => settings.masterSwordUpgrade != mapDefaults.masterSwordUpgrade
                });
            }
            if (HasMasterSwordUpgradeRate(settings))
            {
                menuOptions.Add(new ListMenuOption("Master Sword Growth Rate: ", MasterSwordUpgradeRateNames, () => Array.IndexOf(MasterSwordUpgradeRateOptions, settings.masterSwordUpgradeRate),
                    (index) => settings.masterSwordUpgradeRate = MasterSwordUpgradeRateOptions[index], wrap: true)
                {
                    isModified = () => settings.masterSwordUpgradeRate != mapDefaults.masterSwordUpgradeRate
                });
            }
            cursorY = Math.Min(cursorY, Math.Max(0, menuOptions.Count - 1));
        }

        // Maps without a pedestal can't offer Default, which Assets.GetDefaultGameModeSettings forces to Randomized
        List<MasterSwordMode> GetMasterSwordModeOptions() => hasMasterSwordPedestal ? MasterSwordModeOptions : MasterSwordModeOptionsWithoutPedestal;
        List<string> GetMasterSwordModeNames() => GetMasterSwordModeOptions().Select(mode => mode == MasterSwordMode.Default ? "Singular" : mode.ToString()).ToList();

        // The upgrade rows below it appear or vanish
        void SetMasterSwordModeIndex(int index)
        {
            settings.masterSwordMode = GetMasterSwordModeOptions()[index];
            needsRebuild = true;
        }

        // The upgrade rate row appears or vanishes
        void SetMasterSwordUpgradeIndex(int index)
        {
            settings.masterSwordUpgrade = (MasterSwordUpgrade)index;
            needsRebuild = true;
        }
    }

    public class BonusSettingsMenu : Menu
    {
        static readonly List<string> CameraZoomOptions = GameModeSettings.CameraZooms
            .Select(zoom => zoom.ToString(System.Globalization.CultureInfo.InvariantCulture) + "x").ToList();

        public BonusSettingsMenu(Menu prevMenu, GameModeSettings settings, GameModeSettings mapDefaults, bool canRespawnIfBotsRemain) : base(prevMenu)
        {
            title = "BONUS SETTINGS";
            SetDefaultFooter($"</>: Change, {SaveDiscardFooter}");
            EnableSaveDiscard(settings);

            if (canRespawnIfBotsRemain)
            {
                menuOptions.Add(new ListMenuOption("Respawn if Bots Remain: ", CustomSettingsMenu.OffOnOptions, () => settings.respawnIfBotsRemain ? 1 : 0, (index) => settings.respawnIfBotsRemain = index == 1, wrap: true)
                {
                    isModified = () => settings.respawnIfBotsRemain != mapDefaults.respawnIfBotsRemain
                });
            }
            menuOptions.Add(new ListMenuOption("Camera Size: ", CameraZoomOptions, () => GameModeSettings.GetCameraZoomIndex(settings.cameraZoom),
                (index) => settings.cameraZoom = GameModeSettings.CameraZooms[index], wrap: true)
            {
                isModified = () => settings.cameraZoom != mapDefaults.cameraZoom
            });
            menuOptions.Add(new ListMenuOption("Allow Widescreen: ", CustomSettingsMenu.OffOnOptions, () => settings.allowCustomAspect ? 1 : 0, (index) => settings.allowCustomAspect = index == 1, wrap: true)
            {
                isModified = () => settings.allowCustomAspect != mapDefaults.allowCustomAspect
            });
            menuOptions.Add(new ListMenuOption("Mono-skin: ", CustomSettingsMenu.OffOnOptions, () => settings.monoSkin ? 1 : 0, (index) => settings.monoSkin = index == 1, wrap: true)
            {
                isModified = () => settings.monoSkin != mapDefaults.monoSkin
            });
            if (IsLimitOneTriforceShown(settings))
            {
                menuOptions.Add(new ListMenuOption("Limit One Triforce: ", CustomSettingsMenu.OffOnOptions, () => settings.limitOneTriforce ? 1 : 0, (index) => settings.limitOneTriforce = index == 1, wrap: true)
                {
                    isModified = () => settings.limitOneTriforce != mapDefaults.limitOneTriforce
                });
            }
            menuOptions.Add(new ListMenuOption("Disable Bow Charge: ", CustomSettingsMenu.OffOnOptions, () => settings.disableBowCharge ? 1 : 0, (index) => settings.disableBowCharge = index == 1, wrap: true)
            {
                isModified = () => settings.disableBowCharge != mapDefaults.disableBowCharge
            });
        }

        public static bool IsModified(GameModeSettings settings, GameModeSettings defaults)
        {
            return settings.respawnIfBotsRemain != defaults.respawnIfBotsRemain ||
                settings.cameraZoom != defaults.cameraZoom ||
                settings.allowCustomAspect != defaults.allowCustomAspect ||
                settings.monoSkin != defaults.monoSkin ||
                (IsLimitOneTriforceShown(settings) && settings.limitOneTriforce != defaults.limitOneTriforce) ||
                settings.disableBowCharge != defaults.disableBowCharge;
        }

        // Fixed spawn items ignore the item switch
        static bool IsLimitOneTriforceShown(GameModeSettings settings) => ItemRarityChart.GetFrequency(settings, ItemType.triforce) != ItemFrequency.Off ||
            (settings.spawnItemMode == SpawnItemMode.Fixed && settings.spawnItems.Any(spawnItem => spawnItem.itemType == ItemType.triforce));
    }

    public class SpawnSettingsMenu : Menu
    {
        static readonly List<string> SpawnItemModeOptions = ["Fixed", "Player Choice"];
        static readonly List<string> GladiatorSpawnItemModeOptions = ["Fixed", "Player Choice", "Randomized"];
        static readonly List<string> RarityLimitOptions = ["None", "Very Common", "Common", "Uncommon", "Rare"];

        GameModeSettings settings;
        GameModeSettings mapDefaults;
        bool isBattleRoyale;
        // Deferred to Update since options can't be rebuilt while one is still being built or updated
        bool needsRebuild;

        public SpawnSettingsMenu(Menu prevMenu, GameModeSettings settings, GameModeSettings mapDefaults, bool isBattleRoyale) : base(prevMenu)
        {
            this.settings = settings;
            this.mapDefaults = mapDefaults;
            this.isBattleRoyale = isBattleRoyale;
            title = "SPAWN SETTINGS";
            SetDefaultFooter($"</>: Change, {SaveDiscardFooter}");
            EnableSaveDiscard(settings);
            BuildMenuOptions();
        }

        public static bool IsModified(GameModeSettings settings, GameModeSettings defaults)
        {
            return settings.spawnItemMode != defaults.spawnItemMode ||
                (settings.spawnItemMode == SpawnItemMode.Fixed && !settings.spawnItems.SequenceEqual(defaults.spawnItems)) ||
                (settings.spawnItemMode == SpawnItemMode.PlayerChoice && (settings.maxChoiceItems != defaults.maxChoiceItems || settings.rarityLimit != defaults.rarityLimit)) ||
                (settings.spawnItemMode == SpawnItemMode.Randomized && settings.rarityLimit != defaults.rarityLimit) ||
                settings.startHearts != defaults.startHearts ||
                settings.maxHearts != defaults.maxHearts ||
                settings.spawnWithPassiveSlot != defaults.spawnWithPassiveSlot;
        }

        public override void Update()
        {
            base.Update();
            if (needsRebuild)
            {
                needsRebuild = false;
                BuildMenuOptions();
            }
        }

        void BuildMenuOptions()
        {
            menuOptions.Clear();
            menuOptions.Add(new ListMenuOption("Spawn Item Mode: ", isBattleRoyale ? SpawnItemModeOptions : GladiatorSpawnItemModeOptions, () => (int)settings.spawnItemMode, SetSpawnItemModeIndex, wrap: true)
            {
                isModified = () => settings.spawnItemMode != mapDefaults.spawnItemMode
            });
            if (settings.spawnItemMode == SpawnItemMode.Fixed)
            {
                menuOptions.Add(new SubmenuMenuOption("Spawn Items", () => new SpawnItemsMenu(this, settings, mapDefaults))
                {
                    isModified = () => !settings.spawnItems.SequenceEqual(mapDefaults.spawnItems)
                });
            }
            else if (settings.spawnItemMode == SpawnItemMode.PlayerChoice)
            {
                menuOptions.Add(new SliderMenuOption("Max Choice Items: {0}", settings.maxChoiceItems, GameModeSettings.MinChoiceItems, GameModeSettings.MaxSpawnItems, (value) => settings.maxChoiceItems = value)
                {
                    isModified = () => settings.maxChoiceItems != mapDefaults.maxChoiceItems
                });
                AddRarityLimitOption("Choice Rarity Limit: ");
            }
            else if (settings.spawnItemMode == SpawnItemMode.Randomized)
            {
                AddRarityLimitOption("Rarity Limit: ");
            }
            menuOptions.Add(new SliderMenuOption("Spawn Hearts: {0}", settings.startHearts, GameModeSettings.MinStartHearts, GameModeSettings.MaxStartHearts, SetStartHearts)
            {
                isModified = () => settings.startHearts != mapDefaults.startHearts
            });
            menuOptions.Add(new SliderMenuOption("Spawn Max Hearts: {0}", settings.maxHearts, GameModeSettings.MinStartHearts, GameModeSettings.MaxMaxHearts, SetMaxHearts)
            {
                isModified = () => settings.maxHearts != mapDefaults.maxHearts
            });
            if (isBattleRoyale)
            {
                menuOptions.Add(new BoolMenuOption("Spawn with Extra Slot: ", () => settings.spawnWithPassiveSlot, (value) => settings.spawnWithPassiveSlot = value)
                {
                    isModified = () => settings.spawnWithPassiveSlot != mapDefaults.spawnWithPassiveSlot
                });
            }
            cursorY = Math.Min(cursorY, Math.Max(0, menuOptions.Count - 1));
        }

        void AddRarityLimitOption(string label)
        {
            menuOptions.Add(new ListMenuOption(label, RarityLimitOptions, () => (int)settings.rarityLimit, (index) => settings.rarityLimit = (RarityLimit)index)
            {
                isModified = () => settings.rarityLimit != mapDefaults.rarityLimit
            });
        }

        void SetSpawnItemModeIndex(int index)
        {
            settings.spawnItemMode = (SpawnItemMode)index;
            needsRebuild = true;
        }

        // Max hearts can't go below spawn hearts, so raising one past the other carries the other along
        void SetStartHearts(int value)
        {
            settings.startHearts = value;
            if (settings.maxHearts < value)
            {
                settings.maxHearts = value;
                needsRebuild = true;
            }
        }

        void SetMaxHearts(int value)
        {
            settings.maxHearts = value;
            if (settings.startHearts > value)
            {
                settings.startHearts = value;
                needsRebuild = true;
            }
        }
    }

    public class ItemSwitchMenu : Menu
    {
        const int MaxVisibleItems = 14;
        public static readonly List<string> FrequencyOptions = ["Off", "Very Common", "Common", "Uncommon", "Rare", "Very Rare"];
        static readonly List<ItemFrequency> ItemFrequencyOrder = [ItemFrequency.VeryCommon, ItemFrequency.Common, ItemFrequency.Uncommon,
            ItemFrequency.Rare, ItemFrequency.VeryRare, ItemFrequency.Off, ItemFrequency.SpawnOnly];
        static readonly List<string> ItemFrequencyOptions = [.. FrequencyOptions.Skip(1), "Off", "Spawn Only"];
        static readonly SFML.Graphics.Color OffColor = new(128, 128, 128);

        GameModeSettings settings;
        List<ItemType> shownItemTypes = [];
        // The map's defaults, which rows differing from are drawn as modified
        GameModeSettings mapDefaults;
        // The rarity chart's, which overrides are stored relative to
        Dictionary<ItemType, ItemFrequency> defaultFrequencies = Items.orderedItems.ToDictionary(item => item.itemType, item => ItemRarityChart.GetDefaultFrequency(item.itemType));

        public ItemSwitchMenu(Menu prevMenu, GameModeSettings settings, GameModeSettings mapDefaults) : base(prevMenu, twoLineFooter: true)
        {
            this.settings = settings;
            this.mapDefaults = mapDefaults;
            title = "ITEM SWITCH";
            // Further left than other menus, so long item names fit before the right aligned values
            startPos = new MenuPos(42, 52);
            cursorXOff = 10;
            EnableSaveDiscard(settings);
            BuildMenuOptions();
            UpdateFooter(force: true);
        }

        public override void Update()
        {
            base.Update();
            if (Menu.current == this && Game.input.IsPressed(Control.MenuSelectSecondary)) ToggleAllItems();
            UpdateFooter(force: false);
        }

        bool showingAllItemsOn;
        void UpdateFooter(bool force)
        {
            bool allItemsOn = IsMoreThanHalfOff();
            if (!force && allItemsOn == showingAllItemsOn) return;
            showingAllItemsOn = allItemsOn;
            SetDefaultFooter($"</>: Change, {Control.MenuSelectSecondary}: All Items {(allItemsOn ? "On" : "Off")},\n{SaveDiscardFooter}");
        }

        bool IsMoreThanHalfOff()
        {
            int off = 0;
            foreach (ItemType itemType in shownItemTypes)
            {
                if (GetFrequency(itemType) == ItemFrequency.Off) off++;
            }
            return off * 2 > shownItemTypes.Count;
        }

        // On puts items that are off back to the map's default (the chart's if the map has it off), keeping other items' frequencies
        void ToggleAllItems()
        {
            bool turnOn = IsMoreThanHalfOff();
            foreach (ItemType itemType in shownItemTypes)
            {
                if (!turnOn) SetFrequency(itemType, ItemFrequency.Off);
                else if (GetFrequency(itemType) == ItemFrequency.Off) SetFrequency(itemType, GetTurnOnFrequency(itemType));
            }
            Game.PlaySound("cursor");
        }

        ItemFrequency GetTurnOnFrequency(ItemType itemType)
        {
            ItemFrequency? mapDefault = mapDefaults.GetItemFrequencyOverride(itemType);
            return mapDefault is ItemFrequency frequency && frequency != ItemFrequency.Off ? frequency : defaultFrequencies[itemType];
        }

        // Forced off: the moon pearl in moon pearl mode, and master swords unless randomized, since Default's come only from the pedestal
        bool IsHidden(ItemType itemType)
        {
            return (settings.moonPearlMode && itemType == ItemType.moonPearl) ||
                (settings.masterSwordMode != MasterSwordMode.Randomized && ItemRarityChart.IsMasterSword(itemType));
        }

        void BuildMenuOptions()
        {
            menuOptions.Clear();
            shownItemTypes.Clear();
            foreach (Item item in Items.GetPoolItems(settings))
            {
                ItemType itemType = item.itemType;
                if (IsHidden(itemType)) continue;
                shownItemTypes.Add(itemType);
                ItemFrequency mapDefaultFrequency = mapDefaults.GetItemFrequencyOverride(itemType) ?? defaultFrequencies[itemType];
                menuOptions.Add(new ItemIconListMenuOption(item, item.name, ItemFrequencyOptions, () => ItemFrequencyOrder.IndexOf(GetFrequency(itemType)), (index) => SetFrequency(itemType, ItemFrequencyOrder[index]), wrap: true)
                {
                    isModified = () => GetFrequency(itemType) != mapDefaultFrequency,
                    getValueColor = () => GetFrequency(itemType) == ItemFrequency.Off ? OffColor : InventoryMenu.GetFrequencyColor(GetFrequency(itemType))
                });
            }

            SetSmallMenuOptionsText();
            ySpacing = ItemIconListMenuOption.RowHeight;
            maxVisibleOptions = MaxVisibleItems;
        }

        ItemFrequency GetFrequency(ItemType itemType)
        {
            return settings.GetItemFrequencyOverride(itemType) ?? defaultFrequencies[itemType];
        }

        // Only differences from the default chart are stored, so picking the default again removes the override
        void SetFrequency(ItemType itemType, ItemFrequency frequency)
        {
            settings.SetItemFrequencyOverride(itemType, frequency == defaultFrequencies[itemType] ? null : frequency);
        }
    }

    // Small text after the item's HUD icon drawn at half size, with the value right aligned. Rows without an item have no icon and start at the left
    public class ItemIconListMenuOption : ListMenuOption
    {
        const float IconScale = 0.5f;
        const int IconSize = 8;
        const int IconGap = 2;
        public const int RowHeight = IconSize + 2;
        const int ValueRightX = 230;
        Item? item;
        public Func<SFML.Graphics.Color?>? getValueColor;

        public ItemIconListMenuOption(Item? item, string text, List<string> options, Func<int> getIndex, Action<int> setIndex, bool wrap = false, bool disabled = false) :
            base(text, options, getIndex, setIndex, wrap, disabled)
        {
            this.item = item;
            fontType = FontType.Small;
        }

        public override void Render(Drawer drawer, int x, int y)
        {
            int textX = x;
            if (item != null)
            {
                Assets.GetSprite("hud_item").Render(drawer, x + (IconSize / 2), y + (IconSize / 2) - 1, item.hudSpriteIndex, ZIndex.UIGlobal, IconScale, IconScale);
                textX += IconSize + IconGap;
            }
            drawer.DrawText(text, textX, y, fontType: fontType, color: disabled ? DisabledColor : textColor);
            drawer.DrawText(listOptions[getIndex()], ValueRightX, y, alignX: AlignX.Right, fontType: fontType, color: disabled ? DisabledColor : getValueColor?.Invoke());
        }
    }

    public class PickupSwitchMenu : Menu
    {
        GameModeSettings settings;
        GameModeSettings mapDefaults;

        public PickupSwitchMenu(Menu prevMenu, GameModeSettings settings, GameModeSettings mapDefaults) : base(prevMenu)
        {
            this.settings = settings;
            this.mapDefaults = mapDefaults;
            title = "PICKUP SWITCH";
            ySpacing = 17;
            SetDefaultFooter($"</>: Change, {SaveDiscardFooter}");
            EnableSaveDiscard(settings);

            foreach ((PickupType pickupType, string name) in PickupRarityChart.switchablePickups)
            {
                ItemFrequency mapDefaultFrequency = GetFrequency(mapDefaults, pickupType);
                menuOptions.Add(new ListMenuOption(name + ": ", ItemSwitchMenu.FrequencyOptions, () => (int)GetFrequency(settings, pickupType), (index) => SetFrequency(pickupType, (ItemFrequency)index), wrap: true)
                {
                    isModified = () => GetFrequency(settings, pickupType) != mapDefaultFrequency
                });
            }
        }

        static ItemFrequency GetFrequency(GameModeSettings settings, PickupType pickupType)
        {
            return settings.GetPickupFrequencyOverride(pickupType) ?? PickupRarityChart.GetDefaultFrequency(pickupType);
        }

        // Only differences from the default chart are stored, so picking the default again removes the override
        void SetFrequency(PickupType pickupType, ItemFrequency frequency)
        {
            settings.SetPickupFrequencyOverride(pickupType, frequency == PickupRarityChart.GetDefaultFrequency(pickupType) ? null : frequency);
        }
    }
}
