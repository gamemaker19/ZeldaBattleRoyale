using Editor;
using Pathfinding;
using Shared;
using System.Drawing;

namespace MapEditor;

public enum ExportOption
{
    NoTileset,
    All
};

public partial class Exporter
{
    State state;

    const int NavLinkTilePathMaxVisitedTiles = 1024;

    Dictionary<int, int> tileIdToTileAboveId = new();
    public int maxImageSize = 1024;
    public MapWorkspace workspace => state.workspace;

    public MapWorkspace exportWorkspace;

    ExportOption exportOption;

    public Exporter(State state, string exportFolderPath, ExportOption exportOption)
    {
        this.state = state;
        this.exportOption = exportOption;
        exportWorkspace = new MapWorkspace(exportFolderPath);
    }

    public static string? GetExportFolderNameError(string workspacePath, string exportPath)
    {
        string? notFullPathError = ExportFolderGuard.GetNotFullPathError(exportPath);
        if (notFullPathError != null) return notFullPathError;

#if DEBUG
        string expectedExportFolderName = ExportFolderGuard.GetMapExportFolderName(workspacePath);
        string exportFolderName = ExportFolderGuard.GetFolderName(exportPath);
        if (exportFolderName.Equals(expectedExportFolderName, StringComparison.OrdinalIgnoreCase)) return null;

        return $"Export folder name \"{exportFolderName}\" doesn't match workspace \"{ExportFolderGuard.GetFolderName(workspacePath)}\". Expected a folder named \"{expectedExportFolderName}\".";
#else
        // Players can export a map under any name, i.e. a copy of an official map
        return null;
#endif
    }

    // Folders a map export wipes and rewrites, mapped to their export kind
    public static Dictionary<FolderPath, string> GetOwnedFolders(MapWorkspace exportWorkspace)
    {
        return new()
        {
            [exportWorkspace.tilesetFolderPath] = MapWorkspace.TilesetFolderName,
            [exportWorkspace.minimapFolderPath] = MapWorkspace.MinimapFolderName,
            [exportWorkspace.musicFolderPath] = MapWorkspace.MusicFolderName,
            [exportWorkspace.mapSectionFolderPath] = MapWorkspace.MapSectionFolderName,
        };
    }

    // The workspace's own folders, which an export must never wipe
    public static List<FolderPath> GetWorkspaceDataFolders(MapWorkspace workspace)
    {
        return [workspace.tilesetFolderPath, workspace.mapSectionFolderPath, workspace.scratchSectionFolderPath,
            workspace.minimapFolderPath, workspace.musicFolderPath, workspace.spritesFolderPath];
    }

    public bool Export()
    {
        bool exportTileset = exportOption == ExportOption.All;

        //state.AutoGenerateNavMeshNodes(false);

        List<MapSectionModel> clonedMapSections = GetMapSectionsForExport();

        if (!EntranceLinkData.FromModels(clonedMapSections).Validate())
        {
            return false;
        }

        // Re-read since map.json is hand-edited and may have changed since the editor opened
        MapModel mapModel = new();
        if (workspace.mapFilePath.Exists())
        {
            try
            {
                mapModel = JsonHelpers.DeserializeJsonFile<MapModel>(workspace.mapFilePath);
            }
            catch (Exception ex)
            {
                Prompt.ShowError($"Export aborted. Could not read {workspace.mapFilePath.fullPath}:\n{ex.Message}");
                return false;
            }
        }

        // Checked before validation and the nav mesh build so a bad folder is refused right away. A kept tileset isn't cleared, only
        // written into, so it needs no sentinel
        Dictionary<FolderPath, string> foldersToClear = GetOwnedFolders(exportWorkspace);
        if (!exportTileset) foldersToClear.Remove(exportWorkspace.tilesetFolderPath);
        if (!ExportFolderGuard.CanClear(exportWorkspace.baseFolderPath, workspace.baseFolderPath, GetWorkspaceDataFolders(workspace), foldersToClear))
        {
            return false;
        }

        if (!exportTileset && !ExportedFile.Exists(exportWorkspace.tilesetFilePath))
        {
            Prompt.ShowError($"This export keeps the existing tileset, but there isn't one at\n{exportWorkspace.tilesetFilePath.fullPath}\n\nExport with the tileset first.");
            return false;
        }

        GameModeType gameMode = mapModel.gameMode;

        // Gladiator has no battle bus, so drop tiles are optional. Without them, the flute just doesn't work there
        if (!ValidateMinimaps(clonedMapSections) ||
            (gameMode != GameModeType.Gladiator && !ValidateDropData(clonedMapSections)) ||
            !ValidateGameMode(clonedMapSections, mapModel) ||
            !ValidateStormConfigs(mapModel) ||
            !ValidateIndoorMappings(clonedMapSections) ||
            !ValidateZones(clonedMapSections) ||
            !ValidateMusicKeys(clonedMapSections) ||
            !ValidateWhirlpools(clonedMapSections) ||
            !ValidateMapSprites(clonedMapSections) ||
            !ValidateItemInstances(clonedMapSections) ||
            !ValidateTileClumpProperties() ||
            !ValidateNumberedLedges(clonedMapSections) ||
            !ValidateAutogenNavNodeTargets())
        {
            return false;
        }

        WarnUnmappedIndoorSections(clonedMapSections);

        // Build the nav mesh before writing anything so a pathfinding failure can't leave a partial export on disk.
        // It must also run before tile processing so link paths use the same tile grid as the nav mesh scripts.
        if (!TryGetNavMeshForExport(clonedMapSections, out NavMeshModel navMesh))
        {
            return false;
        }

        if (navMesh.nodes.Count == 0)
        {
            Prompt.ShowScrollableMessage("Warning (exporting anyway): this map has no nav mesh. All game modes require one, even Gladiator, or else bots won't work.", "Nav mesh warning");
        }

        exportWorkspace.SaveNavMesh(navMesh);

        Tileset clonedTileset = CloneTileSetForExport();
        ProcessTilesForExport(clonedMapSections, clonedTileset);

        // Folders the export owns are cleared first so files removed from the workspace don't linger. Anything else in the
        // export folder (i.e. the map's sprites and spritesheets) is left alone. A no-tileset export keeps the existing tileset
        FolderPath source = workspace.baseFolderPath;
        if (exportTileset)
        {
            ExportFolder.Clear(exportWorkspace.tilesetFolderPath, MapWorkspace.TilesetFolderName, source);
        }
        exportWorkspace.SaveTileAnimations(state.tileAnimationSC.ToModel());
        exportWorkspace.SaveTileClumps(state.tileClumpSC.ToModel());
        ExportFolder.Clear(exportWorkspace.minimapFolderPath, MapWorkspace.MinimapFolderName, source);
        // Gladiator maps can have no minimaps, and git doesn't keep an empty minimaps folder
        if (state.workspace.minimapFolderPath.Exists())
        {
            state.workspace.minimapFolderPath.CopyTo(exportWorkspace.minimapFolderPath);
        }
        JsonHelpers.SerializeToJsonFile(exportWorkspace.mapFilePath, mapModel with { exportedEditorVersion = Versions.EditorVersion });

        bool hasMusic = state.workspace.musicFolderPath.Exists();
        ExportFolder.Clear(exportWorkspace.musicFolderPath, MapWorkspace.MusicFolderName, source, recreate: hasMusic);
        if (hasMusic)
        {
            state.workspace.musicFolderPath.CopyTo(exportWorkspace.musicFolderPath);
        }

        ExportFolder.Clear(exportWorkspace.mapSectionFolderPath, MapWorkspace.MapSectionFolderName, source);

        // Save the map sections to disk

        foreach (MapSectionModel mapSection in clonedMapSections)
        {
            exportWorkspace.SaveMapSection(mapSection with
            {
                navMesh = null,
                dropData = mapSection.dropData?.Normalized() ?? DropData.New()
            });
        }

        // Save the tileset png to disk

        if (exportTileset)
        {
            // For some reason this causes bugs sometimes. Investigate if want to bring it back.
            // RemoveScratchOnlyTiles(clonedTileset);

            Dictionary<string, ExportedPixelRect> hashToExportedFrames = new();
            foreach (Tile tile in clonedTileset.GetAllTiles())
            {
                if (!hashToExportedFrames.ContainsKey(tile.hash))
                {
                    Drawer drawer = clonedTileset.GetDrawerFromTileHash(tile.hash);
                    hashToExportedFrames[tile.hash] = new ExportedPixelRect(drawer, tile.hash);
                }
            }

            // The engine draws each map layer from a single tileset texture
            ImagePacker imagePacker = new(exportWorkspace.tilesetFolderPath, "packaged", maxImageSize);
            imagePacker.PackExportImages(hashToExportedFrames.Values.ToList(), true, false, requireSingleSpritesheet: true, padding: 0);

            foreach (Tile tile in clonedTileset.GetAllTiles())
            {
                ExportedPixelRect exportedFrame = hashToExportedFrames[tile.hash];
                MyRect rect = exportedFrame.newRect!.Value;
                tile.imageTopLeftPos = new MyPoint(rect.x1, rect.y1);
                tile.imageFileName = imagePacker.GetExportImageFileName(exportedFrame.newSpritesheetNum);
            }

            foreach (Tile tile in clonedTileset.idToTile.Values)
            {
                // Game engine doesn't use tile hash and it's a big field. Clear out so it won't be in json export.
                tile.hash = "";
            }

            // Save the tileset to disk (must be done after packing the tileset image) 

            exportWorkspace.SaveTileset(clonedTileset.idToTile);
        }

        // Everything above writes plain files. They're encoded last so players mod the workspace instead (see ExportedFile).
        // Covers the files a kept tileset was just given too. The map's sprites are encoded by the sprite editor's export
        ExportedFile.EncodeInPlace(exportWorkspace.navMeshFilePath);
        ExportedFile.EncodeInPlace(exportWorkspace.mapFilePath);
        ExportedFile.EncodeFolderInPlace(exportWorkspace.tilesetFolderPath);
        ExportedFile.EncodeFolderInPlace(exportWorkspace.minimapFolderPath);
        ExportedFile.EncodeFolderInPlace(exportWorkspace.mapSectionFolderPath);

        return true;
    }

    // Mirrors engine-side checks in World and Minimap so a bad minimap config fails at export instead of at match start
    bool ValidateMinimaps(List<MapSectionModel> mapSections)
    {
        MapSectionModel? mainSection = mapSections.FirstOrDefault(s => s.name == "main");
        if (mainSection == null)
        {
            Prompt.ShowError("No map section called \"main\". The engine requires one for the minimap and drop.");
            return false;
        }

        int mapWidth = mainSection.colCount * 8;
        int mapHeight = mainSection.rowCount * 8;
        List<string> errors = [];

        ValidateMinimap(workspace.minimapFilePath, workspace.minimapImageFilePath, mapWidth, mapHeight, errors);
        if (ValidateMinimap(workspace.minimapSmallFilePath, workspace.minimapSmallImageFilePath, mapWidth, mapHeight, errors) is (int w, int h)
            && (w != 75 || h != 75))
        {
            errors.Add($"{workspace.minimapSmallImageFilePath.fullPath}: image must be 75x75 pixels after overrideScale, but is {w}x{h}.");
        }

        if (errors.Count > 0)
        {
            Prompt.ShowScrollableMessage("Export aborted. Minimap errors:\n" + string.Join("\n", errors), "Error");
            return false;
        }
        return true;
    }

    // Without any drop tiles the battle bus and flute bird have nowhere to land, which crashes the engine when a bot picks a drop
    // target. Doesn't replicate the engine's full landability check (i.e. tiles covered by a roof), only catches the empty case.
    bool ValidateDropData(List<MapSectionModel> mapSections)
    {
        bool hasDropTiles = mapSections.Any(s => (s.name == "main" || s.mainSectionChildPos != null) && s.dropData?.dropTileCoordHashes?.Count > 0);
        if (!hasDropTiles)
        {
            Prompt.ShowError("Export aborted. The \"main\" section has no drop tiles, so the battle bus and flute bird have nowhere to land. " +
                "Place DropFloodFillMarkers and run the apd script to generate them.");
            return false;
        }
        return true;
    }

    bool ValidateGameMode(List<MapSectionModel> mapSections, MapModel mapModel)
    {
        if (mapModel.gameMode != GameModeType.Gladiator) return true;

        List<string> errors = [];
        List<string> extraSectionNames = mapSections.Where(s => s.name != "main").Select(s => s.name).ToList();
        if (extraSectionNames.Count > 0)
        {
            errors.Add("Gladiator maps can only have a \"main\" section. Extra sections: " + string.Join(", ", extraSectionNames));
        }

        List<InstanceModel> spawnPoints = mapSections.FirstOrDefault(s => s.name == "main")?.instances
            .Where(i => i.instanceType == InstanceTypes.SpawnPoint.name).ToList() ?? [];
        if (spawnPoints.Count == 0)
        {
            errors.Add($"Gladiator maps need {InstanceTypes.SpawnPoint.name} instances in \"main\".");
        }
        foreach (string duplicateName in spawnPoints.GroupBy(i => i.name).Where(g => g.Count() > 1).Select(g => g.Key))
        {
            errors.Add($"More than one {InstanceTypes.SpawnPoint.name} is named \"{duplicateName}\".");
        }
        foreach (InstanceModel spawnPoint in spawnPoints.Where(i => !SpawnConfigs.IsValidDirection(i.properties)))
        {
            errors.Add($"{InstanceTypes.SpawnPoint.name} \"{spawnPoint.name}\" has direction \"{spawnPoint.properties}\". Use {string.Join("/", SpawnConfigs.Directions)} or leave it blank for down.");
        }
        errors.AddRange(GetSpawnConfigErrors(mapModel.spawnConfigs ?? [], spawnPoints.Select(i => i.name).ToHashSet()));

        if (errors.Count > 0)
        {
            Prompt.ShowScrollableMessage("Export aborted. Gladiator errors:\n" + string.Join("\n", errors), "Error");
            return false;
        }
        return true;
    }

    // Matches fall back to the Default preset, and the engine throws at match start without one
    bool ValidateStormConfigs(MapModel mapModel)
    {
        List<string> errors = StormConfig.GetErrors(mapModel.stormConfigs ?? []);
        if (errors.Count > 0)
        {
            Prompt.ShowScrollableMessage("Export aborted. Storm preset errors (set them in Map Properties):\n" + string.Join("\n", errors), "Error");
            return false;
        }
        return true;
    }

    bool ValidateZones(List<MapSectionModel> mapSections)
    {
        List<string> errors = [];
        foreach (MapSectionModel mapSection in mapSections)
        {
            foreach (ZoneModel zone in mapSection.zones.Where(z => z.zoneType == ZoneTypes.Upgrade.name && !SpawnConfigs.Directions.Contains(z.properties?.Trim() ?? "")))
            {
                string direction = zone.properties.IsSet() ? $"direction \"{zone.properties}\"" : "no direction";
                errors.Add($"Upgrade zone \"{zone.name}\" in \"{mapSection.name}\" has {direction}. Use {string.Join("/", SpawnConfigs.Directions)}.");
            }
            foreach (ZoneModel zone in mapSection.zones.Where(z => z.zoneType == ZoneTypes.NoScroll.name && NoScrollZoneProperties.TryParse(z.properties) == null))
            {
                errors.Add($"NoScroll zone \"{zone.name}\" in \"{mapSection.name}\" has properties \"{zone.properties}\". Use a whole number of at least {NoScrollZoneProperties.DefaultMaxViewW} (the widest view it applies in), or leave it blank for {NoScrollZoneProperties.DefaultMaxViewW}.");
            }
        }

        if (errors.Count > 0)
        {
            Prompt.ShowScrollableMessage("Export aborted. Zone errors:\n" + string.Join("\n", errors), "Error");
            return false;
        }
        return true;
    }

    // A bad volume would crash the game once the music plays. Whether the track exists isn't checked, since the export can't know the game's own
    bool ValidateMusicKeys(List<MapSectionModel> mapSections)
    {
        List<string> errors = [];
        foreach (MapSectionModel mapSection in mapSections)
        {
            if (!IsValidMusicKey(mapSection.defaultMusicName)) errors.Add($"Section \"{mapSection.name}\" has Music Key \"{mapSection.defaultMusicName}\".");
            foreach (ZoneModel zone in mapSection.zones.Where(z => z.zoneType == ZoneTypes.MusicChange.name && !IsValidMusicKey(z.name)))
            {
                errors.Add($"MusicChange zone in \"{mapSection.name}\" is named \"{zone.name}\".");
            }
        }

        if (errors.Count > 0)
        {
            Prompt.ShowScrollableMessage("Export aborted. Music errors (use a track's name, optionally with a volume from 0 to 100, i.e. kakariko or kakariko.50):\n" + string.Join("\n", errors), "Error");
            return false;
        }
        return true;
    }

    static bool IsValidMusicKey(string? musicKey)
    {
        string[] pieces = (musicKey ?? "").Split('.');
        return pieces.Length == 1 || (pieces.Length == 2 && int.TryParse(pieces[1], out int volume) && volume is >= 0 and <= 100);
    }

    // The engine crashes at match start otherwise
    bool ValidateWhirlpools(List<MapSectionModel> mapSections)
    {
        List<string> errors = [];
        foreach (MapSectionModel mapSection in mapSections)
        {
            var groups = mapSection.instances.Where(i => i.instanceType == InstanceTypes.Whirlpool.name).GroupBy(i => i.name);
            foreach (var group in groups.Where(g => g.Count() != 2))
            {
                errors.Add($"Section \"{mapSection.name}\" has {group.Count()} {InstanceTypes.Whirlpool.name} instances named \"{group.Key}\", needs exactly 2.");
            }
        }

        if (errors.Count > 0)
        {
            Prompt.ShowScrollableMessage("Export aborted. Whirlpool errors:\n" + string.Join("\n", errors), "Error");
            return false;
        }
        return true;
    }

    // Only checks the properties format. Whether the sprite exists isn't checked, since the export can't know every folder the game loads sprites from
    bool ValidateMapSprites(List<MapSectionModel> mapSections)
    {
        List<string> errors = [];
        foreach (MapSectionModel mapSection in mapSections)
        {
            foreach (InstanceModel instance in mapSection.instances.Where(i => i.instanceType == InstanceTypes.MapSprite.name))
            {
                MapSpriteProperties? properties = MapSpriteProperties.TryParse(instance.properties);
                if (properties == null)
                {
                    errors.Add($"{InstanceTypes.MapSprite.name} \"{instance.name}\" in \"{mapSection.name}\" has properties \"{instance.properties}\". Use <sprite name>[,<z order>], with z order {string.Join("/", MapSpriteProperties.ZNames)}.");
                }
            }
        }

        if (errors.Count > 0)
        {
            Prompt.ShowScrollableMessage("Export aborted. Map sprite errors:\n" + string.Join("\n", errors), "Error");
            return false;
        }
        return true;
    }

    // Field items, curated shop items and npcs, which the game would otherwise silently skip, and world numbers, which would crash the match load
    bool ValidateItemInstances(List<MapSectionModel> mapSections)
    {
        List<string> errors = [];
        foreach (MapSectionModel mapSection in mapSections)
        {
            foreach (InstanceModel instance in mapSection.instances)
            {
                string error = "";
                if (instance.instanceType == InstanceTypes.FieldItem.name) FieldItemProperties.TryParse(instance.properties, out error);
                else if (instance.instanceType == InstanceTypes.ShopItem.name && instance.properties.IsSet()) ShopItemProperties.TryParse(instance.properties, out error);
                else if (instance.instanceType == InstanceTypes.Npc.name) NpcProperties.TryParse(instance.properties, out error);
                else if (instance.instanceType == InstanceTypes.WorldNumber.name && !int.TryParse(instance.properties, out _)) error = $"\"{instance.properties}\" isn't a whole number";

                if (error != "")
                {
                    errors.Add($"{instance.instanceType} \"{instance.name}\" in \"{mapSection.name}\": {error}.");
                }
            }
        }

        if (errors.Count > 0)
        {
            Prompt.ShowScrollableMessage("Export aborted. Instance property errors:\n" + string.Join("\n", errors), "Error");
            return false;
        }
        return true;
    }

    // A line without =, or a bad damager or heavy value, would crash the match load. An unknown name would be silently ignored
    bool ValidateTileClumpProperties()
    {
        List<string> errors = [];
        foreach (TileClump tileClump in state.tileClumpSC.tileClumps)
        {
            foreach (string line in tileClump.properties.Split(["\r\n", "\n", "\r"], StringSplitOptions.RemoveEmptyEntries))
            {
                string[] pieces = line.Split('=');
                string? error = pieces.Length != 2
                    ? "should be a name and value separated by one =, i.e. liftsprite=bush"
                    : pieces[0] switch
                    {
                        "liftsprite" or "breaksprite" => null,
                        "damager" => Enum.IsDefined(typeof(DamagerType), pieces[1]) ? null : $"\"{pieces[1]}\" isn't a damager, i.e. bush or rockBigGray (uppercase and lowercase matter)",
                        "heavy" => bool.TryParse(pieces[1], out _) ? null : "should be true or false",
                        _ => $"\"{pieces[0]}\" isn't a property. Use liftsprite, breaksprite, damager or heavy, with no spaces around the =",
                    };
                if (error != null) errors.Add($"Tile clump \"{tileClump.name}\", line \"{line}\": {error}.");
            }
        }

        if (errors.Count > 0)
        {
            Prompt.ShowScrollableMessage("Export aborted. Tile clump property errors:\n" + string.Join("\n", errors), "Error");
            return false;
        }
        return true;
    }

    // A ledge with a number tag jumps exactly that many tiles, so its landing must be clear. Checked in the ledge tile's own column (or row),
    // where a body pushed flush against it lands (see LedgeJumpState)
    bool ValidateNumberedLedges(List<MapSectionModel> mapSections)
    {
        List<string> errors = [];
        HashSet<int> reportedTileIds = [];
        Dictionary<int, string[]> tagsByTileId = [];
        foreach (MapSectionModel mapSection in mapSections)
        {
            int[,] tileIdGrid = mapSection.layers[mapSection.baseLayerIndex].tileGrid;
            for (int i = 0; i < tileIdGrid.GetLength(0); i++)
            {
                for (int j = 0; j < tileIdGrid.GetLength(1); j++)
                {
                    int tileId = tileIdGrid[i, j];
                    if (!tagsByTileId.TryGetValue(tileId, out string[]? tags))
                    {
                        tags = Tile.ParseTagsCsv(state.tileset.GetTileById(tileId).tags);
                        tagsByTileId[tileId] = tags;
                    }
                    if (!TileTag.HasLedge(tags)) continue;
                    int? number = TileTag.GetNumber(tags);
                    if (number == null) continue;

                    if (number == 0 || tags.Any(TileTag.DiagonalLedges.Contains))
                    {
                        if (reportedTileIds.Add(tileId))
                        {
                            errors.Add(number == 0
                                ? $"Tile {tileId} is a ledge tagged 0. A ledge's number tag is how many tiles it drops, from 1 to {TileTag.MaxNumber}."
                                : $"Tile {tileId} is a diagonal ledge with a number tag. Only straight ledges take one.");
                        }
                        continue;
                    }

                    int n = number.Value;
                    (int i1, int j1, int i2, int j2) landing =
                        tags.Contains(TileTag.LedgeDown) ? (i + n + 1, j, i + n + 2, j) :
                        tags.Contains(TileTag.LedgeUp) ? (i - n - 3, j, i - n - 1, j) :
                        tags.Contains(TileTag.LedgeRight) ? (i + n, j + n + 1, i + n, j + n + 3) :
                        (i + n, j - n - 3, i + n, j - n - 1);
                    if (IsLandingBlocked(tileIdGrid, landing))
                    {
                        errors.Add($"The ledge at row {i}, col {j} in \"{mapSection.name}\" drops {n} tiles onto a solid tile or off the section.");
                    }
                }
            }
        }

        if (errors.Count > 0)
        {
            Prompt.ShowScrollableMessage("Export aborted. Numbered ledge errors:\n" + string.Join("\n", errors), "Error");
            return false;
        }
        return true;
    }

    // The engine throws on a chest or entrance node whose chest or entrance is gone, i.e. after it was moved, replaced or renamed
    bool ValidateAutogenNavNodeTargets()
    {
        List<string> errors = [];
        foreach (MapSection mapSection in state.mapSectionsSC.mapSections)
        {
            HashSet<GridCoords> chestCoords = state.FindClosedChests(mapSection).Select(chest => chest.coords).ToHashSet();
            HashSet<string> entranceIds = mapSection.instances.OfType<Entrance>().Select(entrance => entrance.GetEntranceId()).ToHashSet();
            foreach (NavMeshNode node in mapSection.navMesh.AllNodes)
            {
                string nodePos = $"row {node.coords.i}, col {node.coords.j} in \"{mapSection.name}\"";
                if (node.type == NavMeshNodeType.Chest && node.chestCoords is GridCoords coords && !chestCoords.Contains(coords))
                {
                    errors.Add($"Chest nav mesh node at {nodePos} points to a chest at row {coords.i}, col {coords.j} that isn't there.");
                }
                else if (node.type == NavMeshNodeType.Entrance && node.entranceName.IsSet() && !entranceIds.Contains(node.entranceName))
                {
                    errors.Add($"Entrance nav mesh node at {nodePos} points to entrance \"{node.entranceName}\", which isn't in that section.");
                }
            }
        }

        if (errors.Count > 0)
        {
            Prompt.ShowScrollableMessage("Export aborted. Nav mesh node errors (run \"aga\" to regenerate the nav mesh):\n" + string.Join("\n", errors), "Error");
            return false;
        }
        return true;
    }

    bool IsLandingBlocked(int[,] tileIdGrid, (int i1, int j1, int i2, int j2) landing)
    {
        if (landing.i1 < 0 || landing.j1 < 0 || landing.i2 >= tileIdGrid.GetLength(0) || landing.j2 >= tileIdGrid.GetLength(1)) return true;
        for (int i = landing.i1; i <= landing.i2; i++)
        {
            for (int j = landing.j1; j <= landing.j2; j++)
            {
                if (state.tileset.GetTileById(tileIdGrid[i, j]).hitboxMode != TileHitboxMode.None) return true;
            }
        }
        return false;
    }

    static List<string> GetSpawnConfigErrors(Dictionary<string, string> spawnConfigs, HashSet<string> spawnPointNames)
    {
        List<string> errors = [];
        foreach (string key in SpawnConfigs.SupportedKeys.Where(key => !spawnConfigs.ContainsKey(key)))
        {
            errors.Add($"map.json spawnConfigs is missing \"{key}\".");
        }
        foreach ((string key, string value) in spawnConfigs)
        {
            if (!SpawnConfigs.SupportedKeys.Contains(key))
            {
                errors.Add($"map.json spawnConfigs has unsupported key \"{key}\". Supported: {string.Join(", ", SpawnConfigs.SupportedKeys)}");
                continue;
            }

            List<string> positionNames = SpawnConfigs.GetPositionNames(value);
            int playerCount = SpawnConfigs.GetTeamSizes(key).Sum();
            if (positionNames.Count != playerCount)
            {
                errors.Add($"spawnConfigs \"{key}\" needs {playerCount} spawn points, but lists {positionNames.Count}.");
            }
            if (positionNames.Distinct().Count() != positionNames.Count)
            {
                errors.Add($"spawnConfigs \"{key}\" lists a spawn point more than once.");
            }
            foreach (string positionName in positionNames.Where(name => !spawnPointNames.Contains(name)))
            {
                errors.Add($"spawnConfigs \"{key}\" uses \"{positionName}\", which isn't a {InstanceTypes.SpawnPoint.name} name in \"main\".");
            }
        }
        return errors;
    }

    // Each section maps to main at most once: by its own child position or by one entrance's rect. The engine
    // crashes at match start otherwise
    bool ValidateIndoorMappings(List<MapSectionModel> mapSections)
    {
        HashSet<string> childSectionNames = mapSections.Where(s => s.mainSectionChildPos != null).Select(s => s.name).ToHashSet();
        List<(string sectionName, string entranceName, string? mappedSectionName, GridRect rect)> mappings = GetIndoorMappings(mapSections);
        Dictionary<string, string> mappedSectionToHolderSection = mappings
            .Where(mapping => mapping.mappedSectionName != null)
            .GroupBy(mapping => mapping.mappedSectionName!)
            .ToDictionary(group => group.Key, group => group.First().sectionName);
        List<string> errors = [];

        foreach (var mapping in mappings)
        {
            if (mapping.rect.i1 > mapping.rect.i2 || mapping.rect.j1 > mapping.rect.j2)
            {
                errors.Add($"Entrance {mapping.entranceName} (in {mapping.sectionName}) has an inverted indoor mapping.");
            }
            if (!SectionReachesMain(mapping.sectionName, childSectionNames, mappedSectionToHolderSection))
            {
                errors.Add($"Entrance {mapping.entranceName} (in {mapping.sectionName}) has an indoor mapping, but its section doesn't map to main.");
            }
        }

        foreach (var group in mappings.GroupBy(mapping => mapping.mappedSectionName))
        {
            string entranceNames = string.Join(", ", group.Select(mapping => $"{mapping.entranceName} (in {mapping.sectionName})"));
            if (group.Key == null)
            {
                errors.Add($"Entrance {entranceNames} has an indoor mapping but doesn't lead to another section.");
            }
            else if (group.Key == "main")
            {
                errors.Add($"Entrance {entranceNames} has an indoor mapping but leads to main.");
            }
            else if (childSectionNames.Contains(group.Key))
            {
                errors.Add($"Entrance {entranceNames} has an indoor mapping for a section that already maps to main by its child position.");
            }
            else if (group.Count() > 1)
            {
                errors.Add($"More than one entrance has an indoor mapping for \"{group.Key}\": {entranceNames}.");
            }
        }

        if (errors.Count > 0)
        {
            Prompt.ShowScrollableMessage("Export aborted. Indoor mapping errors:\n" + string.Join("\n", errors), "Error");
            return false;
        }
        return true;
    }

    static bool SectionReachesMain(string sectionName, HashSet<string> childSectionNames, Dictionary<string, string> mappedSectionToHolderSection)
    {
        HashSet<string> visitedSectionNames = [];
        while (sectionName != "main" && !childSectionNames.Contains(sectionName))
        {
            if (!visitedSectionNames.Add(sectionName) || !mappedSectionToHolderSection.TryGetValue(sectionName, out string? holderSectionName))
            {
                return false;
            }
            sectionName = holderSectionName;
        }
        return true;
    }

    static List<(string sectionName, string entranceName, string? mappedSectionName, GridRect rect)> GetIndoorMappings(List<MapSectionModel> mapSections)
    {
        EntranceLinkData linkData = EntranceLinkData.FromModels(mapSections);
        return mapSections
            .SelectMany(s => s.instances
                .Where(i => i.entranceData?.indoorMappingRect != null)
                .Select(i => (s.name, i.name, linkData.GetLinkedSectionName(i.name, s.name), i.entranceData!.indoorMappingRect!.Value)))
            .ToList();
    }

    // Mirrors how the engine assigns indoorMappingToMain. Unmapped sections get wrong minimap positions and storm visuals
    void WarnUnmappedIndoorSections(List<MapSectionModel> mapSections)
    {
        HashSet<string?> mappedSectionNames = GetIndoorMappings(mapSections).Select(mapping => mapping.mappedSectionName).ToHashSet();

        List<string> unmappedSectionNames = mapSections
            .Where(s => s.name != "main" && s.mainSectionChildPos == null && !mappedSectionNames.Contains(s.name))
            .Select(s => s.name)
            .ToList();

        if (unmappedSectionNames.Count > 0)
        {
            Prompt.ShowScrollableMessage("Warning (exporting anyway): these sections have no indoor mapping:\n" + string.Join("\n", unmappedSectionNames), "Indoor mapping warning");
        }
    }

    // Returns the image size after overrideScale if the files could be read
    (int width, int height)? ValidateMinimap(FilePath jsonPath, FilePath imagePath, int mapWidth, int mapHeight, List<string> errors)
    {
        if (!jsonPath.Exists() || !imagePath.Exists())
        {
            errors.Add($"Missing minimap file(s): {jsonPath.fullPath} / {imagePath.fullPath}. Run the gmm script to generate them.");
            return null;
        }

        MinimapModel bounds = JsonHelpers.DeserializeJsonFile<MinimapModel>(jsonPath);
        int imageWidth, imageHeight;
        using (Image image = Image.FromFile(imagePath.fullPath))
        {
            imageWidth = image.Width;
            imageHeight = image.Height;
        }

        float scaleX = bounds.overrideScaleX != 0 ? bounds.overrideScaleX : 1;
        float scaleY = bounds.overrideScaleY != 0 ? bounds.overrideScaleY : 1;
        int bottomRightX = bounds.bottomRightX != 0 ? bounds.bottomRightX : imageWidth;
        int bottomRightY = bounds.bottomRightY != 0 ? bounds.bottomRightY : imageHeight;

        int startX = (int)(bounds.topLeftX * scaleX);
        int startY = (int)(bounds.topLeftY * scaleY);
        int width = (int)(bottomRightX * scaleX) - startX;
        int height = (int)(bottomRightY * scaleY) - startY;

        float minimapRatio = width / (float)height;
        float mapRatio = mapWidth / (float)mapHeight;
        if (Math.Abs(minimapRatio - mapRatio) >= 0.1f)
        {
            errors.Add($"{jsonPath.fullPath}: start/end x/y do not match minimap ratio. Minimap area is {width}x{height} (ratio {minimapRatio:0.###}) " +
                $"but \"main\" section is {mapWidth}x{mapHeight} px (ratio {mapRatio:0.###}).");
        }

        return ((int)MathF.Round(imageWidth * scaleX), (int)MathF.Round(imageHeight * scaleY));
    }

    bool TryGetNavMeshForExport(List<MapSectionModel> mapSections, out NavMeshModel navMesh)
    {
        List<NavMeshNodeModel> exportedNodes = [];
        Dictionary<(int sectionIndex, int nodeId), int> localNodeToExportedNodeId = [];
        Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> exportedBlockingTileClumpsByLink = [];
        Dictionary<int, List<GridCoords>> exportedTilePathsByLink = [];
        List<ExportedEntranceNavNode> entranceNodes = [];
        List<string> pathfindFailures = [];

        PathfindingDataInitializer.InitTileClumpTypesForNav(state.tileset.idToTile, state.tileClumpSC.ToModel());
        TilePathfinder landNonBlockingPathfinder = state.GetNonBlockingTileClumpPathfinder(false);
        TilePathfinder waterNonBlockingPathfinder = state.GetNonBlockingTileClumpPathfinder(true);
        TilePathfinderNoAllocCache pathfinderCache = new();
        List<GridCoords> path = [];
        List<GridCoords> waterPath = [];

        for (int sectionIndex = 0; sectionIndex < mapSections.Count; sectionIndex++)
        {
            MapSectionModel mapSection = mapSections[sectionIndex];
            if (mapSection.navMesh == null) continue;

            foreach (NavMeshNodeModel node in mapSection.navMesh.nodes)
            {
                int exportedNodeId = exportedNodes.Count;
                localNodeToExportedNodeId[(sectionIndex, node.id)] = exportedNodeId;
                exportedNodes.Add(node with { id = exportedNodeId, neighbors = [], mapSection = mapSection.name });

                if (node.type == NavMeshNodeType.Entrance && node.entranceName.IsSet())
                {
                    string? direction = GetEntranceDirection(mapSection, node.entranceName);
                    entranceNodes.Add(new ExportedEntranceNavNode(exportedNodeId, node.entranceName, direction));
                }
            }
        }

        for (int sectionIndex = 0; sectionIndex < mapSections.Count; sectionIndex++)
        {
            MapSectionModel mapSection = mapSections[sectionIndex];
            if (mapSection.navMesh == null) continue;

            Tile[,] navTileGrid = State.GetTileGrid(mapSection.layers[mapSection.baseLayerIndex].tileGrid, state.tileset);
            TilePathfinder landHazardAvoidingPathfinder = state.GetNonBlockingTileClumpPathfinder(false, avoidHazards: true);
            TilePathfinder waterHazardAvoidingPathfinder = state.GetNonBlockingTileClumpPathfinder(true, avoidHazards: true);
            TilePathfinder? landBlockingTileClumpIgnoringPathfinder = null;
            TilePathfinder? waterBlockingTileClumpIgnoringPathfinder = null;
            foreach (NavMeshNodeModel node in mapSection.navMesh.nodes)
            {
                if (!localNodeToExportedNodeId.TryGetValue((sectionIndex, node.id), out int exportedNodeId)) continue;

                foreach (int neighborId in node.neighbors)
                {
                    if (localNodeToExportedNodeId.TryGetValue((sectionIndex, neighborId), out int exportedNeighborId))
                    {
                        AddNeighbor(exportedNodes[exportedNodeId], exportedNeighborId);

                        NavMeshNodeModel neighbor = exportedNodes[exportedNeighborId];
                        if (NavMeshNodeTypes.IsWhirlpoolJump(node.type, neighbor.type)) continue;
                        bool isDestPitEntrance = neighbor.type == NavMeshNodeType.Entrance
                            && neighbor.entranceName.IsSet()
                            && GetEntranceDirection(mapSection, neighbor.entranceName) == EntranceData.Fall;
                        // Links with blocking tile clump data have no clean path, so export the one through their recorded clumps instead.
                        // Bots only take such links once the clumps are cleared or liftable, which makes that path valid for them.
                        bool touchesWater = State.NavLinkTouchesWater(navTileGrid, node.coords, neighbor.coords);
                        (touchesWater ? waterHazardAvoidingPathfinder : landHazardAvoidingPathfinder)
                            .With(pathfinderCache, isDestPitEntrance)
                            .FindBestPath(path, navTileGrid, node.coords, neighbor.coords, NavLinkTilePathMaxVisitedTiles);
                        // The hazard detour can run past the visited tile cap, so fall back to the plain path
                        if (path.Count == 0)
                        {
                            (touchesWater ? waterNonBlockingPathfinder : landNonBlockingPathfinder)
                                .With(pathfinderCache, isDestPitEntrance)
                                .FindBestPath(path, navTileGrid, node.coords, neighbor.coords, NavLinkTilePathMaxVisitedTiles);
                        }
                        bool hasBlockingTileClumps = HasBlockingTileClumps(mapSection.navMesh, node.id, neighborId);
                        if (path.Count == 0 && hasBlockingTileClumps)
                        {
                            int[,] baseTileIdGrid = mapSection.layers[mapSection.baseLayerIndex].tileGrid;
                            TilePathfinder blockingTileClumpIgnoringPathfinder = touchesWater
                                ? waterBlockingTileClumpIgnoringPathfinder ??= state.CreateMatchedTileClumpIgnoringPathfinderForGrid(baseTileIdGrid, true)
                                : landBlockingTileClumpIgnoringPathfinder ??= state.CreateMatchedTileClumpIgnoringPathfinderForGrid(baseTileIdGrid, false);
                            blockingTileClumpIgnoringPathfinder
                                .With(pathfinderCache, isDestPitEntrance)
                                .FindBestPath(path, navTileGrid, node.coords, neighbor.coords, NavLinkTilePathMaxVisitedTiles);
                        }
                        if (path.Count == 0)
                        {
                            string reason = hasBlockingTileClumps ? "no path even through blocking tile clumps" : "no path without blocking tile clumps, and link has no blocking tile clump data";
                            if (!touchesWater)
                            {
                                TilePathfinder waterPathfinder = hasBlockingTileClumps
                                    ? waterBlockingTileClumpIgnoringPathfinder ??= state.CreateMatchedTileClumpIgnoringPathfinderForGrid(mapSection.layers[mapSection.baseLayerIndex].tileGrid, true)
                                    : waterNonBlockingPathfinder;
                                waterPathfinder
                                    .With(pathfinderCache, isDestPitEntrance)
                                    .FindBestPath(waterPath, navTileGrid, node.coords, neighbor.coords, NavLinkTilePathMaxVisitedTiles);
                                if (waterPath.Count > 0) reason = State.WaterBetweenLandNodesIssue;
                            }
                            pathfindFailures.Add($"{mapSection.name}: {node.coords} -> {neighbor.coords} ({reason})");
                        }
                        exportedTilePathsByLink[NavMeshModel.GetLinkKey(exportedNodeId, exportedNeighborId)] = [.. path];

                        AddBlockingTileClumpsForExportedLink(
                            mapSection.navMesh,
                            node.id,
                            neighborId,
                            exportedNodeId,
                            exportedNeighborId,
                            exportedBlockingTileClumpsByLink);
                    }
                }
            }
        }

        if (pathfindFailures.Count > 0)
        {
            navMesh = null!;
            Prompt.ShowScrollableMessage(
                $"Export aborted. No tile path found for {pathfindFailures.Count} nav mesh link(s):\n{string.Join("\n", pathfindFailures)}",
                "Error");
            return false;
        }

        LinkCorrespondingEntranceNodes(exportedNodes, entranceNodes);
        navMesh = new NavMeshModel(
            exportedNodes,
            exportedBlockingTileClumpsByLink.Count == 0 ? null : exportedBlockingTileClumpsByLink,
            exportedTilePathsByLink.Count == 0 ? null : exportedTilePathsByLink);
        return true;
    }

    private void AddBlockingTileClumpsForExportedLink(
        NavMeshModel navMesh,
        int localNodeId,
        int localNeighborId,
        int exportedNodeId,
        int exportedNeighborId,
        Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> exportedBlockingTileClumpsByLink)
    {
        if (!HasBlockingTileClumps(navMesh, localNodeId, localNeighborId)) return;

        int exportedLinkKey = NavMeshModel.GetLinkKey(exportedNodeId, exportedNeighborId);
        exportedBlockingTileClumpsByLink[exportedLinkKey] = navMesh.blockingTileClumpsByLink![NavMeshModel.GetLinkKey(localNodeId, localNeighborId)];
    }

    static bool HasBlockingTileClumps(NavMeshModel navMesh, int localNodeId, int localNeighborId)
    {
        return navMesh.blockingTileClumpsByLink != null
            && navMesh.blockingTileClumpsByLink.TryGetValue(NavMeshModel.GetLinkKey(localNodeId, localNeighborId), out List<NavMeshLinkBlockingTileClumpModel>? blockingTileClumps)
            && blockingTileClumps.Count > 0;
    }

    private string? GetEntranceDirection(MapSectionModel mapSection, string entranceName)
    {
        return mapSection.instances
            .FirstOrDefault(instance => instance.name == entranceName && instance.entranceData != null)
            ?.entranceData
            ?.direction;
    }

    private void LinkCorrespondingEntranceNodes(List<NavMeshNodeModel> nodes, List<ExportedEntranceNavNode> entranceNodes)
    {
        foreach (IGrouping<string, ExportedEntranceNavNode> entranceGroup in entranceNodes.GroupBy(node => node.entranceName))
        {
            List<ExportedEntranceNavNode> matchingEntranceNodes = entranceGroup.ToList();
            for (int i = 0; i < matchingEntranceNodes.Count; i++)
            {
                for (int j = i + 1; j < matchingEntranceNodes.Count; j++)
                {
                    LinkCorrespondingEntranceNode(nodes, matchingEntranceNodes[i], matchingEntranceNodes[j]);
                    LinkCorrespondingEntranceNode(nodes, matchingEntranceNodes[j], matchingEntranceNodes[i]);
                }
            }
        }
    }

    private void LinkCorrespondingEntranceNode(List<NavMeshNodeModel> nodes, ExportedEntranceNavNode startNode, ExportedEntranceNavNode endNode)
    {
        if (startNode.direction == EntranceData.Land) return;

        AddNeighbor(nodes[startNode.nodeId], endNode.nodeId);
    }

    private void AddNeighbor(NavMeshNodeModel node, int neighborId)
    {
        if (!node.neighbors.Contains(neighborId))
        {
            node.neighbors.Add(neighborId);
        }
    }

    private record ExportedEntranceNavNode(int nodeId, string entranceName, string? direction);

    private void RemoveScratchOnlyTiles(Tileset clonedTileset)
    {
        HashSet<int> unusedTileIds = new(clonedTileset.idToTile.Keys);

        // Because we remove ones in use, we iterate through map sections, not scratch sections
        foreach (MapSection section in state.mapSectionsSC.mapSections)
        {
            foreach (MapSectionLayer layer in section.layers)
            {
                for (int i = 0; i < layer.tileGrid.GetLength(0); i++)
                {
                    for (int j = 0; j < layer.tileGrid.GetLength(1); j++)
                    {
                        // Remove ones in use, so what's left remaining are the orphans
                        unusedTileIds.Remove(layer.tileGrid[i, j]);
                    }
                }
            }
        }

        // Don't remove tiles referenced in other data models
        (HashSet<int> idsThatCanBeRemoved, _, _) = clonedTileset.GetRemovableTiles(unusedTileIds, state);

        foreach (int tileId in idsThatCanBeRemoved)
        {
            clonedTileset.RemoveTile(tileId);
        }
    }

    public Tileset CloneTileSetForExport()
    {
        List<Tile> allClonedTiles = [];
        foreach (Tile tile in state.tileset.GetAllTiles())
        {
            allClonedTiles.Add(JsonHelpers.DeepCloneJson(tile));
        }

        Tileset clonedTileset = new(allClonedTiles);

        foreach (Tile tile in allClonedTiles)
        {
            AddNewTilesForExport(tile, clonedTileset);
        }

        return clonedTileset;
    }

    private void AddNewTilesForExport(Tile baseTile, Tileset clonedTileset)
    {
        if (baseTile.HasTag(TileTag.Invisible))
        {
            baseTile.hash = clonedTileset.GetTileById(Tile.TransparentTileId).hash;
        }

        if (baseTile.zIndexMaskColor.IsSet())
        {
            Color color = Helpers.HexStringToColor(baseTile.zIndexMaskColor);
            Color[,] colorGrid = clonedTileset.GetColorsFromTileHash(baseTile.hash, true);
            for (int i = 0; i < clonedTileset.TS; i++)
            {
                for (int j = 0; j < clonedTileset.TS; j++)
                {
                    if (colorGrid[i, j] == color)
                    {
                        colorGrid[i, j] = Color.Transparent;
                    }
                }
            }
            string tileHash = clonedTileset.GetTileHashFromColors(colorGrid);

            Tile? tileAbove = clonedTileset.GetFirstTileByHash(tileHash);
            if (tileAbove == null)
            {
                tileAbove = clonedTileset.AddNewTile(tileHash);
            }

            baseTile.tileAboveId = tileAbove.id;
        }
        else if (baseTile.tileAboveIdIsSame)
        {
            baseTile.tileAboveId = baseTile.id;
        }

        if (baseTile.tileAboveId != null)
        {
            tileIdToTileAboveId[baseTile.id] = baseTile.tileAboveId.Value;
        }

        // Game engine doesn't care about these. Clear to default so doesn't show in JSON export
        baseTile.tileAboveId = null;
        baseTile.tileAboveIdIsSame = false;
        baseTile.zIndexMaskColor = null;
    }

    public List<MapSectionModel> GetMapSectionsForExport()
    {
        List<MapSectionModel> clonedMapSections = [];
        foreach (MapSectionModel mapSection in state.mapSectionsSC.ToModel())
        {
            MapSectionModel newMapSection = JsonHelpers.DeepCloneJson(mapSection);
            newMapSection = newMapSection with
            {
                instances = GetInstancesForExport(newMapSection.instances)
            };

            clonedMapSections.Add(newMapSection);
        }

        return clonedMapSections;
    }

    void ProcessTilesForExport(List<MapSectionModel> mapSections, Tileset clonedTileset)
    {
        foreach (MapSectionModel mapSection in mapSections)
        {
            ProcessTileLayerAbstractions(mapSection, clonedTileset);
        }
    }

    private List<InstanceModel> GetInstancesForExport(List<InstanceModel> instances)
    {
        List<InstanceModel> exportedInstances = [];
        foreach (InstanceModel instance in instances)
        {
            if (instance.instanceType == InstanceTypes.DropFloodFillMarker.name || instance.instanceType == InstanceTypes.FluteDropFloodFillMarker.name)
            {
                continue;
            }

            exportedInstances.Add(instance);
        }

        return exportedInstances;
    }

    // All this advanced, convoluted yet time-saving "layer above" abstractions get mapped to separate layers on export. engine should not care about these abstractions.
    // Only the base layer's faux z-index tiles are lifted: layers below it would write into the gameplay layer, and layers above it already draw over actors
    private void ProcessTileLayerAbstractions(MapSectionModel mapSection, Tileset clonedTileset)
    {
        int baseLayerIndex = mapSection.baseLayerIndex;
        bool isLast = baseLayerIndex + 1 >= mapSection.layers.Count;
        MapSectionLayerModel layerAbove = isLast
            ? new(Helpers.Create2DArray(mapSection.rowCount, mapSection.colCount, Tile.TransparentTileId))
            : mapSection.layers[baseLayerIndex + 1];
        if (ProcessTileLayerAbstractionsHelper(mapSection.layers[baseLayerIndex].tileGrid, layerAbove, clonedTileset) && isLast)
        {
            mapSection.layers.Add(layerAbove);
        }
    }

    private bool ProcessTileLayerAbstractionsHelper(int[,] tileGrid, MapSectionLayerModel layerAbove, Tileset clonedTileset)
    {
        bool found = false;
        for (int i = 0; i < tileGrid.GetLength(0); i++)
        {
            for (int j = 0; j < tileGrid.GetLength(1); j++)
            {
                Tile tile = clonedTileset.GetTileById(tileGrid[i, j]);
                if (tileIdToTileAboveId.ContainsKey(tile.id))
                {
                    layerAbove.tileGrid[i, j] = tileIdToTileAboveId[tile.id];
                    found = true;
                }
            }
        }
        return found;
    }
}
