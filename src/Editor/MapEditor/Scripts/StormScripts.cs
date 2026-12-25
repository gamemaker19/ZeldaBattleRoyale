using Editor;
using Shared;

namespace MapEditor;

public partial class State
{
    // Radius in pixels and label per ring, centered on stormRingsCenter, or the main section if null
    public List<(float radius, string label)> stormRingsToDraw = [];
    public GridCoords? stormRingsCenter;

    [Script("ssr", "Show storm rings of a storm preset on the main section, sized as Gladiator's centered circles, centered on the selected tile if exactly one is selected: ssr [preset name, default Default]", "Storm")]
    public void ShowStormRingsScript(string[] args)
    {
        MapModel? mapModel = MapPropertiesDialog.ReadMapModel(workspace);
        if (mapModel == null) return;

        string presetName = args.Length > 0 ? string.Join(" ", args) : StormConfig.DefaultName;
        List<StormConfig> configs = mapModel.stormConfigs ?? [];
        StormConfig? config = configs.FirstOrDefault(c => c.name == presetName);
        if (config == null)
        {
            string names = configs.Count > 0 ? string.Join(", ", configs.Select(c => c.name)) : "none";
            Prompt.ShowError($"No storm preset named \"{presetName}\". Presets: {names}");
            return;
        }

        MapSection? mainSection = mapSectionsSC.mapSections.FirstOrDefault(s => s.name == "main");
        if (mainSection == null)
        {
            Prompt.ShowError("No map section called \"main\".");
            return;
        }

        // Matches the engine Storm's starting circle, which covers the main section
        float startRadius = Math.Max(mainSection.colCount, mainSection.rowCount) * Tileset.TileSize * 0.75f;
        float[] percents = StormConfig.GetRadiusPercentsByCircle(config.shrinkSecondsByCircle.Length, config.GetRadiusPercentByCircle(configs));
        stormRingsToDraw = [(startRadius, "Start (100%)")];
        for (int i = 0; i < percents.Length; i++)
        {
            if (percents[i] > 0) stormRingsToDraw.Add((startRadius * percents[i] / 100, $"{i + 1} ({percents[i]:0.#}%)"));
        }
        stormRingsCenter = mapSectionsSC.selectedMapSection == mainSection && mapSectionsSC.selectedTileCoords.Count == 1 ? mapSectionsSC.selectedTileCoords[0] : null;
        Redraw(new(RedrawFlag.Tooling, mapSectionsSC.redrawTarget));

        if (mapSectionsSC.selectedMapSection.name != "main") Prompt.ShowMessage("Storm rings only show on the \"main\" section.");
    }

    [Script("hsr", "Hide storm rings", "Storm")]
    public void HideStormRingsScript(string[] args)
    {
        stormRingsToDraw = [];
        Redraw(new(RedrawFlag.Tooling, mapSectionsSC.redrawTarget));
    }
}
