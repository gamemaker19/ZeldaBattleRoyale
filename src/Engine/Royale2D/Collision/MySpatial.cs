using Shared;

namespace Royale2D
{
    public static class MySpatial
    {
        static readonly NoAllocList<IntPoint> rectIntersectPoints = new(4);

        public static bool ShapesIntersect(IntShape myShape, IntShape theirShape)
        {
            bool intersects = false;
            if (myShape.IsRect() && theirShape.IsRect()) intersects = RectsIntersect(myShape.GetRect(), theirShape.GetRect());
            if (myShape.IsRect() && !theirShape.IsRect()) intersects = RectIntersectsIrt(myShape.GetRect(), theirShape.GetIrt());
            if (!myShape.IsRect() && theirShape.IsRect()) intersects = RectIntersectsIrt(theirShape.GetRect(), myShape.GetIrt());
            return intersects;
        }

        public static bool RectsIntersect(IntRect rect1, IntRect rect2)
        {
            return rect1.Overlaps(rect2);
        }

        public static void GetRectIntersectPoints(List<IntPoint> output, IntRect rect1, IntRect rect2)
        {
            output.Clear();
            // Calculate the intersection rectangle
            int x1 = Math.Max(rect1.x1, rect2.x1);
            int y1 = Math.Max(rect1.y1, rect2.y1);
            int x2 = Math.Min(rect1.x2, rect2.x2);
            int y2 = Math.Min(rect1.y2, rect2.y2);

            // Check if there is an intersection
            if (x1 <= x2 && y1 <= y2)
            {
                // Add all corners of the intersection rectangle
                output.Add(new IntPoint(x1, y1));
                output.Add(new IntPoint(x1, y2));
                output.Add(new IntPoint(x2, y1));
                output.Add(new IntPoint(x2, y2));
            }
        }

        public static IntPoint GetRectIntersectCenter(IntRect rect1, IntRect rect2)
        {
            using var rectIntersectPointsContext = rectIntersectPoints.Use();
            List<IntPoint> rectIntersectPointsResults = rectIntersectPointsContext.list;
            GetRectIntersectPoints(rectIntersectPointsResults, rect1, rect2);
            return GetCenterPoint(rectIntersectPointsResults);
        }

        public static bool RectIntersectsIrt(IntRect rect, IntIrt irt)
        {
            // ContainsPoint counts edge hits but we do not want that. To rule out edge hits, the bounding rects must overlap too
            if (!rect.Overlaps(irt.GetBoundingRect())) return false;

            using (var rectPointsContext = rect.UsePoints())
            {
                foreach (IntPoint p in rectPointsContext.list)
                {
                    if (irt.ContainsPoint(p)) return true;
                }
            }
            using (var irtPointsContext = irt.UsePoints())
            {
                foreach (IntPoint p in irtPointsContext.list)
                {
                    if (rect.ContainsPoint(p)) return true;
                }
            }

            return false;
        }

        public static int GetIntersectArea(IntRect rect1, IntRect rect2)
        {
            if (!RectsIntersect(rect1, rect2)) return 0;

            IntRect? intersectRect = GetIntersectionRect(rect1, rect2);
            if (intersectRect != null)
            {
                return intersectRect.Value.area;
            }

            return 0;
        }

        public static IntRect? GetIntersectionRect(IntRect rect1, IntRect rect2)
        {
            // Find the maximum of the left coordinates and the minimum of the right coordinates
            int intersectLeft = Math.Max(rect1.x1, rect2.x1);
            int intersectTop = Math.Max(rect1.y1, rect2.y1);
            int intersectRight = Math.Min(rect1.x2, rect2.x2);
            int intersectBottom = Math.Min(rect1.y2, rect2.y2);

            // If the rectangles intersect, the intersection coordinates must form a valid rectangle
            if (intersectLeft < intersectRight && intersectTop < intersectBottom)
            {
                return new IntRect(intersectLeft, intersectTop, intersectRight, intersectBottom);
            }

            return null;
        }

        public static IntPoint GetCenterPoint(List<IntPoint> points)
        {
            if (points.Count == 0) return IntPoint.Zero;

            int sumX = 0;
            int sumY = 0;
            foreach (IntPoint point in points)
            {
                sumX += point.x;
                sumY += point.y;
            }
            return new IntPoint(sumX / points.Count, sumY / points.Count);
        }
    }

    public struct ShapeIntersectData
    {
        public List<Point> intersectionPoints;
        public Point normal;

        public ShapeIntersectData(List<Point> intersectionPoints, Point normal)
        {
            this.intersectionPoints = intersectionPoints;
            this.normal = normal;
        }
    }
}
