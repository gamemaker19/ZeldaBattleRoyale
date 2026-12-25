using Shared;

namespace Royale2D
{
    // Rolls down a straight stretch of path the bot is already walking, diagonals included, for the speed boost, to put out a fire, or
    // into a tree the BN is farming (see BotTreeBonker).
    // A path roll goes the way the BN holds, so it only adds the Roll press
    public class RollReflex : BotReflex
    {
        // Past where the roll ends, so it never ends right up against something
        const int MarginTiles = 1;
        // Off the path line by more than this, the roll would drift off the path's nodes
        const int MaxPathOffset = 2;
        const int MinTreeRollGap = 12;
        // How far short of the roll's full distance the tree has to be, so the roll surely reaches it
        const int TreeRollOverlap = 4;

        // Drawn once, so spamming is a lasting trait of the bot. Kept as the draw since difficulty can change mid match
        readonly int combatRollSpamDraw = Random.Shared.Next(100);
        bool rollsOutOfFire;
        int lastSeenBurnFrames = -1;

        public RollReflex(Bot bot) : base(bot)
        {
        }

        public override bool TryAddInputs(BehaviorInputs inputs)
        {
            if (!bot.isSmart) return false;
            // Dumb bots stay easy to run down
            bool isEasy = character.botDifficulty == BotDifficulty.Easy;
            bool wantsFireRoll = !isEasy && WantsToRollOutOfFire();
            if (inputs.pressed.Count > 0 || inputs.held.Contains(Control.Attack) || character.charState is not IdleState idleState
                || character.bunnyComponent.isBunny || RollState.IsDisabled(character) || !RollState.IsOffCooldown(character) || bot.behaviorNode is DodgeBN or BattleBusBN)
            {
                return false;
            }

            if (wantsFireRoll && TryAddFireRollInputs(inputs, idleState)) return true;
            // Bonking a tree is for farming, not fighting, so easy bots do it too
            if (bot.behaviorNode?.GetBonkTree() is ShakableTree tree && TryAddTreeRollInputs(inputs, idleState, tree)) return true;
            if (bot.behaviorNode is CombatBN && SpamsCombatRolls() && TryAddCombatRollInputs(inputs)) return true;
            if (isEasy) return false;

            IntPoint dir = GetHeldDir(inputs);
            if (dir.x == 0 && dir.y == 0) return false;
            if (bot.behaviorNode?.GetCurrentPathData() is not GridCoordsPathData pathData || !pathData.IsLinedUpAlong(dir, MaxPathOffset)) return false;

            bool diagonal = dir.x != 0 && dir.y != 0;
            Fd axisDistance = RollState.GetAxisDistance(character, diagonal);
            int neededTiles = ((axisDistance.intVal + 7) / 8) + MarginTiles;
            if (pathData.GetStraightTilesAhead(dir, neededTiles) < neededTiles) return false;

            // Rolling up to a target would only end the roll where it could swing
            if (bot.behaviorNode is CombatBN combatBN && combatBN.target.section == character.section
                && combatBN.target.GetCenterPos().DistanceTo(character.GetCenterPos()) <= RollState.GetAxisDistance(character, false))
            {
                return false;
            }

            // The costlier checks come last, since this runs every idle frame while walking
            if (idleState.GetPotentialAction() != null || bot.IsInDanger()) return false;

            inputs.pressed.Add(Control.Roll);
            return true;
        }

        bool SpamsCombatRolls()
        {
            int chancePercent = Debug.main?.forceBotCombatRollSpamChancePercent ?? BotDifficulties.GetCombatRollSpamChancePercent(character.botDifficulty);
            return combatRollSpamDraw < chancePercent;
        }

        // Pure impulse: rolls whichever way it was going, or facing if it was standing still, as long as nothing is in the way
        bool TryAddCombatRollInputs(BehaviorInputs inputs)
        {
            IntPoint dir = GetHeldDir(inputs);
            bool standingStill = dir.x == 0 && dir.y == 0;
            if (standingStill) dir = Helpers.DirToVec(character.dir);

            int distance = RollState.GetAxisDistance(character, dir.x != 0 && dir.y != 0).intVal;
            if (!BotAimer.CanSlide(character, new IntPoint(dir.x * distance, dir.y * distance))) return false;

            if (standingStill) inputs.held.Add(Control.FromDirection(character.dir));
            inputs.pressed.Add(Control.Roll);
            return true;
        }

        // Rolls straight at the tree once the roll would reach it. Not from right up against it, since hitting a wall before the roll gets
        // going just stops it without a bonk (see RollState.OnTileCollision). Item trees only drop to a dash or quake, so a roll does nothing
        bool TryAddTreeRollInputs(BehaviorInputs inputs, IdleState idleState, ShakableTree tree)
        {
            string facing = Control.FromDirection(character.dir);
            if (tree.IsItemTree() || !inputs.held.Contains(facing) || BotTreeBonker.GetGapAhead(character, tree, character.dir) is not int gap) return false;
            if (gap < MinTreeRollGap || gap > RollState.GetAxisDistance(character, false).intVal - TreeRollOverlap) return false;
            if (idleState.GetPotentialAction() != null || bot.IsInDanger()) return false;

            inputs.held.Clear();
            inputs.held.Add(facing);
            inputs.pressed.Add(Control.Roll);
            return true;
        }

        // Decided once per burn, so a bot that passes on rolling keeps burning instead of rerolling every frame until it rolls.
        // burnFrames restarts on every Burn, so a drop means a new burn
        bool WantsToRollOutOfFire()
        {
            BurnableComponent burn = character.burnableComponent;
            if (burn.burnTime <= 0)
            {
                lastSeenBurnFrames = -1;
                return false;
            }

            if (lastSeenBurnFrames == -1 || burn.burnFrames < lastSeenBurnFrames)
            {
                rollsOutOfFire = Random.Shared.Next(100) < BotDifficulties.GetRollOutOfFireChancePercent(character.botDifficulty);
            }
            lastSeenBurnFrames = burn.burnFrames;
            return rollsOutOfFire;
        }

        // Rolls the way it faces. Skipped while that way is blocked
        // (walls, pits, water, spikes), which the bot's walking soon turns it away from
        bool TryAddFireRollInputs(BehaviorInputs inputs, IdleState idleState)
        {
            if (idleState.GetPotentialAction() != null) return false;

            IntPoint facing = Helpers.DirToVec(character.dir);
            int distance = RollState.GetAxisDistance(character, false).intVal;
            if (!BotAimer.CanSlide(character, new IntPoint(facing.x * distance, facing.y * distance))) return false;

            inputs.held.Clear();
            inputs.held.Add(Control.FromDirection(character.dir));
            inputs.pressed.Add(Control.Roll);
            return true;
        }
    }
}
