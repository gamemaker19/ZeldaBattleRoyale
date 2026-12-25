namespace Royale2D
{
    public class FluteState : CharState
    {
        const int ActivateTime = 750;
        const int SummonTime = 180;
        const int NoteSpawnInterval = 20;
        const int NoteHeadOffsetY = -12;
        const int CancelableTime = 10;

        InventoryItem flute;
        bool summoning;
        public FluteState(Character character, InventoryItem flute) : base(character)
        {
            baseSpriteName = "char_flute";
            this.flute = flute;
            summoning = flute.birdActive || PlaytestFlags.FlutePriming == FlutePrimeMode.Never;
            enterSound = summoning ? "flute 1" : "flute 2";
            enterVoiceSound = "flute";
            enterSoundTiedToState = true;
            canTransitionToWinState = true;
        }

        public override void Update()
        {
            base.Update();
            if (UpdateCancel(CancelableTime)) return;
            if (time % NoteSpawnInterval == 0)
            {
                RisingParticle.Spawn(character, character.pos.AddXY(0, NoteHeadOffsetY), "particle_music");
            }
            if (time > (summoning ? SummonTime : ActivateTime))
            {
                // Stays active if the bird misses, so dodging it leaves the flute primed for a quick summon
                flute.birdActive = true;
                FluteBird.New(character, false, flute);
                // Not Complete, so the song's tail is cut off for the bird too
                ChangeState(new IdleState(character));
            }
        }

        public override string GetChangeToError()
        {
            // The bird flies to a spot picked on the minimap
            if (character.world.fluteScreen == null) return "Map doesn't support flute";
            if (!character.section.allowsFlute) return "Can only use outdoors";
            return base.GetChangeToError();
        }
    }
}
