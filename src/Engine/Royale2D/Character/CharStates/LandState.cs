using Shared;

namespace Royale2D
{
    public class LandState : CharState
    {
        int turnTime;

        public LandState(Character character) : base(character)
        {
            baseSpriteName = "char_idle";
            keepsCape = true;
            immuneToBurn = true;
            banPickups = true;
            idleOnAnimEnd = true;
            canEnterAsBunny = true;
            intangible = true;
            enterVoiceSound = "land";
        }

        public override void Update()
        {
            base.Update();
            turnTime++;
            character.spriteOffset += new IntPoint(0, 3);
            if (turnTime > 4)
            {
                turnTime = 0;
                if (character.dir == Direction.Down) character.directionComponent.Change(Direction.Left);
                else if (character.dir == Direction.Left) character.directionComponent.Change(Direction.Up);
                else if (character.dir == Direction.Up) character.directionComponent.Change(Direction.Right);
                else if (character.dir == Direction.Right) character.directionComponent.Change(Direction.Down);
            }
            if (character.spriteOffset.y >= 0)
            {
                character.wadeComponent.disabled = false;
                character.colliderComponent.disabled = false;
                if (character.colliderComponent.IsInTileWithTag(TileTag.ShallowWater))
                {
                    character.PlaySound("walk water");
                }
                else
                {
                    character.PlaySound("land");
                }
                character.ChangeState(new IdleState(character));
            }
        }

        public override void OnEnter()
        {
            character.spriteOffset -= new IntPoint(0, 130);
            character.wadeComponent.disabled = true;
            character.colliderComponent.disabled = true;
            character.renderAirborneAbove = true;
        }

        public override void OnExit()
        {
            base.OnExit();
            character.spriteOffset = new IntPoint(0, 0);
            character.renderAirborneAbove = false;
            // Both fall entrances and battle bus drops land here, and either can drop you right next to someone
            character.StartEntranceInvuln();
        }

        public override bool CanChangeTo(CharState newState)
        {
            // Idle becomes swimming when landing on deep water, see Character.ChangeState
            return newState is IdleState or SwimState or SwimJumpState;
        }
    }
}
