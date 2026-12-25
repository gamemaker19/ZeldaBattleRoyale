using Shared;

namespace Royale2D
{
    public struct IntShape
    {
        public IntRect? rect;
        public IntIrt? irt;

        static readonly NoAllocList<IntPoint> points = new(4);

        public IntShape(IntRect rect)
        {
            this.rect = rect;
            irt = null;
        }

        public IntShape(IntIrt irt)
        {
            rect = null;
            this.irt = irt;
        }

        public static implicit operator IntShape(IntRect rect) => new IntShape(rect);
        public static implicit operator IntShape(IntIrt irt) => new IntShape(irt);

        public bool IsRect() => rect != null;

        public IntRect GetRect()
        {
            if (rect == null) throw new Exception("IntShape does not contain IntRect");
            return rect.Value;
        }

        public IntIrt GetIrt()
        {
            if (irt == null) throw new Exception("IntShape does not contain IntIrt");
            return irt.Value;
        }

        // Only call this in debugging code like if you're drawing debug rects of this intshape, otherwise prefer NonAlloc version
        public List<IntPoint> GetPoints()
        {
            if (IsRect()) return GetRect().GetPoints();
            return GetIrt().GetPoints();
        }

        public NoAllocList<IntPoint>.Context UsePoints()
        {
            var context = points.Use();
            try
            {
                if (IsRect()) GetRect().PopulatePoints(context.list);
                else GetIrt().PopulatePoints(context.list);
                return context;
            }
            catch
            {
                context.Dispose();
                throw;
            }
        }

        public IntShape Clone(int x, int y)
        {
            if (IsRect()) return GetRect().Clone(x, y);
            return GetIrt().Clone(x, y);
        }

        public IntPoint Center()
        {
            long sumX = 0;
            long sumY = 0;
            using var pointContext = UsePoints();
            List<IntPoint> points = pointContext.list;
            foreach (IntPoint point in points)
            {
                sumX += point.x;
                sumY += point.y;
            }
            return new IntPoint((int)(sumX / points.Count), (int)(sumY / points.Count));
        }

        public long SqeuDistanceTo(IntShape other)
        {
            return Center().SqeuDistanceTo(other.Center());
        }

        public int MinY()
        {
            using var pointContext = UsePoints();
            List<IntPoint> points = pointContext.list;
            int min = points[0].y;
            foreach (IntPoint point in points)
            {
                if (point.y < min) min = point.y;
            }
            return min;
        }

        public int MaxY()
        {
            using var pointContext = UsePoints();
            List<IntPoint> points = pointContext.list;
            int max = points[0].y;
            foreach (IntPoint point in points)
            {
                if (point.y > max) max = point.y;
            }
            return max;
        }

        public int MinX()
        {
            using var pointContext = UsePoints();
            List<IntPoint> points = pointContext.list;
            int min = points[0].x;
            foreach (IntPoint point in points)
            {
                if (point.x < min) min = point.x;
            }
            return min;
        }

        public int MaxX()
        {
            using var pointContext = UsePoints();
            List<IntPoint> points = pointContext.list;
            int max = points[0].x;
            foreach (IntPoint point in points)
            {
                if (point.x > max) max = point.x;
            }
            return max;
        }

        // -1 means no overlap, 0 means overlap right on edge
        public int GetOverlapX(IntShape other)
        {
            int ax1 = MinX();
            int ax2 = MaxX();
            int bx1 = other.MinX();
            int bx2 = other.MaxX();

            int start = Math.Max(ax1, bx1); // Start of the potential overlap
            int end = Math.Min(ax2, bx2); // End of the potential overlap

            // If the end of the overlap is before the start, there's no overlap
            if (end < start) return -1;

            // If the end equals start, it means they are touching at the edge without overlapping
            if (end == start) return 0;

            // Otherwise, the overlap distance is the difference between end and start
            return end - start;
        }

        // -1 means no overlap, 0 means overlap right on edge
        public int GetOverlapY(IntShape other)
        {
            int ay1 = MinY();
            int ay2 = MaxY();
            int by1 = other.MinY();
            int by2 = other.MaxY();

            int start = Math.Max(ay1, by1); // Start of the potential overlap
            int end = Math.Min(ay2, by2); // End of the potential overlap

            // If the end of the overlap is before the start, there's no overlap
            if (end < start) return -1;

            // If the end equals start, it means they are touching at the edge without overlapping
            if (end == start) return 0;

            // Otherwise, the overlap distance is the difference between end and start
            return end - start;
        }

        public IntShape FlipX()
        {
            if (IsRect()) return GetRect().FlipX();
            return GetIrt().FlipX();
        }

        public bool EqualTo(IntShape other)
        {
            if (IsRect() != other.IsRect()) return false;
            if (IsRect()) return GetRect().Equals(other.GetRect());
            return GetIrt().Equals(other.GetIrt());
        }

        public override string ToString()
        {
            if (IsRect()) return GetRect().ToString();
            return GetIrt().ToString();
        }
    }
}
