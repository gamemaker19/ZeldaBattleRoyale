namespace Royale2D
{
    // Dashes with the pegasus boots down a long straight stretch of path, into a rock pile in the way (paths go through them for bots
    // with the boots, letting go of a spin charge first), into a sparkling tree the BN is after (see ItemTreeBN), or at an enemy lined up ahead when it has a sword or the enemy is frozen. Holds the action button through the charge. A dash only ends
    // on a direction other than its own, so the BN's held turn ends a travel dash, and one with nowhere left to go is stopped by holding back
    public class PegasusBootsReflex : BotReflex
    {
        const int CooldownFrames = 60;
        // Charging takes a while, so shorter stretches are quicker walked
        const int MinStraightPathTiles = 16;
        const int MinAttackDistance = 32;
        const int MaxAttackDistance = 112;
        const int AttackLaneHalfWidth = 8;
        // Looser once dashing, so a target stepping aside a little still gets run into
        const int AttackKeepLaneHalfWidth = 16;
        const int ChargePressPendingFrames = 2;
        const int AttackRollFrames = 30;
        const int RockPileCornerBlockedFrames = 15;
        const int RockPileCornerBlockedRadius = 4;
        // The bot's facing can flicker between directions there
        const int RockPileCornerGapFrames = 5;

        // How far ahead an item tree can be to dash into it
        const int MaxTreeDashGap = 96;

        enum DashReason { Travel, RockPile, Attack, Tree }

        readonly BotCooldown cooldown;
        readonly BotCooldown attackRollCooldown;
        DashReason? reason;
        int chargePressFrame;
        Character? attackTarget;
        FdPoint rockPileCornerPos;
        int rockPileCornerFrame;
        int lastRockPileCornerFrame = -1;

        public PegasusBootsReflex(Bot bot) : base(bot)
        {
            cooldown = new BotCooldown(bot, CooldownFrames);
            attackRollCooldown = new BotCooldown(bot, AttackRollFrames);
        }

        public override bool TryAddInputs(BehaviorInputs inputs)
        {
            if (character.charState is DashChargeState) return reason != null && HoldCharge(inputs);
            if (character.charState is DashState) return reason != null && SteerDash(inputs);
            // A dash goes back to dashing after a ledge jump
            if (character.charState is LedgeJumpState) return false;
            // Inputs land a frame late, so the press that starts the charge is still pending while the bot reads as idle, and the charge's
            // first frame already needs the button held
            if (reason != null && character.charState is IdleState && bot.updateFrame - chargePressFrame <= ChargePressPendingFrames)
            {
                inputs.held.Add(Control.Action);
                return true;
            }
            reason = null;
            if (TryLetGoOfSpinChargeForRockPile(inputs)) return true;
            return TryStartCharge(inputs);
        }

        // A spin charge held while chasing would keep the bot out of idle, pinned against a rock pile its path dashes through
        bool TryLetGoOfSpinChargeForRockPile(BehaviorInputs inputs)
        {
            if (character.charState is not SpinAttackChargeState || !inputs.held.Contains(Control.Attack) || !character.CanUseItems()
                || !character.inventory.HasItem(ItemType.pegasusBoots) || !cooldown.IsReady() || bot.behaviorNode is DodgeBN)
            {
                return false;
            }

            // The charge strafes, so the bot may not face the way it walks
            Direction? heldDir = GetOnlyHeldDirection(inputs);
            if (heldDir == null) return false;
            if (!IsRockPileAhead(heldDir.Value)) return false;

            inputs.held.Remove(Control.Attack);
            return true;
        }

        bool TryStartCharge(BehaviorInputs inputs)
        {
            if (inputs.pressed.Count > 0 || inputs.held.Contains(Control.Attack) || character.charState is not IdleState idleState
                || !character.CanUseItems() || !character.inventory.HasItem(ItemType.pegasusBoots) || !cooldown.IsReady()
                || bot.behaviorNode is DodgeBN or BattleBusBN)
            {
                return false;
            }

            // The costlier checks come after a reason is found, since this runs every idle frame for every bot with the boots
            DashReason? newReason = GetDashReason(inputs);
            if (newReason == null || idleState.GetPotentialAction() is PotentialAction { } action && !action.HasError() || bot.IsInDanger()) return false;

            reason = newReason;
            chargePressFrame = bot.updateFrame;
            if (newReason == DashReason.Attack) bot.MarkAttacked();
            RemoveDirections(inputs);
            inputs.pressed.Add(Control.Action);
            inputs.held.Add(Control.Action);
            cooldown.MarkChecked();
            bot.BotLog($"Charging a pegasus boots dash ({newReason})");
            return true;
        }

        DashReason? GetDashReason(BehaviorInputs inputs)
        {
            string facing = GetControl(character.dir);
            if (bot.behaviorNode is CombatBN combatBN && !combatBN.OutclassesInMelee(combatBN.target)
                && IsAttackLinedUp(combatBN.target, AttackLaneHalfWidth, MinAttackDistance) && bot.IsAttackReady()
                && (IsShatterTarget(combatBN.target) || RollAttackChance()))
            {
                attackTarget = combatBN.target;
                return DashReason.Attack;
            }
            if (!inputs.held.Contains(facing)) return null;
            if (IsHoldingOnly(inputs, facing) && IsItemTreeAhead()) return DashReason.Tree;
            if (IsRockPileAhead(character.dir) || IsBlockedByRockPileCorner()) return DashReason.RockPile;
            if (IsHoldingOnly(inputs, facing) && GetStraightPathTiles() >= MinStraightPathTiles) return DashReason.Travel;
            return null;
        }

        static bool IsShatterTarget(Character target)
        {
            return PlaytestFlags.RollAndDashShatterFrozen && target.charState is FrozenState { inWater: false };
        }

        // Only rolled every so often, so staying lined up doesn't make a dash near certain
        bool RollAttackChance()
        {
            if (!attackRollCooldown.IsReady()) return false;
            attackRollCooldown.MarkChecked();
            int chancePercent = Debug.main?.forceBotDashAttackChancePercent ?? BotDifficulties.GetDashAttackChancePercent(character.botDifficulty);
            return Random.Shared.Next(100) < chancePercent;
        }

        bool HoldCharge(BehaviorInputs inputs)
        {
            // Letting go cancels the charge
            if (bot.behaviorNode is DodgeBN) return false;
            if (reason == DashReason.Attack && !IsAttackStillLinedUp()) return false;
            if (reason == DashReason.Travel && !inputs.held.Contains(GetControl(character.dir))) return false;
            if (reason == DashReason.Tree && !IsItemTreeAhead()) return false;

            RemoveDirections(inputs);
            inputs.held.Add(Control.Action);
            return true;
        }

        bool SteerDash(BehaviorInputs inputs)
        {
            // A path turning at the rock pile would end the dash before it reaches it
            if ((reason == DashReason.Attack && IsAttackStillLinedUp()) || reason == DashReason.Tree
                || (reason == DashReason.RockPile && IsRockPileAhead(character.dir, fullWidth: true)))
            {
                RemoveDirections(inputs);
                return true;
            }
            if (HoldsAnyDirection(inputs)) return false;

            inputs.held.Add(GetControl(GetOpposite(character.dir)));
            return true;
        }

        bool IsRockPileAhead(Direction dir, bool fullWidth = false)
        {
            return DashState.GetRockPileAhead(character, dir, fullWidth) != null;
        }

        // Pinned with only a shoulder against the rock pile. Walking past its edge touches it the same way, so it takes staying there a bit
        bool IsBlockedByRockPileCorner()
        {
            if (!IsRockPileAhead(character.dir, fullWidth: true)) return false;

            bool isSameSpot = bot.updateFrame - lastRockPileCornerFrame <= RockPileCornerGapFrames && character.pos.DistanceTo(rockPileCornerPos) <= RockPileCornerBlockedRadius;
            lastRockPileCornerFrame = bot.updateFrame;
            if (!isSameSpot)
            {
                rockPileCornerPos = character.pos;
                rockPileCornerFrame = bot.updateFrame;
            }
            return bot.updateFrame - rockPileCornerFrame >= RockPileCornerBlockedFrames;
        }

        // The BN's sparkling tree, lined up ahead. Only item trees, which drop their item to a dash but not a roll
        bool IsItemTreeAhead()
        {
            return bot.behaviorNode?.GetBonkTree() is ShakableTree tree && tree.HasItem()
                && BotTreeBonker.GetGapAhead(character, tree, character.dir) is int gap && gap <= MaxTreeDashGap;
        }

        bool IsAttackStillLinedUp()
        {
            return attackTarget != null && bot.behaviorNode is CombatBN combatBN && combatBN.target == attackTarget
                && IsAttackLinedUp(attackTarget, AttackKeepLaneHalfWidth, 0);
        }

        // Only with a sword, which is what makes the dash hurt, unless the target is frozen, which the dash shatters
        bool IsAttackLinedUp(Character target, int laneHalfWidth, int minDistance)
        {
            if (target.section != character.section) return false;
            if (!IsShatterTarget(target) && (character.inventory.SwordLevel() == 0 || !BotWeapons.sword.CanUseOn(character, target))) return false;

            IntPoint forward = Helpers.DirToFdVec(character.dir).ToIntPoint();
            IntPoint rel = (target.GetCenterPos() - character.GetCenterPos()).ToIntPoint();
            int along = (rel.x * forward.x) + (rel.y * forward.y);
            int side = Math.Abs((rel.x * forward.y) - (rel.y * forward.x));
            return along >= minDistance && along <= MaxAttackDistance && side <= laneHalfWidth && BotAimer.CanSlide(character, rel);
        }

        // Stops counting once there are enough to dash
        int GetStraightPathTiles()
        {
            if (bot.behaviorNode?.GetCurrentPathData() is not GridCoordsPathData pathData) return 0;
            return pathData.GetStraightTilesAhead(Helpers.DirToVec(character.dir), MinStraightPathTiles);
        }

        static bool IsHoldingOnly(BehaviorInputs inputs, string control)
        {
            int count = 0;
            for (int i = 0; i < inputs.held.Count; i++)
            {
                if (IsDirection(inputs.held[i]) && ++count > 1) return false;
            }
            return count == 1 && inputs.held.Contains(control);
        }

        static Direction? GetOnlyHeldDirection(BehaviorInputs inputs)
        {
            Direction? dir = null;
            for (int i = 0; i < inputs.held.Count; i++)
            {
                if (!IsDirection(inputs.held[i])) continue;
                if (dir != null) return null;
                dir = GetDirection(inputs.held[i]);
            }
            return dir;
        }

        static Direction GetDirection(string control)
        {
            if (control == Control.Left) return Direction.Left;
            if (control == Control.Right) return Direction.Right;
            if (control == Control.Up) return Direction.Up;
            return Direction.Down;
        }

        static bool HoldsAnyDirection(BehaviorInputs inputs)
        {
            for (int i = 0; i < inputs.held.Count; i++)
            {
                if (IsDirection(inputs.held[i])) return true;
            }
            return false;
        }

        static string GetControl(Direction dir)
        {
            return dir switch
            {
                Direction.Left => Control.Left,
                Direction.Right => Control.Right,
                Direction.Up => Control.Up,
                _ => Control.Down,
            };
        }

        static Direction GetOpposite(Direction dir)
        {
            return dir switch
            {
                Direction.Left => Direction.Right,
                Direction.Right => Direction.Left,
                Direction.Up => Direction.Down,
                _ => Direction.Up,
            };
        }
    }
}
