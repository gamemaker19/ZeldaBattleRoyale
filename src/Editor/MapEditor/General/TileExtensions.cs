using Editor;
using Shared;

namespace MapEditor;

public record TileShapeToDraw(MyRect? rect, MyShape? shape);

public static class TileExtensions
{
    public static int? GetAnimationId(this Tile tile, State state)
    {
        return state.tileAnimationSC.GetTileAnimationId(tile);
    }

    public static TileShapeToDraw? GetHitboxShapeToDraw(this Tile tile, int i, int j, Tileset tileset)
    {
        TileHitboxMode hitboxMode = tile.hitboxMode;
        int TS = tileset.TS;

        if (hitboxMode == TileHitboxMode.FullTile)
        {
            return new TileShapeToDraw(new GridCoords(i, j).GetRect(TS), null);
        }

        var x = j * TS;
        var y = i * TS;
        var x2 = (j + 1) * TS;
        var y2 = (i + 1) * TS;
        var topLeftPt = new MyPoint(x, y);
        var topRightPt = new MyPoint(x2, y);
        var botLeftPt = new MyPoint(x, y2);
        var botRightPt = new MyPoint(x2, y2);

        if (hitboxMode == TileHitboxMode.DiagBotLeft)
        {
            return new TileShapeToDraw(null, new MyShape([topLeftPt, botRightPt, botLeftPt]));
        }
        else if (hitboxMode == TileHitboxMode.DiagBotRight)
        {
            return new TileShapeToDraw(null, new MyShape([botLeftPt, botRightPt, topRightPt]));
        }
        else if (hitboxMode == TileHitboxMode.DiagTopLeft)
        {
            return new TileShapeToDraw(null, new MyShape([topLeftPt, topRightPt, botLeftPt]));
        }
        else if (hitboxMode == TileHitboxMode.DiagTopRight)
        {
            return new TileShapeToDraw(null, new MyShape([topLeftPt, topRightPt, botRightPt]));
        }
        else
        {
            return null;
        }
    }
}
