namespace Shared;

// A named storm (twilight) timing preset. Maps list theirs in map.json, and a match picks one by name (GameModeSettings.stormConfigName),
// so a saved choice like "Fast" carries over to other maps that have a preset with the same name. Maps without it fall back to Default
public record StormConfig
{
    public const string DefaultName = "Default";

    public string name = "";

    // One entry per phase: how long the storm waits before it shrinks, and how long the shrink takes. Each phase halves the safe
    // zone, starting from a circle covering the whole map, except the last, which shrinks it to nothing. Index 0's wait starts right
    // after the battle bus phase, if any
    public int[] waitSecondsByCircle = [];
    public int[] shrinkSecondsByCircle = [];
    // Optional, as is each entry: the radius after each phase as a percentage of the starting circle's. A missing entry halves the
    // previous one, or is 0 for the last phase. Presets without the array use Default's
    public int?[]? radiusPercentByCircle;

    public int?[]? GetRadiusPercentByCircle(List<StormConfig> configs)
    {
        return radiusPercentByCircle ?? configs.FirstOrDefault(config => config.name == DefaultName)?.radiusPercentByCircle;
    }

    // Also catches a missing Default, which the engine falls back to when a match's preset name isn't on the map
    public static List<string> GetErrors(List<StormConfig> configs)
    {
        List<string> errors = [];
        if (!configs.Any(config => config.name == DefaultName))
        {
            errors.Add($"Storm configs need one named \"{DefaultName}\".");
        }
        foreach (string duplicateName in configs.GroupBy(config => config.name).Where(g => g.Count() > 1).Select(g => g.Key))
        {
            errors.Add($"More than one storm config is named \"{duplicateName}\".");
        }

        foreach (StormConfig config in configs)
        {
            string label = $"Storm config \"{config.name}\"";
            if (string.IsNullOrWhiteSpace(config.name)) errors.Add("A storm config has no name.");
            if (config.waitSecondsByCircle.Length == 0) errors.Add($"{label}: wait needs at least one value.");
            if (config.waitSecondsByCircle.Length != config.shrinkSecondsByCircle.Length) errors.Add($"{label}: wait and shrink need the same number of values, one per phase.");
            if (config.waitSecondsByCircle.Any(seconds => seconds < 0)) errors.Add($"{label}: wait seconds can't be negative.");
            if (config.shrinkSecondsByCircle.Length == 0) errors.Add($"{label}: shrink needs at least one value.");
            if (config.shrinkSecondsByCircle.Any(seconds => seconds < 1)) errors.Add($"{label}: shrink seconds must be at least 1.");
            AddRadiusErrors(config, configs, label, errors);
        }
        return errors;
    }

    static void AddRadiusErrors(StormConfig config, List<StormConfig> configs, string label, List<string> errors)
    {
        if (config.GetRadiusPercentByCircle(configs) is not int?[] radii) return;
        // Default's radii past a shorter preset's phases are just unused
        if (config.radiusPercentByCircle != null && radii.Length > config.shrinkSecondsByCircle.Length)
        {
            errors.Add($"{label}: radius has {radii.Length} values, more than its {config.shrinkSecondsByCircle.Length} phases.");
        }
        if (config.radiusPercentByCircle == null) label += $" (radius from {DefaultName})";

        float[] percents = GetRadiusPercentsByCircle(config.shrinkSecondsByCircle.Length, radii);
        for (int i = 0; i < radii.Length && i < percents.Length; i++)
        {
            if (radii[i] is not int percent) continue;
            float prevPercent = i == 0 ? 100 : percents[i - 1];
            if (percent < 0) errors.Add($"{label}: radius {percent}% can't be negative.");
            else if (percent > prevPercent)
            {
                string prevName = i == 0 ? "the starting circle's 100" : $"phase {i}'s {prevPercent:0.#}";
                errors.Add($"{label}: phase {i + 1}'s radius {percent}% can't be bigger than {prevName}%.");
            }
        }
    }

    // Editor only, since floats aren't netcode safe. Mirrors the engine Storm's radius per phase, as a percentage of its starting circle's
    public static float[] GetRadiusPercentsByCircle(int phaseCount, int?[]? radiusPercentByCircle)
    {
        float[] percents = new float[phaseCount];
        float percent = 100;
        for (int i = 0; i < phaseCount; i++)
        {
            if (radiusPercentByCircle != null && i < radiusPercentByCircle.Length && radiusPercentByCircle[i] is int setPercent) percent = setPercent;
            else if (i == phaseCount - 1) percent = 0;
            else percent /= 2;
            percents[i] = percent;
        }
        return percents;
    }
}
