using Shared;

namespace Royale2D
{
    // A spin attack that keeps looping until magic runs out or the sword button is pressed again
    public class HurricaneSpinState : SpinAttackState
    {
        // char_spin's full rotation frames. The frame after LoopEndFrame is the wind down
        const int LoopStartFrame = 2;
        const int LoopEndFrame = 10;
        // Matches the sprite, which turns a full rotation every 18 frames
        const float ParticleDegreesPerFrame = 20;
        const int ParticleStartTime = 6;
        static readonly Fd WalkSpeedModifier = Fd.New(1.25m);
        // Degrees per frame, when holding perpendicular to the heading. The min keeps small corrections from crawling forever
        static readonly Fd MaxTurnRate = Fd.New(3.25m);
        static readonly Fd MinTurnRate = Fd.New(0.4m);
        // Smaller intended moves along an axis are too fine to tell whether a wall stopped them
        static readonly Fd MinBlockCheckMove = Fd.New(0.1m);

        int particleTime;
        bool particleStarted;
        // Degrees, 0 is right and 90 is down. Always moves this way at full speed, and held directions can only steer it
        Fd heading;
        FdPoint lastMoveAmount;
        FdPoint posBeforeMove;
        const int ClangPushDuration = 12;
        int clangPushTime;
        int magicDrainCounter;

        public HurricaneSpinState(Character character, ItemType? swungSword) : base(character, swungSword)
        {
            idleOnAnimEnd = false;
            canTransitionToWinState = true;
            damagerType = SwordSwingState.GetSwordHurricaneSpinDamagerType(swungSword);
            heading = GetFacingAngle(character.directionComponent.direction);
            // Facing drives the sprite, contact points and particle angle, so walking mustn't turn it
            strafe = true;
            enterVoiceSound = "hurricane";
        }

        public override void Update()
        {
            base.Update();

            // Each rotation is a new swing, so earlier blocks and clashes don't make anyone immune for the rest of the spin
            if (character.frameIndex > LoopEndFrame)
            {
                character.ChangeFrameIndex(LoopStartFrame);
                character.PlaySound("spin attack");
                character.damagerComponent.ClearMeleeBlockers();
            }

            // The clash push never slows down, and would otherwise last the whole spin
            if (!clangVel.IsZero() && ++clangPushTime >= ClangPushDuration)
            {
                clangVel = FdPoint.Zero;
                clangPushTime = 0;
                character.ResetComponent(new VelComponent(character), out character.velComponent);
            }

            DrainMagic();
            if (character.magic.value <= 0 || input.IsPressed(useControl))
            {
                character.ChangeState(new IdleState(character));
            }
        }

        // Evenly spread, since a full meter's frames needn't divide by its size
        void DrainMagic()
        {
            int fullMeterFrames = PlaytestFlags.HurricaneSpinFullMeterSeconds * 60;
            magicDrainCounter += character.magic.maxValue;
            if (magicDrainCounter < fullMeterFrames) return;
            magicDrainCounter -= fullMeterFrames;
            character.magic.DeductImmediate(1);
        }

        public override InputMoveData? MoveCode()
        {
            // Moves are queued and resolved later in the frame, so last frame's move is only known now
            ReverseIfBlocked();
            IntPoint inputDir = GetHeldMoveDir();
            if (!inputDir.IsZero()) Steer(NetcodeSafeMath.ArcTanD(inputDir.y, inputDir.x));

            // Only for its speeds, which account for stairs
            InputMoveData walk = DirMoveCode(IntPoint.Zero, WalkSpeedModifier);
            FdPoint moveAmount = new FdPoint(NetcodeSafeMath.CosD(heading) * walk.nudgeSpeed, NetcodeSafeMath.SinD(heading) * walk.nudgeSpeed);
            if (walk.maxVerticalNudgeSpeed != null) moveAmount.y /= 2;
            lastMoveAmount = moveAmount;
            posBeforeMove = character.pos;
            if (PlaytestFlags.HurricaneSpinCutsThroughBushes) CutBushesAhead(moveAmount);
            return new InputMoveData(moveAmount, moveAmount, walk.nudgeSpeed, walk.diagonalNudgeSpeed, walk.maxVerticalNudgeSpeed);
        }

        // The sword only cuts where it's pointing this frame, so without this the body would bounce off bushes it hasn't swept over yet
        void CutBushesAhead(FdPoint moveAmount)
        {
            // Covers the fractions dropped from the position and move
            const int Margin = 1;
            IntRect body = character.colliderComponent.GetWallColliderBoundingRect();
            int i1 = (body.y1 + Math.Min(moveAmount.y.intVal, 0) - Margin) / 8;
            int i2 = (body.y2 + Math.Max(moveAmount.y.intVal, 0) + Margin) / 8;
            int j1 = (body.x1 + Math.Min(moveAmount.x.intVal, 0) - Margin) / 8;
            int j2 = (body.x2 + Math.Max(moveAmount.x.intVal, 0) + Margin) / 8;
            WorldSectionLayer layer = character.baseLayer;
            for (int i = i1; i <= i2; i++)
            {
                for (int j = j1; j <= j2; j++)
                {
                    if (layer.GetTileInstance(i, j)?.GetTileClumpInstanceFromTag(TileClumpTags.Bush) is TileClumpInstance bush)
                    {
                        layer.BreakTileClump(bush, character, damagerType, character);
                    }
                }
            }
        }

        // Turns fastest holding perpendicular to the heading, and holding behind it turns like holding perpendicular
        void Steer(Fd targetAngle)
        {
            Fd diff = WrapSigned(targetAngle - heading);
            if (diff == 0) return;
            Fd rate = diff.abs >= 90 ? MaxTurnRate : Fd.Max(MaxTurnRate * NetcodeSafeMath.SinD(diff.abs), MinTurnRate);
            Fd turn = Fd.Min(rate, diff.abs);
            heading = WrapSigned(heading + (diff > 0 ? turn : -turn));
        }

        // Into (-180, 180]
        static Fd WrapSigned(Fd degrees)
        {
            while (degrees > 180) degrees -= 360;
            while (degrees <= -180) degrees += 360;
            return degrees;
        }

        // Bounces when a wall stopped either axis of last frame's move. Checking the actual movement instead of wall collisions
        // catches glancing hits, which slide along the wall without counting as a hit
        void ReverseIfBlocked()
        {
            // The clash push moves the character too, so the movement can't be compared
            if (!clangVel.IsZero()) return;
            FdPoint moved = character.pos - posBeforeMove;
            // Bounces off like a reflection, flipping only the blocked parts of the movement, and heads off that way
            if (IsAxisBlocked(lastMoveAmount.x, moved.x)) heading = WrapSigned(180 - heading);
            if (IsAxisBlocked(lastMoveAmount.y, moved.y)) heading = WrapSigned(-heading);
        }

        static bool IsAxisBlocked(Fd intended, Fd moved)
        {
            if (intended.abs < MinBlockCheckMove) return false;
            // Under half of the intended distance in the intended direction
            return (intended > 0 ? moved : -moved) < intended.abs / 2;
        }

        static Fd GetFacingAngle(Direction direction)
        {
            return direction switch
            {
                Direction.Up => -90,
                Direction.Down => 90,
                Direction.Left => 180,
                _ => 0,
            };
        }

        public override void RenderUpdate()
        {
            particleTime++;
            if (particleTime <= 3) return;
            particleTime = 0;

            float angle = GetSpinParticleStartAngle() + ParticleDegreesPerFrame * MyMath.ClampMin(time - ParticleStartTime, 0);
            Point offset = new Point(20 * MyMath.CosD(angle), 20 * MyMath.SinD(angle));
            FdPoint animPos = (character.pos.ToFloatPoint() + offset).ToFdPoint();
            SparkleParticle.Spawn(character, animPos, "spin_particle");
            if (!particleStarted)
            {
                particleStarted = true;
                new Anim(character, animPos, "spin_particle_start");
                character.PlaySound("spin attack");
            }
        }
    }
}
