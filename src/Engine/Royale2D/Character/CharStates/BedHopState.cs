namespace Royale2D
{
    // The hop into or out of a bed. Armored and locked in, so it can't be interrupted partway into the solid bed tiles
    public class BedHopState : CharState
    {
        const int HopFrames = 26;
        static readonly Fd HopZVel = Fd.New(1, 30);

        readonly FdPoint startPos;
        readonly FdPoint endPos;
        public readonly TileClumpInstance bed;
        public readonly bool hopIn;

        public BedHopState(Character character, TileClumpInstance bed, FdPoint endPos, bool hopIn) : base(character)
        {
            this.bed = bed;
            this.endPos = endPos;
            this.hopIn = hopIn;
            startPos = character.pos;
            baseSpriteName = "char_idle";
            enterSound = "fall";
            enterVoiceSound = "bed";
            superArmor = true;
            canEnterAsBunny = true;
            banPickups = true;
        }

        public override void OnEnter()
        {
            base.OnEnter();
            character.colliderComponent.disableWallCollider = true;
            character.ResetComponent(new ZComponent(character, zVel: HopZVel, useGravity: true, playLandSound: true), out character.zComponent);
        }

        public override void OnExit()
        {
            base.OnExit();
            character.colliderComponent.disableWallCollider = false;
        }

        public override void Update()
        {
            base.Update();

            character.pos = startPos + (endPos - startPos) * Math.Min(time, HopFrames) / HopFrames;
            if (!character.zComponent.HasLanded()) return;

            character.pos = endPos;
            if (!hopIn)
            {
                character.ChangeState(new IdleState(character));
            }
            // Bunnified mid-hop, so they can't sleep and hop straight back out instead of being left in the solid bed
            else if (!character.ChangeState(new SleepState(character, bed, startPos)))
            {
                character.ChangeState(new BedHopState(character, bed, startPos, hopIn: false));
            }
        }

        public override bool CanChangeTo(CharState newState)
        {
            return newState is SleepState or BedHopState or IdleState or DeathState or WinState;
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return !hopIn || oldState is IdleState;
        }
    }
}
