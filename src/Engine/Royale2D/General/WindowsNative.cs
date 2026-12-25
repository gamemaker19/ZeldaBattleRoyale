#if WINDOWS
using System.Runtime.InteropServices;

namespace Royale2D
{
    // Direct Win32 calls instead of Windows Forms, which the SDK doesn't allow in trimmed builds
    public static class WindowsNative
    {
        const int VK_CAPITAL = 0x14;
        const uint MB_OK = 0x0;
        const uint MB_ICONERROR = 0x10;
        const uint MB_TOPMOST = 0x40000;

        [DllImport("user32.dll")]
        static extern short GetKeyState(int virtualKey);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

        [DllImport("user32.dll")]
        static extern IntPtr GetActiveWindow();

        [DllImport("winmm.dll")]
        static extern uint timeBeginPeriod(uint milliseconds);

        // Sleeps otherwise wake on a ~15.6 ms timer, too coarse to pace frames with. Lasts until the game exits
        public static void UsePreciseSleeps()
        {
            timeBeginPeriod(1);
        }

        public static bool IsCapsLockOn()
        {
            return (GetKeyState(VK_CAPITAL) & 1) != 0;
        }

        public static void ShowErrorMessageBox(string title, string message)
        {
            // Owned by the game window so it isn't hidden behind it. Off the main thread (i.e. a worker thread crash) there's no active
            // window, so it's made topmost instead
            IntPtr owner = GetActiveWindow();
            uint type = MB_OK | MB_ICONERROR;
            if (owner == IntPtr.Zero) type |= MB_TOPMOST;
            MessageBoxW(owner, message, title, type);
        }
    }
}
#endif
