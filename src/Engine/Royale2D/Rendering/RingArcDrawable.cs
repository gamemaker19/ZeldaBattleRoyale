using SFML.Graphics;
using SFML.System;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // A ring, or part of one going clockwise from the top. Smooth at the window's resolution in high fidelity mode
    public class RingArcDrawable : Drawable
    {
        const int FullCircleSegments = 64;
        readonly Vertex[] vertices = new Vertex[(FullCircleSegments + 1) * 2];
        uint vertexCount;

        public void Set(float centerX, float centerY, float innerRadius, float outerRadius, float fraction, Color color)
        {
            fraction = Math.Clamp(fraction, 0, 1);
            int segments = Math.Max(1, (int)MathF.Ceiling(FullCircleSegments * fraction));
            for (int i = 0; i <= segments; i++)
            {
                float angle = MathF.Tau * fraction * i / segments;
                float dx = MathF.Sin(angle);
                float dy = -MathF.Cos(angle);
                vertices[i * 2] = new Vertex(new Vector2f(centerX + dx * outerRadius, centerY + dy * outerRadius), color);
                vertices[i * 2 + 1] = new Vertex(new Vector2f(centerX + dx * innerRadius, centerY + dy * innerRadius), color);
            }
            vertexCount = (uint)(segments + 1) * 2;
        }

        public void Draw(RenderTarget target, RenderStates states)
        {
            target.Draw(vertices, 0, vertexCount, PrimitiveType.TriangleStrip, states);
        }
    }
}
