using SFML.Graphics;

namespace AudioFileAdjuster;

// Single line text input. Clicking it focuses it and clicking anywhere else unfocuses it
public class TextBox
{
    public string text = "";
    public string placeholder = "";
    public bool focused;

    // Returns true if the text changed
    public bool Update(FloatRect bounds)
    {
        if (Input.mouseClicked) focused = bounds.Contains(Input.mousePos.X, Input.mousePos.Y);
        if (!focused) return false;

        string oldText = text;
        foreach (char c in Input.typedText)
        {
            if (c == '\b')
            {
                if (text.Length > 0) text = text[..^1];
            }
            else if (!char.IsControl(c))
            {
                text += c;
            }
        }
        return text != oldText;
    }

    public void Draw(FloatRect bounds)
    {
        DrawHelpers.DrawRect(bounds.Left, bounds.Top, bounds.Width, bounds.Height, DrawHelpers.cellColor);
        if (focused) DrawHelpers.DrawRectOutline(bounds.Left, bounds.Top, bounds.Width, bounds.Height, DrawHelpers.focusColor, 2);
        float pad = Program.cellInnerPadding;
        bool showPlaceholder = text.Length == 0 && !focused;
        string shown = DrawHelpers.FitText(showPlaceholder ? placeholder : focused ? text + "|" : text, bounds.Width - pad * 2);
        Color color = showPlaceholder ? DrawHelpers.placeholderColor : DrawHelpers.textColor;
        DrawHelpers.DrawText(shown, bounds.Left + pad, bounds.Top + (bounds.Height - DrawHelpers.fontSize) / 2 - 2, color);
    }
}
