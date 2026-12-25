using Shared;

namespace MapEditor;

public class TileTags
{
    public static readonly string[] predefinedTileTags =
    [
        TileTag.LedgeLeft,
        TileTag.LedgeRight,
        TileTag.LedgeUp,
        TileTag.LedgeDown,
        TileTag.LedgeUpLeft,
        TileTag.LedgeUpRight,
        TileTag.LedgeDownLeft,
        TileTag.LedgeDownRight,
        TileTag.LedgeHeightContributor,
        TileTag.SlopeLeft,
        TileTag.SlopeRight,
        TileTag.SlopeUp,
        TileTag.SlopeDown,
        TileTag.SlopeUpLeft,
        TileTag.SlopeUpRight,
        TileTag.SlopeDownLeft,
        TileTag.SlopeDownRight,
        TileTag.Water,
        TileTag.ShallowWater,
        TileTag.WaterfallLedge,
        TileTag.WaterfallSlope,
        TileTag.TallGrass,
        TileTag.Steps,
        TileTag.Stair,
        TileTag.Pit,
        TileTag.PitEntrance,
        TileTag.Spikes,
        TileTag.Cactus,
        TileTag.Invisible,
        TileTag.NoPath,
        TileTag.ProjFlyOver,
        TileTag.Hookable,
        TileTag.Diggable,
        TileTag.LandMineBuryable
    ];

    // Number tags: on a ledge, how many tiles it drops. Elsewhere 2-9 pick numbered variants of tile driven sprites, i.e. wade_water2
    public static string displayTileTags => string.Join('\n', predefinedTileTags) + $"\n0-{TileTag.MaxNumber}";

    public static List<string> GetInvalidTags(string? tagsCsv)
    {
        return Tile.ParseTagsCsv(tagsCsv).Where(tag => !predefinedTileTags.Contains(tag) && !TileTag.TryParseNumber(tag, out _)).ToList();
    }
}
