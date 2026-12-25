using Shared;

namespace Royale2D
{
    public class RollState : CharState
    {
        static readonly Fd SpeedModifier = Fd.New(1, 50);
        static readonly Fd CaneBlockKnockSpeed = Fd.New(1, 25);
        static readonly Fd CaneBlockKnockSpeedUp = Fd.New(1, 50);
        // Locked to the way the roll started in, which can be diagonal
        IntPoint rollDir;
        public bool playedFootstep;
        bool stoppedByWall;
        readonly bool collectFieldItemIfBlocked;
        int fatigue;
        RollPhase phase;
        // Standing still after the roll, see RollPhase.recoveryFrames
        public bool isRecovering;
        int recoveryFramesLeft;

        public RollState(Character character, bool collectFieldItemIfBlocked = false) : base(character)
        {
            this.collectFieldItemIfBlocked = collectFieldItemIfBlocked;
            baseSpriteName = "char_roll";
            canLedgeJump = true;
            canTransitionToWinState = true;
            immuneToBurn = true;
            keepsCape = true;
            fatigue = GetNextFatigue(character);
            phase = GetPhase(character, fatigue);
        }

        static readonly string[] SpriteNames = ["char_roll_down", "char_roll_right", "char_roll_up"];

        // How far a roll started now goes along each axis it moves on, from the longest roll sprite. Stairs only make it shorter
        public static Fd GetAxisDistance(Character character, bool diagonal)
        {
            int duration = 0;
            foreach (string spriteName in SpriteNames)
            {
                duration = Math.Max(duration, Assets.GetSprite(spriteName).GetAnimDuration());
            }

            RollPhase phase = GetPhase(character, GetNextFatigue(character));
            Fd distance = 0;
            Fd speed = diagonal ? character.diagonalSpeed : character.speed;
            for (int i = 0; i < duration; i++)
            {
                distance += speed * GetSpeedModifier(i, duration, phase);
            }
            return distance;
        }

        // moveIndex 0 is the first tick the roll moves on, and duration - 1 the last
        static Fd GetSpeedModifier(int moveIndex, int duration, RollPhase phase)
        {
            int[] startPercents = phase.startSpeedPercents;
            int[] endPercents = phase.endSpeedPercents;
            int endIndex = moveIndex - (duration - endPercents.Length);
            int percent = 100;
            if (moveIndex < startPercents.Length) percent = startPercents[moveIndex];
            if (endIndex >= 0) percent = Math.Min(percent, endPercents[endIndex]);
            return SpeedModifier * percent / 100;
        }

        public static bool IsMovingForward(Character character)
        {
            return character.input.IsHeld(Control.FromDirection(character.dir));
        }

        public static bool IsDisabled(Character character)
        {
            return character.world.match.settings.gameModeSettings.disableRoll;
        }

        public static bool IsOffCooldown(Character character)
        {
            return character.world.frameNum - character.rollExitFrame >= GetCooldownFrames(character);
        }

        public static int GetCooldownFrames(Character character) => GetPhase(character, character.rollFatigue).cooldownFrames;

        const int FreeRolls = 2;

        static RollPhase GetPhase(Character character, int fatigue)
        {
            int phaseIndex = character.inventory.GetWeightLevel() + Math.Max(fatigue - FreeRolls, 0);
            return PlaytestFlags.RollPhases[Math.Min(phaseIndex, PlaytestFlags.RollPhases.Length - 1)];
        }

        // The fatigue of a roll started now. Like the sword's swing fatigue: a roll started soon after the cooldown ran out adds
        // fatigue, a later one wears it off
        static int GetNextFatigue(Character character)
        {
            int framesSinceReady = character.world.frameNum - character.rollExitFrame - GetCooldownFrames(character);
            if (framesSinceReady < PlaytestFlags.RollRapidFrames)
            {
                int maxFatigue = Math.Max(FreeRolls + PlaytestFlags.RollPhases.Length, PlaytestFlags.RollFatigueMaxIntangibleTicks.Length) - 1;
                return Math.Min(character.rollFatigue + 1, maxFatigue);
            }
            int recovered = Math.Max(framesSinceReady / PlaytestFlags.RollFatigueRecoveryFrames, 1);
            return Math.Max(character.rollFatigue - recovered, 0);
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);
            if (isRecovering) return;
            if (FrozenState.TryShatterByCollision(character, collision, DamagerType.rollShatter, rollDir.ToFdPoint().Normalized())) return;
            CaneBlock.TryKnock(collision, character, rollDir.ToFdPoint(), CaneBlockKnockSpeed, CaneBlockKnockSpeedUp);
        }

        public override void OnTileCollision(TileCollision collision)
        {
            base.OnTileCollision(collision);
            if (isRecovering) return;
            if (collision.other.tileInstance.IsLedge() || collision.didNudge) return;

            // Hitting a wall before the roll really gets going just stops it. time 0 covers the walk the roll was started from, whose move
            // lands before the roll sprite is in
            if (time == 0 || character.frameIndex == 0)
            {
                stoppedByWall = true;
                // Skipping the cooldown lets a new press retry at once, but a held Roll would re-enter every frame
                character.rollHeldSinceRoll = false;
                character.ChangeState(new IdleState(character, collectFieldItemIfBlocked));
                return;
            }

            if (collision.other.tileInstance.GetTileClumpInstanceFromTag(TileClumpTags.Tree) is TileClumpInstance tree)
            {
                collision.other.tileInstance.layer.TryShakeTree(tree, character, allowItem: false);
            }
            FieldItem.JostleStuckItems(character, rollDir);
            character.ChangeState(new BonkState(character, rollDir.ToFdPoint().Normalized(), isSmall: true));
        }

        public override void OnEnter()
        {
            base.OnEnter();
            rollDir = GetHeldMoveDir();
            if (rollDir.x == 0 && rollDir.y == 0) rollDir = Helpers.DirToVec(character.dir);
            character.rollHeldSinceRoll = true;
            intangible = IsIntangibleTick(Assets.GetSprite(SpriteNames[0]), 0);
            TryStartIntangibleFlash();
        }

        public override void Update()
        {
            base.Update();
            // Pressed again mid roll (i.e. a double tap), holding it still keeps rolling
            if (character.input.IsPressed(Control.Roll)) character.rollHeldSinceRoll = true;
            else if (!character.input.IsHeld(Control.Roll)) character.rollHeldSinceRoll = false;
            if (isRecovering)
            {
                recoveryFramesLeft--;
                if (recoveryFramesLeft <= 0) Complete();
                return;
            }
            // time 0 can still have the walk sprite. The tick before it was the one the roll started on (see OnEnter)
            intangible = time == 0 ? IsIntangibleTick(Assets.GetSprite(SpriteNames[0]), 1) : IsIntangibleTick(character.sprite, GetAnimTick());
            TryStartIntangibleFlash();
            // Past the frames a wall stops the roll in (see OnTileCollision), so it's committed
            if (!once && time > 0 && character.frameIndex == 1)
            {
                once = true;
                SparkleParticle.Spawn(character, character.pos.AddXY(0, 10), "dust");
                character.PlayVoice("roll");
            }
            if (character.IsAnimOver())
            {
                StartRecovery();
            }
        }

        // A single white flash when the roll turns invulnerable, so it shows whether fatigue left it any
        const int IntangibleFlashFrames = 4;
        int intangibleFlashFrame = int.MinValue / 2;
        bool intangibleFlashStarted;

        void TryStartIntangibleFlash()
        {
            if (!intangible || intangibleFlashStarted) return;
            intangibleFlashStarted = true;
            intangibleFlashFrame = character.world.frameNum;
        }

        public bool IsIntangibleFlashing() => character.world.frameNum - intangibleFlashFrame < IntangibleFlashFrames;

        const int SparkleIntervalFrames = 7;
        int sparkleTime;

        // Sparkles for as long as the roll is invulnerable
        public override void RenderUpdate()
        {
            base.RenderUpdate();
            if (!intangible || character.magicCapeOn) return;
            if (sparkleTime % SparkleIntervalFrames == 0) SparkleParticle.SpawnTrail(character, "sword_sparkle", 8, spawnChancePercent: 100);
            sparkleTime++;
        }

        // Acts like idle in everything but input
        void StartRecovery()
        {
            recoveryFramesLeft = phase.recoveryFrames;
            if (recoveryFramesLeft <= 0)
            {
                Complete();
                return;
            }
            isRecovering = true;
            intangible = false;
            immuneToBurn = false;
            softCollidable = true;
            baseSpriteName = "char_idle";
        }

        public override bool IsIntangibleTo(Damager damager)
        {
            return IsIntangible() && (!damager.hitsRolling || character.world.gameMode.IsOver());
        }

        // How far into the roll sprite it is
        int GetAnimTick()
        {
            List<Frame> frames = character.sprite.frames;
            int tick = 0;
            for (int i = 0; i < character.frameIndex; i++) tick += frames[i].duration;
            return tick + Math.Min(character.currentFrameTime, frames[character.frameIndex].duration);
        }

        // The phase's window, trimmed evenly off both ends down to what the fatigue allows
        bool IsIntangibleTick(Sprite sprite, int tick)
        {
            int duration = sprite.GetAnimDuration();
            int[] maxTicks = PlaytestFlags.RollFatigueMaxIntangibleTicks;
            int fatigueMax = maxTicks[Math.Min(fatigue, maxTicks.Length - 1)];
            int fatigueStart = (duration - fatigueMax) / 2;
            int start = Math.Max(phase.vulnerableTicksStart, fatigueStart);
            int end = Math.Min(duration - phase.vulnerableTicksEnd, fatigueStart + fatigueMax);
            return tick >= start && tick < end;
        }

        public override void OnExit()
        {
            base.OnExit();
            if (stoppedByWall) return;
            character.rollFatigue = fatigue;
            character.rollExitFrame = character.world.frameNum;
        }

        public override InputMoveData? MoveCode()
        {
            if (isRecovering) return null;
            int duration = character.sprite.GetAnimDuration();
            // The sprite has already advanced this tick, and on the roll's last move it has just looped back to 0
            int moveIndex = character.IsAnimOver() ? duration - 1 : Math.Max(GetAnimTick() - 1, 0);
            return DirMoveCode(rollDir, GetSpeedModifier(moveIndex, duration, phase));
        }
    }
}
