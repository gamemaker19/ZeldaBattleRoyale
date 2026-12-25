namespace Royale2D
{
    public class FallState : CharState
    {
        public Entrance entrance;

        public FallState(Character character, Entrance entrance) : base(character)
        {
            baseSpriteName = "char_fall";
            keepsCape = true;
            immuneToBurn = true;
            banPickups = true;
            this.entrance = entrance;
            idleOnAnimEnd = false;
            canEnterAsBunny = true;
            intangible = true;
            enterVoiceSound = "fall";
        }

        public override void Update()
        {
            base.Update();
            if (character.IsAnimOver())
            {
                character.shadowComponent.disabled = true;
                entrance.Enter(character);
                character.ChangeState(new LandState(character));
            }
        }

        public override void OnEnter()
        {
            character.RefreshSprite();
            character.spriteInstance.Reset();
            character.ResetComponent(new VelComponent(character), out character.velComponent);
            character.ResetComponent(new ZComponent(character), out character.zComponent);

            character.colliderComponent.disabled = true;
            character.RemoveBryanaRing();
            character.pos = entrance.pos;
            character.directionComponent.Change(Direction.Right);
            
            character.shadowComponent.disabled = true;
            character.PlaySound("char falls");
        }

        public override void OnExit()
        {
            character.shadowComponent.disabled = false;
        }

        /*
        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }
        */

        public override bool CanChangeTo(CharState newState)
        {
            return newState is LandState;
        }
    }
}
