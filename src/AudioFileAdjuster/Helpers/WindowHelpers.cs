using System.Runtime.InteropServices;
using SFML.Window;

namespace AudioFileAdjuster;

public static class WindowHelpers
{
    const int swMaximize = 3;

    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    // SFML has no maximize, so ask the OS directly. Windows only, elsewhere the window keeps its default size
    public static void Maximize(Window window)
    {
        if (OperatingSystem.IsWindows()) ShowWindow(window.SystemHandle, swMaximize);
    }
}
