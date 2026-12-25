using Shared;

namespace Royale2D
{
    // Holds a crystal drop overhead, where it rises, swells up (crystal_grow) and bursts like a pinata, scattering its loot around.
    // The crystal drop itself is what's held, so if this is cut short it just falls back to the ground, ready to be activated again
    public class CrystalBreakState : CharState
    {
        const string SpriteName = "char_crystal_get";
        const string GrowSpriteName = "crystal_grow";
        // Held still at the drawbox before it starts growing and rising at once, 31px up from there
        const int HoldFrames = 30;
        const int RiseFrames = 31;
        static readonly Fd RiseSpeed = Fd.New(1);
        const int Rupees = 200;
        const int Arrows = 50;
        const int Hearts = 3;
        static readonly RarityTier[] ItemTiers = [RarityTier.Uncommon, RarityTier.Rare, RarityTier.VeryRare];
        // Loot speeds are randomized between these, in hundredths of a px per frame
        const int MinLootSpeed = 25;
        const int MaxLootSpeed = 75;
        static readonly (string spriteName, int xDir, int yDir)[] PieceSprites =
        [
            ("crystal_piece_top_left", -1, -1),
            ("crystal_piece_top_right", 1, -1),
            ("crystal_piece_bottom_left", -1, 1),
            ("crystal_piece_bottom_right", 1, 1),
        ];

        readonly CrystalDrop crystal;
        bool growing;
        bool broken;

        public CrystalBreakState(Character character, CrystalDrop crystal) : base(character)
        {
            baseSpriteName = SpriteName;
            this.crystal = crystal;
            superArmor = true;
            enterVoiceSound = "crystal";
        }

        public override void OnEnter()
        {
            base.OnEnter();
            crystal.breaker = character;
            // Where char_crystal_get's crystal drawbox is, one px in front so it sorts over the character
            IntPoint drawboxCenter = GetCrystalDrawboxCenter();
            // Set directly, since ChangePos only queues a wall-checked move for PostUpdate and the offsets below need the new spot now
            crystal.pos = character.pos.AddXY(drawboxCenter.x * character.xDir, 1);
            crystal.zComponent.useGravity = false;
            crystal.zComponent.z = Fd.New(1 - drawboxCenter.y);
            crystal.zComponent.zVel = 0;
            // By default it's half the sprite's height down, which crystal_grow's tall frames would push far below the feet
            crystal.shadowComponent.yOffset = (int)character.shadowComponent.GetShadowPos().y - crystal.pos.y.intVal;
            character.PlaySound("crystal get", owner: this);
        }

        // Relative to the character's position
        static IntPoint GetCrystalDrawboxCenter()
        {
            foreach (Drawbox drawbox in Assets.GetSprite(SpriteName).frames[0].drawboxes)
            {
                if (drawbox.tags == Character.CrystalDrawboxTag) return new IntPoint((int)drawbox.pos.x + drawbox.rect.w / 2, (int)drawbox.pos.y + drawbox.rect.h / 2);
            }
            throw new Exception($"{SpriteName} has no {Character.CrystalDrawboxTag} drawbox");
        }

        public override void Update()
        {
            base.Update();
            if (UpdateCancel()) return;
            if (time == HoldFrames)
            {
                growing = true;
                crystal.growStartFrame = character.world.frameNum;
                crystal.zComponent.zVel = RiseSpeed;
                crystal.baseSpriteName = GrowSpriteName;
                crystal.RefreshSprite();
            }
            else if (time == HoldFrames + RiseFrames)
            {
                crystal.zComponent.zVel = 0;
            }
            else if (growing && !broken && crystal.IsAnimOver())
            {
                Break();
                ChangeState(new IdleState(character));
            }
        }

        public int GetFramesLeft()
        {
            return Math.Max(0, HoldFrames + Assets.GetSprite(GrowSpriteName).GetAnimDuration() - time);
        }

        void Break()
        {
            broken = true;
            SpawnPieces();
            crystal.DestroySelf();
            character.PlaySound("shatter");

            FdPoint lootPos = crystal.pos;
            Fd z = crystal.zComponent.z;
            // From the crystal's ground position, so the loot y-sorts by where its shadow is, starting just in front of the character's feet
            Collectables.CreateRupeeLoot(character, lootPos, GetRandomLootVel(), Rupees, extraStartZ: z);
            Collectables.CreateArrowLoot(character, lootPos, GetRandomLootVel(), Arrows, extraStartZ: z);
            Collectables.CreateLargeMagicLoot(character, lootPos, GetRandomLootVel(), extraStartZ: z);
            for (int i = 0; i < Hearts; i++)
            {
                Collectables.CreateHeartLoot(character, lootPos, GetRandomLootVel(), extraStartZ: z);
            }
            ItemRarityChart chart = character.world.itemRarityChart;
            foreach (RarityTier tier in ItemTiers)
            {
                new FieldItem(character, lootPos, chart.CreateTierItem(character, tier), GetRandomLootVel(), true, extraStartZ: z);
            }
        }

        // From the crystal's center, since each piece's sprite offset already puts it at its spot in crystal_grow's last frame
        void SpawnPieces()
        {
            FdPoint center = crystal.GetRenderPos();
            foreach ((string spriteName, int xDir, int yDir) in PieceSprites)
            {
                CrystalPieceParticle.Spawn(crystal, center, spriteName, xDir, yDir);
            }
        }

        FdPoint GetRandomLootVel()
        {
            int angle = character.rng.RandomRange(0, 359);
            Fd speed = Fd.New(character.rng.RandomRange(MinLootSpeed, MaxLootSpeed)) / 100;
            return new FdPoint(NetcodeSafeMath.CosD(angle) * speed, NetcodeSafeMath.SinD(angle) * speed);
        }

        public override void OnExit()
        {
            base.OnExit();
            if (broken) return;
            // Cut short (i.e. dying or cancelled), so it drops back down for anyone to activate
            character.world.soundManager.StopSounds(this);
            crystal.breaker = null;
            crystal.growStartFrame = null;
            crystal.baseSpriteName = CrystalDrop.SpriteName;
            crystal.RefreshSprite();
            crystal.shadowComponent.yOffset = null;
            crystal.zComponent.useGravity = true;
            crystal.zComponent.zVel = 0;
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }
    }
}
