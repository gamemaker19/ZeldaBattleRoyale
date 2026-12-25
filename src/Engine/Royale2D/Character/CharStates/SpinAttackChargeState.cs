using Shared;

namespace Royale2D
{
    public class SpinAttackChargeState : CharState
    {
        readonly struct SpinChargeSparkleConfig
        {
            public readonly int chargeDist;    // How far the charge sparkle travels from its origin to reach the sword tip
            public readonly IntPoint originOffset;    // Extra offset from the character's position the sparkle originates from

            public SpinChargeSparkleConfig(int chargeDist, int originOffsetX = 0, int originOffsetY = 0)
            {
                this.chargeDist = chargeDist;
                originOffset = new IntPoint(originOffsetX, originOffsetY);
            }
        }

        static readonly Dictionary<(DamagerType swordType, Direction direction), SpinChargeSparkleConfig> SparkleConfigs = new()
        {
            { (DamagerType.sword1, Direction.Up), new SpinChargeSparkleConfig(18, -2, 2) },
            { (DamagerType.sword1, Direction.Down), new SpinChargeSparkleConfig(18) },
            { (DamagerType.sword1, Direction.Left), new SpinChargeSparkleConfig(16, 0, 4) },
            { (DamagerType.sword1, Direction.Right), new SpinChargeSparkleConfig(16, 0, 4) },

            { (DamagerType.sword2, Direction.Up), new SpinChargeSparkleConfig(20, -2, 2) },
            { (DamagerType.sword2, Direction.Down), new SpinChargeSparkleConfig(20) },
            { (DamagerType.sword2, Direction.Left), new SpinChargeSparkleConfig(20, 0, 4) },
            { (DamagerType.sword2, Direction.Right), new SpinChargeSparkleConfig(20, 0, 4) },

            { (DamagerType.sword3, Direction.Up), new SpinChargeSparkleConfig(20, -2, 2) },
            { (DamagerType.sword3, Direction.Down), new SpinChargeSparkleConfig(20) },
            { (DamagerType.sword3, Direction.Left), new SpinChargeSparkleConfig(20, 0, 4) },
            { (DamagerType.sword3, Direction.Right), new SpinChargeSparkleConfig(20, 0, 4) },

            { (DamagerType.sword4, Direction.Up), new SpinChargeSparkleConfig(20, -2, 2) },
            { (DamagerType.sword4, Direction.Down), new SpinChargeSparkleConfig(20) },
            { (DamagerType.sword4, Direction.Left), new SpinChargeSparkleConfig(20, 0, 4) },
            { (DamagerType.sword4, Direction.Right), new SpinChargeSparkleConfig(20, 0, 4) },
        };

        public const int SpinChargeTime = 60;
        public const int HurricaneChargeTime = 90;
        const float HurricaneChargePitch = 1.15f;
        const int PokeBotDangerLeadPixels = 16;
        const int PokeBotDangerMargin = 4;

        int chargeTime;
        // With the pendant of power, a second charge round starts once the first is done and charges a hurricane spin
        int chargeRoundStartTime;
        bool hurricaneCharged;
        public bool isHurricaneCharged => hurricaneCharged;
        public bool isSpinCharged => chargeTime > SpinChargeTime;
        int particleTime;
        bool particleAlt;
        // The clash poke starts next Update instead of in the collision callback. Changing state there would swap this sprite's
        // hitboxes before the other character checks its collisions this frame, so only the first one to check would clash
        bool pendingClash;
        int pendingClashFrame;
        FdPoint pendingClangVel;
        Character? pendingClashBlocker;
        // Gathered over the frame's tile collisions and poked next Update, so walking into 2 bushes at once only pokes the closest
        TileClumpInstance? pendingPokeBush;
        int pendingPokeBushFrame;
        // Holding the facing direction into a wall loops the poke sprite, tinking on its POI. Flavor only, so it stays this state, with the charge paused
        int wallPushFrame = int.MinValue;
        bool pokingWall;
        int wallPokeTinkLoop;

        public SpinAttackChargeState(Character character, ItemType? swungSword) : base(character)
        {
            this.swungSword = swungSword;
            baseSpriteName = "char_spin_charge";
            canTransitionToWinState = true;
            softCollidable = true;
            canLedgeJump = true;
            strafe = true;
        }

        public override void Update()
        {
            base.Update();

            // Stale if this state was suspended in between (i.e. a ledge jump), so the poke would come long after the clash
            if (pendingClash && character.world.frameNum - pendingClashFrame > 1) pendingClash = false;
            if (pendingClash)
            {
                pendingClash = false;
                // Only the clash poke itself can't hit the blocker. Later pokes in this charge are new attacks
                if (character.ChangeState(new PokeState(character, swungSword, this, false, pendingClangVel)) && pendingClashBlocker != null)
                {
                    character.damagerComponent.AddMeleeBlocker(pendingClashBlocker);
                }
                return;
            }

            if (pendingPokeBush is TileClumpInstance bush)
            {
                pendingPokeBush = null;
                // Stale like the clash above, or already cut by someone else
                bool stillThere = character.baseLayer.IsTileClumpStillThere(bush);
                if (character.world.frameNum - pendingPokeBushFrame <= 1 && stillThere && character.ChangeState(new PokeState(character, swungSword, this, false, pokedBush: true)))
                {
                    character.baseLayer.BreakTileClump(bush, character, SwordSwingState.GetSwordDamagerType(swungSword) ?? DamagerType.sword1, character);
                    return;
                }
            }

            UpdateWallPoke();

            if (!pokingWall)
            {
                chargeTime++;
                particleTime++;
            }
            if (particleTime > 6)
            {
                particleTime = 0;
                particleAlt = !particleAlt;
                IntPoint offset = IntPoint.Zero;
                FdPoint origin = FdPoint.Zero;
                int roundChargeTime = chargeTime - chargeRoundStartTime;
                int roundDuration = chargeRoundStartTime > 0 ? HurricaneChargeTime : SpinChargeTime;
                int clampedChargeTime = MyMath.ClampMax(roundChargeTime, roundDuration);
                DamagerType swordDamagerType = SwordSwingState.GetSwordDamagerType(swungSword) ?? DamagerType.sword1;
                Direction direction = character.directionComponent.direction;
                SpinChargeSparkleConfig sparkleConfig = SparkleConfigs[(swordDamagerType, direction)];
                int chargeDist = sparkleConfig.chargeDist;
                FdPoint originBase = character.pos + sparkleConfig.originOffset.ToFdPoint();
                int shakeOffset = particleAlt ? -2 : 2;
                if (direction == Direction.Up)
                {
                    origin = originBase;
                    offset.x = shakeOffset;
                    offset.y = -(clampedChargeTime * chargeDist) / roundDuration;
                }
                else if (direction == Direction.Down)
                {
                    origin = originBase;
                    offset.x = shakeOffset;
                    offset.y = (clampedChargeTime * chargeDist) / roundDuration;
                }
                else if (direction == Direction.Left)
                {
                    origin = originBase;
                    offset.x = -(clampedChargeTime * chargeDist) / roundDuration;
                    offset.y = shakeOffset;
                }
                else if (direction == Direction.Right)
                {
                    origin = originBase;
                    offset.x = (clampedChargeTime * chargeDist) / roundDuration;
                    offset.y = shakeOffset;
                }
                SparkleParticle.Spawn(character, origin + offset.ToFdPoint(), "sword_sparkle");
                IntPoint offsetNoShake = direction == Direction.Up || direction == Direction.Down
                    ? new IntPoint(0, offset.y)
                    : new IntPoint(offset.x, 0);
                if (chargeTime > SpinChargeTime && !once)
                {
                    once = true;
                    character.PlayVoice("charge");
                    new Anim(character, origin + offsetNoShake.ToFdPoint(), "spin_particle_ready");
                    if (HasHurricaneSpin()) chargeRoundStartTime = chargeTime;
                }
                else if (once && roundChargeTime > HurricaneChargeTime && !hurricaneCharged && HasHurricaneSpin())
                {
                    hurricaneCharged = true;
                    // A skin with its own first charge voice but not a second plays its first higher, rather than switching to the default second
                    if (character.HasSkinVoice("charge") && !character.HasSkinVoice("charge2")) character.PlayVoice("charge", HurricaneChargePitch);
                    else character.PlayVoice("charge2");
                    new Anim(character, origin + offsetNoShake.ToFdPoint(), "spin_particle_ready") { renderScale = 1.5f };
                }
            }

            if (!input.IsHeld(useControl))
            {
                if (hurricaneCharged && HasHurricaneSpin() && character.magic.value > 0)
                {
                    character.ChangeState(new HurricaneSpinState(character, swungSword) { useControl = useControl });
                }
                else if (isSpinCharged)
                {
                    character.ChangeState(new SpinAttackState(character, swungSword));
                }
                else
                {
                    character.ChangeState(new IdleState(character));
                }
            }
        }

        void UpdateWallPoke()
        {
            bool shouldPoke = wallPushFrame >= character.world.frameNum - 1 && IsHoldingOnlyFacingDir();
            if (shouldPoke != pokingWall)
            {
                pokingWall = shouldPoke;
                baseSpriteName = pokingWall ? "char_poke" : "char_spin_charge";
                wallPokeTinkLoop = -1;
            }

            if (pokingWall && character.loopCount != wallPokeTinkLoop && character.GetFirstPOIOrNull() is FdPoint poi)
            {
                wallPokeTinkLoop = character.loopCount;
                new Anim(character, poi, "cling", new AnimOptions { soundName = "tink" });
            }
        }

        bool IsHoldingOnlyFacingDir() => GetHeldMoveDir() == Helpers.DirToVec(character.dir);

        // Charging doesn't need magic, only releasing does, since a magic jar could be picked up mid-charge
        bool HasHurricaneSpin() => character.inventory.HasItem(ItemType.redPendant);

        // The held out sword pokes whoever it touches, and the charger can walk it into them, so it's swept ahead. Fully charged, letting go also spins right away
        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            if (isSpinCharged) SpinAttackState.AddSpinBotDanger(botDangerZones, character, swungSword);

            if (SwordSwingState.GetSwordDamagerType(swungSword) is DamagerType type
                && BotHitZones.GetDirHitboxUnion("char_spin_charge", SwordSwingState.GetHitboxTag(swungSword), character.dir) is IntRect sword)
            {
                IntPoint pos = character.pos.ToIntPoint();
                IntRect swept = BotDangerZones.GetSweptRect(character, sword.AddXY(pos.x, pos.y), Helpers.DirToFdVec(character.dir), PokeBotDangerLeadPixels, stopsAtWalls: true);
                botDangerZones.AddMelee(BotDangerZones.Expand(swept, PokeBotDangerMargin), character, type);
            }
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);
            if (pendingClash) return;

            Character? hitEnemyChar = collision.other.actor as Character;
            if (collision.mine.collider.HasTag("sword") && hitEnemyChar != null && hitEnemyChar.damagableComponent.hurtInvulnTime == 0)
            {
                if (collision.IsBodyHit())
                {
                    character.ChangeState(new PokeState(character, swungSword, null, true));
                }
                else if (collision.IsMeleeBlock())
                {
                    pendingClashBlocker = hitEnemyChar;
                    pendingClangVel = StartMeleeBlock(collision);
                    pendingClash = true;
                    pendingClashFrame = character.world.frameNum;
                }
            }
        }

        public override void OnTileCollision(TileCollision collision)
        {
            base.OnTileCollision(collision);

            if (collision.mine.collider.isWallCollider && !collision.didNudge)
            {
                TileInstance tileInstance = collision.other.tileInstance;
                if (!tileInstance.IsLedge() && IsHoldingOnlyFacingDir()) wallPushFrame = character.world.frameNum;
                TileClumpInstance? tileClumpInstance = tileInstance.GetTileClumpInstanceFromTag(TileClumpTags.Bush);
                if (tileClumpInstance is TileClumpInstance bush && character.IsFacingAndCloseToTileClump(bush)
                    && (pendingPokeBush is not TileClumpInstance pending || pendingPokeBushFrame != character.world.frameNum || GetDistSqToCenter(bush) < GetDistSqToCenter(pending)))
                {
                    pendingPokeBush = bush;
                    pendingPokeBushFrame = character.world.frameNum;
                }
            }
        }

        long GetDistSqToCenter(TileClumpInstance clump)
        {
            IntPoint center = character.GetCenterPos().ToIntPoint();
            long dx = ((clump.j1 + clump.j2 + 1) * 4) - center.x;
            long dy = ((clump.i1 + clump.i2 + 1) * 4) - center.y;
            return (dx * dx) + (dy * dy);
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is SwordSwingState || oldState is PokeState || oldState is LedgeJumpState;
        }

        public override InputMoveData? MoveCode()
        {
            return BasicWalkMoveCode();
        }
    }
}
