namespace Shared;

// Tile tag names, as stored in tileset data and offered in the map editor
public static class TileTag
{
    public const string LedgeLeft = "ledgeleft";
    public const string LedgeRight = "ledgeright";
    public const string LedgeUp = "ledgeup";
    public const string LedgeDown = "ledgedown";
    public const string LedgeUpLeft = "ledgeul";
    public const string LedgeUpRight = "ledgeur";
    public const string LedgeDownLeft = "ledgedl";
    public const string LedgeDownRight = "ledgedr";
    public const string LedgeHeightContributor = "ledgehc";
    public const string SlopeLeft = "slopeleft";
    public const string SlopeRight = "sloperight";
    public const string SlopeUp = "slopeup";
    public const string SlopeDown = "slopedown";
    public const string SlopeUpLeft = "slopeul";
    public const string SlopeUpRight = "slopeur";
    public const string SlopeDownLeft = "slopedl";
    public const string SlopeDownRight = "slopedr";
    public const string Water = "water";
    public const string ShallowWater = "swater";
    public const string WaterfallLedge = "wfledge";
    public const string WaterfallSlope = "wfslope";
    public const string TallGrass = "tallgrass";
    public const string Steps = "steps";
    public const string Stair = "stair";
    public const string Pit = "pit";
    public const string PitEntrance = "pitentrance";
    public const string Spikes = "spikes";
    public const string Cactus = "cactus";
    public const string Invisible = "invisible";
    public const string NoPath = "nopath";
    public const string ProjFlyOver = "projflyover";
    public const string Hookable = "hookable";
    public const string Diggable = "diggable";
    // Land mines can be buried here as well as on diggable tiles, without the shovel digging it
    public const string LandMineBuryable = "landmine";

    public static readonly string[] StraightLedges = [LedgeLeft, LedgeRight, LedgeUp, LedgeDown];
    public static readonly string[] DiagonalLedges = [LedgeUpLeft, LedgeUpRight, LedgeDownLeft, LedgeDownRight];

    public const int MaxNumber = 99;

    // Number tags are whole numbers 0-99. On a ledge, one from 1 up sets how many tiles it drops, else it's a sprite variant (see TileData.spriteVariant)
    public static bool TryParseNumber(string tag, out int number)
    {
        return int.TryParse(tag, out number) && number >= 0 && number <= MaxNumber && number.ToString() == tag;
    }

    public static int? GetNumber(IEnumerable<string> tags)
    {
        foreach (string tag in tags)
        {
            if (TryParseNumber(tag, out int number)) return number;
        }
        return null;
    }

    public static bool HasLedge(IEnumerable<string> tags)
    {
        return tags.Any(tag => StraightLedges.Contains(tag) || DiagonalLedges.Contains(tag));
    }

    // 0 if the ledge's drop is measured from the tiles past it instead
    public static int GetCustomLedgeTiles(IEnumerable<string> tags)
    {
        int? number = GetNumber(tags);
        return number > 0 && HasLedge(tags) ? number.Value : 0;
    }
}
