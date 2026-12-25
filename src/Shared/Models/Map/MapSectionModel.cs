using System.Text.Json.Serialization;

namespace Shared;

public record MapSectionModel(
    string name,        // Not saved to disk, but in the model class to simplify runtime code
    bool? isScratch,    // Not saved to disk, but in the model class to simplify runtime code
    List<MapSectionLayerModel> layers,
    List<InstanceModel> instances,
    List<ZoneModel> zones,
    string defaultMusicName = "",
    string defaultEntranceDir = "",
    string defaultMaskColor = "",
    NavMeshModel? navMesh = null, // Engine doesn't use this and is set to null in export
    GridCoords? mainSectionChildPos = null,
    DropData? dropData = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    int baseLayerIndex = 0,  // Gameplay layer (collision, tile clumps, pathfinding). Layers below it are render-only underlays
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool isGamblingGame = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool isHighStakesGamblingGame = false,
    // The master sword pedestal's own section always hears its pull music. This adds more, i.e. the rest of the woods
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool hearsMasterSwordPullMusic = false,
    // Gladiator maps without drop tiles never allow it, whatever this says
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool allowsFlute = false,
    // Draws black past the section edges instead of tiling an edge tile there
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool blackPastEdges = false
)
{
    public int rowCount => layers[0].tileGrid.GetLength(0);
    public int colCount => layers[0].tileGrid.GetLength(1);

    // Don't expose this because it results in possibility of someone setting [] as the layers which is invalid, there must always be at least one layer
    private static MapSectionModel New(string name, bool isScratch, List<MapSectionLayerModel> layers)
    {
        return new(name, isScratch, layers, [], [], "", "", "", dropData: DropData.New(), allowsFlute: name == "main");
    }

    public static MapSectionModel New(string name, bool isScratch, int[,] initialTileGrid)
    {
        return New(name, isScratch, [new MapSectionLayerModel(initialTileGrid)]);
    }

    public static MapSectionModel New(string name, bool isScratch, int width, int height)
    {
        return New(name, isScratch, [new MapSectionLayerModel(width, height)]);
    }

    public static MapSectionModel New(string name, bool isScratch, MapSectionLayerModel initialLayer)
    {
        return New(name, isScratch, [initialLayer]);
    }

    public void AssertValidBaseLayerIndex()
    {
        if (baseLayerIndex < 0 || baseLayerIndex >= layers.Count)
        {
            throw new Exception($"Map section \"{name}\" has baseLayerIndex {baseLayerIndex} but only {layers.Count} layer(s).");
        }
    }

    public MapSectionModel Normalized()
    {
        return this with
        {
            layers = layers ?? [],
            instances = instances ?? [],
            zones = zones ?? [],
            defaultMusicName = defaultMusicName ?? "",
            defaultEntranceDir = defaultEntranceDir ?? "",
            defaultMaskColor = defaultMaskColor ?? "",
            dropData = dropData?.Normalized() ?? DropData.New()
        };
    }
}
