using SFML.Graphics;

namespace AudioFileAdjuster;

public static class Scrollbar
{
    public static float scrollY;

    static object dragOwner = new();
    static float grabOffset;

    // Call before drawing the scrolled content so wheel/drag changes apply the same frame
    public static void Update(float contentHeight, float windowWidth, float windowHeight)
    {
        float maxScroll = Math.Max(0, contentHeight - windowHeight);
        scrollY = Math.Clamp(scrollY - Input.wheelDelta * Program.scrollSpeed, 0, maxScroll);
        if (contentHeight <= windowHeight) return;

        FloatRect thumbRect = GetThumbRect(contentHeight, windowWidth, windowHeight);
        if (Input.TryStartDrag(dragOwner, thumbRect))
        {
            grabOffset = Input.mousePos.Y - thumbRect.Top;
        }
        if (Input.IsDragging(dragOwner))
        {
            scrollY = Math.Clamp((Input.mousePos.Y - grabOffset) / windowHeight * contentHeight, 0, maxScroll);
        }
    }

    public static void Draw(float contentHeight, float windowWidth, float windowHeight)
    {
        if (contentHeight <= windowHeight) return;
        FloatRect thumbRect = GetThumbRect(contentHeight, windowWidth, windowHeight);
        DrawHelpers.DrawRect(thumbRect.Left, 0, thumbRect.Width, windowHeight, DrawHelpers.scrollbarTrackColor);
        DrawHelpers.DrawRect(thumbRect.Left, thumbRect.Top, thumbRect.Width, thumbRect.Height, DrawHelpers.scrollbarThumbColor);
    }

    static FloatRect GetThumbRect(float contentHeight, float windowWidth, float windowHeight)
    {
        float width = Program.scrollbarWidth;
        return new FloatRect(windowWidth - width, scrollY / contentHeight * windowHeight, width, windowHeight * windowHeight / contentHeight);
    }
}
