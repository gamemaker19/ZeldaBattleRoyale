using Shared;

namespace MapEditor;

public static class TileGroups
{
    // Splits tiles into groups of ones that touch, corners included, or that have at most maxGap tiles between them
    public static List<List<GridCoords>> Group(IEnumerable<GridCoords> tiles, int maxGap = 1)
    {
        List<List<GridCoords>> groups = [];
        HashSet<GridCoords> remaining = [.. tiles];
        int reach = maxGap + 1;
        while (remaining.Count > 0)
        {
            GridCoords first = remaining.First();
            remaining.Remove(first);
            List<GridCoords> group = [first];
            for (int index = 0; index < group.Count; index++)
            {
                for (int i = -reach; i <= reach; i++)
                {
                    for (int j = -reach; j <= reach; j++)
                    {
                        GridCoords neighbor = group[index].AddIJ(i, j);
                        if (remaining.Remove(neighbor)) group.Add(neighbor);
                    }
                }
            }
            groups.Add(group);
        }
        return groups;
    }
}
