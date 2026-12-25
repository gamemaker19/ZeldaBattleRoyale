using SFML.Graphics;

namespace AudioFileAdjuster;

public static class Popup
{
    const float buttonWidth = 120;
    const float buttonHeight = 36;

    // Modal: runs its own loop until a button is clicked. Returns the clicked button's index, or -1 if the window was closed
    public static int Show(string message, params string[] buttons)
    {
        RenderWindow window = DrawHelpers.window;
        float pad = Program.cellInnerPadding * 2;
        string[] lines = message.Split('\n');
        float lineSpacing = DrawHelpers.font.GetLineSpacing(DrawHelpers.fontSize);
        float textWidth = lines.Max(DrawHelpers.TextWidth);
        float buttonsWidth = buttons.Length * buttonWidth + (buttons.Length - 1) * pad;
        float width = Math.Max(textWidth, buttonsWidth) + pad * 2;
        float height = lines.Length * lineSpacing + buttonHeight + pad * 3;

        while (window.IsOpen)
        {
            window.DispatchEvents();
            Input.Update();
            window.Clear(DrawHelpers.backgroundColor);

            float x = (window.Size.X - width) / 2;
            float y = (window.Size.Y - height) / 2;
            DrawHelpers.DrawRect(x, y, width, height, DrawHelpers.cellColor);
            DrawHelpers.DrawText(message, x + pad, y + pad, DrawHelpers.textColor);

            int clicked = -1;
            float buttonX = x + (width - buttonsWidth) / 2;
            float buttonY = y + height - pad - buttonHeight;
            for (int i = 0; i < buttons.Length; i++)
            {
                var rect = new FloatRect(buttonX + i * (buttonWidth + pad), buttonY, buttonWidth, buttonHeight);
                if (DrawHelpers.LabeledButton(rect, buttons[i])) clicked = i;
            }

            Input.EndFrame();
            window.Display();
            if (clicked != -1) return clicked;
        }
        return -1;
    }
}
