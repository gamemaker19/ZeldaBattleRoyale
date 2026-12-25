using Shared;

namespace Royale2D
{
    public class TileAnimation
    {
        public int duration;
        public int frameIndex;
        public int frameNum;
        public List<TileData> tiles;

        public TileData currentTile => tiles[frameIndex];

        public TileAnimation(int tileId, Dictionary<int, TileData> allTiles, TileAnimationModel model)
        {
            tiles = model.tileIds.SelectList(id => allTiles[id]);
            duration = model.duration ?? 10;
            frameIndex = tiles.FindIndex(tile => tile.id == tileId);
        }

        public void Update()
        {
            frameNum++;
            if (frameNum >= duration)
            {
                frameNum = 0;
                frameIndex++;
                if (frameIndex >= tiles.Count)
                {
                    frameIndex = 0;
                }
            }
        }
    }
}
