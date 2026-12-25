namespace Royale2D
{
    public class BoomerangState : CharState
    {
        bool isMagical;
        InventoryItem? item;

        public BoomerangState(Character character, bool isMagical) : base(character)
        {
            baseSpriteName = "char_boomerang";
            softCollidable = true;
            idleOnAnimEnd = true;
            this.isMagical = isMagical;
            item = character.inventory.selectedItem;
            enterVoiceSound = "boomerang";
            // Thrown on the third frame of the animation
            pivotFrames = 8;
        }

        public override void Update()
        {
            base.Update();

            if (character.frameIndex == 2 && !once)
            {
                once = true;
                if (item != null && character.GetBoomerang(item) == null)
                {
                    character.boomerangs.Add(new Boomerang(character, item, GetThrowDir(), isMagical));
                }
            }
        }

        // Only straight forward or a forward diagonal. Holding sideways or backward-diagonal picks the forward diagonal on that side
        FdPoint GetThrowDir()
        {
            IntPoint forward = character.directionComponent.ForwardUnitIntVec();
            FdPoint held = Helpers.GetInputNormFdVec(input);
            Fd side = forward.x != 0 ? held.y : held.x;
            int sideSign = side > 0 ? 1 : side < 0 ? -1 : 0;
            if (sideSign == 0)
            {
                return new FdPoint(forward.x, forward.y);
            }

            FdPoint diagonal = forward.x != 0 ? new FdPoint(forward.x, sideSign) : new FdPoint(sideSign, forward.y);
            return diagonal * Fd.New(0, 71);
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }
    }
}
