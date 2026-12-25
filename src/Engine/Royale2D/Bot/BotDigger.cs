namespace Royale2D
{
    // Digs one of the shovel's 16x16 dig blocks. The shovel digs a point beside the character, on its left when facing left and its right
    // otherwise, so there are a few spots beside the block where a dig lands on it with at least 4px to spare each way. The bot walks to the
    // closest one, and only presses the shovel once the game's own dig point check says it lands. If facing the wrong way, a one frame tap
    // turns it, moving it a pixel or two. It never holds a direction to line up. Shared by digging up buried loot and farming
    public class BotDigger
    {
        // After arriving, how long to wait for the dig to land before giving up on it
        const int ArrivedGiveUpFrames = 30;
        const int MaxDigs = 2;
        const int MaxTurns = 2;
        // Presses land a frame late, so the bot still reads as idle and facing the old way for a frame or two after one
        const int PressPendingFrames = 2;

        readonly Bot bot;
        public readonly GridCoords block;
        int arrivedFrames;
        int digs;
        int turns;
        int lastPressFrame = int.MinValue / 2;

        Character character => bot.character;

        public BotDigger(Bot bot, GridCoords block)
        {
            this.bot = bot;
            this.block = block;
        }

        // Digs on the way too, as soon as a dig would land. Only turns around once arrived: on the way, the tap's own step could carry the
        // dig point back out over the block's edge, and the bot would turn back and forth there forever, since it never gets to arrive
        public bool TryAddInputs(BehaviorInputs inputs, bool arrived)
        {
            if (bot.updateFrame - lastPressFrame <= PressPendingFrames) return true;
            if (digs >= MaxDigs || character.charState is not IdleState || !character.CanUseItems()) return false;

            int slot = character.inventory.GetFirstSelectableItemSlot(ItemType.shovel);
            if (slot < 0) return false;

            if (DigLands(character.xDir))
            {
                inputs.Clear();
                inputs.pressed.Add(Control.GetSelectItemControl(slot));
                inputs.pressed.Add(Control.Item);
                digs++;
                lastPressFrame = bot.updateFrame;
                return true;
            }

            if (arrived && turns < MaxTurns && DigLands(-character.xDir))
            {
                turns++;
                inputs.Clear();
                inputs.held.Add(character.xDir > 0 ? Control.Left : Control.Right);
                lastPressFrame = bot.updateFrame;
                return true;
            }
            return false;
        }

        // Call once per update, after TryAddInputs found nothing to do. Only counts while idle, so a dig still playing out isn't given up on
        public bool UpdateGivenUp(MoveBN moveBN)
        {
            if (moveBN.status == BehaviorStatus.Aborted) return true;
            if (character.charState is not IdleState) return false;
            return digs >= MaxDigs || (moveBN.status == BehaviorStatus.Done && ++arrivedFrames > ArrivedGiveUpFrames);
        }

        bool DigLands(int xDir)
        {
            FdPoint digPos = character.GetCenterPos().AddXY(ShovelState.DigOffsetX * xDir, ShovelState.DigOffsetY);
            return ShovelState.GetDigBlockCoords(digPos).Equals(block);
        }

        // The pathfinding coords of the closest spot beside the block a dig from there lands on, or null if none is walkable and out of the storm.
        // Paths end with the character's center on the coords' node point, which is the center of their 2x2 tile footprint
        public static GridCoords? GetStandCoords(Bot bot, GridCoords block)
        {
            Character character = bot.character;
            WorldSectionLayer layer = character.baseLayer;
            GridCoords from = character.GetGridCoords();
            GridCoords? best = null;
            int bestDistance = int.MaxValue;
            // Facing right, the center on the block's left edge digs its middle. Facing left, the center on its right edge does. Either of
            // the block's top two rows of nodes works vertically
            foreach (int jOffset in StandJOffsets)
            {
                for (int iOffset = -1; iOffset <= 0; iOffset++)
                {
                    GridCoords coords = new(block.i + iOffset, block.j + jOffset);
                    if (!bot.pathfinder.IsWalkable(layer.tileGrid, coords) || bot.world.storm.IsGridCoordsInStorm(coords, character.section)) continue;

                    int distance = Math.Abs(coords.i - from.i) + Math.Abs(coords.j - from.j);
                    if (distance < bestDistance)
                    {
                        best = coords;
                        bestDistance = distance;
                    }
                }
            }
            return best;
        }

        static readonly int[] StandJOffsets = [-1, ShovelState.DigBlockTiles - 1];
    }
}
