using Editor;
using Shared;
using System.Windows;

namespace MapEditor;

public partial class State
{
    [Script("ru", "Remove unused tiles and dangling tile id refs in clumps/animations/tile above (deletes tile ids: saves to disk, not undoable, clears undo history)", "Tile Cleanup")]
    public void RemoveUnusedTiles(string[] args)
    {
        int danglingRefCount = RemoveDanglingTileIdRefs();

        HashSet<int> unusedTileIds = GetUnusedTileIds();

        HashSet<int> actualRemovedIds = RemoveTilesWithChecks(unusedTileIds);

        if (actualRemovedIds.Count > 0 || danglingRefCount > 0)
        {
            ForceSaveAll();
            string danglingRefMessage = danglingRefCount > 0 ? $" Cleaned up {danglingRefCount} references to non-existent tile ids in clumps, animations and tile above ids." : "";
            Prompt.ShowMessage("Removed " + actualRemovedIds.Count + " unused tiles." + danglingRefMessage + " Changes were saved to disk.");
        }
        else
        {
            Prompt.ShowMessage("No unused tiles were found or removed.");
        }
    }

    [Script("ruc", "Report tile clumps and animations not laid out in any section", "Tile Cleanup")]
    public void ReportUnusedClumpsAndAnims(string[] args)
    {
        ClumpAndAnimPlacement placement = GetClumpAndAnimPlacement();

        List<string> unplacedClumps = placement.unplacedClumps.Select(tc => tc.name).ToList();
        List<string> scratchOnlyClumps = tileClumpSC.tileClumps
            .Where(tc => placement.clumpsInAnySection.Contains(tc) && !placement.clumpsInMap.Contains(tc)).Select(tc => tc.name).ToList();

        List<string> unplacedAnims = placement.unplacedAnims.Select(AnimLabel).ToList();
        List<string> scratchOnlyAnims = tileAnimationSC.tileAnimations
            .Where(ta => !ta.tileIds.Any(placement.tileIdsInMap.Contains) && ta.tileIds.Any(placement.tileIdsInAnySection.Contains)).Select(AnimLabel).ToList();

        string Section(string title, List<string> items)
        {
            if (items.Count == 0) return $"{title}: none";
            return $"{title} ({items.Count}):\n{string.Join("\n", items)}";
        }

        Prompt.ShowScrollableMessage(string.Join("\n\n", [
            Section("Tile clumps not in any section", unplacedClumps),
            Section("Tile clumps only in scratch sections", scratchOnlyClumps),
            Section("Tile animations not in any section", unplacedAnims),
            Section("Tile animations only in scratch sections", scratchOnlyAnims),
        ]), "Unused tile clumps and animations");
    }

    [Script("rcl", "Remove tile clumps not laid out in any section (undoable)", "Tile Cleanup")]
    public void RemoveUnusedClumps(string[] args)
    {
        RemoveUnplacedClumpsAndAnims(true, false);
    }

    [Script("ran", "Remove tile animations not laid out in any section (undoable)", "Tile Cleanup")]
    public void RemoveUnusedAnims(string[] args)
    {
        RemoveUnplacedClumpsAndAnims(false, true);
    }

    // Scratch sections count as laid out, so lay out anything to keep in a scratch section first
    void RemoveUnplacedClumpsAndAnims(bool removeClumps, bool removeAnims)
    {
        ClumpAndAnimPlacement placement = GetClumpAndAnimPlacement();
        List<TileClump> clumpsToRemove = removeClumps ? placement.unplacedClumps : [];
        List<TileAnimation> animsToRemove = removeAnims ? placement.unplacedAnims : [];

        if (clumpsToRemove.Count == 0 && animsToRemove.Count == 0)
        {
            Prompt.ShowMessage("Nothing to remove.");
            return;
        }

        List<string> lines = [.. clumpsToRemove.Select(tc => "Clump: " + tc.name), .. animsToRemove.Select(ta => "Animation: " + AnimLabel(ta))];
        string question = $"Remove {clumpsToRemove.Count} tile clump(s) and {animsToRemove.Count} tile animation(s) not laid out in any section?\n\n" +
            string.Join("\n", lines.Take(20)) + (lines.Count > 20 ? $"\n...and {lines.Count - 20} more (run \"ruc\" for the full list)" : "");
        if (Prompt.ShowYesNoQuestion(question, "Remove unused tile clumps/animations", MessageBoxResult.No) != MessageBoxResult.Yes) return;

        HashSet<DirtyFlag> dirtyFlags = [];
        if (clumpsToRemove.Count > 0) dirtyFlags.Add(DirtyFlag.TileClump);
        if (animsToRemove.Count > 0) dirtyFlags.Add(DirtyFlag.TileAnimation);
        context.ApplyCodeCommit(RedrawData.ToolingAll, [], () =>
        {
            foreach (TileClump clump in clumpsToRemove)
            {
                if (tileClumpSC.selectedTileClump == clump) tileClumpSC.selectedTileClump = null;
                tileClumpSC.tileClumps.Remove(clump);
            }
            foreach (TileAnimation anim in animsToRemove)
            {
                if (tileAnimationSC.selectedTileAnimation == anim) tileAnimationSC.selectedTileAnimation = null;
                tileAnimationSC.tileAnimations.Remove(anim);
            }
            return new ExtraCommitData(null, dirtyFlags);
        });

        Prompt.ShowMessage($"Removed {clumpsToRemove.Count} tile clump(s) and {animsToRemove.Count} tile animation(s). Run \"ru\" to remove any tiles this left unused.");
    }

    static string AnimLabel(TileAnimation ta) => $"#{ta.id} ({ta.tileIdsDisplay})";

    record ClumpAndAnimPlacement(
        HashSet<TileClump> clumpsInMap, HashSet<TileClump> clumpsInAnySection, HashSet<int> tileIdsInMap, HashSet<int> tileIdsInAnySection,
        List<TileClump> unplacedClumps, List<TileAnimation> unplacedAnims);

    // A clump is placed if its full pattern is in a single layer (same as engine detection), an animation if any of its frames is
    ClumpAndAnimPlacement GetClumpAndAnimPlacement()
    {
        HashSet<TileClump> clumpsInMap = [];
        HashSet<TileClump> clumpsInScratch = [];
        HashSet<int> tileIdsInMap = [];
        HashSet<int> tileIdsInScratch = [];
        foreach ((MapSection mapSection, SectionsSC sectionsSC) in GetAllSectionsWithSectionsSC())
        {
            HashSet<TileClump> placedClumps = sectionsSC.isScratch ? clumpsInScratch : clumpsInMap;
            HashSet<int> placedTileIds = sectionsSC.isScratch ? tileIdsInScratch : tileIdsInMap;
            foreach (MapSectionLayer layer in mapSection.layers)
            {
                int[,] tileGrid = layer.tileGrid;
                for (int i = 0; i < tileGrid.GetLength(0); i++)
                {
                    for (int j = 0; j < tileGrid.GetLength(1); j++)
                    {
                        placedTileIds.Add(tileGrid[i, j]);
                        HashSet<TileClump>? potentialClumps = tileClumpSC.cachedTileIdToPotentialClumps.GetValueOrDefault(tileGrid[i, j]);
                        if (potentialClumps == null) continue;
                        foreach (TileClump clump in potentialClumps)
                        {
                            if (!placedClumps.Contains(clump) && clump.CheckIfClumpMatches(tileGrid, i, j))
                            {
                                placedClumps.Add(clump);
                            }
                        }
                    }
                }
            }
        }

        AddTransformTargets(clumpsInMap);
        HashSet<TileClump> clumpsInAnySection = [.. clumpsInScratch, .. clumpsInMap];
        AddTransformTargets(clumpsInAnySection);
        HashSet<int> tileIdsInAnySection = [.. tileIdsInScratch, .. tileIdsInMap];

        List<TileClump> unplacedClumps = tileClumpSC.tileClumps.Where(tc => !clumpsInAnySection.Contains(tc)).ToList();
        List<TileAnimation> unplacedAnims = tileAnimationSC.tileAnimations.Where(ta => !ta.tileIds.Any(tileIdsInAnySection.Contains)).ToList();

        return new ClumpAndAnimPlacement(clumpsInMap, clumpsInAnySection, tileIdsInMap, tileIdsInAnySection, unplacedClumps, unplacedAnims);
    }

    // Transform targets of placed clumps (i.e. a broken bush) only appear at runtime, so count them as placed too. Includes the ones the game
    // picks from the clump's name when none is set
    void AddTransformTargets(HashSet<TileClump> placedClumps)
    {
        Dictionary<string, TileClump> nameToClump = tileClumpSC.tileClumps.GroupBy(tc => tc.name).ToDictionary(g => g.Key, g => g.First());
        Queue<TileClump> toVisit = new(placedClumps);
        while (toVisit.TryDequeue(out TileClump? clump))
        {
            string[] targetNames = GetTransformNameCsv(clump).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (string targetName in targetNames.Append(clump.name + "Base"))
            {
                if (nameToClump.TryGetValue(targetName, out TileClump? target) && placedClumps.Add(target))
                {
                    toVisit.Enqueue(target);
                }
            }
        }
    }

    // Clump cells become transparent, animation frames are dropped (whole animation if under 2 frames remain), tile above ids are cleared
    // Caller must ForceSaveAll if this returns > 0
    public int RemoveDanglingTileIdRefs()
    {
        int count = 0;
        context.ApplyCodeCommit(RedrawData.ToolingAll, [], () =>
        {
            HashSet<DirtyFlag> dirtyFlags = [];

            foreach (Tile tile in tileset.GetAllTiles())
            {
                if (tile.tileAboveId != null && !tileset.idToTile.ContainsKey(tile.tileAboveId.Value))
                {
                    tile.tileAboveId = null;
                    count++;
                    dirtyFlags.Add(DirtyFlag.Tile);
                }
            }

            foreach (TileClump tileClump in tileClumpSC.tileClumps)
            {
                for (int i = 0; i < tileClump.tileIds.GetLength(0); i++)
                {
                    for (int j = 0; j < tileClump.tileIds.GetLength(1); j++)
                    {
                        if (!tileset.idToTile.ContainsKey(tileClump.tileIds[i, j]))
                        {
                            tileClump.tileIds[i, j] = Tile.TransparentTileId;
                            count++;
                            dirtyFlags.Add(DirtyFlag.TileClump);
                        }
                    }
                }
            }

            foreach (TileAnimation tileAnimation in tileAnimationSC.tileAnimations.ToList())
            {
                List<int> danglingIds = tileAnimation.tileIds.Where(tileId => !tileset.idToTile.ContainsKey(tileId)).ToList();
                if (danglingIds.Count == 0) continue;

                count += danglingIds.Count;
                dirtyFlags.Add(DirtyFlag.TileAnimation);
                foreach (int tileId in danglingIds)
                {
                    tileAnimation.tileIds.Remove(tileId);
                }
                if (tileAnimation.tileIds.Count < 2)
                {
                    if (tileAnimationSC.selectedTileAnimation == tileAnimation) tileAnimationSC.selectedTileAnimation = null;
                    tileAnimationSC.tileAnimations.Remove(tileAnimation);
                }
            }

            // In-place id edits don't fire the list change events that normally rebuild these caches
            if (dirtyFlags.Contains(DirtyFlag.TileAnimation)) tileAnimationSC.UpdateTileAnimationCache();
            if (dirtyFlags.Contains(DirtyFlag.TileClump)) tileClumpSC.UpdateTileClumpCache();

            return new ExtraCommitData(null, dirtyFlags);
        });
        return count;
    }

    // Read-only: tile deletion is only ever done explicitly through the "ru" script
    public int GetRemovableUnusedTileCount()
    {
        (HashSet<int> removableTileIds, _, _) = tileset.GetRemovableTiles(GetUnusedTileIds(), this);
        return removableTileIds.Count;
    }

    public HashSet<int> GetUnusedTileIds()
    {
        HashSet<int> unusedTileIds = new(tileset.idToTile.Keys);

        foreach (MapSection section in GetAllSections())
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

        return unusedTileIds;
    }

    public bool HasOrphanedTileIds()
    {
        return GetUnusedTileIds().Count > 0;
    }

    [Script("sh", "Shift tile ids (renumbers tile ids: saves to disk, not undoable, clears undo history)", "Tile Cleanup")]
    public void ShiftTileIds(string[] args)
    {
        Dictionary<int, int> replacedTileIds = tileset.ShiftTileIds();

        ReplaceTileIds(replacedTileIds);

        ForceSaveAll();
        Prompt.ShowMessage("Done");
    }

    public void ReplaceTileIds(Dictionary<int, int> replacedTileIds)
    {
        foreach (MapSection section in GetAllSections())
        {
            foreach (MapSectionLayer layer in section.layers)
            {
                for (int i = 0; i < layer.tileGrid.GetLength(0); i++)
                {
                    for (int j = 0; j < layer.tileGrid.GetLength(1); j++)
                    {
                        int tileId = layer.tileGrid[i, j];
                        if (replacedTileIds.ContainsKey(tileId))
                        {
                            layer.ChangeTileGrid([new TileInstance(i, j, replacedTileIds[tileId])]);
                        }
                    }
                }
            }
        }
        tileset.ReplaceTileForeignKeyRefs(replacedTileIds, this);
    }

    public HashSet<int> RemoveTilesWithChecks(HashSet<int> tileIdsToRemove)
    {
        (HashSet<int> idsThatCanBeRemoved, HashSet<int> idsThatCantBeRemoved, Dictionary<int, string> idToCantRemoveError) = tileset.GetRemovableTiles(tileIdsToRemove, this);

        foreach (int tileId in idsThatCanBeRemoved)
        {
            tileset.RemoveTile(tileId);
        }

        if (idsThatCantBeRemoved.Count > 0)
        {
            Prompt.ShowMessage("Could not remove " + idsThatCantBeRemoved.Count + " tiles since they are referenced in other data models.");
        }

        return idsThatCanBeRemoved;
    }
}
