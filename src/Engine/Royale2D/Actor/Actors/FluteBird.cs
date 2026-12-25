using SFML.Graphics;

namespace Royale2D
{
    public class FluteBird : Actor
    {
        public ZComponent zComponent;
        public VelComponent velComponent;
        public ColliderComponent colliderComponent;

        public Character? carriedChar;
        public FdPoint startPos;

        public bool isDropOff;
        public bool shouldDrop;
        bool showChar;
        InventoryItem? summoningFlute;

        // It flies in from StartX to the left and leaves the same distance to the right, in an arc peaking at StartZ above the creator
        const int StartX = 200;
        const int StartZ = 200;
        const float ZAccFloat = 0.1f;
        // Distance from either end of the flight it takes to fade in or out
        const int FadeDist = 20;
        static readonly Fd ZAcc = Fd.New(ZAccFloat);
        static readonly Fd InitXVel = Fd.New((float)(Math.Abs(StartX * 2) * Math.Sqrt(ZAccFloat) / (2 * Math.Sqrt(StartZ))));
        static readonly Fd InitZVel = Fd.New((float)-Math.Sqrt(StartZ * ZAccFloat));

        FluteBird(Character creator, FdPoint pos, bool isDropOff) : base(creator, pos, "char_swag_duck")
        {
            this.isDropOff = isDropOff;
            velComponent = AddComponent(new VelComponent(this, new FdPoint(InitXVel, 0)));
            zComponent = AddComponent(new ZComponent(this, startZ: (StartZ / 2) - 12, zVel: InitZVel, zAcc: ZAcc));
            // The sprite has no hitboxes, so cover the bird and carried character. Not a wall collider so it flies over terrain
            Collider collider = new Collider(new IntRect(-24, -30, 0, -8));
            colliderComponent = AddComponent(new ColliderComponent(this, [collider]), disabledOnCreate: true);
            AddComponent(new ShadowComponent(this, ShadowType.Small));
            alpha = 0;
            startPos = pos;
            zLayerOffset = ZIndex.LayerOffsetEverythingAbove;
            renderFxAbove = true;
            showChar = isDropOff;
            if (isDropOff) carriedChar = creator;
        }

        public static FluteBird New(Character creator, bool isDropOff, InventoryItem? summoningFlute = null)
        {
            FdPoint createPos = creator.pos.AddXY(-StartX, 0);
            return new FluteBird(creator, createPos, isDropOff) { summoningFlute = summoningFlute };
        }

        public override void Update()
        {
            base.Update();

            if (!isDropOff)
            {
                colliderComponent.disabled = zComponent.z > 4;
            }
            else if (pos.x - startPos.x >= StartX)
            {
                showChar = false;
                shouldDrop = true;
            }

            PlaySound("keese", true);
            if (velComponent.distTravelled.x.intVal > Math.Abs(StartX) * 2)
            {
                DestroySelf();
            }
        }

        public override void RenderUpdate()
        {
            base.RenderUpdate();
            // Fades in at the start of its flight and out at the end, based on distance so it's speed independent
            float dist = (pos.x - startPos.x).floatVal;
            float distFromEdge = Math.Min(dist, (StartX * 2) - dist);
            alpha = distFromEdge / FadeDist;
        }

        // The carried character is the sprite's untagged main frame, while the bird itself is the "duck" drawbox
        public override void GetDrawboxTagsToHide(List<string> output)
        {
            output.Clear();
            if (!showChar) output.Add("");
        }

        // These only apply to the main frame, so the carried character gets their skin and mail without affecting the bird drawbox
        public override Texture? GetOverrideTexture()
        {
            return carriedChar?.GetOverrideTexture();
        }

        public override ShaderInstance? GetPaletteShaderInstance()
        {
            return carriedChar?.GetPaletteShaderInstance();
        }

        public override OutlineStyle? GetOutlineStyle()
        {
            return carriedChar?.GetOutlineStyle();
        }

        public void PickupChar(Character character)
        {
            carriedChar = character;
            showChar = true;
            if (summoningFlute != null && PlaytestFlags.FlutePriming != FlutePrimeMode.Once) summoningFlute.birdActive = false;
        }
    }
}
