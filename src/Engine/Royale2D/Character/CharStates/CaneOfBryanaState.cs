namespace Royale2D
{
    public class CaneOfBryanaState : CharState
    {
        public const int MagicCost = 1;

        Actor? bryanaStart;

        public CaneOfBryanaState(Character character) : base(character)
        {
            baseSpriteName = "char_cane_bryana";
            softCollidable = true;
            enterSound = "cane";
            enterVoiceSound = "byrna";
            magicCost = MagicCost;
        }

        public override void Update()
        {
            base.Update();

            if (bryanaStart == null)
            {
                bryanaStart = new Anim(character, character.pos, "bryana_start");
            }
            else if (character.sprite.frames.Count > 0 && character.spriteInstance.GetCurrentFrame().POIs.Count > 0)
            {
                bryanaStart.pos = character.GetFirstPOI();
                if (bryanaStart.frameIndex == 3)
                {
                    bryanaStart.ChangeFrameIndex(1);
                }
            }

            if (character.IsAnimOver())
            {
                BryanaRing bryanaRing = new BryanaRing(character, character.pos);
                character.parentComponent.AddChild(bryanaRing, ParentPosition.Center, shakeWithParent: false);
                character.burnableComponent.Extinguish();
                ChangeState(new IdleState(character));
            }
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }

        public static void OnUse(Character character)
        {
            if (character.bryanaRing == null)
            {
                character.ChangeState(new CaneOfBryanaState(character));
            }
            else
            {
                character.parentComponent.RemoveChild(character.bryanaRing, true);
            }
        }
    }
}
