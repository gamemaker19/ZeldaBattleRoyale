namespace Royale2D
{
    public class EtherState : CharState
    {
        const int BallCount = 10;
        const int SpinRadius = 48;
        const int SpinSpeedDegrees = 7;
        const int SpinTotalDegrees = 450;
        const int FlyOutSpeed = 5;
        const int FlyOutFrames = 16;
        // Where the balls end up after flying out, used as the spell's radius
        public const int MaxBallRadius = SpinRadius + FlyOutSpeed * FlyOutFrames;
        public const int MagicCost = 8;

        Actor? etherLightning;
        Actor? etherLightning2;
        int ballAngle;
        // Random so the gaps between balls, where they can be dodged, aren't in the same spots every cast
        int ballStartAngle;
        int ballRadius = SpinRadius;
        int flyOutTime;
        List<Actor> etherBalls = new List<Actor>();
        int etherState;

        public EtherState(Character character) : base(character)
        {
            baseSpriteName = "char_ether";
            disableFlipX = true;
            magicCost = MagicCost;
            enterSound = "medallion";
            enterVoiceSound = "ether";
            enterSoundTiedToState = true;
            superArmor = true;
        }

        public override void Update()
        {
            base.Update();

            if (character.frameIndex >= 12 && etherState == 0)
            {
                etherState = 1;
                character.burnableComponent.Extinguish();
                PlayStateSound("ether");
                etherLightning = new Anim(character, character.pos.AddXY(0, 12), "ether_lightning", new AnimOptions { renderFxAbove = true });
            }
            if (etherState == 1 && etherLightning != null && etherLightning.IsAnimOver())
            {
                character.section.RemoveActor(etherLightning);
                etherLightning = null;
                etherLightning2 = new Anim(character, character.pos, "ether_lightning_2", new AnimOptions { renderFxAbove = true, damagerType = DamagerType.ether, attacker = character });
                etherState = 2;
            }
            if (etherState == 2 && etherLightning2 != null && etherLightning2.IsAnimOver())
            {
                character.section.RemoveActor(etherLightning2);
                etherLightning2 = null;
                etherState = 3;
            }
            if (etherState == 3)
            {
                ballStartAngle = character.world.match.netcodeSafeRng.RandomRange(0, 359);
                for (int i = 0; i < BallCount; i++)
                {
                    FdPoint ballPos = new FdPoint(NetcodeSafeMath.CosD(GetBallOffsetDegrees(i)) * ballRadius, NetcodeSafeMath.SinD(GetBallOffsetDegrees(i)) * ballRadius);
                    Actor ball = new Anim(character, character.pos + ballPos, "ether_ball", new AnimOptions { renderFxAbove = true, destroyOnAnimOver = false, damagerType = DamagerType.ether, attacker = character });
                    etherBalls.Add(ball);
                }
                etherState = 4;
            }
            if (etherState == 4)
            {
                ballAngle += SpinSpeedDegrees;
                UpdateBallPositions();
                if (ballAngle > SpinTotalDegrees) etherState = 5;
            }
            if (etherState == 5)
            {
                ballAngle += SpinSpeedDegrees;
                ballRadius += FlyOutSpeed;
                flyOutTime++;
                UpdateBallPositions();
                if (flyOutTime >= FlyOutFrames)
                {
                    etherState = 6;
                }
            }
            if (etherState == 6)
            {
                Complete();
            }
            blocksHits = IsFlashing();
        }

        public bool IsFlashing() => etherState > 0;

        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            botDangerZones.AddMedallion(character, MaxBallRadius, DamagerType.ether);
        }

        void UpdateBallPositions()
        {
            for (int i = 0; i < etherBalls.Count; i++)
            {
                int degrees = ballAngle + GetBallOffsetDegrees(i);
                etherBalls[i].pos = character.pos + new FdPoint(NetcodeSafeMath.CosD(degrees) * ballRadius, NetcodeSafeMath.SinD(degrees) * ballRadius);
            }
        }

        int GetBallOffsetDegrees(int i) => ballStartAngle + i * 360 / BallCount;

        public override void Render(Drawer drawer)
        {
            base.Render(drawer);
            RenderSpellRadius(drawer, MaxBallRadius, new SFML.Graphics.Color(0, 96, 255), flash: true);
        }

        public override void OnExit()
        {
            base.OnExit();
            foreach (Actor etherBall in etherBalls)
            {
                etherBall.DestroySelf();
            }
            if (etherLightning != null) etherLightning.DestroySelf();
            if (etherLightning2 != null) etherLightning2.DestroySelf();
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }

        public override string GetChangeToError()
        {
            if (character.inventory.SwordLevel() == 0)
            {
                return "Ether requires a sword";
            }
            return base.GetChangeToError();
        }
    }
}
