namespace Royale2D
{
    // A way a bot can aim an attack. Diagonals are only for attacks that read both held directions, like the boomerang
    public readonly struct BotAimDir
    {
        public readonly int x;
        public readonly int y;

        public static readonly BotAimDir Left = new(-1, 0);
        public static readonly BotAimDir Right = new(1, 0);
        public static readonly BotAimDir Up = new(0, -1);
        public static readonly BotAimDir Down = new(0, 1);
        public static readonly BotAimDir[] Cardinals = [Left, Right, Up, Down];
        public static readonly BotAimDir[] Diagonals = [new(-1, -1), new(1, -1), new(-1, 1), new(1, 1)];

        public BotAimDir(int x, int y)
        {
            this.x = x;
            this.y = y;
        }

        public bool isDiagonal => x != 0 && y != 0;

        public bool Equals(BotAimDir other)
        {
            return x == other.x && y == other.y;
        }

        // The cardinal facing a character would turn to, which is also the sprite direction its attack uses
        public Direction ToDirection()
        {
            if (x < 0) return Direction.Left;
            if (x > 0) return Direction.Right;
            return y < 0 ? Direction.Up : Direction.Down;
        }

        public static BotAimDir FromDirection(Direction dir)
        {
            return dir switch
            {
                Direction.Left => Left,
                Direction.Right => Right,
                Direction.Up => Up,
                _ => Down,
            };
        }

        // Faces the dominant axis of an offset
        public static BotAimDir FromOffset(IntPoint offset)
        {
            if (Math.Abs(offset.x) > Math.Abs(offset.y))
            {
                return offset.x < 0 ? Left : Right;
            }

            return offset.y < 0 ? Up : Down;
        }

        public void AddHeldInputs(List<string> held)
        {
            if (x < 0) held.Add(Control.Left);
            else if (x > 0) held.Add(Control.Right);
            if (y < 0) held.Add(Control.Up);
            else if (y > 0) held.Add(Control.Down);
        }
    }
}
