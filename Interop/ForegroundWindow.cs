using System.Runtime.InteropServices;

namespace AutoClickerTester.Interop;

public static class ForegroundWindow
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    public static bool Is(IntPtr hwnd) => hwnd != IntPtr.Zero && GetForegroundWindow() == hwnd;
}
