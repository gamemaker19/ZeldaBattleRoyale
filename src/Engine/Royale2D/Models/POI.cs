namespace Royale2D
{
    public class POI
    {
        public string tags { get; set; }
        public int x { get; set; }
        public int y { get; set; }
        // From comma separated "anim:<sprite>" and "sound:<sound>" tags (sound names can have spaces), played when its frame starts. Parsed once on load by InitEffectTags
        public string? animSpriteName;
        public string? soundName;

        public POI(string tags, int x, int y)
        {
            this.tags = tags;
            this.x = x;
            this.y = y;
        }

        public void InitEffectTags()
        {
            // Untagged POIs are exported with null tags
            if (string.IsNullOrEmpty(tags)) return;
            foreach (string tag in tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (tag.StartsWith("anim:")) animSpriteName = tag["anim:".Length..];
                else if (tag.StartsWith("sound:")) soundName = tag["sound:".Length..];
            }
        }

        public IntRect getRect
        {
            get
            {
                return new IntRect(x - 2, y - 2, x + 2, y + 2);
            }
        }
    }
}
