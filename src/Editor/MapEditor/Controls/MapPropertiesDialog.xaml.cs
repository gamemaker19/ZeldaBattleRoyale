using Editor;
using Shared;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;

namespace MapEditor;

// Edits map.json, which is saved immediately on OK
public partial class MapPropertiesDialog : Window
{
    const string TipSeparator = "---";
    static readonly JsonSerializerOptions indentedOptions = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    const string WaitKey = "wait";
    const string ShrinkKey = "shrink";
    const string RadiusKey = "radius";
    const string NoRadiiValue = "none";

    MapWorkspace workspace;

    public MapPropertiesDialog(MapWorkspace workspace, MapModel mapModel)
    {
        InitializeComponent();
        this.workspace = workspace;
        Title = $"Map Properties: {workspace.name}";

        gameModeComboBox.ItemsSource = Enum.GetValues<GameModeType>();

        displayNameTextBox.Text = mapModel.mapDisplayName;
        gameModeComboBox.SelectedItem = mapModel.gameMode;
        hideStormInMoonPearlModeCheckBox.IsChecked = mapModel.hideStormInMoonPearlMode;
        moonPearlModeCheckBox.IsChecked = mapModel.defaultGameModeSettings?.moonPearlMode == true;
        stormConfigsTextBox.Text = FormatStormConfigs(mapModel.stormConfigs);
        tipsTextBox.Text = string.Join($"\n{TipSeparator}\n", mapModel.tips.Select(tip => string.Join("\n\n", tip)));
        spawnConfigsTextBox.Text = string.Join("\n", (mapModel.spawnConfigs ?? []).Select(pair => $"{pair.Key}: {pair.Value}"));
    }

    // Re-read since map.json can be hand-edited while the editor is open. Null if it couldn't be read
    public static MapModel? ReadMapModel(MapWorkspace workspace)
    {
        if (!workspace.mapFilePath.Exists()) return new MapModel();
        try
        {
            MapModel mapModel = JsonHelpers.DeserializeJsonFile<MapModel>(workspace.mapFilePath);
            mapModel.defaultGameModeSettings?.Normalize();
            return mapModel;
        }
        catch (Exception ex)
        {
            Prompt.ShowError($"Could not read {workspace.mapFilePath.fullPath}:\n{ex.Message}");
            return null;
        }
    }

    void OnOkClick(object sender, RoutedEventArgs e)
    {
        // Re-read so fields the dialog doesn't show, like hand-edited default game mode settings, keep edits made while it was open
        MapModel? latestMapModel = ReadMapModel(workspace);
        if (latestMapModel == null) return;

        List<string> errors = [];
        MapModel mapModel = BuildMapModel(latestMapModel, errors);
        if (errors.Count > 0)
        {
            Prompt.ShowError(string.Join("\n", errors));
            return;
        }

        string json = SerializeSparse(mapModel);
        if (workspace.mapFilePath.Exists() || json != "{}")
        {
            workspace.mapFilePath.WriteAllText(json + "\n");
        }
        workspace.mapModel = mapModel;
        DialogResult = true;
    }

    MapModel BuildMapModel(MapModel latestMapModel, List<string> errors)
    {
        GameModeSettings settings = latestMapModel.defaultGameModeSettings?.Clone() ?? new GameModeSettings();
        settings.moonPearlMode = moonPearlModeCheckBox.IsChecked == true;

        Dictionary<string, string> spawnConfigs = [];
        foreach ((string key, string value) in ParseKeyValueLines(spawnConfigsTextBox.Text, "Spawn Configs", errors))
        {
            if (!spawnConfigs.TryAdd(key, value)) errors.Add($"Spawn Configs: \"{key}\" is listed more than once");
        }

        // An empty list is left for export to catch, so a new map's other properties can be saved before it has storm presets
        List<StormConfig> stormConfigs = ParseStormConfigs(stormConfigsTextBox.Text, errors);
        if (stormConfigs.Count > 0) errors.AddRange(StormConfig.GetErrors(stormConfigs));

        return latestMapModel with
        {
            mapDisplayName = displayNameTextBox.Text.Trim(),
            gameMode = (GameModeType)gameModeComboBox.SelectedItem,
            hideStormInMoonPearlMode = hideStormInMoonPearlModeCheckBox.IsChecked == true,
            defaultGameModeSettings = settings,
            stormConfigs = stormConfigs,
            tips = ParseTips(tipsTextBox.Text),
            spawnConfigs = spawnConfigs.Count > 0 ? spawnConfigs : null,
        };
    }

    static string FormatStormConfigs(List<StormConfig> configs)
    {
        return string.Join("\n\n", configs.Select(config =>
        {
            List<string> lines = [
                config.name,
                $"{WaitKey}: {string.Join(", ", config.waitSecondsByCircle)}",
                $"{ShrinkKey}: {string.Join(", ", config.shrinkSecondsByCircle)}"
            ];
            if (config.radiusPercentByCircle is int?[] radii)
            {
                lines.Add($"{RadiusKey}: {(radii.Length > 0 ? string.Join(", ", radii) : NoRadiiValue)}");
            }
            return string.Join("\n", lines);
        }));
    }

    // Presets are separated by blank lines. Each starts with its name, followed by its wait and shrink lines
    static List<StormConfig> ParseStormConfigs(string text, List<string> errors)
    {
        List<StormConfig> configs = [];
        string trimmedText = string.Join("\n", text.Replace("\r\n", "\n").Split('\n').Select(line => line.Trim()));
        foreach (string block in trimmedText.Split("\n\n").Select(block => block.Trim('\n')).Where(block => block != ""))
        {
            string[] lines = block.Split('\n');
            if (lines[0].Contains(':'))
            {
                errors.Add($"Storm Presets: each preset must start with a name line, but one starts with \"{lines[0]}\"");
                continue;
            }
            StormConfig config = new() { name = lines[0] };
            string label = $"Storm Presets \"{config.name}\"";
            HashSet<string> seenKeys = [];
            foreach ((string key, string value) in ParseKeyValueLines(string.Join("\n", lines.Skip(1)), label, errors))
            {
                if (!seenKeys.Add(key.ToLowerInvariant()))
                {
                    errors.Add($"{label}: \"{key}\" is listed more than once");
                    continue;
                }

                string fieldName = $"{label} {key}";
                switch (key.ToLowerInvariant())
                {
                    case WaitKey:
                        if (ParseSeconds(value, fieldName, errors) is int[] waits) config.waitSecondsByCircle = waits;
                        break;
                    case ShrinkKey:
                        if (ParseSeconds(value, fieldName, errors) is int[] shrinks) config.shrinkSecondsByCircle = shrinks;
                        break;
                    case RadiusKey:
                        if (ParseRadii(value, fieldName, errors) is int?[] radii) config.radiusPercentByCircle = radii;
                        break;
                    default:
                        errors.Add($"{label}: \"{key}\" isn't {WaitKey}, {ShrinkKey} or {RadiusKey}");
                        break;
                }
            }
            configs.Add(config);
        }
        return configs;
    }

    static int[]? ParseSeconds(string text, string fieldName, List<string> errors)
    {
        List<int> values = [];
        foreach (string part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, out int value))
            {
                errors.Add($"{fieldName}: \"{part}\" isn't a whole number");
                return null;
            }
            values.Add(value);
        }
        return values.ToArray();
    }

    // Blank entries take the default radius, i.e. "40, , 10", and trailing blanks are dropped. "none" is an empty list, which keeps
    // plain halving instead of using Default's radii
    static int?[]? ParseRadii(string text, string fieldName, List<string> errors)
    {
        if (text.Equals(NoRadiiValue, StringComparison.OrdinalIgnoreCase)) return [];
        List<int?> values = [];
        foreach (string part in text.Split(',', StringSplitOptions.TrimEntries))
        {
            if (part == "")
            {
                values.Add(null);
                continue;
            }
            if (!int.TryParse(part, out int value))
            {
                errors.Add($"{fieldName}: \"{part}\" isn't a whole number");
                return null;
            }
            values.Add(value);
        }
        while (values.Count > 0 && values[^1] == null) values.RemoveAt(values.Count - 1);
        return values.ToArray();
    }

    static List<List<string>> ParseTips(string text)
    {
        List<List<string>> tips = [];
        List<string> pages = [];
        List<string> pageLines = [];

        void EndPage()
        {
            if (pageLines.Count > 0) pages.Add(string.Join("\n", pageLines));
            pageLines = [];
        }

        void EndTip()
        {
            EndPage();
            if (pages.Count > 0) tips.Add(pages);
            pages = [];
        }

        foreach (string rawLine in text.Replace("\r\n", "\n").Split('\n'))
        {
            string line = rawLine.TrimEnd();
            if (line.Trim() == TipSeparator) EndTip();
            else if (line.Trim() == "") EndPage();
            else pageLines.Add(line);
        }
        EndTip();
        return tips;
    }

    static List<(string key, string value)> ParseKeyValueLines(string text, string fieldName, List<string> errors)
    {
        List<(string key, string value)> pairs = [];
        foreach (string rawLine in text.Replace("\r\n", "\n").Split('\n'))
        {
            string line = rawLine.Trim();
            if (line == "") continue;
            int colonIndex = line.IndexOf(':');
            if (colonIndex <= 0 || colonIndex == line.Length - 1)
            {
                errors.Add($"{fieldName}: \"{line}\" must be in the form key: value");
                continue;
            }
            pairs.Add((line[..colonIndex].Trim(), line[(colonIndex + 1)..].Trim()));
        }
        return pairs;
    }

    // Only values differing from the defaults are written, matching how map.json is hand-written
    static string SerializeSparse(MapModel mapModel)
    {
        JsonObject json = JsonNode.Parse(JsonHelpers.SerializeToJson(mapModel))!.AsObject();
        JsonObject defaults = JsonNode.Parse(JsonHelpers.SerializeToJson(new MapModel { defaultGameModeSettings = new GameModeSettings() }))!.AsObject();
        RemoveDefaults(json, defaults);
        // Max choice items always comes from the game mode
        (json["defaultGameModeSettings"] as JsonObject)?.Remove(nameof(GameModeSettings.maxChoiceItems));
        if (json["defaultGameModeSettings"] is JsonObject { Count: 0 }) json.Remove("defaultGameModeSettings");
        return json.ToJsonString(indentedOptions);
    }

    static void RemoveDefaults(JsonObject json, JsonObject defaults)
    {
        foreach (string key in json.Select(pair => pair.Key).ToList())
        {
            JsonNode? defaultValue = defaults[key];
            if (json[key] is JsonObject childJson && defaultValue is JsonObject childDefaults)
            {
                RemoveDefaults(childJson, childDefaults);
            }
            else if (defaultValue != null && JsonNode.DeepEquals(json[key], defaultValue))
            {
                json.Remove(key);
            }
        }
    }
}
