namespace Royale2D
{
    // Breaks one tile clump the bot is walking into: swings once the sword would land on a cuttable one, or pushes at a liftable one
    // to face it and lifts once touching it. Shared by behaviors that need a clump gone, i.e. farming drops or digging out a bush hider
    public class BotClumpBreaker
    {
        // After arriving, how long to wait for the clump to break before giving up on it
        const int ArrivedGiveUpFrames = 30;
        const int MaxSwings = 3;
        // How close the bot's body has to be to the clump to push at it and lift
        const int LiftReach = 2;

        readonly Bot bot;
        public readonly TileClumpInstance clump;
        int arrivedFrames;
        int swings;
        int liftFrames;

        Character character => bot.character;

        public BotClumpBreaker(Bot bot, TileClumpInstance clump)
        {
            this.bot = bot;
            this.clump = clump;
        }

        public bool TryAddInputs(BehaviorInputs inputs)
        {
            return TryAddSwingInputs(inputs) || TryAddLiftInputs(inputs);
        }

        // Call once per update, after TryAddInputs found nothing to do
        public bool UpdateGivenUp(MoveBN moveBN)
        {
            return swings >= MaxSwings || liftFrames > ArrivedGiveUpFrames || moveBN.status == BehaviorStatus.Aborted ||
                (moveBN.status == BehaviorStatus.Done && ++arrivedFrames > ArrivedGiveUpFrames);
        }

        bool TryAddSwingInputs(BehaviorInputs inputs)
        {
            if (swings >= MaxSwings || !character.inventory.HasSword() || character.charState is not IdleState || !character.IsSwingReady() || !clump.tileClump.HasTag(TileClumpTags.Cuttable)) return false;

            // A swing only cuts at a single point ahead, so it waits until that point would land in the clump, and keeps walking in until then
            FdPoint center = character.GetCenterPos();
            BotAimDir dir = BotAimDir.FromOffset(center.DirTo(GetClumpCenter()).ToIntPoint());
            int contactDist = CharState.GetSwordSwingContactDist(SwordSwingState.GetSwordForLevel(character.inventory.SwordLevel()));
            int contactI = (center.y.intVal + (dir.y * contactDist)) / 8;
            int contactJ = (center.x.intVal + (dir.x * contactDist)) / 8;
            if (contactI < clump.i1 || contactI > clump.i2 || contactJ < clump.j1 || contactJ > clump.j2) return false;

            BotAimer.AddFireInputs(inputs, -1, dir);
            swings++;
            return true;
        }

        // Once touching it, pushes straight at it so the bot faces it, and lifts. Walking in at an angle can leave the bot facing along it
        bool TryAddLiftInputs(BehaviorInputs inputs)
        {
            if (!clump.tileClump.HasTag(TileClumpTags.Liftable) || character.charState is not IdleState idleState) return false;

            IntRect body = character.colliderComponent.GetWallColliderBoundingRect();
            IntRect clumpRect = new((clump.j1 * 8) - LiftReach, (clump.i1 * 8) - LiftReach, ((clump.j2 + 1) * 8) + LiftReach, ((clump.i2 + 1) * 8) + LiftReach);
            if (!body.Overlaps(clumpRect) || ++liftFrames > ArrivedGiveUpFrames) return false;

            BotAimDir.FromOffset(character.GetCenterPos().DirTo(GetClumpCenter()).ToIntPoint()).AddHeldInputs(inputs.held);
            if (idleState.GetPotentialAction()?.GetLiftingTileClumpInstance() is TileClumpInstance lifting && lifting.i1 == clump.i1 && lifting.j1 == clump.j1)
            {
                inputs.pressed.Add(Control.Action);
            }
            return true;
        }

        FdPoint GetClumpCenter()
        {
            return FdPoint.FromXY((clump.j1 + clump.j2 + 1) * 4, (clump.i1 + clump.i2 + 1) * 4);
        }

        // The pathfinding footprint (2x2 tiles from its coords) inside the clump furthest from the bot, so it walks into the clump
        public static GridCoords GetFarSideCoords(Character character, TileClumpInstance clump)
        {
            GridCoords from = character.GetGridCoords();
            int iLast = Math.Max(clump.i1, clump.i2 - 1);
            int jLast = Math.Max(clump.j1, clump.j2 - 1);
            return new GridCoords(from.i < clump.i1 ? iLast : clump.i1, from.j < clump.j1 ? jLast : clump.j1);
        }
    }
}
