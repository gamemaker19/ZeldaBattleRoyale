using SFML.Graphics;
using Shared;

namespace Royale2D
{
    public class Frame
    {
        public IntRect rect { get; set; }
        public int duration { get; set; }
        public IntPoint offset { get; set; }
        public List<Hitbox> hitboxes { get; set; }
        public List<Drawbox> drawboxes { get; set; }
        public List<POI> POIs { get; set; }
        public int zIndex { get; set; }
        public string tags { get; set; } = "";
        public string spritesheetName { get; set; } = "";
        public Texture? texture;
        // From "rot<degrees>" (clockwise), "flipX" and "flipY" tags, parsed once on load by InitRenderTags
        public float rotDegrees;
        public bool flipX;
        public bool flipY;
        public bool hasEffectPOIs;

        public Frame(IntRect rect, int duration, IntPoint offset, string spritesheetName)
        {
            this.rect = rect;
            this.duration = duration;
            this.offset = offset;
            this.spritesheetName = spritesheetName;
            this.hitboxes = new List<Hitbox>();
            this.POIs = new List<POI>();
            this.drawboxes = new List<Drawbox>();
            if (spritesheetName.IsSet())
            {
                this.texture = Assets.GetSpritesheetTexture(spritesheetName);
            }
        }

        public void InitRenderTags()
        {
            flipX = tags == "flipX";
            flipY = tags == "flipY";
            rotDegrees = tags.StartsWith("rot") && int.TryParse(tags.AsSpan(3), out int degrees) ? degrees : 0;
            foreach (POI poi in POIs)
            {
                poi.InitEffectTags();
                if (poi.animSpriteName != null || poi.soundName != null) hasEffectPOIs = true;
            }
        }

        // Exported "z" tags hold the baked jump height as a y offset, i.e. "z-21" is 21 above ground
        public Fd? GetZTagHeight()
        {
            if (tags.Length < 2 || tags[0] != 'z' || (tags[1] != '-' && tags[1] != '+')) return null;
            if (!int.TryParse(tags.AsSpan(1), out int yOffset)) return null;
            return Fd.New(-yOffset);
        }
    }
}
