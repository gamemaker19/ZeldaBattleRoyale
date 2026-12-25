using SFML.Graphics;
using Shared;

namespace Royale2D
{
    public class Sprite
    {
        // SHARED FIELDS
        public List<Frame> frames = new List<Frame>();
        public List<Hitbox> hitboxes = new List<Hitbox>();
        public int loopStartFrame = 0;
        public string alignment = Alignment.Center;
        public string wrapMode = WrapMode.Once;
        public string spritesheetName;
        // END SHARED FIELDS

        public Texture? texture;
        public string name = "";
        public BlockDirs blockDirs = BlockDirTable.Default;

        public Sprite(List<Frame> frames, string spritesheetName)
        {
            this.frames = frames;
            this.spritesheetName = spritesheetName;
        }

        public void Init(string name)
        {
            this.name = name;
            blockDirs = BlockDirTable.Get(name);
            FillHigherSwordHitboxes(hitboxes);
            foreach (Frame frame in frames)
            {
                frame.InitRenderTags();
                FillHigherSwordHitboxes(frame.hitboxes);
            }
            if (spritesheetName.IsSet())
            {
                texture = Assets.GetSpritesheetTexture(spritesheetName);
            }
        }

        // A sword3 or sword4 hitbox only needs to be in a sprite where it differs from sword2's, so a list without one uses sword2's
        static void FillHigherSwordHitboxes(List<Hitbox> hitboxes)
        {
            if (!hitboxes.Any(h => h.tags == "sword2")) return;
            foreach (string tag in (string[])["sword3", "sword4"])
            {
                if (hitboxes.Any(h => h.tags == tag)) continue;
                List<Hitbox> sword2Hitboxes = hitboxes.Where(h => h.tags == "sword2").ToList();
                foreach (Hitbox sword2Hitbox in sword2Hitboxes)
                {
                    hitboxes.Add(new Hitbox { tags = tag, rect = sword2Hitbox.rect });
                }
            }
        }

        public int GetAnimDuration()
        {
            int duration = 0;
            foreach (Frame frame in frames)
            {
                duration += frame.duration;
            }
            return duration;
        }

        // The frame a looping animation started at time 0 is on at the given time, for sprites drawn without a SpriteInstance
        public int GetLoopFrameIndex(int time)
        {
            int frameTime = time % Math.Max(GetAnimDuration(), 1);
            for (int i = 0; i < frames.Count; i++)
            {
                frameTime -= frames[i].duration;
                if (frameTime < 0) return i;
            }
            return 0;
        }

        // Only use Render() on sprite directly if it doesn't matter that everyone shares the same instance for the sprite, otherwise use a local SpriteInstance
        public SpriteInstance? spriteInstance;
        public void Render(Drawer drawer, float x, float y, int frameIndex, ZIndex zIndex = default, float overrideXScale = 1, float overrideYScale = 1, Texture? overrideTexture = null)
        {
            if (spriteInstance == null)
            {
                spriteInstance = new SpriteInstance(name);
            }
            spriteInstance.ChangeFrameIndex(frameIndex);
            spriteInstance.Render(drawer, x, y, zIndex, xScale: overrideXScale, yScale: overrideYScale, overrideTexture: overrideTexture);
        }

        public void Render(Drawer drawer, Point pos, int frameIndex, ZIndex zIndex = default)
        {
            Render(drawer, pos.x, pos.y, frameIndex, zIndex);
        }
    }
}
