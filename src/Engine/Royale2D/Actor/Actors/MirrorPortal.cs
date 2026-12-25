namespace Royale2D
{
    // Left where a magic mirror user warped from. Anyone standing on it can take it (TakePortalPA) to warp to where they went, then it flashes out like pickups do
    public class MirrorPortal : Actor
    {
        // Matches pickups for now, but kept separate so it can be tuned on its own
        const int LifetimeFrames = 13 * 60;
        const int FlashStartFrames = 10 * 60;
        const int FlashToggleFrames = 2;

        public readonly Character owner;
        // Where the mirror user stood, for bots to path to
        public readonly GridCoords coords;
        public readonly WorldSection destSection;
        public readonly FdPoint destPos;
        int time;

        public MirrorPortal(WorldSection section, FdPoint pos, GridCoords coords, Character owner, WorldSection destSection, FdPoint destPos) : base(section, pos, "portal")
        {
            this.owner = owner;
            this.coords = coords;
            this.destSection = destSection;
            this.destPos = destPos;
            AddComponent(new ColliderComponent(this));
            // Below every actor and shadow, see LayerOffsetGroundFx
            zLayerOffset = ZIndex.LayerOffsetGroundFx;
            renderYOverride = int.MinValue;
            world.mirrorPortals.Add(this);
        }

        public override Character? GetOwnerCharacter()
        {
            return owner;
        }

        public override void Update()
        {
            base.Update();
            time++;
            if (time >= LifetimeFrames)
            {
                world.mirrorPortals.Remove(this);
                DestroySelf();
                return;
            }
            if (time >= FlashStartFrames && time % FlashToggleFrames == 0) visible = !visible;
        }

    }
}
