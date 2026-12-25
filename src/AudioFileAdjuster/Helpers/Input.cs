using SFML.Graphics;
using SFML.System;
using SFML.Window;

namespace AudioFileAdjuster;

public static class Input
{
    public static Vector2f mousePos;
    public static bool mouseClicked;
    public static bool mouseDown;
    public static float wheelDelta;
    public static float speedMultiplier = 1;
    // Characters typed this frame, backspace included as '\b'
    public static string typedText = "";
    // True while a text box has focus, so typing doesn't also trigger shortcuts
    public static bool keyboardCaptured;

    static RenderWindow window = null!;
    static HashSet<Keyboard.Key> keysPressedThisFrame = [];
    // Whatever UI element currently owns the mouse drag, if any. The owner sees one final frame with mouseDown false to commit
    static object? dragOwner;

    public static void Init(RenderWindow window)
    {
        Input.window = window;
        window.MouseMoved += (_, e) => mousePos = new Vector2f(e.X, e.Y);
        window.MouseButtonPressed += (_, e) =>
        {
            if (e.Button == Mouse.Button.Left) mouseClicked = true;
        };
        window.MouseWheelScrolled += (_, e) => wheelDelta += e.Delta;
        window.SetKeyRepeatEnabled(false);
        window.KeyPressed += (_, e) => keysPressedThisFrame.Add(e.Code);
        window.TextEntered += (_, e) => typedText += e.Unicode;
    }

    public static void Update()
    {
        mouseDown = Mouse.IsButtonPressed(Mouse.Button.Left);

        // Keyboard state is global, so ignore it when the window isn't focused
        speedMultiplier = 1;
        if (!window.HasFocus()) return;
        if (IsKeyHeld(Keyboard.Key.Num4, Keyboard.Key.Numpad4)) speedMultiplier = 4;
        else if (IsKeyHeld(Keyboard.Key.Num3, Keyboard.Key.Numpad3)) speedMultiplier = 3;
        else if (IsKeyHeld(Keyboard.Key.Num2, Keyboard.Key.Numpad2)) speedMultiplier = 2;
    }

    public static bool WasKeyPressed(Keyboard.Key key)
    {
        return keysPressedThisFrame.Contains(key);
    }

    public static bool IsShiftHeld()
    {
        return IsKeyHeld(Keyboard.Key.LShift, Keyboard.Key.RShift);
    }

    static bool IsKeyHeld(Keyboard.Key key, Keyboard.Key altKey)
    {
        return Keyboard.IsKeyPressed(key) || Keyboard.IsKeyPressed(altKey);
    }

    public static bool TryStartDrag(object owner, FloatRect hitArea)
    {
        if (!mouseClicked || dragOwner != null || !hitArea.Contains(mousePos.X, mousePos.Y)) return false;
        dragOwner = owner;
        mouseClicked = false;
        return true;
    }

    public static bool IsDragging(object owner)
    {
        return dragOwner == owner;
    }

    public static void EndFrame()
    {
        mouseClicked = false;
        wheelDelta = 0;
        keysPressedThisFrame.Clear();
        typedText = "";
        if (!mouseDown) dragOwner = null;
    }
}
