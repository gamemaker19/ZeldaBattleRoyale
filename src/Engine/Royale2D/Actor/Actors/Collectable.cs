namespace Royale2D
{
    public class Collectable : Actor
    {
        public bool drift;
        public int driftState;
        public int driftTime;
        public FdPoint origPos;
        public string origSpriteName = "";
        const int DriftAmp = 10;
        const int DriftTimeMod = 3;
        static readonly Fd DriftZVel = -Fd.New(0, 15);
        public ZComponent zComponent;
        public WadeComponent wadeComponent;
        CollectableComponent collectableComponent;
        Character? tossedBy;
        int tossedFrame;

        public Collectable(
            WorldSection section,
            FdPoint pos,
            string spriteName,
            bool launchUp,
            FdPoint unitVelDir = default,
            bool showQuantity = false,
            bool shouldFade = true,
            bool drift = false,
            int healthGain = 0,
            int magicGain = 0,
            int rupeeGain = 0,
            int arrowGain = 0,
            Fd extraStartZ = default
        ) : base(section, pos, spriteName)
        {
            AddComponent(new ColliderComponent(this, false, false));
            AddComponent(new ShadowComponent(this, ShadowType.Small));

            wadeComponent = AddComponent(new WadeComponent(this));
            collectableComponent = AddComponent(new CollectableComponent(
                this,
                shouldFade && !PlaytestFlags.PickupsNeverFade,
                delay: 0, 
                healthGain: healthGain, 
                magicGain: magicGain, 
                rupeeGain: rupeeGain,
                arrowGain: arrowGain
            ));
            
            int quantity = healthGain + magicGain + rupeeGain + arrowGain;
            if (showQuantity)
            {
                AddComponent(new QuantityComponent(this, quantity));
            }

            if (launchUp)
            {
                if (!drift)
                {
                    zComponent = AddComponent(new ZComponent(this, startZ: Fd.New(0, 10) + extraStartZ, zVel: 1, useGravity: true));
                }
                else
                {
                    zComponent = AddComponent(new ZComponent(this, startZ: Fd.New(0, 10) + extraStartZ, zVel: Fd.New(1, 50), useGravity: true));
                    origSpriteName = spriteName;
                    baseSpriteName = spriteName + "_drift";
                }
            }
            else
            {
                zComponent = AddComponent(new ZComponent(this));
            }
            zComponent.slidesDownSlopes = true;

            if (unitVelDir.IsNonZero())
            {
                AddComponent(new VelComponent(this, unitVelDir));
            }

            this.drift = drift;
            this.origPos = pos;
        }

        public Collectable(
            Actor creator,
            FdPoint pos,
            string spriteName,
            bool launchUp,
            FdPoint unitVelDir = default,
            bool showQuantity = false,
            bool shouldFade = true,
            bool drift = false,
            int healthGain = 0,
            int magicGain = 0,
            int rupeeGain = 0,
            int arrowGain = 0,
            Fd extraStartZ = default
        ) : this(creator.section, pos, spriteName, launchUp, unitVelDir, showQuantity, shouldFade, drift, healthGain, magicGain, rupeeGain, arrowGain, extraStartZ)
        {
        }

        public void MarkTossedBy(Character character)
        {
            tossedBy = character;
            tossedFrame = world.frameNum;
        }

        public bool wasTossed => tossedBy != null;
        public int rupeeGain => collectableComponent.rupeeGain;
        public int arrowGain => collectableComponent.arrowGain;

        public bool IsRecentTossBotsLeave(Character bot)
        {
            return FieldItem.IsRecentTossBotsLeave(tossedBy, tossedFrame, bot);
        }

        // Changes in place, keeping its fade timer so powder can't keep a pickup around, and anything fetching it
        public override bool TryPowderTransform()
        {
            if (collectableComponent.healthGain > 0)
            {
                collectableComponent.magicGain = Collectables.SmallMagicGain;
                collectableComponent.healthGain = 0;
                baseSpriteName = Collectables.SmallMagicSprite;
                if (drift) StopDrift();
                return true;
            }
            if (collectableComponent.magicGain == Collectables.SmallMagicGain)
            {
                collectableComponent.healthGain = Collectables.HeartHealthGain;
                collectableComponent.magicGain = 0;
                baseSpriteName = Collectables.HeartSprite;
                return true;
            }
            return false;
        }

        protected override int GetRenderSortY()
        {
            return GetGroundRenderSortY();
        }

        // Falls the rest of the way like any other pickup
        void StopDrift()
        {
            drift = false;
            xDir = 1;
            zComponent.useGravity = true;
            wadeComponent.disabled = false;
        }

        public override void Update()
        {
            base.Update();
            if (PlaytestFlags.CollectablesDrawBelowActors)
            {
                zLayerOffset = zComponent.HasLanded() ? ZIndex.LayerOffsetActorBelow : ZIndex.LayerOffsetActor;
            }
            if (drift)
            {
                // Launch up
                if (driftState == 0)
                {
                    if (zComponent.zVel < 0)
                    {
                        driftState = 1;
                        zComponent.useGravity = false;
                        wadeComponent.disabled = true;
                        zComponent.zVel = DriftZVel;
                        // Grabbable from under it while drifting, instead of only where it's drawn up in the air
                        zComponent.collidesAtGround = true;
                        // Drift sways around where the launch ended, so launch velocity (i.e. from shoveling) must stop here
                        origPos = pos;
                        if (GetComponent<VelComponent>() is VelComponent velComponent) velComponent.vel = FdPoint.Zero;
                    }
                }
                // Drifting down
                else if (driftState == 1)
                {
                    driftTime++;
                    Fd driftOffX = (DriftAmp * NetcodeSafeMath.SinD(driftTime * DriftTimeMod) * NetcodeSafeMath.SinD(driftTime * DriftTimeMod));
                    xDir = deltaPos.x >= 0 ? 1 : -1;
                    pos.x = origPos.x + driftOffX;
                    if (zComponent.z <= 0)
                    {
                        zComponent.z = 0;
                        zComponent.zVel = 0;
                        driftState = 2;
                        wadeComponent.disabled = false;
                        baseSpriteName = origSpriteName;
                    }
                }
            }
        }
    }
}
