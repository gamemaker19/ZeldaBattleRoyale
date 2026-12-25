using SFML.Graphics;
using SFML.Window;

namespace AudioFileAdjuster;

public interface IFocusable
{
    void TogglePlay();
    void SetSpeed(float speed);
    // 0 = start, 1 = end
    void SeekToFraction(float fraction);
}

// The focused sound/music box is the target of keyboard shortcuts. Set by clicking a box or playing it
public static class Focus
{
    public static IFocusable? focused;

    public static void SetFocus(IFocusable focusable)
    {
        if (focused != null && focused != focusable) focused.SetSpeed(1);
        focused = focusable;
    }

    // Call at the start of a box's draw, before any of its children can consume the click
    public static void UpdateClickFocus(IFocusable focusable, FloatRect bounds)
    {
        if (Input.mouseClicked && bounds.Contains(Input.mousePos.X, Input.mousePos.Y)) SetFocus(focusable);
    }

    public static void DrawOutlineIfFocused(IFocusable focusable, FloatRect bounds)
    {
        if (focused != focusable) return;
        DrawHelpers.DrawRectOutline(bounds.Left, bounds.Top, bounds.Width, bounds.Height, DrawHelpers.focusColor, 2);
    }

    public static void Update()
    {
        if (focused == null) return;
        if (Input.keyboardCaptured)
        {
            focused.SetSpeed(1);
            return;
        }
        if (Input.WasKeyPressed(Keyboard.Key.Space)) focused.TogglePlay();
        if (Input.WasKeyPressed(Keyboard.Key.Home)) focused.SeekToFraction(0);
        if (Input.WasKeyPressed(Keyboard.Key.End)) focused.SeekToFraction(1);
        if (Input.WasKeyPressed(Keyboard.Key.E) && focused is MusicEntry music) music.MatchLoopPoint(!Input.IsShiftHeld());
        focused.SetSpeed(Input.speedMultiplier);
    }
}
