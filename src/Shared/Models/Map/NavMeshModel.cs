namespace Shared;

public record NavMeshModel(
    List<NavMeshNodeModel> nodes,
    Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>>? blockingTileClumpsByLink = null,
    // Only populated on export
    Dictionary<int, List<GridCoords>>? tilePathsByLink = null
)
{
    public static int GetLinkKey(int startNodeId, int endNodeId)
    {
        return GetPackedLinkKey(startNodeId, endNodeId);
    }

    // Keep both key strategies here so changing the exported shape later is localized.
    public static int GetPackedLinkKey(int startNodeId, int endNodeId)
    {
        return startNodeId << 16 | (endNodeId & 0xFFFF);
    }

    public static string GetStringLinkKey(int startNodeId, int endNodeId)
    {
        return startNodeId + "_" + endNodeId;
    }
}

public record NavMeshLinkBlockingTileClumpModel(
    int tileClumpId,
    string tileClumpName,
    GridCoords topLeftCoords
);

public record NavMeshNodeModel(
    int id,
    NavMeshNodeType type,
    GridCoords coords,
    List<int> neighbors,
    // Only populated on export
    string? mapSection = null,
    string? entranceName = null,
    GridCoords? chestCoords = null
);

public enum NavMeshNodeType
{
    Default,
    Entrance,
    Chest,
    // One per fountain, linked in game to the fairy actors around it
    Fairy,
    BigFairy,
    // One per whirlpool, at its center. The two of a pair link to each other, a jump across the section with no tile path
    Whirlpool
}

public static class NavMeshNodeTypes
{
    // Only a pair links two whirlpool nodes, since generated nodes otherwise only link to manual ones
    public static bool IsWhirlpoolJump(NavMeshNodeType from, NavMeshNodeType to)
    {
        return from == NavMeshNodeType.Whirlpool && to == NavMeshNodeType.Whirlpool;
    }
}
