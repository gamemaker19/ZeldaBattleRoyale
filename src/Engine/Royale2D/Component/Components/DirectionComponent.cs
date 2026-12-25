namespace Royale2D
{
    public class DirectionComponent : Component
    {
        public Direction direction { get; private set; }
        bool disableFlipX;  // Some sprites are not flipped on X axis but have standalone left sprite (like spin attack) because flipping is overcomplex/broken in these cases

        public DirectionComponent(Actor actor, Direction direction) : base(actor)
        {
            Change(direction);
        }

        public void SetDisableFlipX(bool disableFlipX)
        {
            this.disableFlipX = disableFlipX;
        }

        public void Change(Direction newDirection)
        {
            direction = newDirection;
        }

        // Only a right sprite standing in for left is flipped, so up/down and undirected sprites always face the same way
        public void SyncXDir(string spriteName)
        {
            bool flip = direction == Direction.Left && !disableFlipX && spriteName.Contains("_right", StringComparison.Ordinal);
            actor.xDir = flip ? -1 : 1;
        }

        public static string GetSpriteName(Direction direction, string baseSpriteName, bool disableFlipX)
        {
            if (direction == Direction.Left && !disableFlipX) return StringConcatCache.Get(baseSpriteName, "_right");
            if (direction == Direction.Left && disableFlipX) return StringConcatCache.Get(baseSpriteName, "_left");
            if (direction == Direction.Right) return StringConcatCache.Get(baseSpriteName, "_right");
            if (direction == Direction.Up) return StringConcatCache.Get(baseSpriteName, "_up");
            return StringConcatCache.Get(baseSpriteName, "_down");
        }

        public string GetSpriteName(string baseSpriteName)
        {
            return GetSpriteName(direction, baseSpriteName, disableFlipX);
        }

        public IntPoint ForwardUnitIntVec()
        {
            return Helpers.DirToVec(direction);
        }

        public FdPoint ForwardFdVec(int amount)
        {
            return Helpers.DirToFdVec(direction) * amount;
        }

        public FdPoint ForwardFdVec(Fd amount)
        {
            return Helpers.DirToFdVec(direction) * amount;
        }

        public int GetXDir()
        {
            if (direction == Direction.Left) return -1;
            return 1;
        }
    }
}
