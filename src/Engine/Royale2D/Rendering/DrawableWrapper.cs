using SFML.Graphics;
using SFML.System;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    public struct SpriteWrapper
    {
        public Texture texture;
        public SFML.Graphics.IntRect textureRect;
        public bool hasTextureRect;
        public Vector2f position;
        public Vector2f origin;
        public Vector2f scale;
        public float rotation;
        public Color color;

        public SpriteWrapper(Texture texture, Vector2f position, Vector2f scale, Color color)
        {
            this.texture = texture;
            textureRect = default;
            hasTextureRect = false;
            this.position = position;
            origin = default;
            this.scale = scale;
            rotation = 0;
            this.color = color;
        }

        public SpriteWrapper(Texture texture, SFML.Graphics.IntRect textureRect, Vector2f position, Vector2f origin, Vector2f scale, float rotation, Color color)
        {
            this.texture = texture;
            this.textureRect = textureRect;
            hasTextureRect = true;
            this.position = position;
            this.origin = origin;
            this.scale = scale;
            this.rotation = rotation;
            this.color = color;
        }
    }

    public struct RectangleShapeWrapper
    {
        public Vector2f size;
        public Vector2f position;
        public Color fillColor;
        public Color outlineColor;
        public float outlineThickness;

        public RectangleShapeWrapper(Vector2f size, Vector2f position, Color fillColor, Color outlineColor, float outlineThickness)
        {
            this.size = size;
            this.position = position;
            this.fillColor = fillColor;
            this.outlineColor = outlineColor;
            this.outlineThickness = outlineThickness;
        }
    }

    public struct CircleShapeWrapper
    {
        public const uint DefaultPointCount = 30;

        public float radius;
        public Vector2f position;
        public Vector2f origin;
        public Color fillColor;
        public Color outlineColor;
        public float outlineThickness;
        public uint pointCount;

        public CircleShapeWrapper(float radius, Vector2f position, Vector2f origin, Color fillColor, Color outlineColor, float outlineThickness, uint pointCount)
        {
            this.radius = radius;
            this.position = position;
            this.origin = origin;
            this.fillColor = fillColor;
            this.outlineColor = outlineColor;
            this.outlineThickness = outlineThickness;
            this.pointCount = pointCount;
        }
    }

    public struct ConvexShapeWrapper
    {
        public List<IntPoint>? intPoints;
        public List<Point>? points;
        public Color fillColor;
        public Color outlineColor;
        public float outlineThickness;

        public ConvexShapeWrapper(List<IntPoint> points, Color fillColor, Color outlineColor, float outlineThickness)
        {
            intPoints = points;
            this.points = null;
            this.fillColor = fillColor;
            this.outlineColor = outlineColor;
            this.outlineThickness = outlineThickness;
        }

        public ConvexShapeWrapper(List<Point> points, Color fillColor, Color outlineColor, float outlineThickness)
        {
            intPoints = null;
            this.points = points;
            this.fillColor = fillColor;
            this.outlineColor = outlineColor;
            this.outlineThickness = outlineThickness;
        }
    }

    public struct LineWrapper
    {
        public Vector2f point1;
        public Vector2f point2;
        public Color color;
        public float thickness;

        public LineWrapper(Vector2f point1, Vector2f point2, Color color, float thickness)
        {
            this.point1 = point1;
            this.point2 = point2;
            this.color = color;
            this.thickness = thickness;
        }
    }

    public struct DrawableWrapper
    {
        public Drawable? drawable;
        public SpriteWrapper? sprite;
        public RectangleShapeWrapper? rectangleShape;
        public CircleShapeWrapper? circleShape;
        public ConvexShapeWrapper? convexShape;
        public LineWrapper? line;
        public ShaderInstance? shaderInstance;
        public ZIndex zIndex;
        public int drawOrder;

        public DrawableWrapper(Drawable drawable, ZIndex zIndex, ShaderInstance? shaderInstance, int drawOrder)
        {
            this.zIndex = zIndex;
            this.drawable = drawable;
            sprite = null;
            rectangleShape = null;
            circleShape = null;
            convexShape = null;
            line = null;
            this.shaderInstance = shaderInstance;
            this.drawOrder = drawOrder;
        }

        public DrawableWrapper(SpriteWrapper sprite, ZIndex zIndex, ShaderInstance? shaderInstance, int drawOrder)
        {
            this.zIndex = zIndex;
            drawable = null;
            this.sprite = sprite;
            rectangleShape = null;
            circleShape = null;
            convexShape = null;
            line = null;
            this.shaderInstance = shaderInstance;
            this.drawOrder = drawOrder;
        }

        public DrawableWrapper(RectangleShapeWrapper rectangleShape, ZIndex zIndex, ShaderInstance? shaderInstance, int drawOrder)
        {
            this.zIndex = zIndex;
            drawable = null;
            sprite = null;
            this.rectangleShape = rectangleShape;
            circleShape = null;
            convexShape = null;
            line = null;
            this.shaderInstance = shaderInstance;
            this.drawOrder = drawOrder;
        }

        public DrawableWrapper(CircleShapeWrapper circleShape, ZIndex zIndex, ShaderInstance? shaderInstance, int drawOrder)
        {
            this.zIndex = zIndex;
            drawable = null;
            sprite = null;
            rectangleShape = null;
            this.circleShape = circleShape;
            convexShape = null;
            line = null;
            this.shaderInstance = shaderInstance;
            this.drawOrder = drawOrder;
        }

        public DrawableWrapper(ConvexShapeWrapper convexShape, ZIndex zIndex, ShaderInstance? shaderInstance, int drawOrder)
        {
            this.zIndex = zIndex;
            drawable = null;
            sprite = null;
            rectangleShape = null;
            circleShape = null;
            this.convexShape = convexShape;
            line = null;
            this.shaderInstance = shaderInstance;
            this.drawOrder = drawOrder;
        }

        public DrawableWrapper(LineWrapper line, ZIndex zIndex, ShaderInstance? shaderInstance, int drawOrder)
        {
            this.zIndex = zIndex;
            drawable = null;
            sprite = null;
            rectangleShape = null;
            circleShape = null;
            convexShape = null;
            this.line = line;
            this.shaderInstance = shaderInstance;
            this.drawOrder = drawOrder;
        }
    }

    public sealed class DrawableWrapperComparer : IComparer<DrawableWrapper>
    {
        public static readonly DrawableWrapperComparer instance = new DrawableWrapperComparer();

        public int Compare(DrawableWrapper x, DrawableWrapper y)
        {
            return CompareValues(x, y);
        }

        public static int CompareValues(DrawableWrapper x, DrawableWrapper y)
        {
            int result = x.zIndex.CompareTo(y.zIndex);
            return result != 0 ? result : x.drawOrder.CompareTo(y.drawOrder);
        }
    }
}
