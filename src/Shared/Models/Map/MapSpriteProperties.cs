namespace Shared;

public enum MapSpriteZ
{
    ground,     // Above the tiles, below everything else
    below,      // Below actors
    actor,      // Y-sorted with actors
    above,      // Above actors, below tiles on higher layers
    top,        // Above every map layer
}

// A MapSprite instance's properties: <sprite name>[,<z order>], with the z order defaulting to actor
public record MapSpriteProperties(string spriteName, MapSpriteZ z)
{
    public static readonly string[] ZNames = Enum.GetNames<MapSpriteZ>();

    public static MapSpriteProperties? TryParse(string? properties)
    {
        string[] pieces = (properties ?? "").Split(',', StringSplitOptions.TrimEntries);
        if (pieces.Length > 2 || pieces[0].Length == 0) return null;
        if (pieces.Length == 1) return new MapSpriteProperties(pieces[0], MapSpriteZ.actor);
        if (!ZNames.Contains(pieces[1])) return null;
        return new MapSpriteProperties(pieces[0], Enum.Parse<MapSpriteZ>(pieces[1]));
    }
}
