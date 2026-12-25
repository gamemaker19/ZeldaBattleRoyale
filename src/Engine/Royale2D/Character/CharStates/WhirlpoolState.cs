namespace Royale2D
{
    // Spins rapidly in the entry whirlpool, comes out the exit one and slows down there, then goes back to swimming
    public class WhirlpoolState : CharState
    {
        const int SpinInFrames = 60;
        const int SlowDownFrames = 72;
        const int FastSpinInterval = 3;
        const int SlowSpinInterval = 12;
        static readonly Fd PullInRate = Fd.New(0, 10);
        static readonly Direction[] spinOrder = [Direction.Down, Direction.Left, Direction.Up, Direction.Right];

        readonly Whirlpool entry;
        readonly Whirlpool exit;
        int spinIndex;
        int nextSpinTime;
        int arriveTime = -1;

        public WhirlpoolState(Character character, Whirlpool entry, Whirlpool exit) : base(character)
        {
            this.entry = entry;
            this.exit = exit;
            baseSpriteName = SwimState.SpriteName;
            intangible = true;
            immuneToBurn = true;
            bunnyImmune = true;
            banPickups = true;
            enterSound = "whirlpool";
            enterVoiceSound = "whirlpool";
        }

        public override void OnEnter()
        {
            base.OnEnter();
            character.ResetComponent(new VelComponent(character), out character.velComponent);
            // Also keeps OnPositionChanged from seeing the water and switching back to swimming
            character.colliderComponent.disabled = true;
            character.RemoveBryanaRing();
            SwimState.SetSwimmerLook(character, true);
            spinIndex = Math.Max(0, Array.IndexOf(spinOrder, character.dir));
        }

        public override void OnExit()
        {
            base.OnExit();
            character.whirlpoolExitFrame = character.world.frameNum;
            character.colliderComponent.disabled = false;
            SwimState.SetSwimmerLook(character, false);
        }

        public override void Update()
        {
            base.Update();
            SwimState.HoldStill(character);

            if (arriveTime < 0)
            {
                character.pos += (entry.pos - character.pos) * PullInRate;
                if (time >= SpinInFrames)
                {
                    character.MoveToSection(character.section, exit.pos);
                    arriveTime = time;
                }
            }
            else if (time - arriveTime >= SlowDownFrames)
            {
                character.ChangeState(new SwimState(character, splash: false));
                return;
            }

            if (time >= nextSpinTime)
            {
                spinIndex = (spinIndex + 1) % spinOrder.Length;
                character.directionComponent.Change(spinOrder[spinIndex]);
                nextSpinTime = time + GetSpinInterval();
            }
        }

        int GetSpinInterval()
        {
            if (arriveTime < 0) return FastSpinInterval;
            int slowDownTime = time - arriveTime;
            return FastSpinInterval + (SlowSpinInterval - FastSpinInterval) * slowDownTime / SlowDownFrames;
        }

        // Otherwise idling on a whirlpool would dodge most of the storm's damage
        public override bool IsIntangibleTo(Damager damager)
        {
            return IsIntangible() && (damager.damagerType != DamagerType.storm || character.world.gameMode.IsOver());
        }

        public override bool CanChangeTo(CharState newState)
        {
            return newState is SwimState || newState is DeathState;
        }
    }
}
