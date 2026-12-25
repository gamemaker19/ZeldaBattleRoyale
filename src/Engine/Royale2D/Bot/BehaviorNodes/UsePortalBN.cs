namespace Royale2D
{
    public class UsePortalBNEligibility
    {
        // Further than this and the portal is likely to fade before the bot gets there
        const int MaxDistance = 160;

        readonly Bot bot;

        public UsePortalBNEligibility(Bot bot)
        {
            this.bot = bot;
        }

        // Cheap enough to check every time, so dumb bots follow allies through too. Checked twice: chasing a combat target's portal goes
        // ahead of combat, while following an ally's (includeAllyPortals) comes after it, so a bot doesn't walk out of a fight
        public bool IsEligible(bool includeAllyPortals, out UsePortalBN? usePortalBN)
        {
            usePortalBN = null;
            if (bot.behaviorNode is UsePortalBN current && !current.IsDoneOrAborted() && (includeAllyPortals || current.isChase))
            {
                usePortalBN = current;
                return true;
            }

            // Mid-warp it's still standing on the portal it just took. Marked here too, in case it was taken after the BN that went for it was replaced
            if (bot.character.charState is MagicMirrorState mirrorState)
            {
                if (mirrorState.portal != null && !bot.usedMirrorPortals.Contains(mirrorState.portal)) bot.usedMirrorPortals.Add(mirrorState.portal);
                return false;
            }

            bot.usedMirrorPortals.RemoveAll(IsDestroyed);
            if (FindPortal(includeAllyPortals) is not MirrorPortal portal)
            {
                return false;
            }

            bool isChase = portal.owner == bot.mirrorChaseTarget;
            bot.BotLog($"UsePortalBN going through {portal.owner.player.name}'s mirror portal{(isChase ? " after them" : "")}");
            usePortalBN = new UsePortalBN(bot, portal, isChase);
            return true;
        }

        static readonly Predicate<MirrorPortal> IsDestroyed = portal => portal.isDestroyed;

        // The closest nearby portal of the combat target that warped away from the bot, or of an ally (in team modes). Each is only taken once,
        // or a bot could keep going back through one whose destination is nearby
        MirrorPortal? FindPortal(bool includeAllyPortals)
        {
            Character character = bot.character;
            Character? chaseTarget = bot.mirrorChaseTarget;
            bool isTeams = bot.world.match.settings.isTeams;
            bool canChase = chaseTarget != null && chaseTarget.IsAlive() && bot.inventoryManager.HasAttackingWeapon();
            bool chasePortalExists = false;
            MirrorPortal? closest = null;
            int closestDistance = 0;
            foreach (MirrorPortal portal in bot.world.mirrorPortals)
            {
                if (portal.isDestroyed) continue;
                bool isChasePortal = portal.owner == chaseTarget;
                if (isChasePortal) chasePortalExists = true;

                if (bot.usedMirrorPortals.Contains(portal)) continue;
                bool isAllyPortal = includeAllyPortals && isTeams && portal.owner != character && portal.owner.IsAlive() && portal.owner.IsAlliedWith(character);
                if (!(isChasePortal && canChase) && !isAllyPortal) continue;
                if (portal.section != character.section) continue;

                int distance = portal.pos.DistanceTo(character.pos).intVal;
                if (distance <= MaxDistance && (closest == null || distance < closestDistance))
                {
                    closest = portal;
                    closestDistance = distance;
                }
            }

            // Still warping out means their portal is on its way
            if (chaseTarget != null && !chasePortalExists && chaseTarget.charState is not MagicMirrorState)
            {
                bot.mirrorChaseTarget = null;
            }
            return closest;
        }
    }

    // Walks onto a mirror portal and takes it, to warp after whoever left it
    public class UsePortalBN : BehaviorNode
    {
        // In bot time. Long enough to walk MaxDistance around a few obstacles
        const int MaxFrames = 5 * 60;
        const int MoveToPortalThreshold = 2;
        const int MaxFramesOnPortal = 60;

        public readonly MirrorPortal portal;
        // Following a combat target rather than an ally
        public readonly bool isChase;
        readonly MoveBN moveBN;
        int frames;
        int framesOnPortal;

        public UsePortalBN(Bot bot, MirrorPortal portal, bool isChase) : base(bot)
        {
            this.portal = portal;
            this.isChase = isChase;
            moveBN = new MoveBN(bot, bot.GetPathfindingGridCoords(portal.baseLayer, portal.coords), portal.section, debugReason: "mirror portal");
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (character.charState is MagicMirrorState mirrorState && mirrorState.portal == portal)
            {
                if (bot.mirrorChaseTarget == portal.owner) bot.mirrorChaseTarget = null;
                if (!bot.usedMirrorPortals.Contains(portal)) bot.usedMirrorPortals.Add(portal);
                status = BehaviorStatus.Done;
                return inputs;
            }

            if (portal.isDestroyed || portal.section != character.section || ++frames > MaxFrames || framesOnPortal > MaxFramesOnPortal)
            {
                // Marked so FindPortal doesn't hand the same portal straight back
                if (!bot.usedMirrorPortals.Contains(portal)) bot.usedMirrorPortals.Add(portal);
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            if (character.charState is IdleState idleState && idleState.GetPotentialAction() is PotentialAction action && action.IsTakingPortal(portal))
            {
                inputs.pressed.Add(Control.Action);
                return inputs;
            }

            // Standing on it without it being offered means something else in reach outranks it (see TakePortalPA)
            FdPoint delta = bot.GetCurrentOrPredictedCenterPos().DirTo(portal.pos);
            if (delta.x.abs <= MoveToPortalThreshold && delta.y.abs <= MoveToPortalThreshold) framesOnPortal++;

            // Falls back to walking straight at it if the path fails, since it's close by
            if (moveBN.status == BehaviorStatus.Running)
            {
                BehaviorInputs moveInputs = moveBN.Update();
                if (moveBN.status != BehaviorStatus.Aborted) return moveInputs;
            }

            if (delta.x < -MoveToPortalThreshold) inputs.held.Add(Control.Left);
            else if (delta.x > MoveToPortalThreshold) inputs.held.Add(Control.Right);
            if (delta.y < -MoveToPortalThreshold) inputs.held.Add(Control.Up);
            else if (delta.y > MoveToPortalThreshold) inputs.held.Add(Control.Down);
            return inputs;
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.GetCurrentPathData();
        }
    }
}
