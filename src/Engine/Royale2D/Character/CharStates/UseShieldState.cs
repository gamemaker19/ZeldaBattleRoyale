namespace Royale2D
{
    public class UseShieldState : CharState
    {
        public UseShieldState(Character character, ItemType heldShield) : base(character)
        {
            this.heldShield = heldShield;
            baseSpriteName = "char_use_shield";
            canTransitionToWinState = true;
            softCollidable = true;
            canLedgeJump = true;
            strafe = true;
            enterVoiceSound = "shield";
            pivotFrames = 8;
        }

        public override void Update()
        {
            base.Update();

            if (!input.IsHeld(useControl))
            {
                character.ChangeState(new IdleState(character));
            }
        }

        public override InputMoveData? MoveCode()
        {
            return BasicWalkMoveCode();
        }

        public static int GetShieldLevel(ItemType shield)
        {
            return shield switch
            {
                ItemType.shield1 => 1,
                ItemType.shield2 => 2,
                ItemType.shield3 => 3,
                _ => 0,
            };
        }
    }
}
