using SFML.Graphics;

namespace AudioFileAdjuster;

public static class Slider
{
    const float knobRadius = 7;
    const float grabRadius = knobRadius + 5;

    static float grabOffsetX;

    // Horizontal slider with a draggable knob. value is 0..1 and follows the mouse while dragged. Clicking the knob grabs it
    // without moving it, and clicking elsewhere on the track jumps it there. Returns true on the frame the drag is released
    public static bool Update(object owner, float left, float width, float centerY, ref float value, out bool started)
    {
        var hitArea = new FloatRect(left - grabRadius, centerY - grabRadius, width + grabRadius * 2, grabRadius * 2);
        started = Input.TryStartDrag(owner, hitArea);
        if (started)
        {
            float offset = Input.mousePos.X - (left + value * width);
            grabOffsetX = Math.Abs(offset) <= grabRadius ? offset : 0;
        }
        bool released = false;
        if (Input.IsDragging(owner))
        {
            value = Math.Clamp((Input.mousePos.X - grabOffsetX - left) / width, 0, 1);
            released = !Input.mouseDown;
        }
        DrawHelpers.DrawRect(left, centerY - 2, width, 4, DrawHelpers.trackColor);
        DrawHelpers.DrawCircle(left + value * width, centerY, knobRadius, DrawHelpers.knobColor);
        return released;
    }
}
