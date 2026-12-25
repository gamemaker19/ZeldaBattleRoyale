namespace Royale2D
{
    // Cuccos and fish turn into their bone form in the twilight, anywhere on the dark world in moon pearl mode, or for a while after magic powder,
    // poofing on each change like NPCs
    public class BoneFormComponent : Component
    {
        public bool isBone;
        bool initialized;
        int powderTime;
        PoofComponent poofComponent;

        // The first check waits for Update, since map actors are created before the world's storm exists
        // poofOnFirstCheck is for ones that appear mid-match, to show them changing even if they start out where they're bones
        public BoneFormComponent(Actor actor, PoofComponent poofComponent, bool poofOnFirstCheck = false) : base(actor)
        {
            this.poofComponent = poofComponent;
            initialized = poofOnFirstCheck;
        }

        public override void Update()
        {
            base.Update();
            if (powderTime > 0) powderTime--;
            bool shouldBeBone = ShouldBeBone();
            if (!initialized)
            {
                initialized = true;
                isBone = shouldBeBone;
                return;
            }
            if (shouldBeBone == isBone) return;

            isBone = shouldBeBone;
            if (isBone) poofComponent.Poof();
            else poofComponent.Unpoof();
        }

        public void Powder(int frames)
        {
            powderTime = frames;
        }

        bool ShouldBeBone()
        {
            if (powderTime > 0) return true;
            World world = actor.section.world;
            if (world.IsDarkWorld() && world.IsMoonPearlMode()) return true;
            return world.storm.IsPosUnderStormEffect(actor.pos, actor.section);
        }

        public string GetSpriteName(string spriteName)
        {
            if (!isBone) return spriteName;
            return spriteName switch
            {
                "cucco_idle" => "cucco_bone_idle",
                "cucco_move" => "cucco_bone_move",
                "cucco_panic" => "cucco_bone_panic",
                "cucco_panic_lifted" => "cucco_bone_panic_lifted",
                "cucco_fly" => "cucco_bone_fly",
                "fish" => "fish_bone",
                _ => spriteName
            };
        }
    }
}
