using SFML.Graphics;
using SFML.System;

namespace AudioFileAdjuster;

public static class DrawHelpers
{
    public static RenderWindow window = null!;
    public static Font font = new(Path.Combine(AppContext.BaseDirectory, "assets", "CascadiaMono.ttf"));
    public static uint fontSize = 16;

    public static Color backgroundColor = new(30, 30, 30);
    public static Color cellColor = new(48, 48, 52);
    public static Color textColor = new(230, 230, 230);
    public static Color placeholderColor = new(130, 130, 130);
    // Names of entries with changes to export
    public static Color dirtyTextColor = new(255, 200, 90);
    public static Color buttonColor = new(70, 70, 78);
    public static Color buttonHoverColor = new(95, 95, 105);
    public static Color trackColor = new(90, 90, 90);
    public static Color knobColor = new(120, 180, 255);
    public static Color scrollbarTrackColor = new(40, 40, 40);
    public static Color scrollbarThumbColor = new(110, 110, 110);
    public static Color graphColor = new(32, 32, 36);
    public static Color waveformColor = new(140, 160, 180);
    public static Color loopMarkerColor = new(70, 130, 255);
    public static Color playheadColor = new(255, 60, 60);
    public static Color focusColor = new(80, 220, 100);

    static RectangleShape rect = new();
    static RectangleShape outlineRect = new() { FillColor = Color.Transparent };
    static CircleShape circle = new();
    static CircleShape triangle = new(1, 3);
    static Text text = new() { Font = font, CharacterSize = fontSize };

    public static void DrawRect(float x, float y, float width, float height, Color color)
    {
        rect.Position = new Vector2f(x, y);
        rect.Size = new Vector2f(width, height);
        rect.FillColor = color;
        window.Draw(rect);
    }

    // Outline is drawn inside the bounds
    public static void DrawRectOutline(float x, float y, float width, float height, Color color, float thickness)
    {
        outlineRect.Position = new Vector2f(x, y);
        outlineRect.Size = new Vector2f(width, height);
        outlineRect.OutlineColor = color;
        outlineRect.OutlineThickness = -thickness;
        window.Draw(outlineRect);
    }

    public static void DrawCircle(float centerX, float centerY, float radius, Color color)
    {
        circle.Radius = radius;
        circle.Origin = new Vector2f(radius, radius);
        circle.Position = new Vector2f(centerX, centerY);
        circle.FillColor = color;
        window.Draw(circle);
    }

    public static void DrawText(string str, float x, float y, Color color)
    {
        text.DisplayedString = str;
        text.Position = new Vector2f(x, y);
        text.FillColor = color;
        window.Draw(text);
    }

    public static void DrawVertices(VertexArray vertices, float x, float y)
    {
        Transform transform = Transform.Identity;
        transform.Translate(x, y);
        window.Draw(vertices, new RenderStates(transform));
    }

    // Assumes the monospace font
    public static float TextWidth(string str)
    {
        return str.Length * font.GetGlyph('M', fontSize, false, 0).Advance;
    }

    // Truncates from the start since the end (file name) is the most useful part. Assumes the monospace font
    public static string FitText(string str, float maxWidth)
    {
        float charWidth = TextWidth("M");
        int maxChars = Math.Max(4, (int)(maxWidth / charWidth));
        if (str.Length <= maxChars) return str;
        return "..." + str[^(maxChars - 3)..];
    }

    public static bool Button(FloatRect bounds)
    {
        bool hovered = bounds.Contains(Input.mousePos.X, Input.mousePos.Y);
        DrawRect(bounds.Left, bounds.Top, bounds.Width, bounds.Height, hovered ? buttonHoverColor : buttonColor);
        return hovered && Input.mouseClicked;
    }

    public static bool LabeledButton(FloatRect bounds, string label)
    {
        bool clicked = Button(bounds);
        float textX = bounds.Left + (bounds.Width - TextWidth(label)) / 2;
        float textY = bounds.Top + (bounds.Height - fontSize) / 2 - 2;
        DrawText(label, textX, textY, textColor);
        return clicked;
    }

    public static void DrawPlayIcon(FloatRect bounds, Color color)
    {
        float radius = bounds.Width * 0.3f;
        triangle.Radius = radius;
        triangle.Origin = new Vector2f(radius, radius);
        triangle.Rotation = 90;
        triangle.Position = new Vector2f(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
        triangle.FillColor = color;
        window.Draw(triangle);
    }

    public static void DrawPauseIcon(FloatRect bounds, Color color)
    {
        float barWidth = bounds.Width * 0.18f;
        float barHeight = bounds.Height * 0.5f;
        float top = bounds.Top + (bounds.Height - barHeight) / 2;
        float centerX = bounds.Left + bounds.Width / 2;
        DrawRect(centerX - barWidth * 1.5f, top, barWidth, barHeight, color);
        DrawRect(centerX + barWidth * 0.5f, top, barWidth, barHeight, color);
    }
}
