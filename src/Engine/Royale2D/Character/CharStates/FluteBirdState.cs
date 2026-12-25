namespace Royale2D
{
    public class FluteBirdState : CharState
    {
        FluteBird fluteBirdPickUp;
        FluteBird? fluteBirdDropOff;
        int state;

        public FluteBirdState(Character character, FluteBird fluteBird) : base(character)
        {
            baseSpriteName = "char_idle";
            intangible = true;
            immuneToBurn = true;
            bunnyImmune = true;
            banPickups = true;
            this.fluteBirdPickUp = fluteBird;
            visible = false;
            enterVoiceSound = "bird";
        }

        public override void Update()
        {
            base.Update();

            // Carried by bird animation
            if (state == 0)
            {
                if (fluteBirdPickUp.isDestroyed)
                {
                    state = 1;
                    character.EnterFluteScreen();
                }
            }
            // In the flute menu
            else if (state == 1)
            {
                if (!character.fluteScreenData.isInFluteScreen)
                {
                    FluteScreenData fluteScreenData = character.fluteScreenData;
                    WorldSection landingSection = fluteScreenData.landingSection!;
                    if (character.section != landingSection)
                    {
                        character.charMusic.baseMusicName = landingSection.defaultMusicName;
                    }
                    character.MoveToSection(landingSection, fluteScreenData.landingPos);
                    fluteBirdDropOff = FluteBird.New(character, true);
                    state = 2;
                }
            }
            // Dropped off by bird animation
            else if (state == 2)
            {
                // Whether at the picked spot or back where they were picked up, the drop can land right next to someone
                if (fluteBirdDropOff!.shouldDrop && character.ChangeState(new IdleState(character)))
                {
                    character.damagableComponent.StartAttackPreventingInvuln(DamagableComponent.RevealInvulnFrames);
                }
            }
        }

        public override void OnEnter()
        {
            base.OnEnter();
            character.ResetComponent(new VelComponent(character), out character.velComponent);
            character.ResetComponent(new ZComponent(character), out character.zComponent);
            character.colliderComponent.disabled = true;
            character.directionComponent.Change(Direction.Right);
            // The character stays hidden at the pickup spot for the trip, so these would be left there: the ring floating and draining
            // magic while the character is untouchable anyway, and the boomerang flying back to nobody
            if (character.bryanaRing is BryanaRing bryanaRing) character.parentComponent.RemoveChild(bryanaRing, true);
            character.DestroyBoomerangs();
        }

        public override void OnExit()
        {
            base.OnExit();
            character.colliderComponent.disabled = false;
        }

        // Only the drop off can end the state
        public override bool CanChangeTo(CharState newState)
        {
            return newState is IdleState && fluteBirdDropOff?.shouldDrop == true;
        }
    }
}
