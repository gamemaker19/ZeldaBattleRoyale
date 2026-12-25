namespace Shared;

// map.json spawnConfigs map a team setup key (team sizes smallest first, i.e. "1v2") to comma separated spawn point names.
// Positions are handed out in order, team by team, so "1v2": "a,d,e" puts team 1 at a and team 2 at d and e
public static class SpawnConfigs
{
    public static readonly List<string> SupportedKeys = ["1v1", "1v1v1", "1v1v1v1", "2v2", "1v2", "1v3"];

    // A spawn point's properties hold its facing direction, blank meaning down
    public static readonly List<string> Directions = ["up", "down", "left", "right"];

    public static string GetKey(IEnumerable<int> teamSizes)
    {
        return string.Join("v", teamSizes.Order());
    }

    public static List<int> GetTeamSizes(string key)
    {
        return key.Split('v').Select(int.Parse).ToList();
    }

    public static List<string> GetPositionNames(string value)
    {
        return value.Split(',').Select(name => name.Trim()).Where(name => name.Length > 0).ToList();
    }

    public static bool IsValidDirection(string? properties)
    {
        return string.IsNullOrWhiteSpace(properties) || Directions.Contains(properties.Trim());
    }
}
