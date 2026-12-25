namespace Royale2D
{
    public class CapeState : CharState
    {
        public CapeState(Character character) : base(character)
        {
            baseSpriteName = "char_idle";
            keepsCape = true;
            softCollidable = true;
            magicCost = 1;
            enterVoiceSound = "cape";
        }

        public override void Update()
        {
            base.Update();

            if (time > 10)
            {
                ChangeState(new IdleState(character));
            }
        }

        public override void OnEnter()
        {
            base.OnEnter();
            character.ToggleCape();
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }

        public static void OnUse(Character character)
        {
            if (character.magicCapeOn)
            {
                character.TakeOffCape();
            }
            else
            {
                character.ChangeState(new CapeState(character));
            }
        }
    }
}
