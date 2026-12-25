namespace Royale2D
{
    public class BowState : CharState
    {
        bool isSilver;
        bool fromBowCharge;
        bool charged;
        // Holding the item key through the shot for this long without letting go enters BowChargeState once the shot ends
        const int ChargeHoldTime = 15;
        int heldTime;
        bool releasedOnce;
        public BowState(Character character, bool isSilver, bool fromBowCharge = false, bool charged = false) : base(character)
        {
            this.fromBowCharge = fromBowCharge;
            this.charged = charged;
            baseSpriteName = "char_bow";
            softCollidable = true;
            this.isSilver = isSilver;
            enterVoiceSound = "bow";
            // The arrow comes out on the fifth frame of the animation, which a shot from a charge starts on
            pivotFrames = fromBowCharge ? 0 : 10;
        }

        public override void Update()
        {
            base.Update();
            FdPoint? poi = character.GetFirstPOIOrNull();
            if (poi != null && !once)
            {
                once = true;
                if (!isSilver) Projectiles.CreateArrowProj(character, charged);
                else Projectiles.CreateSilverArrowProj(character, charged);
            }

            if (input.IsHeld(useControl)) heldTime++;
            else releasedOnce = true;

            if (character.IsAnimOver())
            {
                if (!releasedOnce && heldTime > ChargeHoldTime && character.arrows.value > 0 && !character.world.match.settings.gameModeSettings.disableBowCharge)
                {
                    character.ChangeState(new BowChargeState(character, isSilver) { useControl = useControl });
                }
                else
                {
                    character.ChangeState(new IdleState(character));
                }
            }
        }

        // Until the arrow is out, after which it adds its own
        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            if (!once) AddArrowLaneBotDanger(botDangerZones, character, isSilver, charged);
        }

        // The lane ahead an arrow about to be fired flies down. Body wide, which is wider than the arrow for leeway
        public static void AddArrowLaneBotDanger(BotDangerZones botDangerZones, Character character, bool isSilver, bool charged)
        {
            DamagerType damagerType = isSilver
                ? (charged ? DamagerType.chargedSilverArrow : DamagerType.silverArrow)
                : (charged ? DamagerType.chargedArrow : DamagerType.arrow);
            IntRect body = character.colliderComponent.GetWallColliderBoundingRect();
            IntRect lane = BotDangerZones.GetSweptRect(character, body, Helpers.DirToFdVec(character.dir), Projectiles.DefaultRange, stopsAtWalls: true);
            botDangerZones.Add(lane, character, damagerType, shieldable: true);
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState || oldState is BowChargeState;
        }

        public override void OnEnter()
        {
            base.OnEnter();
            character.arrows.value--;
            // The bow is already drawn, so skip the draw frames
            if (fromBowCharge)
            {
                character.RefreshSprite();
                character.ChangeFrameIndex(4);
            }
        }

        public override string GetChangeToError()
        {
            if (character.arrows.value <= 0)
            {
                return "No arrows";
            }
            return "";
        }
    }
}
