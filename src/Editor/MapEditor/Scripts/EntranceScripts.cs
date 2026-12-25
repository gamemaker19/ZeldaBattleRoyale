using Editor;
using Shared;
using System.Text.RegularExpressions;

namespace MapEditor;

public partial class State
{
    // Map sections with few entrances are typically small interiors where every entrance faces up
    public static bool ShouldEntrancesFaceUp(int entranceCount) => entranceCount < 4;

    [Script("jle", "Jump to linked entrance of selected entrance", "Entrances")]
    public void JumpToLinkedEntranceScript(string[] args)
    {
        JumpToLinkedEntrance(false);
    }

    [Script("jlez", "Jump to linked entrance of selected entrance and zoom in all the way", "Entrances")]
    public void JumpToLinkedEntranceZoomScript(string[] args)
    {
        JumpToLinkedEntrance(true);
    }

    public void JumpToLinkedEntrance(bool zoomIn)
    {
        MapSection currentSection = mapSectionsSC.selectedMapSection;
        if (currentSection.selectedInstance is not Entrance selectedEntrance)
        {
            Prompt.ShowError("Select an entrance first.");
            return;
        }

        string entranceName = selectedEntrance.GetEntranceId();
        List<(MapSection section, Entrance entrance)> linkedEntrances = mapSectionsSC.mapSections
            .SelectMany(ms => ms.entrances.Select(e => (section: ms, entrance: e)))
            .Where(se => se.entrance.GetEntranceId() == entranceName && se.entrance != selectedEntrance)
            .ToList();

        if (linkedEntrances.Count == 0)
        {
            Prompt.ShowError($"No linked entrance found for '{entranceName}'.");
            return;
        }

        (MapSection targetSection, Entrance targetEntrance) = linkedEntrances[0];

        context.ApplyCodeCommit(new(RedrawFlag.Tooling, mapSectionsSC.redrawTarget), [], () =>
        {
            currentSection.selectedInstance = null;
            mapSectionsSC.selectedMapSection = targetSection;
            targetSection.selectedInstance = targetEntrance;
            showEntities = true;
        });
        if (zoomIn)
        {
            mapSectionsSC.canvas.ChangeZoom(BaseCanvas.MaxZoom);
        }
        mapSectionsSC.canvas.CenterScrollToPos(targetEntrance.pos.x, targetEntrance.pos.y);

        if (linkedEntrances.Count > 1)
        {
            Prompt.ShowWarning($"Entrance '{entranceName}' has {linkedEntrances.Count} linked entrances. Jumped to the one in section '{targetSection.name}'.");
        }
    }

    [Script("nen", "Next available entrance name: nen <name> (i.e. d3 -> first unused d3, d4, d5...)", "Entrances")]
    public void NextEntranceNameScript(string[] args)
    {
        string input = string.Join("", args).Trim();
        if (input.Unset())
        {
            TextInputDialog dialog = new("Next entrance name", "Entrance name:");
            if (dialog.ShowDialog() != true) return;
            input = dialog.Answer.Trim();
        }

        Match match = Regex.Match(input, @"^(.*?)(\d*)$");
        string prefix = match.Groups[1].Value;
        if (!int.TryParse(match.Groups[2].Value, out int number)) number = 1;

        HashSet<string> usedNames = mapSectionsSC.mapSections
            .SelectMany(ms => ms.entrances)
            .Select(e => e.GetEntranceId())
            .ToHashSet();

        while (usedNames.Contains(prefix + number))
        {
            number++;
        }

        string nextName = prefix + number;
        System.Windows.Clipboard.SetText(nextName);
        Prompt.ShowMessage($"Next available entrance name: {nextName}\n\n(Copied to clipboard)");
    }
}
