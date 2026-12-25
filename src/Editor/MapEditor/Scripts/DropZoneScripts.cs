using Editor;
using Pathfinding;
using Shared;

namespace MapEditor;

public partial class State
{
    [Script("sff", "Select flood-fill", "Drop Zones")]
    public void SelectFloodFillScript(string[] args)
    {
        SectionsSC sectionsSC = lastSelectedSectionsSC;
        if (sectionsSC.selectedTileCoords.Count == 0)
        {
            Prompt.ShowError("Select at least one tile to flood-fill from.");
            return;
        }

        List<GridCoords> floodFillSelection = GetFloodFillSelection(sectionsSC, sectionsSC.selectedTileCoords);
        if (floodFillSelection.Count == 0)
        {
            Prompt.ShowError("No visitable tiles found to flood-fill.");
            return;
        }

        context.ApplyCodeCommit(new(RedrawFlag.Tooling, sectionsSC.redrawTarget), [], () =>
        {
            sectionsSC.selectedTileCoords.Replace(floodFillSelection);
        });
    }

    [Script("fftd", "Flood fill to drop", "Drop Zones")]
    public void FloodFillToDropScript(string[] args)
    {
        SectionsSC sectionsSC = lastSelectedSectionsSC;
        if (sectionsSC.selectedTileCoords.Count == 0)
        {
            Prompt.ShowError("Select at least one tile to flood-fill from.");
            return;
        }

        List<GridCoords> floodFillSelection = GetFloodFillSelection(sectionsSC, sectionsSC.selectedTileCoords);
        if (floodFillSelection.Count == 0)
        {
            Prompt.ShowError("No visitable tiles found to flood-fill.");
            return;
        }

        DropData currentDropData = sectionsSC.selectedMapSection.dropData.Normalized();
        HashSet<int> dropTileCoordHashes = new(currentDropData.dropTileCoordHashes);
        HashSet<int> fluteDropTileCoordHashes = new(currentDropData.fluteDropTileCoordHashes);
        bool dropDataChanged = false;
        foreach (GridCoords coords in floodFillSelection)
        {
            dropDataChanged = dropTileCoordHashes.Add(coords.GetHashCode()) || dropDataChanged;
            fluteDropTileCoordHashes.Remove(coords.GetHashCode());
        }

        DirtyFlag? dirtyFlag = dropDataChanged ? sectionsSC.defaultDirtyFlag : null;
        context.ApplyCodeCommit(RedrawData.ToolingAll, dirtyFlag, () =>
        {
            sectionsSC.selectedTileCoords.Replace(floodFillSelection);
            if (dropDataChanged)
            {
                sectionsSC.selectedMapSection.dropData = currentDropData with
                {
                    dropTileCoordHashes = dropTileCoordHashes,
                    fluteDropTileCoordHashes = fluteDropTileCoordHashes
                };
            }
            showDropTiles = true;
        });
    }

    [Script("apd", "Auto-populate drop coords", "Drop Zones")]
    public void AutoPopulateDropCoordsScript(string[] args)
    {
        MapSection selectedMapSection = mapSectionsSC.selectedMapSection;
        if (selectedMapSection.selectedInstance is Instance selectedMarker && IsDropFloodFillMarker(selectedMarker))
        {
            AutoPopulateDropCoordsFromMarker(selectedMapSection, selectedMarker);
            return;
        }

        int markerCount = 0;
        int updatedSectionCount = 0;
        int dropTileCount = 0;
        int fluteDropTileCount = 0;

        foreach (MapSection mapSection in mapSectionsSC.mapSections)
        {
            List<GridCoords> startCoords = [];
            List<GridCoords> fluteStartCoords = [];
            foreach (Instance instance in mapSection.instances)
            {
                if (!IsDropFloodFillMarker(instance))
                {
                    continue;
                }

                markerCount++;
                GridCoords coords = new(instance.pos.y / tileset.tileSize, instance.pos.x / tileset.tileSize);
                if (instance.instanceType == InstanceTypes.FluteDropFloodFillMarker.name) fluteStartCoords.Add(coords);
                else startCoords.Add(coords);
            }

            DropData currentDropData = mapSection.dropData.Normalized();
            HashSet<int> dropTileCoordHashes = [];
            foreach (GridCoords coords in GetFloodFillSelection(mapSectionsSC, mapSection, startCoords))
            {
                dropTileCoordHashes.Add(coords.GetHashCode());
            }

            // Only what the regular markers don't already cover, so the two sets stay disjoint
            HashSet<int> fluteDropTileCoordHashes = [];
            if (fluteStartCoords.Count > 0)
            {
                foreach (GridCoords coords in GetFloodFillSelection(mapSectionsSC, mapSection, fluteStartCoords))
                {
                    int coordHash = coords.GetHashCode();
                    if (!dropTileCoordHashes.Contains(coordHash)) fluteDropTileCoordHashes.Add(coordHash);
                }
            }

            if (!currentDropData.dropTileCoordHashes.SetEquals(dropTileCoordHashes) || !currentDropData.fluteDropTileCoordHashes.SetEquals(fluteDropTileCoordHashes))
            {
                updatedSectionCount++;
            }

            dropTileCount += dropTileCoordHashes.Count;
            fluteDropTileCount += fluteDropTileCoordHashes.Count;
            mapSection.dropData = currentDropData with
            {
                dropTileCoordHashes = dropTileCoordHashes,
                fluteDropTileCoordHashes = fluteDropTileCoordHashes
            };
            mapSection.isDirty = true;
        }

        mapSectionsSC.Save(workspace, false);
        context.undoManager?.Nuke();
        showDropTiles = true;
        Redraw(new(RedrawFlag.Tooling, RedrawTarget.Map));

        Prompt.ShowMessage($"Auto-populated {dropTileCount} drop coords and {fluteDropTileCount} flute-only drop coords from {markerCount} flood-fill markers across {updatedSectionCount} changed map sections.");
    }

    static bool IsDropFloodFillMarker(Instance instance)
    {
        return instance.instanceType == InstanceTypes.DropFloodFillMarker.name || instance.instanceType == InstanceTypes.FluteDropFloodFillMarker.name;
    }

    // Adds to the section's existing drop coords rather than replacing them, since other markers' fills aren't recomputed.
    // A regular marker's fill also takes its tiles out of the flute-only set, keeping the two disjoint
    private void AutoPopulateDropCoordsFromMarker(MapSection mapSection, Instance marker)
    {
        GridCoords startCoords = new(marker.pos.y / tileset.tileSize, marker.pos.x / tileset.tileSize);
        List<GridCoords> floodFillSelection = GetFloodFillSelection(mapSectionsSC, mapSection, [startCoords]);
        if (floodFillSelection.Count == 0)
        {
            Prompt.ShowError("No visitable tiles found to flood-fill from the selected marker.");
            return;
        }

        bool isFluteMarker = marker.instanceType == InstanceTypes.FluteDropFloodFillMarker.name;
        DropData currentDropData = mapSection.dropData.Normalized();
        HashSet<int> dropTileCoordHashes = new(currentDropData.dropTileCoordHashes);
        HashSet<int> fluteDropTileCoordHashes = new(currentDropData.fluteDropTileCoordHashes);
        int addedCount = 0;
        foreach (GridCoords coords in floodFillSelection)
        {
            int coordHash = coords.GetHashCode();
            if (isFluteMarker)
            {
                if (!dropTileCoordHashes.Contains(coordHash) && fluteDropTileCoordHashes.Add(coordHash)) addedCount++;
            }
            else if (dropTileCoordHashes.Add(coordHash))
            {
                fluteDropTileCoordHashes.Remove(coordHash);
                addedCount++;
            }
        }

        DirtyFlag? dirtyFlag = addedCount > 0 ? mapSectionsSC.defaultDirtyFlag : null;
        context.ApplyCodeCommit(RedrawData.ToolingAll, dirtyFlag, () =>
        {
            if (addedCount > 0)
            {
                mapSection.dropData = currentDropData with
                {
                    dropTileCoordHashes = dropTileCoordHashes,
                    fluteDropTileCoordHashes = fluteDropTileCoordHashes
                };
            }
            showDropTiles = true;
        });

        string dropKind = isFluteMarker ? "flute-only drop coords" : "drop coords";
        Prompt.ShowMessage($"Added {addedCount} {dropKind} ({floodFillSelection.Count} flood-filled) from the selected marker in '{mapSection.name}'.");
    }

    private List<GridCoords> GetFloodFillSelection(SectionsSC sectionsSC, IEnumerable<GridCoords> startCoords)
    {
        return GetFloodFillSelection(sectionsSC, sectionsSC.selectedMapSection, startCoords);
    }

    private List<GridCoords> GetFloodFillSelection(SectionsSC sectionsSC, MapSection mapSection, IEnumerable<GridCoords> startCoords)
    {
        PathfindingDataInitializer.InitTileClumpTypesForNav(tileset.idToTile, tileClumpSC.ToModel());
        HashSet<int> visitableCoordHashes = GetFloodFillVisitableCoordHashes(sectionsSC, mapSection);
        Queue<GridCoords> queue = [];
        HashSet<int> visited = [];
        List<GridCoords> selection = [];

        foreach (GridCoords coords in startCoords)
        {
            if (!visitableCoordHashes.Contains(coords.GetHashCode()))
            {
                continue;
            }

            int coordHash = coords.GetHashCode();
            if (visited.Add(coordHash))
            {
                queue.Enqueue(coords);
            }
        }

        while (queue.Count > 0)
        {
            GridCoords current = queue.Dequeue();
            // Bushes, pots and doors are traversed so the fill reaches areas past them, but aren't droppable themselves
            if (!FootprintHasTraversedTileClump(mapSection, current))
            {
                selection.Add(current);
            }

            AddFloodFillNeighbor(visitableCoordHashes, queue, visited, current.AddIJ(-1, 0));
            AddFloodFillNeighbor(visitableCoordHashes, queue, visited, current.AddIJ(1, 0));
            AddFloodFillNeighbor(visitableCoordHashes, queue, visited, current.AddIJ(0, -1));
            AddFloodFillNeighbor(visitableCoordHashes, queue, visited, current.AddIJ(0, 1));
        }

        return selection;
    }

    private void AddFloodFillNeighbor(HashSet<int> visitableCoordHashes, Queue<GridCoords> queue, HashSet<int> visited, GridCoords coords)
    {
        if (!visitableCoordHashes.Contains(coords.GetHashCode()))
        {
            return;
        }

        int coordHash = coords.GetHashCode();
        if (visited.Add(coordHash))
        {
            queue.Enqueue(coords);
        }
    }

    private HashSet<int> GetFloodFillVisitableCoordHashes(SectionsSC sectionsSC, MapSection mapSection)
    {
        HashSet<int> entranceProximityCoordHashes = GetEntranceProximityCoordHashes(sectionsSC, mapSection);
        HashSet<int> baseVisitableCoordHashes = [];
        for (int i = 0; i < mapSection.rowCount; i++)
        {
            for (int j = 0; j < mapSection.colCount; j++)
            {
                GridCoords coords = new(i, j);
                if (IsFloodFillBaseVisitable(mapSection, coords, entranceProximityCoordHashes))
                {
                    baseVisitableCoordHashes.Add(coords.GetHashCode());
                }
            }
        }

        HashSet<int> visitableCoordHashes = [];
        foreach (int coordHash in baseVisitableCoordHashes)
        {
            GridCoords coords = GridCoords.FromHashCode(coordHash);
            if (HasFloodFillSupportPattern(baseVisitableCoordHashes, coords))
            {
                visitableCoordHashes.Add(coordHash);
            }
        }

        return visitableCoordHashes;
    }

    private bool HasFloodFillSupportPattern(HashSet<int> baseVisitableCoordHashes, GridCoords coords)
    {
        return HasFloodFillBaseVisitableNeighbors(baseVisitableCoordHashes, coords, [(1, 0), (0, 1), (1, 1)]);
    }

    private bool HasFloodFillBaseVisitableNeighbors(HashSet<int> baseVisitableCoordHashes, GridCoords coords, (int i, int j)[] neighborOffsets)
    {
        foreach ((int i, int j) offset in neighborOffsets)
        {
            if (!baseVisitableCoordHashes.Contains(coords.AddIJ(offset.i, offset.j).GetHashCode()))
            {
                return false;
            }
        }

        return true;
    }

    private bool IsFloodFillBaseVisitable(MapSection mapSection, GridCoords coords, HashSet<int> entranceProximityCoordHashes)
    {
        if (entranceProximityCoordHashes.Contains(coords.GetHashCode()))
        {
            return false;
        }

        int tileId = mapSection.baseLayer.tileGrid[coords.i, coords.j];
        if (tileId == Tile.TransparentTileId)
        {
            return true;
        }

        // Requires PathfindingDataInitializer.InitTileClumpTypesForNav to have been run
        Tile tile = tileset.GetTileById(tileId);
        if (tile.hasPitTag || tile.hasNoPathTag || tile.hasWaterTag) return false;
        return tile.hitboxMode == TileHitboxMode.None || NonBlockingTileClumpForNav(tile.tileClumpTypeForNav);
    }

    private bool FootprintHasTraversedTileClump(MapSection mapSection, GridCoords coords)
    {
        for (int i = coords.i; i <= coords.i + 1; i++)
        {
            for (int j = coords.j; j <= coords.j + 1; j++)
            {
                if (i >= mapSection.rowCount || j >= mapSection.colCount) continue;
                int tileId = mapSection.baseLayer.tileGrid[i, j];
                if (tileId == Tile.TransparentTileId) continue;
                if (NonBlockingTileClumpForNav(tileset.GetTileById(tileId).tileClumpTypeForNav)) return true;
            }
        }

        return false;
    }

    private HashSet<int> GetEntranceProximityCoordHashes(SectionsSC sectionsSC, MapSection mapSection)
    {
        List<MyRect> entranceProximityRects = mapSection.instances
            .OfType<Entrance>()
            .Select(entrance => GetEntranceRect(entrance).AddSize(sectionsSC.TS))
            .ToList();

        HashSet<int> entranceProximityCoordHashes = [];
        if (entranceProximityRects.Count == 0)
        {
            return entranceProximityCoordHashes;
        }

        int TS = sectionsSC.TS;
        foreach (MyRect rect in entranceProximityRects)
        {
            // Overlaps is edge-inclusive, so pad the candidate range by a tile and let Overlaps decide
            int iStart = Math.Max(0, (int)Math.Floor(rect.y1 / (float)TS) - 1);
            int iEnd = Math.Min(mapSection.rowCount - 1, (int)Math.Floor(rect.y2 / (float)TS));
            int jStart = Math.Max(0, (int)Math.Floor(rect.x1 / (float)TS) - 1);
            int jEnd = Math.Min(mapSection.colCount - 1, (int)Math.Floor(rect.x2 / (float)TS));
            for (int i = iStart; i <= iEnd; i++)
            {
                for (int j = jStart; j <= jEnd; j++)
                {
                    GridCoords coords = new(i, j);
                    if (coords.GetRect(TS).Overlaps(rect))
                    {
                        entranceProximityCoordHashes.Add(coords.GetHashCode());
                    }
                }
            }
        }

        return entranceProximityCoordHashes;
    }

    private MyRect GetEntranceRect(Entrance entrance)
    {
        int width = GetEntranceDimension(entrance.width);
        int height = GetEntranceDimension(entrance.height);
        return MyRect.CreateWH(entrance.pos.x, entrance.pos.y, width, height).AddXY(-width / 2, -height / 2);
    }

    private int GetEntranceDimension(string dimension)
    {
        return dimension.IsSet() && int.TryParse(dimension, out int parsedDimension)
            ? parsedDimension
            : 16;
    }
}
