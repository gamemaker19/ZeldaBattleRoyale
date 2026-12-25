using Shared;

namespace Royale2D
{
    public class CombatBNEligibility
    {
        Bot bot;
        BotTargeter targeter;
        public int checkFrames = 10;
        // While already fighting, the scan only looks for a closer target to switch to, so it can run less often. Each scan pathfinds to
        // every enemy on screen, which was a big share of the bot worker thread with many bots fighting at once
        const int RetargetCheckFrames = 30;
        // Not a BotTimer, for the same aliasing reason as CollectItemBNEligibility
        readonly BotCooldown checkCooldown;
        readonly BotCooldown retargetCooldown;

        public CombatBNEligibility(Bot bot)
        {
            this.bot = bot;
            targeter = new BotTargeter(bot);
            checkCooldown = new BotCooldown(bot, checkFrames);
            retargetCooldown = new BotCooldown(bot, RetargetCheckFrames);
        }

        public async ValueTask<CombatBN?> GetEligibleBehaviorAsync()
        {
            bool isFighting = bot.behaviorNode is CombatBN fighting && !fighting.IsDoneOrAborted();
            if (!(isFighting ? retargetCooldown : checkCooldown).IsReady())
            {
                if (bot.behaviorNode is CombatBN current)
                {
                    return current;
                }

                return null;
            }

            if (!bot.inventoryManager.HasAttackingWeapon())
            {
                return null;
            }

            bool foundTarget = await targeter.InitTargetAsync();
            checkCooldown.MarkChecked();
            retargetCooldown.MarkChecked();
            if (foundTarget)
            {
                CombatBN combatBN = new(bot, targeter);
                targeter = new BotTargeter(bot);
                return combatBN;
            }

            // The scan only sees the bot's own section, so keep chasing a target that just went through an entrance.
            // The current CombatBN checks its target's validity itself
            if (bot.behaviorNode is CombatBN currentCombatBN && !currentCombatBN.IsDoneOrAborted())
            {
                return currentCombatBN;
            }

            return null;
        }
    }

    public class CombatBN : BehaviorNode
    {
        const int AlignNoProgressFrames = 6;
        const int AlignBackoffFrames = 45;
        // A swimmer out of reach of every bit of shore would otherwise have the bot pace the shore forever
        const int UnwalkableNoShotGiveUpFrames = 5 * 60;
        // Starts charging a spin from up to this far away (swinging at the air when out of reach), and walks the rest of the way in while charging
        const int SpinChargeStartRange = 96;
        const int SpinChargeRollFrames = 30;
        // Enough for a couple of seconds of spinning, which drains a magic every 12 frames
        const int HurricaneMinMagic = 12;
        // It homes in, so it can start further out than a spin
        const int HurricaneReleaseRange = 64;
        // Stops once the target is this far, or it hasn't got any closer in a while, i.e. it overshot
        const int HurricaneGiveUpRange = 112;
        const int HurricaneNoCloserFrames = 45;
        // Two bots can stall each other forever, i.e. clashing swords in sync, or each dodging the other's charged spin. Once neither has
        // been hurt for a while up close, the bot commits: it stops dodging the target's sword, waits a random beat before swinging so the two
        // fall out of sync, and lets go of a charged spin as soon as it can reach at all. Randomly timed per bot, so usually only one commits
        const int StalemateRange = 80;
        const int MinStalemateFrames = 3 * 60;
        const int MaxStalemateFrames = 5 * 60;
        const int CommitFrames = 2 * 60;
        const int MinCommitAttackDelay = 10;
        const int MaxCommitAttackDelay = 40;

        readonly BotTargeter targeter;
        readonly NoAllocList<BotWeaponSlot> weaponSlots = new(6);
        ValueTask<bool>? checkTargetValidTask;
        bool ignoreCheckResult;
        RevealBushHiderBN? revealBN;
        // Align steps that don't move the bot (i.e. blocked by a character or object the aimer doesn't check) hand control to the path for a while
        readonly BotCooldown alignBackoff;
        FdPoint? lastAlignPos;
        int alignFramesWithoutProgress;
        int unwalkableFramesWithoutShot;
        // From the swing that starts a spin charge until the bot lets go of it
        bool chargingSpin;
        // This frame's path inputs should also keep holding the charge
        bool holdSpinChargeWhileMoving;
        int spinReleaseExtraReach;
        // Long enough for a released spin to finish and the path to lift the obstacle before charging again
        const int SpinChargeBlockedBackoffFrames = 90;
        int spinChargeBlockedBackoffEndFrame = int.MinValue;
        // Within a few pixels rather than the exact spot, since sliding along a corner shifts the bot back and forth
        const int SpinChargeStallRadius = 4;
        const int SpinChargeStallFrames = 20;
        FdPoint spinChargeStallAnchor;
        int spinChargeStallFrames;
        bool walkedWithChargeLastFrame;
        // Having the pendant of power when the charge started, which only starts with the magic to keep a hurricane spin going
        bool goingForHurricane;
        HurricaneSpinState? trackedHurricane;
        int hurricaneClosestDist;
        int hurricaneClosestFrame;
        int hurricaneLastSeenTargetHitFrame;
        static readonly int MaxSpinReleaseExtraReach = Math.Max(Character.DamagableRect.x2 - Character.DamagableRect.x1, Character.DamagableRect.y2 - Character.DamagableRect.y1) / 2;
        readonly BotCooldown spinChargeRollCooldown;
        // In bot time, except the hit frames, which the world stamps
        int stalemateStartFrame;
        int stalemateFrames;
        int lastSeenOwnHitFrame;
        int lastSeenTargetHitFrame;
        int commitEndFrame = int.MinValue;
        int commitAttackDelayEndFrame = int.MinValue;

        public CombatBN(Bot bot, BotTargeter targeter) : base(bot)
        {
            this.targeter = targeter;
            alignBackoff = new BotCooldown(bot, AlignBackoffFrames);
            spinChargeRollCooldown = new BotCooldown(bot, SpinChargeRollFrames);
            ResetStalemate();
            using var slotsContext = weaponSlots.Use();
            bot.inventoryManager.FillUsableWeapons(slotsContext.list);
            hasNonMeleeWeapon = HasNonMeleeWeapon(slotsContext.list);
        }

        // Read on pathfinding threads too, by BotDangerZones. A benign race, since it only flips which zones count as danger
        public bool IsCommitting() => bot.updateFrame < commitEndFrame;

        // Whether the bot can do anything to the target from range (stuns too, i.e. to stun then swing), so it keeps out of a stronger melee
        // target's reach. Read by BotDangerZones like IsCommitting. Updated on creation and whenever the bot looks over its weapons, which it does when it's free to attack
        public bool hasNonMeleeWeapon { get; private set; }

        public Character target => targeter.target;

        // The background validity check would catch a target that died or left during the dodge, but only after a few frames of swinging at it
        public override bool CanResume() => targeter.IsValid();

        // Added to a non-legendary target's tiebreak, so a legendary item holder always wins over one, both ways. Far more than any distance
        const int NonLegendaryTiebreakPenalty = 1_000_000;

        public override int TiebreakPriorityOld()
        {
            return targeter.target.pos.DistanceTo(bot.character.pos).intVal + GetLegendaryTiebreakPenalty();
        }

        public override int TiebreakPriorityNew()
        {
            return targeter.target.pos.DistanceTo(bot.character.pos).intVal * 2 + GetLegendaryTiebreakPenalty();
        }

        int GetLegendaryTiebreakPenalty()
        {
            return BotTargeter.IsLegendaryTarget(bot.world, targeter.target) ? 0 : NonLegendaryTiebreakPenalty;
        }

        void LogGaveUp(string? reason)
        {
            Character target = targeter.target;
            if (reason == BotTargeter.DeadReason)
            {
                bot.BotLog($"Target {target.player.name} died");
                return;
            }
            bot.BotLog($"Gave up on {target.player.name} at {target.GetGridCoords()}: {reason ?? "unknown"}, {target.GetCenterPos().DistanceTo(character.GetCenterPos()).intVal}px away");
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            // Out of arrows, magic, etc mid-fight. Stunning with the boomerang is pointless without a follow-up
            if (!bot.inventoryManager.HasAttackingWeapon())
            {
                bot.BotLog($"Gave up on {targeter.target.player.name}: no attacking weapon left");
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            // Nothing can touch them mid-warp, so wait for the portal they leave behind, which UsePortalBN follows
            if (targeter.target.charState is MagicMirrorState { portal: null })
            {
                if (bot.mirrorChaseTarget != targeter.target) bot.BotLog($"Target {targeter.target.player.name} is warping away with the magic mirror, waiting for their portal");
                bot.mirrorChaseTarget = targeter.target;
                return inputs;
            }

            // Pathing to a hidden target's own spot would fail, since it's inside the bush, so the reveal handles getting there
            if (targeter.target.charState is BushHideState hiding)
            {
                if (targeter.GetInvalidReason() is string reason)
                {
                    LogGaveUp(reason);
                    status = BehaviorStatus.Aborted;
                    return inputs;
                }

                // A check started before hiding may have pathed into the bush. It can't be stopped and a second can't overlap it, so it finishes and its result is ignored
                ignoreCheckResult = checkTargetValidTask != null;
                revealBN ??= new RevealBushHiderBN(bot, targeter.target, hiding.bush);
                inputs = revealBN.Update();
                if (revealBN.status == BehaviorStatus.Aborted) status = BehaviorStatus.Aborted;
                return inputs;
            }
            revealBN = null;

            if (checkTargetValidTask == null)
            {
                checkTargetValidTask = targeter.UpdateAndCheckIfValidAsync();
            }
            else if (checkTargetValidTask.Value.IsCompleted)
            {
                bool isTargetValid = checkTargetValidTask.Value.TryGetResult(bot, out bool result) && result;
                checkTargetValidTask = null;
                if (!isTargetValid && !ignoreCheckResult)
                {
                    LogGaveUp(targeter.invalidReason);
                    status = BehaviorStatus.Aborted;
                    return inputs;
                }
                ignoreCheckResult = false;
            }

            bool waitingToAttack = AddAttackInputs(inputs, targeter.target);

            unwalkableFramesWithoutShot = BotTargeter.IsUnwalkable(targeter.target) && inputs.pressed.Count == 0 ? unwalkableFramesWithoutShot + 1 : 0;
            if (unwalkableFramesWithoutShot > UnwalkableNoShotGiveUpFrames)
            {
                bot.givenUpUnwalkableTarget = targeter.target;
                bot.BotLog($"Gave up on {targeter.target.player.name}, out of reach");
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            if (inputs.pressed.Count == 0 && inputs.held.Count == 0 && !waitingToAttack)
            {
                inputs = targeter.moveBN.Update();
                if (holdSpinChargeWhileMoving) inputs.held.Add(Control.Attack);
            }
            walkedWithChargeLastFrame = holdSpinChargeWhileMoving && HoldsDirection(inputs.held);

            return inputs;
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            if (revealBN != null) return revealBN.GetCurrentPathData();
            return targeter.moveBN.GetCurrentPathData();
        }

        // Returns true if a shot is lined up but the bot's attack cooldown isn't ready, so it holds its ground rather than walking into the target
        bool AddAttackInputs(BehaviorInputs inputs, Character target)
        {
            UpdateAlignProgress();
            UpdateStalemate(target);
            holdSpinChargeWhileMoving = false;
            // Hit out of it, or let go while another behavior ran
            if (chargingSpin && !IsInSpinChargeChain())
            {
                chargingSpin = false;
            }

            if (character.charState is HurricaneSpinState hurricane)
            {
                UpdateHurricaneSpin(inputs, target, hurricane);
                return false;
            }

            if (target.section != character.section)
            {
                return false;
            }

            if (chargingSpin)
            {
                UpdateSpinCharge(inputs, target);
                return false;
            }

            if (TryHoldAimDuringAttack(inputs, target))
            {
                return false;
            }

            if (character.charState is not IdleState and not LiftState)
            {
                return false;
            }

            using var slotsContext = weaponSlots.Use();
            List<BotWeaponSlot> slots = slotsContext.list;
            bot.inventoryManager.FillUsableWeapons(slots);
            hasNonMeleeWeapon = HasNonMeleeWeapon(slots);
            // Lining up or charging a melee attack would walk it into the box it's keeping out of
            bool keptOut = character.section.botDangerZones.IsKeptOutBy(character, target);

            BotAim bestAlign = BotAim.None;
            for (int i = 0; i < slots.Count; i++)
            {
                BotWeaponSlot slot = slots[i];
                if (!slot.weapon.CanUseOn(character, target) || (keptOut && slot.weapon.role == BotWeaponRole.Melee))
                {
                    continue;
                }

                BotAim aim = BotAimer.Evaluate(character, slot.weapon, target);
                if (aim.type == BotAimType.Fire)
                {
                    if (!IsAttackReady()) return true;

                    BotAimer.AddFireInputs(inputs, slot.slot, aim.dir);
                    // Keeps holding after the swing to charge a spin
                    if (slot.weapon == BotWeapons.sword && ShouldStartSpinCharge(target))
                    {
                        inputs.held.Add(Control.Attack);
                        StartSpinCharge();
                    }
                    bot.MarkAttacked();
                    return false;
                }
                if (aim.type == BotAimType.Align && (bestAlign.type == BotAimType.None || aim.correctionSize < bestAlign.correctionSize))
                {
                    bestAlign = aim;
                }
            }

            if (bestAlign.type == BotAimType.Align && alignBackoff.IsReady())
            {
                bestAlign.moveDir.AddHeldInputs(inputs.held);
                lastAlignPos = character.pos;
            }
            // Only when it can walk straight in, since a charge held while pathing around a wall would block every other weapon
            else if (bestAlign.type == BotAimType.None && !keptOut && HasWeapon(slots, BotWeapons.sword)
                && BotAimer.CanSlide(character, (target.pos - character.pos).ToIntPoint()) && ShouldStartSpinCharge(target))
            {
                // Swings at the air toward the target and keeps holding, which charges the spin once the swing ends
                BotAimer.AddFireInputs(inputs, -1, BotAimDir.FromOffset((target.pos - character.pos).ToIntPoint()));
                inputs.held.Add(Control.Attack);
                StartSpinCharge();
                bot.MarkAttacked();
            }
            return false;
        }

        static bool HoldsDirection(List<string> held)
        {
            return held.Contains(Control.Left) || held.Contains(Control.Right) || held.Contains(Control.Up) || held.Contains(Control.Down);
        }

        static bool HasWeapon(List<BotWeaponSlot> slots, BotWeapon weapon)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].weapon == weapon) return true;
            }
            return false;
        }

        bool ShouldStartSpinCharge(Character target)
        {
            if (character.inventory.SwordLevel() == 0 || !BotWeapons.sword.CanUseOn(character, target) || BotTargeter.IsUnwalkable(target)) return false;
            if (target.GetCenterPos().DistanceTo(character.GetCenterPos()).intVal > SpinChargeStartRange || !IsAttackReady()) return false;
            // With the pendant, holding long enough to reach the target would charge a hurricane spin, so a plain spin would have to be let
            // go early and miss. Only charges when it can afford the hurricane spin
            if (character.inventory.HasItem(ItemType.redPendant) && character.magic.value < HurricaneMinMagic) return false;
            if (!spinChargeRollCooldown.IsReady() || bot.updateFrame < spinChargeBlockedBackoffEndFrame) return false;
            spinChargeRollCooldown.MarkChecked();
            int chancePercent = Debug.main?.forceBotSpinChargeChancePercent ?? BotDifficulties.GetSpinChargeChancePercent(character.botDifficulty);
            return Random.Shared.Next(100) < chancePercent;
        }

        // So a dodge that paused this fight keeps holding the charge
        public bool IsChargingSpin() => chargingSpin && IsInSpinChargeChain();

        // A charge's poke goes back to charging after, unless it hit someone's body
        bool IsInSpinChargeChain()
        {
            return character.charState is SwordSwingState or SpinAttackChargeState or PokeState;
        }

        void UpdateSpinCharge(BehaviorInputs inputs, Character target)
        {
            // Two swords held out clash about two sword lengths apart, further than a spin reaches, so walking back in would just clash
            // forever. Letting go spins if charged, or else goes back to plain swings
            if (IsCommitting() && character.charState is PokeState)
            {
                chargingSpin = false;
                return;
            }

            bool charged = character.charState is SpinAttackChargeState { isSpinCharged: true };
            bool inSpinRange = IsCommitting() ? IsInSpinReach(target) : IsInSpinRange(target);
            // Lets go as a plain spin if the target comes into spin range before the hurricane spin is ready
            bool inHurricaneRange = goingForHurricane && character.magic.value > 0
                && target.GetCenterPos().DistanceTo(character.GetCenterPos()).intVal <= HurricaneReleaseRange;
            bool hurricaneReady = character.charState is SpinAttackChargeState { isHurricaneCharged: true };
            if (charged && (inSpinRange || (inHurricaneRange && hurricaneReady)))
            {
                // Not holding the attack lets go of it
                chargingSpin = false;
                return;
            }

            // Waits for the charge in place, since walking into the target would poke them and lose it
            if (inSpinRange || inHurricaneRange)
            {
                inputs.held.Add(Control.Attack);
                return;
            }

            // The path detours around somaria blocks and liftables while charging. One with no way around would stall the bot against it,
            // so letting go (a wasted spin if charged) before reaching it gets back to idle, where the path can lift it
            if (targeter.moveBN.GetCurrentPathData()?.IsObstructedJustAhead() == true)
            {
                LetGoOfBlockedSpinCharge("Obstacle with no way around just ahead");
                return;
            }

            // Backstop for anything else stopping it, i.e. a character or NPC the look-ahead doesn't know about
            bool stalled = walkedWithChargeLastFrame && character.charState is SpinAttackChargeState && character.pos.DistanceTo(spinChargeStallAnchor) <= SpinChargeStallRadius;
            if (!stalled)
            {
                spinChargeStallAnchor = character.pos;
                spinChargeStallFrames = 0;
            }
            else if (++spinChargeStallFrames >= SpinChargeStallFrames)
            {
                LetGoOfBlockedSpinCharge($"Stalled for {SpinChargeStallFrames} frames");
                return;
            }
            holdSpinChargeWhileMoving = true;
        }

        void LetGoOfBlockedSpinCharge(string reason)
        {
            bot.BotLog($"{reason} while walking with a spin charge at {character.GetGridCoords()}, letting go");
            chargingSpin = false;
            spinChargeBlockedBackoffEndFrame = bot.updateFrame + SpinChargeBlockedBackoffFrames;
        }

        void StartSpinCharge()
        {
            chargingSpin = true;
            spinChargeStallAnchor = character.pos;
            spinChargeStallFrames = 0;
            spinReleaseExtraReach = Random.Shared.Next(MaxSpinReleaseExtraReach + 1);
            goingForHurricane = character.inventory.HasItem(ItemType.redPendant);
        }

        // Holding toward the target steers the spin into it. Stops once it's missed, so the magic isn't drained for nothing
        void UpdateHurricaneSpin(BehaviorInputs inputs, Character target, HurricaneSpinState hurricane)
        {
            int dist = target.GetCenterPos().DistanceTo(character.GetCenterPos()).intVal;
            int targetHitFrame = target.damagableComponent.lastHitByEnemyFrame;
            // A hit knocks the target back, so the chase starts over from there
            if (hurricane != trackedHurricane || targetHitFrame != hurricaneLastSeenTargetHitFrame || dist < hurricaneClosestDist)
            {
                trackedHurricane = hurricane;
                hurricaneLastSeenTargetHitFrame = targetHitFrame;
                hurricaneClosestDist = dist;
                hurricaneClosestFrame = bot.updateFrame;
            }

            if (target.section != character.section || dist > HurricaneGiveUpRange || bot.updateFrame - hurricaneClosestFrame > HurricaneNoCloserFrames)
            {
                inputs.pressed.Add(Control.Attack);
                return;
            }
            BotAimDir.FromOffset((target.GetCenterPos() - character.GetCenterPos()).ToIntPoint()).AddHeldInputs(inputs.held);
        }

        // The sword sweeps a circle, so the union's corners never get hit. At the least, the target's center has to be within the
        // sweep's shortest reach, which leaves its hurtbox's half width as slack for it moving during the spin's wind up. Each charge
        // picks a random amount further, up to where the target's hurtbox only just touches the sweep
        bool IsInSpinRange(Character target)
        {
            if (SpinAttackState.GetSpinHitboxUnion(character.charState.swungSword) is not IntRect union) return false;
            int centerX = (union.x1 + union.x2) / 2;
            int centerY = (union.y1 + union.y2) / 2;
            int reach = (Math.Min(union.x2 - union.x1, union.y2 - union.y1) / 2) + spinReleaseExtraReach;
            IntPoint rel = (target.GetCenterPos() - character.pos).ToIntPoint();
            long dx = rel.x - centerX;
            long dy = rel.y - centerY;
            return (dx * dx) + (dy * dy) <= (long)reach * reach;
        }

        // Anywhere the spin could hit at all, including where the swords would only clash while both are held out
        bool IsInSpinReach(Character target)
        {
            if (SpinAttackState.GetSpinHitboxUnion(character.charState.swungSword) is not IntRect union) return false;
            IntPoint pos = character.pos.ToIntPoint();
            return union.AddXY(pos.x, pos.y).Overlaps(Character.DamagableRect.Clone(target.pos.x.intVal, target.pos.y.intVal));
        }

        bool IsAttackReady() => bot.IsAttackReady() && bot.updateFrame >= commitAttackDelayEndFrame;

        void UpdateStalemate(Character target)
        {
            int ownHitFrame = character.damagableComponent.lastHitByEnemyFrame;
            int targetHitFrame = target.damagableComponent.lastHitByEnemyFrame;
            bool anyoneHurt = ownHitFrame != lastSeenOwnHitFrame || targetHitFrame != lastSeenTargetHitFrame;
            bool upClose = target.section == character.section && target.GetCenterPos().DistanceTo(character.GetCenterPos()).intVal <= StalemateRange;
            // Only bots stall each other in sync. A player can break it themselves, and a commit would just have the bot eat their hits
            if (anyoneHurt || !upClose || !target.IsBotOrTakeover())
            {
                ResetStalemate();
                return;
            }

            if (IsCommitting() || bot.updateFrame - stalemateStartFrame < stalemateFrames) return;

            bot.BotLog($"Stalemate with {target.player.name}, committing");
            commitEndFrame = bot.updateFrame + CommitFrames;
            commitAttackDelayEndFrame = bot.updateFrame + Random.Shared.Next(MinCommitAttackDelay, MaxCommitAttackDelay + 1);
            // The next stalemate only counts from once this commit is over
            stalemateStartFrame = commitEndFrame;
            stalemateFrames = Random.Shared.Next(MinStalemateFrames, MaxStalemateFrames + 1);
        }

        void ResetStalemate()
        {
            lastSeenOwnHitFrame = character.damagableComponent.lastHitByEnemyFrame;
            lastSeenTargetHitFrame = targeter.target.damagableComponent.lastHitByEnemyFrame;
            stalemateStartFrame = bot.updateFrame;
            stalemateFrames = Random.Shared.Next(MinStalemateFrames, MaxStalemateFrames + 1);
            commitEndFrame = int.MinValue;
        }

        // A target with a stronger melee weapon that can swing back
        public bool OutclassesInMelee(Character target)
        {
            if (target.charState is FrozenState or StunState or SleepState || BotTargeter.IsSwimming(target)) return false;
            return BotWeapons.GetMeleeTier(target) > BotWeapons.GetMeleeTier(character);
        }

        // Not by CanUseOn, which flips while i.e. a boomerang is out, and would have the bot step in and back out between throws
        static bool HasNonMeleeWeapon(List<BotWeaponSlot> slots)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].weapon.role is BotWeaponRole.Ranged or BotWeaponRole.Stun) return true;
            }
            return false;
        }

        void UpdateAlignProgress()
        {
            if (lastAlignPos == null || character.pos != lastAlignPos.Value)
            {
                alignFramesWithoutProgress = 0;
            }
            else if (++alignFramesWithoutProgress >= AlignNoProgressFrames)
            {
                alignFramesWithoutProgress = 0;
                alignBackoff.MarkChecked();
            }
            lastAlignPos = null;
        }

        // Some attacks read the aim partway through, so keep holding it after the press
        bool TryHoldAimDuringAttack(BehaviorInputs inputs, Character target)
        {
            foreach (BotWeapon weapon in BotWeapons.all)
            {
                if (weapon.HoldsAimDuring(character.charState))
                {
                    BotAimer.GetAimDir(character, weapon, target).AddHeldInputs(inputs.held);
                    return true;
                }
            }
            return false;
        }
    }
}
