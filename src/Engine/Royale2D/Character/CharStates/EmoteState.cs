namespace Royale2D
{
    public abstract class EmoteState : CharState
    {
        public EmoteState(Character character, string spriteName) : base(character)
        {
            baseSpriteName = spriteName;
            keepsCape = true;
            softCollidable = true;
            enterVoiceSound = "emote";
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }
    }

    // Spins and ends on the win pose, with a sparkle on the sword tip (or hand, without a sword)
    public class Emote1State : EmoteState
    {
        bool playedSpinSound;
        bool playedSparkle;

        public Emote1State(Character character) : base(character, "char_emote_1")
        {
        }

        // The sword still comes out for the last two frames, the end of the spin and the win pose
        public bool HidesSword()
        {
            return Options.main.emoteHidesSword && character.frameIndex < character.sprite.frames.Count - 2;
        }

        public override void Update()
        {
            base.Update();

            if (!playedSpinSound && character.frameIndex >= 1)
            {
                playedSpinSound = true;
                if (character.inventory.SwordLevel() > 0 && !HidesSword()) character.PlaySound("spin attack");
            }

            if (!playedSparkle && character.frameIndex == character.sprite.frames.Count - 1)
            {
                playedSparkle = true;
                character.PlaySound("sword shine 1");
                string poiTag = character.inventory.SwordLevel() > 0 ? "sword" : "swordless";
                new Anim(character, character.GetFirstPOI(poiTag), "emote_sword_sparkle");
            }

            if (character.IsAnimOver())
            {
                character.ChangeState(new IdleState(character));
            }
        }
    }
}
