using SFML.Graphics;
using System.Text;
using Image = SFML.Graphics.Image;
using Color = SFML.Graphics.Color;
using SFML.Audio;
using Shared;
using SkinConversion;

namespace Royale2D
{
    public static class Assets
    {
#if DEBUG
        public static readonly FolderPath assetPath = PathConstants.FromAppFolder("../../../../../../assets");
        public static readonly FolderPath skinWorkspacePath = PathConstants.FromAppFolder("../../../../../../asset_workspaces/skin_workspace");
#else
        public static readonly FolderPath assetPath = new FolderPath("./assets");
#endif

        const string CustomAssetsFolderName = "custom_assets";

        // Player added assets, in the game output folder so they survive updates. Any asset here replaces the main assets one with the same name.
        // Set once at startup, since the game output folder can change later (fresh install save location prompt) while the checksums are computed off the main thread
        public static FolderPath customAssetPath { get; private set; } = null!;

        // Waits until the player has picked where game output goes, so a fresh install doesn't leave one behind in the application folder.
        // Not being able to create it (i.e. a read only game folder) is fine, it's only there to show players where custom assets go
        public static void CreateCustomAssetsFolderIfMissing()
        {
            if (!PathConstants.isGameOutputFolderChosen) return;
            FolderPath customAssetPath = PathConstants.gameOutputFolderPath.AppendFolder(CustomAssetsFolderName);
            try
            {
                customAssetPath.AppendFolder("maps").AppendFile("readme.txt").CreateIfNotExists("Put custom maps here. See modding page in help guide.");
                customAssetPath.AppendFolder("skins").AppendFile("readme.txt").CreateIfNotExists("Put custom skins here. See modding page in help guide.");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // name is what identifies the asset, i.e. a sprite or sound name. typeFolderPath is the folder of its asset type (i.e. sprites) it was found in
        readonly record struct AssetFile(FilePath filePath, FolderPath typeFolderPath, string name);

        static string GetFileNameNoExt(FilePath filePath, FolderPath typeFolderPath) => filePath.fileNameNoExt;

        // The files of an asset type from custom assets, then from main assets unless a custom asset already has that name
        static List<AssetFile> GetAssetFiles(string typeFolderName, bool recursive, Func<FilePath, FolderPath, string> getName, params string[] extensions)
        {
            List<AssetFile> assetFiles = GetFolderAssetFiles(customAssetPath.AppendFolder(typeFolderName), recursive, getName, extensions);
            HashSet<string> customNames = assetFiles.Select(assetFile => assetFile.name).ToHashSet();
            foreach (AssetFile assetFile in GetFolderAssetFiles(assetPath.AppendFolder(typeFolderName), recursive, getName, extensions))
            {
                if (!customNames.Contains(assetFile.name)) assetFiles.Add(assetFile);
            }
            return assetFiles;
        }

        static List<AssetFile> GetFolderAssetFiles(FolderPath typeFolderPath, bool recursive, Func<FilePath, FolderPath, string> getName, params string[] extensions)
        {
            // Sprites, spritesheets and map files can be encoded exports, see ExportedFile. Their readers below go through ExportedFile too
            List<AssetFile> assetFiles = ExportedFile.GetFiles(typeFolderPath, recursive, extensions).Select(filePath => new AssetFile(filePath, typeFolderPath, getName(filePath, typeFolderPath))).ToList();

            // Which duplicate wins would depend on file system order, which differs between OSes, so online players could load different sprites
            Dictionary<string, AssetFile> nameToFile = [];
            foreach (AssetFile assetFile in assetFiles)
            {
                if (nameToFile.TryGetValue(assetFile.name, out AssetFile existing))
                {
                    throw new FatalMessageException($"Two asset files are both named \"{assetFile.name}\":\n{existing.filePath.fullPath}\n{assetFile.filePath.fullPath}\nRename or remove one of them.");
                }
                nameToFile[assetFile.name] = assetFile;
            }
            return assetFiles;
        }

        // Same as GetAssetFiles but for asset types where each asset is a folder (i.e. maps), named by its folder name
        static List<FolderPath> GetAssetFolders(string typeFolderName)
        {
            List<FolderPath> folders = [];
            HashSet<string> names = [];
            foreach (FolderPath typeFolderPath in new[] { customAssetPath.AppendFolder(typeFolderName), assetPath.AppendFolder(typeFolderName) })
            {
                if (!typeFolderPath.Exists()) continue;
                foreach (FolderPath folder in typeFolderPath.GetFolders())
                {
                    if (names.Add(folder.folderName)) folders.Add(folder);
                }
            }
            return folders;
        }

        // For a single asset file looked up by path, i.e. the window icon
        public static FilePath GetAssetFilePath(string relativeFilePath)
        {
            FilePath customFilePath = customAssetPath.AppendFile(relativeFilePath);
            return customFilePath.Exists() ? customFilePath : assetPath.AppendFile(relativeFilePath);
        }

        public static Dictionary<string, Texture> textures = new Dictionary<string, Texture>();
        public static Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        public static Dictionary<string, MapWorkspace> maps = new Dictionary<string, MapWorkspace>();

        // Cached since assets don't change while the game runs. Precomputed in the background at startup (see PrecomputeChecksumsInBackground).
        // Locked since that and online create/join run off the main thread
        static readonly Dictionary<string, string> mapChecksums = new Dictionary<string, string>();
        static string? spritesChecksum;
        static readonly object checksumLock = new object();

        public static string GetMapChecksum(string mapName)
        {
            lock (checksumLock)
            {
                if (!mapChecksums.TryGetValue(mapName, out string? checksum))
                {
                    if (!maps.TryGetValue(mapName, out MapWorkspace? map))
                    {
                        throw new Exception("Map not found: " + mapName);
                    }
                    checksum = map.GetChecksum();
                    mapChecksums[mapName] = checksum;
                }
                return checksum;
            }
        }

        public static string GetSpritesChecksum()
        {
            lock (checksumLock)
            {
                // Covers the sprite JSONs only (frames, durations, hitboxes, etc), since spritesheet images don't affect gameplay. Includes custom sprites
                spritesChecksum ??= WorkspaceChecksum.Compute(loadedSpriteFiles
                    .Select(spriteFile => (spriteFile.filePath.GetRelativeFilePath(spriteFile.typeFolderPath).fullPath, spriteFile.filePath)).ToList());
                return spritesChecksum;
            }
        }
        // Private so nothing can index them directly: a shader can be missing (unsupported, disabled or failed to compile). Use GetShader/GetShaderInstance
        static Dictionary<string, Shader> shaders = new Dictionary<string, Shader>();
        static Dictionary<string, ShaderInstance> shaderInstances = new Dictionary<string, ShaderInstance>();
        static Dictionary<string, string> shaderCodes = new Dictionary<string, string>();
        public static bool anyShaderFailedToCompile;
        public static Dictionary<string, Gui> guis = new Dictionary<string, Gui>();
        public static Dictionary<string, SoundBuffer> soundBuffers = new Dictionary<string, SoundBuffer>();
        public static Dictionary<string, Sound> sounds = new Dictionary<string, Sound>();
        // The default character's voices, i.e. hurt. Most voices have none and are silent unless a skin has them
        public static readonly VoiceSet defaultVoices = new();
        public static Dictionary<string, MusicData> musicDatas = new Dictionary<string, MusicData>();
        public static Dictionary<string, BitmapFont> bitmapFonts = new Dictionary<string, BitmapFont>();

        private static Sprite? _emptySprite;
        public static Sprite emptySprite
        {
            get
            {
                if (_emptySprite == null)
                {
                    var emptyFrame = new Frame(new IntRect(0, 0, 8, 8), 4, IntPoint.Zero, "");
                    emptyFrame.texture = new Texture(8, 8);
                    _emptySprite = new Sprite([emptyFrame], "");
                    _emptySprite.Init("empty");
                }
                return _emptySprite;
            }
        }

        public static Sprite GetSprite(string spriteName)
        {
            return sprites.TryGetValue(spriteName, out Sprite? sprite) ? sprite : emptySprite;
        }

        public static Sound GetSound(string soundName)
        {
            if (!sounds.ContainsKey(soundName))
            {
                return sounds["empty"];
            }
            return sounds[soundName];
        }

        public static SoundBuffer GetSoundBuffer(string soundBufferName)
        {
            if (!soundBuffers.ContainsKey(soundBufferName))
            {
                return soundBuffers["empty"];
            }
            return soundBuffers[soundBufferName];
        }

        // A skin name is its folder name. The empty string always means the default skin, which is what Options, SyncedPlayerData, bots and replays store when no skin was chosen
        public const string DefaultSkinName = "";
        const string DefaultSkinSpritesheetName = "char";

        public static List<string> skins = new List<string>();
        public static Dictionary<string, Skin> skinsByName = new Dictionary<string, Skin>();
        public static Skin defaultSkin = null!;   // Always set by LoadSkins during startup

        // Never returns null or throws: an unknown (or null) skin name resolves to the default skin
        public static Skin GetSkin(string? skinName)
        {
            if (skinName != null && skinsByName.TryGetValue(skinName, out Skin? skin))
            {
                return skin;
            }
            return defaultSkin;
        }

        // Called as each match's world is created, with every skin it starts with. Loading and unloading in one place means a skin is never
        // unloaded while a world draws with it, and the last match's skins stay loaded until the next one. Menus only use skin previews,
        // and only skin voice file names
        public static void LoadMatchSkins(IEnumerable<string> skinNames)
        {
            HashSet<Skin> matchSkins = skinNames.Select(GetCharacterSkin).ToHashSet();
            foreach (Skin skin in skinsByName.Values)
            {
                if (!matchSkins.Contains(skin)) skin.Unload();
            }
            foreach (Skin skin in matchSkins)
            {
                _ = skin.texture;
                if (Options.main.skinVoices) skin.voices.Load();
            }
        }

        // For in match characters. Menus that browse skins use GetSkin so they still show the real ones
        public static Skin GetCharacterSkin(string? skinName)
        {
            return Debug.main?.disableSkins == true ? defaultSkin : GetSkin(skinName);
        }

        // Bots use the default skin this percent of the time, otherwise a random non-default one. Gladiator picks from all skins evenly instead
        const int BotDefaultSkinPercent = 33;
        const int BotSkinSeedSalt = 0x5EED5;

        // Online bots are created separately on every client, so bot skins come from the shared match seed to look the same for everyone
        public static NetcodeSafeRng CreateBotSkinRng(int matchSeed)
        {
            return new NetcodeSafeRng(matchSeed ^ BotSkinSeedSalt);
        }

        public static string GetRandomBotSkinName(NetcodeSafeRng botSkinRng, bool isGladiator)
        {
            if (isGladiator) return botSkinPool[botSkinRng.RandomRange(0, botSkinPool.Count - 1)];

            bool hasNonDefaultSkins = botSkinPool.Count > 1;
            if (!hasNonDefaultSkins || botSkinRng.RandomRange(0, 99) < BotDefaultSkinPercent)
            {
                return DefaultSkinName;
            }

            return botSkinPool[botSkinRng.RandomRange(1, botSkinPool.Count - 1)];
        }

        // Built-in skin names only, sorted and listed even with skins disabled, so every client on the same version picks the same bot skins.
        // Custom skins would shift the indexes on one machine only
        static List<string> botSkinPool = [];

        static void LoadBotSkinPool()
        {
            botSkinPool = [DefaultSkinName];
            FolderPath builtInSkinsFolderPath = assetPath.AppendFolder("skins");
            if (!builtInSkinsFolderPath.Exists()) return;

            List<string> names = builtInSkinsFolderPath.GetFolders().Select(folder => folder.folderName).ToList();
            names.Sort(string.CompareOrdinal);
            botSkinPool.AddRange(names);
        }

        public static void Init()
        {
            customAssetPath = PathConstants.gameOutputFolderPath.AppendFolder(CustomAssetsFolderName);
            CreateCustomAssetsFolderIfMissing();
            CheckExportedAssetsExist();
            LoadImages();
            LoadSprites();
            LoadSkins();
            LoadMaps();
            PrecomputeChecksumsInBackground();
            LoadBitmapFonts();
            LoadGuis();
            LoadSounds();
            LoadMusics();
            LoadShaders();
        }

        // Sprites, spritesheets and maps aren't checked in, they come from the editors' exports. Without them the game would crash later with a confusing error
        static void CheckExportedAssetsExist()
        {
            List<string> missing = [];
            foreach (string typeFolderName in new[] { SpriteWorkspace.SpriteFolderName, SpriteWorkspace.SpritesheetFolderName })
            {
                if (ExportedFile.GetFiles(assetPath.AppendFolder(typeFolderName), true, "json", "png").Count == 0) missing.Add(typeFolderName);
            }
            FolderPath mapsFolderPath = assetPath.AppendFolder("maps");
            if (!mapsFolderPath.Exists() || !mapsFolderPath.GetFolders().Any(folder => ExportedFile.Exists(folder.AppendFile("map.json")))) missing.Add("maps");
            if (missing.Count == 0) return;

            string missingList = string.Join(", ", missing);
#if DEBUG
            throw new FatalMessageException($"No exported {missingList} found in '{assetPath.fullPath}'.\n\n" +
                "These aren't checked in. Export the sprites from the sprite editor (into assets) and each map from the map editor (into assets/maps/<map name>) first, then run the game again.");
#else
            throw new FatalMessageException($"Game files are missing ({missingList} in '{assetPath.fullPath}'). Try reinstalling the game.");
#endif
        }

        // Hashing every map and the sprites takes a noticeable moment, so it's done off the main thread at startup instead of
        // freezing the first lobby map switch or replay open. Anything asking before a checksum is ready waits on the lock
        static void PrecomputeChecksumsInBackground()
        {
            List<string> mapNames = maps.Keys.ToList();
            Task.Run(() =>
            {
                try
                {
                    GetSpritesChecksum();
                    foreach (string mapName in mapNames)
                    {
                        GetMapChecksum(mapName);
                    }
                }
                catch (Exception ex)
                {
                    // Not fatal here: the same error resurfaces where the checksum is actually needed
                    Logger.LogRelease("Failed to precompute asset checksums: " + ex.Message);
                }
            });
        }

        public static void LoadMusics()
        {
            // Same name MusicData gives, without the volume and loop point suffixes
            static string GetMusicName(FilePath filePath, FolderPath _) => AudioFileName.StripVolume(filePath.fileNameNoExt, out float _).Split('.')[0];
            foreach (AssetFile musicFile in GetAssetFiles("music", false, GetMusicName, "ogg", "mp3"))
            {
                if (customAssetPath.ContainsOrEquals(musicFile.typeFolderPath)) AudioFileVolume.CheckPlayable(musicFile.filePath);
                var musicData = new MusicData(musicFile.filePath);
                musicDatas[musicData.name] = musicData;
            }
        }

        public static string? ResolveMusicName(string musicName)
        {
            return musicDatas.ContainsKey(musicName) ? musicName : null;
        }

        // Music names that come from map data (section default, entrance override, music zones) should go through this so the map's own
        // version is used if it has one. Keeps any ".volume" suffix
        public static string GetMapMusicName(string rawMusicName)
        {
            string musicName = rawMusicName.Split('.')[0];
            return musicDatas.ContainsKey(MapAssetPrefix + musicName) ? MapAssetPrefix + rawMusicName : rawMusicName;
        }

        public static void LoadSounds()
        {
            static string GetSoundName(FilePath filePath, FolderPath _) => AudioFileName.StripVolume(filePath.fileNameNoExt, out float _);
            foreach (AssetFile soundFile in GetAssetFiles("sounds", false, GetSoundName, "wav", "ogg"))
            {
                FilePath soundFilePath = soundFile.filePath;
                string baseFileName = AudioFileName.StripVolume(soundFilePath.fileNameNoExt, out float volume);
                SoundBuffer soundBuffer = AudioFileVolume.LoadSoundBuffer(soundFilePath.fullPath, volume);
                soundBuffers[baseFileName] = soundBuffer;
                Sound sound = new Sound(soundBuffer);
                sounds[baseFileName] = sound;
            }
            defaultVoices.AddFiles(GetAssetFiles("voices", false, GetSoundName, "wav", "ogg").Select(voiceFile => voiceFile.filePath));
            defaultVoices.Load();
        }

        public static void LoadGuis()
        {
            foreach (AssetFile guiFile in GetAssetFiles("gui", false, GetFileNameNoExt, "xml"))
            {
                guis[guiFile.name] = Gui.FromFile(guiFile.filePath.fullPath);
            }
            HudLayouts.Load(GetHudLayoutFiles(assetPath), GetHudLayoutFiles(customAssetPath));

            static Dictionary<string, FilePath> GetHudLayoutFiles(FolderPath baseFolderPath)
            {
                FolderPath folderPath = baseFolderPath.AppendFolder("gui").AppendFolder("huds");
                return GetFolderAssetFiles(folderPath, false, GetFileNameNoExt, "xml").ToDictionary(file => file.name, file => file.filePath);
            }
        }

        public static void LoadImages()
        {
            foreach (AssetFile imageFile in GetAssetFiles("images", true, GetFileNameNoExt, "png"))
            {
                AddTexture(imageFile.name, imageFile.filePath);
            }
        }

        // From a plain or encoded PNG (see ExportedFile)
        public static Texture LoadTexture(FilePath filePath)
        {
            try
            {
                using Image image = new(ExportedFile.ReadAllBytes(filePath));
                return new Texture(image);
            }
            catch (SFML.LoadingFailedException)
            {
                throw new FatalMessageException($"Image '{filePath.fullPath}' couldn't be loaded. It isn't a valid PNG, or it's too big for your graphics card.");
            }
        }

        // Images and spritesheets share one set of names, so a custom file can clash with an asset of the other type
        static void AddTexture(string textureName, FilePath filePath)
        {
            if (textures.ContainsKey(textureName))
            {
                throw new FatalMessageException($"'{filePath.fullPath}' can't be loaded since another image or spritesheet is already named '{textureName}'. Rename one of them");
            }
            textures.Add(textureName, LoadTexture(filePath));
        }

        // Named by the path in the spritesheets folder without extension, since that's how sprites reference their spritesheet (see GetSpritesheetTexture)
        static string GetSpritesheetName(FilePath filePath, FolderPath typeFolderPath) => filePath.GetRelativeFilePath(typeFolderPath).fullPathNoExt;

        // Kept so the sprites checksum covers exactly the files that were loaded, even if custom_assets changes after
        static List<AssetFile> loadedSpriteFiles = [];

        public static void LoadSprites()
        {
            loadedSpriteFiles = GetAssetFiles(SpriteWorkspace.SpriteFolderName, true, GetFileNameNoExt, "json");
            LoadSpriteFiles(GetAssetFiles(SpriteWorkspace.SpritesheetFolderName, true, GetSpritesheetName, "png"), loadedSpriteFiles, "");
        }

        // Prefixes the sprite and texture keys of the current map's sprites, minimap, etc. Removed by UnloadMapAssets when the match ends
        public const string MapAssetPrefix = "map:";

        // Set while loading prefixed sprites so their spritesheet references resolve to the prefixed textures (see GetSpritesheetTexture)
        static string spritesheetKeyPrefix = "";

        static void LoadSpriteFiles(List<AssetFile> spritesheetFiles, List<AssetFile> spriteFiles, string keyPrefix)
        {
            foreach (AssetFile spritesheetFile in spritesheetFiles)
            {
                AddTexture(keyPrefix + spritesheetFile.name, spritesheetFile.filePath);
            }

            spritesheetKeyPrefix = keyPrefix;
            try
            {
                foreach (AssetFile spriteFile in spriteFiles)
                {
                    Sprite sprite = ExportedFile.DeserializeJson<Sprite>(spriteFile.filePath);
                    sprite.Init(keyPrefix + spriteFile.name);
                    sprites[sprite.name] = sprite;
                }
            }
            finally
            {
                spritesheetKeyPrefix = "";
            }
        }

        // Prefixed sheets first, so map sprites can still reference global sheets (i.e. drawboxes)
        public static Texture GetSpritesheetTexture(string spritesheetName)
        {
            string textureName = Path.ChangeExtension(SharedHelpers.NormalizePath(spritesheetName), null);
            if (spritesheetKeyPrefix != "" && textures.TryGetValue(spritesheetKeyPrefix + textureName, out Texture? prefixedTexture))
            {
                return prefixedTexture;
            }
            return textures[textureName];
        }

        static List<FilePath> GetMapMusicFiles(MapWorkspace map) => map.musicFolderPath.GetFiles(false, "ogg", "mp3");

        public static void LoadMapAssets(MapWorkspace map)
        {
            UnloadMapAssets();
            if (map.spritesFolderPath.Exists())
            {
                LoadSpriteFiles(
                    GetFolderAssetFiles(map.baseFolderPath.AppendFolder(SpriteWorkspace.SpritesheetFolderName), true, GetSpritesheetName, "png"),
                    GetFolderAssetFiles(map.spritesFolderPath, true, GetFileNameNoExt, "json"),
                    MapAssetPrefix);
            }
            foreach (FilePath musicFilePath in GetMapMusicFiles(map))
            {
                var musicData = new MusicData(musicFilePath);
                musicData.name = MapAssetPrefix + musicData.name;
                musicDatas[musicData.name] = musicData;
            }
        }

        public static void UnloadMapAssets()
        {
            foreach (string key in sprites.Keys.Where(k => k.StartsWith(MapAssetPrefix)).ToList())
            {
                sprites.Remove(key);
            }
            foreach (string key in textures.Keys.Where(k => k.StartsWith(MapAssetPrefix)).ToList())
            {
                textures[key].Dispose();
                textures.Remove(key);
            }
            foreach (string key in musicDatas.Keys.Where(k => k.StartsWith(MapAssetPrefix)).ToList())
            {
                musicDatas.Remove(key);
            }
            MusicManager.main.StopIfUnloaded();
            tileSpriteNameCache.Clear();
        }

        // Sprite names that come from map data (tile clumps, NPCs, etc) should go through this so the map's own version is used if it has one
        public static string GetMapSpriteName(string spriteName)
        {
            string mapSpriteName = StringConcatCache.Get(MapAssetPrefix, spriteName);
            return sprites.ContainsKey(mapSpriteName) ? mapSpriteName : spriteName;
        }

        static readonly Dictionary<string, string[]> tileSpriteNameCache = new();

        // For tile driven sprites like wade_water: the tile's numbered variant (see TileData.spriteVariant) if one exists, then the map's version if it has one.
        // Cached so per-frame callers don't allocate
        public static string GetTileSpriteName(string baseSpriteName, TileData? tile)
        {
            int variant = tile?.spriteVariant ?? 0;
            if (!tileSpriteNameCache.TryGetValue(baseSpriteName, out string[]? names))
            {
                names = new string[10];
                tileSpriteNameCache[baseSpriteName] = names;
            }

            if (names[variant] == null)
            {
                string variantName = baseSpriteName + variant;
                bool hasVariant = variant != 0 && (sprites.ContainsKey(variantName) || sprites.ContainsKey(MapAssetPrefix + variantName));
                names[variant] = GetMapSpriteName(hasVariant ? variantName : baseSpriteName);
            }
            return names[variant];
        }

        // The parts of a skin's spritesheet kept loaded for menus, see Skin.GetPreviewRects
        public static List<PreviewRect> skinPreviewRects = [];

        public static void LoadSkins()
        {
            skinPreviewRects = Skin.GetPreviewRects(textures[DefaultSkinSpritesheetName].Size);
            // The default skin is the character spritesheet loaded in LoadSprites, so it reuses that texture. It is always listed first
            defaultSkin = new Skin(DefaultSkinName, "Link (Default)", "Link", textures[DefaultSkinSpritesheetName]);
            skins.Add(defaultSkin.name);
            skinsByName.Add(defaultSkin.name, defaultSkin);
            LoadBotSkinPool();

            // GetSkin falls back to the default skin for any unknown name. Options.main.skin is left alone so the saved choice returns when skins are re-enabled
            if (Options.main.disableSkins)
            {
                return;
            }

            // Each skin is a folder holding the skin (see SkinLoader), an optional skin.json and an optional voices folder
            List<FolderPath> skinFolderPaths = GetAssetFolders("skins");
#if DEBUG
            if (Debug.main?.showRejectedSkins == true)
            {
                HashSet<string> loadedNames = skinFolderPaths.Select(folder => folder.folderName).ToHashSet();
                skinFolderPaths.AddRange(skinWorkspacePath.AppendFolder("skins").GetFolders()
                    .Where(folder => !loadedNames.Contains(folder.folderName)));
            }
#endif
            skinFolderPaths.Sort((a, b) => string.CompareOrdinal(a.folderName, b.folderName));

            SkinLoader.LoadSkinPreviews(skinFolderPaths, skinPreviewRects, (folderPath, preview, zsprDisplayName) =>
            {
                FilePath skinDataFilePath = folderPath.AppendFile("skin.json");
                string skinName = folderPath.folderName;
                if (skinName == DefaultSkinName || textures.ContainsKey(skinName))
                {
                    throw new FatalMessageException($"Skin folder '{folderPath.fullPath}' has a reserved name or the same name as an existing texture. Note '{DefaultSkinSpritesheetName}' is reserved for the default skin's spritesheet");
                }

                SkinDataModel? skinData = null;
                try
                {
                    if (skinDataFilePath.Exists()) skinData = skinDataFilePath.DeserializeJson<SkinDataModel>();
                }
                catch (System.Text.Json.JsonException e)
                {
                    throw new FatalMessageException($"Skin '{skinDataFilePath.fullPath}' isn't valid JSON: {e.Message}");
                }

                // A skin.json name wins, then the .zspr's own name, then the folder name
                string displayName = skinData?.name ?? "";
                if (!displayName.IsSet()) displayName = zsprDisplayName;
                if (!displayName.IsSet()) displayName = skinName;

                // Without a skin.json shortName, the display name cut to fit
                string shortName = skinData?.shortName ?? "";
                if (shortName.Length > NetcodeConfig.MaxPlayerNameLength)
                {
                    throw new FatalMessageException($"Skin '{skinDataFilePath.fullPath}' has a shortName longer than {NetcodeConfig.MaxPlayerNameLength} characters: '{shortName}'");
                }
                if (!shortName.IsSet())
                {
                    shortName = displayName.Length > NetcodeConfig.MaxPlayerNameLength ? displayName.Substring(0, NetcodeConfig.MaxPlayerNameLength).TrimEnd() : displayName;
                }

                Skin skin = new Skin(skinName, displayName, shortName, folderPath, preview);
                skin.tags = skinData?.tags ?? [];
                FolderPath voicesFolderPath = folderPath.AppendFolder("voices");
#if DEBUG
                // Straight from the workspace, so voice edits there show up on the next launch without a skin export
                FolderPath workspaceVoicesFolderPath = skinWorkspacePath.AppendFolder("skin_voices").AppendFolder(skinName);
                if (workspaceVoicesFolderPath.Exists()) voicesFolderPath = workspaceVoicesFolderPath;
#endif
                SkinVoicesFile voicesFile = SkinVoicesFile.Read(voicesFolderPath, out string voicesFileError) ?? throw new FatalMessageException(voicesFileError);
                skin.voicesSkinName = voicesFile.skinName;
                skin.voices.AddFiles(SkinVoicesFile.GetVoiceFiles(voicesFolderPath));
                if (customAssetPath.ContainsOrEquals(folderPath)) skin.voices.CheckPlayable();
                skin.voices.ShareSounds(voicesFile.soundNamesByVoice);
                skins.Add(skin.name);
                skinsByName.Add(skin.name, skin);
            });

            // After every skin is loaded, since a skin can borrow from one later in the list
            foreach (Skin skin in skinsByName.Values.Where(skin => skin.voicesSkinName.IsSet()))
            {
                if (!skinsByName.TryGetValue(skin.voicesSkinName, out Skin? voicesSkin))
                {
                    throw new FatalMessageException($"Skin '{skin.name}' takes its voices from skin '{skin.voicesSkinName}' (in its voices.txt), which isn't a skin folder name");
                }
                if (voicesSkin.voicesSkinName.IsSet())
                {
                    throw new FatalMessageException($"Skin '{skin.name}' takes its voices from skin '{voicesSkin.name}' (in its voices.txt), which takes its own from another skin. Point it straight at a skin with its own voices");
                }
                skin.voices.AddMissing(voicesSkin.voices);
            }

            if (Options.main.skin == null || !skinsByName.ContainsKey(Options.main.skin))
            {
                Options.main.skin = DefaultSkinName;
            }

            if (Debug.main?.startSkin is string startSkin)
            {
                if (!skinsByName.ContainsKey(startSkin)) throw new Exception($"Debug startSkin '{startSkin}' isn't a loaded skin's folder name");
                Options.main.skin = startSkin;
            }

            SetSkinPrimaryTags();
        }

        const int MinSkinTagGroupSize = 5;

        // Tags are compared case-insensitively since skin.json files aren't consistent (i.e. both "female" and "Female")
        static void SetSkinPrimaryTags()
        {
            Dictionary<string, int> tagCounts = new(StringComparer.OrdinalIgnoreCase);
            foreach (Skin skin in skinsByName.Values)
            {
                foreach (string tag in skin.tags.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    tagCounts[tag] = tagCounts.GetValueOrDefault(tag) + 1;
                }
            }

            // The smallest group of at least MinSkinTagGroupSize keeps groups specific without leaving tiny ones. If none of a skin's tags
            // are that common, its most common tag is used
            foreach (Skin skin in skinsByName.Values)
            {
                skin.primaryTag = skin.tags
                    .Where(tag => tagCounts[tag] >= MinSkinTagGroupSize)
                    .OrderBy(tag => tagCounts[tag])
                    .ThenBy(tag => tag, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault()
                    ?? skin.tags
                    .OrderByDescending(tag => tagCounts[tag])
                    .ThenBy(tag => tag, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
            }
        }

        public static void LoadMaps()
        {
            foreach (FolderPath mapFolderPath in GetAssetFolders("maps"))
            {
                MapWorkspace mapWorkspace = new MapWorkspace(mapFolderPath.fullPath);
                CheckIsMapFolder(mapWorkspace);
                CheckMapExportedEditorVersion(mapWorkspace);
                CheckMapHasMinimaps(mapWorkspace);
                foreach (FilePath musicFilePath in GetMapMusicFiles(mapWorkspace)) AudioFileVolume.CheckPlayable(musicFilePath);
                maps[mapWorkspace.name] = mapWorkspace;
                // Map sprites load with the match, so check for duplicate names now to error on launch rather than mid match load
                if (mapWorkspace.spritesFolderPath.Exists())
                {
                    GetFolderAssetFiles(mapWorkspace.baseFolderPath.AppendFolder(SpriteWorkspace.SpritesheetFolderName), true, GetSpritesheetName, "png");
                    GetFolderAssetFiles(mapWorkspace.spritesFolderPath, true, GetFileNameNoExt, "json");
                }
            }
        }

        static void CheckIsMapFolder(MapWorkspace mapWorkspace)
        {
            if (ExportedFile.Exists(mapWorkspace.mapFilePath)) return;

            throw new FatalMessageException($"The folder '{mapWorkspace.baseFolderPath.fullPath}' isn't a map, since it has no {MapWorkspace.MapFileName}. " +
                "Every folder in 'maps' must be an exported map. If a map was exported or copied into 'maps' itself, move it into its own folder there, or remove it.");
        }

        // Menus show the minimap as a map preview, so it's checked here rather than when a match loads
        static void CheckMapHasMinimaps(MapWorkspace mapWorkspace)
        {
            FilePath[] minimapFilePaths = [mapWorkspace.minimapFilePath, mapWorkspace.minimapImageFilePath, mapWorkspace.minimapSmallFilePath, mapWorkspace.minimapSmallImageFilePath];
            if (minimapFilePaths.All(ExportedFile.Exists)) return;

            throw new FatalMessageException($"Map '{mapWorkspace.displayName}' in '{mapWorkspace.baseFolderPath.fullPath}' is missing its minimaps, which every map needs. " +
                "Run the gmm script on it in the map editor and re-export it, or remove it if it's a downloaded custom map.");
        }

        // An editor MAJOR bump means existing exports need re-exporting, see documentation/versioning.md
        static void CheckMapExportedEditorVersion(MapWorkspace mapWorkspace)
        {
            string? exportedVersion = mapWorkspace.mapModel.exportedEditorVersion;
            string currentMajor = Versions.EditorVersion.Split('.')[0];
            if (exportedVersion != null && exportedVersion.Split('.')[0] == currentMajor) return;

            string exportedWith = exportedVersion == null ? "an older map editor" : $"map editor {exportedVersion}";
            throw new FatalMessageException($"Map '{mapWorkspace.displayName}' in '{mapWorkspace.baseFolderPath.fullPath}' was exported with {exportedWith}, " +
                $"which this version of the game can't load. Re-export it with map editor {currentMajor}.x, or remove it if it's a downloaded custom map.");
        }

        // INVARIANT: maps without a master sword pedestal are never Default, whatever map.json says, or it would silently leave them
        // with no master sword at all. Menus don't offer it for these maps, so every path that picks settings for a map must come through here
        public static Shared.GameModeSettings GetDefaultGameModeSettings(string mapName, bool isOnline)
        {
            Shared.GameModeSettings settings = maps[mapName].mapModel.GetDefaultGameModeSettings(isOnline);
            FixMasterSwordModeForMap(mapName, settings);
            return settings;
        }

        public static void FixMasterSwordModeForMap(string mapName, Shared.GameModeSettings settings)
        {
            if (!HasMasterSwordPedestal(mapName) && settings.masterSwordMode == Shared.MasterSwordMode.Default) settings.masterSwordMode = Shared.MasterSwordMode.Randomized;
        }

        static Dictionary<(string mapName, bool isOnline), Shared.GameModeSettings> defaultGameModeSettingsCache = new();
        // Cached so menus can check this every frame
        public static bool IsDefaultCustomSettings(string mapName, bool isOnline, Shared.GameModeSettings settings)
        {
            if (!defaultGameModeSettingsCache.TryGetValue((mapName, isOnline), out Shared.GameModeSettings? defaults))
            {
                defaults = GetDefaultGameModeSettings(mapName, isOnline);
                defaultGameModeSettingsCache[(mapName, isOnline)] = defaults;
            }
            return settings.ValueEquals(defaults);
        }

        // Maps of a game mode share one entry in Options.lastCustomSettings, so tuned settings aren't lost on switching maps. The exception is
        // settings whose default on the map isn't the game mode's usual one (i.e. dark world's moon pearl mode). Those are part of the map's
        // identity, so they're neither taken from nor saved to the shared entry, and the map has its own entry for them.
        // Gladiator keeps offline and online apart since their defaults differ. Training (offline only) is kept apart from real matches, so
        // experimenting in it doesn't change the next real match. Presets carry settings between them
        static string GetSharedCustomSettingsKey(string mapName, bool isOnline, bool isTraining)
        {
            return GetSharedCustomSettingsKey(maps[mapName].mapModel.gameMode, isOnline, isTraining);
        }

        static string GetSharedCustomSettingsKey(Shared.GameModeType gameMode, bool isOnline, bool isTraining)
        {
            bool isGladiator = gameMode == Shared.GameModeType.Gladiator;
            if (isTraining) return isGladiator ? "@training-gladiator" : "@training-battleroyale";
            if (!isGladiator) return "@battleroyale";
            return isOnline ? "@gladiator-online" : "@gladiator";
        }

        static string GetMapCustomSettingsKey(string mapName, bool isTraining) => isTraining ? "@training:" + mapName : mapName;

        // The defaults of a map of this game mode with none of its own
        static Shared.GameModeSettings GetUsualGameModeSettings(Shared.GameModeType gameMode, bool isOnline)
        {
            Shared.GameModeSettings settings = new Shared.MapModel { gameMode = gameMode }.GetDefaultGameModeSettings(isOnline);
            // Arenas normally have no master sword pedestal
            if (gameMode == Shared.GameModeType.Gladiator) settings.masterSwordMode = Shared.MasterSwordMode.Randomized;
            return settings;
        }

        // The last saved custom settings for the map, or its defaults if there are none
        public static Shared.GameModeSettings GetLastGameModeSettings(string mapName, bool isOnline, bool isTraining = false)
        {
            Shared.GameModeSettings defaults = GetDefaultGameModeSettings(mapName, isOnline);
            Shared.GameModeSettings usualDefaults = GetUsualGameModeSettings(maps[mapName].mapModel.gameMode, isOnline);
            Dictionary<string, Shared.GameModeSettings> saved = Options.main.lastCustomSettings;

            Shared.GameModeSettings settings = saved.GetValueOrDefault(GetSharedCustomSettingsKey(mapName, isOnline, isTraining), defaults).Clone();
            settings.CopyFieldsDiffering(saved.GetValueOrDefault(GetMapCustomSettingsKey(mapName, isTraining), defaults), defaults, usualDefaults);
            settings.Normalize();
            FixMasterSwordModeForMap(mapName, settings);
            return settings;
        }

        public static void SaveLastGameModeSettings(string mapName, bool isOnline, bool isTraining, Shared.GameModeSettings settings)
        {
            Shared.GameModeSettings defaults = GetDefaultGameModeSettings(mapName, isOnline);
            Shared.GameModeSettings usualDefaults = GetUsualGameModeSettings(maps[mapName].mapModel.gameMode, isOnline);
            Dictionary<string, Shared.GameModeSettings> saved = Options.main.lastCustomSettings;

            string sharedKey = GetSharedCustomSettingsKey(mapName, isOnline, isTraining);
            Shared.GameModeSettings sharedSettings = settings.Clone();
            sharedSettings.CopyFieldsDiffering(saved.GetValueOrDefault(sharedKey, usualDefaults), defaults, usualDefaults);
            saved[sharedKey] = sharedSettings;

            // Not kept if it matches the defaults, so later changes to the map's defaults reach the player
            string mapKey = GetMapCustomSettingsKey(mapName, isTraining);
            Shared.GameModeSettings mapSettings = defaults.Clone();
            mapSettings.CopyFieldsDiffering(settings, defaults, usualDefaults);
            if (mapSettings.ValueEquals(defaults)) saved.Remove(mapKey);
            else saved[mapKey] = mapSettings;

            Options.main.SaveToFile();
        }

        // Every game mode, offline and online. Training's settings are kept apart, so they're left alone
        public static void DisableRollInAllLastGameModeSettings()
        {
            Dictionary<string, Shared.GameModeSettings> saved = Options.main.lastCustomSettings;
            foreach (Shared.GameModeType gameMode in Enum.GetValues<Shared.GameModeType>())
            {
                foreach (bool isOnline in new[] { false, true })
                {
                    string sharedKey = GetSharedCustomSettingsKey(gameMode, isOnline, isTraining: false);
                    if (!saved.TryGetValue(sharedKey, out Shared.GameModeSettings? settings))
                    {
                        settings = GetUsualGameModeSettings(gameMode, isOnline);
                        saved[sharedKey] = settings;
                    }
                    settings.disableRoll = true;
                }
            }
            Options.main.SaveToFile();
        }

        // Other maps keep their own entries
        public static void ResetLastGameModeSettings(string mapName, bool isOnline, bool isTraining)
        {
            Options.main.lastCustomSettings.Remove(GetSharedCustomSettingsKey(mapName, isOnline, isTraining));
            Options.main.lastCustomSettings.Remove(GetMapCustomSettingsKey(mapName, isTraining));
            Options.main.SaveToFile();
        }

        static Dictionary<string, bool> mapHasMasterSwordPedestal = new();
        public static bool HasMasterSwordPedestal(string mapName)
        {
            if (!mapHasMasterSwordPedestal.TryGetValue(mapName, out bool hasPedestal))
            {
                hasPedestal = maps[mapName].HasInstanceType(InstanceType.MasterSwordWoods);
                mapHasMasterSwordPedestal[mapName] = hasPedestal;
            }
            return hasPedestal;
        }

        public static void LoadBitmapFonts()
        {
            foreach (AssetFile bitmapFontFile in GetAssetFiles("bitmap_fonts", false, GetFileNameNoExt, "json"))
            {
                bitmapFonts[bitmapFontFile.name] = ExportedFile.DeserializeJson<BitmapFont>(bitmapFontFile.filePath);
            }
            BitmapFont menuFont = bitmapFonts["menu"];
            const string SmallTextureName = "font_menu_black_outline";
            textures[SmallTextureName] = CreateBlackOutlineTexture(menuFont.texture);
            bitmapFonts["small_sharp"] = menuFont.CreateScaled(0.5f, SmallTextureName);
        }

        // The menu font's navy outline is baked into its texture
        static Texture CreateBlackOutlineTexture(Texture fontTexture)
        {
            Color navy = new(0, 0, 112);
            using Image image = fontTexture.CopyToImage();
            for (uint y = 0; y < image.Size.Y; y++)
            {
                for (uint x = 0; x < image.Size.X; x++)
                {
                    if (image.GetPixel(x, y) == navy) image.SetPixel(x, y, Color.Black);
                }
            }
            return new Texture(image);
        }

        public static Color ConvertStringToColor(string colorString)
        {
            if (colorString.StartsWith("#"))
            {
                colorString = colorString.Substring(1);
            }

            if (colorString.Length != 6)
            {
                throw new ArgumentException("Invalid color string format. It should be in the format #RRGGBB or RRGGBB.");
            }

            byte r = byte.Parse(colorString.Substring(0, 2), System.Globalization.NumberStyles.HexNumber);
            byte g = byte.Parse(colorString.Substring(2, 2), System.Globalization.NumberStyles.HexNumber);
            byte b = byte.Parse(colorString.Substring(4, 2), System.Globalization.NumberStyles.HexNumber);

            return new Color(r, g, b);
        }

        // Shaders are only loaded when the system supports them and the player hasn't disabled them (applies from the next launch). Otherwise every shader lookup returns null
        public static void LoadShaders()
        {
            if (!Game.shadersSupported)
            {
                return;
            }

            if (AreShadersDisabled())
            {
                return;
            }

            foreach (AssetFile shaderFile in GetAssetFiles("shaders", false, GetFileNameNoExt, "frag"))
            {
                string shaderContents = File.ReadAllText(shaderFile.filePath.fullPath);
                string shaderName = shaderFile.name;

                shaderCodes[shaderName] = shaderContents;

                try
                {
                    Shader shader = CreateShader(shaderName);
                    shaders[shaderName] = shader;
                    shaderInstances[shaderName] = new ShaderInstance(shader);
                }
                catch (Exception ex)
                {
                    shaders.Remove(shaderName);
                    shaderInstances.Remove(shaderName);
                    anyShaderFailedToCompile = true;
                    Logger.LogRelease($"Shader '{shaderName}' failed to compile and will be skipped: {ex.Message}");
                }
            }
        }

        // By the player's option or the debug override
        public static bool AreShadersDisabled()
        {
            return Options.main.disableShaders || Debug.main?.disableShaders == true;
        }

        // Very slow, only do once on startup
        public static Shader CreateShader(string shaderName)
        {
            string shaderCode = shaderCodes[shaderName];

            var result = CreateShaderHelper(shaderCode, "");
            if (result != null) return result;

            throw new Exception("The shader did not compile");
        }

        // Very slow, only do once on startup
        public static Shader? CreateShaderHelper(string shaderCode, string header)
        {
            if (!string.IsNullOrEmpty(header)) header += Environment.NewLine;
            byte[] byteArray = Encoding.ASCII.GetBytes(header + shaderCode);
            MemoryStream stream = new MemoryStream(byteArray);
            try
            {
                return new Shader(null, null, stream);
            }
            catch
            {
                stream.Dispose();
                return null;
            }
        }

        // Null if shaders are unsupported or disabled, or this shader failed to compile. Callers must handle null by drawing without it
        public static Shader? GetShader(string shaderName)
        {
            return shaders.GetValueOrDefault(shaderName);
        }

        // The shared instance for this shader (its uniforms are shared too). Null under the same conditions as GetShader
        public static ShaderInstance? GetShaderInstance(string shaderName)
        {
            return shaderInstances.GetValueOrDefault(shaderName);
        }

        // Fast way to get a new shader instance that remembers SetUniform state while reusing the same base underlying shader. Null under the same conditions as GetShader
        public static ShaderInstance? CreateShaderInstance(string shaderName)
        {
            Shader? shader = GetShader(shaderName);
            return shader == null ? null : new ShaderInstance(shader);
        }
    }
}
