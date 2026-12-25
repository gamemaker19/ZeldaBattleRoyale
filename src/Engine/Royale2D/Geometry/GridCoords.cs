namespace Royale2D
{
    public struct GridCoords : IEquatable<GridCoords>
    {
        public int i;
        public int j;

        public GridCoords(int i, int j)
        {
            this.i = i;
            this.j = j;
        }

        public GridCoords(Shared.GridCoords sharedGridCoords) : this(sharedGridCoords.i, sharedGridCoords.j)
        {
        }

        public Point ToFloatPoint()
        {
            return new Point((j * 8) + 4, (i * 8) + 4);
        }

        public FdPoint ToFdPoint()
        {
            return new FdPoint((j * 8) + 4, (i * 8) + 4);
        }

        public FdPoint ToNavMeshNodeFdPoint()
        {
            return FdPoint.FromXY((j + 1) * 8, (i + 1) * 8);
        }

        public override string ToString()
        {
            return i.ToString() + "," + j.ToString();
        }

        public static string ToString(int i, int j)
        {
            return new GridCoords(i, j).ToString();
        }

        public static GridCoords Parse(string s)
        {
            return new GridCoords(int.Parse(s.Split(',')[0]), int.Parse(s.Split(',')[1]));
        }

        public override int GetHashCode()
        {
            return Helpers.GetIJHashCode(i, j);
        }

        public bool Equals(GridCoords other)
        {
            return i == other.i && j == other.j;
        }

        public override bool Equals(object? obj)
        {
            return obj is GridCoords other && Equals(other);
        }
    }
}
