using System.Text.RegularExpressions;
using Editor;
using Shared;

namespace MapEditor;

public partial class State
{
    [Script("dtc", "Duplicate tile clumps in scratch selection at row offset, incrementing name numbers: dtc <rowOffset>", "Tile Clumps")]
    public void DuplicateTileClumpsAtRowOffset(string[] args)
    {
        if (args.Length != 1 || !int.TryParse(args[0], out int rowOffset) || rowOffset == 0)
        {
            Prompt.ShowError("Usage: dtc <rowOffset> (non-zero, negative for up)");
            return;
        }

        SectionsSC sectionsSC = lastSelectedSectionsSC;
        if (!sectionsSC.isScratch)
        {
            Prompt.ShowError("This script only works in a scratch section.");
            return;
        }

        if (sectionsSC.selectedTileCoords.Count == 0)
        {
            Prompt.ShowError("Select a rectangle of tiles first.");
            return;
        }

        MapSectionLayer? layer = sectionsSC.GetSelectedLayer();
        if (layer == null)
        {
            Prompt.ShowError("Multiple layers selected. Select one layer only.");
            return;
        }

        (int minI, int minJ) = sectionsSC.GetMinSelectionIJs();
        int maxI = sectionsSC.selectedTileCoords.Max(tc => tc.i);
        int maxJ = sectionsSC.selectedTileCoords.Max(tc => tc.j);
        int[,] tileGrid = layer.tileGrid;

        List<(TileClump clump, int i, int j)> foundClumps = [];
        for (int i = minI; i <= maxI; i++)
        {
            for (int j = minJ; j <= maxJ; j++)
            {
                HashSet<TileClump>? potentialClumps = tileClumpSC.cachedTileIdToPotentialClumps.GetValueOrDefault(tileGrid[i, j]);
                if (potentialClumps == null) continue;
                foreach (TileClump clump in potentialClumps)
                {
                    if (clump.CheckIfClumpMatches(tileGrid, i, j))
                    {
                        foundClumps.Add((clump, i, j));
                    }
                }
            }
        }

        if (foundClumps.Count == 0)
        {
            Prompt.ShowError("No tile clumps found with a top left corner in the selection.");
            return;
        }

        HashSet<string> existingNames = tileClumpSC.tileClumps.Select(tc => tc.name).ToHashSet();
        Dictionary<string, TileClumpModel> newNameToModel = [];
        List<string> errors = [];

        foreach ((TileClump clump, int i, int j) in foundClumps)
        {
            string newName = IncrementTileClumpName(clump.name);

            int newI = i + rowOffset;
            if (newI < 0 || newI + clump.rows > tileGrid.GetLength(0))
            {
                errors.Add($"{clump.name}: offset position out of section bounds");
                continue;
            }

            int[,] newTileIds = new int[clump.rows, clump.cols];
            bool hasTransparent = false;
            for (int k = 0; k < clump.rows; k++)
            {
                for (int l = 0; l < clump.cols; l++)
                {
                    newTileIds[k, l] = tileGrid[newI + k, j + l];
                    if (newTileIds[k, l] == Tile.TransparentTileId) hasTransparent = true;
                }
            }

            if (hasTransparent)
            {
                errors.Add($"{clump.name}: offset position has empty tiles");
                continue;
            }

            // The same clump can appear multiple times in the selection; fine as long as each offset resolves to the same tiles
            if (newNameToModel.TryGetValue(newName, out TileClumpModel? pendingModel))
            {
                if (!pendingModel.tileIds.Cast<int>().SequenceEqual(newTileIds.Cast<int>()))
                {
                    errors.Add($"{clump.name}: found multiple times in selection with different tiles at the offset");
                }
                continue;
            }

            if (existingNames.Contains(newName))
            {
                errors.Add($"{clump.name}: tile clump \"{newName}\" already exists");
                continue;
            }

            TileClump? matchingClump = tileClumpSC.tileClumps.FirstOrDefault(tc => tc.rows == clump.rows && tc.cols == clump.cols && tc.CheckIfClumpMatches(newTileIds, 0, 0));
            if (matchingClump != null)
            {
                errors.Add($"{clump.name}: tiles at offset already form tile clump \"{matchingClump.name}\"");
                continue;
            }

            IEnumerable<string> newTransformNames = GetTransformNameCsv(clump)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(IncrementTileClumpName);

            newNameToModel[newName] = new TileClumpModel(
                newName,
                newTileIds,
                string.Join(",", newTransformNames),
                clump.tags,
                clump.properties,
                clump.subsections.Select(s => new TileClumpSubsectionModel(s.name, [.. s.cells])).ToList());
        }

        foreach (TileClumpModel model in newNameToModel.Values)
        {
            foreach (string transformName in model.transformTileClumpNameCsv.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!existingNames.Contains(transformName) && !newNameToModel.ContainsKey(transformName))
                {
                    errors.Add($"{model.name}: transform tile clump \"{transformName}\" doesn't exist and isn't being created. Include it in the selection.");
                }
            }
        }

        if (errors.Count > 0)
        {
            Prompt.ShowScrollableMessage("No tile clumps were created. Errors:\n" + string.Join("\n", errors), "Error");
            return;
        }

        context.ApplyCodeCommit(RedrawData.ToolingAll, DirtyFlag.TileClump, () =>
        {
            foreach (TileClumpModel model in newNameToModel.Values)
            {
                tileClumpSC.tileClumps.Add(new TileClump(context, model));
            }
        });

        Prompt.ShowMessage($"Created {newNameToModel.Count} tile clumps:\n" + string.Join("\n", newNameToModel.Keys));
    }

    // Clumps that open get their open clump from their name by default, ignoring its number, so a numbered copy has to set its own
    static string GetTransformNameCsv(TileClump clump)
    {
        bool opens = Regex.IsMatch(clump.name, "^(ChestSmall|ChestBig|Door|CW|SCW)") && !clump.name.EndsWith("Open");
        return opens && clump.transformTileClumpNameCsv.Unset() ? Regex.Replace(clump.name, @"\d+$", "") + "Open" : clump.transformTileClumpNameCsv;
    }

    // Increments the last number in the name, i.e. RockSmall2Base -> RockSmall3Base, preserving zero padding. Names without a number get a 2,
    // before any ending the game looks for, i.e. BushBase -> Bush2Base. Down and Used only count for stakes and beds, since other names can
    // end in them, i.e. CWCaveUpDown
    static string IncrementTileClumpName(string name)
    {
        Match match = Regex.Match(name, @"(\d+)(?!.*\d)");
        if (!match.Success)
        {
            Match ending = Regex.Match(name, "(Base|Open|(?<=^Stake.*)Down|(?<=^Bed.*)Used)$");
            return name[..^ending.Length] + "2" + ending.Value;
        }

        string incremented = (long.Parse(match.Value) + 1).ToString().PadLeft(match.Value.Length, '0');
        return name[..match.Index] + incremented + name[(match.Index + match.Length)..];
    }
}
