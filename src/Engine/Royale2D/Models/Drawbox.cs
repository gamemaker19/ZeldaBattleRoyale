using SFML.Graphics;

namespace Royale2D
{
    public class Drawbox
    {
        public Point pos;
        public string spritesheetName;
        public IntRect rect;
        public string tags;
        public int zIndex;

        public Texture texture;

        public Drawbox(Point pos, string spritesheetName, IntRect rect, string tags)
        {
            this.pos = pos;
            this.spritesheetName = spritesheetName;
            this.rect = rect;
            // Untagged drawboxes have no tags key in json, since empty strings aren't serialized
            this.tags = tags ?? "";
            texture = Assets.GetSpritesheetTexture(spritesheetName);
        }
    }
}
