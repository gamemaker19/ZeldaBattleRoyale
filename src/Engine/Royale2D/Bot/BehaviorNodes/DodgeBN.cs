using Pathfinding;
using Shared;

namespace Royale2D
{
    public class DodgeBNEligibility
    {
        // After finding no way out, wait this long before trying again, rather than searching every frame while doing nothing else
        const int NoEscapeRetryFrames = 15;

        readonly Bot bot;
        int noEscapeRetryFrame;

        public DodgeBNEligibility(Bot bot)
        {
            this.bot = bot;
        }

        // Synchronous and cheap, so Bot can also check it every frame and switch to it at once rather than waiting on GetBehaviorNode
        public bool IsEligible(out DodgeBN? dodgeBN)
        {
            dodgeBN = null;
            Character character = bot.character;

            // A running one ends itself once the bot is safe
            if (bot.behaviorNode is DodgeBN current && !current.IsDoneOrAborted())
            {
                dodgeBN = current;
                return true;
            }

            if (bot.updateFrame < noEscapeRetryFrame) return false;
            // It can't stop and only turns slowly, so dodging would just steer it off its target
            if (character.charState is HurricaneSpinState) return false;
            if (!character.section.botDangerZones.IsInDanger(character, character.GetCenterPos()))
            {
                return false;
            }

            dodgeBN = new DodgeBN(bot);
            return true;
        }

        public void OnNoEscape()
        {
            noEscapeRetryFrame = bot.updateFrame + NoEscapeRetryFrames;
        }
    }

    // Gets out of the way of projectiles about to hit the bot, by pathfinding to the nearest safe tile, which keeps clear of walls, pits etc.
    public class DodgeBN : BehaviorNode
    {
        // Escapes are short, so this stays cheap enough to run on the main thread, without waiting on the worker
        const int EscapeMaxVisitedTiles = 200;
        // Medallion circles are 16 tiles across from the caster, far past the usual search. Only searched when inside one
        const int CircleEscapeMaxVisitedTiles = 1024;
        const int RunAwayThreshold = 2;
        // Mid-fight, stays put this long once safe, so the bot doesn't flip between backing off and stepping back in at the danger's edge
        const int CombatLingerFrames = 10;
        readonly int startFrame;
        int safeFrames;

        readonly Func<GridCoords, bool> isSafeFunc;
        readonly Func<GridCoords, bool> isSafeOffHazardFunc;
        MoveBN? escapeMoveBN;
        GridCoords escapeCoords;
        // Set once no safe tile turned up inside a circle zone, after which the bot just runs straight away from its center until clear
        FdPoint? runAwayFrom;

        public DodgeBN(Bot bot) : base(bot)
        {
            isSafeFunc = IsSafe;
            isSafeOffHazardFunc = coords => IsSafe(coords) && !BotTileHazards.IsFootprintOnHazard(character.baseLayer.tileGrid, coords);
            startFrame = bot.updateFrame;
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();
            // Still in danger after this long, i.e. cornered by a stronger melee character, so it fights back instead
            if (bot.updateFrame - startFrame >= Bot.MeleeThreatStandGroundFrames) bot.IgnoreMeleeThreats("still in danger after dodging a while");
            if (!character.section.botDangerZones.IsInDanger(character, character.GetCenterPos()))
            {
                if (bot.GetCombatBN() == null || ++safeFrames >= CombatLingerFrames) status = BehaviorStatus.Done;
                return inputs;
            }
            safeFrames = 0;

            // Rechecked so a finished cast hands back to the normal escape from whatever danger is left
            if (runAwayFrom != null)
            {
                runAwayFrom = character.section.botDangerZones.GetDangerousCircleCenter(character, character.GetCenterPos());
                if (runAwayFrom is FdPoint center)
                {
                    AddRunAwayInputs(center);
                    return inputs;
                }
                escapeMoveBN = null;
            }

            // The move ends once the bot is in the escape tile, which can leave it a few pixels short and still clipping the danger. Replanning
            // would just pick the same tile again, so it walks the rest of the way to the spot that was checked as safe
            if (escapeMoveBN?.status == BehaviorStatus.Done && IsSafe(escapeCoords))
            {
                AddMoveTowardInputs(escapeCoords.ToNavMeshNodeFdPoint());
                if (inputs.held.Count > 0) return inputs;
            }

            // Replanned if a newer projectile made the escape tile unsafe too
            if (escapeMoveBN == null || escapeMoveBN.IsDoneOrAborted() || !IsSafe(escapeCoords))
            {
                // Spikes beat getting hit, so a dodge only lands on them when nothing else nearby is safe
                GridCoords? safeCoords = FindSafeCoords(isSafeOffHazardFunc, EscapeMaxVisitedTiles) ?? FindSafeCoords(isSafeFunc, EscapeMaxVisitedTiles);
                FdPoint? circleCenter = safeCoords == null ? character.section.botDangerZones.GetDangerousCircleCenter(character, character.GetCenterPos()) : null;
                if (circleCenter != null)
                {
                    safeCoords = FindSafeCoords(isSafeFunc, CircleEscapeMaxVisitedTiles);
                    if (safeCoords == null)
                    {
                        bot.BotLog($"DodgeBN found no safe tile, running straight out of the circle");
                        runAwayFrom = circleCenter;
                        AddRunAwayInputs(circleCenter.Value);
                        return inputs;
                    }
                }

                if (safeCoords == null)
                {
                    bot.BotLog($"DodgeBN found no safe tile nearby");
                    bot.IgnoreMeleeThreats("no safe tile nearby");
                    bot.dodgeBNEligibility.OnNoEscape();
                    status = BehaviorStatus.Aborted;
                    return inputs;
                }

                escapeCoords = safeCoords.Value;
                escapeMoveBN = new MoveBN(bot, escapeCoords, character.section, debugReason: "dodge");
                bot.BotLog($"DodgeBN escaping to {escapeCoords}");
            }

            return escapeMoveBN.Update();
        }

        void AddMoveTowardInputs(FdPoint target)
        {
            FdPoint delta = target - character.GetCenterPos();
            if (delta.x < 0) inputs.held.Add(Control.Left);
            else if (delta.x > 0) inputs.held.Add(Control.Right);
            if (delta.y < 0) inputs.held.Add(Control.Up);
            else if (delta.y > 0) inputs.held.Add(Control.Down);
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return escapeMoveBN?.GetCurrentPathData();
        }

        GridCoords? FindSafeCoords(Func<GridCoords, bool> isSafe, int maxVisitedTiles)
        {
            return bot.pathfinder.With(world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache()).FindNearestTile(
                character.baseLayer.tileGrid, bot.GetPathfindingGridCoords(character), isSafe, maxVisitedTiles);
        }

        void AddRunAwayInputs(FdPoint center)
        {
            FdPoint away = center.DirTo(character.GetCenterPos());
            if (away.x < -RunAwayThreshold) inputs.held.Add(Control.Left);
            else if (away.x > RunAwayThreshold) inputs.held.Add(Control.Right);
            if (away.y < -RunAwayThreshold) inputs.held.Add(Control.Up);
            else if (away.y > RunAwayThreshold) inputs.held.Add(Control.Down);
            if (inputs.held.Count == 0) inputs.held.Add(Control.Down);
        }

        bool IsSafe(GridCoords coords)
        {
            return !character.section.botDangerZones.IsInDanger(character, coords.ToNavMeshNodeFdPoint());
        }
    }
}
