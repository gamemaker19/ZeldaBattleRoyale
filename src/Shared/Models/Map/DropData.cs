namespace Shared;

// fluteDropTileCoordHashes: extra tiles only the flute bird can drop off at, on top of dropTileCoordHashes which everything uses
// (battle bus, flute, moon pearls, storm centers). Kept disjoint from dropTileCoordHashes
public record DropData(
    HashSet<int> dropTileCoordHashes,
    HashSet<int> fluteDropTileCoordHashes
)
{
    public static DropData New()
    {
        return new([], []);
    }

    public DropData Normalized()
    {
        return this with
        {
            dropTileCoordHashes = dropTileCoordHashes ?? [],
            fluteDropTileCoordHashes = fluteDropTileCoordHashes ?? []
        };
    }

    public bool IsDropTile(int coordHash, bool allowFluteOnly)
    {
        return dropTileCoordHashes.Contains(coordHash) || (allowFluteOnly && fluteDropTileCoordHashes.Contains(coordHash));
    }
}
